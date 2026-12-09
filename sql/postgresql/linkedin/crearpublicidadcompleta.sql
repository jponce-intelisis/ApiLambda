-- =============================================================================
-- crearpublicidadcompleta: equivalente en PostgreSQL 18 de la función CLR
-- dbo.CrearPublicidadCompleta (LinkedinFn.CrearPublicidadCompleta). En lugar de
-- llamar a LinkedIn desde el servidor de base de datos, llama al Endpoint de
-- ApiLambda (POST .../linkedin/campanas/crear), que sube las imágenes y crea el
-- formulario de lead gen, el grupo de campañas, la campaña, el post patrocinado
-- y el creative, y activa la campaña.
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--   seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql (dbo.EncriptaCredenciales).
--   Ejecutar antes linkedinmotivo.sql.
--   Refresh token de LinkedIn con los scopes rw_ads y r_ads.
--
-- Valores fijos, como en el CLR: México (MXN, es_MX), LEAD_GENERATION,
-- LEARN_MORE, OPTIMIZED y formulario siempre nuevo. Presupuesto diario =
-- parpresupuestototal / días de campaña, redondeado a 2 decimales hacia abajo.
--
-- Diferencias con la función CLR:
--   - Sin parámetro de URL: el host del API se lee de Version2.ApiServiciosUrl
--     y se le agrega la ruta /api/linkedin/campanas/crear. Si Version2 no tiene
--     registro o ApiServiciosUrl es NULL o está en blanco, la función lanza una
--     excepción sin llamar a la API.
--   - Credenciales (clientId, clientSecret, refreshToken) cifradas con dbo.EncriptaCredenciales
--     (pgp_sym_encrypt, AES-256) en el campo credentials (ADR-022).
--   - La API valida todos los datos antes de llamar a LinkedIn (Id., URL,
--     formato JPG/PNG/GIF y tamaño de las imágenes, preguntas, segmentación,
--     fechas y presupuesto mínimo) y okref indica cada campo inválido.
--   - parfechainicio y parfechafin se interpretan en UTC, como en el CLR.
--     parfechafin es obligatoria; parfechainicio NULL es «ahora».
--   - Las imágenes se suben primero y el formulario se crea antes que el grupo y
--     la campaña. Si falla un paso posterior, okref indica qué objetos ya se
--     habían creado: LinkedIn no los revierte.
--   - La API espera hasta 120 s (Resiliencia:TimeoutOperacionLargaSegundos); la
--     transacción que llama queda abierta mientras tanto. Lo creado en LinkedIn
--     no se deshace aunque la transacción haga ROLLBACK.
--
-- Resultado (igual que el CLR):
--   ok = '0',  okref = '',       idcampania = <Id. numérico de la campaña>
--   ok = '-1', okref = <motivo>, idcampania = ''
--
-- Ejemplo:
--   SELECT ok, okref, idcampania
--     FROM crearpublicidadcompleta(
--            :'client_id', :'client_secret', :'refresh_token', NULL,
--            '512345678', '98765', 7500, NULL,
--            'Conoce nuestro ERP', 'ERP en la nube',
--            pg_read_binary_file('/ruta/imagen1.jpg'), NULL, NULL, NULL, NULL,
--            NULL, NULL, NULL, NULL, NULL,
--            'https://www.ejemplo.com/landing',
--            '2026-12-01 00:00', '2026-12-31 00:00', true, false,
--            'Solicita información', 'Te contactamos en 24 h', '¡Gracias!',
--            'https://www.ejemplo.com/privacidad', 'Aviso de privacidad',
--            'FIRST_NAME;LAST_NAME;EMAIL', NULL, NULL);
--
-- Se crea en el primer esquema del search_path; calificar el nombre si los
-- llamantes usan otro esquema (por ejemplo dbo.crearpublicidadcompleta).
-- =============================================================================

-- Quita la versión anterior, que recibía la URL como primer parámetro; si no,
-- quedarían dos sobrecargas y las llamadas podrían ser ambiguas.
DROP FUNCTION IF EXISTS crearpublicidadcompleta(text, text, text, text, text, text, text, numeric, numeric, text, text, bytea, bytea, bytea, bytea, bytea, bytea, bytea, bytea, bytea, bytea, text, timestamp, timestamp, boolean, boolean, text, text, text, text, text, text, text, text);

CREATE OR REPLACE FUNCTION crearpublicidadcompleta(
    parclientid                     text,
    parclientsecret                 text,
    parrefreshtoken                 text,
    parversion                      text,
    parcuentapublicitariaid         text,
    parpaginaempresaid              text,
    parpresupuestototal             numeric(18, 4),
    parpresupuestodiariominimo      numeric(18, 4),
    partextoanuncio                 text,
    partextoalternativoimagen       text,
    parimagen1                      bytea,
    parimagen2                      bytea,
    parimagen3                      bytea,
    parimagen4                      bytea,
    parimagen5                      bytea,
    parimagen6                      bytea,
    parimagen7                      bytea,
    parimagen8                      bytea,
    parimagen9                      bytea,
    parimagen10                     bytea,
    parurldestino                   text,
    parfechainicio                  timestamp,
    parfechafin                     timestamp,
    paractivaralfinal               boolean,
    parexpansionaudienciahabilitada boolean,
    parformheadline                 text,
    parformdetalles                 text,
    parformmensajeconfirmacion      text,
    parprivacypolicyurl             text,
    parprivacypolicytexto           text,
    parpreguntaspredefinidas        text,
    parpreguntaspersonalizadas      text,
    parsegmentacionjson             text
)
RETURNS TABLE (ok text, okref text, idcampania text)
LANGUAGE plpgsql
VOLATILE
AS $$
DECLARE
    v_url_api_servicios text;
    v_credenciales      text;
    v_solicitud jsonb;
    v_respuesta http_response;
BEGIN
    -- La API corta esta operación a los 120 s
    -- (Resiliencia:TimeoutOperacionLargaSegundos) y responde 504; se espera un poco
    -- más para recibir esa respuesta. Se fija aquí y no con SET en la definición
    -- porque Aurora (sin superusuario) lo rechaza; rige hasta el fin de la
    -- transacción.
    PERFORM set_config('http.timeout_msec', '125000', true);

    -- Host del API central de servicios; Version2 tiene cero o un registro.
    SELECT ApiServiciosUrl
      INTO v_url_api_servicios
      FROM Version2;

    IF NOT FOUND OR nullif(btrim(v_url_api_servicios), '') IS NULL THEN
        RAISE EXCEPTION 'No existe una URL válida de ApiServiciosUrl en Version2';
    END IF;

    v_url_api_servicios := rtrim(btrim(v_url_api_servicios), '/');

    -- Credenciales cifradas con pgp_sym_encrypt (AES-256) en el campo
    -- "credentials"; el resto del payload y los adjuntos viajan sin cambios.
    -- Sin clave configurada, dbo.EncriptaCredenciales lanza una excepción y no
    -- se llama a la API.
    v_credenciales := dbo.EncriptaCredenciales(jsonb_build_object(
        'clientId',     coalesce(parclientid, ''),
        'clientSecret', coalesce(parclientsecret, ''),
        'refreshToken', coalesce(parrefreshtoken, '')));

    -- Los obligatorios nulos se envían como '' para que la API responda con sus
    -- mensajes de validación. Las fechas van sin zona horaria (la API las toma
    -- como UTC). encode() corta el Base64 cada 76 caracteres y devuelve NULL
    -- para una imagen NULL.
    v_solicitud := jsonb_build_object(
        'credentials', v_credenciales,
        'version',                      parversion,
        'cuentaPublicitariaId',         coalesce(parcuentapublicitariaid, ''),
        'paginaEmpresaId',              coalesce(parpaginaempresaid, ''),
        'presupuestoTotal',             parpresupuestototal,
        'presupuestoDiarioMinimo',      parpresupuestodiariominimo,
        'textoAnuncio',                 partextoanuncio,
        'textoAlternativoImagen',       partextoalternativoimagen,
        'imagen1',                      translate(encode(parimagen1, 'base64'), E'\n', ''),
        'imagen2',                      translate(encode(parimagen2, 'base64'), E'\n', ''),
        'imagen3',                      translate(encode(parimagen3, 'base64'), E'\n', ''),
        'imagen4',                      translate(encode(parimagen4, 'base64'), E'\n', ''),
        'imagen5',                      translate(encode(parimagen5, 'base64'), E'\n', ''),
        'imagen6',                      translate(encode(parimagen6, 'base64'), E'\n', ''),
        'imagen7',                      translate(encode(parimagen7, 'base64'), E'\n', ''),
        'imagen8',                      translate(encode(parimagen8, 'base64'), E'\n', ''),
        'imagen9',                      translate(encode(parimagen9, 'base64'), E'\n', ''),
        'imagen10',                     translate(encode(parimagen10, 'base64'), E'\n', ''),
        'urlDestino',                   parurldestino,
        'fechaInicio',                  to_char(parfechainicio, 'YYYY-MM-DD"T"HH24:MI:SS.US'),
        'fechaFin',                     to_char(parfechafin, 'YYYY-MM-DD"T"HH24:MI:SS.US'),
        'activarAlFinal',               paractivaralfinal,
        'expansionAudienciaHabilitada', parexpansionaudienciahabilitada,
        'formHeadline',                 parformheadline,
        'formDetalles',                 parformdetalles,
        'formMensajeConfirmacion',      parformmensajeconfirmacion,
        'privacyPolicyUrl',             parprivacypolicyurl,
        'privacyPolicyTexto',           parprivacypolicytexto,
        'preguntasPredefinidas',        parpreguntaspredefinidas,
        'preguntasPersonalizadas',      parpreguntaspersonalizadas,
        'segmentacionJson',             parsegmentacionjson);

    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/linkedin/campanas/crear', v_solicitud::text, 'application/json');
    EXCEPTION WHEN OTHERS THEN
        RETURN QUERY SELECT '-1', 'No se pudo contactar con la API de LinkedIn: ' || SQLERRM, '';
        RETURN;
    END;

    IF v_respuesta.status = 200 THEN
        RETURN QUERY SELECT '0', '', v_respuesta.content::json ->> 'idCampania';
        RETURN;
    END IF;

    RETURN QUERY SELECT '-1', linkedinmotivo(v_respuesta), '';
END;
$$;

COMMENT ON FUNCTION crearpublicidadcompleta(text, text, text, text, text, text, numeric, numeric, text, text, bytea, bytea, bytea, bytea, bytea, bytea, bytea, bytea, bytea, bytea, text, timestamp, timestamp, boolean, boolean, text, text, text, text, text, text, text, text) IS
    'Equivalente de LinkedinFn.CrearPublicidadCompleta que crea una publicidad de generación de contactos en LinkedIn a través del Endpoint POST .../linkedin/campanas/crear de ApiLambda. Devuelve ok = ''0'' con el Id. de la campaña en idcampania u ok = ''-1'' con el motivo en okref.';

-- Crear la publicidad consume presupuesto real.
-- Accesible para cualquier usuario (necesita SELECT sobre Version2). GRANT
-- explícito porque CREATE OR REPLACE conserva los permisos de una instalación
-- anterior que los hubiera revocado.
GRANT EXECUTE ON FUNCTION crearpublicidadcompleta(text, text, text, text, text, text, numeric, numeric, text, text, bytea, bytea, bytea, bytea, bytea, bytea, bytea, bytea, bytea, bytea, text, timestamp, timestamp, boolean, boolean, text, text, text, text, text, text, text, text) TO PUBLIC;

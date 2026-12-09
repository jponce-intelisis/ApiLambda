-- =============================================================================
-- crmmetacrearanuncio: equivalente en PostgreSQL 18 de la función CLR
-- dbo.CRMMetaCrearAnuncio (CLR_Meta.MetaFacebookService.CreateFullCampaign). En
-- lugar de llamar a la Graph API de Meta desde el servidor de base de datos,
-- llama al Endpoint de ApiLambda (POST .../meta/anuncios/crear), que crea el
-- formulario instantáneo, la campaña, el conjunto de anuncios, la imagen, el
-- creativo y el anuncio en pausa.
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--   seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql (dbo.EncriptaCredenciales).
--   Ejecutar antes crmmetamotivo.sql.
--   Access token de Meta con los permisos ads_management, pages_manage_ads,
--   pages_read_engagement y leads_retrieval sobre la página y la cuenta.
--
-- Diferencias con la función CLR:
--   - Sin parámetro de URL: el host del API se lee de Version2.ApiServiciosUrl
--     y se le agrega la ruta /api/meta/anuncios/crear. Si Version2 no tiene
--     registro o ApiServiciosUrl es NULL o está en blanco, la función lanza una
--     excepción sin llamar a la API.
--   - Credenciales (accessToken) cifradas con dbo.EncriptaCredenciales
--     (pgp_sym_encrypt, AES-256) en el campo credentials (ADR-022).
--   - La API valida todos los datos antes de llamar a Meta y okref indica cada
--     campo inválido. Fechas en ISO 8601 con zona (2025-12-23T00:00:00-0600);
--     presupuesto y puja en centavos; edades entre 13 y 65; paraudience con
--     códigos ISO de país (MX); géneros male/female o 1/2; se exige al menos un
--     país, una región o una ciudad.
--   - La imagen se sube primero: una imagen inválida ya no deja una campaña
--     creada. Si falla un paso posterior, okref indica qué objetos (formulario,
--     campaña, conjunto, creativo) ya se habían creado: Meta no los revierte.
--   - El creativo y el anuncio se llaman como paradname (más la marca de tiempo).
--   - paradaccountid admite el prefijo act_.
--   - La API espera hasta 120 s (Resiliencia:TimeoutOperacionLargaSegundos); la
--     transacción que llama queda abierta mientras tanto. Lo creado en Meta no se
--     deshace aunque la transacción haga ROLLBACK.
--
-- Resultado (igual que el CLR):
--   ok = '0',  okref = <Id. del anuncio>   anuncio creado (en pausa).
--   ok = '-1', okref = <motivo>            datos inválidos, Meta rechazó un paso o
--                                          la API no respondió.
--
-- Ejemplo (los valores del ejemplo de dbo.CRMMetaCrearAnuncio):
--   SELECT ok, okref
--     FROM crmmetacrearanuncio(
--            :'access_token', '721071717752517', '1310718230798493',
--            'Formulario Lead', '¡Gracias!', 'Te contactaremos pronto', 'Ver sitio',
--            'https://alfreds.shop/', 'full_name;email;phone', 'https://alfreds.shop/',
--            'Campaña Prueba', '2025-12-23T00:00:00-0600', '2025-12-24T23:59:00-0600',
--            'Adset Test', '10000', 'MX', 'facebook', 'male;female', '', '', '', '', '',
--            18, 50, 500,
--            'Anuncio Prueba', 'Grandes ofertas en alfreds shop',
--            'https://web.facebook.com/profile.php?id=61577659989546',
--            pg_read_binary_file('/ruta/imagen.jpg'), NULL);
--
-- Se crea en el primer esquema del search_path; calificar el nombre si los
-- llamantes usan otro esquema (por ejemplo dbo.crmmetacrearanuncio).
-- =============================================================================

-- Quita la versión anterior, que recibía la URL como primer parámetro; si no,
-- quedarían dos sobrecargas y las llamadas podrían ser ambiguas.
DROP FUNCTION IF EXISTS crmmetacrearanuncio(text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, integer, integer, integer, text, text, text, bytea, text);

CREATE OR REPLACE FUNCTION crmmetacrearanuncio(
    paraccesstoken          text,
    parpageid               text,
    paradaccountid          text,
    parformname             text,
    partituloagradecimiento text,
    paragradecimiento       text,
    parbotonagradecimiento  text,
    parprivacyurl           text,
    parquestiontypes        text,
    parurlsite              text,
    parcampaignname         text,
    parstartdate            text,
    parenddate              text,
    paradsetname            text,
    pardailybudget          text,
    paraudience             text,
    parplatforms            text,
    pargenders              text,
    parinterests            text,
    parbehaviors            text,
    parlanguages            text,
    parregions              text,
    parcities               text,
    parminage               integer,
    parmaxage               integer,
    parbidamount            integer,
    paradname               text,
    parmessage              text,
    parfanpage              text,
    parimagedata            bytea,
    parinstagramactorid     text
)
RETURNS TABLE (ok text, okref text)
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
        'accessToken', coalesce(paraccesstoken, '')));

    -- Las listas se envían como un solo elemento: la API separa por ';' o ','.
    -- Los obligatorios nulos se envían como '' para que la API responda con sus
    -- mensajes de validación.
    v_solicitud := jsonb_build_object(
        'credentials', v_credenciales,
        'pageId',               coalesce(parpageid, ''),
        'adAccountId',          coalesce(paradaccountid, ''),
        'nombreFormulario',     coalesce(parformname, ''),
        'tituloAgradecimiento', partituloagradecimiento,
        'agradecimiento',       paragradecimiento,
        'botonAgradecimiento',  parbotonagradecimiento,
        'urlPrivacidad',        coalesce(parprivacyurl, ''),
        'preguntas',            jsonb_build_array(coalesce(parquestiontypes, '')),
        'urlSitio',             coalesce(parurlsite, ''),
        'nombreCampana',        coalesce(parcampaignname, ''),
        'fechaInicio',          parstartdate,
        'fechaFin',             parenddate,
        'nombreConjunto',       coalesce(paradsetname, ''),
        'presupuestoDiario',    coalesce(pardailybudget, ''),
        'paises',               jsonb_build_array(coalesce(paraudience, '')),
        'plataformas',          jsonb_build_array(coalesce(parplatforms, '')),
        'generos',              jsonb_build_array(coalesce(pargenders, '')),
        'intereses',            jsonb_build_array(coalesce(parinterests, '')),
        'comportamientos',      jsonb_build_array(coalesce(parbehaviors, '')),
        'idiomas',              jsonb_build_array(coalesce(parlanguages, '')),
        'regiones',             jsonb_build_array(coalesce(parregions, '')),
        'ciudades',             jsonb_build_array(coalesce(parcities, '')),
        'edadMinima',           parminage,
        'edadMaxima',           parmaxage,
        'puja',                 parbidamount,
        'nombreAnuncio',        coalesce(paradname, ''),
        'mensaje',              parmessage,
        'urlPagina',            coalesce(parfanpage, ''),
        -- encode() corta el Base64 cada 76 caracteres.
        'imagen',               translate(encode(coalesce(parimagedata, ''::bytea), 'base64'), E'\n', ''),
        'instagramActorId',     parinstagramactorid);

    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/meta/anuncios/crear', v_solicitud::text, 'application/json');
    EXCEPTION WHEN OTHERS THEN
        RETURN QUERY SELECT '-1', 'No se pudo contactar con la API de Meta: ' || SQLERRM;
        RETURN;
    END;

    IF v_respuesta.status = 200 THEN
        RETURN QUERY SELECT '0', v_respuesta.content::json ->> 'anuncioId';
        RETURN;
    END IF;

    RETURN QUERY SELECT '-1', crmmetamotivo(v_respuesta);
END;
$$;

COMMENT ON FUNCTION crmmetacrearanuncio(text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, integer, integer, integer, text, text, text, bytea, text) IS
    'Equivalente de MetaFacebookService.CreateFullCampaign que crea un anuncio de clientes potenciales en pausa a través del Endpoint POST .../meta/anuncios/crear de ApiLambda. Devuelve ok = ''0'' con el Id. del anuncio en okref u ok = ''-1'' con el motivo.';

-- La función hace POST al host configurado en Version2.ApiServiciosUrl.
-- Accesible para cualquier usuario (necesita SELECT sobre Version2). GRANT
-- explícito porque CREATE OR REPLACE conserva los permisos de una instalación
-- anterior que los hubiera revocado.
GRANT EXECUTE ON FUNCTION crmmetacrearanuncio(text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, text, integer, integer, integer, text, text, text, bytea, text) TO PUBLIC;

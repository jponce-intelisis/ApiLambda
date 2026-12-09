-- =============================================================================
-- crmgmailcorreoenvia: equivalente en PostgreSQL 18 de la función CLR
-- dbo.CRMGmailCorreoEnvia (CLR_GMAIL.GmailWorkspace.CorreoEnvia). En lugar de
-- llamar a la API de Gmail desde el servidor de base de datos, llama al Endpoint
-- de ApiLambda (POST .../correo/gmail/enviar).
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--   seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql (dbo.EncriptaCredenciales).
--   En Google Cloud: cuenta de servicio con clave JSON y la API de Gmail
--   habilitada en su proyecto. En la consola de administración de Google
--   Workspace: delegación de todo el dominio para el ID de cliente de la cuenta
--   con el alcance https://www.googleapis.com/auth/gmail.send. Esa delegación
--   permite enviar como cualquier usuario del dominio.
--
-- Diferencias con la función CLR:
--   - Sin parámetro de URL: el host del API se lee de Version2.ApiServiciosUrl
--     y se le agrega la ruta /api/correo/gmail/enviar. Si Version2 no tiene
--     registro o ApiServiciosUrl es NULL o está en blanco, la función lanza una
--     excepción sin llamar a la API.
--   - Credenciales (cuentaServicio, usuario) cifradas con dbo.EncriptaCredenciales
--     (pgp_sym_encrypt, AES-256) en el campo credentials (ADR-022).
--   - okref es un mensaje para el usuario final en lugar del JSON de Google. La
--     API valida la cuenta de servicio, el usuario y las direcciones antes de
--     pedir el token.
--   - Varios destinatarios separados por ';' o ',' (el CLR solo admitía lo que
--     aceptara la cabecera To, es decir ',').
--   - parcorreoorigen puede ser NULL o '': se usa parusuariogmail.
--   - Como en el CLR: un único correo para todos los destinatarios; un adjunto
--     sin contenido se ignora y uno sin nombre se llama Adjunto_<n> con la
--     extensión que indique su contenido (.pdf, .png, .jpg, .gif, .zip, .rar,
--     .mp4 o .bin).
--   - Los adjuntos no deben sumar más de 18 MB.
--   - El correo se envía aunque la transacción que llama haga ROLLBACK, y la
--     transacción queda abierta mientras la API responde.
--
-- Resultado (igual que el CLR):
--   ok = '',   okref = ''          Gmail aceptó el correo.
--   ok = '-1', okref = <motivo>    datos inválidos, cuenta de servicio rechazada,
--                                  envío rechazado o la API no respondió.
--
-- Ejemplo:
--   SELECT ok, okref
--     FROM crmgmailcorreoenvia(
--            :'cuenta_servicio_json', 'avisos@empresa.com',
--            'Avisos Empresa <avisos@empresa.com>', 'ana@cliente.com;luis@cliente.com',
--            'Asunto', '<p>Hola</p>',
--            parattach_name_1 => 'nota.txt', parattach_file_1 => convert_to('hola', 'UTF8'));
--
-- Se crea en el primer esquema del search_path; calificar el nombre si los
-- llamantes usan otro esquema (por ejemplo dbo.crmgmailcorreoenvia).
-- =============================================================================

-- Quita la versión anterior, que recibía la URL como primer parámetro; si no,
-- quedarían dos sobrecargas y las llamadas podrían ser ambiguas.
DROP FUNCTION IF EXISTS crmgmailcorreoenvia(text, text, text, text, text, text, text, text, bytea, text, bytea, text, bytea, text, bytea, text, bytea);

CREATE OR REPLACE FUNCTION crmgmailcorreoenvia(
    parserviciocuentajson text,
    parusuariogmail       text,
    parcorreoorigen       text,
    parcorreodestino      text,
    parasunto             text,
    parcuerpohtml         text,
    parattach_name_1      text  DEFAULT NULL,
    parattach_file_1      bytea DEFAULT NULL,
    parattach_name_2      text  DEFAULT NULL,
    parattach_file_2      bytea DEFAULT NULL,
    parattach_name_3      text  DEFAULT NULL,
    parattach_file_3      bytea DEFAULT NULL,
    parattach_name_4      text  DEFAULT NULL,
    parattach_file_4      bytea DEFAULT NULL,
    parattach_name_5      text  DEFAULT NULL,
    parattach_file_5      bytea DEFAULT NULL
)
RETURNS TABLE (ok text, okref text)
LANGUAGE plpgsql
VOLATILE
AS $$
DECLARE
    v_url_api_servicios text;
    v_credenciales      text;
    v_nombres   text[]  := ARRAY[parattach_name_1, parattach_name_2, parattach_name_3, parattach_name_4, parattach_name_5];
    v_archivos  bytea[] := ARRAY[parattach_file_1, parattach_file_2, parattach_file_3, parattach_file_4, parattach_file_5];
    v_adjuntos  jsonb   := '[]';
    v_solicitud jsonb;
    v_respuesta http_response;
    v_problema  json;  -- json y no jsonb: conserva el orden de los errores de la API.
BEGIN
    -- La API corta la solicitud a los 30 s (Resiliencia:TimeoutSolicitudSegundos) y
    -- responde 504; se espera un poco más para recibir esa respuesta. Se fija aquí y
    -- no con SET en la definición porque Aurora (sin superusuario) lo rechaza; rige
    -- hasta el fin de la transacción.
    PERFORM set_config('http.timeout_msec', '35000', true);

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
        'cuentaServicio', coalesce(parserviciocuentajson, ''),
        'usuario',        coalesce(parusuariogmail, '')));

    -- AgregarAdjunto del CLR: sin contenido se omite; el nombre vacío se envía
    -- nulo y la API lo genera según el contenido.
    FOR i IN 1..5 LOOP
        IF v_archivos[i] IS NOT NULL AND length(v_archivos[i]) > 0 THEN
            v_adjuntos := v_adjuntos || jsonb_build_array(jsonb_build_object(
                'nombre', nullif(btrim(v_nombres[i]), ''),
                -- encode() corta el Base64 cada 76 caracteres.
                'contenido', translate(encode(v_archivos[i], 'base64'), E'\n', '')));
        END IF;
    END LOOP;

    -- Los obligatorios nulos se envían como '' para que la API responda con sus
    -- mensajes de validación.
    v_solicitud := jsonb_build_object(
        'credentials', v_credenciales,
        'remitente',      coalesce(parcorreoorigen, ''),
        'para',           CASE WHEN parcorreodestino IS NULL THEN '[]'::jsonb ELSE jsonb_build_array(parcorreodestino) END,
        'asunto',         coalesce(parasunto, ''),
        'cuerpo',         coalesce(parcuerpohtml, ''),
        'adjuntos',       v_adjuntos);

    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/correo/gmail/enviar', v_solicitud::text, 'application/json');
    EXCEPTION WHEN OTHERS THEN
        RETURN QUERY SELECT '-1', 'No se pudo contactar con la API de correo: ' || SQLERRM;
        RETURN;
    END;

    IF v_respuesta.status = 200 THEN
        RETURN QUERY SELECT '', '';
        RETURN;
    END IF;

    -- 400 ValidationProblem (errors por campo), 502 ProblemDetails (detail) u otro
    -- estado (504 timeout, 503 saturación) con o sin cuerpo JSON.
    BEGIN
        v_problema := v_respuesta.content::json;
    EXCEPTION WHEN OTHERS THEN
        v_problema := NULL;
    END;

    RETURN QUERY SELECT '-1', coalesce(
        (SELECT string_agg(m.mensaje, ' ')
           FROM json_each(CASE WHEN json_typeof(v_problema -> 'errors') = 'object' THEN v_problema -> 'errors' END) AS e(campo, mensajes)
          CROSS JOIN LATERAL json_array_elements_text(e.mensajes) AS m(mensaje)),
        v_problema ->> 'detail',
        v_problema ->> 'title',
        CASE v_respuesta.status
            WHEN 504 THEN 'La API de correo tardó demasiado en responder; el correo pudo haberse enviado.'
            WHEN 503 THEN 'La API de correo está saturada. Intente de nuevo en unos minutos.'
            WHEN 413 THEN 'Los adjuntos superan el tamaño que admite la API de correo.'
            ELSE format('La API de correo respondió con el estado HTTP %s.', v_respuesta.status)
        END);
END;
$$;

COMMENT ON FUNCTION crmgmailcorreoenvia(text, text, text, text, text, text, text, bytea, text, bytea, text, bytea, text, bytea, text, bytea) IS
    'Equivalente de GmailWorkspace.CorreoEnvia que envía con la API de Gmail (cuenta de servicio con delegación de todo el dominio) a través del Endpoint POST .../correo/gmail/enviar de ApiLambda. Devuelve ok = '''' si se envió u ok = ''-1'' con el motivo en okref.';

-- La función hace POST al host configurado en Version2.ApiServiciosUrl.
-- Accesible para cualquier usuario (necesita SELECT sobre Version2). GRANT
-- explícito porque CREATE OR REPLACE conserva los permisos de una instalación
-- anterior que los hubiera revocado.
GRANT EXECUTE ON FUNCTION crmgmailcorreoenvia(text, text, text, text, text, text, text, bytea, text, bytea, text, bytea, text, bytea, text, bytea) TO PUBLIC;

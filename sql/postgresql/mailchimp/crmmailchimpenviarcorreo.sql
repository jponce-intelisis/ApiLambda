-- =============================================================================
-- crmmailchimpenviarcorreo: equivalente en PostgreSQL 18 de la función CLR
-- dbo.CRMMailchimpEnviarCorreo (CRMCLR.CRMMailchimpEnviarCorreo →
-- Auth.SendCampaingMailChimp → MailchimpCampaignService.SendCampaignAsync).
-- En lugar de llamar a Mailchimp desde el servidor de base de datos, llama al
-- Endpoint de ApiLambda POST .../mailchimp/campanas/enviar.
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--   seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql (dbo.EncriptaCredenciales).
--   En Mailchimp: una audiencia (se usa la primera de la cuenta, como el CLR)
--   con los campos FNAME y LNAME, y la dirección de respuesta en un dominio
--   verificado.
--
-- Parámetros: los mismos siete de dbo.CRMMailchimpEnviarCorreo, en el mismo orden
-- y con el mismo formato (paremail y parname separados por ';', emparejados por
-- posición).
--
-- Diferencias con la función CLR:
--   - Sin parámetro de URL: el host del API se lee de Version2.ApiServiciosUrl
--     y se le agrega la ruta /api/mailchimp/campanas/enviar. Si Version2 no tiene
--     registro o ApiServiciosUrl es NULL o está en blanco, la función lanza una
--     excepción sin llamar a la API.
--   - Credenciales (apiKey) cifradas con dbo.EncriptaCredenciales
--     (pgp_sym_encrypt, AES-256) en el campo credentials (ADR-022).
--   - Si Mailchimp no envía la campaña, devuelve error (el CLR devolvía éxito).
--     Si el segmento o la campaña ya se habían creado, okref lo indica al final.
--   - La API valida los datos antes de contactar a Mailchimp: asunto, nombre del
--     remitente, dirección de respuesta, HTML y formato de la API key
--     (<clave>-<centro de datos>) son obligatorios. El CLR enviaba
--     '<h1>Sin contenido</h1>' si parhtml venía vacío.
--   - Las direcciones inválidas, repetidas o rechazadas por Mailchimp (dadas de
--     baja, borradas por GDPR) se omiten y se envía a las demás; se emite un
--     WARNING con cada una. Si ninguna es válida, devuelve error.
--   - Un nombre ausente ya no provoca error (el CLR fallaba si había menos
--     nombres que correos). El apellido es todo lo que sigue a la primera palabra.
--   - En error ok es siempre -1 (el CLR devolvía el HResult de la excepción) y
--     okref es un mensaje para el usuario final en lugar de la pila de llamadas.
--   - La campaña se envía aunque la transacción que llama haga ROLLBACK, y la
--     transacción queda abierta mientras la API responde (hasta 2 minutos).
--
-- Resultado (igual que el CLR):
--   ok = NULL, okref = NULL     Mailchimp aceptó el envío de la campaña.
--   ok = -1,   okref = <motivo> datos inválidos, API key rechazada, fallo de un
--                               paso o la API no respondió.
--
-- Ejemplo:
--   SELECT ok, okref
--     FROM crmmailchimpenviarcorreo(
--            'Promoción de noviembre', 'Notificaciones CRM', 'avisos@empresa.com',
--            'ana@cliente.com;luis@cliente.com', 'Ana López;Luis Pérez',
--            '<h1>Hola</h1>', :'mailchimp_api_key');
--
-- Se crea en el primer esquema del search_path; calificar el nombre si los
-- llamantes usan otro esquema (por ejemplo dbo.crmmailchimpenviarcorreo).
-- =============================================================================

-- Quita la versión anterior, que recibía la URL como primer parámetro; si no,
-- quedarían dos sobrecargas y las llamadas podrían ser ambiguas.
DROP FUNCTION IF EXISTS crmmailchimpenviarcorreo(text, text, text, text, text, text, text, text);

CREATE OR REPLACE FUNCTION crmmailchimpenviarcorreo(
    parsubject  text,
    parfromname text,
    parreplyto  text,
    paremail    text,
    parname     text,
    parhtml     text,
    parapikey   text
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
VOLATILE
AS $$
DECLARE
    v_url_api_servicios text;
    v_credenciales      text;
    v_respuesta http_response;
    v_cuerpo    json;  -- json y no jsonb: conserva el orden de los errores de la API.
    v_omitido   json;
    v_creados   text;
BEGIN
    -- El Endpoint usa la política OperacionLarga
    -- (Resiliencia:TimeoutOperacionLargaSegundos, 120 s) porque registra un contacto
    -- por destinatario; se espera un poco más para recibir su 504. Se fija aquí y no
    -- con SET en la definición porque Aurora (sin superusuario) lo rechaza; rige hasta
    -- el fin de la transacción.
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
        'apiKey', coalesce(parapikey, '')));

    -- Los nulos se envían como '' para que la API responda con sus mensajes de validación.
    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/mailchimp/campanas/enviar', jsonb_build_object(
            'subject',  coalesce(parsubject, ''),
            'fromName', coalesce(parfromname, ''),
            'replyTo',  coalesce(parreplyto, ''),
            'email',    coalesce(paremail, ''),
            'name',     coalesce(parname, ''),
            'html',     coalesce(parhtml, ''),
            'credentials', v_credenciales)::text, 'application/json');
    EXCEPTION WHEN OTHERS THEN
        RETURN QUERY SELECT -1, 'No se pudo contactar con la API de Mailchimp: ' || SQLERRM;
        RETURN;
    END;

    BEGIN
        v_cuerpo := v_respuesta.content::json;
    EXCEPTION WHEN OTHERS THEN
        v_cuerpo := NULL;
    END;

    IF v_respuesta.status = 200 THEN
        FOR v_omitido IN SELECT * FROM json_array_elements(coalesce(v_cuerpo -> 'omitidos', '[]'::json)) LOOP
            RAISE WARNING 'crmmailchimpenviarcorreo: no se envió a %: %', v_omitido ->> 'email', v_omitido ->> 'motivo';
        END LOOP;

        RETURN QUERY SELECT NULL::integer, NULL::text;
        RETURN;
    END IF;

    -- 502: objetos que quedaron en Mailchimp (segmento y campaña en borrador).
    SELECT string_agg(format('%s %s', c.clave, c.valor), ', ')
      INTO v_creados
      FROM json_each_text(CASE WHEN json_typeof(v_cuerpo -> 'creados') = 'object' THEN v_cuerpo -> 'creados' END) AS c(clave, valor);

    -- 400 ValidationProblem (errors por campo), 502 ProblemDetails (detail) u otro
    -- estado (504 timeout, 503 saturación) con o sin cuerpo JSON.
    RETURN QUERY SELECT -1, coalesce(
        (SELECT string_agg(m.mensaje, ' ')
           FROM json_each(CASE WHEN json_typeof(v_cuerpo -> 'errors') = 'object' THEN v_cuerpo -> 'errors' END) AS e(campo, mensajes)
          CROSS JOIN LATERAL json_array_elements_text(e.mensajes) AS m(mensaje)),
        v_cuerpo ->> 'detail',
        v_cuerpo ->> 'title',
        CASE v_respuesta.status
            WHEN 504 THEN 'La API de Mailchimp tardó demasiado en responder; revise en Mailchimp si la campaña se envió.'
            WHEN 503 THEN 'La API de Mailchimp está saturada. Intente de nuevo en unos minutos.'
            ELSE format('La API de Mailchimp respondió con el estado HTTP %s.', v_respuesta.status)
        END)
        -- format() convierte NULL en '', por eso el CASE.
        || CASE WHEN v_creados IS NULL THEN '' ELSE format(' (Creado en Mailchimp: %s.)', v_creados) END;
END;
$$;

COMMENT ON FUNCTION crmmailchimpenviarcorreo(text, text, text, text, text, text, text) IS
    'Equivalente de dbo.CRMMailchimpEnviarCorreo (MailchimpCampaignService.SendCampaignAsync) a través del Endpoint POST .../mailchimp/campanas/enviar de ApiLambda. Devuelve ok = NULL si Mailchimp envió la campaña u ok = -1 con el motivo en okref; los destinatarios omitidos se emiten como WARNING.';

-- La función hace POST al host configurado en Version2.ApiServiciosUrl.
-- Accesible para cualquier usuario (necesita SELECT sobre Version2). GRANT
-- explícito porque CREATE OR REPLACE conserva los permisos de una instalación
-- anterior que los hubiera revocado.
GRANT EXECUTE ON FUNCTION crmmailchimpenviarcorreo(text, text, text, text, text, text, text) TO PUBLIC;

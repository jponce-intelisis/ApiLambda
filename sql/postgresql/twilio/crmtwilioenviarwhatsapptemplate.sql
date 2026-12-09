-- =============================================================================
-- crmtwilioenviarwhatsapptemplate: equivalente en PostgreSQL 18 de la función CLR
-- dbo.CRMTwilioEnviarWhatsappTemplate (CRMCLR.CRMTwilioEnviarWhatsappTemplate →
-- Auth.SendCampaingTwilioWhatsappTemplate →
-- TwilioWhatsappService.SendWhatsappTemplateMessage). Llama al Endpoint de
-- ApiLambda POST .../twilio/whatsapp/plantilla/enviar.
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--   seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql (dbo.EncriptaCredenciales).
--   Ejecutar antes crmtwiliomotivo.sql.
--   Plantilla aprobada por WhatsApp en Twilio Content (Content SID HX...).
--
-- Parámetros: los mismos seis de dbo.CRMTwilioEnviarWhatsappTemplate, en el mismo
-- orden.
--   parto: celular de México de 10 dígitos, con o sin 52/521/+52 y separadores; se
--         envía como +521 + 10 dígitos, igual que el CLR.
--   parvariablesjson: objeto JSON, por ejemplo '{"1":"Alfredo","2":"FOLIO-123"}';
--         opcional. Los números se envían como texto.
--
-- Diferencias con la función CLR:
--   - Sin parámetro de URL: el host del API se lee de Version2.ApiServiciosUrl
--     y se le agrega la ruta /api/twilio/whatsapp/plantilla/enviar. Si Version2 no tiene
--     registro o ApiServiciosUrl es NULL o está en blanco, la función lanza una
--     excepción sin llamar a la API.
--   - Credenciales (accountSid, authToken) cifradas con dbo.EncriptaCredenciales
--     (pgp_sym_encrypt, AES-256) en el campo credentials (ADR-022).
--   - Se validan el formato del Content SID, del Account SID y del número de origen
--     antes de contactar a Twilio. Un número de 10 dígitos que empieza con 52 ya no
--     se recorta (el CLR quitaba siempre el 52 y lo rechazaba).
--   - El mensaje se envía aunque la transacción que llama haga ROLLBACK.
--
-- Resultado (igual que el CLR):
--   ok = 0,  okref = NULL      Twilio aceptó el mensaje (no garantiza la entrega).
--   ok = -1, okref = <motivo>  datos inválidos, Twilio lo rechazó o la API no respondió.
--
-- Ejemplo:
--   SELECT ok, okref
--     FROM crmtwilioenviarwhatsapptemplate(
--            'AC0123456789abcdef0123456789abcdef', :'auth_token',
--            '+14155238886', '55 1234 5678', 'HX0123456789abcdef0123456789abcdef',
--            '{"1":"Alfredo","2":"FOLIO-123"}');
-- =============================================================================

-- Quita la versión anterior, que recibía la URL como primer parámetro; si no,
-- quedarían dos sobrecargas y las llamadas podrían ser ambiguas.
DROP FUNCTION IF EXISTS crmtwilioenviarwhatsapptemplate(text, text, text, text, text, text, text);

CREATE OR REPLACE FUNCTION crmtwilioenviarwhatsapptemplate(
    paraccountsid    text,
    parauthtoken     text,
    parfromnumber    text,
    parto            text,
    parcontentsid    text,
    parvariablesjson text
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
VOLATILE
AS $$
DECLARE
    v_url_api_servicios text;
    v_credenciales      text;
    v_respuesta http_response;
BEGIN
    -- La API corta la solicitud a los 30 s (Resiliencia:TimeoutSolicitudSegundos). Se
    -- fija aquí y no con SET en la definición porque Aurora (sin superusuario) lo
    -- rechaza; rige hasta el fin de la transacción.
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
        'accountSid', coalesce(paraccountsid, ''),
        'authToken',  coalesce(parauthtoken, '')));

    -- parvariablesjson viaja como texto; la API lo valida y lo normaliza.
    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/twilio/whatsapp/plantilla/enviar', jsonb_build_object(
            'credentials', v_credenciales,
            'fromNumber',    coalesce(parfromnumber, ''),
            'to',            coalesce(parto, ''),
            'contentSid',    coalesce(parcontentsid, ''),
            'variablesJson', parvariablesjson)::text, 'application/json');
    EXCEPTION WHEN OTHERS THEN
        RETURN QUERY SELECT -1, 'No se pudo contactar con la API de Twilio: ' || SQLERRM;
        RETURN;
    END;

    IF v_respuesta.status = 200 THEN
        RETURN QUERY SELECT 0, NULL::text;
        RETURN;
    END IF;

    RETURN QUERY SELECT -1, crmtwiliomotivo(v_respuesta);
END;
$$;

COMMENT ON FUNCTION crmtwilioenviarwhatsapptemplate(text, text, text, text, text, text) IS
    'Equivalente de dbo.CRMTwilioEnviarWhatsappTemplate a través del Endpoint POST .../twilio/whatsapp/plantilla/enviar de ApiLambda. Devuelve ok = 0 si Twilio aceptó la plantilla u ok = -1 con el motivo en okref.';

-- La función hace POST al host configurado en Version2.ApiServiciosUrl.
-- Accesible para cualquier usuario (necesita SELECT sobre Version2). GRANT
-- explícito porque CREATE OR REPLACE conserva los permisos de una instalación
-- anterior que los hubiera revocado.
GRANT EXECUTE ON FUNCTION crmtwilioenviarwhatsapptemplate(text, text, text, text, text, text) TO PUBLIC;

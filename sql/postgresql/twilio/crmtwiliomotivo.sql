-- =============================================================================
-- crmtwiliomotivo: función auxiliar de crmtwilioenviarsms, crmtwilioenviarwhatsapp
-- y crmtwilioenviarwhatsapptemplate. Convierte una respuesta de error de los
-- Endpoints /api/twilio/... de ApiLambda en un mensaje para el usuario final.
-- Ejecutar este archivo antes que los demás de esta carpeta.
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--
-- Respuestas que interpreta:
--   400 ValidationProblem: une los mensajes de "errors" en el orden de la API.
--   502 ProblemDetails: "detail" (motivo de Twilio).
--   Otro estado (504 timeout, 503 saturación) con o sin cuerpo JSON.
-- =============================================================================

CREATE OR REPLACE FUNCTION crmtwiliomotivo(p_respuesta http_response)
RETURNS text
LANGUAGE plpgsql
IMMUTABLE
AS $$
DECLARE
    v_problema json;  -- json y no jsonb: conserva el orden de los errores de la API.
BEGIN
    BEGIN
        v_problema := p_respuesta.content::json;
    EXCEPTION WHEN OTHERS THEN
        v_problema := NULL;
    END;

    RETURN coalesce(
        (SELECT string_agg(m.mensaje, ' ')
           FROM json_each(CASE WHEN json_typeof(v_problema -> 'errors') = 'object' THEN v_problema -> 'errors' END) AS e(campo, mensajes)
          CROSS JOIN LATERAL json_array_elements_text(e.mensajes) AS m(mensaje)),
        v_problema ->> 'detail',
        v_problema ->> 'title',
        CASE p_respuesta.status
            WHEN 504 THEN 'La API de Twilio tardó demasiado en responder; revise en Twilio si el mensaje se envió.'
            WHEN 503 THEN 'La API de Twilio está saturada. Intente de nuevo en unos minutos.'
            ELSE format('La API de Twilio respondió con el estado HTTP %s.', p_respuesta.status)
        END);
END;
$$;

COMMENT ON FUNCTION crmtwiliomotivo(http_response) IS
    'Mensaje para el usuario final a partir de una respuesta de error (400, 502, 504...) de los Endpoints de Twilio de ApiLambda. La usan las funciones crmtwilio*.';

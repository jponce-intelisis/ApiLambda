-- =============================================================================
-- crmmetamotivo: función auxiliar de las funciones crmmeta* (anuncios de Meta).
-- Convierte una respuesta de error de los Endpoints /api/meta/anuncios/... de
-- ApiLambda en un mensaje para el usuario final. Ejecutar este archivo antes que
-- crmmetacrearanuncio.sql, crmmetaverestatusanuncio.sql,
-- crmmetaactualizarestatusanuncio.sql y crmmetaobtenerprospectos.sql.
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--
-- Respuestas que interpreta:
--   400 ValidationProblem: une los mensajes de "errors" en el orden de la API.
--   502 ProblemDetails: "detail" (motivo de Meta; si el anuncio quedó a medias,
--       incluye qué objetos ya se habían creado).
--   Otro estado (504 timeout, 503 saturación) con o sin cuerpo JSON.
-- =============================================================================

CREATE OR REPLACE FUNCTION crmmetamotivo(p_respuesta http_response)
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
            WHEN 504 THEN 'La API tardó demasiado en responder; revise en el Administrador de anuncios si la operación se completó.'
            WHEN 503 THEN 'La API está saturada. Intente de nuevo en unos minutos.'
            WHEN 413 THEN 'La imagen supera el tamaño que admite la API.'
            ELSE format('La API respondió con el estado HTTP %s.', p_respuesta.status)
        END);
END;
$$;

COMMENT ON FUNCTION crmmetamotivo(http_response) IS
    'Mensaje para el usuario final a partir de una respuesta de error (400, 502, 504...) de los Endpoints de Meta de ApiLambda. La usan las funciones crmmeta*.';

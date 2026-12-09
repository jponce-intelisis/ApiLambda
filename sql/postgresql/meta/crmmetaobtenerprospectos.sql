-- =============================================================================
-- crmmetaobtenerprospectos: equivalente en PostgreSQL 18 de la función CLR
-- dbo.CRMMetaObtenerProspectos (CLR_Meta.MetaFacebookService.CRMGetLeadsByAdId_KV).
-- Llama al Endpoint de ApiLambda POST .../meta/anuncios/prospectos/consultar y
-- devuelve una fila por campo y valor de cada prospecto (lead).
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--   seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql (dbo.EncriptaCredenciales).
--   Ejecutar antes crmmetamotivo.sql.
--   El access token necesita el permiso leads_retrieval.
--
-- Diferencias con la función CLR:
--   - Sin parámetro de URL: el host del API se lee de Version2.ApiServiciosUrl
--     y se le agrega la ruta /api/meta/anuncios/prospectos/consultar. Si Version2 no tiene
--     registro o ApiServiciosUrl es NULL o está en blanco, la función lanza una
--     excepción sin llamar a la API.
--   - Credenciales (accessToken) cifradas con dbo.EncriptaCredenciales
--     (pgp_sym_encrypt, AES-256) en el campo credentials (ADR-022).
--   - Como en el CLR, si hay un error o el anuncio no tiene prospectos se
--     devuelve una sola fila con todas las columnas vacías. Además, en caso de
--     error se emite un WARNING con el motivo (visible en el log y en psql).
--   - parpageid y paradaccountid se conservan por compatibilidad.
--
-- Columnas (igual que el CLR): campid (Id. del anuncio), prospectoid,
-- fechacreacion (ISO 8601 de Meta), campo (full_name, email, phone...), valor
-- y plataforma (Facebook, Instagram, Messenger, Whatsapp).
--
-- Ejemplo:
--   SELECT *
--     FROM crmmetaobtenerprospectos(
--            :'access_token', '721071717752517', '1310718230798493', '120236000000000000')
--    WHERE prospectoid <> '';
-- =============================================================================

-- Quita la versión anterior, que recibía la URL como primer parámetro; si no,
-- quedarían dos sobrecargas y las llamadas podrían ser ambiguas.
DROP FUNCTION IF EXISTS crmmetaobtenerprospectos(text, text, text, text, text);

CREATE OR REPLACE FUNCTION crmmetaobtenerprospectos(
    paraccesstoken text,
    parpageid      text,
    paradaccountid text,
    paradid        text
)
RETURNS TABLE (campid text, prospectoid text, fechacreacion text, campo text, valor text, plataforma text)
LANGUAGE plpgsql
VOLATILE
AS $$
DECLARE
    v_url_api_servicios text;
    v_credenciales      text;
    v_respuesta http_response;
    v_motivo    text;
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
        'accessToken', coalesce(paraccesstoken, '')));

    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/meta/anuncios/prospectos/consultar', jsonb_build_object(
            'credentials', v_credenciales,
            'anuncioId',   coalesce(paradid, ''),
            'pageId',      parpageid,
            'adAccountId', paradaccountid)::text, 'application/json');
    EXCEPTION WHEN OTHERS THEN
        v_motivo := 'No se pudo contactar con la API de Meta: ' || SQLERRM;
    END;

    IF v_motivo IS NULL AND v_respuesta.status = 200 THEN
        RETURN QUERY
            SELECT c ->> 'campId', c ->> 'prospectoId', c ->> 'fechaCreacion', c ->> 'campo', c ->> 'valor', c ->> 'plataforma'
              FROM json_array_elements(v_respuesta.content::json -> 'campos') AS e(c);
        IF FOUND THEN
            RETURN;
        END IF;
    ELSE
        v_motivo := coalesce(v_motivo, crmmetamotivo(v_respuesta));
        RAISE WARNING 'crmmetaobtenerprospectos: %', v_motivo;
    END IF;

    -- Sin prospectos o con error: una fila vacía, como el CLR.
    RETURN QUERY SELECT '', '', '', '', '', '';
END;
$$;

COMMENT ON FUNCTION crmmetaobtenerprospectos(text, text, text, text) IS
    'Equivalente de MetaFacebookService.CRMGetLeadsByAdId_KV a través del Endpoint POST .../meta/anuncios/prospectos/consultar de ApiLambda. Una fila por campo y valor; una fila vacía si no hay prospectos o hubo un error (el motivo se emite como WARNING).';

-- La función hace POST al host configurado en Version2.ApiServiciosUrl.
-- Accesible para cualquier usuario (necesita SELECT sobre Version2). GRANT
-- explícito porque CREATE OR REPLACE conserva los permisos de una instalación
-- anterior que los hubiera revocado.
GRANT EXECUTE ON FUNCTION crmmetaobtenerprospectos(text, text, text, text) TO PUBLIC;

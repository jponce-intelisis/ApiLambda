-- =============================================================================
-- crmmetaactualizarestatusanuncio: equivalente en PostgreSQL 18 de la función CLR
-- dbo.CRMMetaActualizarEstatusAnuncio
-- (CLR_Meta.MetaFacebookService.ChangeStatusCampaign). Llama al Endpoint de
-- ApiLambda POST .../meta/anuncios/estatus/actualizar.
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--   seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql (dbo.EncriptaCredenciales).
--   Ejecutar antes crmmetamotivo.sql.
--
-- Diferencias con la función CLR:
--   - Sin parámetro de URL: el host del API se lee de Version2.ApiServiciosUrl
--     y se le agrega la ruta /api/meta/anuncios/estatus/actualizar. Si Version2 no tiene
--     registro o ApiServiciosUrl es NULL o está en blanco, la función lanza una
--     excepción sin llamar a la API.
--   - Credenciales (accessToken) cifradas con dbo.EncriptaCredenciales
--     (pgp_sym_encrypt, AES-256) en el campo credentials (ADR-022).
--   - parestatus solo admite ACTIVE, PAUSED, ARCHIVED o DELETED (sin distinguir
--     mayúsculas); otro valor se rechaza sin llamar a Meta.
--   - parpageid y paradaccountid se conservan por compatibilidad; Meta no los
--     necesita para cambiar el estatus.
--   - El cambio se aplica en Meta aunque la transacción que llama haga ROLLBACK.
--
-- Resultado (igual que el CLR):
--   ok = '0',  okref = <estatus aplicado>   por ejemplo 'PAUSED'.
--   ok = '-1', okref = <motivo>             datos inválidos, Meta rechazó el cambio
--                                           o la API no respondió.
--
-- Ejemplo:
--   SELECT ok, okref
--     FROM crmmetaactualizarestatusanuncio(
--            :'access_token', '721071717752517', '1310718230798493', '120236000000000000', 'ACTIVE');
-- =============================================================================

-- Quita la versión anterior, que recibía la URL como primer parámetro; si no,
-- quedarían dos sobrecargas y las llamadas podrían ser ambiguas.
DROP FUNCTION IF EXISTS crmmetaactualizarestatusanuncio(text, text, text, text, text, text);

CREATE OR REPLACE FUNCTION crmmetaactualizarestatusanuncio(
    paraccesstoken text,
    parpageid      text,
    paradaccountid text,
    parcampaignid  text,
    parestatus     text
)
RETURNS TABLE (ok text, okref text)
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
        'accessToken', coalesce(paraccesstoken, '')));

    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/meta/anuncios/estatus/actualizar', jsonb_build_object(
            'credentials', v_credenciales,
            'anuncioId',   coalesce(parcampaignid, ''),
            'estatus',     coalesce(parestatus, ''),
            'pageId',      parpageid,
            'adAccountId', paradaccountid)::text, 'application/json');
    EXCEPTION WHEN OTHERS THEN
        RETURN QUERY SELECT '-1', 'No se pudo contactar con la API de Meta: ' || SQLERRM;
        RETURN;
    END;

    IF v_respuesta.status = 200 THEN
        RETURN QUERY SELECT '0', v_respuesta.content::json ->> 'estatus';
        RETURN;
    END IF;

    RETURN QUERY SELECT '-1', crmmetamotivo(v_respuesta);
END;
$$;

COMMENT ON FUNCTION crmmetaactualizarestatusanuncio(text, text, text, text, text) IS
    'Equivalente de MetaFacebookService.ChangeStatusCampaign a través del Endpoint POST .../meta/anuncios/estatus/actualizar de ApiLambda. Devuelve ok = ''0'' con el estatus aplicado u ok = ''-1'' con el motivo.';

-- La función hace POST al host configurado en Version2.ApiServiciosUrl.
-- Accesible para cualquier usuario (necesita SELECT sobre Version2). GRANT
-- explícito porque CREATE OR REPLACE conserva los permisos de una instalación
-- anterior que los hubiera revocado.
GRANT EXECUTE ON FUNCTION crmmetaactualizarestatusanuncio(text, text, text, text, text) TO PUBLIC;

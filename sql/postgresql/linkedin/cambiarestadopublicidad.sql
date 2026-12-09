-- =============================================================================
-- cambiarestadopublicidad: equivalente en PostgreSQL 18 de la función CLR
-- dbo.CambiarEstadoPublicidad (LinkedinFn.CambiarEstadoPublicidad). Llama al
-- Endpoint de ApiLambda POST .../linkedin/campanas/estado/cambiar, que activa
-- (paractivar = true -> ACTIVE) o pausa (false -> PAUSED) en cascada el grupo de
-- campañas, la campaña y sus creatives.
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--   seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql (dbo.EncriptaCredenciales).
--   Ejecutar antes linkedinmotivo.sql.
--
-- Reglas (las del CLR):
--   - Si ya está en el estado pedido devuelve éxito sin enviar cambios.
--   - COMPLETED / CANCELED / ARCHIVED -> error (LinkedIn ya no permite cambios).
--   - Activar con la fecha de fin vencida -> error.
--   - Activar empieza a consumir presupuesto real en cuanto LinkedIn aprueba el
--     anuncio; el estado se consulta con getcampaignstatus.
--
-- Diferencias con la función CLR:
--   - Sin parámetro de URL: el host del API se lee de Version2.ApiServiciosUrl
--     y se le agrega la ruta /api/linkedin/campanas/estado/cambiar. Si Version2 no tiene
--     registro o ApiServiciosUrl es NULL o está en blanco, la función lanza una
--     excepción sin llamar a la API.
--   - Credenciales (clientId, clientSecret, refreshToken) cifradas con dbo.EncriptaCredenciales
--     (pgp_sym_encrypt, AES-256) en el campo credentials (ADR-022).
--   - parcuentapublicitariaid y parcampaignurn aceptan el número o el URN
--     (urn:li:sponsoredAccount:N, urn:li:sponsoredCampaign:N).
--   - La bitácora detallada de cada paso la devuelve el Endpoint, no esta función.
--
-- Resultado (igual que el CLR):
--   ok = '0',  okref = ''        estado aplicado (o ya estaba en el pedido).
--   ok = '-1', okref = <motivo>  datos inválidos, LinkedIn rechazó el cambio o la
--                                API no respondió.
--
-- Ejemplo:
--   SELECT ok, okref
--     FROM cambiarestadopublicidad(
--            :'client_id', :'client_secret', :'refresh_token', NULL,
--            '512345678', '929623786', false);
-- =============================================================================

-- Quita la versión anterior, que recibía la URL como primer parámetro; si no,
-- quedarían dos sobrecargas y las llamadas podrían ser ambiguas.
DROP FUNCTION IF EXISTS cambiarestadopublicidad(text, text, text, text, text, text, text, boolean);

CREATE OR REPLACE FUNCTION cambiarestadopublicidad(
    parclientid             text,
    parclientsecret         text,
    parrefreshtoken         text,
    parversion              text,
    parcuentapublicitariaid text,
    parcampaignurn          text,
    paractivar              boolean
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
    -- La API corta esta operación a los 120 s
    -- (Resiliencia:TimeoutOperacionLargaSegundos). Se fija aquí y no con SET en la
    -- definición porque Aurora (sin superusuario) lo rechaza; rige hasta el fin de la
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

    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/linkedin/campanas/estado/cambiar', jsonb_build_object(
            'credentials', v_credenciales,
            'version',              parversion,
            'cuentaPublicitariaId', coalesce(parcuentapublicitariaid, ''),
            'campaignUrn',          coalesce(parcampaignurn, ''),
            'activar',              paractivar)::text, 'application/json');
    EXCEPTION WHEN OTHERS THEN
        RETURN QUERY SELECT '-1', 'No se pudo contactar con la API de LinkedIn: ' || SQLERRM;
        RETURN;
    END;

    IF v_respuesta.status = 200 THEN
        RETURN QUERY SELECT '0', '';
        RETURN;
    END IF;

    RETURN QUERY SELECT '-1', linkedinmotivo(v_respuesta);
END;
$$;

COMMENT ON FUNCTION cambiarestadopublicidad(text, text, text, text, text, text, boolean) IS
    'Equivalente de LinkedinFn.CambiarEstadoPublicidad que activa o pausa una publicidad de LinkedIn a través del Endpoint POST .../linkedin/campanas/estado/cambiar de ApiLambda. Devuelve ok = ''0'' u ok = ''-1'' con el motivo en okref.';

-- Accesible para cualquier usuario (necesita SELECT sobre Version2). GRANT
-- explícito porque CREATE OR REPLACE conserva los permisos de una instalación
-- anterior que los hubiera revocado.
GRANT EXECUTE ON FUNCTION cambiarestadopublicidad(text, text, text, text, text, text, boolean) TO PUBLIC;

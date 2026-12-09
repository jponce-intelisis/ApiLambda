-- =============================================================================
-- getcampaignstatus: equivalente en PostgreSQL 18 de la función CLR
-- dbo.GetCampaignStatus (LinkedinFn.GetCampaignStatus). Llama al Endpoint de
-- ApiLambda POST .../linkedin/campanas/estado/consultar.
--
-- Requisitos:
--   CREATE EXTENSION IF NOT EXISTS http;   -- pgsql-http 1.5 o superior
--   seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql (dbo.EncriptaCredenciales).
--   Ejecutar antes linkedinmotivo.sql.
--
-- Diferencias con la función CLR:
--   - Sin parámetro de URL: el host del API se lee de Version2.ApiServiciosUrl
--     y se le agrega la ruta /api/linkedin/campanas/estado/consultar. Si Version2 no tiene
--     registro o ApiServiciosUrl es NULL o está en blanco, la función lanza una
--     excepción sin llamar a la API.
--   - Credenciales (clientId, clientSecret, refreshToken) cifradas con dbo.EncriptaCredenciales
--     (pgp_sym_encrypt, AES-256) en el campo credentials (ADR-022).
--   - paraccountid y parcampaignurn aceptan el número o el URN.
--
-- Resultado (una fila, igual que el CLR):
--   ok = '0',  okref = '' y los datos de la campaña con los textos en español
--              (estado 'Activa', entrega 'Publicándose'...). Un código que no
--              está en el catálogo se devuelve tal cual. fechainicio y fechafin
--              en UTC; NULL si LinkedIn no las informa.
--   ok = '-1', okref = <motivo>, columnas de texto '' y numéricas/fechas NULL.
--
-- Ejemplo:
--   SELECT *
--     FROM getcampaignstatus(
--            :'client_id', :'client_secret', :'refresh_token', NULL,
--            '512345678', '929623786');
-- =============================================================================

-- Quita la versión anterior, que recibía la URL como primer parámetro; si no,
-- quedarían dos sobrecargas y las llamadas podrían ser ambiguas.
DROP FUNCTION IF EXISTS getcampaignstatus(text, text, text, text, text, text, text);

CREATE OR REPLACE FUNCTION getcampaignstatus(
    parclientid     text,
    parclientsecret text,
    parrefreshtoken text,
    parversion      text,
    paraccountid    text,
    parcampaignurn  text
)
RETURNS TABLE (
    ok                 text,
    okref              text,
    idcampania         text,
    nombre             text,
    estado             text,
    entrega            text,
    objetivo           text,
    tipoanuncio        text,
    tipocosto          text,
    presupuestodiario  numeric(18, 4),
    presupuestototal   numeric(18, 4),
    moneda             text,
    fechainicio        timestamp,
    fechafin           timestamp
)
LANGUAGE plpgsql
VOLATILE
AS $$
DECLARE
    v_url_api_servicios text;
    v_credenciales      text;
    v_respuesta http_response;
    v_campana   json;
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
        'clientId',     coalesce(parclientid, ''),
        'clientSecret', coalesce(parclientsecret, ''),
        'refreshToken', coalesce(parrefreshtoken, '')));

    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/linkedin/campanas/estado/consultar', jsonb_build_object(
            'credentials', v_credenciales,
            'version',      parversion,
            'accountId',    coalesce(paraccountid, ''),
            'campaignUrn',  coalesce(parcampaignurn, ''))::text, 'application/json');
        IF v_respuesta.status <> 200 THEN
            v_motivo := linkedinmotivo(v_respuesta);
        END IF;
    EXCEPTION WHEN OTHERS THEN
        v_motivo := 'No se pudo contactar con la API de LinkedIn: ' || SQLERRM;
    END;

    IF v_motivo IS NOT NULL THEN
        RETURN QUERY SELECT '-1', v_motivo, '', '', '', '', '', '', '',
            NULL::numeric(18, 4), NULL::numeric(18, 4), '', NULL::timestamp, NULL::timestamp;
        RETURN;
    END IF;

    v_campana := v_respuesta.content::json;

    -- La API devuelve las fechas en UTC con 'Z'; se convierten a timestamp UTC.
    RETURN QUERY SELECT
        '0',
        '',
        coalesce(v_campana ->> 'idCampania', ''),
        coalesce(v_campana ->> 'nombre', ''),
        coalesce(v_campana ->> 'estado', ''),
        coalesce(v_campana ->> 'entrega', ''),
        coalesce(v_campana ->> 'objetivo', ''),
        coalesce(v_campana ->> 'tipoAnuncio', ''),
        coalesce(v_campana ->> 'tipoCosto', ''),
        (v_campana ->> 'presupuestoDiario')::numeric(18, 4),
        (v_campana ->> 'presupuestoTotal')::numeric(18, 4),
        coalesce(v_campana ->> 'moneda', ''),
        ((v_campana ->> 'fechaInicio')::timestamptz AT TIME ZONE 'UTC')::timestamp,
        ((v_campana ->> 'fechaFin')::timestamptz AT TIME ZONE 'UTC')::timestamp;
END;
$$;

COMMENT ON FUNCTION getcampaignstatus(text, text, text, text, text, text) IS
    'Equivalente de LinkedinFn.GetCampaignStatus a través del Endpoint POST .../linkedin/campanas/estado/consultar de ApiLambda. Devuelve ok = ''0'' con los datos de la campaña en español u ok = ''-1'' con el motivo en okref.';

-- Accesible para cualquier usuario (necesita SELECT sobre Version2). GRANT
-- explícito porque CREATE OR REPLACE conserva los permisos de una instalación
-- anterior que los hubiera revocado.
GRANT EXECUTE ON FUNCTION getcampaignstatus(text, text, text, text, text, text) TO PUBLIC;

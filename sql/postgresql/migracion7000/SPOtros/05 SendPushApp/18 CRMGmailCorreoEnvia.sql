-- =============================================
-- Migración: SQL Server → PostgreSQL
-- Objeto original: dbo.CRMGmailCorreoEnvia (FUNCTION CLR)
-- Ensamblado CLR original: [CLRCRM].[CLR_GMAIL.GmailWorkspace].[CorreoEnvia]
-- =============================================
-- Advertencias detectadas:
--   Esta función es una función CLR (EXTERNAL NAME) que ejecuta código .NET.
--   PostgreSQL NO soporta ensamblados CLR/.NET.
--   El envío se delega a la capa de aplicación: la función llama a ApiLambda
--   (POST /api/correo/gmail/enviar) con la extensión pgsql-http. Ver la sección
--   «Implementación» antes de la función.
-- Secciones comentadas: Ninguna.
-- Observaciones relevantes:
--   nvarchar(max) → text
--   varbinary(max) → bytea
--   La firma se preserva exactamente para mantener compatibilidad con llamadores existentes.
-- =============================================

-- =============================================
-- Implementación (2026-12-08) — reemplaza la función stub
-- En lugar de llamar a la API de Gmail desde el servidor de base de datos,
-- llama al Endpoint POST <ApiServiciosUrl>/api/correo/gmail/enviar de ApiLambda.
-- Mismo orden de parámetros que [CLR_GMAIL.GmailWorkspace].[CorreoEnvia]
-- (los SP la llaman por posición).
--
-- Requisitos:
--   - Extensión http (pgsql-http 1.5 o superior): http_post, http_response.
--   - dbo.EncriptaCredenciales(jsonb) (cifrado de credenciales, pgcrypto).
--   - dbo.version2.apiserviciosurl con el host del API (https://host/). Si
--     Version2 no tiene registro o la URL está vacía, la función lanza una
--     excepción sin llamar a la API.
--   - Quien llama necesita SELECT sobre dbo.version2.
--   - En Google: cuenta de servicio con la API de Gmail habilitada y delegación
--     de todo el dominio con el alcance https://www.googleapis.com/auth/gmail.send.
--
-- Diferencias con la función CLR:
--   - Las credenciales viajan cifradas (pgp_sym_encrypt, AES-256) en el campo
--     credentials.
--   - En éxito ok = '0' (el CLR devolvía '', que en SQL Server se convertía en 0).
--   - En error ok = '-1' y okref es un mensaje para el usuario final.
--   - Un adjunto sin contenido (NULL o '\x') se ignora, como en el CLR.
--   - El correo se envía aunque la transacción que llama haga ROLLBACK, y la
--     transacción queda abierta mientras la API responde (máximo 35 s).
-- =============================================

CREATE OR REPLACE FUNCTION dbo.crmgmailcorreoenvia(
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
AS $body$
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
    SELECT v.apiserviciosurl
      INTO v_url_api_servicios
      FROM dbo.version2 AS v;

    IF NOT FOUND OR nullif(btrim(v_url_api_servicios), '') IS NULL THEN
        RAISE EXCEPTION 'No existe una URL válida de ApiServiciosUrl en Version2';
    END IF;

    v_url_api_servicios := rtrim(btrim(v_url_api_servicios), '/');

    -- Credenciales cifradas con pgp_sym_encrypt (AES-256) en el campo
    -- "credentials"; el resto del payload y los adjuntos viajan sin cambios.
    -- Si dbo.EncriptaCredenciales falla (por ejemplo, porque pgcrypto no está
    -- en el search_path), la excepción se propaga y no se llama a la API.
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

    -- ok = '0' en lugar del '' del CLR: los SP guardan ok en una variable
    -- integer (en SQL Server '' se convertía en 0; en PostgreSQL falla) y
    -- consideran exitoso ok = 0 con okref vacío, igual que con dbo.sendsmtp.
    IF v_respuesta.status = 200 THEN
        RETURN QUERY SELECT '0', '';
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
$body$;

COMMENT ON FUNCTION dbo.crmgmailcorreoenvia(text, text, text, text, text, text, text, bytea, text, bytea, text, bytea, text, bytea, text, bytea) IS
    'Equivalente de GmailWorkspace.CorreoEnvia que envía con la API de Gmail (cuenta de servicio con delegación de todo el dominio) a través del Endpoint POST .../correo/gmail/enviar de ApiLambda. Devuelve ok = ''0'' si se envió u ok = ''-1'' con el motivo en okref.';

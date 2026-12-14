-- ============================================================
-- Extensiones http y pgcrypto: se instalan en dbo si el servidor las ofrece.
-- ============================================================
DO $$
DECLARE
    v_extension text;
    v_esquema   text;
BEGIN
    FOREACH v_extension IN ARRAY ARRAY['http', 'pgcrypto'] LOOP
        BEGIN
            SELECT n.nspname INTO v_esquema
              FROM pg_extension e
              JOIN pg_namespace n ON n.oid = e.extnamespace
             WHERE e.extname = v_extension;

            IF v_esquema IS NOT NULL THEN
                IF v_esquema <> 'dbo' THEN
                    RAISE WARNING 'La extension % ya esta instalada en el esquema % y no en dbo.', v_extension, v_esquema;
                ELSE
                    RAISE NOTICE 'Extension % ya instalada en dbo', v_extension;
                END IF;
            ELSIF EXISTS (SELECT 1 FROM pg_available_extensions WHERE name = v_extension) THEN
                EXECUTE format('CREATE EXTENSION %I WITH SCHEMA dbo', v_extension);
                RAISE NOTICE 'Extension % instalada en dbo', v_extension;
            ELSE
                RAISE WARNING 'Extension % no disponible en el servidor. Se omite su instalacion.', v_extension;
            END IF;
        EXCEPTION
            WHEN OTHERS THEN
                RAISE WARNING 'No fue posible instalar %: %', v_extension, SQLERRM;
        END;
    END LOOP;
END;
$$;


DO $$
DECLARE
    v_funcion text;
BEGIN
    FOREACH v_funcion IN ARRAY ARRAY['public.crmoutlookcorreoenvia', 'dbo.crmoutlookcorreoenvia'] LOOP
        BEGIN
            EXECUTE format('DROP FUNCTION IF EXISTS %s(text, text, text, text, text, text, text, text, bytea, text, bytea, text, bytea, text, bytea, text, bytea)', v_funcion);
        EXCEPTION
            WHEN OTHERS THEN
                RAISE WARNING 'No fue posible eliminar %: %', v_funcion, SQLERRM;
        END;
    END LOOP;
END;
$$;


-- ============================================================
-- crmoutlookcorreoenvia: equivalente en PostgreSQL de la función CLR
-- CLR_Outlook.Outlook360Service.SendMail (GraphMailService.SendMailInternalAsync).
-- En lugar de llamar a Microsoft Graph desde el servidor de base de datos, llama
-- al Endpoint POST <ApiServiciosUrl>/api/correo/outlook/enviar de ApiLambda.
--
-- Requisitos:
--   - Extensión http (pgsql-http 1.5 o superior): http_post, http_response.
--   - dbo.EncriptaCredenciales(jsonb) (cifrado de credenciales, pgcrypto).
--   - La función fija search_path = pg_catalog, dbo, public: encuentra http_post
--     con la extensión en dbo (o todavía en public) sin depender del search_path
--     de la sesión.
--
-- Resultado:
--   ok = '',   okref = ''          Microsoft Graph aceptó el correo.
--   ok = '-1', okref = <motivo>    datos inválidos, Graph rechazó el envío o
--                                  la API no respondió.
-- ============================================================

CREATE OR REPLACE FUNCTION dbo.crmoutlookcorreoenvia(
    partenantid      text,
    parclientid      text,
    parclientsecret  text,
    parfromuser      text,
    partoemail       text,
    parsubject       text,
    parbodytext      text,
    parattach_name_1 text  DEFAULT NULL,
    parattach_file_1 bytea DEFAULT NULL,
    parattach_name_2 text  DEFAULT NULL,
    parattach_file_2 bytea DEFAULT NULL,
    parattach_name_3 text  DEFAULT NULL,
    parattach_file_3 bytea DEFAULT NULL,
    parattach_name_4 text  DEFAULT NULL,
    parattach_file_4 bytea DEFAULT NULL,
    parattach_name_5 text  DEFAULT NULL,
    parattach_file_5 bytea DEFAULT NULL
)
RETURNS TABLE (ok text, okref text)
LANGUAGE plpgsql
VOLATILE
SET search_path = pg_catalog, dbo, public
AS $$
DECLARE
    v_url_api_servicios text;
    v_credenciales      text;
    v_nombres   text[]  := ARRAY[parattach_name_1, parattach_name_2, parattach_name_3, parattach_name_4, parattach_name_5];
    v_archivos  bytea[] := ARRAY[parattach_file_1, parattach_file_2, parattach_file_3, parattach_file_4, parattach_file_5];
    v_adjuntos  jsonb   := '[]';
    v_solicitud jsonb;
    v_respuesta record;  -- record y no http_response: el CREATE no depende de la extensión http.
    v_problema  json;  -- json y no jsonb: conserva el orden de los errores de la API.
BEGIN
    -- =====================================================================
    --  VALIDACION DE DEPENDENCIAS
    --  Sin http, pgcrypto o dbo.EncriptaCredenciales no se puede enviar el
    --  correo: se devuelve ok = '-1' con el motivo y no se llama a la API.
    -- =====================================================================
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_extension WHERE extname = 'http') THEN
        RETURN QUERY SELECT '-1', 'HTTP no disponible: la extensión http (pgsql-http) no está instalada.';
        RETURN;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_extension WHERE extname = 'pgcrypto') THEN
        RETURN QUERY SELECT '-1', 'Cifrado no disponible: la extensión pgcrypto no está instalada.';
        RETURN;
    END IF;

    IF to_regprocedure('dbo.encriptacredenciales(jsonb)') IS NULL THEN
        RETURN QUERY SELECT '-1', 'Cifrado no disponible: no existe la función dbo.EncriptaCredenciales(jsonb).';
        RETURN;
    END IF;

    -- Se espera un poco más para recibir esa respuesta 35s. Se fija aquí y
    -- no con SET en la definición porque Aurora (sin superusuario) lo rechaza; rige
    -- hasta el fin de la transacción.
    PERFORM set_config('http.timeout_msec', '35000', true); -- >Si no se fija, el valor por defecto de 10s puede ser insuficiente para enviar correos con adjuntos grandes.

    -- Sin la tabla, el SELECT siguiente lanzaría un error en lugar de devolver '-1'.
    IF to_regclass('dbo.version2') IS NULL THEN
        RETURN QUERY SELECT '-1', 'No existe la tabla dbo.Version2 con la URL de ApiServiciosUrl.';
        RETURN;
    END IF;

    -- Host del API central de servicios; Version2 tiene cero o un registro.
    SELECT ApiServiciosUrl
      INTO v_url_api_servicios
      FROM dbo.Version2;

    IF NOT FOUND OR nullif(btrim(v_url_api_servicios), '') IS NULL THEN
        RETURN QUERY SELECT '-1', 'No existe una URL válida de ApiServiciosUrl en Version2';
        RETURN;
    END IF;

    v_url_api_servicios := rtrim(btrim(v_url_api_servicios), '/');

    -- Credenciales cifradas con pgp_sym_encrypt (AES-256) en el campo
    -- "credentials"; el resto del payload y los adjuntos viajan sin cambios.
    -- Sin clave configurada, dbo.EncriptaCredenciales lanza una excepción y no
    -- se llama a la API.
    v_credenciales := dbo.EncriptaCredenciales(jsonb_build_object(
        'tenantId',     coalesce(partenantid, ''),
        'clientId',     coalesce(parclientid, ''),
        'clientSecret', coalesce(parclientsecret, '')));

    -- AttachmentHelper.TryAddAttachment del CLR: sin contenido se omite; sin nombre, Adjunto_<n>.bin.
    FOR i IN 1..5 LOOP
        IF coalesce(length(v_archivos[i]), 0) > 0 THEN
            v_adjuntos := v_adjuntos || jsonb_build_array(jsonb_build_object(
                'nombre', coalesce(nullif(btrim(v_nombres[i], E' \t\r\n'), ''), format('Adjunto_%s.bin', i)),
                -- encode() corta el Base64 cada 76 caracteres.
                'contenido', translate(encode(v_archivos[i], 'base64'), E'\n', '')));
        END IF;
    END LOOP;

    -- Los obligatorios nulos se envían como '' para que la API responda con sus
    -- mensajes de validación.
    v_solicitud := jsonb_build_object(
        'credentials', v_credenciales,
        'remitente',   coalesce(parfromuser, ''),
        'para',        CASE WHEN partoemail IS NULL THEN '[]'::jsonb ELSE jsonb_build_array(partoemail) END,
        'asunto',      coalesce(parsubject, ''),
        'cuerpo',      coalesce(parbodytext, ''),
        'adjuntos',    v_adjuntos);

    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/correo/outlook/enviar', v_solicitud::text, 'application/json');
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
            ELSE format('La API de correo respondió con el estado HTTP %s.', v_respuesta.status)
        END);
END;
$$;

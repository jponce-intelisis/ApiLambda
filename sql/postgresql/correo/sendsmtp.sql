-- Ejemplo:
--   SELECT ok, okref
--     FROM sendsmtp(
--            'smtp.office365.com', '587', 'cuenta@empresa.com', :'contrasena',
--            'avisos@empresa.com', 'destino@cliente.com;otro@cliente.com',
--            'Asunto', '<p>Hola</p>',
--            parattach_name_1 => 'nota.txt', parattach_file_1 => convert_to('hola', 'UTF8'));
--
-- Se crea en el primer esquema del search_path; calificar el nombre si los
-- llamantes usan otro esquema (por ejemplo dbo.sendsmtp).
-- =============================================================================


DROP FUNCTION IF EXISTS sendsmtp(text, text, text, text, text, text, text, text, text, text, text, text, bytea, text, bytea, text, bytea, text, bytea, text, bytea);

CREATE OR REPLACE FUNCTION sendsmtp(
    parserver        text,
    parport          text,
    parusermail      text,
    parpassword      text,
    parfromalias     text,
    paremailto       text,
    parsubject       text,
    parbody          text,
    parcopyto        text  DEFAULT NULL,
    parfiles         text  DEFAULT NULL,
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
AS $$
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
        'usuario',    coalesce(parusermail, ''),
        'contrasena', coalesce(parpassword, '')));

    IF nullif(btrim(parfiles), '') IS NOT NULL THEN
        RETURN QUERY SELECT '-1', 'No se admiten rutas de archivo como adjuntos. Envíe el contenido del archivo en los parámetros attach_file.';
        RETURN;
    END IF;

    -- El puerto llega como texto, igual que en el CLR; la API lo espera numérico.
    IF nullif(btrim(parport), '') IS NOT NULL AND btrim(parport) !~ '^[0-9]{1,5}$' THEN
        RETURN QUERY SELECT '-1', format('El puerto ''%s'' no es válido. Normalmente se usa el puerto 587.', btrim(parport));
        RETURN;
    END IF;

    -- Se envían los pares con nombre o contenido; la API informa del que falte.
    FOR i IN 1..5 LOOP
        IF v_nombres[i] IS NOT NULL OR v_archivos[i] IS NOT NULL THEN
            v_adjuntos := v_adjuntos || jsonb_build_array(jsonb_build_object(
                'nombre', v_nombres[i],
                -- encode() corta el Base64 cada 76 caracteres.
                'contenido', translate(encode(v_archivos[i], 'base64'), E'\n', '')));
        END IF;
    END LOOP;

    -- Los obligatorios vacíos se envían como '' para que la API responda con sus
    -- mensajes de validación; los opcionales nulos se omiten para usar sus valores
    -- por defecto (puerto 587, From = cuenta).
    v_solicitud := jsonb_strip_nulls(jsonb_build_object(
            'servidor',   coalesce(parserver, ''),
            'puerto',     nullif(btrim(parport), '')::integer,
            'credentials', v_credenciales,
            'alias',      nullif(btrim(parfromalias), ''),
            'para',       CASE WHEN paremailto IS NULL THEN '[]'::jsonb ELSE jsonb_build_array(paremailto) END,
            'copia',      CASE WHEN parcopyto IS NULL THEN NULL ELSE jsonb_build_array(parcopyto) END,
            'asunto',     parsubject,
            'cuerpo',     parbody))
        || jsonb_build_object('adjuntos', v_adjuntos);

    BEGIN
        v_respuesta := http_post(v_url_api_servicios || '/api/correo/enviar', v_solicitud::text, 'application/json');
    EXCEPTION WHEN OTHERS THEN
        RETURN QUERY SELECT '-1', 'No se pudo contactar con la API de correo: ' || SQLERRM;
        RETURN;
    END;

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
            ELSE format('La API de correo respondió con el estado HTTP %s.', v_respuesta.status)
        END);
END;
$$;

COMMENT ON FUNCTION sendsmtp(text, text, text, text, text, text, text, text, text, text, text, bytea, text, bytea, text, bytea, text, bytea, text, bytea) IS
    'Equivalente de dbo.SendSMTP (SMTPCLR.EnvioMAIL) que envía el correo a través del Endpoint POST .../correo/enviar de ApiLambda. Devuelve ok = ''0'' si se envió u ok = ''-1'' con el motivo en okref.';


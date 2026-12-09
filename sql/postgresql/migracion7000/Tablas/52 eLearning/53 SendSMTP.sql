-- Archivo original:   SQL/52 eLearning/53 SendSMTP.sql
-- Advertencias detectadas:
--   1. La función dbo.SendSMTP es una función CLR (Common Language Runtime) que referencia
--      un ensamblado externo (SMTPCLR.SMTPCLR.EnvioMAIL). PostgreSQL no soporta CLR.
--   2. El bloque inicial ALTER AUTHORIZATION ON DATABASE usa catálogos de SQL Server
--      (master..sysdatabases, master..syslogins) que no existen en PostgreSQL.
--   3. La función retorna TABLE (Ok, OkRef) desde código .NET externo; no hay equivalente
--      directo en PostgreSQL sin extensión o función de servidor externo.
-- Secciones comentadas:
--   - Bloque completo de ALTER AUTHORIZATION (incompatible con PostgreSQL)
--   - Cuerpo CLR de la función (AS EXTERNAL NAME)
-- Observaciones relevantes:
--   - El envío se delega a la capa de aplicación: la función llama a ApiLambda
--     (POST /api/correo/enviar) con la extensión http. Ver la sección
--     «Implementación» antes de la función.
--   - Los parámetros de adjuntos (attach_file_1..5) se migran de VARBINARY(MAX) a BYTEA.

-- ============================================================
-- SECCIÓN COMENTADA — Incompatibilidad Migración SQLServer PostgreSQL
-- El bloque siguiente configura la autorización de la base de datos
-- usando catálogos exclusivos de SQL Server (master..sysdatabases,
-- master..syslogins). No tiene equivalente en PostgreSQL.
-- ============================================================
/*
DECLARE @Command VARCHAR(MAX) = 'ALTER AUTHORIZATION ON DATABASE::[<<DatabaseName>>] TO [<<LoginName>>]'
SELECT @Command = REPLACE(REPLACE(@Command
            , '<<DatabaseName>>', SD.Name)
            , '<<LoginName>>', SL.Name)
FROM master..sysdatabases SD
JOIN master..syslogins SL ON  SD.SID = SL.SID
WHERE  SD.Name = DB_NAME()

--PRINT @Command
EXEC(@Command)
*/

-- ============================================================
-- SECCIÓN COMENTADA — Incompatibilidad Migración SQLServer PostgreSQL
-- La función original es una función CLR (AS EXTERNAL NAME SMTPCLR.SMTPCLR.EnvioMAIL).
-- PostgreSQL no soporta CLR ni ensamblados .NET externos.
-- Se crea una función stub que documenta la incompatibilidad.
-- Para envío de correo en PostgreSQL considerar:
--   - Extensión pg_smtp_client (si está disponible en el servidor)
--   - Extensión pgmail
--   - Delegar el envío SMTP a la capa de aplicación (recomendado)
-- ============================================================
/*
CREATE FUNCTION dbo.SendSMTP(
    @server         nvarchar(MAX),
    @port           nvarchar(MAX),
    @usermail       nvarchar(MAX),
    @password       nvarchar(MAX),
    @emailTo        nvarchar(MAX),
    @subject        nvarchar(MAX),
    @body           nvarchar(MAX),
    @copyTo         nvarchar(MAX),
    @files          nvarchar(MAX),
    @attach_name_1  nvarchar(max),
    @attach_file_1  varbinary(max),
    @attach_name_2  nvarchar(max),
    @attach_file_2  varbinary(max),
    @attach_name_3  nvarchar(max),
    @attach_file_3  varbinary(max),
    @attach_name_4  nvarchar(max),
    @attach_file_4  varbinary(max),
    @attach_name_5  nvarchar(max),
    @attach_file_5  varbinary(max)
)
RETURNS TABLE(Ok nvarchar(max), OkRef nvarchar(max))
AS EXTERNAL NAME SMTPCLR.SMTPCLR.EnvioMAIL
*/

-- ============================================================
-- Implementación (2026-12-08) — reemplaza la función stub
-- En lugar de enviar el correo desde el servidor de base de datos, llama al
-- Endpoint POST <ApiServiciosUrl>/api/correo/enviar de ApiLambda, que envía por
-- SMTP con la cuenta indicada. Mismo orden de parámetros que SMTPCLR.EnvioMAIL
-- (los SP la llaman por posición con 20 argumentos).
--
-- Requisitos:
--   - Extensión http (pgsql-http 1.5 o superior): http_post, http_response.
--   - dbo.EncriptaCredenciales(jsonb) (cifrado de credenciales, pgcrypto).
--   - dbo.version2.apiserviciosurl con el host del API (https://host/). Si
--     Version2 no tiene registro o la URL está vacía, la función lanza una
--     excepción sin llamar a la API.
--   - Quien llama necesita SELECT sobre dbo.version2.
--
-- Diferencias con la función CLR:
--   - Usuario y contraseña viajan cifrados (pgp_sym_encrypt, AES-256) en el
--     campo credentials.
--   - parfiles (rutas de archivo) no se admite: si viene informado devuelve
--     ok = '-1'. Los adjuntos van en attach_name/attach_file.
--   - Un adjunto sin contenido (NULL o '\x') se ignora.
--   - El correo se envía aunque la transacción que llama haga ROLLBACK, y la
--     transacción queda abierta mientras la API responde (máximo 35 s).
--
-- Resultado:
--   ok = '0',  okref = ''          el servidor SMTP aceptó el correo.
--   ok = '-1', okref = <motivo>    datos inválidos, servidor rechazó el envío o
--                                  la API no respondió.
-- ============================================================

CREATE OR REPLACE FUNCTION dbo.sendsmtp(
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

    -- Los SP pasan '' y '\x'::bytea en las posiciones sin adjunto: un adjunto
    -- sin contenido se ignora, como en el CLR. Uno con contenido y sin nombre
    -- se envía y la API responde que falta el nombre.
    FOR i IN 1..5 LOOP
        IF v_archivos[i] IS NOT NULL AND length(v_archivos[i]) > 0 THEN
            v_adjuntos := v_adjuntos || jsonb_build_array(jsonb_build_object(
                'nombre', nullif(btrim(v_nombres[i]), ''),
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
$body$;

COMMENT ON FUNCTION dbo.sendsmtp(text, text, text, text, text, text, text, text, text, text, text, bytea, text, bytea, text, bytea, text, bytea, text, bytea) IS
    'Equivalente de dbo.SendSMTP (SMTPCLR.EnvioMAIL) que envía el correo a través del Endpoint POST .../correo/enviar de ApiLambda. Devuelve ok = ''0'' si se envió u ok = ''-1'' con el motivo en okref.';

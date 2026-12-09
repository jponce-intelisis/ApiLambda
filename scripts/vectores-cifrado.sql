-- =============================================================================
-- Genera vectores de prueba de interoperabilidad del cifrado de credenciales
-- (ADR-022): mensajes producidos por PostgreSQL (fn_encrypt_credentials y
-- pgp_sym_encrypt) que las pruebas de .NET y PHP deben descifrar o rechazar.
--
-- Usan la clave fija instalada en la base (la constante v_clave de
-- fn_encrypt_credentials, ADR-023), que debe ser la misma de la API .NET y de la
-- versión PHP. No la muestra. Uso, en una base de pruebas con
-- seguridad/00_pgcrypto.sql y seguridad/01_credenciales.sql instalados:
--   psql -X -q -At -f scripts/vectores-cifrado.sql > vectores.json
-- =============================================================================
\set ON_ERROR_STOP on
\pset format unaligned
\pset tuples_only on

-- La clave se lee del código de fn_encrypt_credentials; si no aparece, \gset
-- falla y el script se detiene.
SELECT substring(prosrc FROM 'v_clave[[:space:]]+constant text := ''([^'']+)''') AS clave
  FROM pg_proc
 WHERE proname = 'fn_encrypt_credentials'
   AND prosrc ~ 'v_clave[[:space:]]+constant text := ''' \gset

WITH casos (nombre, credenciales) AS (
    VALUES
        ('twilio', '{"accountSid":"AC0123456789abcdef0123456789abcdef","authToken":"0123456789abcdef0123456789abcdef"}'::jsonb),
        ('caracteres_especiales', jsonb_build_object(
            'usuario', 'José Ñúñez <jose@empresa.mx>',
            'contrasena', E'á é í ó ú ü ñ Ñ ¿? ¡! "comillas" ''simples'' \\ barra / \n salto \r\n crlf \t tab € 中文 😀 \u00e9 \u200b')),
        ('cuenta_servicio_gmail', jsonb_build_object(
            'cuentaServicio', E'{"type":"service_account","client_email":"x@y.iam.gserviceaccount.com","private_key":"-----BEGIN PRIVATE KEY-----\nMIIB\n-----END PRIVATE KEY-----\n"}',
            'usuario', 'buzon@empresa.mx')),
        ('vacio', '{}'::jsonb)
)
SELECT jsonb_pretty(jsonb_build_object(
    'generado', to_char(now() AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS"Z"'),
    'postgresql', current_setting('server_version'),
    'pgcrypto', (SELECT extversion FROM pg_extension WHERE extname = 'pgcrypto'),
    'validos', (SELECT jsonb_agg(jsonb_build_object(
                    'nombre', nombre,
                    'credenciales', credenciales::text,
                    'cifrado', fn_encrypt_credentials(credenciales),
                    'cifradoOtraVez', fn_encrypt_credentials(credenciales)) ORDER BY nombre)
                  FROM casos),
    -- Válido pero con compresión ZIP: otras bibliotecas la usan por defecto.
    'comprimido', jsonb_build_object(
        'credenciales', '{"apiKey": "0123456789abcdef-us21"}',
        'cifrado', translate(encode(pgp_sym_encrypt('{"apiKey": "0123456789abcdef-us21"}', :'clave', 'cipher-algo=aes256, compress-algo=1'), 'base64'), E'\n', '')),
    'invalidos', jsonb_build_object(
        'otraClave', translate(encode(pgp_sym_encrypt('{"apiKey": "x"}', 'otra-clave-de-prueba-0123456789-abcdefghij', 'cipher-algo=aes256'), 'base64'), E'\n', ''),
        'aes128', translate(encode(pgp_sym_encrypt('{"apiKey": "x"}', :'clave', 'cipher-algo=aes128'), 'base64'), E'\n', ''),
        'sinMdc', translate(encode(pgp_sym_encrypt('{"apiKey": "x"}', :'clave', 'cipher-algo=aes256, disable-mdc=1'), 'base64'), E'\n', ''),
        'noJson', translate(encode(pgp_sym_encrypt('esto no es JSON', :'clave', 'cipher-algo=aes256'), 'base64'), E'\n', ''),
        'arreglo', translate(encode(pgp_sym_encrypt('["apiKey"]', :'clave', 'cipher-algo=aes256'), 'base64'), E'\n', ''))
));

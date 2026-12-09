-- Casos de la prueba cruzada de cifrado de credenciales (ADR-022). Los incluyen cifrar-postgresql.sql y
-- descifrar-postgresql.sql. Valores ficticios: ninguno es una credencial real.
CREATE TEMP TABLE casos (nombre text PRIMARY KEY, credenciales jsonb NOT NULL);

INSERT INTO casos VALUES
    ('twilio', jsonb_build_object(
        'accountSid', 'AC0123456789abcdef0123456789abcdef',
        'authToken', '0123456789abcdef0123456789abcdef')),
    ('caracteres_especiales', jsonb_build_object(
        'usuario', 'José Ñúñez <jose@empresa.mx>',
        'contrasena', E'á é í ó ú ü ñ Ñ ¿? ¡! "comillas" ''simples'' \\ barra / \n salto \r\n crlf \t tab € 中文 😀 é ​')),
    ('controles', jsonb_build_object('apiKey', E'\u0001\u001f\u007f antes y después')),
    ('simbolos_outlook', jsonb_build_object(
        'tenantId', '00000000-0000-0000-0000-000000000000',
        'clientId', '11111111-1111-1111-1111-111111111111',
        'clientSecret', E'~!@#$%^&*()_+{}|:<>?`-=[];'',./ \\u0041 no es escape')),
    ('cuenta_servicio_gmail', jsonb_build_object(
        'usuario', 'buzon@empresa.mx',
        'cuentaServicio', E'{"type":"service_account","client_email":"x@y.iam.gserviceaccount.com","private_key":"-----BEGIN PRIVATE KEY-----\\nMIIB\\n-----END PRIVATE KEY-----\\n"}')),
    ('largo', jsonb_build_object('accessToken', repeat('EAAB', 4000) || 'ñ')),
    ('vacio', '{}'::jsonb);

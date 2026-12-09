-- Prueba de extremo a extremo de las 14 funciones de integración con credenciales cifradas (ADR-022):
-- cada función cifra sus credenciales con fn_encrypt_credentials y llama a la API (C# o PHP) indicada en
-- Version2.ApiServiciosUrl.
--
-- SOLO en una base de PRUEBA: Version2.ApiServiciosUrl debe apuntar a la API local en prueba (con la misma
-- clave fija que la base). Todas las llamadas llevan datos inválidos a propósito (además de las
-- credenciales), así que la API responde 400 por validación SIN contactar a Twilio, Meta, LinkedIn, Mailchimp,
-- Gmail, Outlook ni a un servidor SMTP. La prueba comprueba que ninguna respuesta es un rechazo de credenciales
-- (es decir, que la API las descifró y llegaron al caso de uso) y, en Twilio, que el Account SID llega intacto
-- con caracteres especiales.
--
--   psql -X -v ON_ERROR_STOP=1 -f scripts/prueba-cruzada/funciones.sql
\set ON_ERROR_STOP on
\pset pager off

CREATE TEMP TABLE resultados (funcion text, ok text, okref text);

-- Correo: servidor vacío (SMTP), destinatario inválido (Outlook) y cuenta de servicio que no es JSON (Gmail).
-- Con adjuntos binarios para que el cuerpo lleve bytes 0x00-0xFF.
INSERT INTO resultados SELECT 'sendsmtp', ok, okref FROM sendsmtp(
    '', '587', 'usuario@empresa.mx', E'contraseña "ñ" \\ ✓', 'Alias', 'destino@empresa.mx', 'Asunto', '<p>Hola</p>', NULL, NULL,
    'a.bin', '\x00ff10e2'::bytea, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL);
INSERT INTO resultados SELECT 'outlook360sendmail', ok, okref FROM outlook360sendmail(
    '00000000-0000-0000-0000-000000000000', '11111111-1111-1111-1111-111111111111', E'secreto~!@#$%^&*()', 'remitente@empresa.mx',
    'no-es-correo', 'Asunto', 'Cuerpo', 'b.bin', '\x0001feff'::bytea, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL);
INSERT INTO resultados SELECT 'crmgmailcorreoenvia', ok, okref FROM crmgmailcorreoenvia(
    'esto no es una cuenta de servicio', 'buzon@empresa.mx', 'buzon@empresa.mx', 'no-es-correo', 'Asunto', '<p>Hola</p>',
    NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL);

-- Mailchimp: correo del destinatario inválido.
INSERT INTO resultados SELECT 'crmmailchimpenviarcorreo', ok::text, okref FROM crmmailchimpenviarcorreo(
    'Asunto', 'Remitente', 'no-es-correo', 'no-es-correo', 'Nombre', '<p>Hola</p>', '0123456789abcdef0123456789abcdef-us21');

-- Meta: identificadores vacíos o estatus inválido.
INSERT INTO resultados SELECT 'crmmetaverestatusanuncio', ok, okref FROM crmmetaverestatusanuncio('EAAB-ñ-prueba', '', '', '');
INSERT INTO resultados SELECT 'crmmetaactualizarestatusanuncio', ok, okref FROM crmmetaactualizarestatusanuncio('EAAB-ñ-prueba', '', '', '', 'NO-VALIDO');
INSERT INTO resultados SELECT 'crmmetacrearanuncio', ok, okref FROM crmmetacrearanuncio(
    'EAAB-ñ-prueba', '', '', '', '', '', '', 'no-es-url', '', 'no-es-url', '', 'no-es-fecha', 'no-es-fecha', '', 'x', '', '', '', '', '', '', '', '',
    18, 65, 1, '', '', '', '\x00'::bytea, NULL);
-- crmmetaobtenerprospectos informa el error con RAISE WARNING (se ve en la salida) y devuelve una fila vacía.
SELECT 'crmmetaobtenerprospectos' AS funcion, count(*) AS filas FROM crmmetaobtenerprospectos('EAAB-ñ-prueba', '', '', '');

-- Twilio: Account SID inválido con caracteres especiales; el mensaje de validación lo repite.
INSERT INTO resultados SELECT 'crmtwilioenviarsms', ok::text, okref FROM crmtwilioenviarsms(E'SID-ñ-"comillas"-\\', 'token', '+14155238886', '+5215512345678', 'Hola');
INSERT INTO resultados SELECT 'crmtwilioenviarwhatsapp', ok::text, okref FROM crmtwilioenviarwhatsapp(E'SID-ñ-"comillas"-\\', 'token', '+14155238886', '+5215512345678', 'Hola', NULL);
INSERT INTO resultados SELECT 'crmtwilioenviarwhatsapptemplate', ok::text, okref FROM crmtwilioenviarwhatsapptemplate(E'SID-ñ-"comillas"-\\', 'token', '+14155238886', '+5215512345678', 'HX0', NULL);

-- LinkedIn: identificadores inválidos. crearpublicidadcompleta con 10 «imágenes» de 3.5 MB (cuerpo de ≈ 47 MB,
-- más que el límite general de Kestrel de 30 MB) que no son PNG/JPEG: debe responder 400, no 413.
INSERT INTO resultados SELECT 'cambiarestadopublicidad', ok, okref FROM cambiarestadopublicidad('cliente-ñ', 'secreto', 'refresh', NULL, '', 'no-es-urn', true);
INSERT INTO resultados SELECT 'getcampaignstatus', ok, okref FROM getcampaignstatus('cliente-ñ', 'secreto', 'refresh', NULL, '', 'no-es-urn');
INSERT INTO resultados SELECT 'crearpublicidadcompleta', ok, okref FROM (
    SELECT (crearpublicidadcompleta(
        'cliente-ñ', 'secreto', 'refresh', NULL, '', '', 1, 1, 'Texto', 'Alternativo',
        i, i, i, i, i, i, i, i, i, i,
        'no-es-url', '2030-01-01', '2030-01-11', false, false, '', '', '', 'no-es-url', '', '', '', '{}')).*
      FROM (SELECT decode(repeat('ab', 3500000), 'hex') AS i) AS imagen) AS r;

SELECT funcion, ok, left(okref, 160) AS okref FROM resultados ORDER BY funcion;

-- Todas deben fallar por validación (ok = -1): ningún éxito, rechazo de credenciales, 413 ni API inalcanzable.
-- Twilio debe repetir el SID intacto.
SELECT count(*) AS rechazos_credenciales FROM resultados
 WHERE ok IS DISTINCT FROM '-1' OR okref IS NULL
    OR okref ~* 'credentials|credenciales (cifradas|descifradas)|No se pudo contactar|HTTP 413|tamaño' \gset
SELECT count(*) AS twilio_intacto FROM resultados
 WHERE funcion LIKE 'crmtwilio%' AND strpos(okref, E'SID-ñ-"comillas"-\\') > 0 \gset
SELECT count(*) AS total FROM resultados \gset
\echo 'Funciones:' :total ' rechazos de credenciales o éxitos inesperados:' :rechazos_credenciales ' Twilio con el SID intacto:' :twilio_intacto '/3'
SELECT :total = 13 AND :rechazos_credenciales = 0 AND :twilio_intacto = 3 AS funciones_correctas \gset
\if :funciones_correctas
\else
    DO $$ BEGIN RAISE EXCEPTION 'Alguna función no llegó a la validación de la API con sus credenciales.'; END $$;
\endif

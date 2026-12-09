-- =============================================================================
-- Ejemplos de llamada a las 14 funciones de integración, con datos ficticios.
--
-- Cómo usarlo:
--   1. Copiar este archivo a ejemplos-funciones.local.sql (en esta misma carpeta;
--      git lo ignora) y poner las credenciales reales SOLO en la copia. Nunca
--      guardar credenciales reales en este archivo, que sí se versiona.
--   2. Reemplazar los valores marcados con «-- ← credencial» y los datos de
--      prueba (correos, teléfonos, Id.) por los suyos.
--   3. Ejecutar cada SELECT por separado (psql, pgAdmin o DBeaver).
--
-- Requisitos en la base: seguridad/00_pgcrypto.sql, seguridad/01_credenciales.sql,
-- las funciones *motivo.sql y las 14 funciones, y Version2.ApiServiciosUrl con el
-- host del API (por ejemplo https://apitest.fsociety.mx/).
--
-- Las credenciales viajan cifradas en el campo credentials (ADR-022): la función
-- las cifra sola, no hay que hacer nada más.
--
-- ATENCIÓN: con credenciales reales cada SELECT envía de verdad (correo, SMS,
-- WhatsApp, campaña de Mailchimp) o crea/cambia objetos reales en Meta y
-- LinkedIn, aunque la transacción haga ROLLBACK. Con los valores ficticios de
-- este archivo, la API llega a contactar al servicio externo, que rechaza las
-- credenciales (ok = -1 con el motivo en okref).
--
-- Resultado: ok / okref. Éxito según la función: ok = '0' (o '' en Gmail y
-- Outlook, NULL en Mailchimp, 0 en Twilio); error: ok = -1 y okref con el motivo.
-- =============================================================================


-- -----------------------------------------------------------------------------
-- CORREO
-- -----------------------------------------------------------------------------

-- 1. sendsmtp: correo por SMTP (Office 365, Gmail con contraseña de aplicación,
--    otro servidor). Éxito: ok = '0'. parfiles no se admite: dejarlo NULL.
SELECT ok, okref
  FROM sendsmtp(
         parserver         => 'smtp.office365.com',
         parport           => '587',
         parusermail       => 'cuenta@empresa-ejemplo.com',        -- ← credencial (usuario SMTP)
         parpassword       => 'CONTRASENA_SMTP',                   -- ← credencial
         parfromalias     => 'avisos@empresa-ejemplo.com',        -- dirección completa
         paremailto       => 'destino1@ejemplo.com;destino2@ejemplo.com',
         parsubject        => 'Prueba sendsmtp',
         parbody           => '<p>Hola, este es un correo de prueba.</p>',
         parcopyto        => NULL,                                -- opcional, separado por ;
         parattach_name_1  => 'nota.txt',
         parattach_file_1  => convert_to('Contenido del adjunto', 'UTF8'));


-- 2. outlook360sendmail: correo por Microsoft Graph (aplicación de Entra ID con
--    permiso Mail.Send). Éxito: ok = ''.
SELECT ok, okref
  FROM outlook360sendmail(
         partenantid      => '00000000-0000-0000-0000-000000000000',   -- ← credencial (o contoso.onmicrosoft.com)
         parclientid      => '11111111-1111-1111-1111-111111111111',   -- ← credencial
         parclientsecret  => 'SECRETO_DE_CLIENTE',                     -- ← credencial
         parfromuser      => 'buzon@empresa-ejemplo.com',              -- buzón del tenant
         partoemail       => 'destino1@ejemplo.com;destino2@ejemplo.com',
         parsubject        => 'Prueba outlook360sendmail',
         parbodytext      => '<p>Hola desde Outlook.</p>',
         parattach_name_1  => 'nota.txt',
         parattach_file_1  => convert_to('Contenido del adjunto', 'UTF8'));


-- 3. crmgmailcorreoenvia: correo por la API de Gmail con una cuenta de servicio
--    (delegación de dominio con el alcance gmail.send). Éxito: ok = ''.
--    parserviciocuentajson es el contenido COMPLETO del archivo .json de la clave.
SELECT ok, okref
  FROM crmgmailcorreoenvia(
         parserviciocuentajson => $json${
  "type": "service_account",
  "project_id": "proyecto-ejemplo",
  "private_key_id": "0000000000000000000000000000000000000000",
  "private_key": "-----BEGIN PRIVATE KEY-----\nPEGAR_AQUI_LA_CLAVE\n-----END PRIVATE KEY-----\n",
  "client_email": "cuenta@proyecto-ejemplo.iam.gserviceaccount.com",
  "client_id": "000000000000000000000",
  "token_uri": "https://oauth2.googleapis.com/token"
}$json$,                                                                  -- ← credencial
         parusuariogmail        => 'buzon@empresa-ejemplo.com',            -- ← credencial (usuario a suplantar)
         parcorreoorigen        => 'Avisos Empresa <buzon@empresa-ejemplo.com>',   -- NULL o '' = parusuariogmail
         parcorreodestino       => 'destino1@ejemplo.com;destino2@ejemplo.com',
         parasunto               => 'Prueba crmgmailcorreoenvia',
         parcuerpohtml          => '<p>Hola desde Gmail.</p>',
         parattach_name_1        => 'nota.txt',
         parattach_file_1        => convert_to('Contenido del adjunto', 'UTF8'));


-- -----------------------------------------------------------------------------
-- MAILCHIMP
-- -----------------------------------------------------------------------------

-- 4. crmmailchimpenviarcorreo: crea y ENVÍA una campaña a la primera audiencia de
--    la cuenta. paremail y parname separados por ; y emparejados por posición.
--    Éxito: ok = NULL y okref = NULL.
SELECT ok, okref
  FROM crmmailchimpenviarcorreo(
         parsubject  => 'Prueba crmmailchimpenviarcorreo',
         parfromname => 'Notificaciones CRM',
         parreplyto  => 'avisos@empresa-ejemplo.com',            -- dominio verificado en Mailchimp
         paremail    => 'destino1@ejemplo.com;destino2@ejemplo.com',
         parname     => 'Ana López;Luis Pérez',
         parhtml     => '<h1>Hola</h1><p>Campaña de prueba.</p>',
         parapikey   => '00000000000000000000000000000000-us21');  -- ← credencial (<clave>-<centro de datos>)


-- -----------------------------------------------------------------------------
-- TWILIO
-- -----------------------------------------------------------------------------

-- 5. crmtwilioenviarsms: SMS. Números en formato internacional con +.
--    Éxito: ok = 0.
SELECT ok, okref
  FROM crmtwilioenviarsms(
         paraccountsid => 'AC00000000000000000000000000000000',   -- ← credencial
         parauthtoken  => '00000000000000000000000000000000',     -- ← credencial
         parfromnumber => '+15005550006',                          -- número de Twilio
         parto          => '+5215512345678',
         parmessage     => 'Prueba de SMS desde crmtwilioenviarsms');


-- 6. crmtwilioenviarwhatsapp: WhatsApp de texto libre (solo dentro de las 24 h
--    siguientes al último mensaje del cliente). parmediaurls: hasta 10 URL
--    públicas separadas por ; o NULL. Éxito: ok = 0.
SELECT ok, okref
  FROM crmtwilioenviarwhatsapp(
         paraccountsid => 'AC00000000000000000000000000000000',   -- ← credencial
         parauthtoken  => '00000000000000000000000000000000',     -- ← credencial
         parfromnumber => '+14155238886',                          -- Sender o Sandbox de WhatsApp
         parto          => '+5215512345678',
         parmessage     => 'Prueba de WhatsApp desde crmtwilioenviarwhatsapp',
         parmediaurls  => NULL);                                   -- p. ej. 'https://www.ejemplo.com/archivo.pdf'


-- 7. crmtwilioenviarwhatsapptemplate: WhatsApp con plantilla aprobada (Content
--    SID HX...). parto: celular de México de 10 dígitos (se envía como +521...).
--    parvariablesjson: objeto JSON con las variables de la plantilla o NULL.
--    Éxito: ok = 0.
SELECT ok, okref
  FROM crmtwilioenviarwhatsapptemplate(
         paraccountsid    => 'AC00000000000000000000000000000000',   -- ← credencial
         parauthtoken     => '00000000000000000000000000000000',     -- ← credencial
         parfromnumber    => '+14155238886',
         parto             => '5512345678',
         parcontentsid    => 'HX00000000000000000000000000000000',
         parvariablesjson => '{"1":"Ana","2":"FOLIO-123"}');


-- -----------------------------------------------------------------------------
-- META (Facebook / Instagram)
-- parpageid y paradaccountid se conservan por compatibilidad; en consultar y
-- actualizar estatus Meta no los usa.
-- -----------------------------------------------------------------------------

-- 8. crmmetaverestatusanuncio: estatus de una campaña. Éxito: ok = '0' y okref
--    con el estatus en español ('Activa', 'Pausada'...).
SELECT ok, okref
  FROM crmmetaverestatusanuncio(
         paraccesstoken  => 'EAAB_ACCESS_TOKEN_DE_META',   -- ← credencial
         parpageid       => '100000000000000',
         paradaccountid => '1000000000000000',
         parcampaignid   => '120200000000000000');


-- 9. crmmetaactualizarestatusanuncio: cambia el estatus de una campaña.
--    parestatus: ACTIVE, PAUSED, ARCHIVED o DELETED. Éxito: ok = '0', okref = estatus.
--    OJO: ACTIVE empieza a consumir presupuesto; DELETED no se puede deshacer.
SELECT ok, okref
  FROM crmmetaactualizarestatusanuncio(
         paraccesstoken  => 'EAAB_ACCESS_TOKEN_DE_META',   -- ← credencial
         parpageid       => '100000000000000',
         paradaccountid => '1000000000000000',
         parcampaignid   => '120200000000000000',
         parestatus       => 'PAUSED');


-- 10. crmmetaobtenerprospectos: prospectos (leads) de un anuncio, una fila por
--     campo. Si hay error o no hay prospectos devuelve una fila vacía y el motivo
--     sale como WARNING en los mensajes.
SELECT *
  FROM crmmetaobtenerprospectos(
         paraccesstoken  => 'EAAB_ACCESS_TOKEN_DE_META',   -- ← credencial
         parpageid       => '100000000000000',
         paradaccountid => '1000000000000000',
         paradid         => '120200000000000001');


-- 11. crmmetacrearanuncio: crea formulario, campaña, conjunto, imagen, creativo
--     y anuncio (EN PAUSA). Éxito: ok = '0', okref = Id. del anuncio.
--     Fechas ISO 8601 con zona; presupuesto y puja en centavos; edades 13-65;
--     al menos un país (paraudience), región o ciudad. Si falla un paso, okref
--     indica lo que ya se creó (Meta no lo revierte).
SELECT ok, okref
  FROM crmmetacrearanuncio(
         paraccesstoken          => 'EAAB_ACCESS_TOKEN_DE_META',   -- ← credencial
         parpageid               => '100000000000000',
         paradaccountid         => '1000000000000000',            -- admite act_
         parformname             => 'Formulario de prueba',
         partituloagradecimiento => '¡Gracias!',
         paragradecimiento        => 'Te contactaremos pronto',
         parbotonagradecimiento  => 'Ver sitio',
         parprivacyurl           => 'https://www.ejemplo.com/privacidad',
         parquestiontypes        => 'full_name;email;phone',
         parurlsite              => 'https://www.ejemplo.com/',
         parcampaignname         => 'Campaña de prueba',
         parstartdate            => '2027-01-15T00:00:00-0600',
         parenddate              => '2027-01-31T23:59:00-0600',
         paradsetname            => 'Conjunto de prueba',
         pardailybudget          => '10000',                        -- centavos (100.00)
         paraudience              => 'MX',                           -- países ISO separados por ;
         parplatforms             => 'facebook;instagram',
         pargenders               => 'male;female',
         parinterests             => '',
         parbehaviors             => '',
         parlanguages             => '',
         parregions               => '',
         parcities                => '',
         parminage               => 18,
         parmaxage               => 50,
         parbidamount            => 500,                            -- centavos
         paradname               => 'Anuncio de prueba',
         parmessage               => 'Texto del anuncio de prueba',
         parfanpage              => 'https://www.facebook.com/pagina.ejemplo',
         -- Imagen JPG/PNG. Con una real: pg_read_binary_file('/ruta/imagen.jpg')
         -- (archivo en el servidor de PostgreSQL; requiere superusuario o
         -- pg_read_server_files). Esta es un PNG de 1x1 solo para la prueba.
         parimagedata            => decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4//8/AAX+Av4N70a4AAAAAElFTkSuQmCC', 'base64'),
         parinstagramactorid    => NULL);


-- -----------------------------------------------------------------------------
-- LINKEDIN
-- parversion: cabecera LinkedIn-Version (AAAAMM); NULL = la de la API (202610).
-- Las cuentas y campañas aceptan el número o el URN (urn:li:sponsoredAccount:N,
-- urn:li:sponsoredCampaign:N). Refresh token con los scopes rw_ads y r_ads.
-- -----------------------------------------------------------------------------

-- 12. getcampaignstatus: datos y estado de una campaña. Éxito: ok = '0' y una
--     fila con los datos en español.
SELECT *
  FROM getcampaignstatus(
         parclientid     => 'CLIENT_ID_LINKEDIN',       -- ← credencial
         parclientsecret => 'CLIENT_SECRET_LINKEDIN',   -- ← credencial
         parrefreshtoken => 'REFRESH_TOKEN_LINKEDIN',   -- ← credencial
         parversion       => NULL,
         paraccountid    => '500000000',
         parcampaignurn  => '900000000');


-- 13. cambiarestadopublicidad: activa (true) o pausa (false) el grupo, la
--     campaña y sus creatives. Éxito: ok = '0'.
--     OJO: activar consume presupuesto real cuando LinkedIn aprueba el anuncio.
SELECT ok, okref
  FROM cambiarestadopublicidad(
         parclientid               => 'CLIENT_ID_LINKEDIN',       -- ← credencial
         parclientsecret           => 'CLIENT_SECRET_LINKEDIN',   -- ← credencial
         parrefreshtoken           => 'REFRESH_TOKEN_LINKEDIN',   -- ← credencial
         parversion                 => NULL,
         parcuentapublicitariaid  => '500000000',
         parcampaignurn            => '900000000',
         paractivar                 => false);


-- 14. crearpublicidadcompleta: sube las imágenes y crea formulario, grupo,
--     campaña, post y creative. Éxito: ok = '0' e idcampania.
--     Valores fijos: México (MXN, es_MX), LEAD_GENERATION. Fechas en UTC;
--     parfechainicio NULL = ahora. Presupuesto en MXN. paractivaralfinal = false
--     deja la campaña sin activar (recomendado para probar).
--     Si falla un paso, okref indica lo que ya se creó (LinkedIn no lo revierte).
SELECT ok, okref, idcampania
  FROM crearpublicidadcompleta(
         parclientid                      => 'CLIENT_ID_LINKEDIN',       -- ← credencial
         parclientsecret                  => 'CLIENT_SECRET_LINKEDIN',   -- ← credencial
         parrefreshtoken                  => 'REFRESH_TOKEN_LINKEDIN',   -- ← credencial
         parversion                        => NULL,
         parcuentapublicitariaid         => '500000000',
         parpaginaempresaid              => '10000000',
         parpresupuestototal              => 7500,
         parpresupuestodiariominimo      => NULL,
         partextoanuncio                  => 'Conoce nuestro producto',
         partextoalternativoimagen       => 'Imagen del producto',
         -- De 1 a 10 imágenes JPG/PNG/GIF. Con reales: pg_read_binary_file('/ruta/imagen1.jpg').
         -- LinkedIn puede rechazar el PNG de 1x1 de este ejemplo por tamaño.
         parimagen1                        => decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4//8/AAX+Av4N70a4AAAAAElFTkSuQmCC', 'base64'),
         parimagen2                        => NULL,
         parimagen3                        => NULL,
         parimagen4                        => NULL,
         parimagen5                        => NULL,
         parimagen6                        => NULL,
         parimagen7                        => NULL,
         parimagen8                        => NULL,
         parimagen9                        => NULL,
         parimagen10                       => NULL,
         parurldestino                    => 'https://www.ejemplo.com/landing',
         parfechainicio                   => '2027-01-15 00:00',
         parfechafin                      => '2027-01-31 00:00',
         paractivaralfinal               => false,
         parexpansionaudienciahabilitada => false,
         parformheadline                  => 'Solicita información',
         parformdetalles                  => 'Te contactamos en 24 horas',
         parformmensajeconfirmacion      => '¡Gracias por tu interés!',
         parprivacypolicyurl             => 'https://www.ejemplo.com/privacidad',
         parprivacypolicytexto           => 'Aviso de privacidad',
         parpreguntaspredefinidas         => 'FIRST_NAME;LAST_NAME;EMAIL',
         parpreguntaspersonalizadas       => NULL,                       -- textos separados por ;
         parsegmentacionjson              => NULL);                      -- núcleo de targetingCriteria; NULL = sin audiencia

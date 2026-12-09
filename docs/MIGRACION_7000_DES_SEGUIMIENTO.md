# Seguimiento: migración de las funciones de ApiLambda a 7000_DES (`SQL Postgre`)

**Actualizado (UTC):** 2026-12-08T22:15Z · Bitácora de cambios: [MIGRACION_7000_DES_BITACORA.md](MIGRACION_7000_DES_BITACORA.md) · Respaldos: `sql/postgresql/backupMigrate/`

Objetivo: reemplazar los stubs (`RAISE EXCEPTION`) de los scripts de PostgreSQL de 7000_DES por las funciones de `sql/postgresql/`, en el esquema `dbo`, de una en una o en grupos pequeños para reducir el riesgo. Se supone una base donde estas funciones nunca se instalaron: sin `DROP` ni `GRANT`.

`C:\Users\jponce\dev\7000_DES\SQL Postgre` es un workspace de TFVC (`$/7000_DES/SQL Postgre`): los archivos son de solo lectura hasta hacer checkout. El usuario modifica esos `.sql` personalmente. Las versiones preparadas y probadas están en `sql/postgresql/migracion7000/`.

Desde el 2026-12-08, las 14 funciones de `sql/postgresql/` usan los nombres de parámetro de su función original (`par...`, los de los stubs de 7000_DES). Desde ADR-026 el timeout de `http` se fija con `set_config` al inicio del cuerpo (Aurora rechaza el `SET` en la definición). Lo que hay que cambiar al migrar es el nombre `dbo.`, las referencias calificadas, el delimitador `$body$` y quitar `DROP` y `GRANT`.

## Estado

| # | Función ApiLambda | Nombre en 7000_DES | Archivo destino | Estado |
|---|---|---|---|---|
| 1 | `sendsmtp` | `dbo.sendsmtp` | `Tablas/52 eLearning/53 SendSMTP.sql` | Preparada en `migracion7000/` y probada; la aplica el usuario |
| 2 | `crmgmailcorreoenvia` | `dbo.crmgmailcorreoenvia` | `SPOtros/05 SendPushApp/18 CRMGmailCorreoEnvia.sql` (+ quitar stub de `00_Restante`) | Preparada en `migracion7000/` y probada; la aplica el usuario |
| 3 | `outlook360sendmail` | `dbo.crmoutlookcorreoenvia` | `SPOtros/05 SendPushApp/19 CRMOutlookCorreoEnvia.sql` (+ quitar stub de `00_Restante`) | Preparada en `migracion7000/` y probada; la aplica el usuario |
| 4 | `crmmailchimpenviarcorreo` | `dbo.crmmailchimpenviarcorreo` | `SPOtros/05 SendPushApp/17 CRMMailchimpEnviarCorreo.sql` | Pendiente |
| 5 | `crmtwilioenviarsms` | `dbo.crmtwilioenviarsms` | `25 CRMTwilioEnviarSms.sql` | Pendiente |
| 6 | `crmtwilioenviarwhatsapp` | `dbo.crmtwilioenviarwhatsapp` | `24 CRMTwilioEnviarWhatsapp.sql` | Pendiente |
| 7 | `crmtwilioenviarwhatsapptemplate` | `dbo.crmtwilioenviarwhatsapptemplate` | Archivo nuevo (propuesta: `29 CRMTwilioEnviarWhatsappTemplate.sql`) | Pendiente; sin equivalente en 7000_DES ni en SQL Server |
| 8 | `crmmetaverestatusanuncio` | `dbo.crmmetaverestatusanuncio` | `21 CRMMetaVerEstatusAnuncio.sql` | Pendiente |
| 9 | `crmmetaactualizarestatusanuncio` | `dbo.crmmetaactualizarestatusanuncio` | `22 CRMMetaActualizarEstatusAnuncio.sql` | Pendiente |
| 10 | `crmmetaobtenerprospectos` | `dbo.crmmetaobtenerprospectos` | `23 CRMMetaObtenerProspectos.sql` | Pendiente |
| 11 | `crmmetacrearanuncio` | `dbo.crmmetacrearanuncio` | `20 CRMMetaCrearAnuncio.sql` | Pendiente |
| 12 | `getcampaignstatus` | `dbo.crmliverestatuspublicidad` | `28 CRMLIVerEstatusPublicidad.sql` | Pendiente |
| 13 | `cambiarestadopublicidad` | `dbo.crmlicambiarestatuspublicidad` | `27 CRMLICambiarEstatusPublicidad.sql` | Pendiente |
| 14 | `crearpublicidadcompleta` | `dbo.crmlicrearpublicidad` | `26 CRMLICrearPublicidad.sql` | Pendiente |
| 15 | `crmtwiliomotivo` (auxiliar) | `dbo.crmtwiliomotivo` | Archivo nuevo (propuesta: `31 CRMTwilioMotivo.sql`) | Pendiente; migrar junto con la primera función de Twilio |
| 16 | `crmmetamotivo` (auxiliar) | `dbo.crmmetamotivo` | Archivo nuevo (propuesta: `30 CRMMetaMotivo.sql`) | Pendiente; migrar junto con la primera función de Meta |
| 17 | `linkedinmotivo` (auxiliar) | `dbo.linkedinmotivo` | Archivo nuevo (propuesta: `32 LIMotivo.sql`) | Pendiente; migrar junto con la primera función de LinkedIn |
| — | `dbo.EncriptaCredenciales` (antes `fn_encrypt_credentials`) | `dbo.EncriptaCredenciales` | `29 EncriptaCredenciales.sql` (y una copia en `00_Restante`) | Creada por el usuario. Requisito de todas las demás; `DesencriptaCredenciales` quedó comentada |

Todas las rutas sin carpeta están en `SPOtros/05 SendPushApp/`. El orden de la tabla va de menor a mayor riesgo: las de solo lectura (consultas de estado) antes que las que cambian algo, y las que gastan presupuesto (crear anuncio o campaña) al final.

## Requisitos comunes (antes de la primera función)

- `dbo.EncriptaCredenciales(jsonb)` creada en `dbo`. Las funciones migradas la llaman calificada.
- pgcrypto y la extensión `http` (pgsql-http 1.5 o superior) instaladas en un esquema que esté en el search_path de las sesiones que llaman: `dbo.EncriptaCredenciales` llama a `pgp_sym_encrypt` y las funciones a `http_post` sin calificar, igual que `fnPassword512` (`digest`) e `IntelisisServiceAPI` (`http`). Probado: con pgcrypto en `dbo` y una sesión sin `dbo` en el search_path, `dbo.EncriptaCredenciales` falla con «no existe la función pgp_sym_encrypt». Solución: `SET search_path = dbo, public, pg_temp` en la definición de `dbo.EncriptaCredenciales`.
- Para las funciones auxiliares `*motivo`, que reciben un `http_response`, la extensión `http` debe existir antes de crearlas.
- `dbo.version2.apiserviciosurl` ya existe en `Tablas/05 Previo Tablas/36 Version2.sql` (`varchar(255)`). Hay que llenarla con el host del API (por ejemplo `https://apitest.fsociety.mx/`) en cada base.
- Quien llama necesita `SELECT` sobre `dbo.version2`. Sin ese permiso: «permiso denegado a la tabla version2».

## Procedimiento por función

1. Respaldar el archivo destino (y `00_Restante_05 SendPushApp.sql` si tiene un stub de la función) en `sql/postgresql/backupMigrate/<misma ruta>` y comprobar el hash.
2. Checkout en TFVC de los archivos a modificar.
3. Reemplazar solo el bloque `CREATE OR REPLACE FUNCTION ... $body$;` del stub. Conservar la cabecera de migración (actualizando las líneas que digan que es un stub) y los bloques comentados de SQL Server.
4. Adaptar el cuerpo: nombre `dbo.<nombre>`, `dbo.version2` y `dbo.EncriptaCredenciales` (y `dbo.<motivo>` si aplica) calificados, delimitador `$body$`, sin `DROP` ni `GRANT`.
5. Quitar el stub duplicado de `00_Restante_05 SendPushApp.sql` y dejar un comentario que apunte al archivo numerado.
6. Mantener UTF-8 sin BOM y CRLF; comprobar con `file` y con un diff que solo cambió lo previsto.
7. Revisar los SP que la llaman: número y orden de argumentos, en qué tipo de variable guardan `ok` y cómo deciden el éxito.
8. Probar en una base temporal con `dbo`, `http`, pgcrypto en `public`, `36 Version2.sql` y `dbo.EncriptaCredenciales`: instalar en los dos órdenes posibles con `00_Restante`, llamar con el patrón exacto de los SP contra la API PHP (`php -S`) y contra un servidor falso que responda 200, y borrar la base.
9. Registrar el resultado en la bitácora y actualizar esta tabla.

## Riesgos conocidos de las funciones pendientes

- **Tipos distintos de los del stub.** Con los mismos nombres y tipos, `CREATE OR REPLACE` reemplaza un stub ya instalado (comprobado con `sendsmtp` y Outlook). Si los tipos difieren, crea otra sobrecarga. Pasa con Gmail (`varchar(200)` / `varchar(500)`), `crmmetaobtenerprospectos` (`varchar(50)` en parámetros y columnas de resultado; si cambia el tipo de resultado, `CREATE OR REPLACE` falla) y LinkedIn (`varchar(n)`, `numeric(18,4)`, `ok varchar(10)`).
- **Stubs con `varchar` en `00_Restante`.** El stub de `crmmetaobtenerprospectos` declara los parámetros como `varchar(50)`, igual que pasaba con `crmgmailcorreoenvia`. Un `CREATE OR REPLACE` con tipos distintos no reemplaza el stub: crea otra sobrecarga, y los SP que pasan variables `varchar` siguen llamando al stub. Comprobado con Gmail en la base temporal. Siempre hay que quitar el stub de `00_Restante`, y en una base donde ya se hubiera instalado, hacer `DROP` de esa firma.
- **Stubs duplicados en `00_Restante`** (Mailchimp, Meta crear, ver y actualizar, Twilio WhatsApp y SMS). Los nombres de parámetro ya coinciden. Si `00_Restante` se ejecuta antes, la implementación lo reemplaza. Si se ejecuta después, falla («no se puede eliminar el valor por omisión», cuando la implementación tiene `DEFAULT`) o vuelve a dejar el stub en silencio. Hay que quitarlos de `00_Restante`.
- **`ok` en variables integer.** Mailchimp y Twilio devuelven `ok integer`, así que no tienen el problema que se corrigió en Gmail y Outlook (ver bitácora). Revisar cómo guarda cada SP el `ok` de Meta y LinkedIn, que es `text`.
- **`spCampanaDigitalResConsultar` (`crmmetaobtenerprospectos`).** Interpreta `fechacreacion` con `TO_TIMESTAMP(..., 'DD/MM/YYYY HH12:MI:SS AM')`, el formato del CLR. ApiLambda devuelve ISO 8601. Hay que cambiar la función o el SP.
- **`spCampanaGeneraAnuncio` (`crmmetacrearanuncio`, `crmlicrearpublicidad`).** Pasa las fechas como `varfechad::text` (timestamp sin zona) y el presupuesto como `ROUND(varvalorpordia, 2)::text`. Comprobar que la API los acepte antes de migrar. Además, crear un anuncio o una campaña consume presupuesto real: probar solo con datos que la API rechace en la validación.
- **`crmmetaobtenerprospectos`.** El stub devuelve columnas `varchar(50)` y ApiLambda devuelve `text`. Funciona igual con `SELECT INTO` / `INSERT ... SELECT`, pero no con `RETURN QUERY` en un SP que declare esas columnas como `varchar`.
- **LinkedIn (26 a 28).** Los stubs usan `varchar(n)`, `numeric(18,4)` y `ok varchar(10)`. Los nombres de la función cambian (`crearpublicidadcompleta` → `crmlicrearpublicidad`, etc.). No tienen duplicado en `00_Restante`.

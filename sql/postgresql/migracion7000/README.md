# migracion7000

Versiones de los scripts de `C:\Users\jponce\dev\7000_DES\SQL Postgre` (esquema `dbo`) con las funciones de ApiLambda en lugar de los stubs, listas para copiarlas sobre los originales. Cada archivo está en la misma ruta relativa que en `SQL Postgre`. Codificación UTF-8 sin BOM y CRLF, como los originales.

Etapa 1 (funciones de correo):

- `Tablas/52 eLearning/53 SendSMTP.sql` — `dbo.sendsmtp`
- `SPOtros/05 SendPushApp/18 CRMGmailCorreoEnvia.sql` — `dbo.crmgmailcorreoenvia`
- `SPOtros/05 SendPushApp/19 CRMOutlookCorreoEnvia.sql` — `dbo.crmoutlookcorreoenvia`
- `SPOtros/05 SendPushApp/00_Restante_05 SendPushApp.sql` — sin los stubs duplicados de Gmail y Outlook

Requisitos, diferencias con `sql/postgresql/correo/`, hashes y pruebas: [docs/MIGRACION_7000_DES_BITACORA.md](../../../docs/MIGRACION_7000_DES_BITACORA.md). Los originales están en `../backupMigrate/`.

# Continuidad entre sesiones

**Actualizado (UTC):** 2026-12-08T22:15Z

## Qué estamos construyendo

ApiLambda: API REST modular en ASP.NET Core 10 que sustituirá funciones CLR de SQL Server y luego integrará PostgreSQL y otros sistemas. Clean Architecture ligera + Vertical Slices, monolito modular, Windows y Linux. Requisitos originales: `idea.md`.

## Completado en la última sesión (2026-12-03)

- 2026-12-08: las 14 funciones y las 3 de `migracion7000/` llaman a `dbo.EncriptaCredenciales` (el usuario renombró `fn_encrypt_credentials`). Salida idéntica a la anterior contra la API PHP y el servidor falso 200. Pendiente: `SET search_path` y `dbo.` en el `COMMENT` de `29 EncriptaCredenciales.sql`; mensaje 400 de la API con el nombre anterior.
- 2026-12-08, ADR-026: el timeout de `http` pasó de `SET http.timeout_msec` en la definición a `PERFORM set_config('http.timeout_msec', 'N', true)` al inicio del cuerpo, porque Aurora (sin superusuario) rechaza el `SET`. Aplicado en las 14 funciones y en las 3 de `migracion7000/`; probado con un rol sin superusuario. Falta en 7000_DES `53 SendSMTP.sql` (lo cambia el usuario).
- 2026-12-08, ADR-025: las 14 funciones de `sql/postgresql/` usan los nombres de parámetro de su función original (`par...`, los stubs de 7000_DES; la plantilla de WhatsApp, los del CLR). Probado: misma salida que la versión `p_` en las 14 funciones contra la API PHP y contra un servidor falso 200. Las bases con la versión `p_` (por ejemplo `intelisis1`) necesitan `DROP FUNCTION` antes de reinstalar. El usuario modifica los `.sql` de 7000_DES personalmente (no hacer `tf checkout`); versiones `dbo` de correo listas en `sql/postgresql/migracion7000/`.
- 2026-12-08, migración a 7000_DES (`C:\Users\jponce\dev\7000_DES\SQL Postgre`, esquema `dbo`), etapa 1: `dbo.sendsmtp`, `dbo.crmgmailcorreoenvia` y `dbo.crmoutlookcorreoenvia` preparadas y probadas en una base temporal, pero **sin aplicar**: la carpeta es un workspace de TFVC y los archivos son de solo lectura hasta hacer checkout (decisión del usuario). Respaldos en `sql/postgresql/backupMigrate/`; bitácora en `docs/MIGRACION_7000_DES_BITACORA.md` (cambios, hashes, pruebas, hallazgos) y pendientes en `docs/MIGRACION_7000_DES_SEGUIMIENTO.md`. Gmail y Outlook devuelven `ok = '0'` en éxito y `sendsmtp` ignora los adjuntos vacíos (los SP de 7000_DES lo necesitan). La copia de ApiLambda `sql/postgresql/correo/sendsmtp.sql` tiene el mismo problema de adjuntos vacíos (pendiente).
- 2026-12-08, ADR-024: todas las funciones de `sql/postgresql/` (las 14, `fn_encrypt_credentials`, `fn_decrypt_credentials` y el instalador `InstalacionAPIServices.sql` del usuario) terminan con `GRANT EXECUTE ... TO PUBLIC`; se quitaron todos los `REVOKE`. `01_credenciales.sql`, que en disco había vuelto a la versión con tabla de clave, se reescribió con la clave fija dentro de `fn_encrypt_credentials` (y una copia en `fn_decrypt_credentials`). Reinstalado en `intelisis1`: 16/16 funciones con `EXECUTE` para `PUBLIC`.
- ADR-022 / MOD-902 (pedido en `update2.md`): credenciales cifradas. Guía completa en `docs/CIFRADO_CREDENCIALES.md`.
  - ADR-023 (aclaración del usuario): la clave compartida está **fija en el código** de los tres: la constante `v_clave` de `fn_encrypt_credentials` y `fn_decrypt_credentials` en `01_credenciales.sql` (sin esquema propio ni `SECURITY DEFINER`), `ClaveCredenciales.Valor` (Infrastructure) y `CLAVE_CREDENCIALES` (`phpApi/nucleo/Credenciales.php`). Deben ser idénticas; los vectores de prueba de ambos repositorios se generaron con ella. Es la única excepción a «Sin secretos en el repositorio». No copiar su valor en docs ni logs.
  - PostgreSQL: `sql/postgresql/seguridad/00_pgcrypto.sql` y `01_credenciales.sql` (`fn_encrypt_credentials`, `fn_decrypt_credentials`, clave fija en la constante `v_clave`). Las 14 funciones cifran sus credenciales y las envían en `credentials`; el resto de la carga no cambia.
  - .NET: `CredencialesCifradasMiddleware` + `.RequiereCredencialesCifradas(...)` en cada Endpoint de integración; descifrado con BouncyCastle 2.7.0 (`DescifradorCredencialesOpenPgp`). Sin configuración de clave. Sin modo en texto plano.
  - PHP (`C:\Users\jponce\projects\phpApi`, sin commit): `nucleo/Credenciales.php` con singpolyma/openpgp-php 0.7.0 vía Composer; `registrarRuta(..., credenciales: [...])`; workflow con `composer install` y `composer audit` (sin secreto de clave).
  - Prueba cruzada real con la clave fija en una base temporal: PostgreSQL → C# y PHP descifran los mismos mensajes 7/7; C# y PHP → PostgreSQL 7/7; las 14 funciones llegan a la validación de ambas APIs con las credenciales descifradas. 541/541 pruebas .NET, 126/126 PHP; grafo 2235 nodos / 5818 aristas.
- No se tocaron las bases existentes; la base temporal y su rol se eliminaron al terminar.

## Completado en la sesión 2026-12-02

- ADR-021 (pedido en `cambios.md`): se quitó `p_url` de las 14 funciones de `sql/postgresql/`. Cada una lee el host de `Version2.ApiServiciosUrl` (cero o un registro, sin filtros), valida que exista y no esté en blanco (si no, `RAISE EXCEPTION` sin llamar a la API) y concatena la ruta de su Endpoint. Sin wrappers ni funciones nuevas; las `*motivo` no cambian. Cada script hace `DROP FUNCTION IF EXISTS` de la firma anterior para no dejar dos sobrecargas.
- Probado en PostgreSQL 18.6 local contra `https://apitest.fsociety.mx` (versión PHP, hoy sin clave) en una base temporal ya eliminada. No se tocaron las bases existentes.

## Completado en la sesión 2026-11-24

- MOD-009 / ADR-020: módulo LinkedIn, migración de tres funciones del repositorio `C:\Users\jponce\source\repos\CLR_CRM_Linkedin` (`Wrappers/LinkedinFn.cs` + `Core/LinkedinAdsCoreService`): `dbo.CrearPublicidadCompleta`, `dbo.CambiarEstadoPublicidad` y `dbo.GetCampaignStatus`. El usuario pidió **solo esas tres** y la lógica del Core que usan; lo demás (cuentas, métricas, presupuesto, leads, video, Pause/ActivateCampaign) no se migró. Se permitían bibliotecas; se eligió `System.Text.Json`.
- Funciones `sql/postgresql/linkedin/` (`linkedinmotivo` primero) con la firma del CLR y sus resultados (`p_url` se quitó el 2026-12-02, ADR-021).
- Mejoras: validación previa completa, imágenes primero y en paralelo, formulario antes que grupo/campaña, POST sin reintentos, `creados` en el 502, presupuesto a 2 decimales, Id. numéricos (forman la URL), URL de subida solo de `linkedin.com`, versión 202610 configurable, límite de cuerpo de 150 MB solo en `/crear`.
- Probado contra el OAuth real de LinkedIn con credenciales ficticias y en PostgreSQL 18.6 en transacción revertida. 459/459 pruebas; grafo 1958 nodos / 5259 aristas.

## Completado en la sesión 2026-11-10 (Twilio)

- MOD-008 / ADR-019: módulo Twilio, migración de las tres funciones de `CRMCLR` que usan `Services/TwilioWhatsappService.cs`: `dbo.CRMTwilioEnviarSms`, `dbo.CRMTwilioEnviarWhatsapp` y `dbo.CRMTwilioEnviarWhatsappTemplate`. Mismos parámetros y formato (regla del usuario desde Mailchimp); funciones `sql/postgresql/twilio/` (`crmtwiliomotivo` primero) con `ok integer`: 0/NULL o -1/motivo.
- Mejoras: Account SID y Content SID validados (el SID forma la URL), E.164 en WhatsApp sin duplicar `whatsapp:`, extensión de URL con parámetros, más de 10 archivos es error, variables enviadas como texto, `52` solo se quita si sobra, motivo real del error en lugar del texto genérico.
- No se migró `ClrTwilio.SendWhatsappTwilio` (procedimiento que devuelve JSON por `SqlPipe`): el usuario confirmó que no se usa.
- Probado contra Twilio real con credenciales ficticias (20003) y en PostgreSQL 18.6 en transacción revertida. 340/340 pruebas; grafo 1523 nodos / 3798 aristas.

## Completado en la sesión 2026-11-09 (Mailchimp)

- MOD-007 / ADR-018: módulo Mailchimp, migración de `dbo.CRMMailchimpEnviarCorreo` (`Services/MailchimpCampaignService.cs` + `Auth.SendCampaingMailChimp` + `CRMCLR.CRMMailchimpEnviarCorreo` del repositorio CLR). El usuario pidió **no cambiar los parámetros ni cómo se reciben**: el JSON usa los siete nombres del CLR (`subject`, `fromName`, `replyTo`, `email`, `name`, `html`, `apiKey`) con `email`/`name` separados por `;`, y `crmmailchimpenviarcorreo` conserva la firma (más `p_url`) y el resultado `(ok integer, okref text)`: `NULL/NULL` en éxito, `-1` con motivo en error.
- Mejoras: validación previa; centro de datos `[a-z]+[0-9]+` (el CLR ponía cualquier texto en el host); sin crash por menos nombres que correos; apellido = resto del nombre; inválidos/repetidos/rechazados omitidos (`omitidos` + WARNING en PostgreSQL); segmento solo con aceptados; registro con 4 llamadas en paralelo; error real si el envío falla, con `creados`; HTML obligatorio (el CLR mandaba `<h1>Sin contenido</h1>`).
- Probado contra Mailchimp real con clave ficticia (401) y en PostgreSQL 18.6 en transacción revertida. 286/286 pruebas; grafo 1311 nodos / 3214 aristas.

## Completado en la sesión 2026-10-27 (Meta)

- MOD-006 / ADR-017: módulo Meta, migración de cuatro funciones de `CLR_Meta.MetaFacebookService` (`Services/MetaFacebookService.cs` del repositorio CLR) con las firmas de SQL Server que dio el usuario: `dbo.CRMMetaCrearAnuncio` (`CreateFullCampaign`, 31 parámetros con `@tituloAgradecimiento`, `@agradecimiento`, `@botonAgradecimiento`), `dbo.CRMMetaVerEstatusAnuncio`, `dbo.CRMMetaActualizarEstatusAnuncio` y `dbo.CRMMetaObtenerProspectos` (`CRMGetLeadsByAdId_KV`). Endpoints `POST /api/meta/anuncios/...`; token en `Authorization: Bearer`; validación previa; imagen primero; `creados` en el 502; política `OperacionLarga` (120 s) para crear. Funciones `sql/postgresql/meta/` (`crmmetamotivo` primero) con los resultados del CLR: `ok = '0'` con Id. del anuncio / estatus en español / estatus aplicado; prospectos con fila vacía si no hay datos o hay error (+ WARNING).
- Probado contra la Graph API real con un token ficticio (código 190) y en PostgreSQL 18.4 en transacción revertida. 233/233 pruebas; grafo 1080 nodos / 2573 aristas.
- No se migraron otros métodos de `MetaFacebookService` (solo los cuatro que pidió el usuario).

## Completado antes, el mismo día (2026-10-27)

- MOD-005 / ADR-016: `POST /api/correo/gmail/enviar`, migración de `GmailWorkspace.CorreoEnvia` (`Services/GmailWorkspace.cs` del repositorio CLR): cuenta de servicio (JSON) + usuario suplantado, JWT RS256 propio con `RSA.ImportFromPem`, token siempre en `oauth2.googleapis.com` (se ignora `token_uri`), mensaje MIME (`MensajeMimeGmail`) subido como `message/rfc822` al endpoint de carga de Gmail, adjuntos ≤ 18 MB, `ClasificadorErroresGmail`. Función `sql/postgresql/correo/crmgmailcorreoenvia.sql` (`ok = ''` éxito, `'-1'` error).
- Comprobado contra Google real con una cuenta ficticia: el endpoint de token responde `invalid_grant: Not a valid email or user ID.` tanto si falta el usuario como la cuenta de servicio.
- Discrepancia anotada: `CLRCRM_GmailCorreoEnvia.sql` (despliegue en SQL Server) declara `dbo.CRMGmailCorreoEnvia` con 7 parámetros (`@ApiKey`, …, `@Adjuntos NVARCHAR(MAX)`), mientras que el C# tiene 16 (5 pares nombre/archivo). Se migró la firma del C#; el usuario confirmó que es la que usan los llamantes (el script de despliegue está desactualizado).
- 149/149 pruebas; `verificar.sh` correcto; grafo 715 nodos / 1503 aristas.

## Completado en la sesión 2026-10-23

- MOD-004 / ADR-015: `POST /api/correo/outlook/enviar` refactorizado a `Outlook360Service.SendMail` (`Services/Outlook360Service.cs` del repositorio `C:\Users\jponce\me\API_CLR\CLR CRM Intelisis`, fuera de este): client credentials (tenant, client id, client secret), `POST /users/{remitente}/sendMail`, un único mensaje, `saveToSentItems = false`. Función `sql/postgresql/correo/outlook360sendmail.sql` (`ok = ''` éxito, `'-1'` error). La primera versión (ADR-013, flujo delegado de `OutlookService.cs`) y `crmoutlookpersonalenviarcorreo.sql` se eliminaron.
- Durante la sesión el usuario tenía la API en depuración en Visual Studio (bloquea `bin/Debug`): compilar y probar con `-c Release`.
- Rutas: el usuario confirmó `/api` sin versión (ADR-014). Pruebas, `.http`, `verificar.sh`, CLAUDE.md y documentación actualizados.
- Aviso dado al usuario: `Auth.cs` del repositorio CLR contiene credenciales reales en comentarios (Twilio, Mailchimp, Google/Microsoft); conviene rotarlas.

## Completado en la sesión 2026-10-22

- `sql/postgresql/correo/sendsmtp.sql` (ADR-012): equivalente PostgreSQL 18 de `dbo.SendSMTP` sobre pgsql-http. Misma firma que el CLR más `p_url` al inicio; devuelve `ok = '0'`/`''` o `ok = '-1'`/motivo. Probada en PostgreSQL 18.4 local (Windows) dentro de una transacción revertida; no se dejó instalada.
- Detectado: `Program.cs` mapeaba los Endpoints bajo `/api` y la documentación decía `/api/v1` (resuelto el 2026-10-23 con ADR-014).

## Completado en la sesión 2026-10-21

- Módulo Correo (MOD-003, ADR-011): `POST /api/correo/enviar`, migración de `SMTPCLR.EnvioMAIL` (`Utilerias_DES/CLR Source/CrmCLR/SMTPCLR.cs`, fuera de este repositorio).
- Clasificador de errores SMTP y tabla MIME portados a Infrastructure; validación previa en el handler; 200/400/502.
- 51/51 pruebas y `scripts/verificar.sh` correctos en Windows; grafo regenerado.

## Completado en la sesión 2026-10-13

- Etapas 0–5 de `idea.md`: esqueleto v1.1.1 creado y verificado.
- `GET /api/sistema/estado`, `/health/live`, `/health/ready`, OpenAPI (Development), ProblemDetails, logs JSON.
- Resiliencia entrante (timeout, concurrencia) y helper de HttpClient resiliente.
- 14 pruebas superadas en Windows y en Ubuntu 24.04 (WSL2); prueba de humo HTTP correcta en ambos.
- Graphify 0.9.80 integrado (`scripts/actualizar-grafo.sh`, `docs/GRAPHIFY.md`).
- Workflow CI para Windows y Linux (`.github/workflows/ci.yml`).
- SDK .NET 10.0.402 instalado en WSL en `~/.dotnet` (sin sudo) para la verificación Linux.

## Incompleto

- Sin commits: el usuario debe decidir el primer commit y el push (también en `phpApi`, donde el usuario tiene además cambios propios sin confirmar en `README.md`, `docs/endpoints_payloads.txt` y `docs/postman/`).
- Cifrado de credenciales sin desplegar: instalar `sql/postgresql/seguridad/` y reinstalar las 14 funciones en cada base; desplegar ambas APIs con la misma clave fija; dar `SELECT` sobre `Version2` a los roles que llamen a las funciones (el `EXECUTE` ya es de `PUBLIC`, ADR-024). Las colecciones de Postman de `phpApi/docs/postman/` siguen con credenciales en claro.
- Aurora PostgreSQL 18: confirmar en el clúster que existen `pgcrypto` y, sobre todo, `http` (AWS no la lista para la versión 18; afecta a las 14 funciones).
- CI nunca ejecutado en GitHub.
- Sin acceso a datos ni autenticación.
- Funciones PostgreSQL sin instalar en las bases reales: antes hay que agregar `ApiServiciosUrl` a `Version2` (las bases locales `pg_master`, `pg_7000bk` y `pg7000_restore` tienen `dbo.version2` sin esa columna) y quitar la URL de las llamadas. `intelisis1` (local, pedido por el usuario para sus pruebas, 2026-12-03): se creó `public.version2` (`apiserviciosurl text`, un registro `https://apitest.fsociety.mx/`) y se instalaron `seguridad/00` y `01` y las 14 funciones nuevas (una sobrecarga cada una, todas leen `Version2` y cifran). Se reemplazaron la `sendsmtp` antigua con `p_url` y una `crmgmailcorreoenvia` anterior con los mismos tipos y otros nombres de parámetro (hubo que eliminarla antes: `CREATE OR REPLACE` no cambia nombres de parámetros). `probar-cifrado-cruzado.sh` contra `intelisis1`: 7/7 en todas las direcciones. `apitest.fsociety.mx` todavía no tiene desplegado el descifrado de `phpApi`: hasta desplegarlo, las funciones reciben un error.
- Envío por Outlook sin probar con una aplicación y un buzón reales de Microsoft 365.
- Envío por Gmail sin probar con una cuenta de servicio y un buzón reales de Google Workspace (el endpoint de carga solo se probó con servidor simulado).
- LinkedIn sin probar con credenciales reales: crear una publicidad en una cuenta publicitaria de pruebas (con `activarAlFinal = false`), cambiar su estado y consultarla; confirmar que la versión 202610 sigue activa.
- Twilio sin probar con una cuenta real: SMS, WhatsApp (Sender o Sandbox) y una plantilla aprobada; confirmar `+521` para México.
- Mailchimp sin probar con una API key real: enviar una campaña a una audiencia de pruebas con la dirección de respuesta en un dominio verificado.
- Meta sin probar con un access token real: crear un anuncio en una cuenta publicitaria de pruebas, consultar/cambiar su estatus y leer prospectos de prueba (herramienta de pruebas de anuncios para clientes potenciales de Meta).
- Correo sin prueba contra un servidor SMTP real; requiere autenticación de la API (o lista de servidores permitidos) antes de exponerse fuera de la red interna.

## Revisar antes de continuar

1. `git status` y `git log` — ¿se hizo ya el primer commit?
2. `dotnet build && dotnet test` — confirmar 0 advertencias y 541/541 (o más) pruebas; en `phpApi`, `composer install` y `php pruebas/ejecutar.php` (126/126).
3. `docs/ESTADO_PROYECTO.md` y `docs/BITACORA_MODULOS.md`.
4. Si existe push: estado del workflow CI en GitHub.

## Siguiente acción recomendada

Configurar la clave de credenciales real y desplegar el cifrado (ver «Incompleto»), comprobándolo con `scripts/probar-cifrado-cruzado.sh` contra cada base. Probar el envío de correo con una cuenta SMTP de pruebas (ver `ApiLambda.Api/ApiLambda.Api.http`). Primer commit y push (`git add --chmod=+x scripts/*.sh` para conservar el bit ejecutable) y comprobar CI. Después, pedir al usuario la primera función CLR a migrar y crear su Vertical Slice siguiendo el patrón del módulo Sistema.

## Comandos exactos de validación

```bash
dotnet restore
dotnet build
dotnet test
dotnet run --project ApiLambda.Api
curl http://localhost:5099/api/sistema/estado
curl http://localhost:5099/health/ready
./scripts/verificar.sh
```

Linux en WSL desde Windows (SDK en `~/.dotnet`): copiar el repo a ext4 sin `bin/obj` y ejecutar `./scripts/verificar.sh` con `DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH`.

## Consultas Graphify útiles

Regenerar primero (no se versiona): `./scripts/actualizar-grafo.sh`

```bash
graphify god-nodes --top 10
graphify explain "ObtenerEstadoSistemaHandler"
graphify explain "ApiLambda.Application"
graphify affected "IInformacionAplicacion"
graphify path "SistemaEndpoints" "IInformacionAplicacion" --undirected
graphify explain "EnviarCorreoHandler"
graphify explain "EnviarCorreoGmailHandler"
graphify affected "IClienteGmail"
graphify explain "CrearAnuncioMetaHandler"
graphify affected "IClienteMeta"
graphify explain "EnviarCampanaMailchimpHandler"
graphify affected "IClienteMailchimp"
graphify affected "IClienteTwilio"
graphify explain "CrearPublicidadLinkedinHandler"
graphify affected "IClienteLinkedin"
graphify affected "IEnviadorCorreo"
graphify affected "IDescifradorCredenciales"
graphify explain "CredencialesCifradasMiddleware"
```

Recordatorio: `Program.cs` y la resolución por DI no aparecen en el grafo; verificar en el código.

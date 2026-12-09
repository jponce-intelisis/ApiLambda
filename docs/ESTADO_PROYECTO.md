# Estado del proyecto

**Última actualización (UTC):** 2026-12-08T22:15Z

## Etapa actual

Etapas 0–5 de `idea.md` completadas (esqueleto v1.1.1). **Migración de funciones CLR en curso:** módulo Correo con SMTP (`SMTPCLR.EnvioMAIL`), Outlook (`Outlook360Service.SendMail`) y Gmail (`GmailWorkspace.CorreoEnvia`) implementados y probados (sin envíos reales). Módulo Meta (`MetaFacebookService`: crear anuncio, ver/actualizar estatus, prospectos) implementado y probado (sin crear un anuncio real). Módulo Mailchimp (`dbo.CRMMailchimpEnviarCorreo`) implementado y probado (sin enviar una campaña real). Módulo Twilio (SMS, WhatsApp y plantilla de WhatsApp) implementado y probado (sin enviar un mensaje real). Módulo LinkedIn (`dbo.CrearPublicidadCompleta`, `dbo.CambiarEstadoPublicidad`, `dbo.GetCampaignStatus`) implementado y probado (sin crear una publicidad real). Credenciales cifradas entre PostgreSQL y las APIs .NET y PHP (ADR-022) implementado y probado de extremo a extremo con una base temporal (sin desplegar).

## Objetivo vigente

Disponer de un esqueleto portable, probado y documentado, independiente de base de datos, sobre el que añadir módulos que sustituyan funciones CLR de SQL Server.

## Último avance completado

- 2026-12-08 — Las funciones PostgreSQL llaman a `dbo.EncriptaCredenciales` (antes `fn_encrypt_credentials`). Comportamiento idéntico en las pruebas.
- 2026-12-08 — Timeout de `http` con `set_config` en el cuerpo de las funciones (ADR-026), para poder instalarlas en Aurora sin superusuario. Probado con un rol sin superusuario y un servidor que tarda 7 s.
- 2026-12-08 — Parámetros de las 14 funciones PostgreSQL con los nombres de la función original (ADR-025). Comportamiento idéntico al anterior en las pruebas. Versiones `dbo` de las funciones de correo en `sql/postgresql/migracion7000/`, para que el usuario las aplique en 7000_DES.
- 2026-12-08 — Migración de las funciones de correo a los scripts de 7000_DES (`dbo`), etapa 1: preparada y probada en una base temporal; pendiente de aplicar tras el checkout en TFVC. Ver `docs/MIGRACION_7000_DES_BITACORA.md` y `docs/MIGRACION_7000_DES_SEGUIMIENTO.md`.
- 2026-12-08 — Funciones PostgreSQL accesibles para cualquier usuario (ADR-024): `GRANT EXECUTE ... TO PUBLIC` en todos los scripts, sin `REVOKE`; clave fija dentro de `fn_encrypt_credentials`. Probado en una base temporal (instalación sobre una versión con esquema `apilambda_seguridad` y funciones revocadas, reinstalación, rol sin permisos, prueba cruzada 7/7, 14 funciones contra la API PHP) y aplicado en `intelisis1`.
- 2026-12-03 — Clave compartida fija en el código (ADR-023): la misma constante en `01_credenciales.sql` (`v_clave` en `fn_encrypt_credentials` y `fn_decrypt_credentials`, sin esquema `apilambda_seguridad` ni `SECURITY DEFINER`), `ClaveCredenciales.Valor` (.NET) y `CLAVE_CREDENCIALES` (PHP); se eliminaron la tabla de clave, la opción `CifradoCredenciales:Clave` y el secreto `APILAMBDA_CLAVECREDENCIALES`. La API ya no necesita configuración para arrancar.
- 2026-12-03 — Credenciales cifradas (MOD-902, ADR-022, `docs/CIFRADO_CREDENCIALES.md`): `fn_encrypt_credentials`/`fn_decrypt_credentials` con pgcrypto (`pgp_sym_encrypt`, AES-256, MDC); las 14 funciones envían sus credenciales cifradas en `credentials`; la API .NET las descifra en un middleware (BouncyCastle) antes del model binding y no arranca sin `CifradoCredenciales:Clave`; la versión PHP las descifra con openpgp-php; sin modo en texto plano.
- 2026-12-02 — Funciones PostgreSQL sin `p_url` (ADR-021): las 14 funciones de `sql/postgresql/` leen el host del API de `Version2.ApiServiciosUrl` y le agregan la ruta de su Endpoint; sin configuración válida lanzan una excepción. Cada script elimina la sobrecarga anterior con `p_url`.
- 2026-11-24 — Módulo LinkedIn (MOD-009): `POST /api/linkedin/campanas/{crear,estado/cambiar,estado/consultar}` sustituyen a `dbo.CrearPublicidadCompleta`, `dbo.CambiarEstadoPublicidad` y `dbo.GetCampaignStatus` del repositorio `CLR_CRM_Linkedin`; API REST versionada (202610 por defecto), validación previa, imágenes primero y en paralelo, POST sin reintentos, `creados` en fallos parciales, límite de cuerpo de 150 MB solo en `/crear`; funciones PostgreSQL en `sql/postgresql/linkedin/`; ADR-020.
- 2026-11-10 — Módulo Twilio (MOD-008): `POST /api/twilio/{sms/enviar,whatsapp/enviar,whatsapp/plantilla/enviar}` sustituyen a `dbo.CRMTwilioEnviarSms`, `dbo.CRMTwilioEnviarWhatsapp` y `dbo.CRMTwilioEnviarWhatsappTemplate` con los mismos parámetros y formato; validación previa (Account SID que forma la URL, E.164, archivos, variables), errores de Twilio traducidos; funciones PostgreSQL en `sql/postgresql/twilio/`; ADR-019.
- 2026-11-09 — Módulo Mailchimp (MOD-007): `POST /api/mailchimp/campanas/enviar` sustituye a `dbo.CRMMailchimpEnviarCorreo` con los mismos siete parámetros y formato; validación previa, centro de datos restringido (sin desvío de host), contactos inválidos/rechazados omitidos e informados, registro en paralelo, error real si Mailchimp no envía (el CLR devolvía éxito), política `OperacionLarga`; función PostgreSQL `crmmailchimpenviarcorreo` con la firma y el resultado del CLR; ADR-018.
- 2026-10-27 — Módulo Meta (MOD-006): `POST /api/meta/anuncios/{crear,estatus/consultar,estatus/actualizar,prospectos/consultar}` sustituyen a `dbo.CRMMetaCrearAnuncio`, `dbo.CRMMetaVerEstatusAnuncio`, `dbo.CRMMetaActualizarEstatusAnuncio` y `dbo.CRMMetaObtenerProspectos` (Graph API v23.0, token en cabecera, validación previa, imagen primero, `creados` en fallos parciales, política de timeout `OperacionLarga` de 120 s) y funciones PostgreSQL en `sql/postgresql/meta/`; ADR-017.
- 2026-10-27 — Módulo Correo por Gmail (MOD-005): `POST /api/correo/gmail/enviar` sustituye a `GmailWorkspace.CorreoEnvia` (cuenta de servicio con delegación de todo el dominio, JWT RS256 propio, subida `message/rfc822` a la API de Gmail) y función PostgreSQL `crmgmailcorreoenvia`; ADR-016.
- 2026-10-23 — Rutas sin versión: los Endpoints se publican bajo `/api` (ADR-014); código, pruebas, `.http`, `verificar.sh` y documentación alineados.
- 2026-10-23 — Módulo Correo por Outlook (MOD-004) refactorizado a `Outlook360Service.SendMail`: `POST /api/correo/outlook/enviar` con Microsoft Graph y credenciales de aplicación (tenant, client id, client secret, remitente) y función PostgreSQL `outlook360sendmail`; ADR-015 (reemplaza a ADR-013).
- 2026-10-22 — Función PostgreSQL 18 `sendsmtp` (`sql/postgresql/correo/sendsmtp.sql`): equivalente de `dbo.SendSMTP` que llama al Endpoint de correo con la extensión `http`; la URL es el primer parámetro; ADR-012.
- 2026-10-21 — Módulo Correo (MOD-003): `POST /api/correo/enviar` con la lógica de `SMTPCLR.EnvioMAIL` y su clasificador de errores; ADR-011.

Anterior (2026-10-13):

- Solución `ApiLambda.slnx` (.NET 10, C# 14) con Api, Application, Contracts, Infrastructure y Tests.
- Módulo Sistema: `GET /api/sistema/estado`.
- Health Checks `/health/live` y `/health/ready`; ProblemDetails; logging JSON en Production; OpenAPI en Development.
- Resiliencia: timeout y concurrencia entrantes; helper de HttpClient resiliente.
- Scripts `verificar.sh` y `actualizar-grafo.sh`; workflow de CI; documentación y ADR.

## Estado real de compilación y pruebas

2026-12-03 (clave fija, ADR-023), Windows 10 (SDK 10.0.404), PostgreSQL 18.6, base temporal ya eliminada: `scripts/verificar.sh` correcto — build Release con 0 advertencias, **541/541 pruebas**, prueba de humo sin configurar clave (credenciales en claro → 400). PHP 8.2.0: **126/126**. Vectores regenerados con la clave fija. `scripts/probar-cifrado-cruzado.sh` → PostgreSQL→PostgreSQL 7/7, **PostgreSQL→C# 7/7, PostgreSQL→PHP 7/7**, C#→PostgreSQL 7/7, PHP→PostgreSQL 7/7 (las tres copias de la clave coinciden). `scripts/prueba-cruzada/funciones.sql` contra la API .NET (Production) y contra `php -S`, ambas sin configuración de clave: 13/13 resultados con 400 de validación, 0 rechazos de credenciales, SID de Twilio intacto 3/3. Grafo: 2235 nodos, 5818 aristas.

2026-12-03 (credenciales cifradas, versión con clave configurable), Windows 10 (SDK 10.0.404), PostgreSQL 18.6 con pgcrypto 1.4 y pgsql-http, en una base temporal ya eliminada: `scripts/verificar.sh` correcto — build Release con 0 advertencias, **548/548 pruebas**, prueba de humo HTTP correcta (con clave efímera; credenciales en claro → 400). PHP 8.2.0: `php pruebas/ejecutar.php` **128/128**; `composer audit` sin avisos. Con una clave aleatoria de 64 caracteres (no mostrada): `scripts/probar-cifrado-cruzado.sh` → PostgreSQL→PostgreSQL 7/7, **PostgreSQL→C# 7/7 y PostgreSQL→PHP 7/7 con los mismos mensajes**, C#→PostgreSQL 7/7, PHP→PostgreSQL 7/7 (acentos, comillas, barra invertida, CRLF, tabulador, controles, emoji, CJK, JSON anidado, 16 KB); con otra clave falla con `ClaveIncorrecta`. `scripts/prueba-cruzada/funciones.sql`: las 14 funciones contra la API .NET (Kestrel, Production) y contra `php -S` → 400 de validación del caso de uso en todas, ningún rechazo de credenciales, SID con caracteres especiales intacto, ≈ 47 MB de LinkedIn sin 413; los logs no contienen la clave ni las credenciales. No se contactó a servicios externos. Grafo: 2250 nodos, 5850 aristas. Linux no reverificado.

2026-12-02 (funciones PostgreSQL sin `p_url`), Windows 10, PostgreSQL 18.6 con pgsql-http 1.7, en una base temporal ya eliminada: se instalaron las versiones anteriores y luego las nuevas; queda una sola sobrecarga por función y ninguna con `p_url`. `Version2` sin registros, con NULL y con espacios → excepción `No existe una URL válida de ApiServiciosUrl en Version2`. Con `' https://apitest.fsociety.mx/ '` (versión PHP) y datos vacíos, las 14 funciones reciben el 400 de validación de su propio Endpoint (ninguna 404) y devuelven `ok = -1` con esos mensajes; no se contactó a servicios externos. Grafo: 1957 nodos, 5258 aristas. No se ejecutaron `dotnet build`/`dotnet test`: no cambió código C#.

2026-11-24 (LinkedIn), Windows 10 (SDK 10.0.404): `scripts/verificar.sh` correcto — build Release con 0 advertencias, **459/459 pruebas**, prueba de humo HTTP correcta. Manual: los tres Endpoints contra el OAuth real de LinkedIn con credenciales ficticias (502 clasificado; el secreto no aparece en el log), límite de 150 MB en `/crear` frente a 413 en `/estado/consultar`, y las cuatro funciones de `sql/postgresql/linkedin/` en PostgreSQL 18.6 en transacción revertida (incluida la ruta 200 contra un servidor falso). Grafo: 1958 nodos, 5259 aristas. Linux no reverificado.

2026-11-10 (Twilio), Windows 10 (SDK 10.0.402): `scripts/verificar.sh` correcto — build Release con 0 advertencias, **340/340 pruebas**, prueba de humo HTTP correcta. Manual: los tres Endpoints contra Twilio real con credenciales ficticias (20003 → 502 clasificado; el token no aparece en el log) y las funciones de `sql/postgresql/twilio/` en PostgreSQL 18.6 en transacción revertida (incluida la ruta 200 contra un servidor falso). Grafo: 1523 nodos, 3798 aristas. Linux no reverificado.

2026-11-09 (Mailchimp), Windows 10 (SDK 10.0.402): `scripts/verificar.sh` correcto — build Release con 0 advertencias, **286/286 pruebas**, prueba de humo HTTP correcta. Manual: Endpoint contra Mailchimp real con clave ficticia (401 → 502 clasificado; la clave no aparece en el log) y `crmmailchimpenviarcorreo` en PostgreSQL 18.6 en transacción revertida (incluidas las rutas 200 y 502 con `creados` contra un servidor falso). Grafo: 1311 nodos, 3214 aristas. Linux no reverificado.

2026-10-27 (Meta), Windows 10 (SDK 10.0.402): `scripts/verificar.sh` correcto — build Release con 0 advertencias, **233/233 pruebas**, prueba de humo HTTP correcta. Manual: los cuatro Endpoints de Meta contra la Graph API real con un token ficticio (código 190 → 502 clasificado; el token no aparece en el log) y las cinco funciones de `sql/postgresql/meta/` en PostgreSQL 18.4 en transacción revertida. Grafo: 1080 nodos, 2573 aristas. Linux no reverificado.

2026-10-27, Windows 10 (SDK 10.0.402): `scripts/verificar.sh` correcto — build Release con 0 advertencias, **149/149 pruebas**, prueba de humo HTTP correcta. Manual: endpoint de Gmail contra el endpoint de token real de Google (cuenta ficticia → 502 clasificado) y `crmgmailcorreoenvia` en PostgreSQL 18.4 en transacción revertida. Grafo: 715 nodos, 1503 aristas. Linux no reverificado.

2026-10-23, Windows 10 (SDK 10.0.402): `scripts/verificar.sh` correcto — build Release, **87/87 pruebas** (tras el refactor de Outlook), prueba de humo HTTP en `/api/sistema/estado` correcta. Grafo: 521 nodos, 993 aristas. Linux no reverificado.

2026-10-21, Windows 10 (SDK 10.0.402): `scripts/verificar.sh` correcto — build Release con 0 advertencias, **51/51 pruebas**, prueba de humo HTTP correcta. `curl` manual a `POST /api/correo/enviar`: 400 y 502 según lo esperado. Linux no reverificado tras el módulo Correo. Grafo: 361 nodos, 606 aristas.

Verificación del esqueleto (2026-10-13):

| Verificación | Windows 10 (SDK 10.0.402) | Ubuntu 24.04 WSL2 (SDK 10.0.402) |
|---|---|---|
| `dotnet restore` | Correcto | Correcto |
| `dotnet build` (warnings as errors) | Debug y Release correctos, 0 advertencias | Release correcto, 0 advertencias |
| `dotnet test` | 14/14 superadas | 14/14 superadas |
| Solicitud HTTP real al endpoint de estado | 200, JSON correcto | 200, JSON correcto |
| Health Checks | 200 `Healthy` | 200 `Healthy` |
| GitHub Actions | No ejecutado | No ejecutado |

Graphify 0.9.80: grafo generado y verificado (194 nodos, 255 aristas).

## Archivos creados o modificados en esta etapa

2026-12-03 (credenciales cifradas): `sql/postgresql/seguridad/`, las 14 funciones de `sql/postgresql/{correo,linkedin,mailchimp,meta,twilio}/`, `ApiLambda.Application/Abstracciones/IDescifradorCredenciales.cs`, `ApiLambda.Infrastructure/Seguridad/`, `ApiLambda.Infrastructure/DependencyInjection.cs`, `ApiLambda.Infrastructure.csproj`, `Directory.Packages.props`, `ApiLambda.Api/Seguridad/`, los cinco `*Endpoints.cs`, `Program.cs`, `ApiLambda.Api.csproj` (`InternalsVisibleTo`), `ApiLambda.Api.http`, `ApiLambda.Tests/Unit/Seguridad/`, `ApiLambda.Tests/Integration/{CredencialesCifradasTests,CifradoCredencialesHandler}.cs` y los siete `*EndpointsTests.cs`, `ApiLambda.Tests.csproj`, `scripts/{verificar.sh,vectores-cifrado.sql,probar-cifrado-cruzado.sh}`, `scripts/prueba-cruzada/`, `README.md` y `docs/` (incluye `CIFRADO_CREDENCIALES.md`). En `phpApi`: `nucleo/Credenciales.php`, `nucleo/{Rutas,Configuracion}.php`, `index.php`, `modulos/*/*Endpoints.php`, `configuracion.local.ejemplo.php`, `composer.json`, `composer.lock`, `.gitignore`, `.htaccess`, `.github/workflows/desplegar.yml`, `pruebas/`, `README.md` y `docs/GUIA_TRADUCCION.md`.

2026-12-02 (sin `p_url`): las 14 funciones de `sql/postgresql/{correo,linkedin,mailchimp,meta,twilio}/` (las `*motivo.sql` no cambian) y `docs/`.

2026-11-24 (LinkedIn): `ApiLambda.Contracts/Linkedin/`, `ApiLambda.Application/Abstracciones/IClienteLinkedin.cs`, `ApiLambda.Application/Linkedin/`, `ApiLambda.Infrastructure/Linkedin/`, `ApiLambda.Api/Linkedin/LinkedinEndpoints.cs`, `Program.cs`, registros DI, `ApiLambda.Api.http`, `ApiLambda.Tests/Unit/Linkedin/`, `ApiLambda.Tests/Integration/LinkedinEndpointsTests.cs`, `sql/postgresql/linkedin/`, `README.md` y `docs/`.

2026-11-10 (Twilio): `ApiLambda.Contracts/Twilio/`, `ApiLambda.Application/Abstracciones/IClienteTwilio.cs`, `ApiLambda.Application/Twilio/`, `ApiLambda.Infrastructure/Twilio/`, `ApiLambda.Api/Twilio/TwilioEndpoints.cs`, `Program.cs`, registros DI, `ApiLambda.Api.http`, `ApiLambda.Tests/Unit/Twilio/`, `ApiLambda.Tests/Integration/TwilioEndpointsTests.cs`, `sql/postgresql/twilio/`, `README.md` y `docs/`.

2026-11-09 (Mailchimp): `ApiLambda.Contracts/Mailchimp/`, `ApiLambda.Application/Abstracciones/IClienteMailchimp.cs`, `ApiLambda.Application/Mailchimp/`, `ApiLambda.Infrastructure/Mailchimp/`, `ApiLambda.Api/Mailchimp/MailchimpEndpoints.cs`, `Program.cs`, registros DI, `ApiLambda.Api.http`, `ApiLambda.Tests/Unit/Mailchimp/`, `ApiLambda.Tests/Integration/MailchimpEndpointsTests.cs`, `sql/postgresql/mailchimp/crmmailchimpenviarcorreo.sql`, `README.md` y `docs/`.

2026-10-27 (Meta): `ApiLambda.Contracts/Meta/`, `ApiLambda.Application/Abstracciones/IClienteMeta.cs`, `ApiLambda.Application/Meta/`, `ApiLambda.Infrastructure/Meta/`, `ApiLambda.Api/Meta/MetaEndpoints.cs`, `ApiLambda.Api/Configuracion/{ResilienciaOptions,ResilienciaEntranteExtensions}.cs`, `appsettings.json`, `Program.cs`, registros DI, `ApiLambda.Api.http`, `ApiLambda.Tests/Unit/Meta/`, `ApiLambda.Tests/Integration/MetaEndpointsTests.cs`, `sql/postgresql/meta/`, `README.md` y `docs/`.

2026-10-27 (Gmail): `ApiLambda.Contracts/Correo/EnviarCorreoGmailRequest.cs`, `ApiLambda.Application/Abstracciones/IClienteGmail.cs`, `ApiLambda.Application/Correo/EnviarCorreoGmail/`, `ApiLambda.Infrastructure/Correo/{ClienteGmailApi,MensajeMimeGmail,ClasificadorErroresGmail}.cs`, registros DI, `CorreoEndpoints.cs`, `ApiLambda.Api.http`, pruebas Unit/Integration de Gmail, `sql/postgresql/correo/crmgmailcorreoenvia.sql`, `README.md` y `docs/`.

2026-10-21: `ApiLambda.Contracts/Correo/`, `ApiLambda.Application/Correo/`, `ApiLambda.Application/Abstracciones/{IEnviadorCorreo,MensajeCorreo}.cs`, `ApiLambda.Infrastructure/Correo/`, `ApiLambda.Api/Correo/`, `ApiLambda.Tests/Unit/Correo/`, `ApiLambda.Tests/Integration/CorreoEndpointsTests.cs`, registros DI, `Program.cs`, `Directory.Packages.props`, `ApiLambda.Infrastructure.csproj`, `ApiLambda.Api.http`, `scripts/actualizar-grafo.sh`, `README.md` y `docs/`.

Etapa anterior: Todo el contenido del repositorio salvo `idea.md` (ver `git status`): `ApiLambda.*`, `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `.editorconfig`, `.gitattributes`, `.gitignore`, `.graphifyignore`, `.github/workflows/ci.yml`, `scripts/`, `README.md`, `CLAUDE.md`, `docs/`.

## Problemas conocidos

- Credenciales cifradas: sin desplegar (solo instaladas en la base local `intelisis1`; ver CONTINUIDAD_CLAUDE.md). Falta instalar `sql/postgresql/seguridad/` y reinstalar las 14 funciones en cada base, y desplegar ambas APIs. La clave está fija en el código (ADR-023): queda en el historial de git de ApiLambda y `phpApi`, cualquier usuario de la base que lea `pg_proc` la ve, y cambiarla exige modificar los tres archivos y desplegar. Sin soporte de dos claves: cambiar la clave produce una ventana de `ok = -1`. Las colecciones de Postman de `phpApi` (sin versionar) envían credenciales en claro y ahora reciben 400.
- Aurora PostgreSQL 18: la documentación de AWS lista pgcrypto 1.3, pero no la extensión `http` que usan las 14 funciones (riesgo previo al cifrado; confirmar en el clúster).
- Funciones PostgreSQL: requieren `Version2.ApiServiciosUrl` con el host del API en cada base; las bases locales `pg_master`, `pg_7000bk` y `pg7000_restore` tienen `dbo.version2` pero sin esa columna. La tabla se resuelve por el `search_path` del llamante. Los llamantes deben quitar el primer argumento (la URL). La clave `?clave=` de la versión PHP ya no se puede enviar.
- LinkedIn: no se ha creado una publicidad real (faltan credenciales y una cuenta publicitaria de pruebas); las cargas siguen el esquema del CLR y no se validaron contra la versión 202610 real. El refresh token y el Client Secret viajan en cada solicitud: solo red interna hasta que exista autenticación. `Sql/CrearPublicidadCompleta_Test.sql` del repositorio CLR contiene valores con forma de refresh token en comentarios (avisado al usuario).
- Twilio: no se ha enviado un mensaje real (falta una cuenta de pruebas). El Auth Token viaja en cada solicitud: solo red interna hasta que exista autenticación.
- Mailchimp: no se ha enviado una campaña real (falta una API key de pruebas). Cada envío deja un segmento estático en la audiencia, como el CLR. La API key viaja en cada solicitud: solo red interna hasta que exista autenticación.
- Meta: no se ha creado un anuncio real (falta un access token y una cuenta publicitaria de pruebas); los valores fijos del CLR (`targeting_automation`, `is_adset_budget_sharing_enabled`, puja con tope) solo se comprobaron contra el código del CLR. El access token viaja en cada solicitud: solo red interna hasta que exista autenticación.
- Gmail: no se ha enviado con una cuenta de servicio real. La firma de `crmgmailcorreoenvia` es la del C# (5 pares nombre/archivo), confirmada por el usuario; el script `CLRCRM_GmailCorreoEnvia.sql` del repositorio CLR (7 parámetros) está desactualizado.
- El repositorio no tiene commits: nada está versionado todavía.
- Visual Studio 2022 (17.14.27, el instalado) no carga la solución: el SDK 10 requiere MSBuild 18. Usar Visual Studio 2026, VS Code + C# Dev Kit o la terminal.
- Graphify no extrae símbolos de `Program.cs` (top-level statements) ni la resolución por DI.
- El limitador de concurrencia y el timeout de solicitud no tienen prueba automatizada de carga.
- Correo: no se ha enviado contra un servidor SMTP real; el endpoint recibe credenciales y acepta cualquier servidor/puerto sin autenticación de la API (solo red interna hasta resolverlo); puerto 465 no soportado por `SmtpClient`.

## Dependencias pendientes

- PostgreSQL (Npgsql) — deliberadamente no incorporado.
- Autenticación/autorización — sin definir.
- Inventario de funciones CLR de SQL Server a sustituir — no disponible en el repositorio.

## Próxima tarea concreta

Generar la clave de credenciales real y configurarla en las tres partes; instalar el cifrado en la base de pruebas y validar con `scripts/probar-cifrado-cruzado.sh`. Después: probar `POST /api/correo/enviar` contra un servidor SMTP real con una cuenta de pruebas. Después: hacer el primer commit (con `git add --chmod=+x scripts/*.sh`), publicarlo en `origin` y comprobar que el workflow CI pasa en `ubuntu-latest` y `windows-latest`. Después: elegir la primera función CLR a migrar y crear su Vertical Slice.

## Comandos para verificar el estado

```bash
dotnet restore
dotnet build
dotnet test
dotnet run --project ApiLambda.Api          # luego: curl http://localhost:5099/api/sistema/estado
./scripts/verificar.sh                     # todo lo anterior + prueba de humo (Linux/Git Bash)
./scripts/actualizar-grafo.sh              # regenera y verifica el grafo
git status
```

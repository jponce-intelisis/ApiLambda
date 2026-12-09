# Decisiones arquitectónicas (ADR)

Formato inspirado en Architecture Decision Records. Solo se registran decisiones con impacto en la estructura, las dependencias o la operación. Estados: Propuesta, Aceptada, Reemplazada.

---

## ADR-001 — Clean Architecture ligera + Vertical Slices en un monolito modular

- **Fecha:** 2026-10-13 · **Estado:** Aceptada
- **Contexto:** ApiLambda sustituirá funciones CLR de SQL Server por servicios HTTP y crecerá por módulos funcionales. Se necesita aislar la lógica de aplicación de ASP.NET Core y de los proveedores de datos (PostgreSQL más adelante) sin la sobrecarga de microservicios.
- **Decisión:** Cuatro proyectos de producción con dependencias en una sola dirección:
  - `Api → Application`, `Api → Infrastructure` (solo composición).
  - `Application → Contracts`.
  - `Infrastructure → Application` (implementa sus abstracciones).
  - `Contracts` no depende de ningún proyecto de la solución.
  - `Tests` referencia los cuatro proyectos porque contiene pruebas Unit, Integration y de arquitectura.

  Cada caso de uso vive en `Application/<Modulo>/<CasoDeUso>/` con su handler; sus Endpoints en `Api/<Modulo>/`. Las interfaces se crean solo en límites de infraestructura (p. ej. `IInformacionAplicacion`).
- **Alternativas:** capas clásicas con servicios genéricos (concentran lógica no relacionada); microservicios (coste operativo injustificado); MediatR/CQRS completo (indirección sin beneficio para casos de uso simples).
- **Consecuencias:** las reglas se verifican en `ApiLambda.Tests/Arquitectura/ReglasDependenciaTests.cs`. Los handlers se invocan directamente desde el Endpoint; si aparecen comportamientos transversales repetidos (validación, transacciones) se reevaluará un pipeline.

## ADR-002 — Proyectos en la raíz del repositorio y solución `.slnx`

- **Fecha:** 2026-10-13 · **Estado:** Aceptada
- **Contexto:** El requisito exige ejecutar `dotnet run --project ApiLambda.Api` desde la raíz. El SDK 10 genera soluciones en formato `.slnx`.
- **Decisión:** Los proyectos se ubican en la raíz (sin `src/`) y se usa `ApiLambda.slnx`. `global.json` fija la banda de SDK 10.0.x (`rollForward: latestFeature`, sin previews).
- **Alternativas:** `src/` + `tests/` (más habitual, pero cambia los comandos documentados); `.sln` clásico (sigue soportado, pero el SDK 10 adopta `.slnx`).
- **Consecuencias:** comandos idénticos en Windows y Linux. Como IDE se requiere **Visual Studio 2026 (18.x)**, VS Code con C# Dev Kit o Rider con soporte de .NET 10: Visual Studio 2022 (17.x) trae MSBuild 17 y el SDK 10 exige MSBuild 18 (error verificado el 2026-10-13 con VS 2022 17.14.27: «Version 10.0.402 of the .NET SDK requires at least version 18.0.0 of MSBuild»).

## ADR-003 — Minimal APIs agrupadas por módulo

- **Fecha:** 2026-10-13 · **Estado:** Aceptada; prefijo de ruta reemplazado por ADR-014
- **Contexto:** Los Endpoints serán delgados: reciben la solicitud, llaman a un handler y devuelven un contrato.
- **Decisión:** Minimal APIs con `MapGroup("/api/v1")` y un método `Map<Modulo>Endpoints` por módulo, usando `TypedResults` para que OpenAPI documente las respuestas.
- **Alternativas:** Controllers (más ceremonia; se pueden incorporar si un módulo necesita filtros MVC).
- **Consecuencias:** el versionado por ruta es explícito (`/api/v1`). Si se requieren varias versiones simultáneas, evaluar `Asp.Versioning.Http`.

## ADR-004 — Fuente única de nombre y versión; reloj inyectable

- **Fecha:** 2026-10-13 · **Estado:** Aceptada
- **Contexto:** La versión 1.1.1 debe exponerse en la API sin duplicarse en código, y la fecha UTC debe ser verificable en pruebas.
- **Decisión:** `Directory.Build.props` define `Product` y `Version`; `InformacionAplicacion` (Infrastructure) los lee de los atributos del ensamblado y obtiene el entorno de `IHostEnvironment`. La fecha se obtiene de `TimeProvider` (registrado como `TimeProvider.System`; en pruebas, `FakeTimeProvider`). El handler devuelve directamente el DTO de `Contracts` porque todavía no existe modelo de dominio que mapear.
- **Alternativas:** constante en código o clave en appsettings (se desincroniza del paquete); `DateTime.UtcNow` directo (no comprobable).
- **Consecuencias:** cambiar la versión es editar una línea. OpenAPI publica la misma versión.

## ADR-005 — Resiliencia con componentes mantenidos del framework

- **Fecha:** 2026-10-13 · **Estado:** Aceptada
- **Contexto:** Se requiere estrategia de reintentos, backoff con jitter, timeouts, Circuit Breaker, control de concurrencia, idempotencia y reinicio supervisado, sin políticas innecesarias para un endpoint sin dependencias.
- **Decisión:**
  - Entrante (Api): Middleware `RequestTimeouts` (timeout por solicitud) y `RateLimiter` con `ConcurrencyLimiter` global; límites en la sección `Resiliencia`, validados al arrancar. Health Checks excluidos del limitador.
  - Saliente (Infrastructure): `AddResilientHttpClient<TCliente, TImplementacion>()` aplica `AddStandardResilienceHandler` (Microsoft.Extensions.Http.Resilience / Polly v8) y desactiva reintentos en métodos no idempotentes.
  - Reinicio supervisado: delegado a la plataforma (systemd, Windows Service, Docker, Kubernetes); la app expone `/health/live` y `/health/ready`.
- **Alternativas:** Polly configurado manualmente (más código que mantener); reintentos propios (prohibido por el requisito).
- **Consecuencias:** detalle operativo en [RESILIENCIA.md](RESILIENCIA.md). Aún no hay clientes HTTP de producción; el helper está cubierto por pruebas Unit.

## ADR-006 — Errores, logging y observabilidad con mecanismos nativos

- **Fecha:** 2026-10-13 · **Estado:** Aceptada
- **Contexto:** Se necesita manejo centralizado y seguro de excepciones y logging estructurado sin infraestructura propia.
- **Decisión:** `AddProblemDetails` + `UseExceptionHandler` + `UseStatusCodePages`: toda respuesta de error es `application/problem+json` con `traceId` y sin detalles internos. Logging con `ILogger`: formateador JSON en `appsettings.json` (Production) y `simple` en Development, marcas de tiempo UTC.
- **Alternativas:** Middleware de excepciones propio; Serilog (se puede añadir cuando se necesiten sinks externos).
- **Consecuencias:** cubierto por `PlataformaTests`. OpenTelemetry queda pendiente hasta definir el backend de observabilidad.

## ADR-007 — Sin redirección HTTPS dentro de la aplicación

- **Fecha:** 2026-10-13 · **Estado:** Aceptada
- **Contexto:** En Linux y contenedores es habitual terminar TLS en un proxy inverso; `UseHttpsRedirection` sin puerto HTTPS configurado genera advertencias y redirecciones incorrectas.
- **Decisión:** No se usa `UseHttpsRedirection`. TLS se configura en el despliegue (proxy inverso, IIS o certificados de Kestrel por configuración). El perfil `https` de `launchSettings.json` sigue disponible en desarrollo.
- **Alternativas:** redirección HTTPS obligatoria (incompatible con TLS terminado en el proxy sin `ForwardedHeaders`).
- **Consecuencias:** al exponer la API detrás de un proxy, añadir `UseForwardedHeaders` y HSTS según el entorno. Ver [MULTIPLATAFORMA.md](MULTIPLATAFORMA.md).

## ADR-008 — Calidad: CPM, analizadores y advertencias como errores

- **Fecha:** 2026-10-13 · **Estado:** Aceptada
- **Contexto:** Mantenimiento a largo plazo y builds reproducibles en Windows, Linux y CI.
- **Decisión:** `Directory.Build.props` (net10.0, C# 14, Nullable, Implicit Usings, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`, `TreatWarningsAsErrors`) y Central Package Management en `Directory.Packages.props`. Pruebas con xUnit 2.9.3 (la versión que trae la plantilla del SDK 10.0.402), `WebApplicationFactory` y `FakeTimeProvider`.
- **Alternativas:** versiones por proyecto (deriva de versiones); xUnit v3 (viable; migración pendiente de evaluar).
- **Consecuencias:** cualquier advertencia nueva rompe el build; se corrige o se justifica en `.editorconfig`.

## ADR-009 — Graphify como herramienta de desarrollo, salida no versionada

- **Fecha:** 2026-10-13 · **Estado:** Aceptada
- **Contexto:** Se quiere un grafo de conocimiento para navegar relaciones del código entre sesiones, sin afectar la ejecución de la API.
- **Decisión:** Graphify 0.9.80 (paquete `graphifyy`) en modo AST local (`graphify update .`, sin LLM ni API keys). `graphify-out/` se excluye de Git porque contiene rutas absolutas locales y es regenerable en segundos con `scripts/actualizar-grafo.sh`. No se instalan hooks automáticos.
- **Alternativas:** versionar `graph.json` (conflictos de merge y rutas locales); extracción semántica con LLM (requiere API key y coste; opcional).
- **Consecuencias:** cada sesión regenera el grafo antes de consultarlo. Procedimiento en [GRAPHIFY.md](GRAPHIFY.md).

## ADR-026 — Timeout de `http` con `set_config` en el cuerpo de la función

- **Fecha:** 2026-12-08 · **Estado:** Aceptada
- **Contexto:** Las funciones fijaban el timeout con `SET http.timeout_msec = N` en la definición (ADR-012). En Aurora PostgreSQL el administrador no es superusuario, y PostgreSQL 15 o posterior solo deja a un superusuario guardar en una función un parámetro de una extensión que todavía no se cargó en la sesión: el `CREATE FUNCTION` falla con «se ha denegado el permiso para cambiar la opción http.timeout_msec». Sin timeout propio, la extensión corta a los 5 s.
- **Decisión:** quitar el `SET` de la definición y llamar `PERFORM set_config('http.timeout_msec', 'N', true);` como primera instrucción del `BEGIN` principal, con el mismo valor (35000, o 125000 en las operaciones largas de LinkedIn, Meta y Mailchimp).
- **Alternativas:** cargar la librería en la sesión de instalación antes de cada `CREATE` (frágil si cada archivo se ejecuta en su propia conexión); `GRANT SET ON PARAMETER http.timeout_msec` (lo tiene que ejecutar un superusuario).
- **Consecuencias:**
  - El valor rige hasta el fin de la transacción que llama, no hasta el fin de la función. Cada función fija el suyo antes de su `http_post`.
  - Si la función se llama dentro de un bloque `BEGIN … EXCEPTION` que atrapa un error, el valor se deshace con la subtransacción.
  - Detalle y pruebas en `docs/MIGRACION_7000_DES_BITACORA.md`.

## ADR-025 — Parámetros de las funciones PostgreSQL con los nombres de la función original

- **Fecha:** 2026-12-08 · **Estado:** Aceptada
- **Contexto:** Las funciones de `sql/postgresql/` usaban parámetros `p_...` en inglés o español según el caso. Se van a migrar a los scripts de PostgreSQL de 7000_DES (`SQL Postgre`, esquema `dbo`), que ya declaran cada función como stub con parámetros `par...` (el nombre del parámetro de SQL Server en minúsculas con el prefijo `par`). El usuario pidió que todas las funciones creadas usen los nombres de su función original.
- **Decisión:**
  - Las 14 funciones de integración renombran sus parámetros, por posición, a los del stub de 7000_DES de la misma función.
  - `crmtwilioenviarwhatsapptemplate`, sin stub, toma los nombres de la función CLR `CRMCLR.CRMTwilioEnviarWhatsappTemplate` con la misma convención.
  - Las funciones sin original (`*motivo`, `fn_encrypt_credentials`, `fn_decrypt_credentials`) conservan sus nombres.
  - No cambian los tipos, los `DEFAULT`, el orden ni la lógica.
- **Alternativas:** mantener `p_...` y renombrar al migrar a 7000_DES. Se descartó porque obliga a mantener dos versiones de cada función.
- **Consecuencias:**
  - Las llamadas por posición no cambian (son las que usan los SP de 7000_DES). Las llamadas con notación con nombre deben usar los nombres nuevos (actualizado en `ejemplos/ejemplos-funciones.sql`).
  - En una base con la versión `p_` instalada, `CREATE OR REPLACE` falla («no se puede cambiar el nombre del parámetro de entrada»): hay que hacer `DROP FUNCTION` de la firma antes de reinstalar.
  - En una base de 7000_DES con los stubs instalados, `CREATE OR REPLACE` reemplaza el stub cuando además coinciden los tipos.
  - Detalle y pruebas en `docs/MIGRACION_7000_DES_BITACORA.md`.

## ADR-024 — Funciones PostgreSQL accesibles para cualquier usuario

- **Fecha:** 2026-12-08 · **Estado:** Aceptada; reemplaza los `REVOKE EXECUTE ... FROM PUBLIC` de ADR-012 y de los scripts de ADR-015 a ADR-023
- **Contexto:** Los scripts de `sql/postgresql/` revocaban `EXECUTE` a `PUBLIC` en las funciones de integración, `fn_encrypt_credentials` y `fn_decrypt_credentials`, y dejaban un `GRANT` comentado para un rol de aplicación. El usuario pidió que todas las funciones creadas sean accesibles para cualquier usuario.
- **Decisión:** se eliminan todos los `REVOKE` (activos y comentados) y los `GRANT ... TO rol_aplicacion` comentados. Cada script termina con `GRANT EXECUTE ON FUNCTION ... TO PUBLIC`, porque `CREATE OR REPLACE` conserva los permisos de una instalación anterior que los hubiera revocado. Ninguna función es `SECURITY DEFINER`. Se aplica a las 14 funciones, a `01_credenciales.sql` y al instalador consolidado `InstalacionAPIServices.sql`. Las funciones `*motivo` nunca se revocaron.
- **Alternativas:** conceder a roles concretos (el diseño anterior). Se descartó por indicación del usuario.
- **Consecuencias:** cualquier usuario de la base puede enviar correo, SMS y WhatsApp, crear o cambiar campañas con las credenciales que pase, y descifrar mensajes de credenciales con `fn_decrypt_credentials`. Quien llama a una función de integración necesita además `SELECT` sobre `Version2`; sin ese permiso, la función falla con «permiso denegado» antes de llamar a la API.

## ADR-023 — Clave compartida de credenciales fija en el código

- **Fecha:** 2026-12-03 · **Estado:** Aceptada; reemplaza en ADR-022 la ubicación de la clave (tabla, opción `CifradoCredenciales:Clave`, `claveCredenciales` y el secreto `APILAMBDA_CLAVECREDENCIALES`)
- **Contexto:** Después de implementar ADR-022, el usuario aclaró que la clave debe estar fija en el código SQL, C# y PHP. Los ambientes están supervisados por administradores. QA exige una capa de cifrado propia de las credenciales entre el servidor de PostgreSQL y el de la API, porque viajan por Internet, además de TLS. No pide gestionar la clave como un secreto operativo.
- **Decisión:**
  - PostgreSQL: la clave es la constante `v_clave` dentro de `fn_encrypt_credentials` y de `fn_decrypt_credentials`, sin esquema ni función aparte y sin `SECURITY DEFINER`. Un esquema con permisos restringidos no la ocultaría, porque el cuerpo de cualquier función se ve en `pg_proc`. Se acepta tener dos copias en el mismo archivo. `01_credenciales.sql` elimina el esquema `apilambda_seguridad` de las versiones anteriores (tabla, `validar_clave_credenciales()` y `fn_clave_credenciales()`).
  - .NET: la constante `ClaveCredenciales.Valor` (Infrastructure) se pasa a `DescifradorCredencialesOpenPgp` en `AddInfrastructure`. Se eliminan `CifradoCredencialesOptions`, `AddCifradoCredenciales` y la validación al arrancar.
  - PHP: la constante `CLAVE_CREDENCIALES` en `nucleo/Credenciales.php`. Se eliminan `claveCredenciales` de la configuración, el secreto del workflow y la respuesta 500 por falta de clave.
  - Las tres copias deben ser idénticas. Lo comprueban las pruebas unitarias de cada repositorio, que descifran con su copia los vectores generados por PostgreSQL, y `scripts/probar-cifrado-cruzado.sh`. La documentación nombra dónde está la clave, nunca su valor.
- **Alternativas:** mantener la clave fuera del código, en una tabla, variables de entorno y secretos (ADR-022). Se descartó por indicación del usuario: añade configuración y despliegue sin beneficio para el objetivo de QA.
- **Consecuencias:** es una excepción explícita a «Sin secretos en el repositorio» (CLAUDE.md), solo para esta clave. La clave queda en el código y en el historial de git de ApiLambda y de ApiLambda PHP: quien tenga acceso a cualquiera de los dos repositorios puede descifrar las credenciales capturadas en tránsito. En PostgreSQL, cualquier usuario que lea `pg_proc` ve el cuerpo de las dos funciones con la clave. Cambiar la clave exige un cambio de código en los tres archivos (dos funciones en el SQL), regenerar los vectores y desplegar todo de forma coordinada (procedimiento en `docs/CIFRADO_CREDENCIALES.md`). La API .NET ya no necesita configuración para arrancar.

## ADR-022 — Credenciales cifradas con OpenPGP simétrico (pgcrypto) entre PostgreSQL y las APIs

- **Fecha:** 2026-12-03 · **Estado:** Aceptada; modifica la carga de las funciones de ADR-012 y ADR-015 a ADR-021. La ubicación de la clave (tabla, opción y secreto) la reemplaza ADR-023
- **Contexto:** Las 14 funciones de integración enviaban a la API las credenciales de cada servicio (tokens, contraseñas, secretos de cliente, cuentas de servicio) en texto plano dentro del JSON. El usuario pidió (`update2.md`) cifrar solo ese objeto con `pgp_sym_encrypt` de pgcrypto (AES-256, Base64, campo `credentials`), descifrarlo en la API .NET (producción) y en la versión PHP (pruebas) con bibliotecas OpenPGP, sin implementar AES a mano, con una única clave compartida y sin cambiar firmas, datos, adjuntos, lógica ni códigos de respuesta.
- **Decisión:**
  - PostgreSQL: `fn_encrypt_credentials(jsonb) → text` y `fn_decrypt_credentials(text) → jsonb` (`sql/postgresql/seguridad/`), `SECURITY DEFINER`, con la clave en una tabla de un solo registro sin permisos para `PUBLIC`. Opciones fijas: `cipher-algo=aes256, compress-algo=0, s2k-mode=3, s2k-digest-algo=sha1, disable-mdc=0`. Cada función de integración cifra sus campos de credenciales antes del `http_post`; sin clave lanza una excepción y no llama a la API.
  - Carga: los campos de credenciales salen del JSON y entran cifrados en `credentials`; el resto de la carga es idéntico.
  - .NET: `CredencialesCifradasMiddleware` + metadato `.RequiereCredencialesCifradas(campos)` por Endpoint descifra y reinyecta los campos en el cuerpo antes del model binding, de modo que contratos, Endpoints, handlers y pruebas de los módulos no cambian. El descifrado vive en Infrastructure (`DescifradorCredencialesOpenPgp`, BouncyCastle.Cryptography 2.7.0) detrás de `IDescifradorCredenciales` (Application). La clave es la opción `CifradoCredenciales:Clave`, validada al arrancar.
  - PHP: `nucleo/Credenciales.php` con singpolyma/openpgp-php 0.7.0 (Composer) y `registrarRuta(..., credenciales: [...])`; las comprobaciones que la biblioteca omite (marco de paquetes, comprobación rápida, cabecera y comparación en tiempo constante del MDC, algoritmo, versión) se hacen en el núcleo.
  - Sin modo en texto plano en ningún entorno: credenciales en claro o sin `credentials` → 400; descifrado fallido → 400 genérico; motivo técnico solo en el log.
- **Alternativas:** AES-GCM con `System.Security.Cryptography` y `openssl_*` (descartada: el requisito fija `pgp_sym_encrypt` y prohíbe AES manual); cifrar todo el cuerpo (descartada: los adjuntos y las imágenes de LinkedIn duplicarían su tamaño y se pidió cifrar solo las credenciales); descifrar en cada handler con contratos nuevos (descartada: cambia contratos, Endpoints y pruebas de los cinco módulos); clave por integración (descartada por el requisito); Npgsql para leer la clave desde la API (descartada: la API no usa PostgreSQL, ADR-001).
- **Consecuencias:** la API .NET no arranca sin la clave (también la prueba de humo de `verificar.sh`, que usa una efímera); la versión PHP requiere `composer install` y el secreto `APILAMBDA_CLAVECREDENCIALES`; los clientes que llamaban a la API con credenciales en claro (Postman, `.http`) deben cifrarlas. El cambio de clave es manual y coordinado (no se admiten dos claves a la vez). Detalles, procedimiento de la clave y pruebas: `docs/CIFRADO_CREDENCIALES.md`.

## ADR-021 — Funciones PostgreSQL sin `p_url`: host del API en `Version2.ApiServiciosUrl`

- **Fecha:** 2026-12-02 · **Estado:** Aceptada; modifica la firma de ADR-012 y de las funciones de ADR-015 a ADR-020
- **Contexto:** Las 14 funciones de `sql/postgresql/` que llaman a ApiLambda recibían la URL completa del Endpoint como primer parámetro (`p_url`). Cada llamante tenía que conocer y repetir la URL, y la función podía hacer POST a cualquier host. El usuario pidió (`cambios.md`) quitar ese parámetro y leer la dirección de la tabla de configuración `Version2` (cero o un registro), sin wrappers ni funciones nuevas.
- **Decisión:**
  - Se quita `p_url` de la firma; los demás parámetros conservan nombre, tipo, orden y valores por defecto. Las funciones `*motivo` no cambian (no reciben URL) y ninguna función pasa la URL a otra.
  - Cada función lee `SELECT ApiServiciosUrl INTO v_url_api_servicios FROM Version2` (identificadores sin comillas → `version2.apiserviciosurl`, resuelto por el `search_path`) antes de armar la carga. Si no hay registro o el valor es NULL o en blanco: `RAISE EXCEPTION 'No existe una URL válida de ApiServiciosUrl en Version2'` y no se hace ninguna petición. Antes, una URL vacía devolvía `ok = '-1'`; ahora es un error de configuración, no de datos.
  - `ApiServiciosUrl` guarda solo el host (por ejemplo `https://apitest.fsociety.mx`); la función quita espacios y `/` finales y concatena la ruta fija de su Endpoint (`/api/correo/enviar`, `/api/linkedin/campanas/estado/consultar`...). Método, cabeceras, carga JSON, `http.timeout_msec` y tratamiento de la respuesta no cambian.
  - Cada script empieza con `DROP FUNCTION IF EXISTS <nombre>(<firma con p_url>)`: sin él quedaría la sobrecarga anterior y, por los parámetros con `DEFAULT`, algunas llamadas serían ambiguas.
- **Alternativas:** función auxiliar que devuelva la URL (descartada: el usuario pidió no crear funciones nuevas); conservar `p_url` con `DEFAULT NULL` y usar `Version2` como respaldo (mantiene la posibilidad de enviar a cualquier host y no simplifica a los llamantes).
- **Consecuencias:** los llamantes deben quitar el primer argumento. `Version2.ApiServiciosUrl` debe existir y tener valor en cada base antes de instalar o usar las funciones. La clave opcional de la versión PHP (`?clave=`) ya no puede viajar en la URL porque solo se guarda el host; `apitest.fsociety.mx` funciona hoy sin clave.

## ADR-020 — Publicidad de LinkedIn con la API REST versionada y firmas del CLR

- **Fecha:** 2026-11-24 · **Estado:** Aceptada
- **Contexto:** `CLR_CRM_Linkedin` expone a SQL Server `dbo.CrearPublicidadCompleta` (33 parámetros, 10 imágenes `VARBINARY`, resultado `Ok/OkRef/IdCampania`), `dbo.CambiarEstadoPublicidad` (`Ok/OkRef`) y `dbo.GetCampaignStatus` (14 columnas con textos en español). El Core del CLR traía su propio JSON y HTTP (no se podían usar bibliotecas en SQL Server), reintentaba también las creaciones ante 429/5xx (podía duplicar grupos o campañas), creaba el grupo y la campaña antes de subir las imágenes, enviaba presupuestos con hasta 28 decimales y usaba la versión 202509. El usuario eligió migrar solo estas tres funciones y la lógica que usan.
- **Decisión:**
  - Contratos con los nombres de los parámetros del CLR y funciones PostgreSQL `crearpublicidadcompleta`, `cambiarestadopublicidad` y `getcampaignstatus` con la firma (más `p_url`) y los resultados del CLR (`'0'`/`''` o `'-1'`/motivo), más la auxiliar `linkedinmotivo`. Todos los Endpoints son POST: las credenciales viajan en el cuerpo, nunca en la URL.
  - `HttpClient` tipado `ClienteLinkedinApi` con `System.Text.Json` (`JsonObject` para las cargas), cabeceras `LinkedIn-Version` y `X-Restli-Protocol-Version: 2.0.0`, PARTIAL_UPDATE de Rest.li para los cambios de estado. Versión: la de la solicitud, si no `LinkedIn:Version`, si no 202610. POST/PUT sin reintentos.
  - Orden nuevo de creación: validación completa → token → imágenes en paralelo (espera AVAILABLE con `TimeProvider`) → formulario → grupo → campaña en borrador → post → creative → activación opcional. Un fallo posterior a la primera creación devuelve 502 con `creados`.
  - Presupuesto diario = total / días redondeado a 2 decimales hacia abajo; mínimo diario configurable por solicitud (225 MXN por defecto) validado antes de llamar a LinkedIn.
  - Id. solo numéricos (o su URN) porque forman la ruta; la URL de subida de imágenes solo se usa si es HTTPS de `linkedin.com` (lleva el access token).
  - Límite de cuerpo de 150 MB solo para `/crear` (`IRequestSizeLimitMetadata`); el resto conserva los 30 MB de Kestrel.
- **Alternativas:** SDK no oficial de LinkedIn (no existe uno mantenido para la Marketing API); Newtonsoft.Json (el usuario lo permitía, pero `System.Text.Json` ya es la base del proyecto); conservar el orden y los reintentos del CLR (deja objetos huérfanos y duplicados); subir el límite de cuerpo global (expone todos los Endpoints a cuerpos grandes).
- **Consecuencias:** las cargas siguen el esquema que usaba el CLR y no se han probado contra una cuenta real; LinkedIn retira cada versión alrededor de un año después, por lo que `LinkedIn:Version` debe revisarse. El refresh token y el Client Secret viajan en cada solicitud: solo red interna hasta que exista autenticación.

## ADR-019 — SMS y WhatsApp con la API REST de Twilio y firmas del CLR

- **Fecha:** 2026-11-10 · **Estado:** Aceptada
- **Contexto:** `TwilioWhatsappService` (repositorio `CLR CRM Intelisis`) se expone a SQL Server con tres funciones de `CRMCLR` que devuelven `(Ok int, OkRef nvarchar(max))`: `dbo.CRMTwilioEnviarSms(accountSid, authToken, fromNumber, to, message)`, `dbo.CRMTwilioEnviarWhatsapp(…, to, message, mediaUrls)` (URL separadas por `;`, tipo validado por extensión, `whatsapp:` antepuesto) y `dbo.CRMTwilioEnviarWhatsappTemplate(…, to, contentSid, variablesJson)` (destino con `FormatearNumeroMexico` → `+521` + 10 dígitos). Éxito `Ok = 0`, `OkRef = NULL`; error `Ok = -1` con «Ocurrió un error al enviar el mensaje» (SMS y WhatsApp) o el `message` de Twilio (plantilla). El Account SID iba sin validar en la ruta de la URL. También existe el procedimiento `ClrTwilio.SendWhatsappTwilio`, que devuelve JSON por `SqlPipe`; no se migró porque el usuario confirmó que no se usa.
- **Decisión:**
  - Como en ADR-018, se conservan los parámetros y su formato: contratos con los nombres del CLR (`accountSid`, `authToken`, `fromNumber`, `to`, `message`, `mediaUrls`, `contentSid`, `variablesJson`) y funciones PostgreSQL `crmtwilioenviarsms`, `crmtwilioenviarwhatsapp` y `crmtwilioenviarwhatsapptemplate` con la firma (más `p_url`) y el resultado del CLR (`ok integer`: 0/NULL o -1/motivo), más la auxiliar `crmtwiliomotivo`.
  - `HttpClient` tipado `ClienteTwilioApi` sin SDK, formulario `x-www-form-urlencoded` y Basic con Account SID y Auth Token, como el CLR; el POST no se reintenta (no duplicar mensajes). Account SID `AC` + 32 hexadecimales y Content SID `HX` + 32 validados (el SID forma la URL).
  - Validación previa (400): WhatsApp en E.164 con `+` (sin duplicar `whatsapp:`); SMS admite remitente alfanumérico y destino sin `+` (Twilio completa algunos números nacionales); texto ≤ 1600; archivos con la lista de tipos del CLR, reconociendo la extensión aunque la URL lleve parámetros y rechazando más de 10 (el CLR ignoraba los sobrantes); variables como objeto JSON con valores enviados como texto.
  - Plantilla: se mantiene `+521` + 10 dígitos, pero el `52` solo se quita si sobra (el CLR recortaba números de 10 dígitos que empiezan con 52).
  - Errores de Twilio traducidos por código en `ClasificadorErroresTwilio` (20003, 21211, 21408, 21608, 21610, 63007, 63016, 21656…); `okref` lleva el motivo real también en SMS y WhatsApp.
- **Alternativas:** SDK `Twilio` (dependencia grande para un POST de formulario); aplicar `FormatearNumeroMexico` también al WhatsApp libre (cambiaría el comportamiento del CLR, que no lo hacía); conservar el texto genérico de error del CLR (oculta la causa).
- **Consecuencias:** que Twilio acepte el mensaje no garantiza la entrega (estatus `queued`/`accepted`); los fallos de entrega solo se ven en Twilio o con un webhook de estatus. El Auth Token viaja en cada solicitud: solo red interna hasta que exista autenticación.

## ADR-018 — Campañas de Mailchimp con la Marketing API y firma del CLR

- **Fecha:** 2026-11-09 · **Estado:** Aceptada
- **Contexto:** `dbo.CRMMailchimpEnviarCorreo(@subject, @fromname, @replyto, @email, @name, @html, @apikey)` (`CRMCLR.CRMMailchimpEnviarCorreo` → `Auth.SendCampaingMailChimp` → `MailchimpCampaignService.SendCampaignAsync`, repositorio `CLR CRM Intelisis`) toma la primera audiencia de la cuenta, hace `PUT` de cada contacto (`status_if_new = subscribed`, `FNAME`/`LNAME`), crea un segmento estático `SegmentoAuto_<fecha>`, una campaña regular, le asigna el HTML y la envía. Devuelve `(Ok int, OkRef nvarchar(max))`: `NULL/NULL` en éxito (también cuando el envío fallaba, porque descartaba el resultado) y `HResult` con la pila de la excepción en error. Construía el host `https://{sufijo}.api.mailchimp.com` con cualquier texto tras el último guion de la clave, fallaba con `IndexOutOfRange` si había menos nombres que correos y bloqueaba con `.Result`.
- **Decisión:**
  - El usuario pidió no cambiar los parámetros ni su formato: `EnviarCampanaMailchimpRequest` tiene los siete parámetros del CLR con sus nombres (`subject`, `fromName`, `replyTo`, `email`, `name`, `html`, `apiKey`), `email` y `name` como cadenas separadas por `;` emparejadas por posición. La función PostgreSQL `crmmailchimpenviarcorreo` conserva la firma y el resultado del CLR (`ok integer`: `NULL/NULL` en éxito, `-1` con el motivo en error) con `p_url` como primer parámetro.
  - `HttpClient` tipado `ClienteMailchimpApi` sin SDK, autenticación Basic como el CLR; solo se admiten centros de datos `[a-z]+[0-9]+`, para que la clave no pueda desviar la llamada a otro host. La API key no se registra (`ToString` sobrescrito, no va en la URL).
  - Validación previa (400): formato de la clave, asunto, remitente, dirección de respuesta y HTML obligatorios (el CLR enviaba `<h1>Sin contenido</h1>`). Direcciones inválidas o repetidas, y contactos que Mailchimp rechaza con 400 (como hacía el CLR), se omiten y se devuelven en `omitidos`; el segmento solo lleva los aceptados. Si ninguno queda, no se crea la campaña.
  - Nombre: primera palabra → `FNAME`, el resto → `LNAME` (el CLR solo tomaba la segunda palabra). Nombre ausente → vacíos.
  - Registro de contactos con hasta 4 llamadas simultáneas (Mailchimp admite 10 conexiones por cuenta); política de timeout `OperacionLarga` (120 s). `PUT` y `POST` no se reintentan.
  - Cualquier fallo, incluido el envío, es error (502) con `creados` (segmento, campaña en borrador). La función PostgreSQL lo añade al final de `okref` y emite un `WARNING` por cada destinatario omitido.
- **Alternativas:** contratos en español como en otros módulos (descartado por la petición de conservar los parámetros); `POST /lists/{id}` en lote (más rápido, pero con `update_existing` volvería a suscribir a quien se dio de baja y sin él no actualiza los nombres); borrar el segmento tras el envío (cambia el comportamiento y el informe de la campaña lo referencia); devolver éxito si falla el envío, como el CLR (oculta campañas no enviadas).
- **Consecuencias:** cada envío deja un segmento estático en la audiencia, como el CLR. Con listas muy largas (varios miles) los registros pueden superar los 120 s. La API key viaja en cada solicitud: solo red interna hasta que exista autenticación.

## ADR-017 — Anuncios de Meta con la Graph API y operación larga

- **Fecha:** 2026-10-27 · **Estado:** Aceptada
- **Contexto:** `CLR_Meta.MetaFacebookService` expone a SQL Server `CreateFullCampaign` (`dbo.CRMMetaCrearAnuncio`, 31 parámetros), `GetCampaignStatus`, `ChangeStatusCampaign` y `CRMGetLeadsByAdId_KV`. Llama a la Graph API v23.0 con el token en la URL (`?access_token=`), crea los objetos en el orden formulario → campaña → conjunto → imagen → creativo → anuncio sin validar antes, y devuelve `Ok = '0'` con el resultado o `-1` con el JSON de error de Meta. Crear un anuncio son seis llamadas con una imagen de hasta varios MB.
- **Decisión:**
  - Cuatro Endpoints `POST` bajo `/api/meta/anuncios` (también las consultas, para que el token no quede en la URL) con contratos en español; `pageId` y `adAccountId` se conservan opcionales en las consultas por compatibilidad con las firmas del CLR. Un handler por caso de uso y un `ResultadoMeta<T>` común (200 / 400 `ValidationProblem` / 502 `ProblemDetails`).
  - `HttpClient` tipado `ClienteMetaGraph` sin SDK de Meta, token en `Authorization: Bearer` (Meta lo admite) y nunca en la URL ni en los logs; los `record` con token sobrescriben `ToString`.
  - Validación completa antes de llamar a Meta (Id. numéricos, URL, fechas ISO 8601 con zona, centavos, países ISO, géneros, idiomas de la tabla `langMap` del CLR, edades 13–65, imagen JPG/PNG/GIF/BMP/TIFF ≤ 20 MB).
  - La imagen se sube primero. Si un paso posterior falla, el 502 incluye `creados` (formulario, campaña, conjunto, creativo) y el motivo los enumera, porque Meta no revierte lo creado.
  - Política de timeout entrante `OperacionLarga` (`Resiliencia:TimeoutOperacionLargaSegundos`, 120 s) solo para crear; por intento saliente 25 s y muestreo del Circuit Breaker de 60 s (debe ser al menos el doble del timeout).
  - Funciones PostgreSQL con los nombres de SQL Server (`crmmetacrearanuncio`, `crmmetaverestatusanuncio`, `crmmetaactualizarestatusanuncio`, `crmmetaobtenerprospectos`) y una auxiliar `crmmetamotivo` para los mensajes de error. Conservan los resultados del CLR: `ok = '0'` con el Id. del anuncio, el estatus en español o el estatus aplicado; prospectos con una fila vacía si no hay datos o hay error (más un `WARNING` con el motivo).
- **Alternativas:** `GET` con el token en la query (queda en logs y proxies); SDK `facebook-business` (no existe oficial para .NET); revertir lo creado al fallar (Meta no tiene transacciones y borrar puede fallar también); devolver un error en lugar de la fila vacía en prospectos (rompería a los llamantes del CLR, que filtran filas vacías).
- **Consecuencias:** el token de Meta viaja en cada solicitud: la API debe usarse en la red interna hasta que exista autenticación. Un timeout al crear puede dejar objetos creados sin que la API lo sepa; el mensaje pide revisarlo en el Administrador de anuncios antes de reintentar.

## ADR-016 — Envío por Gmail con cuenta de servicio de Google Workspace

- **Fecha:** 2026-10-27 · **Estado:** Aceptada
- **Contexto:** La función CLR `CLR_GMAIL.GmailWorkspace.CorreoEnvia(servicioCuentaJson, usuarioGmail, correoOrigen, correoDestino, asunto, cuerpoHtml, 5 × (nombre, archivo))` firma un JWT con la clave de una cuenta de servicio (analizador PKCS#8 manual por .NET Framework), obtiene un token que suplanta a `usuarioGmail` con el alcance `gmail.send`, construye el MIME a mano y lo envía en Base64url dentro de `{"raw": ...}` a `users.messages.send`. Devolvía `Ok = ''` en éxito y `-1` con el mensaje de la excepción (cuerpo crudo de Google) en error.
- **Decisión:**
  - Contrato `EnviarCorreoGmailRequest(CuentaServicio, Usuario, Para, Remitente?, Asunto, Cuerpo, Adjuntos)`. La cuenta de servicio llega como el texto del JSON de la clave (como en el CLR) y nunca se registra. `Remitente` vacío usa `Usuario`.
  - Sin bibliotecas de Google: JWT con `System.Text.Json` y `RSA.ImportFromPem` + `SignData` (RS256), `HttpClient` tipado `ClienteGmailApi` con `AddResilientHttpClient` (25 s por intento, sin reintentos en POST). Un token por envío, como el CLR.
  - El token se pide siempre a `https://oauth2.googleapis.com/token`; se ignora `token_uri` del JSON para no enviar una aserción firmada a un host arbitrario.
  - El mensaje se sube como `message/rfc822` a `upload/gmail/v1/users/{usuario}/messages/send?uploadType=media` (hasta 35 MB, sin doble Base64) en lugar de `{"raw"}`. Adjuntos hasta 18 MB en total (≈ 25 MB codificados, límite de Gmail).
  - `MensajeMimeGmail` conserva las reglas de codificación del CLR (cuerpo Base64, RFC 2047, RFC 2231, `Adjunto_<n>` con extensión por firma) y corrige: CRLF en cualquier SO, límite aleatorio, tipo MIME por extensión (`TiposMime`), saltos de línea eliminados del asunto y de los nombres.
  - Validación previa (400): JSON de cuenta de servicio (tipo, `client_email`, `private_key` cargable), usuario como dirección simple, remitente, destinatarios (`;` o `,`), adjuntos. Errores de Google traducidos en `ClasificadorErroresGmail`.
  - Función PostgreSQL `crmgmailcorreoenvia` (nombre de la función de SQL Server) con el patrón de ADR-012/015: `ok = ''`/`okref = ''` en éxito y `ok = '-1'` con el motivo en error.
- **Alternativas:** `Google.Apis.Gmail.v1` + `Google.Apis.Auth` (dependencias pesadas para dos llamadas); mantener `{"raw"}` como el CLR (límite de tamaño de solicitud menor y Base64 doble); respetar `token_uri` (riesgo de enviar la aserción fuera de Google).
- **Consecuencias:** la delegación de todo el dominio permite a la cuenta de servicio enviar como cualquier usuario del dominio; la clave privada viaja en cada solicitud, por lo que el Endpoint debe usarse solo en la red interna (o con HTTPS y autenticación cuando exista). Gmail sustituye un From que no sea el usuario ni un alias «Enviar como» suyo.

## ADR-015 — Envío por Outlook con Microsoft Graph y credenciales de aplicación

- **Fecha:** 2026-10-23 · **Estado:** Aceptada
- **Contexto:** La función CLR que se debe sustituir es `CLR_Outlook.Outlook360Service.SendMail` (`GraphMailService.SendMailInternalAsync(tenantId, clientId, clientSecret, fromUser, toEmail, subject, bodyHtml, attachments)`), no `CRMOutlookPersonalEnviarCorreo` (ADR-013). Usa client credentials: token de aplicación del tenant y `POST /users/{fromUser}/sendMail`, un único mensaje para todos los destinatarios y `saveToSentItems = false`. Devolvía `Ok = ''` en éxito y `-1` o el código HTTP con el cuerpo de Microsoft en error.
- **Decisión:**
  - Contrato `EnviarCorreoOutlookRequest(TenantId, ClientId, ClientSecret, Remitente, Para, Asunto, Cuerpo, Adjuntos)` con los mismos parámetros que el método del CLR. El secreto llega en la solicitud (cada llamante usa su aplicación) y nunca se registra.
  - Token en el endpoint v2 (`/{tenant}/oauth2/v2.0/token`, `scope=https://graph.microsoft.com/.default`) en lugar del v1 con `resource` que usaba el CLR: mismo token, endpoint vigente.
  - `HttpClient` tipado (`ClienteOutlookGraph`) con `AddResilientHttpClient`, sin MSAL ni SDK de Graph; ninguna llamada se reintenta (POST). Un token por envío, como el CLR.
  - Validación previa: tenant (GUID o dominio), client id (GUID), secreto, remitente (dirección o Id. de objeto), destinatarios y adjuntos (hasta 3 MB en total).
  - Errores AADSTS y de Graph traducidos a mensajes para el usuario final en `ClasificadorErroresOutlook`.
  - Función PostgreSQL `outlook360sendmail` (patrón de ADR-012): `ok = ''`/`okref = ''` en éxito y `ok = '-1'` con el motivo en error; replica `AttachmentHelper` (adjunto vacío se omite, sin nombre → `Adjunto_<n>.bin`).
- **Alternativas:** mantener el flujo delegado de ADR-013 (no corresponde a la función a sustituir); devolver el código HTTP de Graph en `ok` como el CLR (el Endpoint responde 502 con un motivo ya clasificado); MSAL `ConfidentialClientApplication` (dependencia extra para un único canje sin caché compartida).
- **Consecuencias:** el permiso de aplicación `Mail.Send` permite enviar desde cualquier buzón del tenant: debe acotarse con RBAC for Applications (o Application Access Policy) en Exchange Online. Los secretos de cliente caducan (máximo 24 meses) y hay que renovarlos. Adjuntos de más de 3 MB no se admiten. Se eliminan `ExtensionArchivo`, la personalización `{Nombre}`/`{Email}` y la función `crmoutlookpersonalenviarcorreo`.

## ADR-014 — Endpoints bajo `/api` sin versión en la ruta

- **Fecha:** 2026-10-23 · **Estado:** Aceptada
- **Contexto:** ADR-003 fijó el prefijo `/api/v1`, pero `Program.cs` se cambió a `MapGroup("/api")`. Las pruebas de integración, el `.http`, `verificar.sh` y la documentación seguían en `/api/v1`, y las funciones PostgreSQL reciben la URL completa como parámetro.
- **Decisión:** el usuario confirma `/api` como prefijo de todos los Endpoints (`/api/sistema/estado`, `/api/correo/enviar`, `/api/correo/outlook/enviar`). El documento OpenAPI conserva su nombre `v1` (`/openapi/v1.json`).
- **Alternativas:** volver a `/api/v1` en `Program.cs`.
- **Consecuencias:** si se necesita una versión incompatible, se añadirá con un prefijo nuevo o con `Asp.Versioning.Http` sin mover las rutas actuales. Los llamantes de `sendsmtp` y `crmoutlookpersonalenviarcorreo` deben usar URL sin `/v1`.

## ADR-013 — Envío por Outlook con Microsoft Graph y refresh token delegado

- **Fecha:** 2026-10-23 · **Estado:** Reemplazada por ADR-015 (se migró el CLR equivocado)
- **Contexto:** Migración de `CRMCLR.CRMOutlookPersonalEnviarCorreo`, que canjeaba un refresh token (cliente público, tenant `common`) y llamaba a `POST /me/sendMail` una vez por destinatario. El CLR devolvía siempre `Ok = NULL` (el error quedaba en un JSON descartado), se detenía en el primer fallo e ignoraba `fromname` y `replyto`.
- **Decisión:**
  - `HttpClient` tipado (`ClienteOutlookGraph`) con `AddResilientHttpClient`, sin MSAL ni el SDK de Graph: el refresh token ya existe y solo se necesitan dos llamadas. Ninguna se reintenta (POST).
  - Las credenciales (client id y refresh token) llegan en la solicitud, como en el CLR; no se registran (`ToString` sin el token). El refresh token renovado que devuelve Microsoft se descarta, por decisión del usuario.
  - Un mensaje por destinatario con `{Nombre}`/`{Email}`. Si alguno falla se sigue con los demás y se responde 502 indicando cuáles no lo recibieron; si todos fallan por la misma causa, solo se explica la causa.
  - `replyto` → `replyTo` de Graph; `fromname` se ignora (Graph usa el nombre del buzón).
  - Validación previa: client id con formato GUID, refresh token, direcciones y adjuntos de hasta 3 MB en total (límite de adjuntos en línea de `sendMail`).
  - Errores de Entra ID (AADSTS) y de Graph traducidos a mensajes para el usuario final en `ClasificadorErroresOutlook`; el código AADSTS se incluye para soporte.
  - Función PostgreSQL `crmoutlookpersonalenviarcorreo` con el mismo patrón que `sendsmtp` (ADR-012): `ok integer` (0 éxito, -1 error) y `okref`.
- **Alternativas:** MSAL `AcquireTokenByRefreshToken` (dependencia extra para un único canje); SDK de Microsoft Graph (pesado para una llamada); detenerse en el primer fallo como el CLR; devolver el refresh token nuevo en la respuesta y en una tercera columna (descartado por el usuario).
- **Consecuencias:** cuando el refresh token guardado caduque o se revoque habrá que volver a vincular la cuenta. Adjuntos de más de 3 MB no se admiten (requerirían sesiones de carga). Cada llamada pide un access token nuevo. Con muchos destinatarios el envío secuencial puede superar el timeout entrante de 30 s (504, envío parcial posible).

## ADR-012 — Función PostgreSQL `sendsmtp` sobre la extensión `http`

- **Fecha:** 2026-10-22 · **Estado:** Aceptada
- **Contexto:** Las bases PostgreSQL 18 necesitan un sustituto de `dbo.SendSMTP` (función CLR que devolvía `Ok/OkRef`) que use el Endpoint de correo de ApiLambda, con la ruta del Endpoint como parámetro.
- **Decisión:**
  - Función `plpgsql` `sendsmtp` (`sql/postgresql/correo/sendsmtp.sql`) que hace `http_post` con la extensión pgsql-http y traduce la respuesta: 200 → `ok = '0'`, `okref = ''`; cualquier otro caso → `ok = '-1'` y `okref` con los mensajes de `errors` (400), el `detail` (502) o un texto por estado/fallo de red.
  - Firma del CLR con `p_url` como primer parámetro y los parámetros desde `p_copy_to` opcionales. `p_files` se conserva por posición y se rechaza si viene informado (ADR-011).
  - `SET http.timeout_msec = 35000` en la propia función: algo más que el timeout entrante de la API (30 s) y sin afectar al resto de la sesión. (Reemplazado por `set_config(..., true)` en el cuerpo en ADR-026, porque Aurora lo rechaza.)
  - `REVOKE EXECUTE ... FROM PUBLIC`: con la URL como parámetro, la función permite hacer POST a cualquier host; se concede solo a los roles que envían correo. (Reemplazado: la URL salió de los parámetros en ADR-021 y la función es accesible para cualquier usuario desde ADR-024.)
- **Alternativas:** `plpython3u` (lenguaje untrusted, requiere superusuario y una versión concreta de Python); `pg_net` (asíncrono, no puede devolver `ok/okref` en la misma llamada); bandeja de salida en una tabla procesada por la API con `LISTEN/NOTIFY` (transaccional y con reintentos, pero cambia la semántica, guarda contraseñas en la base y añade Npgsql a la API; candidata para una tarea futura).
- **Consecuencias:** requiere instalar pgsql-http en cada servidor (incluida en el instalador de Windows usado; en Linux, paquete `postgresql-18-http` de PGDG). Igual que el CLR, el correo sale aunque la transacción que llama haga ROLLBACK y la transacción queda abierta durante el envío. La contraseña SMTP viaja de la base a la API: usar HTTPS o red interna.

## ADR-011 — Envío de correo con System.Net.Mail y contrato HTTP del módulo Correo

- **Fecha:** 2026-10-21 · **Estado:** Aceptada
- **Contexto:** Primera función CLR migrada: `SMTPCLR.EnvioMAIL` (`CrmCLR/SMTPCLR.cs`). Su valor principal es el clasificador de errores, ajustado a `SmtpException`, `SmtpFailedRecipientsException` y a las frases de Gmail, Microsoft 365, iCloud y Exchange. La función devolvía `Ok = -1` y `OkRef` con el mensaje para el usuario.
- **Decisión:**
  - Transporte con `System.Net.Mail.SmtpClient` (BCL, multiplataforma, sin paquetes) y `SendMailAsync` con `CancellationToken`. Se conserva `EnableSsl = true`, la autenticación con la cuenta y el alias como dirección From real.
  - Las credenciales SMTP llegan en la solicitud, igual que en el CLR (cada llamante usa su cuenta). Nunca se registran: `ToString` de `EnviarCorreoRequest` y `MensajeCorreo` omite la contraseña.
  - La validación (puerto, alias, cuenta, destinatarios, copias, adjuntos) se hace en el handler antes de contactar al servidor, con los mensajes del CLR, y se devuelven todos los errores a la vez.
  - Contrato HTTP en lugar de `Ok/OkRef`: 200 `EnviarCorreoResponse`; 400 `ValidationProblem` con errores por campo; 502 ProblemDetails con el mensaje clasificado en `detail`. El consumidor que necesite el antiguo `@Ok = -1` lo obtiene de cualquier estado distinto de 200.
  - Adjuntos solo como contenido Base64. No se admiten rutas de archivo (`files` del CLR): en el CLR apuntaban al disco del servidor SQL, que la API no ve, y en un servicio HTTP permitirían leer y enviar cualquier archivo accesible por el proceso.
  - Sin reintentos (operación no idempotente, ADR-005).
- **Alternativas:** MailKit (recomendado por Microsoft para código nuevo y con TLS implícito en 465, pero obliga a reescribir el clasificador sobre otras excepciones; se reevaluará si se necesita 465 u OAuth2); credenciales en configuración (impide que cada llamante use su cuenta, como hoy); responder siempre 200 con `ok/okRef` (oculta los fallos a la monitorización HTTP).
- **Consecuencias:** `SmtpClient` no admite el puerto 465 (TLS implícito). El endpoint acepta cualquier host y puerto: hasta que exista autenticación en la API debe exponerse solo en la red interna. El clasificador y la tabla MIME viven en Infrastructure y están cubiertos por pruebas Unit.

## ADR-010 — CI en GitHub Actions para Windows y Linux

- **Fecha:** 2026-10-13 · **Estado:** Aceptada
- **Contexto:** El remoto es GitHub y el proyecto debe ser portable desde el inicio.
- **Decisión:** `.github/workflows/ci.yml` ejecuta `scripts/verificar.sh` (restore, build Release, test, prueba de humo HTTP) en `ubuntu-latest` y `windows-latest`.
- **Alternativas:** solo documentar comandos (sin garantía de portabilidad continua).
- **Consecuencias:** el workflow todavía no se ha ejecutado en GitHub (requiere push). `scripts/*.sh` debe versionarse con bit ejecutable.

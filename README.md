# ApiLambda

API modular en ASP.NET Core 10 que sustituirá progresivamente funciones CLR de SQL Server mediante servicios HTTP (REST/JSON) y permitirá integrar PostgreSQL y otros sistemas.

Estado actual: **versión 1.1.1**. Incluye el módulo Sistema (estado y versión), el módulo Correo (envío SMTP, sustituye a `SMTPCLR.EnvioMAIL`), Health Checks, manejo centralizado de errores, logging estructurado, OpenAPI y la base de resiliencia. Todavía no hay acceso a base de datos.

## Requisitos

- .NET SDK 10.0.100 o superior (banda 10.0.x, ver `global.json`).
- Windows o Linux (x64). Opcional: `curl` para probar los endpoints.
- IDE (opcional): Visual Studio 2026 (18.x), VS Code con C# Dev Kit o Rider con soporte de .NET 10. **Visual Studio 2022 no sirve**: no puede cargar proyectos con el SDK 10 (requiere MSBuild 18); la terminal funciona igualmente.
- Opcional, solo para desarrollo: [Graphify](docs/GRAPHIFY.md) (`pip install graphifyy`).

## Inicio rápido

Los mismos comandos funcionan en Windows (PowerShell, cmd o Git Bash) y en Linux:

```bash
dotnet restore
dotnet build
dotnet test
dotnet run --project ApiLambda.Api
```

Las credenciales de los Endpoints de integración llegan cifradas en `credentials` con una clave compartida fija en el código (ADR-023, ver [docs/CIFRADO_CREDENCIALES.md](docs/CIFRADO_CREDENCIALES.md)). No hace falta configurarla para arrancar la API.

La API escucha en `http://localhost:5099` con el perfil `http` de desarrollo. Detalles de puertos, certificados y despliegue en [docs/MULTIPLATAFORMA.md](docs/MULTIPLATAFORMA.md).

Verificación completa (restore, build Release, test y prueba de humo HTTP) en Linux o Git Bash:

```bash
./scripts/verificar.sh
```

## Endpoints

| Método | Ruta | Descripción |
|---|---|---|
| GET | `/api/sistema/estado` | Nombre, versión, estatus, entorno y fecha UTC. |
| POST | `/api/correo/enviar` | Envía un correo HTML por SMTP. 200 enviado, 400 datos inválidos, 502 rechazo del servidor SMTP. |
| POST | `/api/correo/outlook/enviar` | Envía un correo HTML con Microsoft Graph desde un buzón de Microsoft 365 con las credenciales de una aplicación (tenant, client id, client secret). 200 enviado, 400 datos inválidos, 502 credenciales o envío rechazados por Microsoft. |
| POST | `/api/correo/gmail/enviar` | Envía un correo HTML con la API de Gmail desde un buzón de Google Workspace con una cuenta de servicio con delegación de todo el dominio. 200 enviado, 400 datos inválidos, 502 cuenta de servicio o envío rechazados por Google. |
| POST | `/api/meta/anuncios/crear` | Crea en Meta un anuncio de clientes potenciales en pausa (formulario instantáneo, campaña, conjunto de anuncios, imagen, creativo y anuncio). 200 con los Id., 400 datos inválidos, 502 rechazo de Meta (con `creados` si quedó a medias). Timeout de 120 s. |
| POST | `/api/meta/anuncios/estatus/consultar` | Estatus efectivo de un anuncio, conjunto o campaña, con su descripción en español. |
| POST | `/api/meta/anuncios/estatus/actualizar` | Cambia el estatus a ACTIVE, PAUSED, ARCHIVED o DELETED. |
| POST | `/api/meta/anuncios/prospectos/consultar` | Prospectos del formulario instantáneo de un anuncio, un elemento por campo y valor. |
| POST | `/api/mailchimp/campanas/enviar` | Registra los destinatarios en la primera audiencia de Mailchimp, crea un segmento con ellos y les envía una campaña HTML. 200 con los Id. y los destinatarios omitidos, 400 datos inválidos, 502 rechazo de Mailchimp (con `creados` si la campaña quedó como borrador). Timeout de 120 s. |
| POST | `/api/linkedin/campanas/crear` | Crea en LinkedIn una publicidad de generación de contactos para México (imágenes, formulario de lead gen, grupo de campañas, campaña, post patrocinado, creative y activación). 200 con los URN creados, 400 datos inválidos, 502 rechazo de LinkedIn (con `creados` si quedó a medias). Timeout de 120 s; cuerpo hasta 150 MB. |
| POST | `/api/linkedin/campanas/estado/cambiar` | Activa o pausa una publicidad de LinkedIn en cascada (grupo, campaña y creatives) con la bitácora de cada paso. Timeout de 120 s. |
| POST | `/api/linkedin/campanas/estado/consultar` | Estado de una campaña de LinkedIn en español: estado, entrega, objetivo, presupuesto y fechas. |
| POST | `/api/twilio/sms/enviar` | Envía un SMS con Twilio. 200 con el SID del mensaje, 400 datos inválidos, 502 rechazo de Twilio. |
| POST | `/api/twilio/whatsapp/enviar` | Envía un WhatsApp de texto libre con hasta 10 archivos (URL) con Twilio. |
| POST | `/api/twilio/whatsapp/plantilla/enviar` | Envía una plantilla aprobada de WhatsApp (Twilio Content) a un celular de México. |
| GET | `/health/live` | Liveness: el proceso responde (`Healthy`). |
| GET | `/health/ready` | Readiness: todas las dependencias registradas están sanas. |
| GET | `/openapi/v1.json` | Documento OpenAPI (solo en Development). |

Ejemplo:

```bash
curl http://localhost:5099/api/sistema/estado
```

```json
{"nombre":"ApiLambda","version":"1.1.1","estatus":"online","entorno":"Development","fechaUtc":"2026-10-13T21:28:49.5273135Z"}
```

Las credenciales de los servicios externos (usuario y contraseña SMTP, tokens, secretos de cliente, cuentas de servicio) no se aceptan en texto plano: llegan cifradas por PostgreSQL (`dbo.EncriptaCredenciales`) en el campo `credentials` y la API las descifra antes del caso de uso (ADR-022). Envío de correo:

```bash
curl -X POST http://localhost:5099/api/correo/enviar -H "Content-Type: application/json"   -d '{"servidor":"smtp.office365.com","puerto":587,"credentials":"<Base64 de dbo.EncriptaCredenciales({usuario, contrasena})>","para":["destino@cliente.com"],"asunto":"Prueba","cuerpo":"<p>Hola</p>"}'
```

Los errores se devuelven como ProblemDetails (`application/problem+json`, RFC 9457) con `traceId` y sin detalles internos.

## Estructura

```
ApiLambda.slnx
├── ApiLambda.Api/             Host ASP.NET Core: Endpoints, Middleware, Health Checks, OpenAPI, composición DI
│   ├── Configuracion/         Opciones y extensiones de resiliencia entrante
│   ├── Correo/                Endpoints del módulo Correo
│   ├── Linkedin/              Endpoints del módulo LinkedIn (publicidad)
│   ├── Mailchimp/             Endpoints del módulo Mailchimp (campañas)
│   ├── Meta/                  Endpoints del módulo Meta (anuncios)
│   ├── Seguridad/             Middleware que descifra el campo credentials
│   ├── Sistema/               Endpoints del módulo Sistema
│   └── Twilio/                Endpoints del módulo Twilio (SMS y WhatsApp)
├── ApiLambda.Application/     Casos de uso (Vertical Slices) y abstracciones
│   ├── Abstracciones/
│   ├── Correo/EnviarCorreo/
│   ├── Linkedin/CrearPublicidadLinkedin/ (y cambiar/consultar estado)
│   ├── Mailchimp/EnviarCampanaMailchimp/
│   ├── Meta/CrearAnuncioMeta/ (y estatus, prospectos)
│   ├── Sistema/ObtenerEstado/
│   └── Twilio/EnviarSmsTwilio/ (y WhatsApp, plantilla)
├── ApiLambda.Contracts/       DTO de entrada/salida compartidos
├── ApiLambda.Infrastructure/  Implementaciones técnicas (SMTP, clientes HTTP resilientes, descifrado OpenPGP)
├── ApiLambda.Tests/           Unit, Integration y pruebas de reglas de arquitectura
├── docs/                      Documentación y archivos de continuidad
├── scripts/                   verificar.sh, actualizar-grafo.sh, probar-cifrado-cruzado.sh
└── sql/postgresql/            Funciones PostgreSQL que llaman a la API; seguridad/ con el cifrado; ejemplos/ con una llamada de prueba por función
```

Grafo de dependencias entre proyectos:

```
Api ──► Application ──► Contracts
 │           ▲
 └──► Infrastructure
Tests ──► Api, Application, Infrastructure, Contracts
```

## Configuración

Se usa `appsettings.json`, `appsettings.{Environment}.json` y variables de entorno (separador `__`). Ejemplos:

| Variable | Efecto |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Development` / `Production`. |
| `ASPNETCORE_URLS` | URLs de escucha, p. ej. `http://0.0.0.0:8080`. |
| `Resiliencia__TimeoutSolicitudSegundos` | Timeout por solicitud (1–600, por defecto 30). |
| `Resiliencia__TimeoutOperacionLargaSegundos` | Timeout de las operaciones largas, como crear un anuncio de Meta o una publicidad de LinkedIn o enviar una campaña de Mailchimp (1–600, por defecto 120). |
| `LinkedIn__Version` | Cabecera `LinkedIn-Version` (AAAAMM) cuando la solicitud no la indica (por defecto 202610). |
| `Resiliencia__LimiteConcurrencia` | Solicitudes simultáneas (1–10000, por defecto 100). |
| `Resiliencia__LimiteCola` | Solicitudes en espera antes de responder 503 (por defecto 100). |

Una configuración inválida detiene el arranque con un mensaje explícito. No se guardan secretos en el repositorio: use variables de entorno (en producción, desde el gestor de secretos).

## Documentación

- [docs/ESTADO_PROYECTO.md](docs/ESTADO_PROYECTO.md) — estado actual verificable.
- [docs/BITACORA_MODULOS.md](docs/BITACORA_MODULOS.md) — módulos y su estado.
- [docs/DECISIONES_ARQUITECTONICAS.md](docs/DECISIONES_ARQUITECTONICAS.md) — ADR.
- [docs/CIFRADO_CREDENCIALES.md](docs/CIFRADO_CREDENCIALES.md) — credenciales cifradas y la clave compartida fija (ubicación, cambio de clave y riesgos).
- [docs/RESILIENCIA.md](docs/RESILIENCIA.md) — estrategia de resiliencia.
- [docs/MULTIPLATAFORMA.md](docs/MULTIPLATAFORMA.md) — Windows, Linux y despliegue.
- [docs/GRAPHIFY.md](docs/GRAPHIFY.md) — grafo de conocimiento del código.
- [docs/CONTINUIDAD_CLAUDE.md](docs/CONTINUIDAD_CLAUDE.md) — traspaso entre sesiones.

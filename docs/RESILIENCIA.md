# Estrategia de resiliencia

Principio: usar componentes mantenidos del framework y aplicar cada mecanismo solo donde existe el riesgo que mitiga. El endpoint `GET /api/sistema/estado` no tiene dependencias externas, por eso no lleva políticas propias. Decisión registrada en [ADR-005](DECISIONES_ARQUITECTONICAS.md#adr-005--resiliencia-con-componentes-mantenidos-del-framework).

## Resumen

| Mecanismo | Dónde | Implementación | Estado |
|---|---|---|---|
| Timeout por solicitud entrante | Api | Middleware `RequestTimeouts`, `Resiliencia:TimeoutSolicitudSegundos` (30 s) → 504; política `OperacionLarga` (`TimeoutOperacionLargaSegundos`, 120 s) solo para `POST /api/meta/anuncios/crear` | Implementado |
| Control de concurrencia | Api | `RateLimiter` + `ConcurrencyLimiter` global, `LimiteConcurrencia`/`LimiteCola` → 503 | Implementado |
| Reintentos limitados | Infrastructure (HTTP saliente) | `AddStandardResilienceHandler`: 3 reintentos | Implementado, sin clientes aún |
| Backoff exponencial + jitter | Infrastructure | Incluido en el handler estándar (base 2 s) | Implementado, sin clientes aún |
| Timeout por intento y total | Infrastructure | 10 s por intento, 30 s total (valores por defecto); `ClienteGmailApi` y `ClienteMetaGraph`: 25 s por intento para subir mensajes o imágenes grandes | Implementado (Outlook, Gmail, Meta) |
| Circuit Breaker | Infrastructure | Incluido en el handler estándar (ratio de fallos 10 %, ventana 30 s; 60 s en `ClienteGmailApi` y `ClienteMetaGraph`, que debe ser al menos el doble del timeout por intento) | Implementado (Outlook, Gmail, Meta) |
| Idempotencia | Infrastructure / futuros Endpoints | Reintentos desactivados en POST, PUT, PATCH, DELETE, CONNECT | Parcial (ver abajo) |
| Reinicio supervisado | Plataforma | systemd / Windows Service / Docker / Kubernetes + Health Checks | Documentado |

## Solicitudes entrantes

Configuración (`appsettings.json` o variables `Resiliencia__*`), validada al arrancar con DataAnnotations:

```json
"Resiliencia": {
  "TimeoutSolicitudSegundos": 30,
  "TimeoutOperacionLargaSegundos": 120,
  "LimiteConcurrencia": 100,
  "LimiteCola": 100
}
```

- El timeout cancela `HttpContext.RequestAborted`. Los handlers con I/O deben recibir un `CancellationToken` y propagarlo hasta el driver (Npgsql, `HttpClient`) para que la cancelación sea efectiva. El Middleware no aplica timeouts mientras hay un depurador adjunto.
- `/health/live` y `/health/ready` están excluidos del limitador para que el orquestador pueda sondear bajo carga.

## Llamadas salientes (HttpClient)

Registrar cada cliente externo así:

```csharp
services.AddResilientHttpClient<IClienteExterno, ClienteExterno>(opciones =>
{
    // Solo si se necesita ajustar los valores por defecto:
    opciones.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
});
```

`HttpClientResilienteExtensions` (Infrastructure) aplica el pipeline estándar en este orden: limitador de concurrencia → timeout total → reintentos (backoff exponencial con jitter) → Circuit Breaker → timeout por intento. Para enlazar los valores con configuración: `opciones => configuration.GetSection("Clientes:X:Resiliencia").Bind(opciones)`.

Pruebas: `HttpClientResilienteExtensionsTests` comprueba que un GET con dos 503 se reintenta hasta el 200 y que un POST con 503 no se reintenta.

## Envío de correo (SMTP)

`POST /api/correo/enviar` no reintenta: un correo entregado dos veces es un efecto duplicado visible para el destinatario. El envío usa el `CancellationToken` de la solicitud, así que el timeout entrante (30 s) lo interrumpe y se responde 504; en ese caso el servidor SMTP pudo haber aceptado el mensaje. Los rechazos y fallos de conexión se responden 502 con el motivo clasificado.

## Anuncios de Meta

Crear un anuncio son seis llamadas a la Graph API (imagen, formulario, campaña, conjunto, creativo y anuncio), por eso usa la política entrante `OperacionLarga` (120 s, `.WithRequestTimeout(ResilienciaOptions.PoliticaOperacionLarga)`); las funciones PostgreSQL esperan 125 s. Ninguna creación se reintenta y Meta no revierte lo creado: si un paso falla, el 502 incluye `creados` con los Id. ya creados. Un timeout (saliente o entrante) puede dejar objetos creados sin que la API lo sepa; el mensaje pide revisarlo en el Administrador de anuncios antes de reintentar. Las consultas de estatus y prospectos son GET y sí se reintentan.

## Idempotencia

- Lecturas (GET/HEAD/OPTIONS) se reintentan.
- Operaciones con efectos secundarios no se reintentan por defecto. Cuando un sistema externo admita clave de idempotencia, el cliente podrá enviar la cabecera correspondiente y volver a habilitar los reintentos para esa operación en `configurar`.
- Pendiente (cuando existan Endpoints de escritura): aceptar `Idempotency-Key` en la API y persistir el resultado por clave para responder lo mismo ante repeticiones.

## Reinicio supervisado

La aplicación no se reinicia a sí misma. La plataforma de alojamiento supervisa el proceso:

- **systemd:** `Restart=on-failure`, `RestartSec=5` (ver [MULTIPLATAFORMA.md](MULTIPLATAFORMA.md)).
- **Windows Service:** acciones de recuperación `sc.exe failure ApiLambda reset= 86400 actions= restart/5000/restart/5000/restart/30000`.
- **Docker:** `--restart unless-stopped` y `HEALTHCHECK` contra `/health/live`.
- **Kubernetes:** `livenessProbe` → `/health/live`, `readinessProbe` → `/health/ready`.

El apagado ordenado lo gestiona el host genérico de .NET (SIGTERM / Ctrl+C / parada de servicio).

# CLAUDE.md — ApiLambda

## Propósito

API REST modular (ASP.NET Core 10) que sustituirá funciones CLR de SQL Server por servicios HTTP y luego integrará PostgreSQL y otros sistemas. Requisitos originales en `idea.md`.

## Stack

.NET 10 (SDK 10.0.x según `global.json`), C# 14, ASP.NET Core Minimal APIs, Microsoft.Extensions.DependencyInjection, OpenAPI, Health Checks, Microsoft.Extensions.Http.Resilience, xUnit 2.9.3. Windows y Linux. Paquetes con Central Package Management (`Directory.Packages.props`).

## Reglas arquitectónicas

- Dependencias: `Api → Application, Infrastructure`; `Application → Contracts`; `Infrastructure → Application`; `Contracts` sin dependencias internas. Sin ciclos. Las verifica `ApiLambda.Tests/Arquitectura/ReglasDependenciaTests.cs`.
- Application no usa ASP.NET Core, HttpContext ni Npgsql.
- Vertical Slices: `Application/<Modulo>/<CasoDeUso>/<CasoDeUso>Handler.cs`; Endpoints en `Api/<Modulo>/<Modulo>Endpoints.cs`, mapeados bajo `/api`; DTO en `Contracts/<Modulo>/` solo si se comparten.
- Interfaces solo en límites de infraestructura o para aislar pruebas. Sin MediatR, CQRS completo ni microservicios.
- Resiliencia y errores con mecanismos del framework (ver `docs/RESILIENCIA.md`, ADR-005/006). HttpClient externos con `AddResilientHttpClient`.
- No incorporar PostgreSQL ni funcionalidades futuras sin una tarea concreta.

## Convenciones de código

- Documentación y comentarios en español; términos técnicos en inglés (Endpoint, Handler, Middleware, DTO...).
- Conceptos de negocio y casos de uso en español (`ObtenerEstadoSistemaHandler`, `InformacionAplicacion`); métodos de composición con el idioma del framework (`AddApplication`, `AddInfrastructure`, `MapSistemaEndpoints`, `AddResilientHttpClient`).
- Nullable habilitado, warnings as errors, `AnalysisLevel=latest-recommended`. Async + `CancellationToken` en I/O. `ILogger` para logging. `TimeProvider` para la hora.
- Pruebas: `Metodo_Escenario_Resultado`, carpetas `Unit/`, `Integration/`, `Arquitectura/`.
- Sin secretos en el repositorio; configuración por appsettings + variables de entorno (`Seccion__Clave`). Única excepción: la clave compartida del cifrado de credenciales, fija en el código por decisión del usuario (ADR-023). Está en `ClaveCredenciales.cs`, `01_credenciales.sql`, `InstalacionAPIServices.sql` y el `Credenciales.php` de phpApi, que deben ser idénticos. Nunca copiar su valor en documentación ni en logs.

## Comandos

```bash
dotnet restore
dotnet build
dotnet test
dotnet run --project ApiLambda.Api        # http://localhost:5099
./scripts/verificar.sh                   # restore + build Release + test + prueba de humo HTTP
./scripts/actualizar-grafo.sh            # regenera y verifica el grafo de Graphify
```

## Graphify

- Herramienta de desarrollo, nunca dependencia de la API. `graphify-out/` no se versiona: regenerar con `./scripts/actualizar-grafo.sh` antes de consultar.
- Usar el grafo para orientarse (`graphify explain`, `affected`, `path`, `query`); confirmar siempre en el código. Distinguir aristas EXTRACTED de INFERRED.
- Detalles y limitaciones: `docs/GRAPHIFY.md`.

## Retomar el desarrollo

1. Leer `docs/CONTINUIDAD_CLAUDE.md` y `docs/ESTADO_PROYECTO.md`.
2. Revisar `docs/BITACORA_MODULOS.md` y los ADR relevantes en `docs/DECISIONES_ARQUITECTONICAS.md`.
3. Comprobar `git status`, `dotnet build` y `dotnet test`.
4. Regenerar el grafo si la tarea implica relaciones entre componentes.

## Antes de cerrar una etapa

1. Ejecutar las pruebas y registrar el resultado real (no marcar «probado» sin evidencia).
2. Actualizar `docs/BITACORA_MODULOS.md`, `docs/ESTADO_PROYECTO.md` y `docs/CONTINUIDAD_CLAUDE.md` (fecha UTC).
3. Registrar en `docs/DECISIONES_ARQUITECTONICAS.md` solo decisiones relevantes.
4. Ejecutar `./scripts/actualizar-grafo.sh` si cambió el código.
5. Anotar pendientes. Nunca guardar tokens, contraseñas ni credenciales en estos archivos.

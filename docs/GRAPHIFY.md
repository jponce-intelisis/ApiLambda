# Graphify — grafo de conocimiento del código

Graphify es una **herramienta de desarrollo** para navegar relaciones entre proyectos, clases, métodos e interfaces. ApiLambda no depende de ella en compilación ni en ejecución. El código fuente y las pruebas son la fuente de verdad; el grafo es una ayuda de orientación ([ADR-009](DECISIONES_ARQUITECTONICAS.md#adr-009--graphify-como-herramienta-de-desarrollo-salida-no-versionada)).

## Instalación verificada

| Dato | Valor |
|---|---|
| Paquete PyPI | `graphifyy` (con doble «y») |
| Versión verificada | 0.9.80 (`graphify --version`) |
| Entorno | Python 3.10 en Windows; ejecutable en `%APPDATA%\Python\Python310\Scripts\graphify` |
| Modo usado | AST local, sin LLM ni API keys (extractor C# incluido) |

```bash
pip install graphifyy
graphify --version
graphify --help
```

En Linux: `pipx install graphifyy` o `python3 -m pip install --user graphifyy`.

## Generar o actualizar el grafo

```bash
./scripts/actualizar-grafo.sh          # incremental: graphify update .
./scripts/actualizar-grafo.sh --force  # tras eliminar/renombrar módulos (acepta menos nodos)
```

El script ejecuta `graphify update .`, comprueba que `graphify-out/graph.json` exista y contenga los símbolos clave (`ObtenerEstadoSistemaHandler`, `IInformacionAplicacion`, `InformacionAplicacion`, `EstadoSistemaResponse`, `EnviarCorreoHandler`, `IEnviadorCorreo`, `EnviadorCorreoSmtp`, `ClasificadorErroresSmtp`) y muestra el recuento de nodos, aristas y confianza. Termina con error si algo falla.

Comandos equivalentes sin script: `graphify update .` (incremental) o `graphify extract . --code-only` seguido de `graphify cluster-only . --no-label` (reconstrucción completa).

### Artefactos generados (verificados el 2026-10-13)

En `graphify-out/` (excluido de Git, contiene rutas absolutas locales):

| Archivo | Contenido |
|---|---|
| `graph.json` | Grafo (nodos, aristas con `relation`, `confidence`, `source_file`, `source_location`). |
| `GRAPH_REPORT.md` | Resumen: God Nodes, comunidades, conexiones destacadas. |
| `graph.html` | Visualización interactiva (abrir en el navegador). |
| `manifest.json`, `cache/` | Estado incremental. |

Última generación: 194 nodos, 255 aristas (251 EXTRACTED, 4 INFERRED).

## Exclusiones (`.graphifyignore`)

Además de `.gitignore` (ya excluye `bin/`, `obj/`, `TestResults/`), `.graphifyignore` excluye binarios, paquetes, `graphify-out/`, archivos de secretos/certificados y `*.md`. La documentación se excluye porque genera nodos homónimos de los proyectos (p. ej. `ApiLambda.Api` en un Markdown y en el `.csproj`) y vuelve ambiguas las consultas.

## Qué extrae y qué no

Graphify etiqueta cada arista con `confidence`:

- **EXTRACTED** — leída del código: `ProjectReference`/`PackageReference` de los `.csproj` (relación `imports`), `using`, contención (`contains`, `method`, `defines`), `implements`, `inherits`, llamadas directas y referencias de tipo.
- **INFERRED** — deducida (4 aristas hoy), p. ej. `MapSistemaEndpoints() → Handle()`: la llamada pasa por un parámetro inyectado en una lambda, por lo que el extractor la infiere por nombre.

Relaciones extraídas comprobadas: el grafo de proyectos coincide con la arquitectura documentada (`Api → Application, Infrastructure`; `Application → Contracts`; `Infrastructure → Application`; `Tests →` los cuatro).

Limitaciones observadas:

- `ApiLambda.Api/Program.cs` no produce símbolos (top-level statements): la composición de Middleware y DI **no** aparece en el grafo.
- La resolución por Dependency Injection (qué implementación recibe una interfaz en tiempo de ejecución) no se extrae; solo la relación `implements` estática.
- `.props`, `.http`, `.editorconfig` no se clasifican.

## Consultas útiles (sintaxis confirmada con `graphify --help`)

```bash
graphify explain "IInformacionAplicacion"        # nodo y vecinos, con confianza y archivo:línea
graphify explain "ApiLambda.Contracts"           # quién referencia el proyecto
graphify affected "EstadoSistemaResponse"        # impacto inverso de cambiar un contrato
graphify path "SistemaEndpoints" "IInformacionAplicacion" --undirected
graphify query "ObtenerEstadoSistemaHandler" --budget 1500
graphify query "SistemaEndpoints" --context call # filtra por tipo de arista
graphify god-nodes --top 10                      # nodos más conectados
```

Si un nombre es ambiguo, Graphify pide `ruta::símbolo` o el id completo del nodo.

## Mantenimiento

Actualizar el grafo cuando se cree, elimine o modifique un módulo:

1. Implementar y probar el cambio (`dotnet test`).
2. Ejecutar `./scripts/actualizar-grafo.sh` (o `--force` si se eliminaron archivos o símbolos).
3. Revisar que el resumen no muestre errores y que `graphify explain "<NuevoHandler>"` devuelva sus relaciones.
4. Si el módulo añade símbolos clave, agregarlos a la lista de verificación del script.

Opcional (no instalado): `graphify hook install` crea hooks de Git post-commit/post-checkout que reconstruyen el grafo automáticamente. No se regenera el grafo en solicitudes HTTP ni en la compilación.

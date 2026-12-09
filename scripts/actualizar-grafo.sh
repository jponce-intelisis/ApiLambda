#!/usr/bin/env bash
# Regenera y verifica el grafo de conocimiento de ApiLambda con Graphify.
# Herramienta de desarrollo: la API no depende de Graphify en ejecución.
# Uso (desde cualquier directorio, Linux o Git Bash en Windows):
#   ./scripts/actualizar-grafo.sh           # actualización incremental (AST local, sin LLM)
#   ./scripts/actualizar-grafo.sh --force   # tras eliminar o renombrar módulos (acepta menos nodos)
set -euo pipefail

cd "$(dirname "$0")/.."

if ! command -v graphify > /dev/null 2>&1; then
  echo "Graphify no está instalado. Instalación: pip install graphifyy  (ver docs/GRAPHIFY.md)" >&2
  exit 1
fi

PYTHON="$(command -v python3 || command -v python)"

echo "==> $(graphify --version 2>/dev/null || echo graphify)"
graphify update . "$@"

GRAFO="graphify-out/graph.json"
if [[ ! -s "${GRAFO}" ]]; then
  echo "ERROR: no se generó ${GRAFO}" >&2
  exit 1
fi

# Verificación: el grafo debe contener los símbolos clave del esqueleto.
"${PYTHON}" - "${GRAFO}" <<'PY'
import collections, json, sys

grafo = json.load(open(sys.argv[1], encoding="utf-8"))
nodos, aristas = grafo["nodes"], grafo["links"]
etiquetas = {n["label"] for n in nodos}
esperados = ["ObtenerEstadoSistemaHandler", "IInformacionAplicacion", "InformacionAplicacion", "EstadoSistemaResponse",
             "EnviarCorreoHandler", "IEnviadorCorreo", "EnviadorCorreoSmtp", "ClasificadorErroresSmtp"]
faltantes = [e for e in esperados if e not in etiquetas]

confianza = collections.Counter(a.get("confidence", "?") for a in aristas)
print(f"==> {len(nodos)} nodos, {len(aristas)} aristas; confianza: {dict(confianza)}")

if faltantes:
    sys.exit(f"ERROR: faltan nodos esperados en el grafo: {faltantes}")
print("==> Grafo verificado")
PY

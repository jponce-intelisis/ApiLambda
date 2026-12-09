#!/usr/bin/env bash
# Verificación completa de ApiLambda: restore, build, test y prueba de humo HTTP.
# Uso (desde la raíz del repositorio, Linux o Git Bash en Windows):
#   ./scripts/verificar.sh            # todo
#   ./scripts/verificar.sh --sin-humo # omite el arranque de la API
set -euo pipefail

cd "$(dirname "$0")/.."

PUERTO="${PUERTO:-5180}"
URL="http://localhost:${PUERTO}"

echo "==> dotnet $(dotnet --version) en $(uname -s)"
dotnet restore
dotnet build --no-restore --configuration Release
dotnet test --no-build --configuration Release

if [[ "${1:-}" == "--sin-humo" ]]; then
  exit 0
fi

echo "==> Prueba de humo en ${URL}"
ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="${URL}" \
  dotnet run --project ApiLambda.Api --no-build --configuration Release --no-launch-profile > /dev/null 2>&1 &
PID_API=$!
trap 'kill "${PID_API}" 2>/dev/null || true' EXIT

for _ in $(seq 1 30); do
  if curl -fs "${URL}/health/live" > /dev/null; then break; fi
  sleep 1
done

curl -fs "${URL}/health/live" | grep -q '^Healthy$'
curl -fs "${URL}/health/ready" | grep -q '^Healthy$'
ESTADO="$(curl -fs "${URL}/api/sistema/estado")"
echo "    ${ESTADO}"
echo "${ESTADO}" | grep -q '"version":"1.1.1"'
echo "${ESTADO}" | grep -q '"estatus":"online"'

# Credenciales en texto plano: 400 sin contactar a Twilio.
RECHAZO="$(curl -s -w ' %{http_code}' -H 'Content-Type: application/json' \
  -d '{"accountSid":"AC0123456789abcdef0123456789abcdef","authToken":"x"}' "${URL}/api/twilio/sms/enviar")"
echo "${RECHAZO}" | grep -q 'deben enviarse cifradas en el campo credentials'
echo "${RECHAZO}" | grep -q ' 400$'
echo "    credenciales en texto plano: 400"

echo "==> Verificación correcta"

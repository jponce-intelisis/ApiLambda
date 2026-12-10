#!/usr/bin/env bash
# Compila ApiLambda para Linux (self-contained) y genera deployLinux/apilambda-linux-<arq>.tar.gz.
# Uso (Linux, macOS o Git Bash en Windows):
#   ./deployLinux/publicar.sh          # x64   (t2.micro / t3.micro)
#   ./deployLinux/publicar.sh arm64    # arm64 (t4g.micro)
set -euo pipefail

ARQ="${1:-x64}"
case "${ARQ}" in
  x64|arm64) ;;
  *) echo "Arquitectura no válida: ${ARQ} (usar x64 o arm64)" >&2; exit 2 ;;
esac

DEPLOY="$(cd "$(dirname "$0")" && pwd)"
RAIZ="$(dirname "${DEPLOY}")"
RID="linux-${ARQ}"
NOMBRE="apilambda-${RID}"
STAGING="${DEPLOY}/paquete/${NOMBRE}"
ARCHIVO="${DEPLOY}/${NOMBRE}.tar.gz"

echo "==> Publicando ApiLambda.Api para ${RID} (self-contained, Release)"
rm -rf "${STAGING}"
dotnet publish "${RAIZ}/ApiLambda.Api/ApiLambda.Api.csproj" \
  -c Release -r "${RID}" --self-contained true \
  -p:ServerGarbageCollection=false -p:ConcurrentGarbageCollection=false \
  -p:DebugType=none -p:GenerateDocumentationFile=false \
  -o "${STAGING}/app"

# appsettings.Development.json no se usa en el servidor (ASPNETCORE_ENVIRONMENT=Production).
rm -f "${STAGING}/app/appsettings.Development.json"

cp -r "${DEPLOY}/config" "${STAGING}/config"
cp "${DEPLOY}/instalar.sh" "${STAGING}/instalar.sh"
chmod +x "${STAGING}/instalar.sh" "${STAGING}/app/ApiLambda.Api"

echo "==> Empaquetando ${ARCHIVO}"
rm -f "${ARCHIVO}"
tar -czf "${ARCHIVO}" -C "${DEPLOY}/paquete" "${NOMBRE}"

echo "==> Listo: ${ARCHIVO} ($(du -h "${ARCHIVO}" | cut -f1))"
echo "    Subir:    scp -i tu-llave.pem \"${ARCHIVO}\" ubuntu@IP-EC2:~"
echo "    Instalar: ssh -i tu-llave.pem ubuntu@IP-EC2 \"tar -xzf ${NOMBRE}.tar.gz && sudo bash ${NOMBRE}/instalar.sh\""

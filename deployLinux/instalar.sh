#!/usr/bin/env bash
# Instala o actualiza ApiLambda en Ubuntu (22.04 / 24.04) — pensado para una instancia EC2 micro.
# Se ejecuta EN EL SERVIDOR, dentro de la carpeta extraída del paquete apilambda-linux-<arq>.tar.gz:
#   sudo ./instalar.sh              # API en 127.0.0.1:5000 + nginx en el puerto 80
#   sudo ./instalar.sh --sin-nginx  # API expuesta directamente en 0.0.0.0:5000
# Es idempotente: volver a ejecutarlo con un paquete nuevo actualiza la aplicación y conserva
# /etc/apilambda/apilambda.env.
set -euo pipefail

CON_NGINX=1
for argumento in "$@"; do
  case "${argumento}" in
    --sin-nginx) CON_NGINX=0 ;;
    *) echo "Argumento desconocido: ${argumento}" >&2; exit 2 ;;
  esac
done

if [[ "${EUID}" -ne 0 ]]; then
  echo "Ejecutar con sudo: sudo ./instalar.sh" >&2
  exit 1
fi

ORIGEN="$(cd "$(dirname "$0")" && pwd)"
DESTINO=/opt/apilambda
CONFIG=/etc/apilambda
USUARIO=apilambda

if [[ ! -f "${ORIGEN}/app/ApiLambda.Api" ]]; then
  echo "No se encontró ${ORIGEN}/app/ApiLambda.Api: extraer el paquete completo antes de instalar." >&2
  exit 1
fi

# Arquitectura del paquete frente a la del servidor (t2/t3.micro = x86_64, t4g.micro = aarch64).
if command -v file > /dev/null; then
  TIPO_BINARIO="$(file -b "${ORIGEN}/app/ApiLambda.Api")"
  case "$(uname -m)" in
    x86_64) ESPERADO='x86-64' ;;
    aarch64) ESPERADO='aarch64' ;;
    *) ESPERADO='' ;;
  esac
  if [[ -n "${ESPERADO}" && "${TIPO_BINARIO}" != *"${ESPERADO}"* ]]; then
    echo "El paquete no corresponde a la arquitectura del servidor ($(uname -m))." >&2
    echo "Para t4g.micro (ARM) publicar con: .\\deployLinux\\publicar.ps1 -Arquitectura arm64" >&2
    exit 1
  fi
fi

echo "==> Dependencias del sistema"
export DEBIAN_FRONTEND=noninteractive
apt-get update -y
PAQUETE_ICU="$(apt-cache pkgnames | grep -E '^libicu[0-9]+$' | sort -V | tail -n 1)"
apt-get install -y ca-certificates curl zlib1g libstdc++6 "${PAQUETE_ICU}"
apt-get install -y libssl3t64 2>/dev/null || apt-get install -y libssl3
if [[ "${CON_NGINX}" -eq 1 ]]; then
  apt-get install -y nginx
fi

echo "==> Swap (las instancias micro tienen 1 GB de RAM)"
if [[ "$(swapon --show --noheadings | wc -l)" -eq 0 ]]; then
  if [[ ! -f /swapfile ]]; then
    fallocate -l 1G /swapfile || dd if=/dev/zero of=/swapfile bs=1M count=1024
    chmod 600 /swapfile
    mkswap /swapfile
  fi
  swapon /swapfile
  grep -q '^/swapfile ' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
  sysctl -w vm.swappiness=10 > /dev/null
  echo 'vm.swappiness=10' > /etc/sysctl.d/99-apilambda-swap.conf
  echo "    swap de 1 GB activado"
else
  echo "    ya existe swap, sin cambios"
fi

echo "==> Usuario de servicio"
if ! id "${USUARIO}" > /dev/null 2>&1; then
  useradd --system --home-dir /var/lib/apilambda --create-home --shell /usr/sbin/nologin "${USUARIO}"
fi

echo "==> Aplicación en ${DESTINO}"
systemctl stop apilambda 2> /dev/null || true
rm -rf "${DESTINO}.nuevo"
cp -r "${ORIGEN}/app" "${DESTINO}.nuevo"
rm -rf "${DESTINO}"
mv "${DESTINO}.nuevo" "${DESTINO}"
chown -R root:"${USUARIO}" "${DESTINO}"
find "${DESTINO}" -type d -exec chmod 755 {} +
find "${DESTINO}" -type f -exec chmod 644 {} +
chmod 755 "${DESTINO}/ApiLambda.Api"

echo "==> Configuración en ${CONFIG}"
mkdir -p "${CONFIG}"
if [[ ! -f "${CONFIG}/apilambda.env" ]]; then
  cp "${ORIGEN}/config/apilambda.env" "${CONFIG}/apilambda.env"
  if [[ "${CON_NGINX}" -eq 0 ]]; then
    sed -i 's|^ASPNETCORE_URLS=.*|ASPNETCORE_URLS=http://0.0.0.0:5000|' "${CONFIG}/apilambda.env"
  fi
  echo "    creado ${CONFIG}/apilambda.env"
else
  echo "    se conserva ${CONFIG}/apilambda.env existente"
fi
chown root:"${USUARIO}" "${CONFIG}/apilambda.env"
chmod 640 "${CONFIG}/apilambda.env"

echo "==> Servicio systemd"
cp "${ORIGEN}/config/apilambda.service" /etc/systemd/system/apilambda.service
systemctl daemon-reload
systemctl enable apilambda > /dev/null
systemctl start apilambda

if [[ "${CON_NGINX}" -eq 1 ]]; then
  echo "==> nginx"
  cp "${ORIGEN}/config/nginx-apilambda.conf" /etc/nginx/sites-available/apilambda
  ln -sf /etc/nginx/sites-available/apilambda /etc/nginx/sites-enabled/apilambda
  rm -f /etc/nginx/sites-enabled/default
  nginx -t
  systemctl enable nginx > /dev/null
  systemctl reload nginx || systemctl restart nginx
fi

echo "==> Comprobación"
URL_LOCAL="http://127.0.0.1:5000"
for _ in $(seq 1 30); do
  if curl -fs "${URL_LOCAL}/health/live" > /dev/null; then break; fi
  sleep 1
done
if ! curl -fs "${URL_LOCAL}/health/live" | grep -q '^Healthy$'; then
  echo "La API no respondió. Revisar: journalctl -u apilambda -n 100 --no-pager" >&2
  exit 1
fi
echo "    $(curl -fs "${URL_LOCAL}/api/sistema/estado")"
if [[ "${CON_NGINX}" -eq 1 ]]; then
  curl -fs http://127.0.0.1/health/live | grep -q '^Healthy$' && echo "    nginx (puerto 80): OK"
fi

echo "==> Instalación correcta"
echo "    Logs:      journalctl -u apilambda -f"
echo "    Reiniciar: sudo systemctl restart apilambda"
echo "    Config:    sudo nano ${CONFIG}/apilambda.env"

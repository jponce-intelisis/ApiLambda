#!/usr/bin/env bash
# Prueba cruzada del cifrado de credenciales (ADR-022 y ADR-023, docs/CIFRADO_CREDENCIALES.md): comprueba que
# las claves fijas de PostgreSQL (01_credenciales.sql instalado en la base), C# (ClaveCredenciales.Valor) y PHP
# (CLAVE_CREDENCIALES) son la misma y que los tres usan el mismo formato OpenPGP.
#
#   1. PostgreSQL cifra los casos de scripts/prueba-cruzada/casos.sql y descifra sus propios mensajes.
#   2. C# (DescifradorCredencialesOpenPgp) y PHP (descifrarCredenciales de ApiLambda PHP) descifran
#      independientemente los MISMOS mensajes de PostgreSQL; cada uno cifra los casos a su vez.
#   3. PostgreSQL (fn_decrypt_credentials) descifra los mensajes de C# y PHP.
#
# Uso (Linux o Git Bash en Windows), contra una base con seguridad/01_credenciales.sql instalado; la conexión
# se toma de las variables estándar de libpq (PGHOST, PGDATABASE, PGUSER...):
#
#   PHPAPI_DIR=/ruta/phpApi ./scripts/probar-cifrado-cruzado.sh
#
# PHPAPI_DIR es el repositorio de ApiLambda PHP con `composer install` hecho. El usuario de PostgreSQL necesita
# EXECUTE sobre fn_encrypt_credentials y fn_decrypt_credentials. No muestra la clave.
set -euo pipefail

cd "$(dirname "$0")/.."

: "${PHPAPI_DIR:?Indique PHPAPI_DIR (repositorio de ApiLambda PHP).}"
export PHPAPI_DIR
export PGCLIENTENCODING=UTF8

TEMPORAL="$(mktemp -d)"
trap 'rm -rf "${TEMPORAL}"' EXIT
# psql recibe la ruta de salida en una variable: con barras normales funciona también en Windows.
SALIDA_PG="$(cd "${TEMPORAL}" && pwd -W 2>/dev/null || pwd)/postgresql.json"

echo "==> 1. PostgreSQL cifra"
psql -X -q -v ON_ERROR_STOP=1 -v salida="${SALIDA_PG}" -f scripts/prueba-cruzada/cifrar-postgresql.sql

echo "==> 2. C# y PHP descifran los mismos mensajes de PostgreSQL"
dotnet run --file scripts/prueba-cruzada/prueba-csharp.cs -- "${SALIDA_PG}" "${TEMPORAL}/csharp.tsv"
php scripts/prueba-cruzada/prueba-php.php "${SALIDA_PG}" "${TEMPORAL}/php.tsv"

echo "==> 3. PostgreSQL descifra los mensajes de C# y PHP"
cat "${TEMPORAL}/csharp.tsv" "${TEMPORAL}/php.tsv" \
  | psql -X -q -v ON_ERROR_STOP=1 -f scripts/prueba-cruzada/descifrar-postgresql.sql

echo "==> Prueba cruzada correcta"

<#
.SYNOPSIS
    Compila ApiLambda para Linux (self-contained) y genera el paquete de despliegue.
.DESCRIPTION
    Resultado: deployLinux\apilambda-linux-<arq>.tar.gz con la aplicación (app\), la configuración
    (config\) y el instalador (instalar.sh). Se ejecuta en Windows desde cualquier carpeta.
.EXAMPLE
    .\deployLinux\publicar.ps1                      # t2.micro / t3.micro (x64)
.EXAMPLE
    .\deployLinux\publicar.ps1 -Arquitectura arm64  # t4g.micro (Graviton)
#>
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Arquitectura = 'x64'
)

$ErrorActionPreference = 'Stop'

$carpetaDeploy = $PSScriptRoot
$raiz = Split-Path $carpetaDeploy -Parent
$rid = "linux-$Arquitectura"
$nombre = "apilambda-$rid"
$staging = Join-Path $carpetaDeploy "paquete\$nombre"
$archivo = Join-Path $carpetaDeploy "$nombre.tar.gz"

Write-Host "==> Publicando ApiLambda.Api para $rid (self-contained, Release)"
if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }

dotnet publish (Join-Path $raiz 'ApiLambda.Api\ApiLambda.Api.csproj') `
    -c Release -r $rid --self-contained true `
    -p:ServerGarbageCollection=false -p:ConcurrentGarbageCollection=false `
    -p:DebugType=none -p:GenerateDocumentationFile=false `
    -o (Join-Path $staging 'app')
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falló ($LASTEXITCODE)" }

# appsettings.Development.json no se usa en el servidor (ASPNETCORE_ENVIRONMENT=Production).
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $staging 'app\appsettings.Development.json')

Copy-Item -Recurse (Join-Path $carpetaDeploy 'config') (Join-Path $staging 'config')
Copy-Item (Join-Path $carpetaDeploy 'instalar.sh') $staging

Write-Host "==> Empaquetando $archivo"
if (Test-Path $archivo) { Remove-Item -Force $archivo }
tar -czf $archivo -C (Join-Path $carpetaDeploy 'paquete') $nombre
if ($LASTEXITCODE -ne 0) { throw "tar falló ($LASTEXITCODE)" }

$tamano = [math]::Round((Get-Item $archivo).Length / 1MB, 1)
Write-Host "==> Listo: $archivo ($tamano MB)"
Write-Host "    Subir:     scp -i tu-llave.pem `"$archivo`" ubuntu@IP-EC2:~"
Write-Host "    Instalar:  ssh -i tu-llave.pem ubuntu@IP-EC2 `"tar -xzf $nombre.tar.gz && sudo bash $nombre/instalar.sh`""

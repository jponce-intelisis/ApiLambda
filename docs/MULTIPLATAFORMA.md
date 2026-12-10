# Ejecución en Windows y Linux

ApiLambda usa la misma solución, el mismo target framework (`net10.0`) y los mismos comandos en ambos sistemas.

## Verificado

| Sistema | SDK | restore/build/test | Prueba HTTP real | Fecha |
|---|---|---|---|---|
| Windows 10 Enterprise 19045 (x64) | 10.0.402 | 14/14 pruebas, 0 advertencias | Sí (Development y Production) | 2026-10-13 |
| Ubuntu 24.04.1 en WSL2, kernel 6.6 (x64), repo copiado a ext4 | 10.0.402 | 14/14 pruebas, 0 advertencias | Sí (Production, `scripts/verificar.sh`) | 2026-10-13 |
| GitHub Actions `ubuntu-latest` / `windows-latest` | según `global.json` | Pendiente: requiere push | Pendiente | — |

## Windows

Requisito: [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0).

IDE: Visual Studio 2026 (18.x) o VS Code con C# Dev Kit. Visual Studio 2022 (17.x) muestra los proyectos como «Descargado» con el error `MSB4236: El SDK "Microsoft.NET.Sdk" especificado no se pudo encontrar`, porque el SDK 10 exige MSBuild 18. No es un problema del proyecto: los comandos `dotnet` funcionan.

```powershell
dotnet restore
dotnet build
dotnet test
dotnet run --project ApiLambda.Api
```

- Perfil por defecto `http`: `http://localhost:5099`. Para HTTPS local: `dotnet dev-certs https --trust` y `dotnet run --project ApiLambda.Api --launch-profile https`.
- Variables de entorno en PowerShell: `$env:ASPNETCORE_ENVIRONMENT = "Production"`.
- Script completo (Git Bash): `./scripts/verificar.sh`.

## Linux

Instalación del SDK (una de las opciones):

```bash
# Paquete de la distribución (Ubuntu 24.04+, requiere sudo)
sudo apt-get update && sudo apt-get install -y dotnet-sdk-10.0

# O sin sudo, en el directorio del usuario (script oficial de Microsoft)
curl -sSL https://dot.net/v1/dotnet-install.sh -o dotnet-install.sh
bash dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet"
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
```

Ejecución:

```bash
dotnet restore
dotnet build
dotnet test
dotnet run --project ApiLambda.Api
./scripts/verificar.sh
```

- `dotnet dev-certs https --trust` no confía el certificado automáticamente en todas las distribuciones; en Linux se recomienda HTTP en desarrollo o TLS en el proxy inverso.
- Variables: `export ASPNETCORE_ENVIRONMENT=Production`.

## Diferencias revisadas

| Tema | Situación en ApiLambda |
|---|---|
| Mayúsculas/minúsculas en rutas | Nombres de carpetas y `ProjectReference` coinciden exactamente con el disco; verificado en ext4 (sensible a mayúsculas). |
| Separadores de directorio | Sin rutas en la lógica. MSBuild normaliza `..\` en `.csproj`. Usar `Path.Combine` si en el futuro se manejan rutas. |
| Permisos de archivos | `scripts/*.sh` necesitan bit ejecutable: versionarlos con `git add --chmod=+x scripts/*.sh`. Alternativa: `bash scripts/verificar.sh`. |
| Certificados | Sin redirección HTTPS en la app ([ADR-007](DECISIONES_ARQUITECTONICAS.md#adr-007--sin-redirección-https-dentro-de-la-aplicación)); TLS en proxy o Kestrel por configuración. |
| Codificación de texto | `.editorconfig` y `.gitattributes` (`eol=lf`, UTF-8). JSON siempre UTF-8. |
| Variables de entorno | Jerarquía con `__` (doble guion bajo), válida en ambos sistemas; en Linux son sensibles a mayúsculas. |
| Rutas relativas | El content root es el directorio del proyecto con `dotnet run` y el directorio de publicación en despliegue; no se usan rutas absolutas. |
| Puertos | `launchSettings.json` solo en desarrollo; en despliegue usar `ASPNETCORE_URLS` o `ASPNETCORE_HTTP_PORTS`. En Linux, puertos < 1024 requieren privilegios: usar ≥ 1024 detrás de un proxy. |
| Dependencias de Windows | Ninguna: sin IIS, Registry, COM ni PowerShell en el código. |

## Despliegue en Ubuntu / AWS EC2 (implementado)

Paquete self-contained con systemd + nginx en [`deployLinux/`](../deployLinux/README.md): `.\deployLinux\publicar.ps1` genera `apilambda-linux-x64.tar.gz` (o `-Arquitectura arm64`) y `instalar.sh` lo instala en el servidor. Binario linux-x64 probado en Ubuntu (WSL2) el 2026-12-09: `/health/live`, `/health/ready`, `/api/sistema/estado` y rechazo 400 de credenciales en texto plano; `instalar.sh` solo verificado en sintaxis (`bash -n`), pendiente de ejecutarse en una EC2 real.

## Opciones de despliegue (no implementadas todavía)

Publicación portable (framework-dependent):

```bash
dotnet publish ApiLambda.Api -c Release -o ./publicacion
```

**systemd (Linux)** — `/etc/systemd/system/apilambda.service`:

```ini
[Unit]
Description=ApiLambda
After=network.target

[Service]
WorkingDirectory=/opt/apilambda
ExecStart=/usr/bin/dotnet /opt/apilambda/ApiLambda.Api.dll
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5000
Restart=on-failure
RestartSec=5
User=apilambda
KillSignal=SIGTERM

[Install]
WantedBy=multi-user.target
```

Para integración nativa con systemd (notificación de arranque) se puede añadir `Microsoft.Extensions.Hosting.Systemd` y `UseSystemd()`.

**Windows Service** — requiere `Microsoft.Extensions.Hosting.WindowsServices` y `UseWindowsService()`; recuperación con `sc.exe failure` (ver [RESILIENCIA.md](RESILIENCIA.md)).

**IIS** — ASP.NET Core Hosting Bundle 10 + `web.config` generado por `dotnet publish`; modelo in-process.

**Docker** — imagen base `mcr.microsoft.com/dotnet/aspnet:10.0`, o publicación como contenedor sin Dockerfile: `dotnet publish ApiLambda.Api -c Release /t:PublishContainer`. Escuchar en `ASPNETCORE_HTTP_PORTS=8080`.

Detrás de un proxy inverso (nginx, IIS ARR, Traefik) añadir `UseForwardedHeaders` antes de exponer la API.

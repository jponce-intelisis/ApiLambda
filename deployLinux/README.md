# Despliegue de ApiLambda en Ubuntu (AWS EC2 micro)

Publicación **self-contained** para Linux: el servidor no necesita tener instalado .NET. La API corre como servicio `systemd` detrás de `nginx` (puerto 80).

## Contenido

| Archivo | Uso |
|---|---|
| `publicar.ps1` / `publicar.sh` | Compilan en tu PC y generan `apilambda-linux-<arq>.tar.gz`. |
| `instalar.sh` | Se ejecuta **en el servidor**: dependencias, swap, usuario, servicio, nginx y prueba de salud. Idempotente (sirve para actualizar). |
| `config/apilambda.service` | Unidad de systemd (`/etc/systemd/system/apilambda.service`). |
| `config/apilambda.env` | Variables de entorno (`/etc/apilambda/apilambda.env`). |
| `config/nginx-apilambda.conf` | Proxy inverso (cuerpos de hasta 150 MB, timeouts de 180 s). |
| `apilambda-linux-x64.tar.gz` | Paquete generado (no se versiona). |

## 1. Elegir la arquitectura

| Instancia | CPU | Paquete |
|---|---|---|
| `t2.micro`, `t3.micro` | x86_64 | `.\deployLinux\publicar.ps1` (x64, por defecto) |
| `t4g.micro` (Graviton) | ARM64 | `.\deployLinux\publicar.ps1 -Arquitectura arm64` |

El instalador se detiene si la arquitectura del paquete no coincide con la del servidor.

## 2. Generar el paquete (en Windows)

```powershell
.\deployLinux\publicar.ps1
```

Genera `deployLinux\apilambda-linux-x64.tar.gz` (~50 MB) con la versión actual del código.

## 3. Preparar la instancia EC2

- AMI: **Ubuntu Server 24.04 LTS** (también funciona 22.04).
- Security Group, reglas de entrada:
  - SSH (22) solo desde tu IP.
  - HTTP (80) desde los orígenes que consumirán la API (idealmente solo las IP de tus servidores SQL Server / PostgreSQL, no `0.0.0.0/0`).
  - HTTPS (443) si después configuras certificado.
- Disco: 8 GB es suficiente.

## 4. Subir e instalar

```powershell
scp -i tu-llave.pem .\deployLinux\apilambda-linux-x64.tar.gz ubuntu@IP-EC2:~
ssh -i tu-llave.pem ubuntu@IP-EC2
```

En el servidor:

```bash
tar -xzf apilambda-linux-x64.tar.gz
sudo bash apilambda-linux-x64/instalar.sh
```

Opción sin nginx (Kestrel directo en el puerto 5000; abrir 5000 en el Security Group):

```bash
sudo bash apilambda-linux-x64/instalar.sh --sin-nginx
```

El instalador:

1. Instala dependencias nativas de .NET (ICU, OpenSSL, zlib) y nginx.
2. Crea **1 GB de swap** si no existe (las micro tienen 1 GB de RAM).
3. Crea el usuario de servicio `apilambda` (sin shell).
4. Copia la aplicación a `/opt/apilambda`.
5. Crea `/etc/apilambda/apilambda.env` solo si no existe (las actualizaciones lo conservan).
6. Registra y arranca `apilambda.service`, configura nginx y verifica `/health/live`.

## 5. Verificar

```bash
curl http://localhost/health/live          # Healthy
curl http://localhost/api/sistema/estado   # {"nombre":"ApiLambda","version":"...","estatus":"online",...}
```

Desde fuera: `http://IP-EC2/api/sistema/estado`.

## Operación

```bash
sudo systemctl status apilambda
journalctl -u apilambda -f                 # logs en JSON
sudo systemctl restart apilambda
sudo nano /etc/apilambda/apilambda.env     # configuración; reiniciar después
```

**Actualizar a una versión nueva:** volver a ejecutar `publicar.ps1`, subir el `.tar.gz`, y en el servidor:

```bash
rm -rf apilambda-linux-x64 && tar -xzf apilambda-linux-x64.tar.gz
sudo bash apilambda-linux-x64/instalar.sh
```

## Ajustes para instancia micro

- GC de estación de trabajo y no concurrente (ya aplicado en la publicación y en `apilambda.env`). Consumo medido en reposo: ~85 MB de RAM.
- El Endpoint `/api/linkedin/campanas/crear` acepta cuerpos de hasta 150 MB. Con 1 GB de RAM, varias solicitudes grandes simultáneas pueden agotar la memoria: en `apilambda.env` están comentados `Resiliencia__LimiteConcurrencia=20` y `DOTNET_GCHeapHardLimit` para activarlos si hace falta.

## HTTPS (opcional, requiere dominio apuntando a la IP elástica)

```bash
sudo apt install -y certbot python3-certbot-nginx
sudo certbot --nginx -d api.tu-dominio.com
```

Asigna una **Elastic IP** a la instancia para que la dirección no cambie al reiniciarla.

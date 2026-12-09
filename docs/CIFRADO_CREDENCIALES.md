# Cifrado de credenciales (ADR-022 y ADR-023)

> **Nombre actual (2026-12-08):** la función de cifrado se llama `dbo.EncriptaCredenciales(jsonb)` y está en `sql/postgresql/seguridad/29 EncriptaCredenciales.sql` (antes `fn_encrypt_credentials` en `01_credenciales.sql`). `fn_decrypt_credentials` quedó comentada como `dbo.DesencriptaCredenciales`. Las 14 funciones de integración llaman a `dbo.EncriptaCredenciales`. Lo que sigue describe el formato y la clave, que no cambiaron; donde dice `fn_encrypt_credentials` o `01_credenciales.sql`, léase el nombre actual. La versión actual no fija `search_path` (ver `docs/MIGRACION_7000_DES_BITACORA.md`).

Las 14 funciones de integración de `sql/postgresql/` ya no envían en texto plano las credenciales de Twilio, Meta, LinkedIn, Mailchimp, Gmail, Outlook y SMTP. Las cifran en PostgreSQL con `pgp_sym_encrypt` (pgcrypto, AES-256) y las mandan en el campo `credentials` como Base64. La API .NET (producción) y la versión PHP (pruebas) las descifran antes de llamar al caso de uso. El resto de la carga (`data`, adjuntos, nombres de campos) no cambia.

```text
PostgreSQL                                  ApiLambda (.NET o PHP)
crmtwilioenviarsms(...)                     CredencialesCifradasMiddleware / aplicarCredencialesCifradas()
  fn_encrypt_credentials({accountSid,         descifra "credentials" con la misma clave
                          authToken})  ──►    {accountSid, authToken} vuelven al cuerpo
  POST {"credentials": "ww0E...", ...}        el Endpoint y el caso de uso no cambian
```

## Formato

Lo produce `fn_encrypt_credentials(jsonb)` en `sql/postgresql/seguridad/01_credenciales.sql`:

| Elemento | Valor |
|---|---|
| Contenido | El objeto JSON de credenciales (`jsonb::text`) en UTF-8 |
| Mensaje | OpenPGP (RFC 4880) de `pgp_sym_encrypt`: no es un bloque AES «crudo» |
| Paquete de sesión | SKESK v4 sin clave de sesión cifrada; S2K iterado y con sal (tipo 3), SHA-1; pgcrypto elige de 65 536 a 253 952 bytes |
| Datos | Paquete 18 versión 1 (protección de integridad, MDC SHA-1), AES-256 en el modo CFB de OpenPGP |
| Literal | Texto (`t`), sin compresión |
| Transporte | Base64 sin saltos de línea en el campo `credentials` |

Las dos APIs aceptan **solo** ese formato (también un literal binario o comprimido, por compatibilidad). Rechazan otro algoritmo, mensajes sin MDC, S2K distinto o con más de 8 388 608 iteraciones, paquetes truncados, bytes extra, Base64 de más de 64 KiB y contenido descifrado de más de 32 KiB.

Campos que viajan cifrados, por Endpoint (los mismos en PostgreSQL, .NET y PHP):

| Endpoint | Campos en `credentials` |
|---|---|
| `/api/correo/enviar` | `usuario`, `contrasena` |
| `/api/correo/outlook/enviar` | `tenantId`, `clientId`, `clientSecret` |
| `/api/correo/gmail/enviar` | `cuentaServicio`, `usuario` |
| `/api/meta/anuncios/*` (4) | `accessToken` |
| `/api/mailchimp/campanas/enviar` | `apiKey` |
| `/api/twilio/*` (3) | `accountSid`, `authToken` |
| `/api/linkedin/campanas/*` (3) | `clientId`, `clientSecret`, `refreshToken` |

## Respuestas de la API

No existe modo en texto plano: ni configuración ni cabecera que lo permita.

| Caso | Respuesta |
|---|---|
| Credenciales en texto plano (aunque también venga `credentials`) | 400 `errors.credentials`: «Las credenciales (…) deben enviarse cifradas en el campo credentials, no en texto plano.» |
| Falta `credentials` | 400: «Falta el campo credentials con las credenciales cifradas (fn_encrypt_credentials).» |
| Base64 inválido, mensaje alterado o truncado, otro algoritmo, sin MDC, clave distinta, `credentials` repetido o que no es texto | 400 genérico: «Las credenciales cifradas no son válidas o no se pudieron descifrar con la clave configurada.» |
| El contenido descifrado no es un objeto JSON con solo los campos del Endpoint | 400: «Las credenciales descifradas no tienen el formato esperado.» |

El título de los 400 es «Las credenciales no son válidas.». La respuesta nunca incluye detalles criptográficos. El motivo técnico (`Base64Invalido`, `DemasiadoGrande`, `FormatoOpenPgpInvalido`, `AlgoritmoNoPermitido`, `SinProteccionIntegridad`, `ClaveIncorrecta`, `IntegridadFallida`, `ContenidoNoUtf8`, o el motivo de formato) solo va al log como advertencia, sin valores. Las funciones PostgreSQL devuelven ese 400 como `ok = -1` con el mensaje en `okref`, igual que cualquier otro error de validación.

## La clave compartida (ADR-023)

Una sola clave para PostgreSQL, .NET y PHP, **fija en el código** de los tres (ADR-023). Los ambientes están supervisados por administradores. Lo que exige QA es una capa de cifrado propia de las credenciales entre el servidor de PostgreSQL y el de la API, además de TLS, porque viajan por Internet. No hay claves por integración ni por solicitud. La clave no viaja en la carga y no se configura con variables de entorno, tablas ni secretos.

| Componente | Dónde está |
|---|---|
| PostgreSQL | La constante `v_clave` de `fn_encrypt_credentials` y de `fn_decrypt_credentials` en `sql/postgresql/seguridad/01_credenciales.sql` (dos copias en el mismo archivo: cambiar las dos). El instalador consolidado `sql/postgresql/seguridad/InstalacionAPIServices.sql` repite las dos funciones con la misma clave |
| API .NET | `ClaveCredenciales.Valor` en `ApiLambda.Infrastructure/Seguridad/ClaveCredenciales.cs` |
| PHP | `CLAVE_CREDENCIALES` en `nucleo/Credenciales.php` de ApiLambda PHP |

**Las tres copias deben ser idénticas.** Cada una tiene de 32 a 1024 caracteres ASCII imprimibles, sin espacios; las pruebas unitarias de .NET y PHP lo comprueban. El valor no se repite en esta documentación, en logs, en respuestas ni en mensajes de error. Las copias se comprueban así:

- Las pruebas unitarias de cada repositorio descifran, con su copia, vectores que generó PostgreSQL con la suya.
- `scripts/probar-cifrado-cruzado.sh` (abajo) comprueba las tres contra una base. Si una difiere, falla con `ClaveIncorrecta`.

Tener la clave en el código tiene estas consecuencias, aceptadas en ADR-023:

- La clave queda en el código y en el historial de git de ApiLambda y de ApiLambda PHP. Con acceso a cualquiera de los dos repositorios se pueden descifrar las credenciales capturadas en tránsito. El cifrado protege frente a terceros en la red, no frente a quien tiene el código.
- En PostgreSQL, el cuerpo de las funciones se ve en `pg_proc.prosrc` (o con `\sf`). Lo ve cualquier usuario que consulte el catálogo de la base, aunque no tenga `EXECUTE`. Por eso no se usa un esquema aparte: no la ocultaría.
- Cambiar la clave requiere un cambio de código y desplegar las tres partes.

### Cambiar la clave (manual)

Ni la base ni las APIs aceptan dos claves a la vez. Entre el cambio en PostgreSQL y el cambio en las APIs, las llamadas fallan con `ok = -1` («no se pudieron descifrar») sin contactar al servicio externo, y se pueden repetir.

1. Generar una clave **aleatoria**, no una contraseña: el S2K de OpenPGP es una derivación rápida y la seguridad depende de la entropía de la clave. Por ejemplo: `openssl rand -base64 48 | tr -d '\r\n'` (64 caracteres, 384 bits).
2. Reemplazar el valor en los archivos de la tabla de arriba (en cada SQL, en las dos funciones).
3. Reinstalar `01_credenciales.sql` en una base de prueba y regenerar los vectores con `scripts/vectores-cifrado.sql`. Copiar la salida a `ApiLambda.Tests/Unit/Seguridad/vectores-postgresql.json` y a `pruebas/vectores-postgresql.json` de ApiLambda PHP, y comprobar que `dotnet test` y `php pruebas/ejecutar.php` pasan.
4. En una ventana sin tráfico, desplegar la API .NET y la versión PHP y reinstalar `01_credenciales.sql` en cada base, una operación tras otra.
5. Ejecutar `scripts/probar-cifrado-cruzado.sh` contra cada base.

## Instalación en PostgreSQL

1. `sql/postgresql/seguridad/00_pgcrypto.sql` (`CREATE EXTENSION IF NOT EXISTS pgcrypto;`).
2. `sql/postgresql/seguridad/01_credenciales.sql` (`fn_encrypt_credentials`, `fn_decrypt_credentials`). Si la base tiene una versión anterior del script, la reinstalación elimina el esquema `apilambda_seguridad` con su tabla y sus funciones (sin `CASCADE`: si el esquema tuviera otros objetos, el script se detiene).
3. Instalar o reinstalar las funciones de integración (`*motivo.sql` primero).
4. Permisos (ADR-024): cada script termina con `GRANT EXECUTE ... TO PUBLIC`, así que todas las funciones son accesibles para cualquier usuario, también al reinstalar sobre una versión que las había revocado. Ninguna es `SECURITY DEFINER`: se ejecutan con los permisos de quien llama, que necesita además `SELECT` sobre `Version2` (las funciones de pgcrypto y de `http` tienen `EXECUTE` para `PUBLIC` por omisión).

Disponibilidad de pgcrypto (comprobada el 2026-12-03): PostgreSQL 18.6 local con pgcrypto 1.4; Aurora PostgreSQL 18 (18.3, 18.4, 18.6) incluye pgcrypto 1.3 según la documentación de AWS. Las opciones usadas (`cipher-algo`, `compress-algo`, `s2k-mode`, `s2k-digest-algo`, `disable-mdc`, `expect-*`) existen en ambas versiones. Antes de instalar:

```sql
SELECT name, default_version, installed_version FROM pg_available_extensions WHERE name IN ('pgcrypto', 'http');
```

**Riesgo previo, no relacionado con el cifrado:** la documentación de AWS no lista la extensión `http` (pgsql-http) para Aurora PostgreSQL 18, y las 14 funciones la usan para llamar a la API. Confirmarlo en el clúster antes de instalar las funciones en Aurora.

## Implementación

- **PostgreSQL:** `fn_encrypt_credentials` valida que reciba un objeto; si no, lanza una excepción y la función de integración no llama a la API. Ambas funciones fijan su `search_path` al esquema de pgcrypto. `fn_decrypt_credentials` comprueba la estructura del mensaje antes de `pgp_sym_decrypt_bytea` porque las opciones `expect-*` de pgcrypto solo emiten un `NOTICE`.
- **.NET:** `DescifradorCredencialesOpenPgp` (Infrastructure, BouncyCastle.Cryptography 2.7.0, MIT) implementa `IDescifradorCredenciales` (Application). `CredencialesCifradasMiddleware` (Api) actúa solo en los Endpoints marcados con `.RequiereCredencialesCifradas(...)`: lee el cuerpo en streaming (las cargas de LinkedIn de hasta 150 MB no se copian en memoria), descifra y vuelve a escribir el inicio del cuerpo con los campos descifrados antes del model binding. Los contratos, Endpoints y handlers no cambian. No se usan `Aes`/`AesGcm`: el mensaje es OpenPGP y el AES lo aplica la biblioteca.
- **PHP:** `nucleo/Credenciales.php` con singpolyma/openpgp-php 0.7.0 (Unlicense) y phpseclib 3.0.59 (MIT), instaladas con Composer (`composer.lock`). La biblioteca no comprueba los bytes de comprobación rápida, la cabecera del MDC ni las longitudes de los paquetes, y acepta mensajes sin MDC o con cualquier algoritmo; por eso el marco de paquetes y esas comprobaciones se hacen en `nucleo/Credenciales.php`, y el AES-256 y el S2K los aplica la biblioteca (`OpenPGP_Crypt_Symmetric::getCipher(9)`, `OpenPGP_S2K::make_key`). Las rutas declaran sus campos con `registrarRuta(..., credenciales: [...])`.

## Pruebas

- **.NET** (`dotnet test`): `DescifradorCredencialesOpenPgpTests` con los vectores reales de PostgreSQL (`ApiLambda.Tests/Unit/Seguridad/vectores-postgresql.json`, generados con `scripts/vectores-cifrado.sql` y la clave fija), alteración de cada byte, truncados, otros algoritmos, sin MDC, clave incorrecta, S2K excesivo; `EscanerCuerpoJsonTests`; `CredencialesCifradasTests` (HTTP, logs sin secretos).
- **PHP** (`php pruebas/ejecutar.php`): los mismos vectores y casos, más las pruebas HTTP con `php -S`.
- **Prueba cruzada real** (contra una base de prueba con `01_credenciales.sql` instalado): PostgreSQL cifra; C# y PHP descifran de forma independiente los mismos mensajes; C# y PHP cifran y PostgreSQL descifra.

  ```bash
  PGHOST=... PGDATABASE=... PGUSER=... PHPAPI_DIR=/ruta/phpApi ./scripts/probar-cifrado-cruzado.sh
  ```

- **Extremo a extremo** (solo en una base de prueba con `Version2.ApiServiciosUrl` apuntando a una API local): `psql -f scripts/prueba-cruzada/funciones.sql` llama a las 14 funciones con datos inválidos a propósito; la API responde 400 de validación sin contactar servicios externos y la prueba comprueba que ninguna respuesta es un rechazo de credenciales.

## Limitaciones conocidas

- SHA-1 en el S2K y en el MDC lo impone el formato de `pgp_sym_encrypt` (RFC 4880); con una clave aleatoria de 256 bits o más no es el punto débil.
- Una clave a la vez: el cambio de clave tiene una ventana de errores (arriba).
- La clave está fija en el código (ADR-023): ver las consecuencias en «La clave compartida».
- PHP: si el JSON trae la propiedad `credentials` repetida con el mismo nombre exacto, `json_decode` conserva la última (las variantes con otras mayúsculas sí se rechazan). .NET rechaza ambas.
- `fn_decrypt_credentials` es accesible para cualquier usuario de la base (ADR-024): cualquiera con acceso a la base puede descifrar un mensaje de credenciales.

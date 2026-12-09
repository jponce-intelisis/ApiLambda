# Bitácora: migración de las funciones de ApiLambda a 7000_DES (`SQL Postgre`)

Seguimiento de lo pendiente: [MIGRACION_7000_DES_SEGUIMIENTO.md](MIGRACION_7000_DES_SEGUIMIENTO.md). Respaldos: `sql/postgresql/backupMigrate/` (misma ruta relativa que en `SQL Postgre`).

## 2026-12-08 — Etapa 1: funciones de envío de correo

**Alcance:** `dbo.sendsmtp`, `dbo.crmgmailcorreoenvia` y `dbo.crmoutlookcorreoenvia`. Las demás quedan en el archivo de seguimiento para migrarlas de a poco. `fn_encrypt_credentials` / `fn_decrypt_credentials` las migra el usuario manualmente.

**Estado:** cambios preparados y probados en una base temporal. **No aplicados en `SQL Postgre`**: los archivos están en un workspace de TFVC (`$/7000_DES/SQL Postgre`) y son de solo lectura hasta hacer checkout. La primera escritura falló con «Permission denied» y no modificó nada (hash sin cambios). El usuario decidió modificar los `.sql` de 7000_DES personalmente, sin que se haga `tf checkout`. Las versiones listas para copiar están en `sql/postgresql/migracion7000/` (misma ruta relativa que en `SQL Postgre`; desde la entrada «Parámetros con los nombres originales», con los nombres `par...`).

### Respaldos

| Archivo | Líneas | SHA-256 del original |
|---|---|---|
| `Tablas/52 eLearning/53 SendSMTP.sql` | 116 | `0c900ed56d42c39c3672da4172649bd322b4647b7505417caee5cbc077c594e5` |
| `SPOtros/05 SendPushApp/18 CRMGmailCorreoEnvia.sql` | 48 | `de553023296dcaa36b5049678606985b62ae400d57f02ac41447f0544fff8842` |
| `SPOtros/05 SendPushApp/19 CRMOutlookCorreoEnvia.sql` | 69 | `bfdc7001a8b5cadaf74bf63238dd63541f891ba3d3be1d160d5012a42a0367e8` |
| `SPOtros/05 SendPushApp/00_Restante_05 SendPushApp.sql` | 653 | `e8584c4a30e3ea37ad6ecb2898c90a9684e014f598820459a69685eff6e475b8` |

Copiados con `cp -p`. El hash de cada copia es igual al del original. Los cuatro son UTF-8 sin BOM con CRLF y terminan en `$body$;` + CRLF.

Para restaurar un archivo: copiar el respaldo sobre el original (con el archivo en checkout) o deshacer el cambio pendiente en TFVC.

### Cambios preparados

Hashes de la primera versión, con parámetros `p_...`; quedó reemplazada por la de la entrada «Parámetros con los nombres originales».

| Archivo | Cambio | Líneas | SHA-256 de la versión probada |
|---|---|---|---|
| `53 SendSMTP.sql` | Stub reemplazado por `dbo.sendsmtp`; nueva sección «Implementación»; 3 líneas de «Observaciones relevantes» actualizadas | 234 | `dc47314dc06217779bb789718d15c8ee5e590ab828d1a265b613587d7b747639` |
| `18 CRMGmailCorreoEnvia.sql` | Stub reemplazado por `dbo.crmgmailcorreoenvia`; sección «Implementación»; 3 líneas de «Advertencias» actualizadas | 161 | `2404269555a5a562bd28149d576664bfea498cf57119f017c089f75204d6be27` |
| `19 CRMOutlookCorreoEnvia.sql` | Stub reemplazado por `dbo.crmoutlookcorreoenvia` (antes `outlook360sendmail` en ApiLambda); sección «Implementación»; 3 líneas de «Advertencias» actualizadas | 163 | `730c2bdd4167a6dd8c4a60d099272645c8a9548c50c5c4770a526fd282712709` |
| `00_Restante_05 SendPushApp.sql` | Stubs de `dbo.crmgmailcorreoenvia` y `dbo.crmoutlookcorreoenvia` quitados; su cabecera queda con un comentario que apunta al archivo numerado | 602 | `926c5e42c52e7ccba5caf8f23ea7f031019d219bb89e512b7e8d1de5790fcd88` |

**Lo que se conserva:**
- La cabecera de migración y los bloques comentados de SQL Server (`ALTER AUTHORIZATION`, `CREATE FUNCTION ... AS EXTERNAL NAME`).
- UTF-8 sin BOM, CRLF y el delimitador `$body$` del repositorio.
- El orden de los parámetros. Los SP llaman por posición; ninguno usa notación con nombre.

**Diferencias con la copia de `sql/postgresql/correo/` de ApiLambda:**
- Nombre `dbo.<función>`, con `dbo.version2` y `dbo.fn_encrypt_credentials` calificados.
- Sin `DROP FUNCTION` de la firma anterior con `p_url` ni `GRANT`.
- Los parámetros conservaban los nombres `p_...` de ApiLambda; los stubs usaban `par...`. Reemplazado: desde la entrada siguiente, todas las funciones usan los nombres originales.
- Gmail: los parámetros son `text`; el stub usaba `varchar(200)` y `varchar(500)` en el usuario, el origen y el destino.
- **`sendsmtp`: un adjunto sin contenido se ignora.** Todos los SP pasan `''` y `'\x'::bytea` en las posiciones sin adjunto. La versión de ApiLambda enviaba esos pares y la API respondía «El adjunto 1 no tiene nombre de archivo», así que habría fallado en todos los envíos. Ahora un adjunto con contenido y sin nombre se sigue enviando, y la API informa que falta el nombre. La copia de ApiLambda (`sql/postgresql/correo/sendsmtp.sql`) tiene el mismo problema y está pendiente de corregir.
- **Gmail y Outlook: en éxito `ok = '0'`, no `''`.** `spCampanaEnviaCorreo`, `spAutDosPasosEnviarCorreo` y `spAutGstContEnviarCorreo` hacen `SELECT ok, okref INTO <variable integer>`. En SQL Server `''` se convertía en 0; en PostgreSQL falla con «la sintaxis de entrada no es válida para tipo integer» (comprobado), después de que el correo ya se envió. Los SP consideran éxito `ok = 0 AND RTRIM(okref) = ''`, igual que con `sendsmtp`. Consecuencia: `spPerfilCorreoValidar` y `spPerfilCorreoCRMValidar`, que hacen `NULLIF(NULLIF(ok, ''), ' ')`, devuelven 0 en lugar de NULL cuando Gmail u Outlook envían bien, igual que ya pasaba con SMTP.

### Hallazgos

- **El stub de Gmail en `00_Restante` creaba una segunda sobrecarga.** Sus parámetros son `varchar`, así que `CREATE OR REPLACE` no falla ni reemplaza nada: crea otra función. Probado: con las dos instaladas, una llamada con variables `varchar(200)` ejecutó el stub y lanzó «Función CLR no implementada». Por eso se quitó el stub de `00_Restante`. En una base donde ya se hubieran ejecutado los stubs, hay que borrar esa firma: `DROP FUNCTION dbo.crmgmailcorreoenvia(text, varchar, varchar, varchar, text, text, text, bytea, text, bytea, text, bytea, text, bytea, text, bytea)`.
- **El stub de Outlook en `00_Restante`** (no estaba en el análisis inicial) tiene los mismos tipos que la implementación y otros nombres de parámetro. Ejecutarlo después de la implementación falla con «no se puede cambiar el nombre del parámetro de entrada "p_tenant_id"» (comprobado con el `00_Restante` original). También se quitó.
- **Search_path y pgcrypto.** `fn_encrypt_credentials` de `01_credenciales.sql`, en su versión actual, no fija el search_path y llama a `pgp_sym_encrypt` sin calificar. Con pgcrypto en `dbo` y una sesión con el search_path por omisión (`"$user", public`), las tres funciones fallan con «no existe la función pgp_sym_encrypt». Con pgcrypto en `public` funcionan. Hay que tenerlo en cuenta al migrar `01_credenciales.sql`.
- **`varfiles`.** `spGobEnviaCorreo`, `spGobEnviaCorreoTarea` y `spEnviarEmailAutomaticos` pasan rutas de archivo en `parfiles`. `sendsmtp` responde `ok = -1` («No se admiten rutas de archivo como adjuntos...», ADR-011) si vienen informadas. Esos SP deben enviar el contenido en `attach_file`.
- `dbo.version2.apiserviciosurl` ya existe en `36 Version2.sql` (`varchar(255)`); no hubo que cambiarlo.

### Pruebas (base temporal `apilambda_migra_tmp`, PostgreSQL 18.6 en Windows, pgsql-http)

**Preparación de la base:**
- Esquema `dbo`, extensión `http` en `public` y collation `dbo.ci`.
- Tabla `dbo.version2` creada con el `36 Version2.sql` real.
- `dbo.fn_encrypt_credentials` creada desde `sql/postgresql/seguridad/01_credenciales.sql` (versión actual del usuario).
- pgcrypto en `public`.

**Instalación:**
- Orden A, dos veces: `00_Restante` migrado, luego 53, 18 y 19. Sin errores.
- Orden B: 53, 18 y 19, luego `00_Restante` migrado. Sin errores.
- Al final había una sola función por nombre, con la implementación (no el stub), `VOLATILE` y `http.timeout_msec=35000`.

**Llamadas contra la API PHP local** (`php -S`), sin `dbo` en el search_path y con los argumentos exactos de los SP:

| Prueba | Resultado |
|---|---|
| `sendsmtp` como `spPerfilCorreoValidar` (20 argumentos, `''` y `'\x'`) | `-1`, «No se pudo conectar con el servidor de correo 'smtp.invalid'...». Llegó hasta SMTP: los adjuntos vacíos se ignoraron |
| `sendsmtp` con `varfiles` informado | `-1`, «No se admiten rutas de archivo como adjuntos...» |
| `sendsmtp` con contenido y sin nombre | `-1`, «El adjunto 1 no tiene nombre de archivo.» |
| `sendsmtp` con `587::varchar` y `NULL` en copia y adjuntos | `-1`, error de conexión SMTP (sin errores de validación) |
| `crmgmailcorreoenvia` como los SP | `-1`, «La cuenta de servicio no tiene un client_email válido...». La API descifró las credenciales |
| `crmoutlookcorreoenvia` como los SP | `-1`, «El tenant 'tenant-invalido' no es válido...». La API descifró las credenciales |

**Éxito**, contra un servidor falso que responde 200 y registra solo la ruta, las claves del JSON y el número de adjuntos:

| Patrón del SP | Resultado |
|---|---|
| `SELECT ok, okref INTO integer` con `sendsmtp`, Gmail y Outlook | `ok=0`; `ok = 0 AND RTRIM(okref) = ''` verdadero |
| `NULLIF(ok, '')::integer` (`spPerfilCorreoEnviar`) | 0 |
| `NULLIF(NULLIF(ok, ''), ' ')` (`spPerfilCorreoValidar`) | 0; okref NULL |
| JSON enviado | Las credenciales solo en el campo `credentials`. 0 adjuntos con el patrón `''`/`'\x'`, 1 con un adjunto real |

**Permisos:** un rol sin `SELECT` sobre `dbo.version2` recibe «permiso denegado a la tabla version2»; con `SELECT`, `ok=0`.

**Limpieza:** se borraron la base temporal y el rol de prueba, y se detuvieron los servidores (`php -S` y el servidor falso).

### Pendiente de esta etapa

- Aplicar en `SQL Postgre` las versiones de `sql/postgresql/migracion7000/` (lo hace el usuario; los hashes están en la entrada siguiente).
- Corregir el mismo problema de adjuntos vacíos en `sql/postgresql/correo/sendsmtp.sql` de ApiLambda.
- Migrar `01_credenciales.sql` a `dbo` (usuario).
- Probar contra un servidor SMTP y cuentas de Gmail y Outlook reales.

## 2026-12-08 — Parámetros con los nombres originales (las 14 funciones de ApiLambda)

**Pedido del usuario:** todas las funciones creadas deben usar los nombres de parámetro de sus funciones originales. El usuario modifica los `.sql` de 7000_DES personalmente; aquí solo se validó que las funciones sigan funcionando. No se ejecutó `tf checkout` ni se tocó 7000_DES.

### Cambios en `sql/postgresql/` (ApiLambda)

- Las 14 funciones de integración renombran sus parámetros, por posición, a los del stub de 7000_DES de la misma función: `parserver`, `parserviciocuentajson`, `partenantid`, `paraccesstoken`, `paraccountsid`, `parclientid`, etc. Las tres de LinkedIn conservan su nombre de función (`crearpublicidadcompleta`, `cambiarestadopublicidad`, `getcampaignstatus`); en 7000_DES se llaman `dbo.crmli...`.
- `crmtwilioenviarwhatsapptemplate` no tiene stub en 7000_DES. Se usaron los nombres de la función CLR original `CRMCLR.CRMTwilioEnviarWhatsappTemplate` (`accountSid, authToken, fromNumber, to, contentSid, variablesJson`) con la convención de los stubs de Twilio: `paraccountsid, parauthtoken, parfromnumber, parto, parcontentsid, parvariablesjson`.
- Sin cambios (no tienen función original): `crmmetamotivo`, `crmtwiliomotivo` y `linkedinmotivo` (`p_respuesta`), y `fn_encrypt_credentials` / `fn_decrypt_credentials` (`p_credentials`).
- El renombrado alcanza el cuerpo y los comentarios de cada archivo. Se realineó la columna de tipos de la lista de parámetros. No cambian los tipos, los `DEFAULT`, el orden ni la lógica.
- `sql/postgresql/ejemplos/ejemplos-funciones.sql`: la notación con nombre usa los nombres nuevos.
- Fin de línea de cada archivo conservado. Respaldo de `sql/postgresql/` previo al cambio en el scratchpad de la sesión (no versionado).
- `sql/postgresql/migracion7000/`: versiones `dbo` de las tres funciones de correo regeneradas con los nombres nuevos. UTF-8 sin BOM y CRLF.

| Archivo de `migracion7000/` | Líneas | SHA-256 |
|---|---|---|
| `Tablas/52 eLearning/53 SendSMTP.sql` | 234 | `b301e1da1735a980c5d5ac520dfb14c536bc200b32b791fb1d35d6245a7c8b76` |
| `SPOtros/05 SendPushApp/18 CRMGmailCorreoEnvia.sql` | 161 | `a58a4c4627a25ab269a5a9684ef1ee4c5570a9d7ac902dd7a80c8b377225b716` |
| `SPOtros/05 SendPushApp/19 CRMOutlookCorreoEnvia.sql` | 163 | `03f742eb9acc8c46f44ea2096b773ea224c1be99d0b1353b1263c9a5c2813845` |
| `SPOtros/05 SendPushApp/00_Restante_05 SendPushApp.sql` | 602 | `926c5e42c52e7ccba5caf8f23ea7f031019d219bb89e512b7e8d1de5790fcd88` (sin cambios respecto a la entrada anterior) |

### Pruebas

**ApiLambda** (bases temporales `apilambda_params_antes` con la versión anterior y `apilambda_params_tmp` con la nueva; PostgreSQL 18.6):
- Instalación dos veces seguidas (`01_credenciales.sql`, las `*motivo` y las 14) sin errores en las dos bases.
- `proargnames` de las 14 funciones igual al mapeo esperado: 14/14.
- Los 14 `SELECT` de `ejemplos-funciones.sql` resuelven con la notación con nombre (`EXPLAIN`). Una llamada con los nombres `p_` anteriores falla con «no existe la función».
- Las 14 funciones llamadas por posición con los mismos datos en las dos bases:
  - contra la API PHP (`php -S`): las 14 llegan a la validación de la API con las credenciales descifradas;
  - contra el servidor falso que responde 200: cada una devuelve su `ok` de éxito;
  - salida **idéntica** entre la versión anterior y la nueva en los dos casos (`diff` sin diferencias).

**Versión `dbo` de 7000_DES** (base temporal `apilambda_migra_tmp`, con el `36 Version2.sql` real):
- Las 6 llamadas con el patrón de los SP contra la API PHP y las 5 comprobaciones de éxito con `ok` en variables integer dan los mismos resultados que en la etapa 1.
- **Nuevo: los stubs ya instalados se reemplazan.** Con los stubs originales instalados (archivos numerados y `00_Restante`), `CREATE OR REPLACE` reemplaza sin error `dbo.sendsmtp` y `dbo.crmoutlookcorreoenvia`, porque ahora coinciden los nombres y los tipos. `dbo.crmgmailcorreoenvia` sigue creando una segunda sobrecarga: el stub declara `varchar(200)` / `varchar(500)` y la implementación `text`. En una base con el stub instalado hay que borrar esa firma (ver hallazgos de la etapa 1), o declarar esos tres parámetros con los tipos del stub.
- El `00_Restante` original ejecutado después de la implementación sigue fallando en Outlook, ahora con «no se puede eliminar el valor por omisión de funciones existentes». Hay que quitarle los stubs igualmente.

**Efecto en bases donde ya están instaladas las versiones con `p_`** (por ejemplo `intelisis1`): `CREATE OR REPLACE` no puede cambiar nombres de parámetro. Para reinstalar los scripts nuevos hay que hacer antes `DROP FUNCTION` de cada firma. Los scripts no incluyen ese `DROP`.

**Limpieza:** se borraron las tres bases temporales y se detuvieron los servidores.

### Comportamiento que no cambió (sigue pendiente en ApiLambda)

La versión de ApiLambda conserva el comportamiento anterior; las correcciones de la etapa 1 solo están en `migracion7000/`. Visible en las pruebas:
- `sendsmtp` con `''`/`'\x'` responde «El adjunto 1 no tiene nombre de archivo».
- `crmgmailcorreoenvia` y `outlook360sendmail` devuelven `ok = ''` en éxito.

## 2026-12-08 — Timeout de `http` compatible con Aurora (ADR-026)

### Motivo

En Aurora PostgreSQL, el `CREATE FUNCTION` con `SET http.timeout_msec = N` falla para el administrador («se ha denegado el permiso para cambiar la opción http.timeout_msec»): no es superusuario y la librería de `http` no está cargada en la sesión de instalación. Sin ese valor, `http` corta a los 5 s (medido: «Operation timed out after 5008 milliseconds» con un servidor que tarda 8 s).

### Cambios

En los 17 archivos con `SET http.timeout_msec` se quitó la línea (y su comentario) de la definición y se agregó como primera instrucción del `BEGIN` principal:

```sql
PERFORM set_config('http.timeout_msec', '35000', true);
```

Con el mismo valor de antes: 35000 en 13 archivos y 125000 en `crearpublicidadcompleta`, `cambiarestadopublicidad`, `crmmetacrearanuncio` y `crmmailchimpenviarcorreo`.

- `sql/postgresql/`: las 14 funciones (`correo`, `linkedin`, `mailchimp`, `meta`, `twilio`).
- `sql/postgresql/migracion7000/`: `53 SendSMTP.sql`, `18 CRMGmailCorreoEnvia.sql`, `19 CRMOutlookCorreoEnvia.sql`.
- Cada archivo conserva su codificación (UTF-8 sin BOM) y su fin de línea (LF en `sql/postgresql/`, CRLF en `migracion7000/`).
- No se modificó 7000_DES: `Tablas/52 eLearning/53 SendSMTP.sql` todavía tiene el `SET` en la definición y lo cambia el usuario.

### Pruebas (base temporal, PostgreSQL 18.6, rol sin superusuario como el de Aurora)

- Versión anterior: `sendsmtp` falla al crearse con el error de permiso.
- Versión nueva: las 14 funciones, las 3 auxiliares `*motivo` y los 4 archivos de `migracion7000/` se instalan dos veces sin errores. Ninguna función conserva `proconfig`; las 17 contienen el `set_config`.
- Con un servidor falso que tarda 7 s, las 14 funciones y las 3 `dbo` responden su resultado de éxito (antes cortaban a los 5 s).
- Alcance del valor: en autocommit desaparece al terminar la llamada; dentro de `BEGIN … COMMIT` vale 35000 hasta el `COMMIT` y después desaparece; dentro de un bloque con `EXCEPTION` que atrapa un error posterior, se deshace con la subtransacción.
- Se borraron la base y los roles temporales.

## 2026-12-08 — Llamadas a `dbo.EncriptaCredenciales`

### Motivo

El usuario renombró `fn_encrypt_credentials` a `dbo.EncriptaCredenciales(jsonb)` (`sql/postgresql/seguridad/29 EncriptaCredenciales.sql`; en 7000_DES, `SPOtros/05 SendPushApp/29 EncriptaCredenciales.sql`). `fn_decrypt_credentials` quedó comentada como `dbo.DesencriptaCredenciales`.

### Cambios

- Las 14 funciones de `sql/postgresql/` llamaban a `fn_encrypt_credentials` sin esquema; las 3 de `migracion7000/`, a `dbo.fn_encrypt_credentials`. Las 17 llaman ahora a `dbo.EncriptaCredenciales`, también en los comentarios.
- Solo cambia el nombre; codificación y fin de línea de cada archivo sin cambios. No se modificó 7000_DES (su `53 SendSMTP.sql` ya llama a `dbo.EncriptaCredenciales`).

### Pruebas (base temporal, PostgreSQL 18.6)

- `29 EncriptaCredenciales.sql`, las 3 `*motivo`, las 14 funciones y los 4 archivos de `migracion7000/` se instalan dos veces sin errores. Ninguna función del catálogo menciona `fn_encrypt_credentials`; 17 llaman a `dbo.EncriptaCredenciales(`.
- Salida de las 14 funciones idéntica a la de las pruebas de ADR-025, contra la API PHP (cada una llega a su validación con las credenciales descifradas) y contra el servidor falso que responde 200.
- Las 3 `dbo` de `migracion7000/`: validación de la API PHP y `ok = '0'` con el servidor falso.
- Se borró la base temporal.

### Pendiente

- `29 EncriptaCredenciales.sql` no fija `SET search_path` en la función: si pgcrypto queda en `dbo`, falla en sesiones sin `dbo` en el search_path.
- Su `COMMENT ON FUNCTION EncriptaCredenciales(jsonb)` no lleva `dbo.`: falla si quien instala no tiene `dbo` en el search_path.
- El mensaje 400 de la API («Falta el campo credentials … (fn_encrypt_credentials)») y `docs/CIFRADO_CREDENCIALES.md` siguen con el nombre anterior.

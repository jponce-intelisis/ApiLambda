

# Implementación de cifrado simétrico OpenPGP con PostgreSQL 18, PHP y C#/.NET

## 1. Objetivo

Implementar un mecanismo de cifrado simétrico para proteger las credenciales que PostgreSQL envía a los endpoints HTTP de nuestras integraciones.

La solución debe utilizar las funciones nativas de la extensión `pgcrypto` de PostgreSQL:

- `pgp_sym_encrypt()`
- `pgp_sym_decrypt()`

El algoritmo de cifrado debe ser AES-256 mediante la opción `cipher-algo=aes256`.

El resultado debe ser interoperable entre PostgreSQL 18, PHP y C#/.NET.

**Requisito fundamental:** PostgreSQL debe cifrar las credenciales antes de enviarlas y los endpoints PHP y C# deben poder descifrarlas utilizando exactamente la misma clave.

## 2. Arquitectura actual que debes conservar

El proyecto utiliza PostgreSQL 18 como origen de las solicitudes HTTP.

Existen funciones SQL específicas para diferentes integraciones, entre ellas:

- Outlook / Microsoft Graph.
- Gmail API.
- Gmail SMTP.
- Facebook / Meta.
- Twilio.
- Mailchimp.
- LinkedIn.
- Otras integraciones existentes.

Los endpoints están implementados en dos tecnologías:

- PHP: endpoints de pruebas.
- C#/.NET: endpoints de producción.

Debes auditar ambas implementaciones y mantener la compatibilidad entre ellas.

## 3. Alcance del cifrado

El cifrado debe aplicarse exclusivamente al objeto que contiene las credenciales de autenticación de cada integración.

Ejemplo conceptual del payload:

```json
{
  "credentials": "CONTENIDO_CIFRADO_BASE64",
  "data": {
    "recipient": "usuario@dominio.com",
    "subject": "Prueba",
    "message": "Contenido del mensaje"
  }
}
```

Reglas:

- `credentials`: debe cifrarse en PostgreSQL antes de construir la petición HTTP.
- `data`: debe conservar su estructura y contenido originales.
- Archivos adjuntos: deben conservar su formato binario original.
- No cifrar el JSON completo.
- No cifrar los archivos adjuntos.
- No modificar innecesariamente los nombres de los campos ni la estructura de los payloads actuales.
- No modificar la lógica funcional de las integraciones.

## 4. Habilitación y validación de pgcrypto

Antes de implementar cualquier cambio:

1. Verifica si `pgcrypto` está disponible en el entorno PostgreSQL 18.
2. Verifica si está disponible y soportada en AWS Aurora PostgreSQL 18.


Si está disponible y autorizada, prepara el siguiente comando:

```sql
CREATE EXTENSION IF NOT EXISTS pgcrypto;
```

## 5. Implementación del cifrado en PostgreSQL

Utiliza:

```sql
pgp_sym_encrypt(
    contenido,
    clave,
    'cipher-algo=aes256'
)
```

El resultado `bytea` debe convertirse a Base64 para transportarlo en JSON:

```sql
encode(
    pgp_sym_encrypt(
        contenido,
        clave,
        'cipher-algo=aes256'
    ),
    'base64'
)
```

El contenido de las credenciales debe serializarse de forma consistente antes del cifrado.

Por ejemplo:

```sql
SELECT encode(
    pgp_sym_encrypt(
        '{"access_token":"TOKEN","refresh_token":"REFRESH"}',
        'CLAVE_COMPARTIDA',
        'cipher-algo=aes256'
    ),
    'base64'
);
```

No utilices Base64 como mecanismo de seguridad: únicamente sirve para representar los bytes cifrados dentro del JSON.

### 5.1 Funciones SQL reutilizables

Crear dos funciones reutilizables:

```sql
fn_encrypt_credentials(
    p_credentials jsonb
)
RETURNS text
```



La primera debe:

1. Recibir las credenciales como JSONB.
2. Convertirlas a texto de forma consistente.
3. Cifrarlas con `pgp_sym_encrypt`.
4. Utilizar AES-256.
5. Codificar el resultado en Base64.
6. Devolver el texto cifrado.


### 5.2 Administración de la clave

La clave debe ser compartida entre PostgreSQL, PHP y C#.

No debes generar una clave diferente por integración ni por petición.

La clave debe tener suficiente entropía y ser adecuada para una contraseña criptográfica OpenPGP.

No utilizar claves de ejemplo ni valores débiles en producción.

Implementar la lectura de la clave de acuerdo con las posibilidades reales del entorno. Preferir un mecanismo de configuración segura o gestión de secretos cuando esté disponible.

Si el diseño actual exige una clave compartida configurada en los tres componentes, documentar exactamente dónde se configura y cómo se mantiene sincronizada.

No imprimir ni registrar el valor de la clave en logs, respuestas HTTP, excepciones, scripts de diagnóstico ni documentación.

No almacenar la clave dentro del payload.

No modificar la clave automáticamente ni regenerarla durante las peticiones.

## 6. Integración con las funciones SQL existentes

Audita todas las funciones específicas de integración que construyen los payloads HTTP.

Identifica dónde se construyen las credenciales y aplica:

```sql
fn_encrypt_credentials(p_credentials)
```

El cifrado debe ocurrir antes de enviar la petición 

Conservar:

- Los nombres de las funciones actuales.
- Sus parámetros públicos, salvo que exista una justificación técnica.
- La lógica de negocio.
- La consulta de `Version2.ApiServiciosUrl`.
- Los payloads de datos.
- La transmisión de archivos adjuntos.
- Los códigos de respuesta y el manejo de errores actuales.


## 7. Descifrado en PHP

Implementar un componente reutilizable para descifrar las credenciales recibidas.

Debe:

1. Recibir el campo `credentials`.
2. Validar que sea una cadena Base64 válida.
3. Decodificarlo a bytes.
4. Interpretar el contenido como un mensaje OpenPGP simétricamente cifrado.
5. Descifrarlo utilizando una biblioteca OpenPGP compatible.
6. Utilizar AES-256 y la misma clave configurada en PostgreSQL.
7. Convertir el resultado a un objeto JSON.
8. Entregar las credenciales originales a la lógica de negocio de la integración.

No implementar AES manualmente.

No interpretar el mensaje OpenPGP como si fuera un bloque AES convencional.

Auditar las dependencias existentes antes de agregar bibliotecas. Si hace falta una nueva dependencia, justificarla y comprobar su compatibilidad con la versión de PHP utilizada.

## 8. Descifrado en C#/.NET

Implementar un servicio reutilizable para descifrar las credenciales recibidas.

Debe:

1. Recibir el campo `credentials`.
2. Decodificar Base64.
3. Interpretar el contenido como OpenPGP simétricamente cifrado.
4. Descifrar utilizando una biblioteca OpenPGP compatible con el formato producido por PostgreSQL.
5. Utilizar AES-256 y la misma clave.
6. Convertir el resultado a JSON.
7. Entregar las credenciales originales a los servicios de integración.

No implementar AES manualmente.

No asumir que `Aes`, `AesGcm` o `AesCryptoServiceProvider` pueden descifrar directamente el resultado de `pgp_sym_encrypt`: el formato es OpenPGP.

Auditar primero las bibliotecas existentes. Si hace falta agregar una dependencia, justificarla y comprobar su compatibilidad con el framework y runtime reales del proyecto.

## 9. Compatibilidad criptográfica entre tecnologías

Esta sección es crítica.

No basta con que cada tecnología pueda cifrar y descifrar sus propios mensajes.

Se debe comprobar la interoperabilidad real:

| Origen | Destino | Resultado esperado |
|---|---|---|
| PostgreSQL | PHP | Descifrado correcto |
| PostgreSQL | C#/.NET | Descifrado correcto |
| PostgreSQL | PostgreSQL | Descifrado correcto |
| PHP | PostgreSQL | Descifrado correcto, si se implementa cifrado en PHP |
| C#/.NET | PostgreSQL | Descifrado correcto, si se implementa cifrado en C# |

La implementación debe ser compatible con el formato OpenPGP de `pgp_sym_encrypt`, incluyendo los parámetros de cifrado, derivación de clave y comprobación de integridad.

No asumas que utilizar AES-256 garantiza compatibilidad entre bibliotecas.

Si una biblioteca requiere opciones específicas para interpretar el mensaje generado por PostgreSQL, documentarlas y configurarlas explícitamente.

## 10. Seguridad y manejo de errores

Implementar las siguientes reglas:

- Nunca registrar credenciales descifradas.
- Nunca registrar la clave compartida.
- Nunca devolver credenciales descifradas en respuestas HTTP.
- No devolver detalles criptográficos internos en errores públicos.
- Rechazar mensajes Base64 inválidos.
- Rechazar mensajes OpenPGP corruptos o modificados.
- Rechazar contraseñas incorrectas.
- No continuar la ejecución de una integración si el descifrado falla.
- No utilizar valores predeterminados de credenciales cuando el descifrado falle.
- No permitir que una petición omita el cifrado de credenciales en producción.

Los errores internos deben permitir diagnosticar si el problema fue de formato, clave, integridad o conversión JSON, sin exponer información sensible.

## 11. Pruebas obligatorias

Crear pruebas que demuestren:

1. PostgreSQL cifra un JSON de credenciales.
2. PHP descifra correctamente ese resultado.
3. C#/.NET descifra correctamente ese resultado.
4. PostgreSQL puede descifrar su propio resultado.
5. Las credenciales recuperadas son idénticas al JSON original.
6. El cifrado de un mismo JSON produce resultados distintos en ejecuciones diferentes, debido a la aleatoriedad criptográfica.
7. Una clave incorrecta produce un error controlado.
8. Un texto Base64 alterado produce un error controlado.
9. Un mensaje OpenPGP alterado no se acepta.
10. Los payloads que incluyen archivos adjuntos siguen funcionando.
11. Los campos `data` conservan su contenido original.
12. Todas las integraciones continúan funcionando.

Incluir pruebas con credenciales que contengan caracteres especiales, acentos, comillas, saltos de línea y valores Unicode.

La implementación se considerará terminada únicamente cuando se demuestre que:

1. PostgreSQL 18 puede cifrar las credenciales utilizando `pgp_sym_encrypt` con AES-256.
2. El contenido cifrado se transporta como Base64.
3. PHP puede descifrar el contenido producido por PostgreSQL.
4. C#/.NET puede descifrar exactamente el mismo contenido.
5. Ambos entornos recuperan las credenciales originales sin pérdida de información.
6. Las integraciones existentes continúan funcionando.
7. La clave no aparece en el payload, logs ni respuestas HTTP.
8. El sistema rechaza correctamente mensajes alterados o contraseñas incorrectas.

**IMPORTANTE:** No declares terminada la implementación basándote únicamente en que PostgreSQL puede cifrar y descifrar. La prueba determinante es que PHP y C# puedan descifrar independientemente el mismo mensaje producido por PostgreSQL.
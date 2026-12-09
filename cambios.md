# Refactorización de funciones PostgreSQL 18 – Centralización de ApiServiciosUrl

## 1. Objetivo

Realizar una refactorización de las funciones PostgreSQL 18 del proyecto ApiLambda para eliminar el parámetro `p_url` o equivalente al url del api de todas las funciones que actualmente lo reciben para comunicarse con el API central de servicios.



A partir de esta modificación, cada función deberá consultar directamente la URL del API desde:

- Tabla: `Version2`
- Campo: `ApiServiciosUrl`

Nota: la url obtenida sera solo la direccion del host y este debera concatenarse de acuerdo a las rutas de los endpoint que le correpondan a cada funcion.

La consulta debe realizarse dentro de la propia función, antes de ejecutar la petición HTTP.

**IMPORTANTE: No implementar wrappers, no crear nuevas funciones o renombrarlas **

Se conservarán los nombres originales de todas las funciones.

## 2. Arquitectura deseada

El funcionamiento será:

1. La aplicación invoca la función PostgreSQL con sus parámetros habituales, excepto la URL.
2. La función consulta `Version2.ApiServiciosUrl`.
3. Valida que exista una configuración válida.
4. Prepara el payload original.
5. Ejecuta la petición HTTP utilizando el mecanismo existente en el proyecto.
6. Procesa la respuesta del API.
7. Devuelve el resultado original.

## 3. Análisis previo obligatorio

Antes de modificar archivos:

1. Analizar todo el proyecto ApiLambda.
2. Identificar todas las funciones PostgreSQL que reciben una URL del API central de servicios.



### Restricción importante sobre HTTP

PostgreSQL 18 no incorpora por sí mismo un cliente HTTP general.

Por lo tanto:

- No asumir que existe `http_get`, `http_post` o alguna otra función HTTP.
- No instalar extensiones nuevas.
- Reutilizar exactamente el mecanismo de comunicación que ya utiliza ApiLambda.

Si alguna función no tiene un mecanismo compatible con la nueva estructura, documentar el caso antes de modificarla.

## 4. Modificación de las funciones

Para cada función identificada:

### A. Eliminar el parámetro de URL

Eliminar de la firma pública el parámetro que representa la URL del API central.

Ejemplo actual:

```sql
CREATE OR REPLACE FUNCTION getcampaignstatus(
    p_url            TEXT,
    p_client_id      TEXT,
    p_client_secret  TEXT,
    p_refresh_token  TEXT,
    p_version        TEXT,
    p_account_id     TEXT,
    p_campaign_urn   TEXT
)
```

Nueva firma:

```sql
CREATE OR REPLACE FUNCTION getcampaignstatus(
    p_client_id      TEXT,
    p_client_secret  TEXT,
    p_refresh_token  TEXT,
    p_version        TEXT,
    p_account_id     TEXT,
    p_campaign_urn   TEXT
)
```

Conservar todos los demás parámetros, sus nombres, tipos y orden relativo.

### B. Obtener la URL dentro de la función

Agregar una variable local:

```sql
v_url_api_servicios TEXT;
```

Consultar la configuración:

```sql
SELECT ApiServiciosUrl
INTO v_url_api_servicios
FROM Version2;
```

La tabla `Version2` cumple las siguientes condiciones:

- Puede tener cero registros.
- Puede tener un máximo de un registro.
- No necesita filtros.
- No se debe buscar por proveedor.
- El campo utilizado es `ApiServiciosUrl`.

### C. Validar la configuración

Después de la consulta, validar:

- Que exista el registro.
- Que `ApiServiciosUrl` no sea NULL.
- Que no sea una cadena vacía.
- Que no contenga únicamente espacios.

Implementar una validación equivalente a:

```sql
IF NOT FOUND
   OR NULLIF(BTRIM(v_url_api_servicios), '') IS NULL THEN

    RAISE EXCEPTION
        'No existe una URL válida de ApiServiciosUrl en Version2';

END IF;
```

No ejecutar ninguna petición HTTP si la configuración no es válida.

### D. Utilizar la URL obtenida

En toda la lógica original donde se utilizaba `p_url`, sustituirlo por:

```sql
v_url_api_servicios
```

Conservar exactamente:

- El endpoint relativo.
- El método HTTP.
- Los encabezados.
- Los parámetros.
- El payload JSON.
- Los mecanismos de autenticación.
- Los tiempos de espera.
- El procesamiento de la respuesta.
- El tratamiento de errores.

No modificar el comportamiento funcional de las operaciones.

## 5. Funciones que llaman a otras funciones

Revisar especialmente las funciones que reciben `p_url` y posteriormente invocan otras funciones.

La regla será:

- Cada función que utilice directamente el API central deberá obtener su propia URL desde `Version2`.
- Eliminar el parámetro URL de las llamadas internas cuando la función invocada también haya sido modificada para obtenerla internamente.
- No enviar innecesariamente la URL entre funciones.
- No modificar parámetros que no estén relacionados con esta refactorización.
- Evitar consultas repetidas dentro de una misma función cuando no sean necesarias.

 para pruebas puedes utilizar https://apitest.fsociety.mx
 y utilizar en el inventario disponible de endpoints que se migro a php para pruebas
 que en teria deberian ser los mimos nombres en esta api en c#
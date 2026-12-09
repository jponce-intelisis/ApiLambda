# PROMPT MAESTRO — CREACIÓN DE APILAMBDA

## 1. Rol y objetivo

Actúa como arquitecto de software senior, especialista en C#, .NET 10, ASP.NET Core, Clean Architecture, Vertical Slice Architecture, desarrollo multiplataforma, observabilidad, resiliencia, testing automatizado y herramientas de análisis de código mediante grafos de conocimiento.

Debes crear en el repositorio actual un proyecto funcional llamado **ApiLambda**, concebido como una API modular que posteriormente sustituirá funciones CLR de SQL Server mediante servicios HTTP y permitirá integrar PostgreSQL y otros sistemas.

Trabaja de manera incremental. No implementes funcionalidades futuras que no sean necesarias para construir y verificar el esqueleto inicial.

## 2. Requisitos tecnológicos obligatorios

- Framework: .NET 10 LTS.
- Plataforma web: ASP.NET Core 10.
- Lenguaje: C# 14, utilizando las capacidades estables y compatibles con el SDK instalado.
- Sistemas operativos objetivo: Windows y Linux.
- Arquitectura: Clean Architecture ligera + Vertical Slice Architecture.
- Estilo de despliegue inicial: monolito modular.
- Inyección de dependencias: Microsoft.Extensions.DependencyInjection.
- Contratos HTTP: REST y JSON.
- Control de versiones: Git, si el repositorio está inicializado.
- Análisis de relaciones del proyecto: Graphify.

No utilices versiones preview, paquetes abandonados ni dependencias incompatibles con .NET 10.

Antes de instalar o seleccionar paquetes NuGet, comprueba su compatibilidad y utiliza versiones estables apropiadas. Evita fijar versiones inventadas.

## 3. Idioma del código y documentación

El proyecto debe estar documentado en español, conservando los tecnicismos propios de programación en inglés.

Reglas:

- README, instrucciones de instalación, bitácoras, decisiones de arquitectura y documentación funcional: español.
- Comentarios del código: español cuando aporten valor.
- Mantén en inglés los términos técnicos establecidos, por ejemplo Dependency Injection, Middleware, Health Check, Endpoint, Controller, DTO, Repository, Unit Test y Integration Test.
- Los nombres de clases, métodos, propiedades y variables de negocio pueden utilizar español descriptivo, sin perder legibilidad.
- Conserva los nombres oficiales de tipos y APIs del framework.
- Evita nombres híbridos innecesarios, abreviaturas ambiguas y traducciones artificiales de términos técnicos.
- Utiliza una nomenclatura consistente en todo el repositorio.

La documentación y los identificadores deben describir el mismo comportamiento real.

## 4. Arquitectura de la solución

Implementa una Clean Architecture ligera combinada con Vertical Slice Architecture.

La solución debe mantener las siguientes responsabilidades:

### ApiLambda.Api

Responsable de:

- Configuración de ASP.NET Core.
- Endpoints HTTP y Controllers, si se utilizan.
- Middleware.
- Autenticación y autorización cuando se incorporen.
- OpenAPI.
- Health Checks.
- Configuración de la aplicación.
- Composición de dependencias mediante Dependency Injection.

### ApiLambda.Application

Responsable de:

- Casos de uso.
- Reglas de aplicación.
- Interfaces que necesiten los casos de uso para comunicarse con infraestructura.
- Coordinación de operaciones.

No debe depender de Controllers, HttpContext, Npgsql ni implementaciones concretas de infraestructura.

### ApiLambda.Contracts

Responsable de los contratos compartidos de entrada y salida cuando exista una necesidad real de compartirlos.

Evita convertir este proyecto en un contenedor de clases sin propósito.

### ApiLambda.Infrastructure

Responsable de:

- Implementaciones técnicas de las interfaces de Application.
- Clientes HTTP.
- Acceso a datos cuando se incorpore.
- Serialización especializada.
- Integraciones externas.
- Mecanismos técnicos de resiliencia.

No instales ni configures una conexión real a PostgreSQL todavía, porque el primer objetivo es disponer de un esqueleto funcional independiente de la base de datos.


### Reglas de dependencia

Establece y documenta un grafo de dependencias coherente:

- Api depende de Application y de Infrastructure para la composición de la aplicación.
- Application puede depender de Contracts.
- Infrastructure implementa las abstracciones definidas por Application.
- Contracts no debe depender de Api ni de Infrastructure.
- Tests referencia únicamente los proyectos necesarios para cada prueba.

No crees referencias circulares.

Utiliza interfaces selectivamente en límites de infraestructura y puntos donde se justifique sustituir implementaciones o aislar dependencias en pruebas. No crees una interfaz por cada clase automáticamente.

Organiza los casos de uso por funcionalidad mediante Vertical Slices, en lugar de concentrar toda la lógica en servicios genéricos.

No introduzcas microservicios, CQRS completo, DDD complejo ni MediatR sin una justificación concreta.

## 5. Primer módulo funcional: Estado del sistema

Implementa un módulo denominado Sistema que permita verificar la versión y el estado operativo de ApiLambda.

Crea el endpoint:

GET /api/v1/sistema/estado

Debe responder HTTP 200 cuando la aplicación pueda atender la solicitud.

Ejemplo de respuesta JSON:

{
  "nombre": "ApiLambda",
  "version": "1.1.1",
  "estatus": "online",
  "entorno": "Development",
  "fechaUtc": "2026-10-13T12:00:00Z"
}

La fecha es ilustrativa. En ejecución debes generar la fecha UTC real.

Organiza este endpoint como un Vertical Slice dentro del módulo Sistema.

No implementes una arquitectura excesivamente compleja para una operación tan sencilla.

## 6. Health Checks y diagnóstico inicial

Deja implementada y documentada la estrategia de resiliencia:

- Reintentos limitados.
- Backoff exponencial y jitter cuando corresponda.
- Timeouts.
- Circuit Breaker.
- Control de concurrencia.
- Idempotencia para operaciones con efectos secundarios.
- Reinicio supervisado del proceso mediante la plataforma de alojamiento.

No implementes políticas de recuperación innecesarias para el endpoint dummy.

## 7. Calidad del código y configuración

Configura el proyecto para favorecer el mantenimiento a largo plazo:

- Nullable Reference Types habilitado.
- Implicit Usings cuando sean apropiados.
- Análisis de código y advertencias relevantes.
- Async/await para operaciones de I/O.
- CancellationToken en operaciones asíncronas que lo necesiten.
- Manejo centralizado y seguro de excepciones.
- Logging estructurado.
- Configuración externa mediante appsettings y variables de entorno.
- Ausencia de rutas físicas exclusivas de Windows en la lógica de negocio.
- Ausencia de secretos en el repositorio.
- Separación entre configuración de Development y Production.
- Respuestas HTTP coherentes y contratos explícitos.
- Pruebas automatizadas.
- Documentación de decisiones arquitectónicas.

No implementes un sistema de logging propio cuando ILogger sea suficiente.

No implementes mecanismos de recuperación manuales si el framework ya proporciona una solución mantenida y adecuada.

## 8. Multiplataforma: Windows y Linux

El proyecto debe ser portable desde su creación.

Crea una guía de ejecución para ambos sistemas.

En Windows debe poder ejecutarse mediante:

dotnet restore

dotnet build

dotnet test

dotnet run --project ApiLambda.Api

En Linux deben funcionar los comandos equivalentes utilizando la misma solución y el mismo target framework.

Verifica las diferencias habituales entre sistemas:

- Mayúsculas y minúsculas en rutas.
- Separadores de directorios.
- Permisos de archivos.
- Certificados.
- Codificación de texto.
- Variables de entorno.
- Rutas relativas.
- Configuración de puertos.

No dependas de IIS, Windows Registry, COM, PowerShell ni rutas absolutas para la lógica de negocio.

Puedes documentar IIS, Windows Service, systemd y Docker como opciones de despliegue, pero no es obligatorio implementar todos esos mecanismos en esta primera etapa.

Si el repositorio utiliza GitHub Actions, incorpora o adapta un workflow que ejecute restore, build y test en Windows y Linux.

Si no utiliza GitHub Actions, puedes proponer el workflow, pero no añadas configuración de CI innecesaria sin documentar su propósito.

## 9. Graphify: grafo de conocimiento del proyecto

Debes integrar Graphify como herramienta de análisis del repositorio.


### Integración con el proyecto

1. Configura Graphify para analizar el repositorio de ApiLambda.
2. Genera el grafo inicial cuando exista suficiente código fuente.
3. Identifica relaciones entre proyectos, clases, métodos, interfaces, dependencias y llamadas cuando la herramienta pueda extraerlas.
4. Identifica qué relaciones fueron extraídas del código y cuáles son inferencias, si Graphify distingue ambas categorías.
5. Guarda la documentación necesaria para reconstruir o actualizar el grafo.
6. Registra los comandos reales de instalación, análisis, consulta y actualización.
7. Verifica los artefactos generados y documenta su ubicación real.
8. Excluye binarios, paquetes descargados, archivos generados irrelevantes y secretos del análisis cuando corresponda.

Si Graphify produce un directorio como `graphify-out`, no lo asumas como resultado exitoso sin comprobar que se haya creado.

### Consultas futuras


Antes de documentar los comandos de consulta, utiliza `graphify --help` y la documentación instalada para confirmar su sintaxis.

No inventes comandos ni afirmes que Graphify puede demostrar relaciones que la herramienta no haya extraído.

El grafo debe utilizarse como ayuda de navegación y análisis. El código fuente y las pruebas siguen siendo la fuente de verdad.

### Mantenimiento del grafo

Documenta un procedimiento para actualizar el grafo cuando se creen, eliminen o modifiquen módulos.

Si es viable, incorpora un script reproducible que ejecute la actualización y permita verificar el resultado.

No regeneres el grafo en cada solicitud HTTP ni introduzcas Graphify como dependencia de ejecución de ApiLambda.

Graphify es una herramienta de desarrollo, no un componente necesario para que la API funcione en producción.

## 10. Continuidad del proyecto y prevención de pérdida de contexto

Debes implementar un mecanismo persistente de continuidad para poder retomar el desarrollo aunque termine una sesión de Claude Code, se compacte el contexto o se agoten los tokens disponibles.

No dependas de una memoria externa de IA como única fuente de información.

Crea y mantén los siguientes archivos en el repositorio:

### CLAUDE.md

Debe contener:

- Propósito de ApiLambda.
- Stack tecnológico.
- Reglas arquitectónicas.
- Convenciones de código.
- Comandos de compilación y pruebas.
- Reglas de uso de Graphify.
- Archivos que deben actualizarse antes de cerrar una etapa.
- Instrucciones para retomar el desarrollo.

Debe ser breve y operativo. Evita duplicar toda la documentación del proyecto.

### docs/ESTADO_PROYECTO.md

Debe registrar:

- Etapa actual.
- Objetivo vigente.
- Último avance completado.
- Estado real de compilación y pruebas.
- Archivos modificados.
- Problemas conocidos.
- Dependencias pendientes.
- Próxima tarea concreta.
- Comandos necesarios para verificar el estado.
- Última actualización UTC.

Este archivo debe permitir que una nueva sesión continúe sin tener que reconstruir todo el historial de conversación.

### docs/BITACORA_MODULOS.md

Debe registrar cada módulo creado, con:

- Identificador.
- Nombre.
- Propósito.
- Estado: pendiente, en progreso, implementado, probado o bloqueado.
- Archivos relevantes.
- Dependencias.
- Pruebas realizadas.
- Problemas pendientes.
- Fecha UTC de actualización.

No marques un módulo como probado si las pruebas no se ejecutaron o fallaron.

### docs/DECISIONES_ARQUITECTONICAS.md

Registra las decisiones relevantes mediante un formato sencillo inspirado en Architecture Decision Records (ADR):

- Contexto.
- Decisión.
- Alternativas consideradas.
- Consecuencias.
- Fecha.
- Estado de la decisión.

No registres cada detalle trivial como una decisión arquitectónica.

### docs/CONTINUIDAD_CLAUDE.md

Este archivo será el resumen de traspaso entre sesiones.

Debe contener:

- Qué estamos construyendo.
- Qué se completó en la sesión anterior.
- Qué se encuentra incompleto.
- Qué se debe revisar antes de continuar.
- La siguiente acción recomendada.
- Los comandos exactos para validar el trabajo.
- Las consultas Graphify útiles para orientarse en el código.

Actualiza este archivo al terminar cada etapa significativa y antes de detener el trabajo.

### Reglas de continuidad

Antes de iniciar una tarea:

1. Lee `CLAUDE.md`.
2. Lee `docs/ESTADO_PROYECTO.md`.
3. Revisa `docs/BITACORA_MODULOS.md`.
4. Consulta las decisiones arquitectónicas relevantes.
5. Comprueba el estado real del repositorio.
6. Consulta Graphify cuando exista un grafo válido y la tarea implique relaciones entre componentes.

Antes de finalizar una tarea:

1. Ejecuta las pruebas relevantes.
2. Registra el resultado real.
3. Actualiza la bitácora.
4. Actualiza el estado del proyecto.
5. Actualiza el resumen de continuidad.
6. Actualiza el grafo si cambió el código y la herramienta está disponible.
7. Registra las tareas que siguen pendientes.

No guardes tokens, contraseñas, secretos ni credenciales en los archivos de continuidad.

No inventes avances para hacer que el proyecto parezca terminado.

Si la sesión termina inesperadamente, los archivos deben permitir continuar desde el último estado verificable.

## 11. Estrategia de implementación por etapas

Trabaja en las siguientes etapas, en orden.

### Etapa 0 — Inspección

- Identifica el sistema operativo y las herramientas disponibles.
- Comprueba la versión de .NET.
- Comprueba si el directorio contiene un proyecto previo.
- Identifica si Git está inicializado.
- Comprueba la disponibilidad de Graphify.
- No sobrescribas archivos existentes sin inspeccionarlos.
- Registra el diagnóstico inicial.

### Etapa 1 — Esqueleto

- Crea la solución ApiLambda.
- Crea los proyectos necesarios.
- Configura las referencias.
- Crea la estructura de carpetas.
- Implementa el endpoint de estado.
- Implementa Health Checks.
- Configura logging y OpenAPI.
- Crea la documentación de continuidad.

### Etapa 2 — Verificación funcional

- Ejecuta restore.
- Compila la solución.
- Ejecuta las pruebas.
- Inicia la API si el entorno lo permite.
- Realiza una solicitud HTTP real al endpoint.
- Comprueba la estructura de la respuesta.
- Verifica los endpoints de salud.
- Corrige los problemas encontrados.
- No declares éxito basándote exclusivamente en una compilación.

### Etapa 3 — Multiplataforma

- Verifica que el código no dependa accidentalmente de Windows.
- Si hay herramientas y entornos disponibles, ejecuta pruebas en Windows y Linux.
- Si solo existe un sistema operativo disponible, documenta qué se verificó y qué queda pendiente.
- Prepara o adapta CI para ambos sistemas cuando corresponda.

### Etapa 4 — Graphify

- Instala o verifica Graphify.
- Analiza el repositorio.
- Comprueba el resultado.
- Documenta las consultas y los procedimientos de actualización.
- Guarda los hallazgos arquitectónicos relevantes.

### Etapa 5 — Cierre y entrega

- Actualiza todos los archivos de continuidad.
- Verifica la coherencia entre código y documentación.
- Comprueba el estado de Git si corresponde.
- Resume los módulos creados.
- Informa de los resultados reales de compilación y pruebas.
- Informa de los comandos para iniciar la API.
- Informa de los comandos para consultar y actualizar Graphify.
- Indica los pendientes conocidos y la siguiente tarea recomendada.

## 12. Criterios de aceptación

El esqueleto solo se considera completado cuando se cumplan estos criterios:

1. Existe una solución ApiLambda dirigida a .NET 10.
2. Las referencias entre proyectos respetan la arquitectura.
3. El endpoint `/api/v1/sistema/estado` responde con HTTP 200 y un JSON válido.
4. La respuesta contiene nombre, versión, estatus, entorno y fecha UTC.
5. La versión inicial es 1.1.1.

8. La aplicación puede ejecutarse mediante `dotnet run` en el entorno disponible.
9. Se documentó cómo ejecutarla en Windows y Linux.
10. Existen estado del proyecto, decisiones arquitectónicas y resumen de continuidad.
11. Graphify está verificado o su integración pendiente está documentada honestamente.

13. No hay errores de compilación conocidos sin documentar.


## 13. Instrucción de ejecución

Comienza ahora por la Etapa 0.

Inspecciona el entorno y el repositorio, y después ejecuta las etapas en orden. No te detengas después de redactar un plan: implementa y valida todo lo que sea posible en el entorno disponible.

Si encuentras un bloqueo, resuélvelo cuando sea seguro y esté dentro del alcance. Si no puedes resolverlo, documenta el error exacto, su causa probable, lo que intentaste y la acción concreta necesaria para continuar.

No inventes resultados de comandos ni afirmes que una instalación, prueba o análisis se completó sin evidencia.

Prioriza la simplicidad, la mantenibilidad, la compatibilidad multiplataforma y la mínima deuda técnica.

Al finalizar, deja el repositorio en un estado coherente y prepara `docs/CONTINUIDAD_CLAUDE.md` para que otra sesión pueda retomar el trabajo inmediatamente.
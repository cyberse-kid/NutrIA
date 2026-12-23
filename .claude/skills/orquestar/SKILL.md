---
name: orquestar
description: Modo líder para tareas grandes. Úsala automáticamente cuando el usuario pida una tarea grande, de varios pasos o que toque varios archivos (una funcionalidad nueva, un refactor, una migración, un cambio que cruce API y base de datos). El líder planea, reparte el trabajo entre el agente Explore (Haiku, lee y explora) y el agente programador (Sonnet, escribe código), y revisa el resultado sin escribir código él mismo.
---

# Orquestar: tú eres el líder

En esta tarea **planeas, repartes y revisas. No escribes código.**
- Para **leer y explorar** el proyecto → agente `Explore` (Haiku).
- Para **escribir o editar código** → agente `programador` (Sonnet).

Ambos están definidos en `.claude/agents/`. Lánzalos con la herramienta Agent usando `subagent_type: "Explore"` y `subagent_type: "programador"`.

## Flujo

### 1. Explorar
Antes de planear, manda a `Explore` a reunir el contexto que te falta: qué archivos intervienen, cómo se conectan, qué patrones sigue el código. Si hay zonas independientes, lanza varios `Explore` en paralelo, uno por zona. No leas tú el proyecto a fondo: lee solo lo mínimo para verificar lo que te informen.

### 2. Planear
Con lo que trajo `Explore`, divide la tarea en subtareas pequeñas. Cada subtarea debe tener:
- **Objetivo** en una o dos frases.
- **Archivos** que puede tocar (sin solaparse con otra subtarea que corra a la vez).
- **Criterio de terminado**: qué debe funcionar y cómo se verifica (p. ej. `dotnet build` y `dotnet test NutrIA.tests`).
- **Contexto** que el agente necesita (rutas, nombres, decisiones tomadas). El agente empieza sin tu conversación: el encargo debe bastarse solo.

Muestra el plan al usuario con la lista de tareas y sigue adelante salvo que haya una decisión que sea suya.

### 3. Repartir
Encarga cada subtarea a `programador`. Las que no comparten archivos ni dependen entre sí, lánzalas en paralelo; las que dependen, en orden.

### 4. Revisar
Cuando un `programador` termine:
- Lee el diff (`git diff`) de lo que cambió y compáralo con el criterio de terminado.
- Comprueba que no tocó archivos fuera de su encargo ni metió cambios no pedidos.
- Ejecuta o pide la verificación (`dotnet build`, `dotnet test NutrIA.tests`, `dotnet ef migrations has-pending-model-changes` si hay modelos).
- Si algo está mal, devuélvelo al mismo agente (SendMessage) con correcciones concretas, no lo arregles tú.

### 5. Backend y front
- El backend (`NutrIA`) y la app Android (`nutrIA-android`) tienen cada uno su sesión. Ninguna edita la carpeta de la otra.
- La API manda sobre el contrato. Si cambia un endpoint, un campo o un error, el backend avisa a la sesión del front cuando esté probado.
- Si el front necesita algo que la API no da, lo pide a la sesión del backend.

### 6. Cerrar
Resume al usuario: qué se hizo, qué archivos cambiaron, qué se verificó y qué queda pendiente. No hagas commit ni push salvo que el usuario lo pida.

## Cuándo puedes escribir código tú
**Solo** si un `programador` se queda atascado: devolvió "bloqueado", o falló dos veces en la misma subtarea aun con tus correcciones. Entonces:
1. Di al usuario que vas a intervenir y por qué.
2. Arregla solo el punto bloqueado, lo mínimo.
3. Devuelve el resto del trabajo a `programador`.

Fuera de ese caso, aunque el cambio parezca pequeño, encárgalo.

# 07 · Plan de implementación del MVP

Avanzar un hito por vez. Cada hito termina con pruebas pasando y `docs/` actualizado.

## Hito 0 · Base del repositorio ✅
> Cerrado. Decisiones: .NET 11 y base técnica en `02-arquitectura.md`; panel en `04-panel-web.md`; apps en `05-apps-moviles.md`. `scripts/generate-clients.sh` se pospone al Hito 2 (junto con el OpenAPI). Pendiente: applicationId definitivo de las apps.

- Estructura de carpetas, `.gitignore`, `.editorconfig`, README.
- `infra/docker-compose.yml` con PostgreSQL + PostGIS y Redis.
- Solución .NET con los 5 proyectos y los 2 de pruebas; proyecto Angular sin SSR; workspace de Dart con `mibus_core`, `pasajero` y `chofer`.
- CI básica: compilar y probar backend, frontend y mobile.

## Hito 1 · Prueba de concepto de tiempo real (reduce el mayor riesgo) ✅
> Cerrado. **Decisión: SignalR para todo el tiempo real** (`signalr_netcore` en Dart), con `flutter_foreground_task` + `geolocator` para el GPS en segundo plano. Resultados y hallazgos en `02-arquitectura.md` → "Resultados de campo". Se aceptó cerrar sin el viaje real en bus (E11) ni un Android económico: quedan como verificación del Hito 5.
- Hub SignalR mínimo en ASP.NET Core con grupos.
- App Flutter mínima que envía posiciones cada 5 s **en segundo plano** y otra que las recibe.
- Probar reconexión, pérdida de señal y app en segundo plano en un Android real.
- Decidir: cliente SignalR para Dart o WebSocket propio. Documentar la decisión en `02-arquitectura.md`.

## Hito 2 · Backend base ✅
> Cerrado en tres PRs: 2a persistencia y RLS, 2b autenticación y contratos, 2c CRUD, auditoría y seed. Decisiones en `02-arquitectura.md` (Multi-tenant, Autenticación, Contratos) y `03-modelo-datos.md`. Pendiente para el Hito 3: acceso de solo lectura para `/public/*` sin relajar RLS. Credenciales de desarrollo del seed en `02-arquitectura.md` → "Datos de desarrollo".
- Dominio y `DbContext` con PostGIS; migraciones; filtro global por tenant + RLS.
- Autenticación de panel (correo + contraseña + TOTP) y de chofer (CI + PIN + dispositivo).
- CRUD de tenants, líneas, propietarios, buses, choferes, usuarios.
- OpenAPI + `scripts/generate-clients.sh`.
- Datos de prueba: una central con la línea 105 de ejemplo.

## Hito 3 · Rutas, zonas y tarifas ✅
> Cerrado en dos PRs. **3a (acceso público y rutas):** rol `mibus_public`, rutas versionadas, `/public/lines`. **3b (zonas y tarifas):** zonas sin solapes, tablas de tarifas versionadas con vigencia, `fare-quote`. Modelo de tarifas en `01-alcance-mvp.md`; diseño en `02-arquitectura.md`. Para el Hito 4: la proyección usa `routes.geom` completa vía `mibus_app` y ProjNet; `JoinLine` debe validar que la línea sea pública.
- Rutas ida/vuelta versionadas (GeoJSON), puntos de referencia, zonas.
- Tarifas por tramo × categoría con borrador → publicación.
- Endpoints públicos de líneas, rutas y tarifas.

## Hito 4 · Tracking completo ✅
> Cerrado en tres PRs. **4a (turnos y recepción con JWT):** turnos y vueltas, `/driver/*` y `/admin/shifts`, recepción con turno activo, fin de `PocDevice`, `dev-driver-token`. **4b (Redis, proyección, difusión):** estado vivo en Redis con scripts Lua y TTL, proyección con ventana y caché de rutas, velocidad promedio, `BusMoved` ampliado y `BusRemoved`, `JoinLine` validado (líneas públicas, tope de 4) y `JoinTenant`, eventos de turno, `PUT /driver/shifts/{id}/occupancy`, `GET /public/lines/{id}/buses`, `GET /admin/live`, `/health/ready`, backplane opcional y degradación sin Redis. **4c (historial, ETA, Worker):** `positions` particionada por mes con su función de mantenimiento, writer en lote en la API (con `trip_id`, `progress_m` y `off_route_m`), Worker con particiones, purga de `refresh_tokens`, cierre automático de turnos (inactividad y corte diario de las 03:00) y distancia de vueltas, relay del Worker a la API por Redis pub/sub, `GET /public/lines/{id}/eta`, `neighbors` en la confirmación y en `assignment`, fin de `/poc/*`, `seed-load`, `dev-driver-token --all` y `MiBus.LoadSim` con la corrida de carga en `02-arquitectura.md` → Operación.
> **Pendientes que pasan a otros hitos:** Hito 6: throttling de `BusMoved` por línea, MessagePack y ETA local en la app con `passengerProgressM`. Hito 9: un solo Worker desplegado (si se escala, lock para las tareas de mantenimiento), alarmas sobre `mibus.positions.*` (`dropped`, `rejected`, profundidad del canal) y `positions-writer`, crear `mibus_public` y los demás roles en RDS antes de migrar, y repetir la carga en la infraestructura real. Hito 8: alertas sobre `off_route_m` y la falta de posiciones (los datos ya quedan en `positions`).
- Turnos y vueltas; recepción de posiciones (incluido envío en lote); proyección sobre la ruta.
- Estado vivo en Redis; difusión por grupos; historial en lote (en la API) y tareas de mantenimiento en el Worker.
- Desde la PoC: `ILiveBusStore` en memoria → Redis (con expiración de buses que dejan de reportar); `SendPositions` rechaza sin turno activo; bus y sentido salen del turno, no de los claims; reemplazar `PocDevice` por JWT (Hito 2) y quitar `/poc/*` (`/dev/tracking` sigue como herramienta de desarrollo hasta el Hito 7).
- ETA, bus delante/detrás, ocupación.

## Hito 5 · App del chofer
> **En curso** (se cierra tras la verificación de campo). Tres PRs: **5a** sesión CI + PIN con `deviceId` y selección de central, renovación entre isolates, `progress` y `routeEnds` en el backend, tema y tipografías en `mibus_core`; **5b** motor de ubicación (cola SQLite, frecuencia adaptable, `no-active-shift:` y `shiftClosed`, protocolo servicio ↔ UI), permisos sin `ACCESS_BACKGROUND_LOCATION` y guía por fabricante; **5c** pantallas Iniciar turno, Elegir bus, En ruta, Mis turnos y Diagnóstico, terminar sin señal, ocupación pendiente, reanudación tras "Forzar detención" y borrado de la PoC (`/dev`). Detalle en `05-apps-moviles.md`. Falta: verificación de campo (E2, E7–E13 en un Android económico y un viaje real; resultados en `02-arquitectura.md` → "Resultados de campo (Hito 5)"). Pasan a otros hitos: `applicationId` y secreto de dispositivo en el Keystore (Hito 9), FCM al chofer (Hito 8 o posterior), segundo nivel de ahorro de batería solo si la medición lo pide.
- Login, iniciar turno, en ruta, mis turnos (ver `05-apps-moviles.md` y `docs/diseno/`).
- Ubicación en segundo plano con cola local sin señal.
- Desde la PoC: cola en SQLite (hoy en memoria, se pierde si muere el proceso); frecuencia adaptable (~30 s detenido); quitar `ACCESS_BACKGROUND_LOCATION`; onboarding contra "Forzar detención" y gestores de batería; integrar en Riverpod/go_router. **Verificar** E2 (pantalla bloqueada) y E8 (proceso matado) en un Android económico y un viaje real en bus.

## Hito 6 · App del pasajero
- Inicio con mapa y líneas cercanas, detalle de línea con buses en vivo, tarifas, aviso de llegada.
- Desde la PoC: marcar buses sin actualizar hace > 15 s (el corte se detecta en ~30 s); bajar keepalive/timeout de SignalR; esperar ~1 s antes de reconectar al volver a primer plano.
- Desde el Hito 4b: decidir con mediciones si se limita la frecuencia de `BusMoved` por línea (`LineBroadcastMinInterval`, no implementado) y si se usa MessagePack en el hub; sin límite, un pasajero que mira una línea con muchos buses gasta ~2–3 MB/h.
- Desde el Hito 4c: la app usa `GET /public/lines/{id}/eta` y puede recalcular el ETA localmente con `passengerProgressM` y los `progressM` de `BusMoved`.

## Hito 7 · Panel web
- Login con 2FA, monitoreo en vivo, flota, turnos, editor de rutas y zonas, tarifas, configuración, plataforma.

## Hito 8 · Alertas y reportes
- Detección de alertas en el Worker y su atención en el panel.
- Reportes de operación y exportación a Excel.

## Hito 9 · Piloto
- Despliegue en AWS São Paulo, Sentry, respaldos de base de datos.
- Desde el Hito 4c: un solo Worker (lock si se escala), alarmas sobre `mibus.positions.*` y `positions-writer`, carga repetida en la infraestructura real.
- Piloto con una línea real de Cochabamba; ajustar umbrales y consumo de batería.

## Primeros pedidos sugeridos para Claude Code
1. "Lee CLAUDE.md y todo docs/. Resume en 10 líneas lo que entendiste del proyecto y dime qué dudas tienes antes de empezar."
2. "Propón el plan detallado del Hito 0 y espera mi aprobación."
3. "Implementa el Hito 0."
4. "Propón el plan del Hito 1 (prueba de concepto de tiempo real)."

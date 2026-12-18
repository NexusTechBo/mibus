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
- Desde la PoC: `ILiveBusStore` en memoria → Redis (con expiración de buses que dejan de reportar); `SendPositions` rechaza sin turno activo; bus y sentido salen del turno, no de los claims; reemplazar `PocDevice` por JWT (Hito 2) y quitar `/poc/*` (`/dev/tracking` siguió como herramienta de desarrollo hasta el Hito 7b, que la reemplazó por Monitoreo).
- ETA, bus delante/detrás, ocupación.

## Hito 5 · App del chofer ✅
> Cerrado sin la verificación de campo (decisión del 2026-12-10): pasa al Hito 9 como requisito antes de entregar la app a los choferes del piloto. Tres PRs: **5a** sesión CI + PIN con `deviceId` y selección de central, renovación entre isolates, `progress` y `routeEnds` en el backend, tema y tipografías en `mibus_core`; **5b** motor de ubicación (cola SQLite, frecuencia adaptable, `no-active-shift:` y `shiftClosed`, protocolo servicio ↔ UI), permisos sin `ACCESS_BACKGROUND_LOCATION` y guía por fabricante; **5c** pantallas Iniciar turno, Elegir bus, En ruta, Mis turnos y Diagnóstico, terminar sin señal, ocupación pendiente, reanudación tras "Forzar detención" y borrado de la PoC (`/dev`). Detalle en `05-apps-moviles.md`. Pasan a otros hitos: `applicationId` y secreto de dispositivo en el Keystore (Hito 9), FCM al chofer (Hito 8 o posterior), verificación de campo y segundo nivel de ahorro de batería solo si la medición lo pide (Hito 9).
- Login, iniciar turno, en ruta, mis turnos (ver `05-apps-moviles.md` y `docs/diseno/`).
- Ubicación en segundo plano con cola local sin señal.
- Desde la PoC: cola en SQLite (hoy en memoria, se pierde si muere el proceso); frecuencia adaptable (~30 s detenido); quitar `ACCESS_BACKGROUND_LOCATION`; onboarding contra "Forzar detención" y gestores de batería; integrar en Riverpod/go_router. **Verificar** E2 (pantalla bloqueada) y E8 (proceso matado) en un Android económico y un viaje real en bus.

## Hito 6 · App del pasajero ✅
> Tres PRs: **6a** contratos (`/public/arrivals`, `fromName`/`toName`, `routeId` en `BusMoved`), medición del consumo del pasajero, base de la app y prueba de `maplibre_gl`; **6b** Inicio y Detalle de línea en vivo con `LineBusMoved`; **6c** Tarifas con frecuencia estimada, aviso de llegada local, Líneas y favoritos (Casa y Trabajo), Acerca de y prueba de integración en Android. Detalle en `05-apps-moviles.md`. Pasan al Hito 9: verificación de campo del pasajero, prueba en un iPhone real (hoy iOS solo se compila en la CI), `applicationId` definitivo y PMTiles propios en lugar de OpenFreeMap.
- Inicio con mapa y líneas cercanas, detalle de línea con buses en vivo, tarifas, aviso de llegada.
- Desde la PoC: marcar buses sin actualizar hace > 15 s (el corte se detecta en ~30 s); bajar keepalive/timeout de SignalR; esperar ~1 s antes de reconectar al volver a primer plano.
- Desde el Hito 4b (decidido en 6a con mediciones, ver `docs/02` → Operación → Consumo del pasajero): `Tracking:LineBroadcastMinInterval` en 10 s por defecto, coordenadas a 5 decimales, sin MessagePack (−20 %) ni permessage-deflate (sin API en SignalR). Con 15 buses en un sentido el pasajero gasta ~2,4 MB/h (objetivo ≤ 2 MB/h): en el 6b los grupos `line:` reciben `LineBusMoved` (sin `lineId`, `direction`, `plate`, `routeLengthM` ni nulos): medido **1,69 MB/h**, dentro del objetivo.
- Desde el Hito 4c: la app usa `GET /public/lines/{id}/eta` y puede recalcular el ETA localmente con `passengerProgressM` y los `progressM` de `BusMoved`.

## Hito 7 · Panel web ✅
> **Cerrado en siete PRs:** **7a** base del panel y sesión (Tailwind con los tokens, layout por rol, guards, selector de línea, login con 2FA, Mi cuenta, renovación con reloj relativo y coordinación entre pestañas) con el contrato C1 (`sessionExpiresAt` y `sessionExpiresInSeconds` en `MeResponse` y `RefreshResponse`); **7b** monitoreo en vivo; **7c** flota y turnos (contratos C3 y C4; buses, choferes con PIN mostrado una vez y licencias por vencer, propietarios, turnos con filtros, vueltas, recorrido, abrir turno y cierre forzado); **7d** configuración y plataforma (contratos C5 `version` en líneas, usuarios y centrales, C6 último TenantAdmin sin carrera y C7 restablecer el acceso de un admin desde la plataforma; en el panel, tarjeta de la central, primeros pasos como checklist en lugar de asistente, líneas con color y activar/desactivar, usuarios con contraseña temporal mostrada una vez en `OneTimeSecretDialog`, centrales con alta, identificador sugerido, renombrar, suspender y administradores, y Monitoreo sin líneas que lleva a primeros pasos; los umbrales de alertas pasan al Hito 8); **7e** tarifas (contratos C8 `rowVersion` en editar, publicar y eliminar, y C9 `publishedByName`; en el panel, vista general con vigente, programada, borrador e historial, nueva versión con "Copiar de", retirar la programada, editor del borrador por filas de tramo con zonas como chips, montos en Bs, descuentos, vigencia en hora de La Paz, vista del pasajero, combinación por celda ante conflictos y guard de cambios sin guardar, y diálogo de publicación con los cambios de la General frente a la vigente; el operador ve todo en solo lectura); **7f** zonas tarifarias con Terra Draw (contrato C10 `version` en zonas, con la versión de la zona y `zoneId` en el 422 de solape; pestañas Recorridos | Zonas, mapa y lista con filtro, dibujar con *snapping* hacia las zonas vecinas, importar KML/GeoJSON, editar con combinación ante conflictos, solape y vértices inválidos marcados en el mapa, archivar, solo lectura bajo 1024 px que conserva los cambios; base de dibujo `DrawController` y `shared/geo` para el 7g); **7g** recorridos de las rutas (contratos C11 `rowVersion` en editar, publicar y eliminar rutas, con `PublishRouteRequest` y `FOR UPDATE`, y C12 `publishedByName`; C13 parches de seguridad: paquetes `Microsoft.*` en 11.0.1, SDK 11.0.101, `Microsoft.Bcl.Cryptography` fijado con *pinning* transitivo y `css-what` 8.1.0 en el panel; en el panel, vista general por línea y sentido con historial y nueva versión, recorrido nuevo dibujado, importado o desde el otro sentido invertido, editor con Terra Draw solo para la línea (sin *snapping*; el otro sentido se ve como guía), puntos de referencia ubicados con un clic e insertados según el recorrido, importar GPX/KML/GeoJSON o una vuelta grabada con simplificación y recortes, avisos del cliente, combinación ante conflictos, diálogo de publicación y solo lectura bajo 1024 px). Detalle en `04-panel-web.md`. Pasan al Hito 9: KMZ, deshacer y edición por teclado punto a punto (si el piloto los pide).
- Login con 2FA, monitoreo en vivo, flota, turnos, editor de rutas y zonas, tarifas, configuración, plataforma.

## Hito 8 · Alertas y reportes
> Cuatro PRs: **8a** detección de alertas en el Worker y su API (✅); **8b** alertas en el panel y **8c** métricas de vueltas y reportes en el backend, en paralelo; **8d** reportes en el panel.
- Detección de alertas en el Worker y su atención en el panel.
- Reportes de operación y exportación a Excel.
- **8c (backend):** el Worker mide además el recorrido cubierto, si la vuelta es completa (≥ 80 %) y su paso por el punto medio (migración `TripMetrics`, `TripMetricsJob`); `GET /admin/reports/operations`, `/operations/export` (.xlsx con DocumentFormat.OpenXml) y `/today` calculados al momento, sin agregados (periodo de hasta 92 días, día de La Paz, frecuencia por franja con la mediana); `seed-history --days N` para ver los reportes con datos en desarrollo. Detalle en `02-arquitectura.md` → Reportes. La migración `TripMetrics` se aplica a la base local con aprobación del usuario.

## Hito 9 · Piloto
- **Despliegue en Railway** (decisión del usuario del 2026-12-17, en lugar de AWS São Paulo para el piloto): `MiBus.Api` y `MiBus.Worker` como servicios Docker; PostgreSQL con imagen propia `postgis/postgis` (la misma de `infra/docker-compose.yml`) para tener superusuario y crear los roles de RLS (`mibus_app`, `mibus_migrator`, `mibus_platform`, `mibus_public`) como en `infra/postgres/init/`, con volumen, respaldos del volumen y recuperación a un punto en el tiempo (PITR); Redis nativo de Railway (red privada, contraseña; ver "Redis en producción" en `02-arquitectura.md`); el panel como sitio estático. Sentry y respaldos verificados (restaurar uno de prueba).
  - **A resolver antes del piloto:** Railway no tiene región en Sudamérica → medir en campo la latencia desde Cochabamba (chofer y pasajero) contra la región elegida; el Postgres con PostGIS propio no tiene alta disponibilidad (un solo contenedor con volumen: definir cuánto tiempo de caída y pérdida de datos se acepta y probar la restauración); los datos quedan fuera de Sudamérica (informar a la central); estimar el costo por uso (CPU, memoria, egreso y volumen) con la carga del piloto.
  - Migrar más adelante a AWS São Paulo (sa-east-1) sigue siendo posible sin cambios de código: solo cambian las cadenas de conexión, los roles se crean igual y Redis pasa a ElastiCache.
- Desde el Hito 4c: un solo Worker (lock si se escala), alarmas sobre `mibus.positions.*` y `positions-writer`, carga repetida en la infraestructura real.
- Desde el Hito 7g: verificación de paquetes vulnerables en la CI (hoy los avisos NU1901–NU1904 no fallan el build; agregar `dotnet list package --vulnerable --include-transitive` y `npm audit` como pasos que fallen), imágenes de despliegue con el runtime 11.0.1 (o el parche vigente) y, en el editor de rutas, importar KMZ, deshacer y edición por teclado punto a punto si el piloto lo pide.
- Piloto con una línea real de Cochabamba; ajustar umbrales y consumo de batería.
- Desde el Hito 6: verificación de campo de la app del pasajero (datos móviles reales, consumo ≤ 2 MB/h, aviso de llegada con la pantalla bloqueada), prueba en un iPhone real, `applicationId` de ambas apps y mapa con PMTiles propios.
- **Verificación de campo de la app del chofer (desde los Hitos 1 y 5), antes de entregarla a los choferes del piloto.** Equipos: un Android económico de 3–4 GB de RAM con Android 12–15 y gestor de batería agresivo (Tecno/Infinix, Xiaomi Redmi o Samsung Galaxy A0x) y el Pixel como referencia; build `profile` o `release`, datos móviles y onboarding completo como lo haría un chofer. Resultados en `02-arquitectura.md` → "Resultados de campo (piloto)".

| Escenario | Cómo | Pasa si |
|---|---|---|
| **E2** pantalla bloqueada + datos móviles, ≥ 30 min, con tramos detenido | Pantalla apagada en el bolsillo o en el soporte | ≥ 98 % de las posiciones esperadas (5 s en movimiento, 30 s detenido) en `positions`; sin huecos > 60 s salvo sin cobertura, y esos llegan después por la cola |
| **E7** cerrar desde recientes y con el limpiador del fabricante | Deslizar la app; botón "limpiar" del fabricante | Sigue enviando o, si el fabricante la mata, se cumple E8 |
| **E8** proceso matado por el sistema | `adb shell kill <pid>` y presión de memoria | El servicio vuelve en ≤ 30 s con sesión nueva, sin `ACCESS_BACKGROUND_LOCATION`; lo encolado antes de morir llega (sin huecos de `seq`) |
| **E9** "Forzar detención" | Ajustes → Forzar detención; abrir la app | La app detecta el turno activo, reinicia el servicio y avisa |
| **E10** GPS apagado a mitad de turno | Apagar la ubicación del sistema 2 min | Notificación "Enciende el GPS" y estado `gpsOff`; al encender vuelve a enviar solo |
| **E12** ubicación aproximada | Conceder solo "aproximada" | El onboarding lo detecta y pide la precisa |
| **E13** token vencido con el hub abierto | Turno ≥ 45 min con un corte de señal ≥ 20 min | El hub reconecta con token renovado sin perder lotes ni cerrar la sesión |
| **E11** viaje real en bus | Ida y vuelta completas de una línea real (≥ 60 min), con cambio de sentido, marcas de ocupación y pantalla apagada casi todo el tiempo | E2 cumplido en todo el viaje; latencia `received_at − recorded_at` p95 < 10 s con señal; datos ≤ 1 MB/h; batería ≤ 5 %/h en el equipo económico; ningún cierre de sesión |

  Métricas con la consulta de `02-arquitectura.md` → "Métricas de campo" (umbral de huecos de 35 s, separando en movimiento y detenido por `speed_kmh`) y los contadores de la pantalla Diagnóstico. Si en E11 el bus parado en la terminal gasta más de ~5 %/h, se agrega el segundo nivel de ahorro de batería (GPS a 15 s tras 3 min detenido).

## Primeros pedidos sugeridos para Claude Code
1. "Lee CLAUDE.md y todo docs/. Resume en 10 líneas lo que entendiste del proyecto y dime qué dudas tienes antes de empezar."
2. "Propón el plan detallado del Hito 0 y espera mi aprobación."
3. "Implementa el Hito 0."
4. "Propón el plan del Hito 1 (prueba de concepto de tiempo real)."

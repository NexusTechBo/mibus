# 05 · Apps móviles (Flutter)

## Organización
```
mobile/
├─ pubspec.yaml            workspace de Dart (pasajero, chofer, packages/mibus_core)
├─ packages/mibus_core/    modelos, cliente API generado, cliente de tiempo real,
│                          tema (colores, tipografías), widgets: mapa, pill de ocupación, tarjeta de línea
├─ pasajero/               Android + iOS
└─ chofer/                 solo Android
```
- Estado: Riverpod. Navegación: go_router. Mapas: `maplibre_gl` con estilo basado en OpenStreetMap.
- Dos apps separadas porque el chofer necesita **ubicación en segundo plano** (servicio en primer plano de tipo `location`), que Google Play revisa estrictamente. La app del pasajero **no** debe declarar permisos de ubicación en segundo plano.
- La app del chofer se distribuye de forma privada (canal cerrado de Google Play o instalación directa).

### Base técnica (Hito 0)
- **Workspace nativo de pub** (no Melos): `mobile/pubspec.yaml` con `workspace:` y `resolution: workspace` en cada miembro; un solo `mobile/pubspec.lock`.
- Flutter 3.50.1 / Dart 3.14. `mobile/analysis_options.yaml` común: `flutter_lints` + `strict-casts`, `strict-inference`, `strict-raw-types`.
- Material se importa desde **`package:material_ui/material_ui.dart`** (el Material oficial separado del framework desde Flutter 3.47), no desde `package:flutter/material.dart`. Sin `cupertino_icons`.
- Paquetes Dart: `mibus_pasajero`, `mibus_chofer`, `mibus_core`. Nombre visible: "MiBus" y "MiBus Chofer".
- Dinero: `formatBs(int cents)` de `mibus_core` es la única forma de mostrar montos (`Bs 1.234,56`; negativos `-Bs 3,00`).
- `mibus_core/lib/api/` lo genera `scripts/generate-clients.sh` con `swagger_parser` (Retrofit + `json_serializable` sobre `dio`); no editar a mano. Se importa con `package:mibus_core/api.dart` (separado de `mibus_core.dart` para no mezclar nombres generados) y se crea con `MiBusApi(dio)` (`.auth`, `.driverAuth`). Excluido de los lints; los `*.g.dart` se commitean. Las fechas llegan como `DateTime` UTC. La app del chofer sigue con `MIBUS_DEVICE_TOKEN` hasta tener pantalla de login (Hito 5).
- ⚠️ **Pendiente antes de publicar:** el applicationId / bundle id es provisional (`com.example.mibus_pasajero`, `com.example.mibus_chofer`; iOS `com.example.mibusPasajero`). No se puede cambiar después de publicar; Google Play rechaza `com.example`, así que hay que definirlo antes de la primera subida.

## App del pasajero
Uso anónimo. Favoritos (líneas, lugares "Casa"/"Trabajo") guardados en el celular.

| Pantalla | Contenido |
|---|---|
| Inicio (mapa) | Buscador "¿A dónde vas?" (en el MVP filtra líneas por nombre/lugar), accesos rápidos, mapa con tu ubicación y buses cercanos, hoja inferior "Líneas cerca de ti" con ETA, distancia, sentido y ocupación |
| Detalle de línea | Selector Ida/Vuelta; próximos buses hacia ti (minutos, interno, placa, distancia, ocupación); "Avisarme cuando falten 3 min"; recorrido con puntos de referencia y tu posición; nota "sin paradas fijas" |
| Tarifas | Tabla tramo × categoría de la línea; horario y frecuencia actual; "El pasaje se paga al chofer al subir" |

- Ubicación del pasajero: solo "mientras se usa la app".
- Suscripción en tiempo real al grupo `line:{id}:{dir}` solo de la línea que está mirando; desuscribirse al salir.
- "Avisarme": en el MVP, notificación local mientras la app está abierta o en segundo plano reciente; push del servidor en una versión posterior.
- Bajo consumo de datos: estilo de mapa liviano, sin refrescos innecesarios.

## App del chofer
| Pantalla | Contenido |
|---|---|
| Login | CI + PIN (6 dígitos generado por la central). El primer login vincula el celular (`deviceId`, un UUID que la app genera al instalarse y guarda); un celular puede servir a varios choferes. Si el CI existe en varias centrales, elegir la central. Tokens en `flutter_secure_storage`; el refresh tiene 2 min de gracia ante respuestas perdidas. Cliente generado en `mibus_core/lib/api/` (Retrofit sobre `dio`) |
| Iniciar turno | Bus asignado (interno, placa) con opción de cambiar; sentido de salida (Ida/Vuelta); checks de GPS, datos y batería; botón grande "Iniciar turno" |
| En ruta | Estado y duración del turno; sentido actual, avance del recorrido y número de vuelta; bus delante / bus detrás con minutos; 3 botones grandes de ocupación; "Llegué a [destino] · iniciar [otro sentido]"; indicador "Compartiendo ubicación"; "Terminar" |
| Mis turnos | Resumen de hoy (vueltas, horas, km), semana, turnos anteriores |

### Ubicación en segundo plano
- Librería (Hito 1, en validación de campo): **`flutter_foreground_task` + `geolocator`**, con servicio en primer plano de tipo `location`; el GPS corre en el isolate del servicio (`chofer/lib/src/tracking/`). Plan B: `flutter_background_geolocation` (Transistor, licencia de pago en Android release). Si el stream de GPS falla o pasa 30 s sin lecturas, se reinicia.
- Servicio en primer plano con notificación persistente "MiBus está compartiendo tu ubicación" mientras el turno está activo. **Al terminar el turno se detiene todo envío.**
- Frecuencia: ~5 s en movimiento, ~30 s detenido; filtrar posiciones con precisión > 50 m.
- **Sin señal:** guardar posiciones en una cola local y enviarlas en lote al reconectar. En la PoC (Hito 1) la cola es en memoria (tope 720); en el Hito 5 pasa a SQLite para sobrevivir a que el sistema mate el proceso. Detalle de cola, lotes y errores en `02-arquitectura.md`.
- Pedir permisos en orden: ubicación ("mientras se usa") → notificaciones → excluir de optimización de batería, explicando cada paso. **No hace falta "permitir todo el tiempo"** (`ACCESS_BACKGROUND_LOCATION`): en el Hito 1 el servicio siguió enviando con la pantalla bloqueada, en deep doze, al cerrar la app desde recientes y tras ser matado por el sistema. En el Hito 5 se quita del manifest y del flujo, salvo que un Android económico demuestre lo contrario.
- Notificación persistente de la PoC: "Última posición hace N s · Pendientes: N", actualizada cada ~15 s.
- **Pruebas de campo (PoC):** el chofer escribe un CSV por sesión que se saca con `adb pull /sdcard/Android/data/com.example.mibus_chofer/files/poc/`.
- **Tiempo real (Hito 4b):** `BusMoved` de `mibus_core/lib/src/realtime/` gana campos opcionales `internalNumber`, `plate`, `progressM`, `routeLengthM`, `avgSpeedKmh` y `occupancy` (enum `Empty`/`Seats`/`Full`; `null` = sin dato reciente, más de 20 min); un servidor viejo que no los manda sigue funcionando. Nuevo evento `BusRemoved {busId, lineId, direction, reason: DirectionChanged|ShiftEnded}` (`LiveFeed.busRemoved`): la app saca el bus de esa línea y sentido. `JoinLine` puede fallar con `line-not-found:` (línea no pública; una línea recién activada tarda hasta 60 s en estar disponible), `too-many-lines:` (más de 4 grupos de línea por conexión) o `too-many-attempts:` (20 líneas inexistentes en la misma conexión; el servidor cierra la conexión). Para pantallas sin hub: `GET /public/lines/{id}/buses?dir=` (cliente generado), con 503 `live-unavailable` si la ubicación en vivo no está disponible.
- **Bus delante/detrás (Hito 4c, para la pantalla "En ruta" del Hito 5):** la confirmación de `SendPositions` trae `neighbors {ahead, behind, computedAt}` (aditivo: `PositionBatchResult` de `mibus_core/lib/src/realtime/` lo lee como opcional). `ahead`/`behind` = `{busId, internalNumber, gapM, gapMinutes}` o `null` si no hay otro bus de la misma ruta y sentido que haya reportado en los últimos 2 min; `neighbors` es `null` sin turno activo, sin avance sobre la ruta o sin Redis. El servidor lo recalcula como máximo cada 10 s por bus. `GET /driver/me/assignment` devuelve lo mismo (`neighbors`) para pintar la pantalla al abrirla.
- **ETA del pasajero (para el Hito 6):** `GET /public/lines/{id}/eta?dir=&lat=&lng=` (cliente generado) devuelve hasta 5 buses que vienen hacia el pasajero con `distanceM`, `etaSeconds`, `occupancy` y la proyección del pasajero sobre la ruta (`passengerProgressM`, `distanceToRouteM`, `farFromRoute` si está a más de 500 m). Con `passengerProgressM` y los `progressM` de `BusMoved` la app puede recalcular el ETA localmente entre consultas (decisión del Hito 6).
- **Ocupación del chofer (para el Hito 5):** los 3 botones llaman a `PUT /driver/shifts/{id}/occupancy` con `{ "level": "Empty" | "Seats" | "Full" }` (204; 409 `shift-closed` si el turno terminó). `GET /driver/shifts/{id}` y el turno activo devuelven `occupancy {level, reportedAt}` con la última marca. Sin señal, la app reintenta la última marca al reconectar (no hace falta encolar todas).
- Configuración por `--dart-define`: `MIBUS_API_URL` (en `mibus_core`, por defecto `http://10.0.2.2:5080`), y en el chofer `MIBUS_DEVICE_TOKEN=<jwt>`: hasta el Hito 5 es el JWT de `dev-driver-token` (ver `02-arquitectura.md`), con un turno abierto. La app debe descartar los lotes con `no-active-shift:` y pedir "inicie turno"; al iniciar, un 409 `bus-in-shift` se confirma reenviando con `takeover: true`. El chofer envía siempre por SignalR (decisión del Hito 1; ver `02-arquitectura.md`).

### Diseño para el chofer
- Fondo claro y alto contraste (se usa bajo el sol); textos y botones grandes (mínimo 48 dp, idealmente 64+).
- Mínimas interacciones mientras conduce: un toque por acción, sin formularios.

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
- Dos apps separadas porque el chofer necesita **ubicación en segundo plano** ("permitir todo el tiempo"), que Google Play revisa estrictamente. La app del pasajero **no** debe declarar ese permiso.
- La app del chofer se distribuye de forma privada (canal cerrado de Google Play o instalación directa).

### Base técnica (Hito 0)
- **Workspace nativo de pub** (no Melos): `mobile/pubspec.yaml` con `workspace:` y `resolution: workspace` en cada miembro; un solo `mobile/pubspec.lock`.
- Flutter 3.50.1 / Dart 3.14. `mobile/analysis_options.yaml` común: `flutter_lints` + `strict-casts`, `strict-inference`, `strict-raw-types`.
- Material se importa desde **`package:material_ui/material_ui.dart`** (el Material oficial separado del framework desde Flutter 3.47), no desde `package:flutter/material.dart`. Sin `cupertino_icons`.
- Paquetes Dart: `mibus_pasajero`, `mibus_chofer`, `mibus_core`. Nombre visible: "MiBus" y "MiBus Chofer".
- Dinero: `formatBs(int cents)` de `mibus_core` es la única forma de mostrar montos (`Bs 1.234,56`; negativos `-Bs 3,00`).
- `mibus_core/lib/api/` lo genera `scripts/generate-clients.sh` (Hito 2); no editar a mano.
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
| Login | CI + PIN; el dispositivo queda vinculado |
| Iniciar turno | Bus asignado (interno, placa) con opción de cambiar; sentido de salida (Ida/Vuelta); checks de GPS, datos y batería; botón grande "Iniciar turno" |
| En ruta | Estado y duración del turno; sentido actual, avance del recorrido y número de vuelta; bus delante / bus detrás con minutos; 3 botones grandes de ocupación; "Llegué a [destino] · iniciar [otro sentido]"; indicador "Compartiendo ubicación"; "Terminar" |
| Mis turnos | Resumen de hoy (vueltas, horas, km), semana, turnos anteriores |

### Ubicación en segundo plano
- Librería: `flutter_background_geolocation` (requiere licencia de pago para Android en producción) o alternativa con servicio en primer plano propio. Decidir en el hito de la app del chofer.
- Servicio en primer plano con notificación persistente "MiBus está compartiendo tu ubicación" mientras el turno está activo. **Al terminar el turno se detiene todo envío.**
- Frecuencia: ~5 s en movimiento, ~30 s detenido; filtrar posiciones con precisión > 50 m.
- **Sin señal:** guardar posiciones en una cola local (SQLite) y enviarlas en lote al reconectar.
- Pedir permisos en orden: ubicación → "todo el tiempo" → notificaciones → excluir de optimización de batería, explicando cada paso.

### Diseño para el chofer
- Fondo claro y alto contraste (se usa bajo el sol); textos y botones grandes (mínimo 48 dp, idealmente 64+).
- Mínimas interacciones mientras conduce: un toque por acción, sin formularios.

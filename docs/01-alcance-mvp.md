# 01 · Alcance del MVP

## El problema
En Cochabamba el transporte público (micros, minibuses, trufis) lo operan sindicatos y cooperativas. El pasajero no sabe cuándo pasará su línea ni qué tan lleno viene, y no hay información digital de las rutas. La central del sindicato tampoco tiene visibilidad de dónde están sus buses.

## Usuarios
| Rol | Plataforma | Qué hace en el MVP |
|---|---|---|
| Pasajero | App móvil (Android + iOS) | Ve líneas cercanas, buses en vivo por sentido, tiempo estimado de llegada, ocupación y tarifas. Uso **anónimo** (sin cuenta) en el MVP. |
| Chofer | App móvil (solo Android) | Inicia turno con un bus y un sentido, comparte ubicación en segundo plano, marca la ocupación, cambia de sentido al final del recorrido, ve sus turnos. |
| Admin de línea | Panel web | Registra buses, propietarios y choferes; dibuja rutas y zonas; configura tarifas; monitorea en vivo; ve reportes. |
| Operador | Panel web | Monitoreo, alertas y turnos. Solo lectura en lo demás. |
| Súper admin (plataforma) | Panel web | Da de alta centrales (tenants) y su admin inicial. |

## Dentro del MVP
- Multi-tenant por central; cada central tiene una o más líneas.
- Flota: buses (placa, interno, propietario, tipo, capacidad), propietarios, choferes (licencia y vencimiento).
- Turnos: chofer + bus + sentido; vueltas completadas.
- Rutas ida/vuelta como líneas en el mapa, versionadas; zonas tarifarias como polígonos.
- Ubicación en tiempo real, proyección sobre la ruta, ETA hacia el pasajero, bus delante/detrás.
- Ocupación en 3 niveles marcada por el chofer: Vacío / Con asientos / Lleno.
- Alertas: fuera de ruta, detenido, sin señal. Reglas (Hito 8a; umbrales por central, sin configuración propia valen los de abajo):
  - **Fuera de ruta:** el bus pasa más de 300 m de la ruta de su vuelta durante 3 min seguidos. La alerta empieza en la primera posición fuera y se cierra sola tras 1 min de vuelta en la ruta (también en la vuelta del otro sentido) o si el turno queda sin vuelta abierta.
  - **Detenido:** dentro de la ruta y, durante 10 min en la misma vuelta, todas sus posiciones a menos de 50 m (sobre la ruta) de la última, lejos de los extremos (más de 300 m del inicio y del final, donde esperar es normal). Se cierra cuando avanza más de 100 m desde donde se detuvo, llega a un extremo, cambia de vuelta (de sentido) o el turno queda sin vuelta abierta.
  - **Sin señal:** turno activo y 2 min sin recibir nada del celular (ni siquiera posiciones rechazadas). Se cierra con la siguiente señal.
  - Toda alerta abierta se cierra cuando termina el turno. Una sola alerta abierta por turno y tipo.
  - **Atender** una alerta (operador o administrador) guarda quién, cuándo y una nota opcional; no la cierra. Se puede atender una sola vez, aunque ya esté cerrada.
  - Sin notificaciones push en el MVP: el panel las muestra al consultar.
- Tarifas por tramo × categoría, con borrador → publicación y versiones.
- Reportes de operación: vueltas, horas en ruta, km, frecuencia por franja, alertas.
  - **Vuelta completa:** el bus recorrió dentro de la ruta (a no más de 300 m) al menos el **80 %** de su largo. Las incompletas (desvío, se cortó el turno) también se muestran, aparte. Una vuelta se mide unos 35 min después de terminar; hasta entonces figura como pendiente.
  - **Día:** calendario de La Paz; una vuelta cuenta el día en que empezó (una de 23:30 a 00:20 es del primer día).
  - **Frecuencia:** cada cuántos minutos pasan los buses de una línea y sentido por la mitad de la ruta (solo cuenta un cruce real: la vuelta tiene que haber estado antes en la primera mitad): mediana de las separaciones entre pasos consecutivos del mismo día, sin las mayores a 60 min, por franja: 06:00–09:00, 09:00–12:00, 12:00–17:00 y 17:00–21:00.
  - Periodo de hasta 92 días, para la central o una línea, por día, por bus y por chofer; se descarga en Excel (.xlsx). En la flota, "vueltas hoy" por bus.

## Fuera del MVP
- **Pagos** de cualquier tipo: el pasaje se paga en efectivo al chofer.
- Cuentas de pasajero, favoritos sincronizados (en el MVP los favoritos se guardan en el celular).
- Planificador "¿qué línea me lleva de A a B?" (fase 2, con OpenTripPlanner/GTFS).
- Reportes de ocupación por pasajeros, sensores en buses, rastreadores GPS dedicados.

## Contexto de Cochabamba (importante para el diseño)
- La mayoría de líneas **no tiene paradas fijas**: el pasajero sube en cualquier punto del recorrido. El ETA se calcula contra la ruta, no contra paradas.
- El **propietario** del bus muchas veces no es el **chofer**, y los choferes rotan entre buses y turnos.
- Se identifica al bus por su **número de interno** (dentro de la línea) y su **placa**.
- Muchos celulares son Android de gama baja con datos móviles limitados: apps livianas y bajo consumo de datos.
- Hay líneas que cruzan municipios (p. ej. Cochabamba ↔ Quillacollo), con tarifa distinta.

## Modelo de tarifas
Tarifa = **tramo** (zona de origen → zona de destino) × **categoría** (General, Estudiante, Adulto mayor).

Ejemplo real (tarifa general):
| Tramo | General |
|---|---|
| Dentro de Cochabamba | Bs 3,00 |
| Cochabamba ↔ Quillacollo | Bs 4,00 |
| Dentro de Quillacollo | Bs 2,00 |

Estudiante y Adulto mayor: **montos por definir** (monto fijo por tramo o % de descuento, configurable). Requieren carnet.

Reglas decididas (Hito 3):
- El tramo se define por **zonas** (polígonos) donde sube y baja el pasajero, y es **simétrico**: A→B cuesta lo mismo que B→A.
- Cada línea tiene su propia tabla de tarifas, con versiones (borrador → publicación) y fecha de vigencia; como máximo una programada a futuro.
- Solo la tarifa **General** es obligatoria. Estudiante y Adulto mayor pueden ser monto fijo, descuento de 1 a 100 % sobre la General (redondeado a 10 centavos, medio hacia arriba: 50 % de Bs 2,90 = Bs 1,50) o **"por definir"** (el pasajero ve "Bs —").
- No hay tarifa nocturna, de feriado ni de domingo por ahora.
- Al publicar se copian los nombres de las zonas: renombrar una zona no altera una tabla publicada.

## Glosario (UI en español → código en inglés)
| Español | Código |
|---|---|
| Central / sindicato | `Tenant` |
| Línea | `Line` |
| Ruta (ida / vuelta) | `Route` con `Direction.Outbound` / `Direction.Inbound` |
| Zona tarifaria | `Zone` |
| Tramo | `FareSegment` (zona origen + zona destino) |
| Tarifa | `FareTable` (versión) y `FareRule` (monto) |
| Bus / interno / placa | `Bus` / `InternalNumber` / `Plate` |
| Propietario | `Owner` |
| Chofer | `Driver` |
| Aviso de llegada ("Avisarme cuando falten 3 min") | `ArrivalAlert` |
| Turno | `Shift` |
| Vuelta | `Trip` |
| Ocupación | `Occupancy` (`Empty`, `Seats`, `Full`) |
| Alerta | `Alert` (`OffRoute`, `Stopped`, `NoSignal`) |
| Alerta abierta / cerrada (se resolvió o terminó el turno) | `AlertStatus` (`Open`, `Closed`) / `AlertCloseReason` (`Resolved`, `ShiftEnded`) |
| Alerta atendida | `Alert.AcknowledgedAt` (quién, cuándo y nota) |
| Umbrales de alertas de la central | `AlertSettings` |

# Diseño de referencia

Pantallas del MVP diseñadas en el canvas de Claude (página "MVP · Ubicación y tarifas"). Los archivos `.dc.html` de esta carpeta son el **código fuente de esas pantallas**: no se abren solos en el navegador (dependen del runtime del canvas), pero sirven para leer la estructura, los textos, los colores y las medidas al construir las pantallas reales en Angular y Flutter.

**Nota:** en los diseños la app aparece con el nombre provisional "Bus Cocha"; el nombre del proyecto es **MiBus**.

| Archivo | Pantalla | App |
|---|---|---|
| `Main.dc.html` | Inicio con mapa y líneas cercanas | Pasajero |
| `PasajeroLinea.dc.html` | Detalle de línea (Ida/Vuelta, próximos buses, recorrido) | Pasajero |
| `PasajeroTarifas.dc.html` | Tarifas y servicio de la línea | Pasajero |
| `ChoferTurno.dc.html` | Iniciar turno | Chofer |
| `ChoferEnRuta.dc.html` | En ruta (ocupación, sentido, bus delante/detrás) | Chofer |
| `ChoferTurnos.dc.html` | Mis turnos | Chofer |
| `AdminMonitoreo.dc.html` | Monitoreo en vivo | Panel |
| `AdminFlota.dc.html` | Buses y choferes | Panel |
| `AdminTarifas.dc.html` | Tarifas (zonas, matriz, categorías) | Panel |
| `AdminOperacion.dc.html` | Reportes de operación | Panel |

Tokens visuales en `tokens.md`.

**Íconos** en `mibus-iconos/` (fuentes SVG en `src/`):
- **Pasajero:** pin blanco con el bus sobre `#0E6B55`.
- **Chofer:** bus con señal sobre `#0F1A17`.
- **Panel:** pin con punto amarillo.

Para aplicarlos:
- **Apps:** copiar los PNG de cada app a `mobile/<app>/assets/icon/` y correr `dart run flutter_launcher_icons` en esa app; la configuración está en su `pubspec.yaml`.
- **Panel:** copiar a `frontend/public/` `favicon.ico` y `favicon.svg`. El `apple-touch-icon.png` (180×180, opaco) sale de `web/icon-192.png` rellenando las esquinas transparentes con `#0E6B55`, porque iOS las pinta de negro.

## Ajustes y pantallas sin diseño (app del chofer, Hito 5)
- **Toques de 64 dp como mínimo** en todas las acciones del chofer: "Mis turnos" (52 dp en el diseño), "Cambiar" (44 dp), "Terminar" y la flecha de volver (48 dp) pasan a 64 dp; ocupación 72 dp, "Llegué a… · iniciar…" 68 dp e "Iniciar turno" 80 dp como en el diseño.
- **"Conexión" en lugar de "Datos móviles"** en los checks de "Iniciar turno" (puede ser Wi-Fi; se comprueba con `GET /health`), y un check nuevo **"Hora del celular"** que solo aparece si la hora difiere más de 60 s de la del servidor.
- "Iniciar turno" suma un menú (Diagnóstico, Cerrar sesión), avisos de licencia por vencer o vencida y la insignia "En turno" si el bus lo tiene otro chofer. "En ruta" muestra "Vuelta N" (sin "de hoy": la numeración es por turno), oculta la barra de avance sin dato y muestra "Sin bus cerca" sin vecinos. "Mis turnos" titula la lista "Turnos de este mes" (sale de `period=Month`).
- **Construidas con `tokens.md` sin diseño previo** (se revisan con capturas en el PR): Login con teclado de PIN propio, Elegir central, Permisos (un paso por pantalla), Elegir bus y Diagnóstico.


## Ajustes y pantallas sin diseño (app del pasajero, Hito 6)
- **Pestañas Mapa, Líneas y Tarifas**, sin "Perfil": la app es anónima. La pestaña Líneas (sin diseño previo) tiene buscador, Favoritas y Cerca de ti, con estrella en cada fila.
- **Inicio (`Main.dc.html`):** desde el 6c tiene el encabezado del diseño ("MiBus", campana) más un botón (i) para Acerca de; la campana muestra el aviso de llegada activo (hoja con "Ver la línea" y "Cancelar aviso"). Chips **Casa**, **Trabajo** y uno por **línea favorita** (código con estrella) en lugar del ejemplo "La Cancha": Casa/Trabajo cambian el origen de búsqueda y se guardan con "Usar mi ubicación" o el punto elegido con toque largo (toque largo en el chip para cambiar o borrar); el chip de una favorita abre su Detalle. La atribución del mapa es tocable y abre Acerca de. La distancia de cada fila es **a la ruta** ("a 120 m"), no al bus, y el sentido se muestra como "hacia {destino}". La atribución del mapa va arriba, siempre visible, porque la hoja inferior tapa la parte baja. Suma "Buscar en esta zona" cuando el origen es un punto elegido y el aviso de ubicación aproximada.
- **Detalle (`PasajeroLinea.dc.html`):** sin "Horario" (no hay datos de horarios en el MVP; la frecuencia se verá en Tarifas). El encabezado suma un botón de mapa que abre el mapa de la línea. "Avisarme cuando falten 3 min" funciona desde el 6c: debajo dice "Para un aviso más preciso, deja MiBus abierta." y, con el aviso activo, el botón se reemplaza por un aviso y "Cancelar aviso". El encabezado suma la estrella de favorita. Los buses desactualizados se ven atenuados con "hace X", y hay avisos para "Reconectando…", sin conexión, lejos de la ruta y tiempos no disponibles.
- **Construidas con `tokens.md` sin diseño previo** (se revisan con capturas en el PR): tarjeta de permiso de ubicación en la hoja de Inicio ("Permitir ubicación" / "Abrir ajustes", con la alternativa de mantener presionado el mapa), resultados del buscador "¿A dónde vas?" sobre el mapa y **mapa de la línea** (`/linea/:id/mapa`: recorrido, buses en vivo y tu posición).
- **Tarifas (`PasajeroTarifas.dc.html`), 6c:** sin "Horario" (no hay datos) y "Frecuencia ahora" estimada en el cliente ("—" con menos de 2 buses). El encabezado es "Línea 105 · {nombre}" con "Vigente desde el {fecha}" y la barra superior suma **"Cambiar línea"** (hoja con búsqueda y favoritas). Columnas "General", "Estud." y "Adulto m." como en el diseño; con texto grande la tabla pasa a una tarjeta por tramo. Suma el aviso "Estás en {zona}" (sugerencia de `fare-quote`, con la fila resaltada), las notas de descuento por categoría y, si hay tarifa programada, "Desde el {fecha}: nuevas tarifas." con su tabla. Sin línea vista todavía: "Elige una línea para ver sus tarifas." con "Elegir línea".
- **Construidas con `tokens.md` sin diseño previo (6c):** pestaña Líneas, hojas "Guardar Casa/Trabajo", hoja del aviso (campana), selector "Elegir línea" y **Acerca de** (`/acerca`: versión, privacidad, atribución tocable y licencias).

## Ajustes y pantallas sin diseño (panel, Hito 7a)
- **Menú lateral** (`AdminFlota.dc.html` y demás): igual que el diseño (fondo `ink`, nombre del producto con la central al lado, selector "Línea", secciones con iconos) y el usuario abajo como menú (Mi cuenta, Cerrar sesión) en lugar de "Sesión: Admin de línea". En celular el menú lateral se abre desde una barra superior.
- **Construidas con `tokens.md` sin diseño previo** (se revisan con capturas en el PR): Login con sus pasos (credenciales, contraseña inicial, activar 2FA con QR, códigos de recuperación, código de verificación), Mi cuenta, 403, 404 y los *placeholders* "En construcción" de cada sección.

## Ajustes del monitoreo (panel, Hito 7b)
- **`AdminMonitoreo.dc.html`:** sin "Vueltas completadas hoy" ni "Alertas activas" (D6: solo estado vivo; las alertas llegan en el Hito 8). Los indicadores son "Buses en ruta X de Y", "Frecuencia ahora" por sentido, "Fuera de ruta" y "Sin actualizar". El botón "Ida y vuelta" pasa a un selector de sentido (Ida y vuelta / Ida / Vuelta) más un filtro de estado. La tarjeta "Alertas" se reemplaza por **"Espaciamiento"** (amontonamientos y huecos por sentido) y "Buses en ruta" por la lista "Buses" con el estado de cada uno.
- Colores del mapa: en ruta `bus`, fuera de ruta el rojo de "Con alerta" del diseño (`#D9443A`), sin actualizar gris (`#8A9590`), ruta `primary` (vuelta punteada) y rastro `user-location`. Leyenda arriba a la izquierda (abajo queda la atribución del mapa).
- **Construidas con `tokens.md` sin diseño previo** (se revisan con capturas en el PR): detalle del bus (columna derecha en escritorio, hoja inferior en celular), modo TV (pantalla completa sin menú, textos más grandes) y los avisos "Ubicación en vivo no disponible" y "Reconectando con el servidor…".

## Ajustes de flota y turnos (panel, Hito 7c)
- **`AdminFlota.dc.html`:** la sección se llama "Flota" con pestañas **Buses, Choferes y Propietarios** (los turnos tienen su propia sección en el menú, en lugar de la pestaña "Turnos" del diseño). La tabla de buses suma la columna "Línea" y quita **"Vueltas hoy"** (llega con los reportes del Hito 8). "Chofer de turno" muestra además el sentido y la hora de inicio, y sin turno dice "Sin turno". Los estados son Activo, En taller y De baja (los del dominio; "En ruta" del diseño es estar en turno, que ya se ve en la columna del chofer). El formulario "Registrar bus" pasa a un diálogo (con línea y estado inicial) en lugar de la columna fija de la derecha; conserva el texto "El bus aparece en el mapa en cuanto un chofer inicia turno con él."
- **Construidas con `tokens.md` sin diseño previo** (se revisan con capturas en el PR): fichas de bus, chofer y propietario; lista y formulario de choferes (aviso de licencia por vencer, diálogo del PIN mostrado una vez); lista y formulario de propietarios; diálogos de confirmación; sección **Turnos** (lista con filtros, detalle con vueltas y mapa del recorrido, "Abrir turno" y "Cerrar a la fuerza" con nota); estados vacíos y paginador.

## Ajustes (panel, Hito 7e: Tarifas, `AdminTarifas.dc.html`)
- **Filas por tramo en lugar de la grilla zona × zona:** como el tramo es simétrico (A ↔ B = B ↔ A), la grilla repetía cada monto dos veces. El editor tiene una fila por tramo ("Dentro de Cochabamba", "Cochabamba ↔ Quillacollo") con las tres categorías en columnas (General, Estudiante, Adulto mayor); las categorías con descuento muestran el monto calculado. Cada fila se puede quitar y "Restaurar tramos" agrega los que faltan.
- **"Zonas que recorre la línea" pasa a "Zonas de la tarifa":** chips quitables y "Agregar zona" con las zonas activas de la central (las zonas se dibujan en Rutas y zonas, 7f).
- **"Así lo ve el pasajero"** es la tabla de la app del 6c (columnas "General", "Estud." y "Adulto m.", "Bs —", notas de descuento y aviso del carnet) en lugar de los botones por tramo. El texto "los cambios aparecen en cuanto los publicas" pasa a **"en hasta 5 min"** desde que la tarifa rige (caché pública).
- **"Publicar cambios"** se separa en "Guardar borrador" (explícito) y "Publicar" (con diálogo de confirmación que lista los cambios de la General frente a la vigente); "Historial" y "Último cambio" pasan a la vista general `/tarifas` (tarjetas Vigente, Programada y Borrador e historial con quién publicó).

## Pantallas sin diseño (panel, Hito 7f: Zonas)
- **Construidas con `tokens.md` sin diseño previo** (se revisan con capturas en el PR): `/rutas` con pestañas **Recorridos | Zonas** (como Flota) y **Zonas**: mapa a la izquierda con las zonas activas en `primary` translúcido y su nombre, panel a la derecha con la lista (nombre, área y estado, filtro Activas/Archivadas) o el editor (nombre, límite con área aproximada y vértices, "Dibujar de nuevo", "Importar KML o GeoJSON" con elección entre varios polígonos, avisos y errores del límite). Zona con solape resaltada en rojo (`#D9443A`, el de "Con alerta"); límite del servidor tras un conflicto punteado en el color de advertencia (`#7A4F00`); vértice inválido marcado en rojo. Bajo 1024 px, solo lectura con "Para editar las zonas use una computadora".

## Pantallas sin diseño (panel, Hito 7g: Recorridos)
- **Construidas con `tokens.md` sin diseño previo** (se revisan con capturas en el PR): **vista general** de `/rutas/recorridos` (una tarjeta por sentido con la publicada y el borrador, mapa con las publicadas, ida continua en `primary` y vuelta punteada como Monitoreo, e historial), **recorrido nuevo** (tres formas de empezar: dibujar, importar o invertir el otro sentido) y **página del recorrido**: mapa a la izquierda y panel a la derecha con el editor (recorrido con largo aproximado y acciones Redibujar, Invertir, Importar archivo e Importar desde una vuelta; lista de puntos de referencia con nombre, Volver a ubicar, Subir, Bajar y Quitar) o la vista de solo lectura. En el mapa: zonas activas en `primary` muy translúcido, el otro sentido gris punteado (`#8A9590`), la publicada del mismo sentido como referencia en gris fino (`#5A6662`), puntos de referencia como círculos blancos con borde `ink` y "N. nombre" (en rojo `#D9443A` los que tienen un error o aviso) y el punto con error resaltado como en Zonas. **Importar desde una vuelta** es un diálogo de tres pasos (turno, vuelta, vista previa con lo recortado gris punteado y lo que queda en azul `user-location`, `#2563EB`). Bajo 1024 px, solo lectura con "Para editar el recorrido use una computadora".

## Ajustes de alertas (panel, Hito 8b)
- **`AdminMonitoreo.dc.html`:** vuelven el indicador **"Alertas activas"** (en rojo, con borde `#F3B8B2`, si hay alguna, más "N sin atender") y la tarjeta **"Alertas"**, que queda **arriba de "Espaciamiento"** en lugar de reemplazarla. Cada alerta como en el diseño (fondo `#FDE7E5`, icono y texto `#A11A10`; "Int. 22 fuera de ruta" / "A 1,1 km del recorrido · hace 6 min", "Int. 19 detenido 14 min" / punto de referencia) con los botones "Ver en el mapa" y "Atender"; las ya atendidas en gris (`background`) con quién y cuándo. Suma el botón "Sonido activado/desactivado" y el enlace "Ver todas las alertas". "Vueltas completadas hoy" llega en el 8d (ver "Ajustes de reportes").
- **"Con alerta" en el mapa:** como desde el 7b "Fuera de ruta" usa el rojo del diseño (`#D9443A`), "Con alerta" usa el rojo oscuro de alerta (`#A11A10`, token `danger`), un círculo algo más grande y siempre encima; la leyenda muestra los dos. En la lista de buses la ficha del interno pasa a `bg-danger`.
- **Construidas con `tokens.md` sin diseño previo** (se revisan con capturas en el PR): sección **Alertas** con pestañas Activas (tarjetas como las del monitoreo, con línea, filtro de línea y "Solo sin atender") e Historial (tabla con filtros y paginador), diálogo **Atender la alerta** (nota opcional) y **Configuración → Alertas** (tres bloques con casilla y campos numéricos). En el menú lateral, "Alertas" va después de Monitoreo con una pastilla roja con las pendientes de atención.

## Ajustes de reportes (panel, Hito 8d)
- **`AdminOperacion.dc.html`:** el botón "Esta semana" pasa a un selector **Periodo** (Hoy, Ayer, Esta semana, Semana pasada, Este mes, Personalizado con fechas "desde" y "hasta") y se suma un selector **Línea** con "Todas las líneas". Los cuatro indicadores pasan a seis: "Vueltas completas" (con incompletas y sin medir), "Horas en ruta" (con los km), "Frecuencia (mediana)" en lugar de "Frecuencia promedio" (el backend calcula la mediana), "Tiempo medio de vuelta" por sentido, "Turnos" (con buses y choferes) y "Alertas" (por tipo; en rojo si hay) en lugar de "Alertas en la semana". "Vueltas por día" cuenta las vueltas **completas**; el día en curso se ve más claro con opacidad sobre `primary` (en lugar de `#9CCFBE`) y se suma "Ver por día como tabla". "Frecuencia por franja" se agrupa por línea y sentido, con las etiquetas de franja del backend ("Pico de la mañana (06:00–09:00)"…), la cantidad de separaciones y "sin datos" donde falte; la barra es relativa a la mayor mediana del reporte (sin el ámbar de "más de 9 min" del diseño, que no tiene una regla definida). "Por bus" suma placa, incompletas y la línea (con todas las líneas) y se agrega la tabla **"Por chofer"**; alertas en rojo desde 5 como en el diseño.
- **`AdminMonitoreo.dc.html`:** vuelve el indicador de vueltas como **"Vueltas hoy"** (sexto, después de "Alertas activas") con las completas y "N incompletas · M en curso o por medir"; el detalle del bus suma "Vueltas hoy". La lista de buses del monitoreo no muestra las vueltas ("4 vueltas" del diseño): se ven en el detalle.
- **`AdminFlota.dc.html`:** vuelve la columna **"Vueltas hoy"** de la tabla de buses (completas y las pendientes de medir).

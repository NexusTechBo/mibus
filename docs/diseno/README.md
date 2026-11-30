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

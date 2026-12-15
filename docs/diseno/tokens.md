# Tokens visuales

## Tipografía
- Títulos: **Space Grotesk** (600–700)
- Texto e interfaz: **Inter** (400–700)

## Colores base
| Token | Valor | Uso |
|---|---|---|
| `primary` | `#0E6B55` | Botones principales, ruta en el mapa, elementos activos |
| `primary-dark` | `#0A4F3F` | Texto sobre `primary-soft`, hover |
| `primary-soft` | `#E3F1EC` | Fondos de selección |
| `bus` | `#F2B01E` | Marcadores de bus (texto encima `#3A2A00`) |
| `ink` | `#0F1A17` | Texto principal; fondo del menú lateral del panel |
| `muted` | `#5A6662` | Texto secundario |
| `label` | `#42504B` | Etiquetas y encabezados de tabla |
| `background` | `#F4F6F5` | Fondo de pantallas |
| `surface` | `#FFFFFF` | Tarjetas |
| `border` | `#DDE3E0` | Bordes de tarjetas |
| `border-input` | `#CBD3CF` | Bordes de inputs y botones secundarios |
| `user-location` | `#2563EB` | Punto de ubicación del pasajero |

## Menú lateral del panel (tomado de los diseños `Admin*.dc.html`)
| Token (Tailwind) | Valor | Uso |
|---|---|---|
| `sidebar-text` | `#E6ECE9` | Texto general sobre `ink` |
| `sidebar-muted` | `#8FA39B` | Texto secundario ("Central", "Línea") |
| `sidebar-link` | `#C4D0CB` | Enlaces inactivos |
| `sidebar-card` | `#17241F` | Selector de línea, hover |
| `sidebar-border` | `#2A3833` | Borde del selector de línea |
| `sidebar-active` | `#1F3A31` | Sección activa |

En el panel los tokens están en el `@theme` de `frontend/src/styles.css` (`bg-primary`, `text-muted`, `border-border-input`, `rounded-card`…).

## Ocupación (siempre con texto, nunca solo color)
| Nivel | Fondo | Texto | Acento |
|---|---|---|---|
| Vacío | `#E2F3E9` | `#17603C` | `#2F9E63` |
| Con asientos | `#FCEFD2` | `#7A4F00` | `#C98A12` |
| Lleno | `#FDE7E5` | `#A11A10` | `#D9443A` |

## Estados
- Alerta / peligro: fondo `#FDE7E5`, texto `#A11A10`, borde `#F3B8B2`
- Advertencia: fondo `#FCEFD2`, texto `#7A4F00`
- Éxito / en ruta: `#16A34A`

## Forma y medidas
- Radios: tarjetas 16–20 px, botones 12–14 px, pills 8 px
- Toque mínimo: 44 px (pasajero y panel), 64 px o más en la app del chofer
- Tamaños de pantalla de referencia: pasajero 390×844, chofer 412×892 (Android), panel 1440 de ancho (responsive)

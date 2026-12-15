# 04 · Panel web de la central (Angular)

## Decisiones técnicas
- **SPA sin SSR ni SSG** (`ng new frontend --ssr=false`). El panel está detrás de login y depende de WebGL (mapas) y SignalR.
- Componentes standalone, signals, *lazy loading* por sección (`loadComponent` / `loadChildren`).
- UI: Tailwind v4 con los tokens de `docs/diseno/tokens.md` + `@angular/cdk` (overlay, layout, dialog) + `@angular/aria` (menú, pestañas, listbox, combobox). Sin Angular Material ni PrimeNG (decisión D1 del Hito 7a).
- Formularios: Signal Forms (`@angular/forms/signals`).
- Mapas: MapLibre GL JS (wrapper `@maplibre/ngx-maplibre-gl` o integración directa). Dibujo de rutas y zonas: Terra Draw.
- Tiempo real: `@microsoft/signalr`, grupo `tenant:{tenantId}`.
- Cliente de la API generado desde OpenAPI en `src/app/api/` (no editar a mano).
- Formatos con `Intl` en `es-BO` y zona `America/La_Paz` ("Bs 3,00", "28/11/2026 10:42"): `formatBs` y `formatLaPaz` en `shared/format` (pipes `bs` y `laPaz`); `LOCALE_ID` es `es-BO` con sus datos registrados.
- Servidor: archivos estáticos con *fallback* a `index.html`.

## Base técnica (Hito 0)
- Angular 22.3 sobre **Node 26** (`frontend/.nvmrc`, `engines`). SPA solo de navegador (`@angular/build:application`); verificado que no hay SSR, prerender ni hidratación.
- TypeScript y plantillas en modo estricto: `strict`, `strictTemplates`, `strictInjectionParameters`, `strictInputAccessModifiers`.
- Tailwind v4 vía PostCSS. Pruebas con Vitest + jsdom (`npm run test:ci`, sin navegador). Formato con Prettier (`npm run format:check`; excluye `src/app/api`).
- Carpetas `src/app/{core, shared, api, features}`; `api/` solo la escribe `scripts/generate-clients.sh` (Hito 2).
- `<html lang="es-BO">`.
- URL del backend: `API_BASE_URL` en `src/app/core/config/` (por defecto `http://localhost:5080`).
- **Cliente de la API:** generado con `ng-openapi-gen` 1.1.0 (`frontend/ng-openapi-gen.json`) en `src/app/api/`: servicios inyectables con Observables (`AuthService`, `DriverAuthService`…), registrados con `provideApiClient()` (toma `rootUrl` de `API_BASE_URL`). La API se consume siempre con esos servicios, nunca armando URL a mano. El interceptor `apiCredentialsInterceptor` pone `withCredentials: true` solo en peticiones a `${API_BASE_URL}/`, porque la sesión del panel va en cookies httpOnly; en producción el CORS del backend debe permitir credenciales con origen exacto (nunca `*`).
- **Herramienta de desarrollo `/dev/tracking` (Hito 1):** no es una sección del producto (sin roles ni tenant); muestra los buses de la línea 105 en vivo con `@microsoft/signalr` 11 (sin estadísticas: `/poc/*` se eliminó en el Hito 4c). Desde el Hito 4b muestra además interno, placa, avance, velocidad promedio y ocupación, y saca el bus al recibir `BusRemoved` (o muestra el error `line-not-found`). Desde el Hito 6b escucha `LineBusMoved` (el evento reducido de los grupos de línea): completa línea y sentido con el `routeId` y el último estado del bus, conserva placa y largo de ruta de la foto, y si no puede ubicar un bus vuelve a pedir la foto con `JoinLine`. Se elimina o reemplaza por Monitoreo en el Hito 7. Los DTO de eventos de SignalR se tipan a mano en la funcionalidad, porque no forman parte del OpenAPI.
- **Base del monitoreo (Hito 7), lista desde el Hito 4b:** el hub ofrece `JoinTenant() → BusMoved[]` (política `TenantStaff`, con la cookie de sesión y `Origin` permitido o con Bearer; el tenant sale del claim) para recibir `BusMoved` y `BusRemoved` de toda la central, y `GET /admin/live?lineId&dir` (servicio generado `LiveService`) devuelve la foto con datos internos: `offRouteM`, turno, vuelta, línea y chofer. Con Redis caído el hub devuelve `[]` y `/admin/live` responde 503 `live-unavailable` con `Retry-After`: el panel debe mostrar "ubicación en vivo no disponible" y reintentar.

## Base del panel (Hito 7a)
- **D1 · UI:** Tailwind v4 (ya configurado vía PostCSS) con los tokens de `tokens.md` en el `@theme` de `src/styles.css` (`bg-primary`, `text-muted`, `bg-sidebar-card`, `rounded-card`…) y unas pocas clases de componente (`btn`, `btn-primary`, `btn-secondary`, `field-input`, `card`, `alert-*`). Componentes accesibles sin estilos de `@angular/aria` (menú de usuario, pestañas de Mi cuenta, listbox del selector de línea) y `@angular/cdk` (overlay del selector, `BreakpointObserver` del menú lateral). Fuentes **Inter** (`@fontsource-variable/inter`, eje de peso) y **Space Grotesk** 600/700 (`@fontsource/space-grotesk`) importadas en `styles.css` y servidas por el panel, sin CDN; `unicode-range` hace que el navegador baje solo los subconjuntos que usa. Iconos SVG en línea (`shared/ui/icon.ts`, trazos de Tabler como en los diseños), sin librería de iconos.
- **D2 · Sesión:** `SessionStore` (`core/auth`) con signals: `user` (de `MeResponse` sin el vencimiento), `sessionExpiresAt`, `role`, `tenant`, `isTenantStaff`. `ensureLoaded()` llama una sola vez a `GET /auth/me` aunque la pidan varios guards. Renueva con `POST /auth/refresh` **2 min antes** del vencimiento y expone `renewed$` ("sesión renovada", con el vencimiento nuevo): el monitoreo del 7b la usa para abrir una conexión nueva del hub antes de cerrar la vieja.
  - **Reloj relativo:** el temporizador se arma con `sessionExpiresInSeconds` (segundos que le quedan a la sesión según el servidor, en `MeResponse` y `RefreshResponse`) contado desde `performance.now()`, nunca comparando `sessionExpiresAt` con el reloj del equipo, que puede estar adelantado o atrasado. Espera `max(30 s, expiresIn − 120 s)` más una variación aleatoria de hasta 5 s para que varias pestañas no renueven a la vez. `sessionExpiresAt` queda solo para mostrar.
  - **Fallas transitorias** de la renovación en segundo plano (sin red, 5xx, 429, 403 `origin-not-allowed`, o un refresh sin respuesta en 15 s, que se corta con `timeout`): reintenta a los 5, 10, 20, 40 y 60 s (o lo que pida `Retry-After`) mientras quede tiempo antes del vencimiento; el layout avisa "Reintentando…" y, si se acaba el tiempo, muestra la falla con un botón "Reintentar". Un **401** del refresh cierra la sesión. Igual con el `GET /auth/me` que sigue a un 409.
  - **Varias pestañas:** el refresh corre dentro de `navigator.locks.request('mibus-refresh')` (sin Web Locks, directo). Tras renovar, la pestaña publica en `BroadcastChannel('mibus-session')` `{ type: 'renewed', userId, sessionExpiresAt, sessionExpiresInSeconds }`; las demás reprograman su temporizador sin pedir refresh, y si una pestaña esperaba el lock y otra renovó mientras tanto, no repite el refresh. Ante 409 hace una pausa de 400 ms antes de releer `/auth/me`. El login (`signIn`) y el logout también se publican: otra pestaña en `/login` carga la sesión y va al inicio del rol; con un logout las demás limpian el estado y van a `/login`. Si el `userId` de un mensaje o el `id`/`tenant` de un `/auth/me` no coincide con la sesión actual, se recarga la identidad (estado que depende de la central, como las líneas, se recalcula) y se va al inicio del rol. El logout marca la sesión como "cerrándose", cancela la renovación y hace el `POST /auth/logout` dentro del mismo lock. Si al releer la identidad el servidor no responde (red o 5xx), la sesión se mantiene y se reintenta con la misma espera creciente.
  - `sessionRefreshInterceptor`: ante un **401** de la API (que no sea `invalid-credentials`, es decir contraseña o código incorrecto) pide `store.renew()`, que comparte **un solo refresh en curso** entre todas las peticiones concurrentes, y reintenta cada petición una sola vez. **409 `refresh-conflict`** (otra pestaña o petición acaba de renovar) cuenta como renovado: se reintenta la petición con las cookies que ya tiene el navegador y se relee `/auth/me` para conocer el vencimiento nuevo. Si el refresh responde **401**, se limpia la sesión y se vuelve a `/login?motivo=expirada&returnUrl=…` ("Su sesión expiró"); otros errores del refresh se propagan a la petición (sin cerrar la sesión) y se muestran en el layout.
  - Los pasos anónimos del login, el refresh y el logout se marcan con `withoutSessionRefresh()` (`HttpContextToken`) para no entrar en ese ciclo.
  - `POST /auth/password/change` sigue en 204 con cookies nuevas: el panel no actualiza `sessionExpiresAt` (renueva antes de lo necesario, sin efecto).
  - Ojo con los servicios generados que devuelven `void` (`changePassword`, `logout`): `ng-openapi-gen` los pide con `responseType: 'text'`, así que el ProblemDetails llega como texto; `readProblem` lo parsea igual.
- **Login** (`features/auth/login`, `LoginFlow` como máquina de estados): credenciales → según `LoginResponse.status`: `PasswordChangeRequired` (`/auth/password/initial`, mínimo 10 caracteres, distinta del correo, repetida) → `MfaSetupRequired` (`/auth/mfa/setup`: QR del `otpauthUri` dibujado como SVG con `qrcode-generator`, importado de forma diferida solo en ese paso, y la clave en texto agrupada de a 4) → `/auth/mfa/confirm` muestra los **10 códigos de recuperación una sola vez** (copiar, descargar `.txt` y casilla "Ya guardé mis códigos" antes de entrar; mientras tanto, cerrar o recargar la pestaña pide confirmación con `beforeunload`) → sesión. `MfaRequired` → `/auth/login/mfa` con el código TOTP o, a pedido, un código de recuperación. `401 invalid-challenge` (challenge de 5 min vencido) vuelve a las credenciales con aviso; `invalid-credentials` se muestra en el campo del código; 429, 403 `tenant-suspended` y 503 `mfa-unavailable` muestran el `detail` del backend. Al cambiar de paso el foco va al primer campo.
- **Rutas y guards** (`canMatch`, todo con *lazy loading*): `/login` (`guestGuard`: con sesión lleva al inicio del rol), layout protegido por `authenticatedGuard` (sin sesión → `/login?returnUrl=…` con la ruta y sus parámetros; solo se aceptan URL internas; si `/auth/me` no responde por red caída o 5xx → `/sin-conexion` "No se pudo conectar con el servidor" con "Reintentar", no el login), `''` → inicio del rol (**PlatformAdmin → `/plataforma`**, **TenantAdmin y TenantOperator → `/monitoreo`**), una ruta por sección con `roleGuard` (rol sin permiso → `/403`), `/cuenta` para todos y `**` → 404. Los roles por sección salen de `core/layout/navigation.ts` (la misma lista arma el menú): monitoreo, flota, turnos y tarifas para el staff; rutas y configuración solo TenantAdmin; plataforma solo PlatformAdmin. Las secciones son *placeholders* hasta sus hitos.
- **Layout** (`core/layout/shell`): menú lateral oscuro (`ink`) con la central o "Plataforma", **selector de línea global** (solo staff de la central), secciones según rol y menú de usuario (Mi cuenta, Cerrar sesión). Bajo 1024 px el menú se oculta (`inert`) y se abre con el botón de la barra superior; se cierra al navegar, con Escape (salvo que el Escape cierre antes un overlay, como el del selector) o tocando fuera. Enlace "Saltar al contenido".
- **Selector de línea** (`LineSelectionStore`): `GET /admin/lines?active=true` recorriendo todas las páginas de 100 (ordenadas por código) cuando el usuario es staff de una central; la línea elegida es una signal persistida en `localStorage` con clave **por central** (`mibus.panel.linea.{tenantId}`), así no se cruza entre centrales; si la guardada ya no existe se toma la primera.
- **Mi cuenta** (`/cuenta`): pestañas "Contraseña" (`/auth/password/change`; avisa que se cerraron las demás sesiones) y "Códigos de recuperación" (`/auth/mfa/recovery-codes` con un TOTP válido; los códigos nuevos se muestran una sola vez).
- **Formularios y errores:** `problemToFormErrors` (`shared/forms`) convierte un ProblemDetails en errores de Signal Forms: cada clave de `errors` (camelCase, con anidados `rules[0].amountCents`) va a su campo; lo que no tiene campo, el `detail` y los errores de conexión van al formulario (`app-form-errors`, `role="alert"`). Admite redirigir un `type` a un campo (p. ej. `invalid-credentials` → "La contraseña actual no es correcta."). `app-text-field` une etiqueta, `aria-invalid` y `aria-describedby` del error.
- **R1 · Cookies en desarrollo:** verificado en Chromium (Playwright) con `ng serve` en `http://localhost:4200` contra la API en `http://localhost:5080`: las cookies `__Host-mibus_at` y `__Secure-mibus_rt` (`Secure`, `SameSite=Strict`) se guardan y se envían, porque `http://localhost` es un contexto seguro y ambos puertos son el mismo *site*; login con 2FA, recarga (`/auth/me` 200), refresh (`POST /auth/refresh` 200 con `Path=/auth` y `Origin` permitido) y logout funcionan. **No hace falta proxy**: `API_BASE_URL` sigue en `http://localhost:5080` y el CORS de desarrollo del backend ya permite `http://localhost:4200` con credenciales. Safari trata distinto las cookies `Secure` en `http://localhost`; si alguien desarrolla con Safari, usar Chrome/Edge/Firefox o un proxy de `ng serve` (el interceptor ya acepta `API_BASE_URL` vacío para rutas relativas).
- **Presupuesto:** inicial ~344 kB (~91 kB transferidos) contra el límite de 500 kB; el layout, el login, Mi cuenta, cada sección y el generador de QR van en *chunks* diferidos.

### Estructura de `src/app`
```
api/          cliente generado (no editar)
core/
  api/        provideApiClient, apiCredentialsInterceptor
  auth/       SessionStore, sessionRefreshInterceptor, guards, roles
  config/     API_BASE_URL
  layout/     Shell, menú lateral, selector de línea, menú de usuario, navegación por rol, placeholder de sección
  lines/      LineSelectionStore
features/
  auth/login/ LoginFlow y un componente por paso
  account/    Mi cuenta
  errors/     403 y 404
  monitoring, fleet, shifts, routes-zones, fares, settings, platform: rutas de cada sección
  dev-tracking/ herramienta de desarrollo (hasta el 7b)
shared/
  format/     formatBs, formatLaPaz, pipes
  forms/      ProblemDetails → errores, reglas de contraseña y TOTP
  ui/         icon, text-field, form-errors, qr-code, recovery-codes
testing/      datos de prueba compartidos por los specs
```

## Secciones (MVP)
```
/login                 paso 1: correo + contraseña · paso 2: código 2FA (o configurarlo / cambiar la contraseña temporal)
/monitoreo             mapa en vivo, KPIs del día, alertas, lista de buses
/flota/buses           lista, registro, ficha del bus
/flota/choferes        lista, registro, ficha; licencias por vencer; restablecer PIN; desvincular celular
/flota/propietarios    datos y buses de cada propietario
/turnos                asignación chofer↔bus, turnos activos, historial, cierre forzado
/rutas                 editor de ruta ida/vuelta, puntos de referencia, zonas tarifarias, versiones
/tarifas               matriz tramo × categoría, borrador → publicar, historial
/reportes              vueltas, horas en ruta, km, frecuencia por franja, por bus; exportar Excel
/alertas               historial y atención de alertas
/configuracion         datos de la central y líneas, usuarios y roles, umbrales de alertas
/plataforma/*          solo PlatformAdmin: centrales (tenants) y su admin inicial
```

## Detalle por sección
- **Monitoreo:** marcadores que se mueven con `BusMoved` (interpolados); filtros por sentido y estado; panel lateral del bus (chofer, turno, ocupación, último reporte, rastro de la última hora); alertas en vivo con sonido opcional; indicador de buses amontonados o huecos largos; modo TV a pantalla completa.
- **Buses:** placa única, interno único por línea, propietario, tipo, capacidad, estado. No se borran, se dan de baja.
- **Choferes:** licencia y vencimiento (aviso a 30 días; bloqueo para iniciar turno si venció), restablecer PIN, desvincular dispositivo, suspender.
- **Rutas y zonas:** importar un recorrido grabado por la app del chofer y limpiarlo; dibujar o editar a mano; zonas como polígonos; guardar crea una versión nueva; solo una publicada por sentido.
- **Tarifas:** editar borrador; vista previa de cómo lo ve el pasajero; publicar con fecha de vigencia; historial de versiones.
- **Reportes:** por periodo; KPIs (vueltas, horas, frecuencia promedio, alertas); vueltas por día; frecuencia por franja horaria; tabla por bus; exportación a Excel generada en el backend.

## Roles
| Sección | TenantAdmin | TenantOperator |
|---|---|---|
| Monitoreo, alertas | ✓ | ✓ |
| Turnos | ✓ | ✓ |

Turnos (Hito 4a): `/admin/shifts` lista, detalle con vueltas, abrir un turno por un chofer y cerrar a la fuerza con nota (TenantAdmin y operador). Suspender un chofer o mandar un bus al taller o de baja cierra su turno activo.
| Buses, choferes, propietarios | ✓ | Ver |
| Rutas y zonas | ✓ | — |

Rutas (Hito 3a): solo TenantAdmin (`/admin/routes`); flujo borrador → publicar, "editar una publicada" crea un borrador copiado; los puntos de referencia se envían en el orden del recorrido; el backend solo acepta GeoJSON, así que el panel convierte GPX/KML en el navegador; se muestran las advertencias (`self-intersection`, `endpoints-apart`) antes de publicar. El monitoreo dibuja las rutas con el endpoint público.
| Tarifas | ✓ | Ver |

Zonas y tarifas (Hito 3b): las zonas solo las gestiona el TenantAdmin y no pueden solaparse. Tarifas: borrador → publicar (inmediato o programado, como máximo uno a futuro) → archivar una programada; "Copiar de" otra versión; se muestran las advertencias (`zone-off-route`, `no-published-routes`) antes de publicar. Los errores de validación anidados usan claves en camelCase (`rules[0].amountCents`, `landmarks[0].name`).
| Reportes | ✓ | ✓ |
| Configuración y usuarios | ✓ | — |

Reglas de usuarios (Hito 2c): la contraseña temporal y el PIN de un chofer se muestran **una sola vez**; no se puede deshabilitar ni degradar al último `TenantAdmin` activo ni a uno mismo; "Restablecer acceso" genera una contraseña temporal, borra el TOTP y obliga a configurarlo de nuevo en el siguiente login.

## Flujos clave
1. **Alta de una central:** PlatformAdmin crea el tenant → el admin entra y activa 2FA → crea la línea → importa o dibuja rutas y zonas → carga tarifas → registra propietarios, buses y choferes → los choferes reciben su PIN. Implementar como asistente paso a paso.
2. **Operación diaria:** monitoreo abierto → atender alertas → ajustar turnos.

## Experiencia
- Responsive: el monitoreo debe funcionar en el celular del dirigente.
- Estados vacíos que guían ("Aún no tienes buses → Registrar el primero").
- Acciones sensibles con confirmación y registro en auditoría.

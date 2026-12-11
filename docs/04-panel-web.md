# 04 · Panel web de la central (Angular)

## Decisiones técnicas
- **SPA sin SSR ni SSG** (`ng new frontend --ssr=false`). El panel está detrás de login y depende de WebGL (mapas) y SignalR.
- Componentes standalone, signals, *lazy loading* por sección (`loadComponent` / `loadChildren`).
- UI: Angular Material o PrimeNG (elegir uno y mantenerlo).
- Mapas: MapLibre GL JS (wrapper `@maplibre/ngx-maplibre-gl` o integración directa). Dibujo de rutas y zonas: Terra Draw.
- Tiempo real: `@microsoft/signalr`, grupo `tenant:{tenantId}`.
- Cliente de la API generado desde OpenAPI en `src/app/api/` (no editar a mano).
- Formatos con `Intl` en `es-BO` y zona `America/La_Paz` ("Bs 3,00", "28/11/2026 10:42").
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

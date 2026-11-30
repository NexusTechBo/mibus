# 02 · Arquitectura

## Visión general
```
App chofer (Flutter) ──SignalR──▶ MiBus.Api ──▶ Redis (estado vivo + backplane)
App pasajero (Flutter) ◀─SignalR── MiBus.Api ◀──┘
Panel web (Angular) ◀──REST/SignalR── MiBus.Api ──▶ PostgreSQL + PostGIS
                                   MiBus.Worker ──▶ historial de posiciones, alertas, reportes
```
Un solo backend .NET desplegado en **dos procesos** (`Api` y `Worker`). Sin microservicios.

## Base técnica (Hito 0)
- **.NET 11 (STS)**, no .NET 10 LTS: desde .NET 9 las STS tienen 24 meses de soporte, así que ambas terminan el 14/11/2028. Npgsql EF Core y su plugin NetTopologySuite ya tienen versión 11.0.0 estable. Antes de noviembre de 2028 hay que migrar a .NET 12 (LTS).
- SDK fijado en `global.json` (raíz del repo; 11.0.100, `rollForward: latestFeature`), que además activa el runner **Microsoft.Testing.Platform** para `dotnet test`.
- `backend/MiBus.slnx`. `Directory.Build.props`: `net11.0`, nullable, advertencias como errores (salvo los avisos de vulnerabilidades NU190x), `EnforceCodeStyleInBuild`. `Directory.Packages.props`: versiones centralizadas.
- Pruebas con **xUnit v3**: `MiBus.UnitTests` (incluye pruebas de dependencias entre capas: Domain no referencia Infrastructure, EF Core ni Npgsql; Application no referencia Infrastructure) y `MiBus.IntegrationTests` (`WebApplicationFactory` + Testcontainers con la misma imagen de PostGIS que `infra/docker-compose.yml`).
- `MiBus.Api` expone `GET /health` y OpenAPI (`/openapi/v1.json`) solo en Development. En local escucha solo HTTP en `http://localhost:5080` (el emulador de Android no confía en el certificado de desarrollo y llega por `10.0.2.2`); en producción el TLS termina en el balanceador. Para un Android físico: perfil `lan` (`--launch-profile lan`, escucha en `0.0.0.0:5080`, requiere regla de firewall en red privada) y `network_security_config` que permite HTTP sin cifrar **solo en debug**; para datos móviles, túnel `cloudflared` (HTTPS).
- Infra local (`infra/docker-compose.yml`): `postgis/postgis:18-3.6` y `redis:8.12.0-alpine`, publicados solo en `127.0.0.1`. Redis **sin persistencia**: solo guarda estado vivo y sirve de backplane.
- **Rol de la aplicación:** API y Worker se conectan como `mibus_app` (`NOSUPERUSER NOBYPASSRLS`, solo `USAGE` en el schema), creado en `infra/postgres/init/01-roles.sh`. Postgres no aplica RLS a superusuarios ni al dueño de la tabla (salvo `FORCE ROW LEVEL SECURITY`). **Pendiente Hito 2:** definir con qué rol corren las migraciones (la extensión `postgis` requiere superusuario) y usar `FORCE ROW LEVEL SECURITY` donde haga falta.

## Proyectos del backend
| Proyecto | Contenido |
|---|---|
| `MiBus.Domain` | Entidades, enums y reglas puras (sin dependencias de infraestructura) |
| `MiBus.Application` | Casos de uso por funcionalidad: `Tenancy/`, `Fleet/`, `Routes/`, `Fares/`, `Shifts/`, `Tracking/`, `Alerts/`, `Reports/`, `Public/`. DTOs y validaciones (FluentValidation) |
| `MiBus.Infrastructure` | `DbContext` de EF Core (Npgsql + NetTopologySuite), migraciones, Redis, FCM, contexto de tenant |
| `MiBus.Api` | Endpoints, hubs de SignalR, autenticación/autorización, OpenAPI |
| `MiBus.Worker` | Hosted Services: guardado de posiciones en lote, detección de alertas, agregados de reportes |

## Multi-tenant
- Toda entidad de negocio tiene `TenantId`.
- Un middleware toma el tenant del JWT y lo guarda en un `ITenantContext` por request.
- EF Core aplica `HasQueryFilter(e => e.TenantId == tenant.Id)` en todas las entidades de tenant.
- Postgres tiene **RLS** como segunda barrera: al abrir conexión se ejecuta `SET app.tenant_id = '...'` y las políticas filtran por esa variable.
- Los endpoints públicos (`/public/*`, para pasajeros) leen información pública de todas las líneas: rutas publicadas, buses en vivo, tarifas publicadas.

## Tiempo real (ubicación)
**Hub:** `/hubs/tracking` (SignalR, backplane en Redis).

1. **Chofer → servidor:** método `SendPosition(lat, lng, speed, heading, accuracy, recordedAt)` cada ~5 s en movimiento y ~30 s detenido. Se rechaza si no hay turno activo. Si el celular estuvo sin señal, la app envía las posiciones acumuladas en lote con `SendPositions([...])`.
2. **Proyección sobre la ruta:** la geometría de cada ruta se cachea en memoria (NetTopologySuite, en UTM 19S / EPSG:32719). Con `LengthIndexedLine.Project` se obtiene el avance (0–1) y la distancia a la ruta en metros.
3. **Estado vivo en Redis:** hash `bus:{busId}` (posición, avance, sentido, ocupación, último reporte) e índice `GEOADD line:{lineId}:{dir}`.
4. **Difusión por grupos de SignalR:**
   - `line:{lineId}:{dir}`: pasajeros que miran esa línea y sentido → evento `BusMoved`.
   - `tenant:{tenantId}`: panel de la central → eventos `BusMoved`, `AlertOpened`, `AlertClosed`.
5. **Historial:** las posiciones van a un `Channel<T>` y el Worker las inserta en lote en `positions` (particionada por mes). Retención: 90 días.

**Riesgo identificado:** no hay cliente SignalR oficial para Dart. Hacer **primero una prueba de concepto** con `signalr_netcore` o `signalr_hub`: conexión, reconexión, grupos y la app en segundo plano. Si falla, alternativa: endpoint WebSocket propio en ASP.NET Core (`/ws/driver` y `/ws/live`) con mensajes JSON, que Dart soporta de forma nativa.

### Prueba de concepto del Hito 1 (en curso)
Decisiones aprobadas (se consolidan con los resultados de campo al cerrar el hito):
- **El chofer envía siempre lotes** (1..500 posiciones) desde una cola local; el envío normal y el reenvío tras un corte son el mismo camino. Reemplaza a `SendPosition`/`SendPositions` separados.
- Se implementan y **miden dos transportes del chofer** detrás de la misma interfaz: **C** `POST /driver/positions` (HTTP) y **A** `SendPositions` en el hub. Regla: gana el que cumpla los criterios de confiabilidad; si ambos los cumplen y la diferencia de datos es < 300 KB/h, gana HTTP. El perdedor se borra.
- El pasajero y el panel **reciben por SignalR** (`signalr_netcore` en Dart; `@microsoft/signalr` en Angular). Respaldo del pasajero: `GET` periódico.
- Sin backplane de Redis ni base de datos en la PoC: estado vivo en memoria detrás de `ILiveBusStore` (Redis en el Hito 4).
- **Identidad del emisor sin JWT:** esquema de autenticación `PocDevice`, registrado **solo en Development** (el arranque falla si se configura en otro entorno). Lee `Authorization: Bearer <token>` (o `access_token` en la query para el hub) y mapea tokens de `Poc:Devices` (`appsettings.Development.json`) a claims `tenant_id`, `bus_id`, `line_id`, `direction` y rol `Driver`. **El servidor nunca toma tenant ni bus del payload.** En el Hito 2 se reemplaza por JWT sin tocar endpoint, hub ni lógica.

**Contratos** (JSON camelCase, fechas ISO-8601 UTC):
```jsonc
// Posición
{ "seq": 1842, "lat": -17.3935, "lng": -66.1570, "accuracyM": 8.5,
  "speedKmh": 23.4, "heading": 270, "recordedAt": "2026-12-03T14:05:10.123Z" }
// Lote: sessionId se genera cada vez que arranca el servicio del chofer; positions ordenadas por seq
{ "sessionId": "uuid", "positions": [ /* 1..500 Posición */ ] }
// Confirmación
{ "accepted": 11, "duplicates": 1, "rejected": 0, "lastSeq": 1842 }
// BusMoved (servidor → clientes; solo datos públicos)
{ "busId": "uuid", "lineId": "uuid", "direction": "Outbound", "lat": -17.3935, "lng": -66.1570,
  "speedKmh": 23.4, "heading": 270, "recordedAt": "2026-12-03T14:05:10.123Z" }
```
| Canal | Contrato |
|---|---|
| HTTP (chofer) | `POST /driver/positions` body Lote → `200` Confirmación · `400` ProblemDetails · `401`. Reservado Hito 4: `409 no-active-shift` |
| Hub (chofer → servidor) | `SendPositions(Lote) → Confirmación` (requiere `PocDevice`) |
| Hub (cliente → servidor, anónimo) | `JoinLine(lineId, direction) → BusMoved[]` (foto actual) · `LeaveLine(lineId, direction)` |
| Hub (servidor → cliente) | `BusMoved` al grupo `line:{lineId}:{outbound\|inbound}` |
| Solo Development | `GET /poc/stats` (por dispositivo: recibidas, duplicadas, rechazadas, huecos > 15 s, latencia p50/p95/máx de `receivedAt - recordedAt`) · `GET /poc/positions.csv` |

`direction`: `"Outbound"` (ida) / `"Inbound"` (vuelta).

**Datos ficticios de la PoC** (solo `appsettings.Development.json`): tenant `00000000-0000-0000-0000-000000000001`; línea 105 `00000000-0000-0000-0000-000000000105`; dispositivos `poc-bus-1` → bus `00000000-0000-0000-0000-00000000b001` (Outbound) y `poc-bus-2` → bus `00000000-0000-0000-0000-00000000b002` (Inbound), ambos en la línea 105.

**Campos opcionales:** `speedKmh` (0–200) y `heading` (0–<360) pueden ser `null` en Posición y en `BusMoved` (el GPS no siempre los entrega). Un valor fuera de rango no invalida nada: el servidor lo trata como `null` y lo cuenta.

**Errores:** `400` (HTTP) o `HubException` con el texto `invalid-batch:` (hub; SignalR antepone su propio texto, así que el cliente lo busca *dentro* del mensaje) solo por errores estructurales del lote: vacío, > 500, `sessionId` vacío, `seq` decreciente, campos obligatorios ausentes (`RespectRequiredConstructorParameters`) o `recordedAt` sin valor. El chofer **descarta** ese lote y lo registra; cualquier otro error (401, "unauthorized" del hub, 5xx, identidad incompleta, timeout, red) se reintenta con backoff. El timeout de 10 s es del sender, que reinicia el transporte antes de reintentar. Cuerpo máximo: 256 KB en ambos transportes (`413` en HTTP).

**Seguridad de la PoC:** `/poc/*` existe solo en Development y solo responde desde loopback y sin cabeceras de proxy (`Cf-Connecting-Ip`, `X-Forwarded-For`, `Forwarded`), así que el túnel no lo publica. `Poc:Devices` es una lista (`Poc:Devices:0:Token`…); los tokens cortos de `appsettings.Development.json` sirven en local, y **antes de usar el túnel** se reemplazan con user-secrets (la API avisa al arrancar si hay tokens de menos de 32 caracteres):
```bash
dotnet user-secrets set "Poc:Devices:0:Token" "$(openssl rand -hex 24)" --project backend/src/MiBus.Api
dotnet user-secrets set "Poc:Devices:1:Token" "$(openssl rand -hex 24)" --project backend/src/MiBus.Api
```

**Receptores:** los `BusMoved` pueden llegar fuera de orden (foto de `JoinLine` vs. evento simultáneo, reconexiones); el receptor guarda el último `recordedAt` por bus y descarta los iguales o más viejos, también al aplicar la foto.

**Reglas de recepción:** descartar duplicados por `(busId, sessionId, seq)`; rechazar (pero contar y confirmar, para que no se reenvíen en bucle) posiciones con `recordedAt` > 1 min en el futuro, coordenadas fuera de rango o `accuracyM` > 50; difundir `BusMoved` solo si la posición es más reciente que la última conocida del bus (las atrasadas de un lote se cuentan, no se difunden); por lote se difunde **un solo** `BusMoved` (la más reciente aceptada). `lastSeq` = mayor `seq` del lote (incluye duplicadas y rechazadas). Tamaño máximo de mensaje del hub: 256 KB (un lote de 500 ≈ 90 KB). Los grupos de SignalR no sobreviven a una reconexión: el cliente vuelve a llamar `JoinLine`.

**Cola del chofer:** en memoria, tope 720 posiciones (descarta las más viejas), lotes de hasta 100, un envío en curso, timeout 10 s, backoff exponencial 2–30 s con jitter; al confirmar se borran las de `seq <= lastSeq`. GPS cada 5 s, prioridad alta, se descartan precisiones > 50 m.

**Reconexión del receptor:** reintentos a 0, 2, 5, 10, 20, 30 s y luego cada 30 s mientras la app esté visible; al reconectar vuelve a llamar `JoinLine`; al volver a primer plano fuerza reconexión; en segundo plano se desconecta a los 30 s.

## ETA, bus delante/detrás y ocupación
- **ETA:** se proyecta al pasajero sobre la ruta de la línea y sentido; se toman los buses con avance menor (que vienen detrás de él); `ETA = distancia por la ruta / velocidad promedio reciente del bus` (ventana de 5 min, con un mínimo razonable). Más adelante: velocidad histórica por tramo y hora.
- **Bus delante/detrás (para el chofer):** los buses vecinos por avance en la misma ruta y sentido, con el tiempo estimado entre ellos.
- **Ocupación:** la marca el chofer. Si lleva más de 20 min sin actualizarla, se muestra como "sin dato reciente".

## Alertas (Worker)
| Alerta | Condición inicial (configurable por central) |
|---|---|
| Fuera de ruta | > 300 m de la ruta durante > 3 min |
| Detenido | velocidad ≈ 0 durante > 10 min fuera de los extremos de la ruta |
| Sin señal | > 2 min sin posiciones con turno activo |
Se cierran solas cuando la condición desaparece; el panel puede marcarlas como atendidas con una nota.

## Vueltas
Una vuelta (`Trip`) empieza al iniciar el turno o al cambiar de sentido y termina cuando el chofer toca "Llegué · cambiar sentido" o al terminar el turno. Se guarda la distancia recorrida.

## Autenticación y roles
| Usuario | Método |
|---|---|
| Pasajero | Anónimo en el MVP (sin login). Un id de instalación para las notificaciones. |
| Chofer | CI + PIN asignado por la central; el token queda atado al dispositivo. JWT de 15 min + refresh token. |
| Panel | Correo + contraseña + TOTP (2FA). JWT en cookie httpOnly + refresh token. |

Roles: `PlatformAdmin`, `TenantAdmin`, `TenantOperator`, `Driver`. Autorización por políticas de ASP.NET Core; el panel solo oculta lo que el usuario no puede usar.

## Contratos (OpenAPI)
- `Microsoft.AspNetCore.OpenApi` publica `/openapi/v1.json`.
- `scripts/generate-clients.sh` genera:
  - `frontend/src/app/api/` (TypeScript, con NSwag u openapi-generator)
  - `mobile/packages/mibus_core/lib/api/` (Dart, openapi-generator `dart-dio`)
- Los eventos de SignalR se documentan en `docs/02-arquitectura.md` y sus DTOs se definen en `Application/Tracking/Contracts`.

## API principal del MVP
| Consumidor | Endpoints |
|---|---|
| Público (pasajero) | `GET /public/lines?near=lat,lng` · `GET /public/lines/{id}` (rutas, puntos de referencia, tarifas publicadas) · `GET /public/lines/{id}/buses?dir=` · hub: `JoinLine(lineId, dir)` |
| Chofer | `POST /driver/auth/login` · `GET /driver/me/assignment` · `POST /driver/shifts` · `POST /driver/shifts/{id}/trips/switch-direction` · `POST /driver/shifts/{id}/end` · `PUT /driver/shifts/{id}/occupancy` · `GET /driver/shifts?period=` · hub: `SendPosition`, `SendPositions` |
| Panel | CRUD `/admin/buses`, `/admin/drivers`, `/admin/owners`, `/admin/lines` · `/admin/routes` y `/admin/zones` (GeoJSON) · `/admin/fares` (borrador, publicar, versiones) · `/admin/shifts` · `GET /admin/live` · `/admin/alerts` · `/admin/reports/operations` · `/admin/users` |
| Plataforma | `/platform/tenants` |

## Operación
- Logs estructurados (Serilog) con `TenantId`, `BusId`, `ShiftId`.
- Errores con Sentry (backend, Angular y Flutter).
- Límite de peticiones por IP/usuario en login.
- Carga esperada: 2.000 buses cada 5 s ≈ 400 mensajes/s → un nodo `Api` + Redis es suficiente al inicio.

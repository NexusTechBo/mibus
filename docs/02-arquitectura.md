# 02 · Arquitectura

## Visión general
```
App chofer (Flutter) ──SignalR──▶ MiBus.Api ──▶ Redis (estado vivo + backplane + avisos del Worker)
App pasajero (Flutter) ◀─SignalR── MiBus.Api ◀──┘
Panel web (Angular) ◀──REST/SignalR── MiBus.Api ──▶ PostgreSQL + PostGIS (incluye el historial de posiciones, escrito en lote por la API)
                                   MiBus.Worker ──▶ particiones, purga de tokens, cierre automático de turnos, distancia de vueltas (alertas y reportes en el Hito 8)
```
Un solo backend .NET desplegado en **dos procesos** (`Api` y `Worker`). Sin microservicios.

## Base técnica (Hito 0)
- **.NET 11 (STS)**, no .NET 10 LTS: desde .NET 9 las STS tienen 24 meses de soporte, así que ambas terminan el 14/11/2028. Npgsql EF Core y su plugin NetTopologySuite ya tienen versión 11.0.0 estable. Antes de noviembre de 2028 hay que migrar a .NET 12 (LTS).
- SDK fijado en `global.json` (raíz del repo; 11.0.100, `rollForward: latestFeature`), que además activa el runner **Microsoft.Testing.Platform** para `dotnet test`.
- `backend/MiBus.slnx`. `Directory.Build.props`: `net11.0`, nullable, advertencias como errores (salvo los avisos de vulnerabilidades NU190x), `EnforceCodeStyleInBuild`. `Directory.Packages.props`: versiones centralizadas.
- Pruebas con **xUnit v3**: `MiBus.UnitTests` (incluye pruebas de dependencias entre capas: Domain no referencia Infrastructure, EF Core ni Npgsql; Application no referencia Infrastructure) y `MiBus.IntegrationTests` (`WebApplicationFactory` + Testcontainers con la misma imagen de PostGIS que `infra/docker-compose.yml`).
- `MiBus.Api` expone `GET /health` (liveness, sin dependencias), `GET /health/ready` (Hito 4b, ver Operación) y OpenAPI (`/openapi/v1.json`) solo en Development. En local escucha solo HTTP en `http://localhost:5080` (el emulador de Android no confía en el certificado de desarrollo y llega por `10.0.2.2`); en producción el TLS termina en el balanceador. Para un Android físico: perfil `lan` (`--launch-profile lan`, escucha en `0.0.0.0:5080`, requiere regla de firewall en red privada) y `network_security_config` que permite HTTP sin cifrar **solo en debug**; para datos móviles, túnel `cloudflared` (HTTPS).
- Infra local (`infra/docker-compose.yml`): `postgis/postgis:18-3.6` y `redis:8.12.0-alpine`, publicados solo en `127.0.0.1`. Redis **sin persistencia**: solo guarda estado vivo y sirve de backplane.
- `infra/.env.example` trae contraseñas **solo de desarrollo** (se copia a `infra/.env`, ignorado por git); no usarlas fuera de una máquina local. Los scripts de `infra/postgres/init/` solo corren con el volumen vacío.
- CI: las pruebas de integración usan Testcontainers con el Docker del runner; los APK se compilan solo en push a `main` (es lento), no en cada PR.
- **Rol de la aplicación:** API y Worker se conectan como `mibus_app` (`NOSUPERUSER NOBYPASSRLS`, solo `USAGE` en el schema), creado en `infra/postgres/init/01-roles.sh`. Postgres no aplica RLS a superusuarios ni al dueño de la tabla (salvo `FORCE ROW LEVEL SECURITY`). Las migraciones corren como `mibus_migrator` y la extensión `postgis` la crea `00-postgis.sql` como superusuario (ver Multi-tenant).

## Proyectos del backend
| Proyecto | Contenido |
|---|---|
| `MiBus.Domain` | Entidades, enums y reglas puras (sin dependencias de infraestructura) |
| `MiBus.Application` | Casos de uso por funcionalidad: `Tenancy/`, `Fleet/`, `Routes/`, `Fares/`, `Shifts/`, `Tracking/`, `Alerts/`, `Reports/`, `Public/`. DTOs y validaciones (FluentValidation) |
| `MiBus.Infrastructure` | `DbContext` de EF Core (Npgsql + NetTopologySuite), migraciones, Redis, FCM, contexto de tenant |
| `MiBus.Api` | Endpoints, hubs de SignalR, autenticación/autorización, OpenAPI |
| `MiBus.Worker` | Hosted Services: particiones del historial, purga de `refresh_tokens`, cierre automático de turnos y distancia de vueltas (Hito 4c); detección de alertas y agregados de reportes (Hito 8). Ver "Worker" |

## Multi-tenant
- Toda entidad de negocio tiene `TenantId`.
- `ITenantContext` (Application) lo implementa `HttpTenantContext` (Api, scoped): lee el claim `tenant_id` del usuario autenticado, **nunca** de la ruta ni del cuerpo. Sin claim válido → no resuelto.
- **Barrera 1 · EF Core:** filtro con nombre `"Tenant"` (`HasQueryFilter("Tenant", e => e.TenantId == tenant)`) en toda entidad `ITenantOwned`/`ITenantScoped`; sin tenant devuelve 0 filas (falla cerrado). Un interceptor de `SaveChanges` asigna el `TenantId` a las entidades nuevas y lanza si alguna trae otro tenant o si se modifica/borra una fila ajena.
- **Barrera 2 · Postgres RLS:** `TenantConnectionInterceptor` ejecuta `SELECT set_config('app.tenant_id', @t, false)` **en cada apertura de conexión** (con `''` si no hay tenant). La función `app_tenant_id()` lo lee y cada tabla de tenant tiene `ENABLE` + `FORCE ROW LEVEL SECURITY` y la política `tenant_isolation TO mibus_app USING (tenant_id = app_tenant_id()) WITH CHECK (...)`. `tenants`: `mibus_app` solo ve su propia fila; `audit_logs`: solo `SELECT`/`INSERT`. El helper de migración `EnableTenantRls(...)` genera ENABLE, FORCE, política y grants para que ninguna tabla quede sin RLS.
- **Claves foráneas compuestas** `(tenant_id, line_id)` y `(tenant_id, owner_id)`: las comprobaciones de FK no pasan por RLS, así que la base impide que un bus apunte a la línea de otra central aunque falle la validación.
- **Roles de Postgres** (`infra/postgres/init/01-roles.sh`; ninguno es superusuario ni tiene `BYPASSRLS`):

  | Rol | Uso |
  |---|---|
  | `mibus_migrator` | Dueño de las tablas; aplica migraciones y **crea PlatformAdmins** (políticas `migrator_platform_admin_insert/select`, limitadas a `role = 'PlatformAdmin' AND tenant_id IS NULL`) con el comando de despliegue `-- create-platform-admin`, vía `PlatformBootstrapDbContext` (solo `Application/Platform/Bootstrap`). La API en ejecución nunca lo usa. `FORCE` hace que RLS le aplique igual. |
  | `mibus_app` | Requests con tenant (`MiBusDbContext`). Grants DML por tabla desde la migración; sin `CREATE`. |
  | `mibus_platform` | Login y gestión de centrales (`PlatformDbContext`, sin filtros, `Application Name=mibus-platform`). Políticas `USING (true)` solo sobre `tenants`, `users`, `drivers`, `refresh_tokens`, `user_recovery_codes`, `INSERT` en `tenants` (solo `status = 'Active'`) y en `users` (**nunca PlatformAdmin**: `role <> 'PlatformAdmin' AND tenant_id IS NOT NULL`) para el alta de centrales y su admin, e `INSERT` en `audit_logs`; `UPDATE` **por columna** (nunca `id`, `tenant_id`, `role` ni `email`); **sin acceso a `buses`, `owners` ni `lines`**. Desde el Hito 4c, `EXECUTE` de `app_maintain_positions_partitions` (particiones del historial) y `DELETE` en `refresh_tokens` limitado por la política **restrictiva** `platform_purge_expired` (`expires_at < now() − 1 día`): la purga del Worker no puede borrar un token vigente aunque falle el código. Sin privilegios sobre `positions`. Solo lo pueden usar `Application/Platform` y `Application/Identity/Login` (prueba de arquitectura). |
  | `mibus_public` | Lectura anónima del pasajero (`/public/*`, `PublicDbContext`, `Application Name=mibus-public`). Solo políticas `FOR SELECT` y `GRANT SELECT` **por columna**: `tenants` activas (`id`, `name`), `lines` activas de centrales activas, `routes` `Published` de líneas visibles (sin `geom` completa, `tenant_id` ni `published_by`; `status` sí, para filtrar explícitamente por `Published` además del RLS). sus `route_landmarks`; desde el Hito 3b, `fare_tables` `Published` de líneas visibles con sus `fare_categories` y `fare_rules` (nunca `published_by` ni `tenant_id`) y las `zones` usadas en alguna tabla publicada visible (`id`, `name`, `geom`). Límites del rol: `CONNECTION LIMIT 50`, `statement_timeout = 2s` y sin `TEMP`. **Sin ningún privilegio** sobre `users`, `owners`, `buses`, `drivers`, `audit_logs`, `refresh_tokens` ni `user_recovery_codes`, y sin escritura en ninguna tabla. `PublicDbContext` mapea tipos de lectura propios (no entidades), no tiene tracking y `SaveChanges` lanza; solo lo usa `Application/Public` (prueba de arquitectura). Las subconsultas de sus políticas pasan por el RLS del propio rol, así que una central suspendida oculta todo lo suyo. |

- **Reglas de conexión:** solo el pool de sesión de Npgsql. **Prohibidos `No Reset On Close` y `Multiplexing`** (la fuente de datos los rechaza): con ellos el `app.tenant_id` de un request puede quedar en la conexión del siguiente. Lo mismo con poolers externos en modo transacción (pgBouncer, RDS Proxy): no usarlos sin rediseñar cómo se fija el tenant.
- **Riesgo residual conocido:** cualquier rol puede ejecutar `set_config('app.tenant_id', ...)`; una inyección SQL anularía las dos barreras. Mitigación: SQL crudo solo parametrizado/interpolado en `Infrastructure` (prueba de arquitectura que prohíbe `FromSqlRaw`/`ExecuteSqlRaw`/`SqlQueryRaw`, e `IgnoreQueryFilters` fuera de plataforma).
- **Endpoints públicos** (`/public/*`, pasajeros) leen información pública de todas las centrales con el rol `mibus_public` (Hito 3a), sin relajar RLS ni usar `IgnoreQueryFilters`. Se eligió un rol con políticas de solo lectura frente a vistas `security_barrier`, funciones `SECURITY DEFINER` o una tabla desnormalizada, porque la base garantiza que nunca escriba ni vea borradores aunque falle el código. **Despliegue:** el rol debe existir antes de aplicar la migración `RoutesAndPublicAccess` (la migración falla con un mensaje claro si no existe). En local se crea con `down -v`; en producción (Hito 9) se crea a mano con los mismos atributos que en `01-roles.sh`.
- **Índices espaciales y RLS:** con RLS activa, Postgres solo usa un filtro como condición de índice si la función es `LEAKPROOF`, y las de PostGIS no lo son (`ST_DWithin` recorría todo el índice). Las líneas cercanas se buscan con KNN (`ORDER BY display_geom::geography <-> punto LIMIT 100`, que sí usa el GIST funcional parcial) y luego se filtra por `ST_Distance ≤ radiusM`: se eligen las 50 líneas más cercanas y se traen todos sus sentidos dentro del radio; con `q`, primero se buscan las líneas que coinciden (`LIKE` escapado) y se consulta solo sus rutas. Cualquier consulta espacial nueva bajo RLS debe verificarse con `EXPLAIN`.

## Tiempo real (ubicación)
**Hub:** `/hubs/tracking` (SignalR, backplane en Redis).

1. **Chofer → servidor:** `SendPositions(Lote)` por el hub, **siempre en lotes** (1..500) desde una cola local: el envío normal y el reenvío tras un corte son el mismo camino. GPS cada ~5 s (en el Hito 5: ~30 s detenido). En el Hito 4 se rechaza si no hay turno activo.
2. **Proyección sobre la ruta (Hito 4b):** cada vuelta fija su `route_id`; la geometría completa (`routes.geom`) se carga una vez por `routeId` y se cachea en memoria ya pasada a UTM 19S (EPSG:32719). Se proyecta con una **ventana** alrededor del avance anterior del bus, para no saltar de rama en rutas raqueta. Da el avance en metros (`progressM`, escalado a `routes.length_m`) y la distancia a la ruta (`offRouteM`). Detalle en "Proyección" más abajo.
3. **Estado vivo en Redis (Hito 4b):** hash `bus:{busId}` y dos índices **ZSET** por `recordedAt` (sin `GEOADD`): `line:{lineId}:{dir}` para la foto de los pasajeros y `tenant:{tenantId}:buses` para el panel. Escritura con compare-and-set en Lua. Detalle en "Estado vivo en Redis".
4. **Difusión por grupos de SignalR:**
   - `line:{lineId}:{dir}`: pasajeros que miran esa línea y sentido → eventos `BusMoved` y `BusRemoved`.
   - `tenant:{tenantId}`: panel de la central (el tenant sale del claim, nunca del cliente) → `BusMoved` y `BusRemoved` desde el Hito 4b; `AlertOpened` y `AlertClosed` en el Hito 8.
5. **Historial (Hito 4c):** las posiciones aceptadas con vuelta van a un `Channel<T>` acotado **en la API** (`PositionHistoryWriter`, la única implementación de `IPositionIngestionObserver`) y se insertan en lote en `positions` (particionada por mes) con su `trip_id`, `progress_m` y `off_route_m`. Retención: 90 días. Detalle en "Historial de posiciones".

**Decisión (Hito 1): todo el tiempo real va por SignalR**, incluido el envío del chofer. Clientes: `signalr_netcore` en Dart (pasajero y chofer) y `@microsoft/signalr` en Angular. Se comparó en campo contra `POST /driver/positions` (HTTP en lotes): misma confiabilidad, pero SignalR gastó ~45 % menos datos (~0,6 vs ~1,1 MB/h) y ~40 % menos batería; la diferencia de datos (~500 KB/h) superó el umbral de 300 KB/h fijado de antemano. El endpoint HTTP se eliminó. Resultados completos más abajo.

### Detalle de la implementación (PoC del Hito 1)
- Estado vivo en Redis detrás de `ILiveBusStore` desde el Hito 4b (`RedisLiveBusStore`); el backplane de SignalR es opcional (ver "Degradación y backplane").
- **Identidad del emisor (desde el Hito 4a):** JWT de chofer (política `Driver`, que exige `tenant_id` y `driver_id`), por `Authorization: Bearer` o `access_token` en la query del hub. En cada lote se resuelve el **turno activo** del `driver_id` (caché en memoria de 15 s, invalidada en el mismo proceso al abrir, cambiar o cerrar; con varios nodos puede desfasarse hasta 15 s; si no está, se lee como `mibus_app` con el tenant del claim fijado con la anulación de tenant con alcance, que solo pueden usar `Tracking/Ingestion` y el Worker). **Bus, línea y sentido salen del turno**, nunca del token ni del payload. El esquema `PocDevice` del Hito 1 se eliminó. El hub cierra la conexión al vencer el JWT (`CloseOnAuthenticationExpiration`); el panel conectado por cookie (Hito 7) debe reconectarse al renovar.

**Contratos** (JSON camelCase, fechas ISO-8601 UTC):
```jsonc
// Posición
{ "seq": 1842, "lat": -17.3935, "lng": -66.1570, "accuracyM": 8.5,
  "speedKmh": 23.4, "heading": 270, "recordedAt": "2026-12-03T14:05:10.123Z" }
// Lote: sessionId se genera cada vez que arranca el servicio del chofer; positions ordenadas por seq
{ "sessionId": "uuid", "positions": [ /* 1..500 Posición */ ] }
// Confirmación (neighbors desde el Hito 4c y progress desde el Hito 5; aditivos)
{ "accepted": 11, "duplicates": 1, "rejected": 0, "lastSeq": 1842,
  "neighbors": { "ahead":  { "busId": "uuid", "internalNumber": "27", "gapM": 640, "gapMinutes": 3 } | null,
                 "behind": { "busId": "uuid", "internalNumber": "8", "gapM": 1210, "gapMinutes": 5 } | null,
                 "computedAt": "2026-12-04T14:05:12Z" } | null,
  "progress": { "tripId": "uuid", "progressM": 2811, "routeLengthM": 4535,
                "recordedAt": "2026-12-04T14:05:10.123Z" } | null }
// BusMoved (servidor → clientes; solo datos públicos; mismo payload para la línea y para la central)
{ "busId": "uuid", "lineId": "uuid", "direction": "Outbound", "lat": -17.3935, "lng": -66.1570,
  "speedKmh": 23.4, "heading": 270, "recordedAt": "2026-12-03T14:05:10.123Z",
  "internalNumber": "12", "plate": "9001XYZ",
  "progressM": 1830, "routeLengthM": 4535,
  "avgSpeedKmh": 18.2,
  "occupancy": "Seats" }
// BusRemoved (servidor → línea afectada y central)
{ "busId": "uuid", "lineId": "uuid", "direction": "Outbound", "reason": "DirectionChanged" }
```
Campos nuevos de `BusMoved` (Hito 4b, aditivos: un cliente viejo los ignora): `progressM` y `routeLengthM` son enteros y `null` si no hubo proyección; `avgSpeedKmh` es `null` con menos de 60 s de muestras; `occupancy` es `Empty`/`Seats`/`Full`, o `null` si no hay dato o tiene más de 20 min. **Nunca** incluye `offRouteM`, el turno ni el chofer (eso solo va en `GET /admin/live`). `reason` de `BusRemoved`: `DirectionChanged` (el bus empezó la vuelta en el otro sentido; reaparece en el otro grupo con su siguiente posición) o `ShiftEnded` (cualquier cierre del turno).
| Canal | Contrato |
|---|---|
| Hub (chofer → servidor) | `SendPositions(Lote) → Confirmación` (JWT de chofer con turno activo) |
| Hub (cliente → servidor, anónimo) | `JoinLine(lineId, direction) → BusMoved[]` (foto actual; solo líneas públicas: el conjunto de IDs de líneas públicas activas se carga con `mibus_public` en una sola consulta cada 60 s, con carga única aunque lleguen pedidos en paralelo, y se responde desde memoria, así que un GUID inventado no consulta la base y una línea recién activada tarda hasta 60 s en verse; **máximo 4 grupos de línea por conexión** y **20 intentos fallidos** por conexión) · `LeaveLine(lineId, direction)` |
| Hub (panel, `TenantStaff`; cookie con `Origin` permitido o Bearer) | `JoinTenant() → BusMoved[]` (foto de la central del claim) · `LeaveTenant()` |
| Hub (servidor → cliente) | `BusMoved` y `BusRemoved` a `line:{lineId}:{outbound\|inbound}` y a `tenant:{tenantId}` |

`direction`: `"Outbound"` (ida) / `"Inbound"` (vuelta).

**Probar sin la pantalla de login (hasta el Hito 5):** `dotnet run --project backend/src/MiBus.Api -- dev-driver-token --ci 7000001 [--tenant central-prueba] [--hours 72]` (solo Development, base local y la clave de firma de desarrollo; la vinculación se audita como `System` con `source = dev-driver-token`) imprime en stdout un **JWT real** de chofer de larga duración; si el chofer no tiene celular, vincula `mibus-dev-device` (auditado). Se abre el turno con `POST /driver/shifts` (curl, `MiBus.Api.http` o el panel con `POST /admin/shifts`) (desde el Hito 5a la app del chofer ya no usa este token: entra con CI + PIN; el JWT sigue sirviendo para curl, `.http` y `MiBus.LoadSim`). Antes de usar el túnel, reemplazar `Auth:Jwt:SigningKey` con user-secrets: la clave de desarrollo está en el repo y con ella cualquiera podría firmar tokens. **Carga (Hito 4c):** `dev-driver-token --tenant <slug> --all --out <archivo> [--hours 2]` escribe `ci;busId;jwt` por línea para todos los choferes activos de la central, emparejados en orden con los buses activos (por línea e interno); vincula `mibus-dev-device` a los que no tienen celular.

**Campos opcionales:** `speedKmh` (0–200) y `heading` (0–<360) pueden ser `null` en Posición y en `BusMoved` (el GPS no siempre los entrega). Un valor fuera de rango no invalida nada: el servidor lo trata como `null` y lo cuenta.

**Errores:** `HubException` con el texto `invalid-batch:` (SignalR antepone su propio texto, así que el cliente lo busca *dentro* del mensaje) solo por errores estructurales del lote: vacío, > 500, `sessionId` vacío, `seq` decreciente, campos obligatorios ausentes (`RespectRequiredConstructorParameters`) o `recordedAt` sin valor. El chofer **descarta** ese lote y lo registra; cualquier otro error ("unauthorized", identidad incompleta, timeout, red) se reintenta con backoff. El timeout de 10 s es del sender, que reinicia la conexión antes de reintentar. **`no-active-shift:`** (Hito 4a): el chofer no tiene turno activo ni uno cerrado hace menos de 30 min; el cliente **descarta** el lote (no lo reintenta) y debe pedir "inicie turno". **`line-not-found: La línea no existe o no está disponible.`** (Hito 4b): `JoinLine` con una línea inexistente, inactiva o de una central suspendida. **`too-many-lines:`** (Hito 4b): el quinto grupo de línea en la misma conexión; hay que llamar `LeaveLine` antes. **`too-many-attempts:`** (Hito 4b): después de 20 `line-not-found` en la misma conexión, el servidor responde con este error y cierra la conexión. Un `direction` numérico no definido (p. ej. `5`) se rechaza con `invalid-batch:` en el hub y con 400 (`errors.dir`) en `GET /public/lines/{id}/buses` y `GET /admin/live`. `JoinTenant` sin un token de panel con tenant responde "unauthorized".

**Turno y vueltas en la recepción (Hito 4a):** cada posición se asigna a la vuelta por `recordedAt`; fuera de `[started_at − 1 min, ended_at]` se rechaza y se cuenta (`RejectedOutsideShift`). Posiciones de un turno cerrado hace menos de 30 min (`Ended`, `ForceClosed`, `Replaced`) se aceptan pero **no se difunden**; si el chofer ya abrió otro turno, se compara solo contra ese. La deduplicación por `seq` es por `(driverId, sessionId)`.

**`neighbors`** (Hito 4c): buses de la misma línea, sentido y **`routeId`** que reportaron en los últimos 2 min y no están a más de 300 m de la ruta; `ahead` es el de menor avance mayor al propio y `behind` el de mayor avance menor. `gapMinutes` (redondeo hacia arriba) usa la velocidad propia para `ahead` y la del otro bus para `behind`, con `avgSpeedKmh ?? speedKmh ?? 10` acotada a 10–60 km/h (los límites de `Tracking:Eta`). Se calcula solo con turno activo, Redis disponible y avance propio, y **como máximo cada 10 s por bus** (`Tracking:Neighbors:RefreshInterval`; caché en memoria por `busId` con tope de 20.000 entradas): entre medio la confirmación repite el último resultado, lo que evita una lectura de la línea por lote (~12.000 `HGETALL`/s con 30 buses por línea a plena carga). `null` si no se pudo calcular. `GET /driver/me/assignment` devuelve el mismo `neighbors` sin caché.

**`progress`** (Hito 5, `BusProgress`): avance del propio bus para la barra "62 % del recorrido" de la app del chofer. Es la proyección de la posición **más reciente que se conoce** del turno activo: si el lote actualizó el estado vivo, la más nueva del lote; si el lote solo traía posiciones atrasadas, la del estado vivo (no retrocede); si Redis no está disponible, la más nueva del lote (la recepción proyecta igual, así que no depende de Redis). `progressM` y `routeLengthM` son enteros (metros; `progressM` acotado a `[0, routeLengthM]`). `null` sin turno activo (también con un turno cerrado dentro de los 30 min de gracia), sin posiciones aceptadas con vuelta o sin proyección (la ruta no se pudo cargar). La app guarda el último valor y **descarta** uno con otro `tripId` (posiciones encoladas antes de cambiar de sentido). `GET /driver/me/assignment` devuelve `progress` leído del hash de Redis solo si `shiftId` y `tripId` coinciden con el turno y la vuelta en curso (tras `switch-direction` el hash borra el avance, así que queda `null` hasta la primera posición de la vuelta nueva); `null` sin Redis. `BusProgress` se expone en OpenAPI por `assignment` y el modelo manual del hub en Dart lo reutiliza, igual que `BusNeighbors`. `/poc/*` y su panel se quitaron en el Hito 4c (las métricas de campo salen ahora de `positions`, ver "Historial de posiciones").

**Receptores:** al recibir `BusRemoved` se saca el bus de esa línea y sentido (o del panel). Los `BusMoved` pueden llegar fuera de orden (foto de `JoinLine` vs. evento simultáneo, reconexiones); el receptor guarda el último `recordedAt` por bus y descarta los iguales o más viejos, también al aplicar la foto.

**Reglas de recepción:** descartar duplicados por `(busId, sessionId, seq)`; rechazar (pero contar y confirmar, para que no se reenvíen en bucle) posiciones con `recordedAt` > 1 min en el futuro, coordenadas fuera de rango o `accuracyM` > 50; difundir `BusMoved` solo si la posición es más reciente que la última conocida del bus (las atrasadas de un lote se cuentan, no se difunden); por lote se difunde **un solo** `BusMoved` (la más reciente aceptada). `lastSeq` = mayor `seq` del lote (incluye duplicadas y rechazadas). Tamaño máximo de mensaje del hub: 256 KB (un lote de 500 ≈ 90 KB). Los grupos de SignalR no sobreviven a una reconexión: el cliente vuelve a llamar `JoinLine`.

**Cola del chofer:** en memoria, tope 720 posiciones (descarta las más viejas), lotes de hasta 100, un envío en curso, timeout 10 s, backoff exponencial 2–30 s con jitter; al confirmar se borran las de `seq <= lastSeq`. GPS cada 5 s, prioridad alta, se descartan precisiones > 50 m.

**Reconexión (cliente Dart):** reintentos a 0, 2, 5, 10, 20, 30 s y luego cada 30 s mientras la app esté visible; al reconectar vuelve a llamar `JoinLine`; al volver a primer plano fuerza reconexión; en segundo plano el pasajero se desconecta a los 30 s. Cada intento arma un `HubConnection` **nuevo** (reutilizarlo tras `stop()` se colgaba en `signalr_netcore`), con timeouts de 15 s al conectar y 5 s al cerrar, y la reconexión automática interna de la librería está **desactivada** (reconectaba sin volver a llamar `JoinLine`). Ambos bugs aparecieron en las pruebas de campo.

### Estado vivo en Redis (Hito 4b)
- Configuración: `ConnectionStrings:Redis` (en Development `127.0.0.1:6379,abortConnect=false,connectTimeout=2000,syncTimeout=1000,asyncTimeout=1000`) y `Redis:KeyPrefix` (se usa `127.0.0.1` y no `localhost` porque en Windows `localhost` resuelve primero a `::1` y Docker publica Redis solo en IPv4; por defecto `mibus:v1:`; las pruebas usan uno distinto por fábrica). Fuera de Development la cadena es obligatoria al arrancar (salvo al generar el OpenAPI en build).
- Un solo `IConnectionMultiplexer` (`RedisConnection`) que se conecta de forma perezosa con `abortConnect=false` y `BacklogPolicy.FailFast`: la API arranca aunque Redis no esté y, con Redis caído, cada operación falla de inmediato en vez de esperar el timeout. Si el intento de conexión lanza una excepción no queda cacheado: el siguiente uso vuelve a intentar. La cadena se valida con `ConfigurationOptions.Parse` al arrancar (en todos los entornos): una cadena mal escrita impide arrancar.
- Claves (`{p}` = prefijo):

  | Clave | Tipo | Contenido |
  |---|---|---|
  | `{p}bus:{busId}` | HASH, `EXPIRE` 600 s renovado en cada escritura | `tenantId`, `lineId`, `direction`, `shiftId`, `tripId`, `tripSeq`, `routeId`, `routeLengthM`, `internalNumber`, `plate`, `lat`, `lng`, `recordedAtMs`, `speedKmh`, `heading`, `progressM`, `offRouteM`, `avgSpeedKmh`, `samples` (`"ms:m;ms:m"`, ≤ 11), `occupancy`, `occupancyAtMs`, `receivedAtMs` |
  | `{p}line:{lineId}:{outbound\|inbound}` | ZSET | member `busId`, score `recordedAtMs` |
  | `{p}tenant:{tenantId}:buses` | ZSET | ídem, para el panel |

  Números con cultura invariante; un valor nulo es un campo ausente. Sin nombre del chofer.
- **Scripts Lua** (todas las claves en `KEYS`; StackExchange.Redis usa `EVALSHA` y reintenta con `EVAL` ante `NOSCRIPT`):
  - `update_position`: compare-and-set. Se rechaza si el hash tiene `closedShiftId` igual al turno. Mismo turno: se rechaza si `tripSeq` es menor, o igual con `recordedAt` ≤ el guardado. Otro turno: se rechaza si `recordedAt` ≤ el guardado; si gana, borra el hash anterior (la ocupación del turno viejo no pasa al nuevo). Si el hash era de la misma línea y otro sentido (la primera posición de la vuelta nueva llegó antes que `start_trip`), saca el bus del ZSET del sentido viejo y devuelve un código distinto: con él la recepción difunde `BusRemoved(DirectionChanged)` al grupo viejo y a la central, y el `start_trip` posterior ya no hace nada. Escribe los campos (los nulos con `HDEL`; la ocupación se conserva), renueva el TTL, hace `ZADD` en la línea y la central, limpia de ambos ZSET los miembros con más de 10 min y **devuelve `occupancy` y `occupancyAtMs`** leídos después de escribir: el `BusMoved` se arma con eso (incluye una ocupación marcada antes de la primera posición y no pierde una marcada al mismo tiempo).
  - `start_trip` (cambio de sentido): solo si el hash es del mismo turno y de una vuelta anterior; saca el bus del ZSET del sentido viejo, guarda la vuelta nueva y borra `routeLengthM`, `progressM`, `offRouteM`, `avgSpeedKmh` y `samples` (la ocupación se conserva; la longitud la repone la siguiente posición, así el evento no espera a cargar la ruta). El bus vuelve a una línea con su siguiente posición: nunca se muestra con avance 0 y posición vieja.
  - `remove_bus` (cierre): si el hash es de **otro** turno no hace nada (un cierre tardío del turno reemplazado no borra el del turno nuevo). Si es del mismo turno, o el hash no existe o no tiene `shiftId`, lo borra, lo saca de los 3 ZSET y deja una marca `closedShiftId` con el mismo TTL para que un lote en vuelo o una ocupación tardía de ese turno no lo vuelvan a agregar. **Limitación aceptada:** hay un solo marcador por bus; si en esos 10 min se cierra otro turno del mismo bus sin posición, el marcador nuevo reemplaza al anterior y un lote muy tardío del primer turno podría volver a mostrar el bus hasta que expire (10 min).
  - `set_occupancy`: devuelve nil sin escribir si `closedShiftId` es el turno (ocupación tardía de un turno cerrado) o si el hash es de otro turno que ya tiene posición. Si es de otro turno sin posición lo borra; guarda `shiftId`, `occupancy` y `occupancyAtMs` y devuelve el hash. Funciona aunque todavía no haya posición.
- **Lecturas:** `ZRANGEBYSCORE (ahora − 10 min, +inf]` y `HGETALL` en pipeline; se descartan los miembros sin hash, sin posición o con `lineId`/`direction` (o `tenantId`, en la central) distintos. La limpieza perezosa es otro script Lua que, para cada miembro descartado, vuelve a mirar el hash y solo hace `ZREM` si **sigue** sin posición o inconsistente (no borra un bus que se escribió entre la lectura y la limpieza). Una lectura con un sentido no definido devuelve vacío sin tocar los ZSET. Las lecturas distinguen "Redis no disponible" de "vacío".
- `recordedAt` se guarda en milisegundos: la foto puede diferir del `BusMoved` en fracciones de milisegundo (las apps mandan milisegundos).

### Proyección (Hito 4b)
- `IRouteProjector` (Application) con `Utm19SRouteProjector` (Infrastructure, ProjNet): pasa la ruta a UTM una vez y precalcula la longitud acumulada; proyecta por segmentos con búsqueda binaria del rango de la ventana, sin asignaciones (equivale a `LengthIndexedLine.Project`, que se usa como oráculo en las pruebas). El avance se escala a `routes.length_m`, que es la longitud que se muestra.
- `RouteProjectionCache`: clave `routeId`, carga `geom` y `length_m` con `mibus_app` y el tenant del turno (anulación de tenant de `Tracking/Ingestion`), una sola carga por clave aunque lleguen lotes en paralelo, LRU de 500 rutas (`Tracking:Projection:MaxCachedRoutes`), guarda el tenant y no devuelve la ruta a otro. Nunca se invalida: una ruta publicada es inmutable y cada vuelta fija su `routeId`.
- **Ventana** (`Tracking:Projection`):
  - Con avance previo de la **misma vuelta**: `[prev − 100 m, prev + max(500 m, 2 × 80 km/h × Δt)]`, con Δt tope 10 min.
  - Primera posición de la vuelta (el estado guardado es de una vuelta anterior o no tiene avance): `[0, 1000 m]`. Sin ningún estado (Redis vacío o reiniciado) también se usa `[0, 1000 m]` si la posición es de los primeros 5 min de la vuelta (`TripStartGrace`); si no, proyección global.
  - Salto: si en la ventana la distancia a la ruta pasa de 150 m y la global es al menos 50 m menor, se usa la global (métrica `mibus.tracking.projection_jumps`).
  - Fuera de ruta: con `offRouteM` > 300 m el avance conserva el anterior (o la global si no hay anterior).
- **En el lote:** las aceptadas se ordenan por `recordedAt` y se proyectan encadenadas, cada una con la ruta de su vuelta. El encadenado empieza en el estado de Redis si la primera es más nueva, o en la global si es atrasada. Se proyectan **todas las aceptadas con vuelta, también las de un turno cerrado dentro de la gracia de 30 min** (Hito 4c: sin estado de Redis, desde el inicio de la vuelta o la global) y se guardan con `progressM` y `offRouteM`; Redis se lee y escribe solo con turno activo, y solo la más nueva va a Redis.
- **Velocidad promedio:** `samples` agrega `(recordedAtMs, progressM)` si pasaron al menos 30 s desde la última muestra, descarta las de más de 5 min y guarda como máximo 11; se reinicia al cambiar de vuelta. `avgSpeedKmh = (avance actual − avance de la muestra más vieja) / tiempo` si el intervalo es de al menos 60 s (si no, `null`); un valor negativo se toma como 0. Los límites 10–60 km/h son del ETA (Hito 4c), no de este valor.

### Eventos de turno (Hito 4b)
`IShiftLiveEvents` (`Application/Tracking/Live`) es el único punto, posterior al commit, que invalida la caché de turnos (siempre **antes** de tocar Redis) (prueba de arquitectura: nadie fuera de `Tracking` llama a `IActiveShiftCache.Invalidate`) y actualiza el estado vivo. Nunca lanza excepciones ni hace fallar la operación del turno:

| Evento | Efecto | Lo llaman |
|---|---|---|
| `ShiftOpenedAsync` | Invalida la caché | Inicio de turno |
| `TripStartedAsync` | Invalida la caché, `start_trip` y `BusRemoved(DirectionChanged)` al grupo viejo y a la central. Si la primera posición de la vuelta nueva gana la carrera, `update_position` difunde el `BusRemoved` y `start_trip` no repite nada | `switch-direction` |
| `ShiftClosedAsync` | `remove_bus`, `BusRemoved(ShiftEnded)` e invalida la caché | `end`, `force-close`, relevo (`Replaced`), suspender al chofer, bus a taller o de baja |
| `OccupancyReportedAsync` | `set_occupancy` y, si el bus ya tiene posición, un `BusMoved` inmediato | `PUT /driver/shifts/{id}/occupancy` |

### Degradación y backplane (Hito 4b)
| Componente | Sin Redis |
|---|---|
| Recepción (`SendPositions`) | Confirma igual; sin estado vivo ni difusión (aviso en el log como máximo cada 30 s y métrica `mibus.tracking.live_unavailable`) |
| `JoinLine` / `JoinTenant` | Se une al grupo y devuelve `[]` |
| `GET /public/lines/{id}/buses` y `GET /admin/live` | 503 `live-unavailable` con `Retry-After: 5` |
| `/health/ready` | `Degraded` con 200 |
| Ocupación | La fila en Postgres se guarda; Redis y la difusión se omiten |
| Eventos de turno | Solo invalidan la caché; el TTL limpia después |

Al volver Redis, el multiplexer se reconecta solo y la siguiente posición de cada bus repone su estado. **Backplane** de SignalR: `SignalR:UseRedisBackplane` (por defecto `false` en todos los entornos); con `true` usa `AddStackExchangeRedis` reutilizando el mismo multiplexer y el canal `{KeyPrefix}signalr`. Con el backplane encendido y Redis caído, las difusiones entre nodos se pierden mientras dure el corte. `Tracking:LineBroadcastMinInterval` (limitar `BusMoved` por línea) **no** se implementó: se decide con mediciones en el Hito 6, junto con MessagePack.

### Historial de posiciones (Hito 4c)
- **Writer en la API** (`PositionHistoryWriter`, `Infrastructure/Tracking/History`; `IPositionIngestionObserver` + `BackgroundService`). Al terminar cada lote, la recepción le pasa las posiciones `Accepted` con vuelta (también las de un turno cerrado dentro de la gracia de 30 min), ya proyectadas; `progress_m` y `off_route_m` se redondean a metros. Van a un `Channel` acotado (`Tracking:History:ChannelCapacity` = 100.000, `DropOldest`; cada descarte suma `mibus.positions.dropped`).
- **Vaciado:** cada `FlushInterval` (1 s) o al juntar `MaxRowsPerFlush` (2.000) filas. Agrupa por central y, en **una** conexión del data source `App` (`mibus_app`) y una transacción, fija `set_config('app.tenant_id', t, true)` por central y hace `INSERT INTO positions … SELECT … FROM unnest(@arrays) ON CONFLICT (bus_id, recorded_at) DO NOTHING` (`geom` con `ST_SetSRID(ST_MakePoint(lng, lat), 4326)`). Reenviar un lote no duplica filas.
- **Errores:** si la base rechaza datos (SQLSTATE de clase 22 o 23, p. ej. `23514` por una fecha sin partición o un `CHECK`), se reintenta fila por fila una vez y las que fallan se descartan (`mibus.positions.rejected`, log como máximo cada 30 s). Los errores **transitorios** (lista explícita en `PositionWriteErrors.IsTransient`: conexión o timeout sin SQLSTATE, clase `08`, `40001`, `40P01`, `55P03`, clase `53` y `57P0x`) se reintentan con backoff de 1 a 30 s conservando el lote mientras el canal sigue acumulando hasta su tope. Cualquier **otro** `PostgresException` (p. ej. `42501` por permisos o un objeto que falta) se reintenta igual, pero tras 3 fallos (`Tracking:History:NonTransientRetries`) el lote pasa a fila por fila y las filas que fallan se descartan, para que un error permanente no frene el historial para siempre.
- **Estado del writer en Redis:** `PositionHistoryStatusPublisher` (API) revisa el writer cada 5 s y, si los vaciados están fallando o el canal pasa del 80 %, escribe `{p}history:behind` con TTL de 30 s. El Worker no cierra turnos por inactividad ni mide vueltas mientras esa clave exista (con varios nodos basta que uno esté atrasado). Si la API muere, la clave vence sola.
- **Apagado:** `StopAsync` vacía el canal con un tope de 10 s (`ShutdownDrainTimeout`). Si la API muere sin apagado ordenado se pierde ~1 s de historial (aceptado).
- **Métricas** (`MiBus.Tracking`): `mibus.positions.written`, `.dropped`, `.rejected`, `.flush.duration` (ms) y `.channel.depth`. Se leen con `dotnet-counters monitor -n MiBus.Api --counters MiBus.Tracking`.
- **Consultas** (`IPositionHistory`, SQL parametrizado en `Infrastructure` sobre la conexión del `MiBusDbContext` con su tenant): última actividad por turno (`recorded_at` y `received_at` máximos) y longitud de una vuelta. Además de RLS, cada consulta filtra `p.tenant_id = app_tenant_id()` (defensa en profundidad, por si RLS se desactivara por error). La de la vuelta se verificó con `EXPLAIN` bajo RLS: usa `(trip_id, recorded_at)` y descarta las particiones fuera del rango.

**Métricas de campo** (reemplazan a `/poc/stats`): como superusuario, o como `mibus_app` tras `SELECT set_config('app.tenant_id', '<tenant>', false)`:
```sql
WITH p AS (
    SELECT shift_id, recorded_at, received_at,
           recorded_at - lag(recorded_at) OVER (PARTITION BY shift_id ORDER BY recorded_at) AS gap
    FROM positions
    WHERE shift_id = '<turno>' AND recorded_at >= now() - interval '1 day'
)
SELECT shift_id,
       count(*)                                                   AS posiciones,
       count(*) FILTER (WHERE gap > interval '15 seconds')        AS huecos_15s,
       percentile_cont(0.5)  WITHIN GROUP (ORDER BY extract(epoch FROM received_at - recorded_at)) AS latencia_p50_s,
       percentile_cont(0.95) WITHIN GROUP (ORDER BY extract(epoch FROM received_at - recorded_at)) AS latencia_p95_s,
       max(extract(epoch FROM received_at - recorded_at))         AS latencia_max_s
FROM p
GROUP BY shift_id;
```
(Sin el filtro por `shift_id` da el resumen de todos los turnos del día; la latencia arrastra el desfase del reloj del celular.)

### Resultados de campo (Hito 1)
Pixel 10 Pro XL, Android 17, build profile, túnel `cloudflared`:

| Escenario | HTTP | SignalR |
|---|---|---|
| E1 línea base (pantalla encendida, Wi-Fi) | 100 % | 100 % |
| E2 pantalla bloqueada + datos móviles (~20 min, entró en deep doze) | 100 % · ~1,1 MB/h · ~94 mAh/h | 100 % · **~0,6 MB/h · ~56 mAh/h** |
| E4 modo avión ~2 min (cola) | 23/23 en un lote | 20/20 en un lote, reconexión inmediata |
| E6 API caída ~60 s | — | 13/13, reconexión sola |
| E7 cerrar desde recientes | — | sigue enviando (mismo proceso) |
| E8 proceso matado por el sistema | — | Android reinicia el servicio en ~5 s, sesión nueva, **sin** `ACCESS_BACKGROUND_LOCATION` |
| R1 pasajero: segundo plano, API caída, modo avión | — | reconecta solo y vuelve a recibir |

Hallazgos que pasan a otros hitos:
- **No hace falta "permitir todo el tiempo"** (`ACCESS_BACKGROUND_LOCATION`) con el servicio en primer plano iniciado desde la app. Simplifica permisos y la revisión de Google Play.
- **"Forzar detención"** (usuario o fabricante) detiene el servicio hasta reabrir la app → onboarding del chofer (Hito 5) y alerta "sin señal" (Hito 8).
- **La cola en memoria se pierde si muere el proceso** → SQLite en el Hito 5.
- **El pasajero tarda ~30 s en notar un corte** (keepalive 15 s / timeout 30 s) y puede ver un bus "congelado" → en el Hito 6, marcar buses sin actualizar hace > 15 s y bajar los tiempos de keepalive/timeout. Al volver de segundo plano los primeros intentos fallan ~1–2 s mientras Android devuelve la red → esperar ~1 s o reintentos más cortos.
- Un WebSocket abierto por datos móviles sigue en datos al volver el Wi-Fi hasta que se corta.
- El reloj del celular puede ir ~1 s adelantado: la latencia `receivedAt - recordedAt` no es fiable sin corregir el desfase.
- **No verificado** (se aceptó el riesgo al cerrar el hito): viaje real en bus (E11) y un Android económico con gestores de batería del fabricante (Xiaomi, Samsung, Tecno…). Repetir E2/E8 en uno de esos equipos durante el Hito 5.

## ETA, bus delante/detrás y ocupación
- **ETA (Hito 4c):** `GET /public/lines/{id}/eta?dir=Outbound|Inbound&lat=&lng=` (anónimo, rate limit público, `Cache-Control: no-store`, compresión). `EtaService` (`Application/Tracking/Eta`):
  1. Valida `dir`, `lat` y `lng` (obligatorios; dentro de `Geography:ServiceArea`, si no 400) y que la línea sea pública (`IPublicLineDirectory`, si no 404).
  2. Lee los buses vivos de la línea y sentido (503 `live-unavailable` sin Redis) y descarta los que reportaron hace más de 2 min, están a más de 300 m de la ruta o no tienen avance.
  3. Agrupa por central y `routeId` (una vuelta fija su versión de ruta) y proyecta al pasajero **globalmente** sobre cada ruta con `IRouteProjectionSource.GetAsync(tenantId del estado vivo, routeId)`: el tenant sale del estado vivo, **nunca de la petición**. Si cargar una ruta falla (base caída, ruta borrada), ese grupo se omite y se registra; si fallan **todos**, responde 503 `live-unavailable`. Nunca 500.
  4. Toma solo los buses con avance menor al del pasajero: `distanceM = avance del pasajero − avance del bus`, `speedKmhUsed = clamp(avgSpeedKmh ?? speedKmh ?? 10, 10, 60)` y `etaSeconds = ceil(distanceM / velocidad)`. Ordena por ETA y devuelve como máximo 5 (`Tracking:Eta`).
  5. `routeId`, `routeLengthM`, `passengerProgressM` y `distanceToRouteM` son de la ruta con más buses (si empatan, la de mayor `tripSeq`); cada bus lleva su `routeId`. `farFromRoute = distanceToRouteM > 500` (el ETA se calcula igual). Sin buses utilizables: `buses: []` y los datos de ruta en `null`, sin cargar ninguna ruta.

  Respuesta: `{lineId, direction, routeId, routeLengthM, passengerProgressM, distanceToRouteM, farFromRoute, computedAt, buses: [{busId, internalNumber, plate, routeId, progressM, distanceM, etaSeconds, speedKmhUsed, occupancy, recordedAt}]}`, sin datos internos (turno, chofer, `offRouteM`). **Excepción documentada:** proyecta con la `geom` completa leída por `mibus_app` (a través de la caché de proyección y su anulación de tenant, que solo puede usar `Tracking/Ingestion`), por eso vive en `Tracking/Eta` y no en `Public`; una prueba de arquitectura impide que `Tracking/Eta` use `IPublicDbContext` o la anulación de tenant directamente. **Limitación:** en rutas raqueta la proyección global del pasajero toma el punto más cercano y cerca del cruce puede elegir el tramo equivocado. Más adelante: velocidad histórica por tramo y hora.
- **Bus delante/detrás (para el chofer, Hito 4c):** `neighbors` en la confirmación de `SendPositions` y en `GET /driver/me/assignment` (ver "Tiempo real").
- **Avance propio (para el chofer, Hito 5):** `progress` en la confirmación de `SendPositions` y en `GET /driver/me/assignment` (ver "Tiempo real").
- **Ocupación:** la marca el chofer con `PUT /driver/shifts/{id}/occupancy` (`Empty`/`Seats`/`Full`; 204; repetir el mismo nivel antes de 10 s no agrega fila; 404 si el turno es de otro chofer; 409 `shift-closed`). Se guarda en `occupancy_reports`, va al estado vivo y se difunde con un `BusMoved`. Si lleva más de 20 min sin actualizarla (`Tracking:Live:OccupancyStaleAfter`), `occupancy` llega `null` ("sin dato reciente"). `DriverShiftResponse.occupancy` devuelve la última marca del turno.

## Worker (Hito 4c)
Proceso aparte (`MiBus.Worker`, `Host.CreateApplicationBuilder`). Necesita `ConnectionStrings:App` (`mibus_app`), `ConnectionStrings:Platform` (`mibus_platform`) y `ConnectionStrings:Redis` (en Development `127.0.0.1:6379`, por el mismo motivo que la API); `Redis:KeyPrefix` debe ser el mismo que el de la API.
- **Tenant:** `WorkerTenantContext` (scoped) implementa `ITenantContext` y la anulación de tenant; sin anulación no hay tenant (falla cerrado). `TenantJobRunner` lista las centrales `Active` con `PlatformMaintenanceService` (`mibus_platform`, `Application/Platform/Maintenance`) y, por cada una, crea un scope, aplica `Override(tenantId)` y ejecuta el trabajo como `mibus_app` (filtro + RLS); un error en una central se registra y no corta a las demás.
- **Horarios:** cada tarea es un `BackgroundService` con `TimeProvider`; corre una vez al arrancar y luego por intervalo o a una hora de La Paz (`BoliviaTime.NextOccurrence`).
- **Un solo Worker desplegado** (restricción documentada, sin locks distribuidos). Todas las tareas son idempotentes: dos instancias cerrarían o medirían dos veces sin hacer daño, pero se despliega una.

| Tarea | Cuándo | Rol | Qué hace |
|---|---|---|---|
| `PositionsPartitionJob` | Al arrancar y a diario a las 03:30 | `mibus_platform` | `app_maintain_positions_partitions(2, 90)`: crea los meses que falten y borra los vencidos; registra cada acción. **Bloqueo:** `CREATE TABLE … PARTITION OF` y `DETACH PARTITION` (sin `CONCURRENTLY`, que no puede ir dentro de una función) toman `ACCESS EXCLUSIVE` sobre `positions`, así que frenan el writer y las consultas del historial mientras duran (milisegundos: son operaciones de catálogo). La función fija `lock_timeout = 5s`: si no consigue el bloqueo falla, se registra y se reintenta al día siguiente (hay 2 meses de margen y la retención es un mínimo). Por eso corre a las 03:30, con la flota parada |
| `RefreshTokenPurgeJob` | Al arrancar y a diario a las 04:00 | `mibus_platform` | `ExecuteDelete` de `refresh_tokens` con `expires_at < ahora − 1 día` en tandas de 5.000 hasta que no queden (la política restrictiva impide borrar uno vigente) |
| `ShiftAutoCloseJob` | Cada 5 min | `mibus_app` por central | Corte diario y luego inactividad (ver "Turnos y vueltas"); después del commit saca el bus de Redis (`remove_bus`) y avisa a la API por el relay. Sin Redis o con el historial atrasado omite la inactividad (el corte diario corre igual) |
| `TripDistanceJob` | Cada 1 min | `mibus_app` por central | Se omite mientras exista `{p}history:behind` o Redis no responda. Hasta 200 vueltas con `ended_at` entre hace 90 días y hace 35 min (`SettleDelay`, como mínimo la gracia de 30 min en que el chofer aún puede enviar posiciones de un turno cerrado + 5 min) y `distance_m` nulo: `ST_Length(ST_Simplify(ST_Transform(ST_MakeLine(geom ORDER BY recorded_at), 32719), 10))` sobre sus posiciones, redondeado y guardado con `ExecuteUpdate` (0 con 0 o 1 posición). `ST_Simplify` a 10 m en UTM quita el ruido del GPS detenido (sin él suma decenas de metros por minuto). Las posiciones que lleguen después no lo actualizan |

**Relay del Worker a la API:** el Worker no aloja SignalR. Tras cerrar un turno publica en Redis pub/sub (canal `{KeyPrefix}events`) un JSON `ShiftClosedRelay {eventId, tenantId, shiftId, driverId, busId, lineId, direction?, reason}` (`direction` viene de `remove_bus`: `null` si el bus no estaba en Redis). Cada nodo de la API lo recibe en `LiveEventRelaySubscriber` y llama a `IShiftLiveEvents.ShiftClosedElsewhereAsync`, que **siempre** invalida la caché de turnos del chofer y, si hay `direction`, difunde `BusRemoved(ShiftEnded)` solo si gana `SET {p}relay:{eventId} 1 NX EX 60` (con varios nodos y backplane, el evento llega una sola vez). Antes de difundir, el nodo confirma en la base (`IShiftStatusReader`, como `mibus_app` con el tenant del mensaje) que el turno ya no está `Active`; si sigue activo o la consulta falla, no difunde (solo invalida la caché). Así un mensaje falso o adelantado no puede sacar un bus que sigue en servicio. Si Redis no está disponible el aviso se pierde: la caché de turnos vence en 15 s y el bus ya no está en la foto. Se eligió frente a no avisar (el pasajero vería el bus congelado) y frente a mover el cierre automático a la API.

**Redis en producción (Hito 9):** el canal `{p}events`, las claves `{p}seen:*` y `{p}history:behind` y el estado vivo se confían a quien pueda escribir en Redis, así que Redis no puede quedar abierto: ElastiCache en subred privada, **TLS en tránsito** (`ssl=true` en la cadena), **AUTH/ACL** con un usuario por proceso (API y Worker) limitado a las claves `{KeyPrefix}*` y al canal `{KeyPrefix}events` (`~mibus:* &mibus:events` y solo los comandos que usan: `GET/SET/DEL/EXISTS`, `EVALSHA/EVAL`, `PUBLISH/SUBSCRIBE` y los del backplane de SignalR), sin `FLUSHALL`, `CONFIG` ni `KEYS`.

Configuración (`appsettings.json` del Worker; todo se valida al arrancar):

| Clave | Por defecto |
|---|---|
| `Worker:Partitions:MonthsAhead` / `RetentionDays` / `RunAtLocal` | 2 / 90 / `03:30` |
| `Worker:RefreshTokens:RunAtLocal` / `BatchSize` | `04:00` / 5000 |
| `Worker:Shifts:Interval` / `InactivityTimeout` / `DailyCutoffLocal` | `00:05:00` / `01:00:00` / `03:00` |
| `Worker:TripDistance:Interval` / `SettleDelay` / `BatchSize` / `SimplifyToleranceM` | `00:01:00` / `00:35:00` (mínimo validado) / 200 / 10 |

En la API: `Tracking:History:*` (ver "Historial de posiciones"), `Tracking:Eta:MinSpeedKmh` 10, `MaxSpeedKmh` 60, `MaxReportAge` `00:02:00`, `MaxOffRouteM` 300, `FarFromRouteM` 500, `MaxBuses` 5 y `Tracking:Neighbors:RefreshInterval` `00:00:10`.

## Alertas (Worker)
| Alerta | Condición inicial (configurable por central) |
|---|---|
| Fuera de ruta | > 300 m de la ruta durante > 3 min |
| Detenido | velocidad ≈ 0 durante > 10 min fuera de los extremos de la ruta |
| Sin señal | > 2 min sin posiciones con turno activo |
Se cierran solas cuando la condición desaparece; el panel puede marcarlas como atendidas con una nota.

## Turnos y vueltas (Hito 4a)
- El chofer **elige cualquier bus `Active`** de su central sin turno activo (`GET /driver/buses`); la línea sale del bus. `GET /driver/me/assignment` sugiere el último bus que usó y avisa la licencia (`licenseExpired`, `licenseExpiringSoon` desde 30 días). La central (TenantAdmin u operador) también puede abrir un turno por un chofer (`POST /admin/shifts`).
- **Extremos de la ruta (Hito 5):** `DriverBusOptionResponse` (`GET /driver/buses`, `suggestedBus`) y `DriverShiftResponse` (`activeShift`, `GET /driver/shifts/{id}` y las respuestas de iniciar, cambiar de sentido y terminar) traen `routeEnds: [{direction, fromName, toName}]` para "Ida a La Cancha" / "hacia Cala Cala": primer y último punto de referencia por `progress_m` (empate por nombre) de la ruta **publicada** de cada sentido de la línea, `Outbound` primero. Nombres `null` si la ruta no tiene puntos de referencia (la app muestra solo "Ida"/"Vuelta"); un sentido sin ruta publicada no aparece. Sale de la ruta publicada actual de la línea, no de la versión fijada en la vuelta. Una consulta por respuesta para todas las líneas de la página (`RouteEndQueries`, `line_id = ANY(...)`), como `mibus_app` con filtro y RLS; el `EXPLAIN` bajo RLS usa un índice parcial de rutas publicadas y `ix_route_landmarks_route_id_progress_m` para cada extremo, sin `Seq Scan`. Sin migraciones: si más adelante se quiere un letrero editable (`headsign`), cambia el origen del dato y no el contrato.
- Un turno activo por bus y por chofer (índices únicos parciales). **Licencia vencida** (fecha de La Paz) → 422 `license-expired`.
- **Relevo:** si el bus tiene turno de otro chofer → 409 `bus-in-shift` con interno y chofer; reenviando con `takeover: true` el turno anterior pasa a `Replaced` (auditado `shift.taken_over`).
- Una vuelta (`Trip`) empieza al iniciar el turno o al cambiar de sentido (`switch-direction`, idempotente) y fija la **ruta publicada** de ese sentido (`route_id`; 422 `no-published-route` si no hay). Termina al cambiar de sentido o al cerrar el turno. **Distancia (Hito 4c):** el Worker la calcula 2 min después de cerrada la vuelta desde `positions` (ver "Worker") y desde entonces `GET /driver/shifts` devuelve `distanceKm`.
- Cierre: `end` (idempotente) por el chofer, `force-close` por la central (`ForceClosed`, auditado) y automático al suspender al chofer o pasar el bus a `Workshop`/`Retired`. **Cierre automático (Hito 4c, Worker, estado `AutoClosed`, auditado `shift.auto_closed` como `System`):** por **inactividad** (turno `Active` iniciado hace más de 60 min y sin señal del celular en 60 min; `ended_at` = `recorded_at` de la última posición, o `started_at` si no tuvo ninguna, para que los reportes de horas no cuenten la hora sin señal) y por el **corte diario** (turnos `Active` iniciados antes del último 03:00 de La Paz; idempotente y sin guardar estado de programación). En ambos casos `ended_at` nunca queda antes del inicio ni del fin de la última vuelta: es el máximo entre el valor calculado y el `ended_at` (o `started_at` si sigue abierta) de cada vuelta, y las vueltas abiertas se cierran con ese mismo valor (p. ej. un cambio de sentido a las 03:10 deja el turno cerrado a las 03:10, no a las 03:00).
  **Señal de vida:** la principal es la clave `{p}seen:{shiftId}` de Redis (ms de la recepción, TTL 6 h), que la API escribe en cada lote de un turno activo **aunque todas sus posiciones se rechacen** (p. ej. por precisión baja bajo techo): el celular sigue vivo. El historial (`received_at` máximo de los últimos 1 día) es el respaldo. Antes de cerrar, ya con el turno cargado, vuelve a leer ambas señales y el estado del writer y solo cierra si sigue inactivo. **No** cierra por inactividad si Redis no responde (no puede ver la señal principal) ni mientras exista `{p}history:behind` (el historial puede estar atrasado): en ambos casos lo registra y espera la siguiente pasada; el corte diario corre igual. Si el chofer cierra al mismo tiempo gana uno (`xmin`) y el otro se omite. Desde el Hito 4b todo cambio o cierre de turno pasa por los eventos de turno (ver arriba): el bus sale de la foto y se difunde `BusRemoved`.
- Errores: `license-expired`, `driver-in-shift` (con `shiftId`), `bus-in-shift` (también al cambiar la línea de un bus con turno activo), `bus-unavailable`, `driver-unavailable`, `no-published-route`, `shift-closed` (también ante un cierre concurrente y por `MB002`), `line-has-active-shifts` (desactivar una línea con turnos activos, con `activeShifts`) y `conflict` (otra solicitud cambió el turno al mismo tiempo).
- **Concurrencia:** `shifts` usa `xmin` como versión de fila (un cambio de sentido invalida un cierre cargado antes y viceversa). Triggers diferidos `trips_require_active_shift` y `shifts_close_open_trips_first` (código `MB002`) impiden una vuelta abierta en un turno no activo. El inicio de turno relee chofer, bus y línea con `FOR SHARE` dentro de su transacción; suspender un chofer, cambiar un bus o desactivar una línea toman `FOR UPDATE` antes de buscar turnos activos (`IRowLocks`). Se aceptan posiciones hasta 10 s después de `ended_at` por el desfase del reloj del celular. `GET /driver/shifts?period=Today|Week|Month` (semana desde el lunes, fechas de La Paz) devuelve el resumen y la lista.

## Autenticación y roles
| Usuario | Método |
|---|---|
| Pasajero | Anónimo en el MVP (sin login). Un id de instalación para las notificaciones. |
| Chofer | CI + PIN asignado por la central; el token queda atado al dispositivo. JWT de 15 min + refresh token. |
| Panel | Correo + contraseña + TOTP (2FA). JWT en cookie httpOnly + refresh token. |

Roles: `PlatformAdmin`, `TenantAdmin`, `TenantOperator`, `Driver`. Autorización por políticas de ASP.NET Core; el panel solo oculta lo que el usuario no puede usar.

### Implementación (Hito 2b)
- **Sin ASP.NET Core Identity completo:** tablas propias (`users`, `drivers`, `refresh_tokens`, `user_recovery_codes`) y `PasswordHasher<T>` (PBKDF2) detrás de `IPasswordHasher`. El login y el refresh usan `PlatformDbContext` (`mibus_platform`) solo desde `Application/Identity/Login`.
- **JWT HS256:** `iss=mibus-api`, audiencias separadas **`mibus-panel`** y **`mibus-driver`**, 15 min, `ClockSkew` 30 s. Claims `sub`, `tenant_id` (sin él en PlatformAdmin), `role`, `jti`; el chofer además `driver_id` y `device_id`. Nunca `bus_id`/`line_id`/`direction` (salen del turno en el Hito 4).
- **Refresh tokens** opacos de 256 bits guardados como SHA-256, rotan en cada uso dentro de una familia; reutilizar uno ya rotado revoca toda la familia (auditado como `refresh_token.replay_detected`). Cada token guarda el `security_stamp`: cambiar contraseña/PIN, suspender o desvincular el celular rota el stamp e invalida las sesiones. Panel: 12 h deslizante, máximo 7 días. Chofer: 30 días deslizante (tope 365) y **gracia de 2 min** con el mismo `device_id` (si la respuesta se perdió por mala señal, reenviar el token recién rotado vuelve a rotar en vez de cerrar la sesión). La rotación es atómica (`ExecuteUpdate` condicional).
- **Panel:** login en dos pasos. `POST /auth/login` devuelve `status` = `Authenticated` | `MfaRequired` | `MfaSetupRequired` | `PasswordChangeRequired` y un `challengeToken` (JWT de 5 min, audiencia `mibus-challenge`); luego `/auth/login/mfa`, `/auth/mfa/setup` + `/auth/mfa/confirm` o `/auth/password/initial`. Tokens en cookies httpOnly `__Host-mibus_at` y `__Secure-mibus_rt` (`Path=/auth`, `Secure`, `SameSite=Strict`); en métodos no seguros con cookie se exige un `Origin` permitido (403 `origin-not-allowed`). Cambiar la contraseña revoca todas las sesiones salvo la actual.
- **TOTP obligatorio para todos los usuarios del panel** (`Otp.NET`): pasos de 30 s, ventana ±1, anti-replay con `users.totp_last_step` (también contra peticiones simultáneas). El secreto se guarda cifrado con AES-GCM (`Auth:TotpEncryptionKey`, prefijo `v1:`, el id del usuario como dato asociado). 10 códigos de recuperación de un solo uso (SHA-256), regenerables con un TOTP válido.
- **Chofer:** `POST /driver/auth/login {ci, pin, deviceId, deviceModel?, tenantSlug?}`; tokens en el cuerpo (`Authorization: Bearer`). **Confianza en el primer uso:** el primer login correcto vincula el celular (auditado); otro celular → 403 `device-not-linked` hasta que la central lo desvincule. **Un mismo celular puede estar vinculado a varios choferes** (celular del bus). Si el CI valida en más de una central y no vino `tenantSlug` → 409 `tenant-selection-required` (la lista solo se revela tras un PIN correcto).
- **Límite de intentos:** bloqueo por cuenta tras 5 fallos (contraseña, PIN o TOTP) durante 15 min, con el contador incrementado **atómicamente en la base** (no se evade con peticiones en paralelo); una contraseña correcta no reinicia el contador mientras falte el TOTP. Rate limiting por IP (~30/min) en los endpoints de login y una política aparte más holgada para los refresh (`Auth:RefreshPermitsPerMinute`, 600 por defecto), por el CGNAT de los operadores móviles. **En producción** necesita `ForwardedHeaders` detrás del balanceador (Hito 9).
- **Políticas:** `Platform`, `TenantStaff`, `TenantAdmin`, `Panel` (cualquier rol de panel con audiencia `mibus-panel`) y `Driver` (audiencia `mibus-driver`). Un token de chofer contra el panel → 403.
- **Errores** como ProblemDetails con `type` estable: `invalid-credentials`, `invalid-challenge`, `invalid-refresh-token`, `device-not-linked`, `driver-suspended`, `tenant-suspended`, `tenant-selection-required`, `origin-not-allowed`, `conflict` (409, regla de estado), `duplicate` (409, unicidad violada; mensaje en es-BO y extensión `field`), `business-rule` (422, invariante del dominio), `refresh-conflict` (409: el token se rotó hace ≤ 5 s por otra petición del mismo usuario o celular; el cliente reintenta con el último token que tiene, sin revocar nada), `mfa-unavailable` (503: no se pudo descifrar el secreto TOTP, p. ej. clave rotada), `too-many-requests` (con `Retry-After`).
- **Configuración:** `Auth:Jwt:SigningKey` (Base64, ≥32 bytes) y `Auth:TotpEncryptionKey` (Base64, 32 bytes), generadas con `openssl rand -base64 32`; `Auth:AllowedOrigins`. Valores de desarrollo en `appsettings.Development.json`; fuera de Development el arranque falla si faltan, son cortas, son las de desarrollo o `AllowedOrigins` está vacío (salvo al generar el OpenAPI en build).
- **Hub con cookie:** si `/hubs/tracking` se autentica por cookie (sin `Authorization` ni `access_token`), exige un `Origin` permitido (WebSockets no tiene CORS y `SameSite` no cubre subdominios hermanos). La vinculación del primer celular es atómica (`UPDATE ... WHERE device_id IS NULL`).
- **Riesgos aceptados:** (1) el `deviceId` lo declara el cliente y no prueba posesión del celular: quien robe un refresh recién rotado y conozca el `deviceId` puede aprovechar la gracia de 2 min o la confianza en el primer uso; si hace falta, en el Hito 5 se puede sumar un secreto de dispositivo en el Keystore de Android. (2) Hay una señal de tiempo débil para enumerar correos o CI (una cuenta existente hace más trabajo que una inexistente). (3) ~~`refresh_tokens` crece sin límite~~: resuelto en el Hito 4c (el Worker borra a diario los vencidos hace más de 1 día). (4) El panel debe tener un solo refresh en curso compartido entre peticiones (Hito 7).
- **Administración (Hito 2c):** el CRUD de la central (`/admin/*`) usa `MiBusDbContext` (`mibus_app`, filtro + RLS): un recurso de otra central responde **404**. Las lecturas de flota y líneas admiten `TenantStaff`; las mutaciones y **todo `/admin/users`** exigen `TenantAdmin` (el operador no ve usuarios, como dice `04-panel-web.md`). `/platform/tenants*` exige `Platform` y usa `PlatformDbContext`. `POST /admin/users/{id}/reset-access` también corre como plataforma (borra los códigos de recuperación, tabla exclusiva de `mibus_platform`), filtrando explícitamente por el `tenant_id` del claim y excluyendo PlatformAdmins.
- **Credenciales mostradas una sola vez:** el PIN del chofer (6 dígitos, RNG criptográfico) al crearlo o restablecerlo y la contraseña temporal del usuario al crearlo o restablecer su acceso. Nunca se guardan en claro ni en la auditoría.
- **Riesgos aceptados de administración:** (1) al deshabilitar, degradar, restablecer el acceso o suspender una central, el access token vigente sigue valiendo hasta 15 min (el refresh se corta de inmediato). (2) La regla "no quitar al último TenantAdmin" tiene una carrera posible (dos admins que se deshabilitan entre sí a la vez); se recupera con `POST /platform/tenants/{id}/admins`. (3) El correo y la placa son únicos globales: el 409 `duplicate` revela que un correo o una placa existen en otra central (la placa es pública; el correo solo lo prueba un TenantAdmin).
- **Hub:** solo JWT en todos los entornos desde el Hito 4a (Bearer o `access_token`; el panel también puede usar la cookie con `Origin` permitido para `JoinTenant`, Hito 4b).

### Datos de desarrollo (seed)
`dotnet run --project backend/src/MiBus.Api -- seed` (solo Development, **solo contra una base local** y con `ConnectionStrings__Migrator` definida, porque crea su PlatformAdmin por el mismo camino que `create-platform-admin`; idempotente; con los ids de la PoC del Hito 1). Credenciales **solo de desarrollo**:

| Rol | Acceso | TOTP |
|---|---|---|
| PlatformAdmin | `plataforma@mibus.dev` / `mibus-dev-2026` | `JVUUE5LTFVSGK5RNKRHVIUBNGIYDENRB` |
| TenantAdmin (Central de prueba) | `admin@central-prueba.dev` / `mibus-dev-2026` | el mismo secreto |
| TenantOperator | `operador@central-prueba.dev` / `mibus-dev-2026` | sin TOTP (recorre el setup) |
| Chofer | CI `7000001`, PIN `111111` (Carlos Mamani Quispe) | — |
| Chofer | CI `7000002`, PIN `222222` (Roberto Choque Flores) | — |

**Central de carga (Hito 4c):** `dotnet run --project backend/src/MiBus.Api -- seed-load [--buses 1-2000]` (solo Development y base local; idempotente; no necesita `ConnectionStrings__Migrator` porque no crea usuarios del panel) crea `central-carga` (`…ca00`) con hasta 20 líneas `C01`…`C20` que copian las rutas de la 105, 100 buses por línea (internos `001`…`100`) y un chofer por bus (CI `8000001`…, PIN `123456`, solo desarrollo).

Central `central-prueba` (`…0001`), línea 105 (`…0105`) con su ruta de ida y vuelta publicada (**aproximada, solo desarrollo**: 4535 m, 6 y 5 puntos de referencia), zonas aproximadas "Cochabamba (Cercado)" y "Quillacollo" y una tarifa vigente (Cercado↔Cercado: General Bs 3,00, Estudiante 50 % = Bs 1,50, Adulto mayor por definir; Cercado↔Quillacollo: General Bs 4,50), buses `…b001` (interno 12, placa `9001XYZ`) y `…b002` (interno 27, placa `9002XYZ`).

## Rutas (Hito 3a)
- Versiones `Draft` → `Published` → `Archived`; como máximo un borrador y una publicada por (línea, sentido) (índices únicos parciales). Publicar archiva la anterior en la misma transacción (`status` es token de concurrencia: publicaciones simultáneas → una gana, el resto 409). Editar una publicada = `POST /admin/routes/{id}/draft`, que copia geometría y puntos a un borrador nuevo. Solo los borradores se editan o borran. Un **trigger** (`55000`, respondido como 409 `conflict`) impide modificar o borrar rutas y puntos de referencia que no sean borrador, salvo el paso a publicada y de publicada a archivada.
- **Geometría** `LineString` 4326 (GeoJSON `LineString` o `Feature`): 2–5000 vértices, 500 m–100 km, dentro del área de servicio `Geography:ServiceArea` (por defecto lng −66,60…−65,60, lat −17,80…−17,20), sin saltos > 1 km entre vértices; los duplicados consecutivos se quitan. Las rutas **raqueta** (se cruzan a sí mismas) se aceptan con advertencia `self-intersection`; extremos de ida y vuelta separados > 500 m → `endpoints-apart`.
- Al guardar se calculan en **EPSG:32719 con ProjNet** (`IRouteGeometryCalculator`) `length_m` y `display_geom` (Douglas-Peucker a 5 m, 6 decimales), que es la que recibe el pasajero. La `geom` completa queda para la proyección del Hito 4, que debe leerla por `mibus_app`, no por la ruta pública.
- Puntos de referencia ordenados por su proyección sobre la ruta (`progress_m`), enviados en el orden del recorrido (en rutas raqueta cada punto se proyecta desde el avance del anterior); se rechaza uno a más de 150 m. Cuerpo máximo de `POST`/`PUT /admin/routes`: 1 MB (413 `payload-too-large`).
- **Público:** ETag débil (SHA-256) con 304, `Cache-Control: public` (`max-age=300` el detalle, `60` las cercanas), compresión Brotli/Gzip solo en `/public/*` (no llevan secretos) y rate limiting por IP (`Public:PermitsPerMinute`, ~300; IPv6 agrupado por /64). Con el CGNAT de los operadores, muchos pasajeros comparten IP pública: en producción el límite se ajusta con datos reales, requiere `ForwardedHeaders` detrás del balanceador (Hito 9) y conviene un CDN delante de `/public/*` (el `Cache-Control: public` ya lo permite). El rol `mibus_public` tiene `CONNECTION LIMIT` y `statement_timeout` propios (`01-roles.sh`).

## Zonas y tarifas (Hito 3b)
- **Zonas** (`/admin/zones`, solo TenantAdmin): polígonos 4326 de la central, compartidos entre líneas, no versionados (cambiar un límite afecta de inmediato a `fare-quote`). Entrada solo `Polygon` sin huecos (3–2000 puntos, 1 ha–1000 km², dentro del área de servicio; el anillo se cierra y orienta solo). Nombre único sin distinguir mayúsculas entre las activas. **No pueden solaparse** (> 1000 m² en EPSG:32719): lo impide un trigger con un lock por central (`MB001` → 422). Se archivan, nunca se borran; no se archiva una zona usada en un borrador o en una tabla vigente o programada (409).
- **Tablas de tarifas** (`/admin/fares`: lectura TenantStaff, escritura TenantAdmin): una por línea con versiones `Draft` → `Published` → `Archived`; un borrador por línea. `effectiveFrom` vacío = rige al publicar; se puede programar hasta 366 días. **Vigente** = la publicada con el `effective_from` más reciente que ya llegó; el "hasta" sale de la siguiente; como máximo una **programada**, que se retira archivándola. Una reemplazada sigue `Published` como historial. Las tres categorías existen siempre; General es monto fijo (1–10 000 centavos); las demás pueden ser monto fijo, descuento (calculado y guardado al publicar) o por definir (NULL). Tramos guardados con `origin_zone_id <= destination_zone_id`.
- **Inmutabilidad:** trigger `55000` (→ 409) sobre `fare_tables`, `fare_categories` y `fare_rules` no borrador, igual que en rutas. El trigger de `fare_tables` además exige la vigencia: publicar solo con `effective_from` presente y no pasado (tolerancia de 1 min) y archivar solo una tabla programada (nunca la vigente). Los triggers de detalle (`fare_*` y `route_landmarks`) leen el estado del padre con `FOR SHARE`, para que un detalle no se cuele en una tabla o ruta que se está publicando; un deadlock (`40P01`) entre ediciones simultáneas responde 409. Publicar bloquea el borrador con un `ExecuteUpdate` condicional dentro de una transacción.
- **Advertencias** al leer, editar y publicar: `zone-off-route` (un tramo usa una zona que las rutas publicadas no cruzan) y `no-published-routes`.
- **Público:** `/public/lines/{id}` incluye `fares: {current, scheduled?}` con categorías y tramos. `GET /public/lines/{id}/fare-quote?fromLat&fromLng&toLat?&toLng?` → `{fareVersion, originZone, destinationZone, segment, segments}`: la zona se detecta con `ST_Covers` (incluye el borde; si un punto cae en dos, gana la de mayor profundidad) solo entre las zonas de la tabla vigente, por id (verificado con `EXPLAIN` bajo RLS). Es una **sugerencia**: en el límite entre zonas la tarifa es discutible, y la app debe decirlo así. Sin tarifa vigente responde 200 vacío. Por la caché pública (`max-age=300` en el detalle, `60` en `fare-quote`), un cambio de tarifa puede tardar hasta 5 min en verse después de su `effective_from`; es aceptable porque las tarifas se programan con anticipación. Las fechas de entrada se normalizan a UTC en el dominio (Npgsql rechaza `DateTimeOffset` con offset distinto de 0).

## Contratos (OpenAPI)
- El documento **OpenAPI 3.0** se genera **en build** (`Microsoft.Extensions.ApiDescription.Server`) en `backend/openapi/v1.json`, que se commitea: el diff del contrato se revisa en cada PR. En Development también se sirve en `/openapi/v1.json`. Las referencias anulables se emiten como `anyOf: [$ref, {enum: [null]}]` (transformador propio) para que Dart genere `Tipo?` en lugar de clases envoltorio.
- `bash scripts/generate-clients.sh` (Git Bash en Windows) compila el Api y regenera:
  - `frontend/src/app/api/` con **`ng-openapi-gen`** (devDependency del frontend, config en `frontend/ng-openapi-gen.json`).
  - `mobile/packages/mibus_core/lib/api/` con **`swagger_parser`** (Retrofit + `json_serializable` sobre `dio`, config en `mibus_core/swagger_parser.yaml`) y `build_runner`.
  - Conserva los `README.md` de esas carpetas. El código generado queda exento de la regla "sin comentarios" y de los lints.
- La CI (`contracts.yml`) ejecuta el script con `--require-all` y **falla si el contrato o los clientes no están al día**.
- **GeoJSON tipado** (RFC 7946, `[lng, lat]`): `LineStringGeometry`, `PointGeometry` y `PolygonGeometry` (`Array<Array<Array<number>>>` / `List<List<List<num>>>`) como DTOs concretos, sin `oneOf` ni `NetTopologySuite.IO.GeoJSON`; la entrada de rutas usa `LineStringInput {type: LineString|Feature, coordinates?, geometry?}`. En los clientes salen como `Array<Array<number>>` (TypeScript) y `List<List<num>>` (Dart).
- Los eventos de SignalR se documentan en `docs/02-arquitectura.md` y sus DTOs se definen en `Application/Tracking/Contracts`.
- Los DTOs del hub (`PositionBatch`, `PositionDto`, `PositionBatchResult`, `BusMoved`, `BusRemoved`) no pasan por OpenAPI: sus modelos en Dart (`mibus_core/lib/src/realtime/`) y TypeScript (`features/dev-tracking`) se escriben a mano. 
- Sin comentarios XML en el código (ver `CLAUDE.md`): los endpoints del Hito 2 se describen con `WithSummary`/`WithDescription` y, si hace falta, `[Description]` en los DTOs.
- `ConfigureHttpJsonOptions` usa `NumberHandling.Strict`, `RespectRequiredConstructorParameters` y `RespectNullableAnnotations` (sin `Strict`, OpenAPI describe los números como `integer|string` y los clientes generados salen mal).

## API principal del MVP
| Consumidor | Endpoints |
|---|---|
| Público (pasajero) | `GET /public/lines?lat&lng&radiusM&q` (cercanas: `radiusM` 800 por defecto, máximo 2000, tope 50; o búsqueda por código/nombre) · `GET /public/lines/{id}` (rutas publicadas con geometría simplificada y puntos de referencia; tarifas en el Hito 3b) · `GET /public/lines/{id}/buses?dir=` (Hito 4b: los campos de `BusMoved`; `dir` opcional = ambos sentidos; 404 si la línea no es pública; 503 `live-unavailable`; `Cache-Control: no-store`; rate limit público) · `GET /public/lines/{id}/eta?dir=&lat=&lng=` (Hito 4c, ver "ETA") · hub: `JoinLine(lineId, dir)` |
| Chofer | `GET /driver/buses` · `GET /driver/shifts/{id}` · `POST /driver/auth/login` · `GET /driver/me/assignment` (con `neighbors` desde el Hito 4c; `progress` y `routeEnds` desde el Hito 5) · `POST /driver/shifts` · `POST /driver/shifts/{id}/trips/switch-direction` · `POST /driver/shifts/{id}/end` · `PUT /driver/shifts/{id}/occupancy` · `GET /driver/shifts?period=` · hub: `SendPositions` (lotes) |
| Panel | CRUD `/admin/buses`, `/admin/drivers` (incluye `pin/reset` y `device/unlink`), `/admin/owners`, `/admin/lines` (Hito 2c) · `/admin/routes` y `/admin/zones` (GeoJSON) · `/admin/fares` (borrador, publicar, programar, archivar, versiones; Hito 3) · `/admin/shifts` · `GET /admin/live?lineId&dir` (Hito 4b, `TenantStaff`: campos de `BusMoved` más `offRouteM`, `occupancyReportedAt`, `receivedAt`, `shiftId`, `tripSequence`, `lineCode` y `driver {id, fullName}`; el chofer y la línea se unen por los `shiftId` de Redis con `mibus_app`, y una entrada cuyo turno no es de la central o ya no está `Active` se descarta; 503 `live-unavailable`) · `/admin/alerts` · `/admin/reports/operations` · `/admin/users` |
| Plataforma | `/platform/tenants` (alta con primer admin, suspensión, `/{id}/admins`) |

Listados paginados con `page` (máximo 10 000)/`pageSize` (máximo 100) y respuesta `PagedResult<T>{items, total, page, pageSize}`; filtro `q` en todos.

## Operación
- Logs estructurados (Serilog) con `TenantId`, `BusId`, `ShiftId`.
- Errores con Sentry (backend, Angular y Flutter).
- Límite de peticiones por IP/usuario en login.
- Carga esperada: 2.000 buses cada 5 s ≈ 400 mensajes/s → un nodo `Api` + Redis es suficiente al inicio.
- **Prueba de carga (Hito 4c, 2026-12-04, local):** `seed-load --buses 2000`, `dev-driver-token --all` y `MiBus.LoadSim -c Release --buses 2000 --interval 5s --duration 6m --offline-every 20 --offline-for 2m` contra la API en Release (Development, logs en `Warning`), Postgres 18 + PostGIS y Redis de `infra/docker-compose.yml`, todo en la misma PC de desarrollo (16 hilos lógicos, compartidos con el simulador y Docker). Se acortó a 6 min (el plan pedía 15) por ser una corrida local; con 15 min sigue la misma forma.

  | Medida | Objetivo | Resultado |
  |---|---|---|
  | Turnos abiertos | 2.000 | 2.000 (0 fallos) |
  | Lotes confirmados | ~400/s | 141.585 (393/s); 143.986 posiciones aceptadas, 0 duplicadas, 0 rechazadas, 0 errores |
  | `SendPositions` (cliente) | p95 < 150 ms | p50 10 ms · **p95 47 ms** · p99 166 ms · máx 2,1 s (pico aislado) |
  | Buses sin señal | 5 % con colas de 2 min | 100 buses reenviaron su cola de 24 posiciones en un lote; latencia `received_at − recorded_at` máx 125 s, p95 13 ms |
  | Historial | filas = aceptadas, `dropped` = 0 | 143.992 filas: las 143.986 confirmadas más 6 de lotes en vuelo al cortar la corrida (el simulador cancela esas invocaciones y no cuenta su confirmación); `progress_m` en todas; sin descartes ni rechazos (nada en el log) |
  | Canal del historial | < 10 % | `positions-writer` `Healthy` en todas las muestras (cada 30 s); con ~400 filas/s y vaciado cada 1 s la cola típica estimada es ~400 filas (0,4 % de 100.000). No se midió con `dotnet-counters` |
  | CPU de la API | < 2 núcleos | 1,1–2,2 núcleos (media ~1,8) muestreando `TotalProcessorTime` cada 30 s; memoria 355–451 MB |
  | Partición del mes | — | 46 MB con ~144 mil filas (~330 B/fila con índices) → ~7,5 GB/día a plena carga |

  Conclusión: un nodo alcanza para 2.000 buses con margen en latencia; la CPU queda al límite del objetivo en una PC compartida, así que se repite en la infraestructura real (Hito 9) antes del piloto. Para repetirla: los comandos de `CLAUDE.md` → "Carga" y `dotnet-counters monitor -n MiBus.Api --counters MiBus.Tracking` para ver `mibus.positions.*`.
- **Salud (Hito 4b):** `GET /health` es liveness sin dependencias. `GET /health/ready` (fuera de OpenAPI) chequea `postgres` (`SELECT 1` con el data source de `mibus_app`; si falla, `Unhealthy` y 503), `redis` (`PING`, máximo 1 s; si falla, `Degraded` con 200, para que un nodo único no salga del balanceador si cae Redis) y, desde el Hito 4c, `positions-writer` (`Degraded` con 200 si el historial en espera pasa del 80 % del canal o si los vaciados fallan hace más de 60 s) y `positions-partitions` (`Degraded` con 200 si no existe la partición del mes siguiente, `to_regclass`, máximo 3 s: avisa con un mes de margen que el `PositionsPartitionJob` del Worker no está corriendo). Cuerpo `{status, checks: {postgres, redis, positions-writer, positions-partitions}}`.

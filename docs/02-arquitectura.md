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
- **Rol de la aplicación:** API y Worker se conectan como `mibus_app` (`NOSUPERUSER NOBYPASSRLS`, solo `USAGE` en el schema), creado en `infra/postgres/init/01-roles.sh`. Postgres no aplica RLS a superusuarios ni al dueño de la tabla (salvo `FORCE ROW LEVEL SECURITY`). Las migraciones corren como `mibus_migrator` y la extensión `postgis` la crea `00-postgis.sql` como superusuario (ver Multi-tenant).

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
- `ITenantContext` (Application) lo implementa `HttpTenantContext` (Api, scoped): lee el claim `tenant_id` del usuario autenticado, **nunca** de la ruta ni del cuerpo. Sin claim válido → no resuelto.
- **Barrera 1 · EF Core:** filtro con nombre `"Tenant"` (`HasQueryFilter("Tenant", e => e.TenantId == tenant)`) en toda entidad `ITenantOwned`/`ITenantScoped`; sin tenant devuelve 0 filas (falla cerrado). Un interceptor de `SaveChanges` asigna el `TenantId` a las entidades nuevas y lanza si alguna trae otro tenant o si se modifica/borra una fila ajena.
- **Barrera 2 · Postgres RLS:** `TenantConnectionInterceptor` ejecuta `SELECT set_config('app.tenant_id', @t, false)` **en cada apertura de conexión** (con `''` si no hay tenant). La función `app_tenant_id()` lo lee y cada tabla de tenant tiene `ENABLE` + `FORCE ROW LEVEL SECURITY` y la política `tenant_isolation TO mibus_app USING (tenant_id = app_tenant_id()) WITH CHECK (...)`. `tenants`: `mibus_app` solo ve su propia fila; `audit_logs`: solo `SELECT`/`INSERT`. El helper de migración `EnableTenantRls(...)` genera ENABLE, FORCE, política y grants para que ninguna tabla quede sin RLS.
- **Claves foráneas compuestas** `(tenant_id, line_id)` y `(tenant_id, owner_id)`: las comprobaciones de FK no pasan por RLS, así que la base impide que un bus apunte a la línea de otra central aunque falle la validación.
- **Roles de Postgres** (`infra/postgres/init/01-roles.sh`; ninguno es superusuario ni tiene `BYPASSRLS`):

  | Rol | Uso |
  |---|---|
  | `mibus_migrator` | Dueño de las tablas; aplica migraciones y **crea PlatformAdmins** (políticas `migrator_platform_admin_insert/select`, limitadas a `role = 'PlatformAdmin' AND tenant_id IS NULL`) con el comando de despliegue `-- create-platform-admin`, vía `PlatformBootstrapDbContext` (solo `Application/Platform/Bootstrap`). La API en ejecución nunca lo usa. `FORCE` hace que RLS le aplique igual. |
  | `mibus_app` | Requests con tenant (`MiBusDbContext`). Grants DML por tabla desde la migración; sin `CREATE`. |
  | `mibus_platform` | Login y gestión de centrales (`PlatformDbContext`, sin filtros, `Application Name=mibus-platform`). Políticas `USING (true)` solo sobre `tenants`, `users`, `drivers`, `refresh_tokens`, `user_recovery_codes`, `INSERT` en `tenants` (solo `status = 'Active'`) y en `users` (**nunca PlatformAdmin**: `role <> 'PlatformAdmin' AND tenant_id IS NOT NULL`) para el alta de centrales y su admin, e `INSERT` en `audit_logs`; `UPDATE` **por columna** (nunca `id`, `tenant_id`, `role` ni `email`); **sin acceso a `buses`, `owners` ni `lines`**. Solo lo pueden usar `Application/Platform` y `Application/Identity/Login` (prueba de arquitectura). |
  | `mibus_public` | Lectura anónima del pasajero (`/public/*`, `PublicDbContext`, `Application Name=mibus-public`). Solo políticas `FOR SELECT` y `GRANT SELECT` **por columna**: `tenants` activas (`id`, `name`), `lines` activas de centrales activas, `routes` `Published` de líneas visibles (sin `geom` completa, `tenant_id` ni `published_by`; `status` sí, para filtrar explícitamente por `Published` además del RLS). sus `route_landmarks`; desde el Hito 3b, `fare_tables` `Published` de líneas visibles con sus `fare_categories` y `fare_rules` (nunca `published_by` ni `tenant_id`) y las `zones` usadas en alguna tabla publicada visible (`id`, `name`, `geom`). Límites del rol: `CONNECTION LIMIT 50`, `statement_timeout = 2s` y sin `TEMP`. **Sin ningún privilegio** sobre `users`, `owners`, `buses`, `drivers`, `audit_logs`, `refresh_tokens` ni `user_recovery_codes`, y sin escritura en ninguna tabla. `PublicDbContext` mapea tipos de lectura propios (no entidades), no tiene tracking y `SaveChanges` lanza; solo lo usa `Application/Public` (prueba de arquitectura). Las subconsultas de sus políticas pasan por el RLS del propio rol, así que una central suspendida oculta todo lo suyo. |

- **Reglas de conexión:** solo el pool de sesión de Npgsql. **Prohibidos `No Reset On Close` y `Multiplexing`** (la fuente de datos los rechaza): con ellos el `app.tenant_id` de un request puede quedar en la conexión del siguiente. Lo mismo con poolers externos en modo transacción (pgBouncer, RDS Proxy): no usarlos sin rediseñar cómo se fija el tenant.
- **Riesgo residual conocido:** cualquier rol puede ejecutar `set_config('app.tenant_id', ...)`; una inyección SQL anularía las dos barreras. Mitigación: SQL crudo solo parametrizado/interpolado en `Infrastructure` (prueba de arquitectura que prohíbe `FromSqlRaw`/`ExecuteSqlRaw`/`SqlQueryRaw`, e `IgnoreQueryFilters` fuera de plataforma).
- **Endpoints públicos** (`/public/*`, pasajeros) leen información pública de todas las centrales con el rol `mibus_public` (Hito 3a), sin relajar RLS ni usar `IgnoreQueryFilters`. Se eligió un rol con políticas de solo lectura frente a vistas `security_barrier`, funciones `SECURITY DEFINER` o una tabla desnormalizada, porque la base garantiza que nunca escriba ni vea borradores aunque falle el código. **Despliegue:** el rol debe existir antes de aplicar la migración `RoutesAndPublicAccess` (la migración falla con un mensaje claro si no existe). En local se crea con `down -v`; en producción (Hito 9) se crea a mano con los mismos atributos que en `01-roles.sh`.
- **Índices espaciales y RLS:** con RLS activa, Postgres solo usa un filtro como condición de índice si la función es `LEAKPROOF`, y las de PostGIS no lo son (`ST_DWithin` recorría todo el índice). Las líneas cercanas se buscan con KNN (`ORDER BY display_geom::geography <-> punto LIMIT 100`, que sí usa el GIST funcional parcial) y luego se filtra por `ST_Distance ≤ radiusM`: se eligen las 50 líneas más cercanas y se traen todos sus sentidos dentro del radio; con `q`, primero se buscan las líneas que coinciden (`LIKE` escapado) y se consulta solo sus rutas. Cualquier consulta espacial nueva bajo RLS debe verificarse con `EXPLAIN`.

## Tiempo real (ubicación)
**Hub:** `/hubs/tracking` (SignalR, backplane en Redis).

1. **Chofer → servidor:** `SendPositions(Lote)` por el hub, **siempre en lotes** (1..500) desde una cola local: el envío normal y el reenvío tras un corte son el mismo camino. GPS cada ~5 s (en el Hito 5: ~30 s detenido). En el Hito 4 se rechaza si no hay turno activo.
2. **Proyección sobre la ruta:** la geometría de cada ruta se cachea en memoria (NetTopologySuite, en UTM 19S / EPSG:32719). Con `LengthIndexedLine.Project` se obtiene el avance (0–1) y la distancia a la ruta en metros.
3. **Estado vivo en Redis:** hash `bus:{busId}` (posición, avance, sentido, ocupación, último reporte) e índice `GEOADD line:{lineId}:{dir}`.
4. **Difusión por grupos de SignalR:**
   - `line:{lineId}:{dir}`: pasajeros que miran esa línea y sentido → evento `BusMoved`.
   - `tenant:{tenantId}`: panel de la central → eventos `BusMoved`, `AlertOpened`, `AlertClosed`.
5. **Historial:** las posiciones van a un `Channel<T>` y el Worker las inserta en lote en `positions` (particionada por mes). Retención: 90 días.

**Decisión (Hito 1): todo el tiempo real va por SignalR**, incluido el envío del chofer. Clientes: `signalr_netcore` en Dart (pasajero y chofer) y `@microsoft/signalr` en Angular. Se comparó en campo contra `POST /driver/positions` (HTTP en lotes): misma confiabilidad, pero SignalR gastó ~45 % menos datos (~0,6 vs ~1,1 MB/h) y ~40 % menos batería; la diferencia de datos (~500 KB/h) superó el umbral de 300 KB/h fijado de antemano. El endpoint HTTP se eliminó. Resultados completos más abajo.

### Detalle de la implementación (PoC del Hito 1)
- Sin backplane de Redis ni base de datos todavía: estado vivo en memoria detrás de `ILiveBusStore` (Redis en el Hito 4).
- **Identidad del emisor (desde el Hito 4a):** JWT de chofer (política `Driver`, que exige `tenant_id` y `driver_id`), por `Authorization: Bearer` o `access_token` en la query del hub. En cada lote se resuelve el **turno activo** del `driver_id` (caché en memoria de 15 s, invalidada en el mismo proceso al abrir, cambiar o cerrar; con varios nodos puede desfasarse hasta 15 s; si no está, se lee como `mibus_app` con el tenant del claim fijado con la anulación de tenant con alcance, que solo pueden usar `Tracking/Ingestion` y el Worker). **Bus, línea y sentido salen del turno**, nunca del token ni del payload. El esquema `PocDevice` del Hito 1 se eliminó. El hub cierra la conexión al vencer el JWT (`CloseOnAuthenticationExpiration`); el panel conectado por cookie (Hito 7) debe reconectarse al renovar.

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
| Hub (chofer → servidor) | `SendPositions(Lote) → Confirmación` (JWT de chofer con turno activo) |
| Hub (cliente → servidor, anónimo) | `JoinLine(lineId, direction) → BusMoved[]` (foto actual) · `LeaveLine(lineId, direction)` |
| Hub (servidor → cliente) | `BusMoved` al grupo `line:{lineId}:{outbound\|inbound}` |
| Solo Development | `GET /poc/stats` (por dispositivo: recibidas, duplicadas, rechazadas, huecos > 15 s, latencia p50/p95/máx de `receivedAt - recordedAt`) · `GET /poc/positions.csv` |

`direction`: `"Outbound"` (ida) / `"Inbound"` (vuelta).

**Probar sin la pantalla de login (hasta el Hito 5):** `dotnet run --project backend/src/MiBus.Api -- dev-driver-token --ci 7000001 [--tenant central-prueba] [--hours 72]` (solo Development, base local y la clave de firma de desarrollo; la vinculación se audita como `System` con `source = dev-driver-token`) imprime en stdout un **JWT real** de chofer de larga duración; si el chofer no tiene celular, vincula `mibus-dev-device` (auditado). Se abre el turno con `POST /driver/shifts` (curl, `MiBus.Api.http` o el panel con `POST /admin/shifts`) y la app del chofer se lanza con `--dart-define=MIBUS_DEVICE_TOKEN=<jwt>`. Antes de usar el túnel, reemplazar `Auth:Jwt:SigningKey` con user-secrets: la clave de desarrollo está en el repo y con ella cualquiera podría firmar tokens.

**Campos opcionales:** `speedKmh` (0–200) y `heading` (0–<360) pueden ser `null` en Posición y en `BusMoved` (el GPS no siempre los entrega). Un valor fuera de rango no invalida nada: el servidor lo trata como `null` y lo cuenta.

**Errores:** `HubException` con el texto `invalid-batch:` (SignalR antepone su propio texto, así que el cliente lo busca *dentro* del mensaje) solo por errores estructurales del lote: vacío, > 500, `sessionId` vacío, `seq` decreciente, campos obligatorios ausentes (`RespectRequiredConstructorParameters`) o `recordedAt` sin valor. El chofer **descarta** ese lote y lo registra; cualquier otro error ("unauthorized", identidad incompleta, timeout, red) se reintenta con backoff. El timeout de 10 s es del sender, que reinicia la conexión antes de reintentar. **`no-active-shift:`** (Hito 4a): el chofer no tiene turno activo ni uno cerrado hace menos de 30 min; el cliente **descarta** el lote (no lo reintenta) y debe pedir "inicie turno".

**Turno y vueltas en la recepción (Hito 4a):** cada posición se asigna a la vuelta por `recordedAt`; fuera de `[started_at − 1 min, ended_at]` se rechaza y se cuenta (`RejectedOutsideShift`). Posiciones de un turno cerrado hace menos de 30 min (`Ended`, `ForceClosed`, `Replaced`) se aceptan pero **no se difunden**; si el chofer ya abrió otro turno, se compara solo contra ese. La deduplicación por `seq` es por `(driverId, sessionId)`.

**`/poc/*`** (hasta el Hito 4c): solo en Development, desde loopback y sin cabeceras de proxy (el túnel no lo publica); estadísticas por turno (`shiftId`, `rejectedOutsideShift`…).

**Receptores:** los `BusMoved` pueden llegar fuera de orden (foto de `JoinLine` vs. evento simultáneo, reconexiones); el receptor guarda el último `recordedAt` por bus y descarta los iguales o más viejos, también al aplicar la foto.

**Reglas de recepción:** descartar duplicados por `(busId, sessionId, seq)`; rechazar (pero contar y confirmar, para que no se reenvíen en bucle) posiciones con `recordedAt` > 1 min en el futuro, coordenadas fuera de rango o `accuracyM` > 50; difundir `BusMoved` solo si la posición es más reciente que la última conocida del bus (las atrasadas de un lote se cuentan, no se difunden); por lote se difunde **un solo** `BusMoved` (la más reciente aceptada). `lastSeq` = mayor `seq` del lote (incluye duplicadas y rechazadas). Tamaño máximo de mensaje del hub: 256 KB (un lote de 500 ≈ 90 KB). Los grupos de SignalR no sobreviven a una reconexión: el cliente vuelve a llamar `JoinLine`.

**Cola del chofer:** en memoria, tope 720 posiciones (descarta las más viejas), lotes de hasta 100, un envío en curso, timeout 10 s, backoff exponencial 2–30 s con jitter; al confirmar se borran las de `seq <= lastSeq`. GPS cada 5 s, prioridad alta, se descartan precisiones > 50 m.

**Reconexión (cliente Dart):** reintentos a 0, 2, 5, 10, 20, 30 s y luego cada 30 s mientras la app esté visible; al reconectar vuelve a llamar `JoinLine`; al volver a primer plano fuerza reconexión; en segundo plano el pasajero se desconecta a los 30 s. Cada intento arma un `HubConnection` **nuevo** (reutilizarlo tras `stop()` se colgaba en `signalr_netcore`), con timeouts de 15 s al conectar y 5 s al cerrar, y la reconexión automática interna de la librería está **desactivada** (reconectaba sin volver a llamar `JoinLine`). Ambos bugs aparecieron en las pruebas de campo.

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

## Turnos y vueltas (Hito 4a)
- El chofer **elige cualquier bus `Active`** de su central sin turno activo (`GET /driver/buses`); la línea sale del bus. `GET /driver/me/assignment` sugiere el último bus que usó y avisa la licencia (`licenseExpired`, `licenseExpiringSoon` desde 30 días). La central (TenantAdmin u operador) también puede abrir un turno por un chofer (`POST /admin/shifts`).
- Un turno activo por bus y por chofer (índices únicos parciales). **Licencia vencida** (fecha de La Paz) → 422 `license-expired`.
- **Relevo:** si el bus tiene turno de otro chofer → 409 `bus-in-shift` con interno y chofer; reenviando con `takeover: true` el turno anterior pasa a `Replaced` (auditado `shift.taken_over`).
- Una vuelta (`Trip`) empieza al iniciar el turno o al cambiar de sentido (`switch-direction`, idempotente) y fija la **ruta publicada** de ese sentido (`route_id`; 422 `no-published-route` si no hay). Termina al cambiar de sentido o al cerrar el turno. La distancia se calcula en el Hito 4c.
- Cierre: `end` (idempotente) por el chofer, `force-close` por la central (`ForceClosed`, auditado) y automático al suspender al chofer o pasar el bus a `Workshop`/`Retired`. El cierre automático por inactividad llega en el Hito 4c.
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
- **Riesgos aceptados:** (1) el `deviceId` lo declara el cliente y no prueba posesión del celular: quien robe un refresh recién rotado y conozca el `deviceId` puede aprovechar la gracia de 2 min o la confianza en el primer uso; si hace falta, en el Hito 5 se puede sumar un secreto de dispositivo en el Keystore de Android. (2) Hay una señal de tiempo débil para enumerar correos o CI (una cuenta existente hace más trabajo que una inexistente). (3) `refresh_tokens` crece sin límite: su limpieza es una tarea del Worker (Hito 4). (4) El panel debe tener un solo refresh en curso compartido entre peticiones (Hito 7).
- **Administración (Hito 2c):** el CRUD de la central (`/admin/*`) usa `MiBusDbContext` (`mibus_app`, filtro + RLS): un recurso de otra central responde **404**. Las lecturas de flota y líneas admiten `TenantStaff`; las mutaciones y **todo `/admin/users`** exigen `TenantAdmin` (el operador no ve usuarios, como dice `04-panel-web.md`). `/platform/tenants*` exige `Platform` y usa `PlatformDbContext`. `POST /admin/users/{id}/reset-access` también corre como plataforma (borra los códigos de recuperación, tabla exclusiva de `mibus_platform`), filtrando explícitamente por el `tenant_id` del claim y excluyendo PlatformAdmins.
- **Credenciales mostradas una sola vez:** el PIN del chofer (6 dígitos, RNG criptográfico) al crearlo o restablecerlo y la contraseña temporal del usuario al crearlo o restablecer su acceso. Nunca se guardan en claro ni en la auditoría.
- **Riesgos aceptados de administración:** (1) al deshabilitar, degradar, restablecer el acceso o suspender una central, el access token vigente sigue valiendo hasta 15 min (el refresh se corta de inmediato). (2) La regla "no quitar al último TenantAdmin" tiene una carrera posible (dos admins que se deshabilitan entre sí a la vez); se recupera con `POST /platform/tenants/{id}/admins`. (3) El correo y la placa son únicos globales: el 409 `duplicate` revela que un correo o una placa existen en otra central (la placa es pública; el correo solo lo prueba un TenantAdmin).
- **Hub:** solo JWT (`Bearer`) en todos los entornos desde el Hito 4a.

### Datos de desarrollo (seed)
`dotnet run --project backend/src/MiBus.Api -- seed` (solo Development, **solo contra una base local** y con `ConnectionStrings__Migrator` definida, porque crea su PlatformAdmin por el mismo camino que `create-platform-admin`; idempotente; con los ids de la PoC del Hito 1). Credenciales **solo de desarrollo**:

| Rol | Acceso | TOTP |
|---|---|---|
| PlatformAdmin | `plataforma@mibus.dev` / `mibus-dev-2026` | `JVUUE5LTFVSGK5RNKRHVIUBNGIYDENRB` |
| TenantAdmin (Central de prueba) | `admin@central-prueba.dev` / `mibus-dev-2026` | el mismo secreto |
| TenantOperator | `operador@central-prueba.dev` / `mibus-dev-2026` | sin TOTP (recorre el setup) |
| Chofer | CI `7000001`, PIN `111111` (Carlos Mamani Quispe) | — |
| Chofer | CI `7000002`, PIN `222222` (Roberto Choque Flores) | — |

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
- Los DTOs del hub (`PositionBatch`, `PositionDto`, `PositionBatchResult`, `BusMoved`) no pasan por OpenAPI: sus modelos en Dart (`mibus_core/lib/src/realtime/`) y TypeScript (`features/dev-tracking`) se escriben a mano. 
- Sin comentarios XML en el código (ver `CLAUDE.md`): los endpoints del Hito 2 se describen con `WithSummary`/`WithDescription` y, si hace falta, `[Description]` en los DTOs.
- `ConfigureHttpJsonOptions` usa `NumberHandling.Strict`, `RespectRequiredConstructorParameters` y `RespectNullableAnnotations` (sin `Strict`, OpenAPI describe los números como `integer|string` y los clientes generados salen mal).

## API principal del MVP
| Consumidor | Endpoints |
|---|---|
| Público (pasajero) | `GET /public/lines?lat&lng&radiusM&q` (cercanas: `radiusM` 800 por defecto, máximo 2000, tope 50; o búsqueda por código/nombre) · `GET /public/lines/{id}` (rutas publicadas con geometría simplificada y puntos de referencia; tarifas en el Hito 3b) · `GET /public/lines/{id}/buses?dir=` · hub: `JoinLine(lineId, dir)` |
| Chofer | `GET /driver/buses` · `GET /driver/shifts/{id}` · `POST /driver/auth/login` · `GET /driver/me/assignment` · `POST /driver/shifts` · `POST /driver/shifts/{id}/trips/switch-direction` · `POST /driver/shifts/{id}/end` · `PUT /driver/shifts/{id}/occupancy` · `GET /driver/shifts?period=` · hub: `SendPositions` (lotes) |
| Panel | CRUD `/admin/buses`, `/admin/drivers` (incluye `pin/reset` y `device/unlink`), `/admin/owners`, `/admin/lines` (Hito 2c) · `/admin/routes` y `/admin/zones` (GeoJSON) · `/admin/fares` (borrador, publicar, programar, archivar, versiones; Hito 3) · `/admin/shifts` · `GET /admin/live` · `/admin/alerts` · `/admin/reports/operations` · `/admin/users` |
| Plataforma | `/platform/tenants` (alta con primer admin, suspensión, `/{id}/admins`) |

Listados paginados con `page` (máximo 10 000)/`pageSize` (máximo 100) y respuesta `PagedResult<T>{items, total, page, pageSize}`; filtro `q` en todos.

## Operación
- Logs estructurados (Serilog) con `TenantId`, `BusId`, `ShiftId`.
- Errores con Sentry (backend, Angular y Flutter).
- Límite de peticiones por IP/usuario en login.
- Carga esperada: 2.000 buses cada 5 s ≈ 400 mensajes/s → un nodo `Api` + Redis es suficiente al inicio.

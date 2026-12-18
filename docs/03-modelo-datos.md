# 03 · Modelo de datos (MVP)

PostgreSQL + PostGIS. Geometrías en SRID 4326. Todas las tablas de negocio tienen `tenant_id` con RLS (`FORCE`). Montos en centavos (`int`). Fechas `timestamptz` en UTC (`date` para fechas sin hora). Llaves `uuid` **v7 generadas en el dominio** salvo `positions` (sin `id`: PK `(bus_id, recorded_at)`). Nombres en **snake_case**; enums como `text` + `CHECK`; todas las tablas llevan `created_at` y `updated_at` (salvo `audit_logs`, solo `created_at`, y `positions`, cuyo `received_at` cumple ese papel). Detalle del aislamiento en `02-arquitectura.md` → Multi-tenant.

Tablas implementadas en el Hito 2: `tenants`, `lines`, `users`, `owners`, `buses`, `drivers`, `audit_logs` (2a) y `refresh_tokens`, `user_recovery_codes` (2b).

## Organización
| Tabla | Columnas clave |
|---|---|
| `tenants` | id, name, slug (único), status, created_at |
| `lines` | id, tenant_id, code (p. ej. "105", único por tenant), name ("Cala Cala – La Cancha"), color, active |
| `users` | id, tenant_id (null **solo** para PlatformAdmin, con `CHECK`), email (minúsculas, único global), full_name, password_hash, must_change_password, totp_secret_enc (cifrado), totp_enabled_at, totp_last_step, role (`PlatformAdmin`/`TenantAdmin`/`TenantOperator`), status (`Active`/`Disabled`), failed_login_count, lockout_until, security_stamp, last_login_at |

## Flota
| Tabla | Columnas clave |
|---|---|
| `owners` | id, tenant_id, full_name, ci (opcional, único por tenant cuando existe), phone |
| `buses` | id, tenant_id, line_id, owner_id (**opcional**), plate (texto normalizado, único global entre buses no retirados), internal_number (texto corto, p. ej. "12" o "12A"; único por (tenant, línea) entre no retirados), vehicle_type (`Micro`/`Minibus`/`Trufi`), capacity (1–100), status (`Active`/`Workshop`/`Retired`). FKs compuestas `(tenant_id, line_id)` y `(tenant_id, owner_id)` |
| `drivers` | id, tenant_id, full_name, ci (normalizado, único por tenant), phone, license_number, license_category (texto libre normalizado), license_expires_on (`date`), pin_hash, device_id (opaco; **un mismo celular puede estar vinculado a varios choferes**, índice no único), device_model, device_bound_at, status (`Active`/`Suspended`), failed_login_count, lockout_until, security_stamp, last_login_at |

CI, placa, número interno y categoría de licencia se guardan como texto libre normalizado (mayúsculas, sin espacios ni guiones: `1234567-1B` → `12345671B`), sin validar el formato boliviano. El `device_id` es opaco (no se cambia de mayúsculas).

Los buses no se borran: pasan a `Retired` para conservar su historial. Un bus retirado libera su placa y su número interno (índices únicos parciales `WHERE status <> 'Retired'`), por ejemplo si el vehículo se vende a otra central.

**Versión de fila (Hitos 7c a 7g):** `buses`, `drivers`, `owners` (7c), `lines`, `users`, `tenants` (7d), `fare_tables` (7e, como `rowVersion`), `zones` (7f, como `version`) y `routes` (7g, como `rowVersion`) exponen la columna de sistema `xmin` de Postgres como `version` en la API (`rowVersion` solo donde `version` ya es el número de versión del recurso: `fare_tables` y `routes`), **sin columnas nuevas** (las migraciones `BusDriverOwnerVersions`, `LineUserTenantVersions`, `FareTableRowVersion`, `ZoneVersion` y `RouteRowVersion` no generan DDL). En las tres primeras, en `lines`, `fare_tables`, `zones` y `routes` es token de concurrencia de EF Core (`IsRowVersion`); en `users` y `tenants` es de solo lectura (`ValueGeneratedOnAddOrUpdate`) y la comparación la hace el servicio tras `FOR UPDATE` (ver `02-arquitectura.md` → Concurrencia optimista).

## Rutas y zonas
| Tabla | Columnas clave |
|---|---|
| `routes` | id, tenant_id, line_id, direction (`Outbound`/`Inbound`), version (creciente por línea y sentido), status (`Draft`/`Published`/`Archived`), geom `LineString` (completa), display_geom `LineString` (simplificada para el pasajero), length_m (int, en UTM 19S), published_by (FK opcional a `users`), published_at, created_at, updated_at. Concurrencia por `xmin` (token de EF Core junto a `status`), expuesto como `rowVersion` porque `version` ya es el número de versión (Hito 7g, migración `RouteRowVersion` sin DDL) |
| `route_landmarks` | id, **tenant_id**, route_id, name ("Plaza 14 de Septiembre"), geom `Point`, progress_m (orden por proyección sobre la ruta) |
| `zones` | id, tenant_id, name ("Cochabamba (Cercado)", único sin mayúsculas entre las activas), geom `Polygon` (GIST, `ST_IsValid`), status (`Active`/`Archived`), created_at, updated_at. Sin solapes dentro de la central (trigger `MB001`) |

Como máximo una ruta `Published` y una `Draft` por línea y sentido (índices únicos parciales), y versión única por (línea, sentido). GIST en `routes.geom` y GIST funcional parcial en `(display_geom::geography) WHERE status = 'Published'`. Un trigger impide modificar rutas y puntos que no sean borrador. Toda tabla hija lleva `tenant_id` con RLS (ninguna tabla queda fuera de la prueba de catálogo).

## Tarifas
| Tabla | Columnas clave |
|---|---|
| `fare_tables` | id, tenant_id, line_id, version (único por línea), status (`Draft`/`Published`/`Archived`; un borrador por línea), effective_from, published_by, published_at, created_at, updated_at. Concurrencia por `xmin` (token de EF Core junto a `status`), expuesto como `rowVersion` porque `version` ya es el número de versión (Hito 7e, migración `FareTableRowVersion` sin DDL) |
| `fare_categories` | tenant_id, fare_table_id, category (`General`/`Student`/`Senior`), calculation (`FixedAmount`/`DiscountPercent`; General siempre fijo), discount_percent (1–100) |
| `fare_rules` | id, tenant_id, fare_table_id, origin_zone_id, destination_zone_id (`origin <= destination`: tramo simétrico), origin_zone_name, destination_zone_name (copiados al publicar), category, amount_cents (`int`, null si por definir; ≥ 0). Único por (tabla, par de zonas, categoría) |

Una tabla publicada no se modifica: se crea una nueva versión (trigger de inmutabilidad `55000`). FKs compuestas `(tenant_id, x_id)`; índice `(line_id, effective_from)` sobre las publicadas.

## Operación
| Tabla | Columnas clave |
|---|---|
| `shifts` | id, tenant_id, line_id, bus_id, driver_id, started_at, ended_at, status (`Active`/`Ended`/`ForceClosed`/`AutoClosed`/`Replaced`), started_by_user_id, closed_by_user_id, close_note, created_at, updated_at. CHECK `ended_at IS NULL` ⇔ `Active`; únicos parciales `(bus_id)` y `(driver_id)` `WHERE status = 'Active'`; versión de fila `xmin`; una vuelta abierta exige turno activo (triggers diferidos, `MB002`) |
| `trips` | id, tenant_id, shift_id, sequence, direction, **route_id** (ruta publicada al abrir la vuelta), started_at, ended_at, distance_m (metros; la calcula el Worker desde el Hito 4c, ver `02-arquitectura.md` → Worker); desde el Hito 8c (migración `TripMetrics`) covered_m (metros del recorrido cubiertos dentro de la ruta), completed (≥ 80 % de la ruta cubierto), mid_crossed_at (primer paso por la mitad de la ruta, para la frecuencia) y measured_at (cuándo la midió el Worker; nulo = pendiente). Únicos `(shift_id, sequence)` y parcial `(shift_id) WHERE ended_at IS NULL`; parcial `ix_trips_pending_metrics (tenant_id, ended_at) WHERE measured_at IS NULL AND ended_at IS NOT NULL` para las vueltas pendientes de medir (reemplaza a `ix_trips_pending_distance`) e `ix_trips_tenant_id_started_at` para los reportes; `ix_trips_tenant_id_route_id` pasa a `ix_trips_tenant_id_route_id_started_at` (sigue cubriendo la FK a la ruta y acota por fecha cuando el planificador entra a las vueltas por ruta, p. ej. con el filtro de línea). Checks: `covered_m >= 0` y `ck_trips_measured` (medida ⇒ cerrada y con `distance_m`; `covered_m` y `completed` ambos presentes o ambos nulos). Las vueltas ya cerradas antes de la migración quedan con `measured_at` nulo y el Worker las vuelve a medir si cerraron hace menos de 90 días; si ya no tienen posiciones conservan `distance_m` y quedan medidas con `covered_m` y `completed` nulos (completitud desconocida). La migración no hace `UPDATE` de datos (con `FORCE ROW LEVEL SECURITY`, `mibus_migrator` no ve las filas de las centrales) |
| `occupancy_reports` | id, tenant_id, shift_id, level (`Empty`/`Seats`/`Full`), reported_at; índice `(shift_id, reported_at desc)`. Lo escribe `PUT /driver/shifts/{id}/occupancy` (Hito 4b); repetir el mismo nivel antes de 10 s no agrega fila |
| `positions` | tenant_id, bus_id, shift_id, trip_id, recorded_at, received_at, geom `Point` 4326, speed_kmh (`real`, 0–200), heading (`real`, 0–<360), accuracy_m (`real`, 0–50), progress_m (`int`, metros sobre la ruta de la vuelta), off_route_m (`int`). PK `(bus_id, recorded_at)` (incluye la clave de partición y es el destino de `ON CONFLICT DO NOTHING`); índices `(shift_id, recorded_at)` y `(trip_id, recorded_at)`. **Sin `id`, sin FK, sin GIST y sin `created_at`/`updated_at`** (Hito 4c). **Particionada por mes** por `recorded_at` (`positions_pYYYY_MM`, sin partición default). Fuera del modelo de EF Core: se crea con SQL en la migración y se accede con SQL parametrizado solo desde `Infrastructure`. RLS: solo `SELECT`/`INSERT` para `mibus_app`; nadie tiene `UPDATE`/`DELETE` en ejecución |
| `alerts` | id, tenant_id, line_id, bus_id, driver_id, shift_id, trip_id (opcional), direction, type (`OffRoute`/`Stopped`/`NoSignal`), started_at (cuándo empezó la condición), opened_at (cuándo la confirmó el Worker), closed_at, close_reason (`Resolved`/`ShiftEnded`), peak_off_route_m (mayor distancia a la ruta, solo `OffRoute`), stopped_progress_m (avance donde se detuvo, solo `Stopped`), landmark_name (punto de referencia más cercano por `progress_m` al abrirla, ≤ 120), geom `Point` 4326 (posición al abrirla), acknowledged_by_user_id, acknowledged_at, note (≤ 500), created_at, updated_at. Hito 8a (migración `Alerts`). CHECK `closed_at` ⇔ `close_reason`, `acknowledged_at` ⇔ `acknowledged_by_user_id`, `started_at <= opened_at <= closed_at`. FKs compuestas `(tenant_id, x_id)` a `lines`, `buses`, `drivers`, `shifts`, `trips` (agrega `ak_trips_tenant_id_id`) y `users`. Único parcial `(shift_id, type) WHERE closed_at IS NULL`: una abierta por turno y tipo (destino del `ON CONFLICT DO NOTHING` del Worker). `mibus_app`: `SELECT`, `INSERT` y `UPDATE` solo de `closed_at`, `close_reason`, `peak_off_route_m`, `acknowledged_by_user_id`, `acknowledged_at`, `note` y `updated_at`; sin `DELETE`. Sin particiones (pocas filas por día) |
| `alert_settings` | id, tenant_id (único: una fila por central), off_route_enabled, off_route_m (100–2000), off_route_minutes (1–30), stopped_enabled, stopped_minutes (3–60), terminal_radius_m (100–1000), no_signal_enabled, no_signal_minutes (1–30), created_at, updated_at. Sin fila valen los valores por defecto del código (300 m y 3 min, 10 min, 300 m, 2 min). Concurrencia por `xmin` (`version`). `mibus_app`: `SELECT`, `INSERT` y `UPDATE` de los umbrales y `updated_at`; sin `DELETE`. Hito 8a |

### Historial de posiciones (Hito 4c)
- **Particiones:** la función `app_maintain_positions_partitions(months_ahead, retention_days)` (`SECURITY DEFINER` con `SET search_path = pg_catalog, public, pg_temp` y nombres calificados, dueña `mibus_migrator`, `EXECUTE` solo para `mibus_platform`) crea el mes actual y los `months_ahead` siguientes que falten (con `ENABLE` + `FORCE ROW LEVEL SECURITY` y `REVOKE ALL` a todos los roles de ejecución: solo se accede por la tabla padre) y borra (`DETACH` + `DROP`) las particiones cuyo límite superior quedó antes de `now() − retention_days`. Rechaza `months_ahead` fuera de 1–12 y `retention_days` fuera de 90–3650 (`22023`), usa `lock_timeout` de 5 s y es idempotente. La migración crea el mes actual y los 2 siguientes; el Worker la ejecuta a diario.
- **Retención efectiva:** entre 90 y ~120 días (se borran meses enteros).
- **Escritura:** solo el writer en lote de la API (`INSERT … SELECT FROM unnest(...) ON CONFLICT (bus_id, recorded_at) DO NOTHING`), por central y con `app.tenant_id` fijado en la transacción.
- **Volumen esperado:** ~23 M filas/día con 2.000 buses cada 5 s (~2.000 M en 90 días). Se revisa con datos del piloto.

## Soporte
| Tabla | Columnas clave |
|---|---|
| `push_tokens` | **Futuro, no existe:** id, owner_type (`Installation`/`Driver`/`User`), owner_id, fcm_token, platform, updated_at. El Hito 8 no envía push (las alertas se consultan desde el panel) |
| `audit_logs` | id, tenant_id (null en acciones de plataforma), actor_type, actor_id, action, entity, entity_id, data `jsonb`, created_at. Sin `UPDATE`/`DELETE` para los roles de ejecución |
| `refresh_tokens` | id, family_id, subject_type (`User`/`Driver`), subject_id, tenant_id, token_hash (`bytea`, SHA-256, único), device_id, security_stamp, created_at, expires_at, absolute_expires_at, replaced_by_id, rotated_at, revoked_at. **Solo `mibus_platform`** (UPDATE solo de rotación/revocación; `DELETE` desde el Hito 4c, limitado por la política **restrictiva** `platform_purge_expired` a los vencidos hace más de 1 día: la purga del Worker no puede borrar uno vigente) |
| `user_recovery_codes` | id, user_id (cascade), code_hash (SHA-256), used_at, created_at. **Solo `mibus_platform`** |

Se auditan: publicar tarifas o rutas, cambios de choferes y buses, cierres forzados de turno y gestión de usuarios. Acciones implementadas en el Hito 2: `tenant.*`, `user.created|updated|role_changed|disabled|enabled|access_reset`, `driver.created|updated|suspended|reactivated|pin_reset|device_unlinked|device_bound`, `bus.created|updated|retired`, `route.published|archived`, `shift.force_closed|taken_over|created_by_central`, `shift.auto_closed` (Hito 4c, actor `System`, con `busId`, `driverId`, `reason` = `Inactivity`/`DailyCutoff` y `lastPositionAt`), `zone.created|updated|archived`, `fare_table.published|archived` (con la diferencia de montos General respecto de la versión anterior), `alert.acknowledged` (con `type`, `busId`, `shiftId`, si ya estaba cerrada y si tiene nota) y `alert_settings.updated` (con los umbrales; también al crear la fila; el seed la crea como `System`) (Hito 8a), además de los eventos de login (bloqueos, MFA, replay de refresh). Las acciones de plataforma llevan `tenant_id` null y la central afectada en `entity_id`/`data`. `data` nunca contiene PIN, contraseñas, hashes ni el CI del chofer. Los eventos `*.updated` solo se registran si algo cambió. La creación de PlatformAdmins (`create-platform-admin`) no se audita en la base porque corre como `mibus_migrator`; queda en el registro del despliegue.

## Índices importantes
- `GIST` en `routes.geom` y `zones.geom` (en `positions` no: ninguna consulta la filtra por espacio).
- `positions`: PK `(bus_id, recorded_at)`, `(shift_id, recorded_at)` y `(trip_id, recorded_at)`, heredados por cada partición.
- `trips (tenant_id, ended_at) WHERE measured_at IS NULL AND ended_at IS NOT NULL` (`ix_trips_pending_metrics`) para la tarea de métricas de vueltas y `trips (tenant_id, started_at)` (`ix_trips_tenant_id_started_at`) y `trips (tenant_id, route_id, started_at)` (`ix_trips_tenant_id_route_id_started_at`, reemplaza al índice de la FK) para los reportes por periodo (Hito 8c). Sin tablas de agregados: los reportes se calculan al momento (`02-arquitectura.md` → Reportes).
- `alerts`: único parcial `(shift_id, type) WHERE closed_at IS NULL`; `(tenant_id, opened_at DESC)` para la lista del panel; parcial `(tenant_id, line_id) WHERE closed_at IS NULL` para el resumen de abiertas; `(tenant_id, bus_id, opened_at)` para el historial de un bus.
- Únicos parciales: un turno `Active` por bus y uno por chofer; una ruta `Published` por (line_id, direction).

## Estado vivo en Redis (no en Postgres)
Desde el Hito 4b; prefijo `Redis:KeyPrefix` (por defecto `mibus:v1:`). Detalle de los scripts en `02-arquitectura.md`.

| Clave | Tipo | Contenido |
|---|---|---|
| `bus:{busId}` | HASH | `tenantId`, `lineId`, `direction`, `shiftId`, `tripId`, `tripSeq`, `routeId`, `routeLengthM`, `internalNumber`, `plate`, `lat`, `lng`, `recordedAtMs`, `speedKmh`, `heading`, `progressM` (metros sobre la ruta), `offRouteM`, `avgSpeedKmh`, `samples` (`"ms:m;ms:m"`, hasta 11 muestras de avance), `occupancy`, `occupancyAtMs`, `receivedAtMs`. Tras un cierre queda solo `closedShiftId` hasta que expira |
| `line:{lineId}:{outbound\|inbound}` | ZSET | member `busId`, score `recordedAtMs`; foto de los pasajeros |
| `tenant:{tenantId}:buses` | ZSET | ídem; foto del panel |

- El hash expira a los 10 min sin escrituras (`Tracking:Live:BusTtl`); los miembros de más de 10 min se limpian de los ZSET en cada escritura y se ignoran al leer.
- Números con cultura invariante; un valor nulo es un campo ausente.
- **Sin nombre del chofer** ni otros datos personales: `GET /admin/live` los une desde Postgres por `shiftId`.
- Redis no tiene persistencia: si se reinicia, cada bus reaparece con su siguiente posición.

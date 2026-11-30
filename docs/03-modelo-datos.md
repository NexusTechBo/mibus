# 03 · Modelo de datos (MVP)

PostgreSQL + PostGIS. Geometrías en SRID 4326. Todas las tablas de negocio tienen `tenant_id` con RLS. Montos en centavos (`int`). Fechas `timestamptz` en UTC. Llaves `uuid` salvo `positions` (`bigint`).

## Organización
| Tabla | Columnas clave |
|---|---|
| `tenants` | id, name, slug (único), status, created_at |
| `lines` | id, tenant_id, code (p. ej. "105", único por tenant), name ("Cala Cala – La Cancha"), color, active |
| `users` | id, tenant_id (null para PlatformAdmin), email (único), password_hash, totp_secret, role, status, last_login_at |

## Flota
| Tabla | Columnas clave |
|---|---|
| `owners` | id, tenant_id, full_name, ci, phone |
| `buses` | id, tenant_id, line_id, owner_id, plate (único global), internal_number (único por línea), vehicle_type (`Micro`/`Minibus`/`Trufi`), capacity, status (`Active`/`Workshop`/`Retired`) |
| `drivers` | id, tenant_id, full_name, ci, phone, license_number, license_category, license_expires_on, pin_hash, device_id, status (`Active`/`Suspended`) |

Los buses no se borran: pasan a `Retired` para conservar su historial.

## Rutas y zonas
| Tabla | Columnas clave |
|---|---|
| `routes` | id, tenant_id, line_id, direction (`Outbound`/`Inbound`), geom `LineString`, version, status (`Draft`/`Published`/`Archived`), published_at |
| `route_landmarks` | id, route_id, name ("Plaza 14 de Septiembre"), position (orden), geom `Point` |
| `zones` | id, tenant_id, name ("Cochabamba (Cercado)"), geom `Polygon` |

Solo una ruta `Published` por línea y sentido.

## Tarifas
| Tabla | Columnas clave |
|---|---|
| `fare_tables` | id, tenant_id, line_id, version, status (`Draft`/`Published`/`Archived`), effective_from, published_by, published_at |
| `fare_rules` | id, fare_table_id, origin_zone_id, destination_zone_id, category (`General`/`Student`/`Senior`), calculation (`FixedAmount`/`DiscountPercent`), amount_cents (null si por definir), discount_percent |

Una tabla publicada no se modifica: se crea una nueva versión.

## Operación
| Tabla | Columnas clave |
|---|---|
| `shifts` | id, tenant_id, line_id, bus_id, driver_id, started_at, ended_at, status (`Active`/`Ended`/`ForceClosed`) |
| `trips` | id, tenant_id, shift_id, direction, started_at, ended_at, distance_m |
| `occupancy_reports` | id, tenant_id, shift_id, level (`Empty`/`Seats`/`Full`), reported_at |
| `positions` | id (bigint), tenant_id, bus_id, shift_id, recorded_at, received_at, geom `Point`, speed_kmh, heading, accuracy_m, route_progress (0–1), off_route_m. **Particionada por mes**; retención 90 días |
| `alerts` | id, tenant_id, bus_id, shift_id, type (`OffRoute`/`Stopped`/`NoSignal`), opened_at, closed_at, acknowledged_by, acknowledged_at, note |

## Soporte
| Tabla | Columnas clave |
|---|---|
| `push_tokens` | id, owner_type (`Installation`/`Driver`/`User`), owner_id, fcm_token, platform, updated_at |
| `audit_logs` | id, tenant_id, user_id, action, entity, entity_id, data `jsonb`, created_at |

Se auditan: publicar tarifas o rutas, cambios de choferes y buses, cierres forzados de turno y gestión de usuarios.

## Índices importantes
- `GIST` en `routes.geom`, `zones.geom`, `positions.geom`.
- `positions (bus_id, recorded_at desc)` por partición.
- Únicos parciales: un turno `Active` por bus y uno por chofer; una ruta `Published` por (line_id, direction).

## Estado vivo en Redis (no en Postgres)
- `bus:{busId}` → hash: lat, lng, progress, direction, occupancy, speed, last_seen, shift_id, driver_name
- `line:{lineId}:{dir}` → índice geográfico (GEOADD) de buses activos
- Expira si el bus no reporta en 10 min.

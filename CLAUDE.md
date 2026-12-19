# MiBus — guía del proyecto

## Qué es
Plataforma de transporte público para **Cochabamba, Bolivia**. Los pasajeros ven en tiempo real dónde están los buses de cada línea, qué tan llenos van y cuánto cuesta el pasaje. Los choferes comparten su ubicación desde el celular. La central (sindicato/cooperativa) administra su flota y monitorea la operación desde un panel web.

Es **multi-tenant**: cada central es un tenant con una o más líneas; sus datos nunca se mezclan con los de otra.

## Estado
Hitos 0–8 cerrados (detalle de cada uno en `docs/07-plan.md`). Siguiente: **Hito 9 · Piloto** en Railway, con el plan de `docs/08-plan-hito-9.md` esperando la aprobación de sus decisiones. Los ajustes de UI que pida el usuario quedan para el final de todos los hitos (lista en `docs/07-plan.md`).

## Alcance actual: MVP (ubicación + tarifas)
- **Incluye:** flota (buses, propietarios, choferes), turnos, rutas y zonas, ubicación en tiempo real, ETA, ocupación, alertas, tarifas (la central las configura y el pasajero solo las consulta), reportes de operación.
- **NO incluye pagos.** Nada de QR, billetera, cobros ni conciliación. El pasaje se paga en efectivo al chofer. No hay una fase de pagos planificada.

## Stack
| Parte | Tecnología |
|---|---|
| Backend | .NET 11 (STS, soporte hasta el 14/11/2028, igual que .NET 10 LTS), ASP.NET Core, SignalR, EF Core + Npgsql + NetTopologySuite |
| Base de datos | PostgreSQL + PostGIS; Redis (estado vivo, backplane de SignalR) |
| Tareas en segundo plano | Hosted Services en `MiBus.Worker` |
| Panel web | Angular (SPA, **sin SSR/SSG**), componentes standalone y signals, Signal Forms, Tailwind v4 + `@angular/cdk` + `@angular/aria` (sin Material ni PrimeNG), MapLibre GL JS |
| Apps móviles | Flutter: `pasajero` (Android + iOS) y `chofer` (solo Android), paquete común `mibus_core`, Riverpod, go_router, `maplibre_gl` |
| Mapas | MapLibre + OpenStreetMap (sin Google Maps) |
| Notificaciones | Firebase Cloud Messaging |
| Contratos | OpenAPI generado por el backend → clientes generados para Angular y Dart |
| Infra | Docker; Railway para el piloto (API y Worker como servicios Docker, Postgres con imagen `postgis/postgis`, Redis nativo, panel estático); AWS São Paulo (sa-east-1) más adelante sin cambios de código |

## Estructura del repositorio
```
mibus/
├─ global.json     SDK de .NET fijado (11.0.101) y runner de pruebas Microsoft.Testing.Platform
├─ backend/        MiBus.slnx → src/{Api, Application, Domain, Infrastructure, Worker},
│                  tests/{MiBus.UnitTests, MiBus.IntegrationTests}, tools/MiBus.LoadSim; Directory.{Build,Packages}.props
├─ frontend/       Panel web Angular (src/app/{core, shared, api, features}); Node en .nvmrc
├─ mobile/         Workspace de pub (un solo pubspec.lock): packages/mibus_core, pasajero/, chofer/
├─ infra/          docker-compose.yml (Postgres+PostGIS, Redis), .env.example, postgres/init/
├─ scripts/        generate-clients.sh (OpenAPI → Angular con ng-openapi-gen y Dart con swagger_parser)
├─ .github/        CI: workflows backend, frontend, mobile y contracts (clientes al día)
└─ docs/           Decisiones del proyecto (leer antes de cada módulo)
```
Versiones fijadas: .NET SDK 11.0.101 · Node 26 · Flutter 3.50.1 / Dart 3.14 · PostgreSQL 18 + PostGIS 3.6 · Redis 8.12.

## Documentación (leer según la tarea)
- `docs/01-alcance-mvp.md`: producto, roles, contexto de Cochabamba, modelo de tarifas
- `docs/02-arquitectura.md`: backend, tiempo real, multi-tenant, ETA, alertas, autenticación
- `docs/03-modelo-datos.md`: tablas del MVP
- `docs/04-panel-web.md`: secciones, roles y flujos del panel
- `docs/05-apps-moviles.md`: pantallas y comportamiento de las apps
- `docs/07-plan.md`: orden de implementación por hitos, estado de cada uno y ajustes de UI pendientes
- `docs/08-plan-hito-9.md`: plan detallado del Hito 9 (piloto en Railway), pendiente de aprobación
- `docs/guia-entorno-local.md`: levantar el entorno paso a paso (PowerShell y Git Bash), primer uso, túnel y apps en el celular
- `docs/diseno/`: pantallas de referencia y tokens visuales

## Convenciones
- **Idioma:** identificadores de código en inglés; textos de la UI en español de Bolivia (es-BO). Glosario en `docs/01-alcance-mvp.md`.
- **Tenant:** toda entidad de negocio lleva `TenantId`. EF Core aplica un filtro global por tenant y Postgres tiene RLS como segunda barrera. Nunca desactivar el filtro salvo en código de plataforma explícito.
- **Dinero:** montos en centavos como `int` (`300` = Bs 3,00). Mostrar como `Bs 3,00`.
- **Fechas:** UTC en base de datos; mostrar en `America/La_Paz`.
- **Geometría:** SRID 4326 al guardar; cálculos de distancia en metros con UTM 19S (EPSG:32719).
- **Contratos:** el backend es la fuente de verdad. Tras cambiar un endpoint, ejecutar `scripts/generate-clients.sh`. No editar a mano `frontend/src/app/api/` ni `mobile/packages/mibus_core/lib/api/`.
- **Backend:** organizar `Application` por funcionalidad (`Tracking/`, `Fleet/`, `Fares/`…), no por tipo de archivo. Validaciones con FluentValidation.
- **Tarifas publicadas no se editan:** se crea una versión nueva.
- **Pruebas:** unitarias en Domain/Application; integración con Testcontainers (Postgres+PostGIS real), no con mocks de base de datos. Backend con xUnit v3 (sin FluentAssertions ni librerías de mocks). La imagen de PostGIS debe ser la misma en `infra/docker-compose.yml` y en `PostgisImage.Name` de las pruebas de integración, y la de Redis la misma en `infra/docker-compose.yml` y en `RedisImage.Name`.
- **Base de datos:** la aplicación se conecta como `mibus_app` (sin SUPERUSER ni BYPASSRLS), nunca como superusuario; si no, RLS no aplica. Lo público (`/public/*`) usa `mibus_public` mediante `PublicDbContext`, solo desde `Application/Public`. Las consultas espaciales bajo RLS se verifican con `EXPLAIN` (PostGIS no es `LEAKPROOF`).
- **Versiones de paquetes .NET:** solo en `backend/Directory.Packages.props`. El build trata las advertencias como errores.
- **Mobile:** Material desde `package:material_ui/material_ui.dart` (no `package:flutter/material.dart`). Dinero con `formatBs` de `mibus_core`. Cliente de la API desde `package:mibus_core/api.dart`.
- **Panel:** la API se consume con los servicios generados de `src/app/api/services/` (registrados con `provideApiClient()`), nunca armando URL a mano.
- **Comentarios:** por ahora el código va **sin comentarios ni documentación en métodos** (XML `///`, `///` de Dart, JSDoc, `//`), por preferencia del equipo para leerlo con claridad. Nombres claros en lugar de comentarios; las decisiones y el porqué van en `docs/`. Solo se permiten directivas funcionales (`#pragma`, `// ignore:`, `// eslint-disable`). El código **generado** (`frontend/src/app/api/`, `mobile/packages/mibus_core/lib/api/`) queda como lo produce el generador.

## Comandos
Requisitos: Docker Desktop, .NET SDK 11.0.101, Node 26, Flutter 3.50.1.
```bash
# Infra local (la primera vez: cp infra/.env.example infra/.env)
docker compose -f infra/docker-compose.yml up -d      # Postgres+PostGIS (5432) y Redis (6379)
docker compose -f infra/docker-compose.yml down -v    # recrea la base: los roles de init/ solo se crean con el volumen vacío (p. ej. al agregarse mibus_public: definir MIBUS_PUBLIC_PASSWORD en infra/.env)

# Base de datos (migraciones como mibus_migrator; la API no migra al arrancar)
dotnet tool restore                                   # dotnet-ef local (.config/dotnet-tools.json)
export ConnectionStrings__Migrator="Host=localhost;Port=5432;Database=mibus;Username=mibus_migrator;Password=<MIBUS_MIGRATOR_PASSWORD de infra/.env>"   # obligatorio para todo dotnet ef
dotnet ef database update --project backend/src/MiBus.Infrastructure --startup-project backend/src/MiBus.Infrastructure --context MiBusDbContext
dotnet ef migrations add <Nombre> --project backend/src/MiBus.Infrastructure --startup-project backend/src/MiBus.Infrastructure --context MiBusDbContext --output-dir Persistence/Migrations

# Backend
dotnet build backend/MiBus.slnx
dotnet run --project backend/src/MiBus.Api -- seed     # datos de prueba (solo Development y base local; requiere ConnectionStrings__Migrator; idempotente); credenciales en docs/02 → Datos de desarrollo
dotnet run --project backend/src/MiBus.Api -- seed-history --days 14  # historial para los reportes en central-prueba: turnos, vueltas medidas y alertas de los últimos N días sin hoy (1–92; requiere seed; agrega internos 31–34 y choferes CI 7000031–7000034, PIN 333333; solo Development y base local; idempotente)
dotnet run --project backend/src/MiBus.Api -- seed-load --buses 2000   # central-carga para pruebas de carga: 20 líneas con la ruta de la 105, 100 buses por línea y un chofer por bus (solo Development y base local; idempotente)
dotnet run --project backend/src/MiBus.Api -- create-platform-admin --email <correo> --name "<nombre>"   # despliegue: crea un PlatformAdmin (requiere ConnectionStrings__Migrator)
dotnet test backend/MiBus.slnx                        # requiere Docker (Testcontainers)
dotnet format backend/MiBus.slnx --verify-no-changes
dotnet run --project backend/src/MiBus.Api            # http://localhost:5080 (/health, /health/ready, /openapi/v1.json); necesita Redis levantado (sin él arranca en modo degradado: confirma posiciones pero no hay estado vivo ni difusión)
dotnet run --project backend/src/MiBus.Api --launch-profile lan   # escucha en la LAN (0.0.0.0:5080) para Android físico
dotnet run --project backend/src/MiBus.Worker      # particiones, purga de tokens, cierre automático de turnos, métricas de vueltas (distancia, completitud, punto medio) y alertas (cada 30 s); necesita las conexiones App, Platform y Redis (Development: appsettings.Development.json del Worker)
cloudflared tunnel --url http://localhost:5080        # HTTPS público para pruebas de campo con datos móviles

# Panel web
cd frontend && npm ci
cd frontend && npm start                              # http://localhost:4200
cd frontend && npm run build
cd frontend && npm run test:ci                        # Vitest + jsdom, sin watch
cd frontend && npm run format:check                   # o npm run format

# Mobile (workspace)
cd mobile && flutter pub get                          # resuelve los tres paquetes
cd mobile && flutter analyze
cd mobile && dart format .
cd mobile/packages/mibus_core && flutter test         # ídem en pasajero/ y chofer/
cd mobile/chofer && flutter test integration_test     # pruebas de integración del chofer: requieren un Android conectado (flutter devices)
cd mobile/pasajero && flutter test integration_test   # integración del pasajero (API falsa, mapa, permiso de ubicación, notificación programada): requiere un Android conectado
cd mobile/pasajero && flutter run --dart-define=MIBUS_API_URL=http://10.0.2.2:5080   # mapa OpenFreeMap por defecto; otro estilo: --dart-define=MIBUS_MAP_STYLE_URL=<style.json>
cd mobile/chofer && flutter run --dart-define=MIBUS_API_URL=http://10.0.2.2:5080   # login con CI + PIN (seed: CI 7000001, PIN 111111); Diagnóstico: toque largo en el indicador de En ruta
# Carga: tokens de todos los choferes de una central (ci;busId;jwt por línea) y simulador por SignalR
dotnet run --project backend/src/MiBus.Api -- dev-driver-token --tenant central-carga --all --hours 2 --out tokens-carga.txt
dotnet run --project backend/tools/MiBus.LoadSim -c Release -- --tokens tokens-carga.txt --buses 2000 --interval 5s --duration 15m   # al final de la ruta cambia de sentido como el chofer (switch-direction) y recorre la ruta del otro sentido (o la misma al revés si no está publicada): genera vueltas completas para los reportes; --offline-every 20 --offline-for 2m; alertas: --detour-every 50 --detour-for 5m (fuera de ruta a 800 m) y --stop-every 50 --stop-for 12m (detenido a mitad del recorrido); métricas: dotnet-counters monitor -n MiBus.Api --counters MiBus.Tracking (Worker: -n MiBus.Worker --counters MiBus.Alerts)
# Consumo del pasajero: N conexiones anónimas que siguen una línea (JoinLine) y miden bytes y mensajes del WebSocket; con --tokens además mueve buses (seed-load: la línea C01 es 00000000-0000-0000-00ca-000000000001)
dotnet run --project backend/tools/MiBus.LoadSim -c Release -- --tokens tokens-carga.txt --buses 15 --offline-every 0 --duration 3m --listen 00000000-0000-0000-00ca-000000000001 --listen-dir Outbound --listeners 5
# Pruebas de campo: --profile y --dart-define=MIBUS_API_URL=https://<túnel>.trycloudflare.com

# Contratos: tras cambiar un endpoint (Git Bash en Windows). backend/openapi/v1.json se genera en cada build y se commitea
bash scripts/generate-clients.sh                      # regenera v1.json y los clientes de Angular y Dart; la CI usa --require-all
# requiere antes 'npm ci' en frontend/ y 'flutter pub get' en mobile/; no correrlo dos veces en paralelo
```

## Cómo trabajar en este repo
- Avanzar **un hito por vez** según `docs/07-plan.md`. Antes de un cambio grande, proponer un plan (objetivo y alcance, decisiones con alternativas, contratos, tareas por área, pruebas y criterio de terminado, docs a actualizar, riesgos) y esperar aprobación. Cada hito se parte en PRs chicos (8a, 8b…).
- **Contratos primero:** endpoints (OpenAPI), mensajes de SignalR y modelo de datos, para que backend, panel y apps avancen en paralelo.
- Si una decisión cambia, actualizar el documento correspondiente en `docs/` en el mismo cambio.
- Preferir soluciones simples; no agregar microservicios, colas externas ni librerías nuevas sin justificarlo.
- Pensar en la realidad local: Android económicos, datos móviles caros, señal inestable y batería limitada en el celular del chofer.
- **Git:** trabajar siempre en una rama (nunca en `main`). Commit, push y PR **solo cuando el usuario lo pide**; el usuario fusiona los PRs. No commitear secretos (`infra/.env` está ignorado) ni mostrar contraseñas en la consola (leerlas de `infra/.env` sin imprimirlas).
- **Antes de dar algo por terminado:** revisar el cambio contra este archivo, corregir lo que aparezca y verificar de verdad con los comandos del área tocada:
  - backend: `dotnet build`, `dotnet format --verify-no-changes` y `dotnet test` (con Docker); si cambió un endpoint, `scripts/generate-clients.sh`
  - panel: `npm run build`, `npm run test:ci` y `npm run format:check`
  - mobile: `flutter analyze`, `dart format` y `flutter test` en el paquete tocado
- **Revisión (lo más importante):** tablas nuevas con `TenantId`, filtro global y políticas RLS en la migración; nada de `IgnoreQueryFilters()` fuera de plataforma; endpoints, hubs y grupos de SignalR que no expongan datos de otra central (IDs que vienen del cliente); sin modelos JSON escritos a mano que dupliquen los clientes generados; pruebas de las apps sin red real (API, GPS y FCM simulados); además, nulls, `async` sin `await`, errores tragados, carreras en el tiempo real y fugas de suscripciones.
- **Verificación con el usuario:** cada hito se prueba en el navegador o en el celular con el usuario antes de cerrarlo (datos con `seed`, `seed-history` y `LoadSim`). Después de usar Playwright, borrar `.playwright-mcp/` (puede guardar contraseñas).
- **CI:** tras fusionar, esperar a que terminen todos los workflows de `main` (incluidos `mobile-ios` y los APK). Si un job falla por la red (p. ej. descargas de Maven), relanzarlo; borrar los runs fallidos o cancelados que quedaron reemplazados.

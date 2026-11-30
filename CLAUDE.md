# MiBus — guía del proyecto

## Qué es
Plataforma de transporte público para **Cochabamba, Bolivia**. Los pasajeros ven en tiempo real dónde están los buses de cada línea, qué tan llenos van y cuánto cuesta el pasaje. Los choferes comparten su ubicación desde el celular. La central (sindicato/cooperativa) administra su flota y monitorea la operación desde un panel web.

Es **multi-tenant**: cada central es un tenant con una o más líneas; sus datos nunca se mezclan con los de otra.

## Alcance actual: MVP (ubicación + tarifas)
- **Incluye:** flota (buses, propietarios, choferes), turnos, rutas y zonas, ubicación en tiempo real, ETA, ocupación, alertas, tarifas (la central las configura y el pasajero solo las consulta), reportes de operación.
- **NO incluye pagos.** Nada de QR, billetera, cobros ni conciliación. El pasaje se paga en efectivo al chofer. Las decisiones de pagos están guardadas en `docs/06-fase-2-pagos.md` solo como referencia futura: **no implementar nada de eso**.

## Stack
| Parte | Tecnología |
|---|---|
| Backend | .NET 10 (LTS), ASP.NET Core, SignalR, EF Core + Npgsql + NetTopologySuite |
| Base de datos | PostgreSQL + PostGIS; Redis (estado vivo, backplane de SignalR) |
| Tareas en segundo plano | Hosted Services en `MiBus.Worker` |
| Panel web | Angular (SPA, **sin SSR/SSG**), componentes standalone y signals, MapLibre GL JS |
| Apps móviles | Flutter: `pasajero` (Android + iOS) y `chofer` (solo Android), paquete común `mibus_core`, Riverpod, go_router, `maplibre_gl` |
| Mapas | MapLibre + OpenStreetMap (sin Google Maps) |
| Notificaciones | Firebase Cloud Messaging |
| Contratos | OpenAPI generado por el backend → clientes generados para Angular y Dart |
| Infra | Docker; AWS São Paulo (sa-east-1) |

## Estructura del repositorio
```
mibus/
├─ backend/        MiBus.sln → src/{Api, Application, Domain, Infrastructure, Worker}, tests/
├─ frontend/       Panel web Angular (src/app/{core, shared, api, features})
├─ mobile/         Workspace Dart: packages/mibus_core, pasajero/, chofer/
├─ infra/          docker-compose.yml (Postgres+PostGIS, Redis), Dockerfiles
├─ scripts/        generate-clients.sh (OpenAPI → Angular y Dart)
└─ docs/           Decisiones del proyecto (leer antes de cada módulo)
```

## Documentación (leer según la tarea)
- `docs/01-alcance-mvp.md`: producto, roles, contexto de Cochabamba, modelo de tarifas
- `docs/02-arquitectura.md`: backend, tiempo real, multi-tenant, ETA, alertas, autenticación
- `docs/03-modelo-datos.md`: tablas del MVP
- `docs/04-panel-web.md`: secciones, roles y flujos del panel
- `docs/05-apps-moviles.md`: pantallas y comportamiento de las apps
- `docs/07-plan.md`: orden de implementación por hitos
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
- **Pruebas:** unitarias en Domain/Application; integración con Testcontainers (Postgres+PostGIS real), no con mocks de base de datos.

## Comandos
Aún no existen; actualizar esta sección cuando se creen.
```bash
docker compose -f infra/docker-compose.yml up -d     # Postgres+PostGIS y Redis
dotnet run --project backend/src/MiBus.Api
dotnet run --project backend/src/MiBus.Worker
dotnet test backend/MiBus.sln
cd frontend && npm start
cd mobile/pasajero && flutter run
cd mobile/chofer && flutter run
./scripts/generate-clients.sh
```

## Cómo trabajar en este repo
- Avanzar **un hito por vez** según `docs/07-plan.md`. Antes de un cambio grande, proponer un plan y esperar aprobación.
- Si una decisión cambia, actualizar el documento correspondiente en `docs/` en el mismo cambio.
- Preferir soluciones simples; no agregar microservicios, colas externas ni librerías nuevas sin justificarlo.

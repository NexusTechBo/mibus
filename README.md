# MiBus

Plataforma de transporte público para **Cochabamba, Bolivia**: los pasajeros ven en tiempo real dónde están los buses de cada línea, qué tan llenos van y cuánto cuesta el pasaje; los choferes comparten su ubicación desde el celular, y cada central (sindicato o cooperativa) administra su flota desde un panel web. Es multi-tenant.

Alcance actual: **MVP de ubicación y tarifas** (sin pagos). Detalle en [`docs/`](docs/).

## Estructura

| Carpeta | Contenido |
|---|---|
| `backend/` | .NET 11: `MiBus.slnx` con Api, Application, Domain, Infrastructure, Worker y pruebas |
| `frontend/` | Panel web de la central en Angular (SPA) |
| `mobile/` | Workspace de Flutter: `packages/mibus_core`, `pasajero/` (Android + iOS), `chofer/` (Android) |
| `infra/` | `docker-compose.yml` con PostgreSQL + PostGIS y Redis para desarrollo |
| `docs/` | Alcance, arquitectura, modelo de datos, panel, apps y plan por hitos |

## Requisitos

- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (también lo usan las pruebas de integración del backend)
- .NET SDK **11.0.100** (fijado en `global.json`)
- Node **26** (`frontend/.nvmrc`)
- Flutter **3.50.1** (Dart 3.14) y, para compilar Android, el SDK de Android

## Puesta en marcha

Todos los comandos se ejecutan desde la raíz del repo. Los que se quedan corriendo (`dotnet run`, `npm start`, `flutter run`) van cada uno en su propia terminal.

```bash
# 1. Infra local
cp infra/.env.example infra/.env
docker compose -f infra/docker-compose.yml up -d

# 2. Backend
dotnet test backend/MiBus.slnx
dotnet run --project backend/src/MiBus.Api        # http://localhost:5080/health

# 3. Panel web (otra terminal)
cd frontend && npm ci && npm start                # http://localhost:4200

# 4. Apps móviles (otra terminal)
cd mobile && flutter pub get && cd pasajero && flutter run
```

La lista completa de comandos está en [`CLAUDE.md`](CLAUDE.md#comandos).

## Notas

- Si `dotnet test` falla en las pruebas de integración con un error de Docker, revisa que Docker Desktop esté corriendo.
- Los scripts de `infra/postgres/init/` solo corren cuando el volumen está vacío. Para recrear la base: `docker compose -f infra/docker-compose.yml down -v`.
- La imagen `postgis/postgis` es amd64: en Mac con Apple Silicon corre emulada.

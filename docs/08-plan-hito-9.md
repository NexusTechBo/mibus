# Hito 9 · Piloto: plan detallado (propuesta para aprobar)

Fecha: 2026-12-18 · Rama base: `main` (ed33405) · Estado: **pendiente de aprobación** (decisiones marcadas con [APROBAR] y preguntas al final).

## 0. Lo que hay en el disco frente a lo que dicen los documentos

| # | Hallazgo | Dónde | Qué hacer |
|---|---|---|---|
| H1 | No hay nada de despliegue: ni Dockerfiles, ni `.dockerignore`, ni archivos de Railway | todo el repo | Núcleo del 9b y el 9c |
| H2 | El panel tiene la API fija en `http://localhost:5080` (`API_BASE_URL`) y no hay configuración por entorno | `frontend/src/app/core/config/api-base-url.ts` | 9c |
| H3 | No hay `ForwardedHeaders`, pero los límites por IP usan `RemoteIpAddress`: detrás del proxy todos compartirían la IP del proxy | `Program.cs`, `AuthRateLimiting.cs` | 9b (sin código: `ASPNETCORE_FORWARDEDHEADERS_ENABLED`, más una prueba) |
| H4 | No hay CORS de producción (solo `DevPanel` en Development) | `Program.cs` | Se resuelve con D3 |
| H5 | `docs/02` dice "Logs estructurados (Serilog)", pero Serilog no está en `Directory.Packages.props` | `docs/02` → Operación | Corregir en el 9b (D8) |
| H6 | `docs/02` dice "Errores con Sentry (backend, Angular y Flutter)" y no hay Sentry en ningún lado | `docs/02` | 9d según D9 |
| H7 | Los docs cuentan con "respaldos del volumen y PITR" en Railway; no tengo confirmado que haya PITR para un volumen con imagen propia | `docs/07`, `docs/02` | Verificar en O2; el plan no depende de PITR (D11) |
| H8 | `docs/02` pide ACL de Redis por proceso; el Redis nativo de Railway trae un usuario con contraseña y no sé si conserva las ACL al reiniciar | `docs/02` → Redis en producción | D7 |
| H9 | Apps con `com.example…` (Android) y `com.example.mibusPasajero` (iOS); el `release` se firma con la clave de debug | `build.gradle.kts`, `project.pbxproj` | 9f |
| H10 | El writer del historial solo suma la métrica `mibus.positions.dropped` y no deja log (callback de `DropOldest`) | `PositionHistoryWriter.cs` | 9d |
| H11 | `seed*` y `dev-driver-token` exigen Development, base local y (el token) la clave de desarrollo | `Bootstrap/`, `Seeding/` | No se tocan; la carga usa un entorno temporal (D12) |
| H13 | El build genera el OpenAPI (`OpenApiGenerateDocuments=true`) | `MiBus.Api.csproj` | En Docker: `-p:OpenApiGenerateDocuments=false` |
| H14 | `__EFMigrationsHistory` pertenece a `mibus_migrator`; `mibus_app` no tiene permisos | migraciones | Hace falta si se aprueba D4 |

Ninguno bloquea el plan. H7 y H8 cambian decisiones ya escritas y quedan para aprobar.

## 1. Objetivo y alcance

**Objetivo:** MiBus en Railway con una central real, 1 línea y unos 10 buses; las dos apps verificadas en campo contra producción; piloto operado con respaldos probados, errores visibles y alarmas mínimas.

**Entra:**
- Imágenes de API, Worker, operación (migraciones y PlatformAdmin), panel, Postgres y respaldos.
- Archivos de Railway como código (sin secretos) y runbook nuevo.
- Configuración de producción de la API (IP del cliente, logs JSON, chequeo de esquema) y del panel (mismo origen).
- Sentry en backend y panel; heartbeat del Worker; alarmas mínimas.
- Respaldos cifrados fuera de Railway y una restauración de prueba.
- Vulnerabilidades en la CI.
- `applicationId`, firma de release y builds de producción de las apps.
- Carga en un entorno temporal de Railway; campo del chofer (E2–E13) y del pasajero; latencia; piloto y umbrales.

**Queda fuera:**
- Pagos (fuera del producto).
- AWS: solo se cuida que siga sin cambios de código.
- Alta disponibilidad de Postgres, varias réplicas y backplane de SignalR (`UseRedisBackplane=false`).
- PMTiles (D15), FCM al chofer y Sentry en las apps (D9).
- Agregados, KMZ, deshacer y teclado: solo si el piloto los pide (9g+).
- Secreto de dispositivo (D14).
- Prometheus, OpenTelemetry o Grafana.

## 2. Decisiones ([APROBAR] = necesita tu visto bueno)

**D1 · Región [APROBAR].**
- Opciones: US East (Virginia), US West, EU West o Singapur.
- **Recomendada: US East**, la más cercana a Bolivia por los cables submarinos (calculo ~120–200 ms de ida y vuelta).
- Alcanza porque el chofer manda lotes con cola local y el pasajero recibe un movimiento cada 10 s. El criterio actual (p95 de `received_at − recorded_at` < 10 s) tiene margen.
- Se mide en F5.

**D2 · Dominio [APROBAR].**
- Opciones: `*.up.railway.app` o **dominio propio con `api.` y `panel.` (recomendada)**.
- La URL de la API queda compilada en los APK y en la app de iOS. Con un dominio propio, pasar a AWS es cambiar un CNAME; con el de Railway, hay que reinstalar la app en todos los celulares.
- Además creo que `up.railway.app` está en la Public Suffix List: dos servicios serían sitios distintos y las cookies `SameSite=Strict` no viajarían con CORS.
- Un `.com`/`.app` (~US$ 12–20 al año) o `.bo` si ya lo tienen. DNS sin proxy de Cloudflare en el piloto.

**D3 · Mismo origen o CORS [APROBAR].**
- **(a) Recomendada: mismo origen por el Caddy del panel.**
  - Railway no tiene hosting estático propio, así que el panel es un contenedor igual. Ese Caddy pasa `/auth/*`, `/admin/*`, `/platform/*`, `/hubs/*` y `/health*` a `mibus-api.railway.internal:8080` por la red privada.
  - El panel usa `API_BASE_URL = ''`, que el interceptor ya soporta.
  - Ventajas:
    - la API no tiene CORS en producción;
    - `ETag`, `Retry-After` y `Content-Disposition` se leen sin exponer nada;
    - no hay preflight en el polling de 15 s;
    - las cookies son de primera parte (Safari incluido) y `__Host-mibus_at` sigue igual;
    - el mismo build sirve para todos los entornos.
  - Costo: un salto privado y cuidar la IP del cliente (4.7).
- **(b) CORS** de `panel.` a `api.`: exige dominio propio, una política con credenciales y origen exacto que exponga `ETag`, `Retry-After` y `Content-Disposition`, y un build por entorno.
- Las apps van siempre directo a `api.<dominio>`.
- **Sub-decisión (recomendada):** proxy de `ng serve` en desarrollo y `API_BASE_URL = ''` siempre. Así el camino de `EtagPoller` que lee `ETag` y manda `If-None-Match` (que nunca corrió contra un servidor real) se ejerce todos los días. La política `DevPanel` se borra si ninguna prueba la usa.

**D4 · Migraciones [APROBAR].**
- Descarto el `preDeployCommand` de la API: pone la contraseña de `mibus_migrator` (dueño de las tablas, que puede desactivar RLS) en el entorno de la API.
- Descarto `dotnet ef` desde la PC con un proxy TCP público: expone la base sin TLS.
- **Recomendado: servicio `mibus-ops` de ejecución puntual.**
  - Imagen con el *migration bundle* de EF (`efbundle`) y la API publicada; su única variable sensible es `ConnectionStrings__Migrator`.
  - Reinicio "nunca" y sin despliegue automático.
  - `MIBUS_OPS_COMMAND=migrate` (por defecto) o `create-platform-admin`, con `MIBUS_ADMIN_EMAIL` y `MIBUS_ADMIN_NAME`.
- **Red de seguridad:**
  - chequeo `schema` en `/health/ready`: si faltan migraciones da `Unhealthy`/503 y el healthcheck de Railway deja la versión anterior atendiendo; si sobran, `Healthy`;
  - el Worker compara lo mismo al arrancar y termina con ≠ 0 si faltan;
  - requiere `GRANT SELECT ON "__EFMigrationsHistory" TO mibus_app` en una migración.

**D5 · Imágenes base.**
- API y Worker: `mcr.microsoft.com/dotnet/aspnet:11.0.1-noble-chiseled-extra`. No root por defecto (`app`, UID 1654), sin shell, con **ICU** (orden `es-BO` en los reportes) y **tzdata** (`America/La_Paz`). Una base compartida.
- `mibus-ops`: `aspnet:11.0.1-noble` (necesita bash), con `USER app`.
- Build con `sdk:11.0.101`.
- Panel: `node:26-alpine` y luego `caddy:<versión fija>-alpine`, no root, puerto 8080.
- Postgres: `FROM postgis/postgis:18-3.6`, el mismo tag de compose y `PostgisImage.Name`; la regla de `CLAUDE.md` se extiende a este Dockerfile.
- Como no tengo confirmado que Railway elija *targets*: tres Dockerfiles del backend (`Dockerfile.api`, `.worker`, `.ops`), multi-stage y con el contexto en la raíz.

**D6 · Un solo Worker, sin lock.**
- Réplicas = 1. Las tareas son idempotentes y las alertas, seguras con varias instancias.
- Unos segundos con dos Worker durante un deploy se aceptan; `overlapSeconds = 0` si Railway lo respeta.
- El heartbeat (D10) detecta "ningún Worker". El lock queda para cuando se escale.

**D7 · Redis [APROBAR, cambia `docs/02`].**
- Nativo, solo en la red privada y con contraseña; sin ACL por proceso en el piloto.
- ACL y TLS pasan a AWS (ElastiCache).
- Verificar que la versión sea ≥ 7 (ideal 8.x).

**D8 · Logs.**
- Logging nativo en JSON (`Logging:Console:FormatterName=json` e `IncludeScopes` en `appsettings.Production.json`), sin Serilog. Se corrige H5.
- Si Railway no indexa bien los campos, se usa el formato `simple` de una línea.

**D9 · Sentry [APROBAR].**
- **Backend: sí**, con `Sentry.AspNetCore` (API) y `Sentry.Extensions.Logging` (Worker), MIT.
  - Solo se activan con `Sentry__Dsn`; captura excepciones y logs `Error`.
  - Justificación: Railway no alerta sobre el contenido de los logs.
- **Panel: sí**, con `@sentry/angular`: solo errores, sin *replay* ni *tracing*, DSN en build (es público). Revisar el presupuesto de 500 kB.
- **Apps: no en el piloto.** Diagnóstico, la alerta `NoSignal` y los huecos de `positions` ya cubren al chofer. Meter Sentry en el isolate de `flutter_foreground_task` es riesgo justo en lo que se verifica.
- Privacidad: `SendDefaultPii=false` y `TracesSampleRate=0`.

**D10 · Alarmas mínimas.**
- `/health/ready` suma dos chequeos:
  - `schema` (D4);
  - `worker`: `Degraded` si falta `{p}worker:heartbeat`, que se escribe al terminar cada pasada de alertas con TTL de 2 min.
- Monitor externo gratuito (UptimeRobot o Better Stack) cada 1–5 min con la palabra clave `"status":"Healthy"`, para que `Degraded` (200) también avise; otro sobre el panel.
- Sentry:
  - los descartes pasan a un `LogError` con tope de uno por minuto (H10);
  - `rejected` se confirma en nivel `Error`;
  - reglas de correo.
- Railway: despliegue fallido, aviso de uso en US$ 25 y tope en US$ 40.
- `positions-writer` ya cubre la profundidad del canal (> 80 %). `dotnet-counters` no corre en chiseled: se usa en el entorno de carga si hace falta.

**D11 · Respaldos [APROBAR].**
- RPO ≤ 6 h y RTO ≤ 2 h en horario de servicio.
- Dos capas:
  - (1) respaldos programados del volumen en Railway;
  - (2) `pg_dump -Fc` cada 6 h desde un cron de Railway (`mibus-backup`), cifrado con `age` y subido con `rclone` a un bucket S3 compatible (recomiendo Cloudflare R2), con 14 días de retención.
- La segunda capa es portable: también es el camino para pasar a AWS.
- Rol `mibus_backup` (`NOSUPERUSER BYPASSRLS` + `pg_read_all_data`) opcional en `01-roles.sh`: solo se crea si `MIBUS_BACKUP_PASSWORD` está definida, así el entorno local no cambia.
- La clave privada de `age` queda fuera de Railway.
- Se descarta "solo volumen": queda en el mismo proveedor y sin alta disponibilidad.

**D12 · Carga en Railway [APROBAR].**
- Entorno temporal `carga` con `ASPNETCORE_ENVIRONMENT=Development` y las claves de desarrollo.
- Datos: `seed-load` local → `pg_dump` → bucket → `restore.sh` del 9e (ejercita la restauración).
- Tokens: `dev-driver-token --all` local con los mismos ids.
- `MiBus.LoadSim` desde Cochabamba: mínimo 100 buses + 5 oyentes durante 15 min; más si alcanza la subida.
- Sin cambios de código ni guardas relajadas. El entorno se borra al terminar.

**D13 · `applicationId` [APROBAR].**
- Formato: `<dominio invertido>.mibus.<app>`, en minúsculas y sin guiones bajos, igual en Android e iOS. Ejemplos: `bo.nexustech.mibus.pasajero` / `.chofer`, o `bo.mibus.pasajero` / `bo.mibus.chofer`.
- Es permanente en las tiendas.
- Las apps `com.example…` instaladas se desinstalan y los celulares se vuelven a vincular.

**D14 · Secreto de dispositivo [APROBAR].**
- **Seguir posponiéndolo.** Un secreto en `flutter_secure_storage` vive junto al refresh token, así que casi no agrega; un par de claves no exportable sí protege, pero cuesta contrato, migración, código nativo y pruebas por fabricante.
- Con 1 central, 10 choferes, distribución privada y desvinculación desde el panel, el riesgo sigue siendo razonable. Se revisa antes de abrir a más centrales.

**D15 · Mapa.** OpenFreeMap en el piloto. Los PMTiles en Railway cobrarían egreso por cada tile; quedan para AWS (S3 + CloudFront). El estilo ya es configurable.

**D16 · Plan de Railway [APROBAR].** Pro (US$ 20 con US$ 20 de uso incluido). El historial de 10 buses ronda los ~3 GB a 90 días más el WAL, y los límites de volumen, respaldos y logs del Hobby quedan justos. Confirmar los límites vigentes en la consola.

**D17 · Distribución [APROBAR].**
- Chofer: APK firmado por Google Play "prueba interna" (o instalado a mano).
- Pasajero: Play "prueba cerrada" y TestFlight (Apple Developer, US$ 99 al año); sin pagar, Xcode con cuenta gratuita (vence a los 7 días) alcanza solo para F4.

**D18 · Umbrales de la CI.** .NET falla con cualquier vulnerabilidad; `npm audit --audit-level=high` en todas las dependencias. Sin Trivy ni Docker Scout en el piloto.

## 3. Contratos
- REST/OpenAPI y SignalR: **sin cambios**; `generate-clients.sh` no debe producir diff.
- Salud (fuera de OpenAPI): `/health/ready` con `{postgres, redis, positions-writer, positions-partitions, schema, worker}`.
- Redis: clave nueva `{p}worker:heartbeat` (STRING con ms, `EX 120`).
- Base de datos:
  - migración `MigrationsHistoryReadAccess`, solo el `GRANT` (D4);
  - rol `mibus_backup` opcional en `01-roles.sh`, con el SQL equivalente en el runbook para una base ya creada.
- Clientes: panel con `API_BASE_URL = ''`; apps con `mobile/config/production.json` (`MIBUS_API_URL`, no secreto) usado con `--dart-define-from-file`.

## 4. Diseño del despliegue

### 4.1 Topología (proyecto `mibus`, entorno `production`, región D1)
```
Internet ─HTTPS─▶ api.<dominio>   ─▶ mibus-api   (1 réplica, :8080) ─┐
         ─HTTPS─▶ panel.<dominio> ─▶ mibus-panel (Caddy) ─privada─▶ mibus-api
mibus-worker (1 réplica) · mibus-ops (puntual) · mibus-backup (cron 6 h ─▶ R2)
postgres (postgis/postgis:18-3.6 + volumen) · redis (nativo)   ← solo red privada
```

### 4.2 Dockerfiles
- **`backend/Dockerfile.api` y `.worker`** (contexto: raíz del repo):
  1. `sdk:11.0.101`. Se copian primero `global.json`, `Directory.*.props` y los `.csproj` de `src/` (no tests ni tools) para cachear el restore.
  2. `dotnet publish -c Release --no-restore -p:OpenApiGenerateDocuments=false`.
  3. Etapa final `aspnet:11.0.1-noble-chiseled-extra` con `ASPNETCORE_HTTP_PORTS=8080` (todas las interfaces, también IPv6, que usa la red privada), `USER app` y `ENTRYPOINT ["dotnet","MiBus.Api.dll"]` (o `MiBus.Worker.dll`).
- **`backend/Dockerfile.ops`**:
  - Build: `dotnet tool restore` y `dotnet ef migrations bundle --project/--startup-project backend/src/MiBus.Infrastructure --context MiBusDbContext -o /out/efbundle`, con un `ConnectionStrings__Migrator` ficticio solo para el build. Se publica también la API.
  - Final: `aspnet:11.0.1-noble`, `USER app`, `ENTRYPOINT ["/app/ops.sh"]`.
  - `backend/ops/ops.sh`:
    - `migrate` → `./efbundle` (lee `ConnectionStrings__Migrator` con `MiBusDbContextFactory`);
    - `create-platform-admin` → `dotnet MiBus.Api.dll create-platform-admin --email "$MIBUS_ADMIN_EMAIL" --name "$MIBUS_ADMIN_NAME"`;
    - otro valor sale con 64.
- **`.dockerignore` en la raíz:** `**/bin`, `**/obj`, `**/node_modules`, `mobile/`, `**/.env`, `.git`, `**/TestResults`, `frontend/dist`, `frontend/.angular`, `*.keystore`, `*.jks`, `key.properties`.
- **`frontend/Dockerfile`:**
  1. `node:26-alpine` con `npm ci` y `npm run build`;
  2. `caddy` con `COPY dist/frontend/browser /srv` y el `Caddyfile`; usuario no root con `XDG_*` escribibles.
  - El DSN de Sentry entra como `ARG` (variable de build de Railway) con `--define`.
- **`frontend/Caddyfile`:**
  - `admin off`, `auto_https off`, `:{$PORT:8080}`, `encode zstd gzip`, `respond /healthz 200`.
  - Proxy a la API:
    ```
    @api path /auth/* /admin/* /platform/* /hubs/* /health /health/ready
    reverse_proxy @api {$API_UPSTREAM} {
        header_up X-Forwarded-For {http.request.header.X-Forwarded-For}
    }
    ```
    El `header_up` conserva el `X-Forwarded-For` del borde de Railway. El `Upgrade` de WebSocket pasa solo.
  - SPA: `try_files {path} /index.html`.
  - Caché: `index.html` con `no-cache`; JS y CSS con hash con `public, max-age=31536000, immutable`.
  - Seguridad:
    - HSTS, `nosniff`, `Referrer-Policy` y `frame-ancestors 'none'`;
    - CSP: `default-src 'self'; connect-src 'self' https://tiles.openfreemap.org https://*.ingest.sentry.io; img-src 'self' data: blob: https://tiles.openfreemap.org; worker-src blob:; style-src 'self' 'unsafe-inline'; font-src 'self'`. Primero como *Report-Only* para probar todas las secciones y después la que bloquea.
- **`infra/postgres/Dockerfile`:**
  - `FROM postgis/postgis:18-3.6`;
  - `RUN rm -f /docker-entrypoint-initdb.d/10_postgis.sh`: el script de la imagen también instalaría topology, fuzzystrmatch y tiger, que en local no están;
  - `COPY init/ /docker-entrypoint-initdb.d/`;
  - `CMD ["postgres","-c","log_min_duration_statement=500ms"]`.
  - El entrypoint estándar baja al usuario `postgres`.
- **`infra/backup/Dockerfile`:** `postgres:18-alpine` con `apk add rclone age`, `backup.sh`, `restore.sh` y `verify.sql`; `USER postgres`.

### 4.3 Postgres: volumen, roles y contraseñas
- Volumen en `/var/lib/postgresql`. PG 18 usa `PGDATA=/var/lib/postgresql/18/docker`, un subdirectorio, así que `lost+found` no molesta.
- Los roles se crean solos en el primer arranque si las variables `MIBUS_*_PASSWORD` ya están definidas **antes del primer deploy**. Si no: `railway ssh` y `bash /docker-entrypoint-initdb.d/01-roles.sh`.
- Contraseñas con `openssl rand -hex 24` (sin `;`, `=` ni comillas); claves de Auth con `openssl rand -base64 32`.
- `Maximum Pool Size`: API App 30, Platform 10, Public 20; Worker App 10, Platform 5. Total 75 de 100.
- Rotación: `ALTER ROLE … PASSWORD`, actualizar la variable y redesplegar.
- Sin proxy TCP; acceso administrativo por `railway ssh` y `psql`.

### 4.4 Migraciones y comandos
- **Release con migración:**
  1. merge con la CI en verde;
  2. deploy manual de `mibus-ops` (`migrate`, el log termina en "Done.");
  3. la API y el Worker se despliegan solos con "Wait for CI". Si se adelantaron, el chequeo `schema` mantuvo la versión anterior: "Redeploy".
- **PlatformAdmin:**
  1. `MIBUS_OPS_COMMAND=create-platform-admin` más el correo y el nombre;
  2. redeploy y copiar la contraseña temporal del log;
  3. borrar las variables y volver a `migrate`;
  4. entrar de inmediato (obliga a cambiar la contraseña y configurar el TOTP).

### 4.5 Variables por servicio (sin valores; `${{…}}` = referencia de Railway)

| Servicio | Variables |
|---|---|
| postgres | `POSTGRES_USER=mibus_admin`, `POSTGRES_DB=mibus`; secretos: `POSTGRES_PASSWORD` y `MIBUS_{APP,MIGRATOR,PLATFORM,PUBLIC,BACKUP}_PASSWORD` |
| redis | las del template (`REDISPASSWORD`…) |
| mibus-api | `ASPNETCORE_ENVIRONMENT=Production`; `PORT=8080`; `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`; `ConnectionStrings__App` = `Host=${{postgres.RAILWAY_PRIVATE_DOMAIN}};Port=5432;Database=mibus;Username=mibus_app;Password=${{postgres.MIBUS_APP_PASSWORD}};Maximum Pool Size=30`; `ConnectionStrings__Platform` y `__Public` (ídem con su rol); `ConnectionStrings__Redis` = `${{redis.RAILWAY_PRIVATE_DOMAIN}}:6379,password=${{redis.REDISPASSWORD}},abortConnect=false,connectTimeout=2000,syncTimeout=1000,asyncTimeout=1000`; secretos `Auth__Jwt__SigningKey` y `Auth__TotpEncryptionKey`; `Auth__AllowedOrigins__0=https://panel.<dominio>`; `Sentry__Dsn`, `Sentry__Environment=piloto` |
| mibus-worker | `DOTNET_ENVIRONMENT=Production`; `ConnectionStrings__App` (pool 10), `__Platform` (pool 5), `__Redis`; `Sentry__*` |
| mibus-ops | `ASPNETCORE_ENVIRONMENT=Production`; `ConnectionStrings__Migrator` (con `mibus_migrator`); `MIBUS_OPS_COMMAND=migrate`; `MIBUS_ADMIN_EMAIL`/`NAME` solo durante el alta |
| mibus-panel | `API_UPSTREAM=${{mibus-api.RAILWAY_PRIVATE_DOMAIN}}:8080`; variable de build `SENTRY_DSN_PANEL` |
| mibus-backup | `PGHOST`, `PGUSER=mibus_backup`, `PGPASSWORD`, `PGDATABASE`; `RCLONE_CONFIG_R2_*` y `BACKUP_BUCKET` (secretos); `AGE_RECIPIENT` (clave pública) |

Los `railway.toml` no llevan variables. Nada de esto va al repo.

### 4.6 Health checks y despliegues

| Archivo | Contenido principal |
|---|---|
| `backend/railway.api.toml` | `dockerfilePath`, `watchPatterns` (`backend/src/**`, `backend/Directory.*`, `global.json`, el Dockerfile), `healthcheckPath="/health/ready"`, `healthcheckTimeout=120`, `restartPolicyType="ON_FAILURE"`, `drainingSeconds=30` (más que los 10 s del writer) |
| `backend/railway.worker.toml` | sin healthcheck; `ON_FAILURE`; `overlapSeconds=0` |
| `backend/railway.ops.toml` | `NEVER`; deploy automático desactivado en la consola |
| `frontend/railway.toml` | `healthcheckPath="/healthz"` |
| `infra/postgres/railway.toml` | `watchPatterns=["infra/postgres/Dockerfile"]`, para no reiniciar la base por otros cambios |
| `infra/backup/railway.toml` | `cronSchedule="0 4,10,16,22 * * *"` (UTC = 00, 06, 12 y 18 de La Paz); `NEVER` |

- El healthcheck de Railway solo corre en el deploy; la vigilancia continua es el monitor externo.
- `/health/ready` da 503 con Postgres caído o migraciones faltantes (bloquea el deploy) y 200 con Redis caído.
- Railway manda `SIGTERM` y .NET hace el apagado ordenado.
- Las claves `drainingSeconds` y `overlapSeconds` se confirman contra el esquema vigente al escribir el 9b.

### 4.7 Dominios, HTTPS, cookies, WebSockets e IP del cliente
- **HTTPS:** lo termina el borde de Railway con certificado automático (CNAME + TXT). Kestrel y Caddy escuchan HTTP adentro; sin `UseHttpsRedirection`.
- **Mismo origen:** la API sin CORS fuera de Development. `Auth__AllowedOrigins__0` es el origen del panel (lo exige `OriginCheckMiddleware`); Caddy reenvía `Origin` sin tocarlo.
- **Cookies:** `__Host-mibus_at` y `__Secure-mibus_rt` (`Secure`, `HttpOnly`, `SameSite=Strict`) **sin cambios**, de primera parte en `panel.<dominio>`; `api.<dominio>` nunca las ve. Con CORS y subdominios hermanos también funcionarían; con `*.up.railway.app`, no.
- **WebSockets:** Railway soporta el `Upgrade`; el keepalive de 10 s mantiene la conexión; con una réplica no hacen falta afinidad ni backplane. A verificar en O5/F2 si el proxy corta las conexiones largas (los clientes reconectan; contar las reconexiones por hora y confirmar E13).
- **IP del cliente:**
  - `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` (confía en cualquier proxy, `ForwardLimit=1`) toma la **última** IP, la que agrega el borde. Un valor falso del cliente queda antes y se ignora.
  - Caddy reenvía el encabezado del borde sin agregar la suya.
  - Verificación de caja negra: 31 logins en un minuto desde una PC con dos `X-Forwarded-For` falsos distintos deben dar 429 igual, directo y por el panel.

### 4.8 Respaldos y restauración
- **Railway:** respaldos programados del volumen. Restaurar reemplaza el volumen; sirve para errores recientes.
- **`mibus-backup`:**
  - `pg_dump -Fc` como `mibus_backup` → `age -r $AGE_RECIPIENT` → `rclone rcat r2:$BACKUP_BUCKET/mibus/AAAA/MM/mibus-AAAAMMDD-HHMM.dump.age`;
  - `set -euo pipefail`: un fallo marca el cron como fallido;
  - 14 días de retención por regla del bucket.
- **`restore.sh`:**
  - descarga, descifra (`AGE_IDENTITY` solo al restaurar) y hace `pg_restore` como superusuario sobre una base creada por nuestro init (roles y PostGIS ya existen; se ignora el `CREATE EXTENSION` repetido);
  - después corre `verify.sql`: conteos, última migración, partición del mes y una consulta como `mibus_app` con `set_config('app.tenant_id', …)` que solo ve su central (RLS sigue activo).
- **Simulacro antes del piloto (O11):**
  1. restaurar un dump en un Postgres local con la misma imagen;
  2. restaurar una vez un respaldo de volumen en producción **antes** de los datos reales;
  3. cronometrar los dos: es el RTO real.
- **CI del 9e:** ida y vuelta con compose, un *remote* local de `rclone` y claves `age` efímeras.

### 4.9 Sentry, logs y alarmas
- **Logs:** JSON en el explorador de Railway.
- **Sentry:** proyectos `mibus-backend` (con etiqueta `service`) y `mibus-panel`; correo por problemas nuevos y picos; se filtran las desconexiones del cliente, `OperationCanceledException` y los 4xx.
- **Monitor externo** sobre `/health/ready` (palabra clave) y el panel.
- **Railway:** aviso de uso y despliegues fallidos.
- **Revisión semanal:** volumen y `pg_database_size`, métricas de campo, alertas y Sentry.

### 4.10 Costo estimado (aproximado; confirmar precios vigentes)

| Servicio | Supuesto | US$/mes |
|---|---|---|
| mibus-api | 0,1–0,2 vCPU, ~350 MB | 4–7 |
| mibus-worker | <0,05 vCPU, ~150 MB | 1,5–2 |
| postgres | ~300 MB, volumen 3–5 GB | 4–6 |
| redis | ~50 MB | 0,5–1 |
| mibus-panel | ~30 MB | 0,3–0,5 |
| mibus-ops y mibus-backup | segundos por ejecución | <0,5 |
| egreso | pasajeros ~1,7 MB/h, panel, respaldos | 0,5–2 |
| **Uso total** | | **~11–19** |
| **Plan Pro** (US$ 20 con US$ 20 de uso incluido) | | **~20–25** |

Fuera de Railway: dominio ~US$ 1–2/mes; R2, Sentry y UptimeRobot gratis con estos volúmenes; Play US$ 25 una vez y Apple US$ 99/año (D17). Se confirma en P2 y con O12.

## 5. PRs de código (nosotros)
Todos: CI en verde, sin comentarios en el código, sin secretos y los docs en el mismo PR.

**9a · Vulnerabilidades en la CI** (primero, pequeño).
- `backend.yml`: `dotnet list MiBus.slnx package --vulnerable --include-transitive --format json` y `jq` para fallar si hay alguna (el comando sale con 0 aunque encuentre).
- `frontend.yml`: `npm audit --audit-level=high`.
- Lo que aparezca se corrige en el mismo PR (con *pinning* en `Directory.Packages.props` u `overrides` de npm).
- **Pruebas:** la CI, más una rama temporal con un paquete vulnerable para ver que falla.
- **Docs:** `docs/02` (Base técnica), `docs/07` y `CLAUDE.md` (comando local opcional).

**9b · Imágenes del backend y producción de la API.** En paralelo con el 9a.
- **Archivos:**
  - `backend/Dockerfile.{api,worker,ops}`, `backend/ops/ops.sh`, `backend/railway.{api,worker,ops}.toml`, `.dockerignore`;
  - `infra/postgres/Dockerfile` y `railway.toml`;
  - `appsettings.Production.json` de la API y el Worker (solo logs JSON);
  - chequeo `schema` (con una sonda junto a `PostgresReadinessProbe`) y verificación de migraciones al arrancar el Worker;
  - migración `MigrationsHistoryReadAccess`;
  - job `images` en `backend.yml` con `docker build` de las cuatro imágenes, sin publicar.
- **Pruebas:**
  - Integración: migraciones al día dan `Healthy`; una pendiente da 503 `schema: Unhealthy`; de más, `Healthy`; el Worker con una pendiente no arranca.
  - Integración: con `ForwardedHeaders`, distinto `X-Forwarded-For` final da cupos distintos y un valor falso antepuesto no cambia el cupo.
  - Integración: `create-platform-admin` en `Production` con solo `ConnectionStrings__Migrator` funciona.
  - CI de imágenes: la API responde `/health`; `ops.sh` inválido sale con 64; ninguna corre como root (`docker inspect`).
- **Docs:**
  - `docs/09-despliegue.md` **nuevo** (runbook);
  - `docs/02`: Operación, Redis en producción (D7), Serilog (H5) y PITR (H7);
  - `CLAUDE.md`: estructura, regla PostGIS, `docker build` y lista de docs;
  - `docs/07`.

**9c · Panel en producción (mismo origen).** En paralelo con el 9b.
- **Archivos:**
  - `frontend/Dockerfile`, `Caddyfile`, `railway.toml`;
  - `API_BASE_URL = ''` con `proxy.conf.json` y `serve.options.proxyConfig` (sub-decisión), o `fileReplacements` solo en producción;
  - quitar `DevPanel` si nada lo usa;
  - `docker build` en `frontend.yml`.
- **Pruebas:**
  - Vitest: `isApiUrl` con base vacía; `EtagPoller` con `ETag` legible (guarda, manda `If-None-Match` y trata el 304 sin vaciar los datos).
  - Manual con forma de producción (imagen del panel con `API_UPSTREAM=host.docker.internal:5080`): 2FA, recarga y renovación; hub de Monitoreo; Alertas con 304 en DevTools; Exportar con su nombre; 503 con `Retry-After`; editor de rutas y zonas con la CSP.
  - Presupuestos del build.
- **Docs:** `docs/04`, `docs/02` (CORS), `CLAUDE.md` (`npm start`), `docs/09` y `docs/07`.

**9d · Observabilidad.** Depende del 9b (el panel, del 9c).
- **Archivos:**
  - Sentry en la API y el Worker (paquetes en `Directory.Packages.props`, solo con DSN);
  - heartbeat `{p}worker:heartbeat` al terminar `AlertDetectionJob` y chequeo `worker`;
  - `LogError` con tope en los descartes (H10) y el nivel de `rejected` revisado;
  - `@sentry/angular` en el panel, solo con DSN y sin PII; CSP.
- **Pruebas:**
  - Integración: el chequeo `worker` sin heartbeat da `Degraded`/200 y con heartbeat `Healthy`; la pasada deja la clave con TTL.
  - Unitaria: el descarte loguea una vez por ventana con el conteo (`FakeTimeProvider`, sin mocks).
  - Panel: sin DSN no se inicializa; el build entra en el presupuesto.
- **Docs:** `docs/02` (Operación), `docs/04`, `docs/09` (Sentry, UptimeRobot, Railway) y `docs/07`.

**9e · Respaldos.** Depende del 9b.
- **Archivos:**
  - `infra/backup/{Dockerfile, backup.sh, restore.sh, verify.sql, railway.toml}`;
  - `01-roles.sh` (rol opcional);
  - `infra/.env.example` (`MIBUS_BACKUP_PASSWORD=` vacío);
  - job de ida y vuelta en la CI.
- **Pruebas:**
  - ida y vuelta con `verify.sql` (conteos y aislamiento RLS);
  - un bucket inexistente da código ≠ 0;
  - sin `MIBUS_BACKUP_PASSWORD` se crean los cuatro roles de siempre.
- **Docs:** `docs/09` (restauración y simulacro), `docs/02` (respaldos, RPO y RTO), `CLAUDE.md` y `docs/07`.

**9f · Apps hacia producción.** Depende solo de D2 y D13.
- **Archivos:**
  - `applicationId` y `namespace` en los dos `build.gradle.kts`, `MainActivity` movida al paquete nuevo, `PRODUCT_BUNDLE_IDENTIFIER` de iOS (Runner y RunnerTests);
  - firma de release con `android/key.properties` (ya ignorado); sin él, el release falla en vez de firmar con debug;
  - `mobile/config/production.json`;
  - guarda en `mibus_core`: en `kReleaseMode`, una URL que no sea `https://` o que sea `10.0.2.2` muestra un error de configuración;
  - `network_security_config` con HTTP en claro solo en debug;
  - en `mobile.yml`, un build `--release` o `--profile` sin firma.
- **Pruebas:**
  - unitarias de la guarda;
  - integración del chofer y del pasajero en el Android con los ids nuevos;
  - CI de iOS con el bundle id nuevo;
  - sin `ACCESS_BACKGROUND_LOCATION`.
- **Docs:** `docs/05`, `docs/02` (riesgo (1) según D14), `CLAUDE.md` (builds de release), `docs/09` (keystore) y `docs/07`.

**9g+ · Ajustes del campo y del piloto (a demanda), cada uno solo si hace falta:**
- segundo nivel de batería;
- cambios por fabricante;
- `Public:PermitsPerMinute` o la política de `arrivals`;
- agregados (no se espera con 10 buses);
- KMZ, deshacer y teclado;
- umbrales por defecto.

## 6. Operación en Railway (el usuario)
- **O0 · Antes del código:**
  - plan (D16) y dominio (D2);
  - organización de Sentry con 2 proyectos;
  - bucket R2 con un token limitado al bucket y una regla de 14 días;
  - `age-keygen` (la clave privada al gestor de contraseñas);
  - UptimeRobot;
  - contraseñas (`openssl rand -hex 24`) y claves de Auth (`openssl rand -base64 32`) en el gestor de contraseñas.
- **O1 · Proyecto `mibus`:** región D1 en cada servicio, repo conectado y "Wait for CI".
- **O2 · postgres** (después del 9b):
  1. config path `infra/postgres/railway.toml`;
  2. **variables y volumen en `/var/lib/postgresql` antes del primer deploy**;
  3. sin dominio ni TCP público.
  - Verificar: `CREATE ROLE` en el log; con `railway ssh`, `\du` (sin `Superuser`; `Bypass RLS` solo `mibus_backup`) y `\dx` (`postgis` y `plpgsql`).
  - En la pestaña del volumen: qué respaldos y si hay PITR (H7); programar diarios y semanales.
- **O3 · redis:** quitar el TCP público y anotar la versión (≥ 7).
- **O4 · mibus-ops:** config path, deploy automático desactivado y variables; deploy con "Done." en el log; después el PlatformAdmin (4.4).
- **O5 · mibus-api:** config path y variables; dominio de Railway para probar y después `api.<dominio>`.
  - Verificar: `/health/ready` en `Healthy`; prueba de `X-Forwarded-For` (4.7); logs JSON filtrables; una conexión de SignalR de 60 min con las reconexiones contadas.
- **O6 · mibus-worker:** 1 réplica.
  - Verificar: las 5 tareas arrancan; `positions-partitions` en `Healthy`; `worker` en `Healthy` tras el 9d.
- **O7 · mibus-panel** (después del 9c): `panel.<dominio>` y `Auth__AllowedOrigins__0` en la API.
  - Verificar: 2FA, Monitoreo, Alertas con 304, Exportar y el 429 por el panel.
- **O8 · Primer uso:**
  1. el PlatformAdmin cambia la contraseña y configura el TOTP;
  2. crea la central y su TenantAdmin;
  3. con la central: línea, rutas de ida y vuelta, zonas, tarifa publicada, buses, choferes (PIN mostrado una vez) y umbrales.
- **O9 · Observabilidad** (después del 9d): DSN, reglas de Sentry, UptimeRobot, aviso y tope de uso; error de prueba con el correo confirmado.
- **O10 · mibus-backup** (después del 9e): ejecutarlo a mano y ver el archivo en R2.
- **O11 · Simulacro** (4.8): tiempos anotados en `docs/09`.
- **O12 · Carga** (D12):
  1. entorno `carga` con volumen nuevo;
  2. restaurar el dump de `central-carga`;
  3. `LoadSim` con 100 buses y 5 oyentes, y más si alcanza;
  4. anotar p95, CPU y RAM, `dropped` y `rejected`, `positions-writer` y el costo;
  5. **borrar el entorno**.

## 7. Campo y piloto (el usuario con los celulares; sin PR salvo el 9g+)
- **F1 · Builds de release** con `--dart-define-from-file=config/production.json`, instalados por la vía de D17.
- **F2 · Chofer (E2, E7, E8, E9, E10, E12, E13 y E11):**
  - con el Android económico y el Pixel, onboarding completo y datos móviles;
  - métricas con "Métricas de campo" (`railway ssh` + psql) y Diagnóstico;
  - criterios de `docs/07`.
- **F3 · Pasajero:** ≤ 2 MB/h (contador de Android, 1 h mirando una línea), aviso con la pantalla bloqueada (≥ 3 avisos en días distintos) y un Android económico.
- **F4 · iPhone real** por TestFlight o Xcode.
- **F5 · Latencia** por operador (Tigo, Entel, Viva):
  - p95 de `received_at − recorded_at` en E11;
  - `curl -w "%{time_connect} %{time_starttransfer}\n" -o /dev/null -s https://api.<dominio>/health` 20 veces con el celular de módem;
  - referencia: conexión p95 < 400 ms.
- **F6 · Arranque:** celulares o instalación para los choferes, capacitación de 30 min y el panel para el operador.
- **P1 · Semana 1:** revisión diaria de Sentry, UptimeRobot, alertas y huecos por chofer.
- **P2 · Revisión semanal:** costo, tamaño de la base, falsos positivos, tiempos de los reportes, batería por modelo y quejas.
- **P3 · Umbrales** (1–2 semanas): con el Historial de alertas, ajustar en `/configuracion/alertas`, sin código.
- **P4 · Decisiones finales:** agregados, KMZ, deshacer, teclado y segundo nivel de batería, solo si hace falta.
- Los resultados van a `docs/02` → "Resultados de campo (piloto)" en un PR de documentación.

## 8. Orden
```
Semana 1:  9a, 9b, 9f (paralelo) · O0 · luego O1–O6
Semana 2:  9c → O7, O8 · 9d → O9 · 9e → O10, O11
Semana 3:  O12 · F1–F5 → 9g+ si hace falta
Semana 4+: F6 · P1–P4
```
El 9b va primero entre los de despliegue. El 9c y el 9d pueden ir en paralelo. F2 puede empezar con O5, sin esperar al panel.

## 9. Criterio de terminado del Hito 9
- CI en verde (backend, frontend, mobile y contratos), con vulnerabilidades e imágenes; las pruebas nuevas de 9b, 9d y 9e pasan.
- Producción con `/health/ready` en `Healthy` (seis chequeos), panel en `panel.<dominio>` y apps contra `api.<dominio>`.
- Simulacro de restauración (dump y volumen) cronometrado.
- Carga con al menos 100 buses desde Cochabamba: p95 de `SendPositions` < 150 ms (la red se informa aparte si sola pasa de eso), `dropped` y `rejected` en 0, `positions-writer` `Healthy`.
- E2, E7–E13 y E11 cumplidos; el pasajero en ≤ 2 MB/h, con el aviso con la pantalla bloqueada; iPhone real probado.
- Piloto de al menos 2 semanas, umbrales revisados y costo confirmado.
- `docs/` al día y `docs/07` con el Hito 9 cerrado y lo que pasa a después: AWS, ACL de Redis, PMTiles, Sentry en las apps, secreto de dispositivo.

## 10. Documentos por PR

| PR | `docs/02` | `docs/04` | `docs/05` | `docs/07` | `docs/09` (nuevo) | `CLAUDE.md` |
|---|---|---|---|---|---|---|
| 9a | Base técnica | — | — | sí | — | comando opcional |
| 9b | Operación, Redis, roles en Railway, Serilog, PITR | — | — | sí | **se crea** | estructura, regla PostGIS, `docker build`, lista de docs |
| 9c | CORS del panel | mismo origen, proxy, ETag | — | sí | panel y CSP | `npm start` |
| 9d | Sentry, heartbeat, alarmas | Sentry | — | sí | Sentry, UptimeRobot, Railway | — |
| 9e | respaldos, RPO y RTO | — | — | sí | restauración y simulacro | respaldo en local |
| 9f | riesgo (1) de autenticación | — | ids, firma, configuración, distribución | sí | keystore y builds | builds de release |
| Campo | resultados (piloto), latencia, carga, costo | — | si cambia algo | cierre | tiempos reales | — |

## 11. Checklist "listo para el piloto"

**Infraestructura**
- [ ] Postgres con volumen y sin TCP público; `\du` y `\dx` correctos.
- [ ] Redis solo privado, con contraseña y versión ≥ 7.
- [ ] API y Worker en `Production`, 1 réplica cada uno, sin claves de desarrollo.
- [ ] `/health/ready` en `Healthy` con `postgres`, `redis`, `positions-writer`, `positions-partitions`, `schema` y `worker`.
- [ ] Migraciones por `mibus-ops`; la API como `mibus_app` (`pg_stat_activity`).
- [ ] HTTPS válido en `api.` y `panel.`.
- [ ] IP real verificada (429 con `X-Forwarded-For` falso), directo y por el panel.
- [ ] WebSocket estable 60 min.

**Seguridad y datos**
- [ ] Ningún secreto en el repo ni en las imágenes (`.dockerignore` y `docker history` revisados).
- [ ] Secretos también en el gestor de contraseñas del equipo.
- [ ] La CI falla ante vulnerabilidades.
- [ ] PlatformAdmin con la contraseña cambiada y el TOTP.
- [ ] Aviso escrito a la central sobre dónde quedan los datos, confirmado.

**Respaldos**
- [ ] Respaldos del volumen programados.
- [ ] Dumps cifrados cada 6 h en R2.
- [ ] Simulacro hecho y cronometrado; RPO y RTO aprobados.

**Observabilidad**
- [ ] Sentry recibe errores de API, Worker y panel (probado).
- [ ] UptimeRobot avisa con `Degraded` y con caída (probado en el entorno temporal).
- [ ] Aviso y tope de uso en Railway.

**Apps**
- [ ] `applicationId` y bundle id definitivos.
- [ ] Releases firmados con la clave propia; keystore respaldado fuera del repo.
- [ ] Builds con `production.json`; la guarda de URL probada.
- [ ] Chofer: E2, E7–E13 y E11 aprobados en el Android económico.
- [ ] Pasajero: ≤ 2 MB/h, aviso con la pantalla bloqueada e iPhone probados.
- [ ] Latencia de los tres operadores medida.

**Central**
- [ ] Línea, rutas, zonas y tarifa reales publicadas y revisadas con la central.
- [ ] Buses y choferes cargados, PINs entregados en persona y celulares vinculados.
- [ ] Operador y administrador capacitados.
- [ ] Carga hecha y entorno temporal borrado.

## 12. Riesgos y decisiones abiertas

| # | Tema | Riesgo | Recomendación |
|---|---|---|---|
| R1 | **Región** | Sin región en Sudamérica; ~120–200 ms | US East; medir en F5. Si E11 pasa los 10 s de p95 por la red, adelantar São Paulo |
| R2 | **`applicationId`** | Permanente en las tiendas | `<dominio invertido>.mibus.<app>`; decidir antes del 9f |
| R3 | **Dominio** | Con el de Railway, pasar a AWS obliga a reinstalar las apps | Dominio propio con `api.` y `panel.` |
| R4 | **Caída y pérdida** | Postgres sin alta disponibilidad | RPO ≤ 6 h y RTO ≤ 2 h. Para menos, archivado continuo del WAL (wal-g): no para el piloto |
| R5 | **Sentry** | Sin él no hay alarmas por errores | Sí en backend y panel; no en las apps |
| R6 | **Datos fuera de Sudamérica** | La central podría objetarlo (en Bolivia no conozco una ley general de datos personales vigente; sí el *habeas data* de la Constitución; no es asesoría legal) | Aviso escrito antes del piloto: qué datos (nombre y CI de choferes, modelo del celular, posiciones en servicio, usuarios del panel), dónde (Railway EE. UU., R2 cifrado, Sentry), cuánto tiempo (posiciones 90 días) y que se puede pasar a São Paulo |
| R7 | PITR | No confirmado | El plan no depende de PITR; O2 lo confirma |
| R8 | Redis sin ACL | Desvío de `docs/02` | Aceptarlo en el piloto; ACL en AWS |
| R9 | Cortes de WebSocket del proxy | Más reconexiones, algo de batería | Medir en O5 y F2 |
| R10 | Dos Worker unos segundos | Tareas duplicadas | Aceptado por idempotencia |
| R11 | Contraseña temporal en los logs | Exposición breve | Cambiarla de inmediato |
| R12 | Subida de la PC insuficiente para la carga grande | Sin la corrida de 2000 buses | El mínimo de 100 buses es el criterio; 2000 solo informa |
| R13 | OpenFreeMap sin SLA | Mapa caído | Estilo configurable; PMTiles en AWS |
| R14 | Cuotas gratuitas | Pueden cambiar | Revisarlas en P2 |
| R15 | Datos de Railway no confirmados (*targets*, `railway ssh`, `drainingSeconds`/`overlapSeconds`, límites por plan, PSL, logs JSON) | El diseño se apoya en ellos | Cada uno tiene su verificación en O2–O7 y una alternativa simple |

**Preguntas:**
1. ¿D1 (US East), D2 (¿qué dominio?) y D13 (ids exactos)?
2. ¿D3 (a), mismo origen por Caddy, con el proxy también en desarrollo?
3. ¿D4, `mibus-ops` con el chequeo `schema`?
4. ¿D7, Redis sin ACL en el piloto?
5. ¿D9, Sentry en backend y panel y no en las apps?
6. ¿D11, RPO 6 h y RTO 2 h con R2 (u otro proveedor S3)?
7. ¿D12, carga en un entorno temporal con datos restaurados?
8. ¿D14, seguir posponiendo el secreto de dispositivo?
9. ¿D16, plan Pro, y D17, la distribución? ¿Hay cuenta de Apple Developer?

Nada está aprobado. Con tus respuestas ajusto el plan y empiezo por el 9a y el 9b.

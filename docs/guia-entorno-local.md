# Guía del entorno local

Esta guía explica cómo levantar MiBus en una PC con Windows para desarrollar y para hacer pruebas de campo con un celular. Todos los comandos se ejecutan **desde la raíz del repo**. Los que se quedan corriendo van **cada uno en su propia terminal**.

Los comandos están en **PowerShell** y en **Git Bash**. Donde son iguales en las dos, se escriben una sola vez. La lista completa de comandos sueltos está en `CLAUDE.md` → "Comandos".

## 1. Requisitos

- Docker Desktop. También lo usan las pruebas de integración del backend.
- .NET SDK **11.0.101**, fijado en `global.json`.
- Node **26**, indicado en `frontend/.nvmrc`.
- Flutter **3.50.1** (Dart 3.14) y el SDK de Android. Para iOS hace falta una Mac.
- `cloudflared`, solo para las pruebas de campo con datos móviles: `winget install Cloudflare.cloudflared`.

## 2. Configuración inicial (una sola vez por PC)

```powershell
Copy-Item infra/.env.example infra/.env      # Git Bash: cp infra/.env.example infra/.env
dotnet tool restore                           # dotnet-ef local
cd frontend; npm ci; cd ..
cd mobile; flutter pub get; cd ..
```

Las contraseñas de `infra/.env.example` son las de desarrollo y coinciden con `appsettings.Development.json` de la API y del Worker. Si las cambias en `infra/.env`, cámbialas también ahí. `infra/.env` no se commitea.

## 3. Base de datos

### 3.1 Levantar Postgres y Redis y aplicar las migraciones

Hay que tener Docker Desktop abierto. Este paso se repite cada vez que hay migraciones nuevas.

```powershell
docker compose -f infra/docker-compose.yml up -d
```

Variable del migrador. Lee la contraseña de `infra/.env` sin mostrarla y vale solo para esa terminal.

**PowerShell**
```powershell
$pw = ((Get-Content infra/.env | Select-String '^MIBUS_MIGRATOR_PASSWORD=').Line -split '=', 2)[1]
$env:ConnectionStrings__Migrator = "Host=localhost;Port=5432;Database=mibus;Username=mibus_migrator;Password=$pw"
```

**Git Bash**
```bash
export ConnectionStrings__Migrator="Host=localhost;Port=5432;Database=mibus;Username=mibus_migrator;Password=$(grep '^MIBUS_MIGRATOR_PASSWORD=' infra/.env | cut -d= -f2-)"
```

Migraciones, en la misma terminal:
```powershell
dotnet ef database update --project backend/src/MiBus.Infrastructure --startup-project backend/src/MiBus.Infrastructure --context MiBusDbContext
```

### 3.2 Datos: primer uso real o datos de prueba

Corre estos comandos en la misma terminal, con `ConnectionStrings__Migrator` definida. Elige una opción.

**Opción A · Primer uso (base vacía, como en producción)**

```powershell
dotnet run --project backend/src/MiBus.Api -- create-platform-admin --email <correo> --name "<nombre>"
```

- El comando muestra una **contraseña temporal** una sola vez.
- En el primer ingreso al panel te pide cambiarla y configurar el 2FA.
- Desde el panel:
  1. Como **administrador de plataforma**, crea la central y su administrador.
  2. Como **administrador de la central**, crea la línea y publica su recorrido en Rutas (ida, y vuelta si la hay).
  3. Después crea las zonas y la tarifa, los buses y los choferes. El PIN del chofer se muestra una sola vez.

**Opción B · Datos de prueba (solo Development, base local)**

```powershell
dotnet run --project backend/src/MiBus.Api -- seed                    # central-prueba, línea 105, buses y choferes
dotnet run --project backend/src/MiBus.Api -- seed-history --days 14   # opcional: historial para Reportes
```

Los usuarios y el secreto TOTP están en `docs/02-arquitectura.md` → "Datos de desarrollo". Por ejemplo, el panel es `admin@central-prueba.dev` / `mibus-dev-2026` y el chofer es CI `7000001` / PIN `111111`.

## 4. Arranque diario

Si la base ya existe, alcanza con `docker compose ... up -d` (paso 3.1) y estas terminales:

| Terminal | Comando | Queda en |
|---|---|---|
| API | `dotnet run --project backend/src/MiBus.Api` | `http://localhost:5080` |
| Worker | `dotnet run --project backend/src/MiBus.Worker` | (alertas, cierre de turnos, métricas) |
| Panel | `cd frontend` y luego `npm start` | `http://localhost:4200` |

Para comprobar la API: `curl.exe http://localhost:5080/health` en PowerShell, o `curl http://localhost:5080/health` en Git Bash. Debe responder `Healthy`.

Sin Redis la API arranca en modo degradado: guarda las posiciones, pero no hay estado en vivo ni difusión. Sin el Worker no se generan alertas ni se cierran turnos abandonados.

## 5. Apps en un celular físico

Las apps necesitan saber la URL de la API al compilar (`--dart-define=MIBUS_API_URL=...`). Sin ella apuntan a `http://10.0.2.2:5080`, que solo funciona en el emulador de Android.

### 5.1 Elegir cómo llega el celular a la API

**En la calle, con datos móviles: túnel de Cloudflare (otra terminal)**
```powershell
cloudflared tunnel --url http://localhost:5080
```

- En la salida aparece la URL `https://<algo>.trycloudflare.com`.
- Compruébala en el navegador del celular, con el Wi-Fi apagado: `https://<algo>.trycloudflare.com/health` debe responder `Healthy`.
- **La URL cambia cada vez que reinicias `cloudflared`.** Cada vez hay que volver a compilar las apps con la URL nueva.

**En la misma red Wi-Fi, sin túnel:**
- Levanta la API con `dotnet run --project backend/src/MiBus.Api --launch-profile lan`.
- Usa `http://<IP de la PC en el Wi-Fi>:5080`.
- La IP aparece con `ipconfig`.

### 5.2 Compilar e instalar

Con el celular conectado por USB o por depuración inalámbrica (compruébalo con `flutter devices`). Usa `--profile` para las pruebas: el modo debug gasta más batería y distorsiona las mediciones.

**PowerShell**
```powershell
$url = "https://<algo>.trycloudflare.com"
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"

cd mobile/chofer
flutter build apk --profile --dart-define=MIBUS_API_URL=$url
& $adb install -r build/app/outputs/flutter-apk/app-profile.apk

cd ../pasajero
flutter build apk --profile --dart-define=MIBUS_API_URL=$url
& $adb install -r build/app/outputs/flutter-apk/app-profile.apk
cd ../..
```

**Git Bash**
```bash
URL=https://<algo>.trycloudflare.com
ADB="$LOCALAPPDATA/Android/Sdk/platform-tools/adb.exe"

cd mobile/chofer
flutter build apk --profile --dart-define=MIBUS_API_URL=$URL
"$ADB" install -r build/app/outputs/flutter-apk/app-profile.apk

cd ../pasajero
flutter build apk --profile --dart-define=MIBUS_API_URL=$URL
"$ADB" install -r build/app/outputs/flutter-apk/app-profile.apk
cd ../..
```

Para ver los logs mientras usas la app, en lugar de instalarla corre `flutter run --profile --dart-define=MIBUS_API_URL=<url>` desde `mobile/chofer` o `mobile/pasajero`.

**Instalar como recién instaladas** (sin sesión, sin datos y sin permisos), por ejemplo después de recrear la base:
```powershell
& $adb uninstall com.example.mibus_chofer
& $adb uninstall com.example.mibus_pasajero
```
Después instala de nuevo los APK (sin `-r`).

### 5.3 Qué se ve

- **Chofer:** ingresas con CI y PIN, eliges el bus e inicias el turno.
- **Panel → Monitoreo:** se ve el bus en tiempo real, con rastro, ocupación, avance y alertas.
- **Pasajero:** la misma línea con el bus en movimiento.

Si te alejas más de 300 m del recorrido durante 3 minutos, aparece la alerta "fuera de ruta". Para una prueba realista, dibuja y publica en Rutas el recorrido que vas a hacer.

Métricas de la prueba: la consulta de `docs/02-arquitectura.md` → "Métricas de campo" y la pantalla Diagnóstico del chofer (toque largo en el indicador de "En ruta").

## 6. Apagar

- `Ctrl+C` en las terminales de la API, el Worker, el panel y el túnel.
- Después:
  ```powershell
  docker compose -f infra/docker-compose.yml stop
  ```

## 7. Recrear la base desde cero

Borra **todos** los datos locales. Los roles de `infra/postgres/init/` solo se crean con el volumen vacío.

```powershell
docker compose -f infra/docker-compose.yml down -v
docker compose -f infra/docker-compose.yml up -d
```

Después repite el paso 3: variable del migrador, migraciones y la opción A o B. Las apps instaladas tienen guardada una sesión de la base anterior y piden ingresar de nuevo; para dejarlas como nuevas, desinstálalas (paso 5.2).

## 8. Problemas comunes

| Síntoma | Causa y solución |
|---|---|
| `failed to connect to the docker API` | Docker Desktop no está abierto. |
| `dotnet ef` o `seed` fallan con "Failed to connect to 127.0.0.1:5432" | Postgres no está levantado (`docker compose ... up -d`). |
| `dotnet ef` pide la cadena del migrador | Falta `ConnectionStrings__Migrator` en esa terminal (paso 3.1). |
| La app del celular no conecta | Compilaste sin `MIBUS_API_URL`, la URL del túnel cambió, o en la red local la API no se levantó con `--launch-profile lan` o el firewall bloquea el puerto 5080. |
| El túnel responde desde el celular pero no desde la PC, y `cloudflared` muestra `Failed to initialize DNS local resolver` | El DNS de la PC no responde; el túnel funciona igual. Opcional: usar el DNS de Cloudflare en el Wi-Fi (PowerShell como administrador: `Set-DnsClientServerAddress -InterfaceAlias "Wi-Fi" -ServerAddresses ("1.1.1.1","1.0.0.1")`; para volver al de tu proveedor: `-ResetServerAddresses`). |
| Huecos en las posiciones durante la prueba | La PC se suspendió o perdió internet. Desactiva la suspensión durante la prueba. Lo que el chofer encoló se envía al volver la conexión. |

# mibus_chofer

App **MiBus Chofer** (solo Android). Miembro del workspace de pub en `mobile/`; usa `mibus_core`.

```bash
cd mobile && flutter pub get   # resuelve todo el workspace
cd chofer && flutter run
```

## Probar con el backend local
1. Levanta la API (`--launch-profile lan` si usas un celular por wifi) y lanza la app:
   ```bash
   cd mobile/chofer && flutter run --dart-define=MIBUS_API_URL=http://10.0.2.2:5080
   ```
   En un celular físico usa `http://<IP-de-tu-PC>:5080`.
2. Entra con CI + PIN (seed: CI `7000001`, PIN `111111`). El primer login vincula el celular; si el chofer ya está vinculado a otro (por ejemplo `mibus-dev-device` de `dev-driver-token`), la central lo desvincula con `POST /admin/drivers/{id}/device/unlink`.
3. La primera vez la app pide los permisos en `/permisos`: ubicación **precisa** "mientras se usa" (obligatoria), notificaciones, batería sin restricciones, la guía del fabricante y el aviso de no usar "Forzar detención". No pide "permitir todo el tiempo".
4. Hasta el Hito 5c la pantalla de envío está en `/dev` (menú de `/turno` → "Prueba de ubicación") y usa el motor real: cola SQLite que sobrevive a que maten el proceso, frecuencia adaptable (~5 s en movimiento, ~30 s detenido) y estado completo del servicio. Abre antes el turno del chofer desde el panel o la API: sin turno el servidor responde `no-active-shift`, la app lo verifica con `GET /driver/me/assignment` y el servicio se detiene solo. Ver `docs/05-apps-moviles.md` → Motor de ubicación y `docs/02-arquitectura.md` → Turnos y vueltas.

## Revisar los permisos del APK
```bash
cd mobile/chofer && flutter build apk --debug
"$ANDROID_HOME/build-tools/<versión>/aapt2" dump permissions build/app/outputs/flutter-apk/app-debug.apk
```
No debe aparecer `ACCESS_BACKGROUND_LOCATION` (la CI lo revisa en `main`).

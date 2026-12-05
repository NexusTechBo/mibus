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
3. Hasta el Hito 5c la pantalla de envío de la PoC está en `/dev` y usa el token de la sesión. Sin turno abierto el servidor responde `no-active-shift`. Ver `docs/02-arquitectura.md` → Turnos y vueltas.

# mibus_chofer

App **MiBus Chofer** (solo Android). Miembro del workspace de pub en `mobile/`; usa `mibus_core`.

```bash
cd mobile && flutter pub get   # resuelve todo el workspace
cd chofer && flutter run
```

## Probar con el backend local (hasta tener pantalla de login, Hito 5)
1. Obtén un JWT de chofer de desarrollo (solo Development y base local):
   ```bash
   T=$(dotnet run --project backend/src/MiBus.Api -- dev-driver-token --ci 7000001)
   ```
2. Abre un turno (o desde el panel con `POST /admin/shifts`):
   ```bash
   curl -X POST http://localhost:5080/driver/shifts -H "Authorization: Bearer $T" -H "Content-Type: application/json" \
     -d '{"busId":"00000000-0000-0000-0000-00000000b001","direction":"Outbound"}'
   ```
3. Lanza la app con ese token:
   ```bash
   cd mobile/chofer && flutter run --dart-define=MIBUS_DEVICE_TOKEN=$T --dart-define=MIBUS_API_URL=http://10.0.2.2:5080
   ```
Sin turno abierto, el servidor responde `no-active-shift` y descarta las posiciones. Ver `docs/02-arquitectura.md` → Turnos y vueltas.

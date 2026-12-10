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
4. En **Iniciar turno** elige el bus (el sugerido o "Cambiar") y el sentido, revisa los checks (ubicación, conexión, batería y hora del celular) y toca "Iniciar turno". La app abre el turno (`POST /driver/shifts`, con diálogo de relevo si el bus está en turno), arranca el servicio de ubicación y pasa a **En ruta**: ocupación con un toque, "Llegué a … · iniciar …" para cambiar de sentido y "Terminar". El servicio usa la cola SQLite (sobrevive a que maten el proceso) y la frecuencia adaptable (~5 s en movimiento, ~30 s detenido).
5. **Diagnóstico:** toque largo en el indicador "Compartiendo ubicación" de En ruta o menú de Iniciar turno → "Diagnóstico". Muestra el estado del servicio, la cola, los contadores, los permisos y el desfase del reloj (sirve para las pruebas de campo sin `adb`).
6. **Mis turnos:** botón de la esquina de Iniciar turno (`GET /driver/shifts?period=Today|Week|Month`).

Detalle en `docs/05-apps-moviles.md` (Pantallas de turno, Motor de ubicación) y `docs/02-arquitectura.md` (Turnos y vueltas).

## Prueba manual del flujo completo
Con la API y el Worker levantados (`seed` aplicado) y la app en un Android real o emulador:
1. **Login:** CI `7000001`, PIN `111111`. Completa los permisos si los pide.
2. **Iniciar turno:** deja el bus sugerido (o "Cambiar" y busca por interno o placa), elige el sentido, revisa que los checks estén en verde y toca "Iniciar turno". Debe abrir **En ruta** con el punto verde y "Compartiendo ubicación".
3. **Posiciones:** abre `http://localhost:4200/dev/tracking` en el panel (o el mapa de la central) y comprueba que el bus se mueve. Con el emulador, mueve la ubicación desde *Extended controls → Location*. Corta los datos un minuto: el indicador pasa a ámbar "Sin conexión" y, al volver, la cola se vacía (Diagnóstico → pendientes en 0).
4. **Ocupación:** toca "Lleno"; queda seleccionado sin diálogo. Sin señal muestra el reloj y "se enviará cuando vuelva la conexión"; al volver la señal se envía solo.
5. **Cambiar sentido:** toca "Llegué a … · iniciar …" y confirma. La vuelta sube en uno, el sentido cambia y la ocupación vuelve a "Vacío".
6. **Terminar:** toca "Terminar" y confirma. Vuelve a Iniciar turno y la notificación del servicio desaparece. Si no había señal, aparece el aviso de que se confirmará con la central.
7. **Mis turnos:** desde el botón de la esquina de Iniciar turno, revisa "Hoy" (vueltas, horas en ruta y km), la semana y el turno recién cerrado en la lista del mes.

## Pruebas de integración
```bash
cd mobile/chofer && flutter test integration_test   # necesita un Android conectado (flutter devices)
```

## Revisar los permisos del APK
```bash
cd mobile/chofer && flutter build apk --debug
"$ANDROID_HOME/build-tools/<versión>/aapt2" dump permissions build/app/outputs/flutter-apk/app-debug.apk
```
No debe aparecer `ACCESS_BACKGROUND_LOCATION` (la CI lo revisa en `main`).

# 07 · Plan de implementación del MVP

Avanzar un hito por vez. Cada hito termina con pruebas pasando y `docs/` actualizado.

## Hito 0 · Base del repositorio ✅
> Cerrado. Decisiones: .NET 11 y base técnica en `02-arquitectura.md`; panel en `04-panel-web.md`; apps en `05-apps-moviles.md`. `scripts/generate-clients.sh` se pospone al Hito 2 (junto con el OpenAPI). Pendiente: applicationId definitivo de las apps.

- Estructura de carpetas, `.gitignore`, `.editorconfig`, README.
- `infra/docker-compose.yml` con PostgreSQL + PostGIS y Redis.
- Solución .NET con los 5 proyectos y los 2 de pruebas; proyecto Angular sin SSR; workspace de Dart con `mibus_core`, `pasajero` y `chofer`.
- CI básica: compilar y probar backend, frontend y mobile.

## Hito 1 · Prueba de concepto de tiempo real (reduce el mayor riesgo)
- Hub SignalR mínimo en ASP.NET Core con grupos.
- App Flutter mínima que envía posiciones cada 5 s **en segundo plano** y otra que las recibe.
- Probar reconexión, pérdida de señal y app en segundo plano en un Android real.
- Decidir: cliente SignalR para Dart o WebSocket propio. Documentar la decisión en `02-arquitectura.md`.

## Hito 2 · Backend base
- Dominio y `DbContext` con PostGIS; migraciones; filtro global por tenant + RLS.
- Autenticación de panel (correo + contraseña + TOTP) y de chofer (CI + PIN + dispositivo).
- CRUD de tenants, líneas, propietarios, buses, choferes, usuarios.
- OpenAPI + `scripts/generate-clients.sh`.
- Datos de prueba: una central con la línea 105 de ejemplo.

## Hito 3 · Rutas, zonas y tarifas
- Rutas ida/vuelta versionadas (GeoJSON), puntos de referencia, zonas.
- Tarifas por tramo × categoría con borrador → publicación.
- Endpoints públicos de líneas, rutas y tarifas.

## Hito 4 · Tracking completo
- Turnos y vueltas; recepción de posiciones (incluido envío en lote); proyección sobre la ruta.
- Estado vivo en Redis; difusión por grupos; historial en lote desde el Worker.
- ETA, bus delante/detrás, ocupación.

## Hito 5 · App del chofer
- Login, iniciar turno, en ruta, mis turnos (ver `05-apps-moviles.md` y `docs/diseno/`).
- Ubicación en segundo plano con cola local sin señal.

## Hito 6 · App del pasajero
- Inicio con mapa y líneas cercanas, detalle de línea con buses en vivo, tarifas, aviso de llegada.

## Hito 7 · Panel web
- Login con 2FA, monitoreo en vivo, flota, turnos, editor de rutas y zonas, tarifas, configuración, plataforma.

## Hito 8 · Alertas y reportes
- Detección de alertas en el Worker y su atención en el panel.
- Reportes de operación y exportación a Excel.

## Hito 9 · Piloto
- Despliegue en AWS São Paulo, Sentry, respaldos de base de datos.
- Piloto con una línea real de Cochabamba; ajustar umbrales y consumo de batería.

## Primeros pedidos sugeridos para Claude Code
1. "Lee CLAUDE.md y todo docs/. Resume en 10 líneas lo que entendiste del proyecto y dime qué dudas tienes antes de empezar."
2. "Propón el plan detallado del Hito 0 y espera mi aprobación."
3. "Implementa el Hito 0."
4. "Propón el plan del Hito 1 (prueba de concepto de tiempo real)."

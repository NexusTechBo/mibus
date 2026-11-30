# 06 · Fase 2: pagos con QR (NO implementar en el MVP)

Este documento solo guarda las decisiones tomadas para cuando se retome el tema. **No crear tablas, endpoints ni pantallas de pagos durante el MVP.**

## Decisiones
- **Sin billetera propia.** Guardar saldo de usuarios exige licencia ante ASFI. Se usará el **QR interoperable** de los bancos bolivianos: el pasajero paga con Yape o la app de cualquier banco.
- **El dinero llega a la cuenta de la central**, no a la del chofer ni a la del propietario.
- **QR dinámico por cobro**, generado vía API del banco, con una referencia única que identifica línea, interno, turno y correlativo (p. ej. `L105-I27-T0412-0087`). El webhook del banco usa esa referencia para asignar el pago al bus.
- El chofer elige tramo y categoría; **el servidor calcula el monto** con la tarifa vigente; la app muestra el QR y anuncia "Pago recibido" en voz alta.
- **Banco aún no definido:** interfaz `IBankProvider` (crear QR, interpretar webhook, descargar extracto) con un `SimulatedBankProvider` para desarrollo, que genera QR de prueba, dispara webhooks firmados y produce extractos con diferencias configurables.
- **Conciliación diaria** contra el extracto bancario y **liquidación por bus y periodo**: la central paga a cada propietario fuera del sistema y marca la liquidación como pagada.
- NFC y tarjetas prepago: descartados por ahora.
- Modelo de negocio posible: suscripción mensual por bus pagada por la central.

## Diseños existentes
En el canvas de diseño, página "Fase 2 · Pagos QR": cobro QR del chofer, mis ingresos del chofer, e ingresos y liquidación de la central.

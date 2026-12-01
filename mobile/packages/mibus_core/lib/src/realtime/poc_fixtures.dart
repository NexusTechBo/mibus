/// Fixed ids of the Hito 1 real-time proof of concept.
///
/// They match `Poc:Devices` in the backend's `appsettings.Development.json`
/// (see `docs/02-arquitectura.md`). Remove this file when the apps get real
/// lines from the API.
library;

/// The tenant of the proof of concept.
const String pocTenantId = '00000000-0000-0000-0000-000000000001';

/// Line 105, the only line of the proof of concept.
const String pocLine105Id = '00000000-0000-0000-0000-000000000105';

/// The bus mapped to the device token `poc-bus-1` (Outbound).
const String pocBus1Id = '00000000-0000-0000-0000-00000000b001';

/// The bus mapped to the device token `poc-bus-2` (Inbound).
const String pocBus2Id = '00000000-0000-0000-0000-00000000b002';

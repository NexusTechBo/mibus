import 'package:mibus_core/mibus_core.dart';

final class LiveBus {
  const LiveBus({
    required this.busId,
    required this.lat,
    required this.lng,
    required this.recordedAt,
    required this.updatedAt,
    this.speedKmh,
    this.heading,
    this.internalNumber,
    this.plate,
    this.progressM,
    this.avgSpeedKmh,
    this.occupancy,
    this.routeId,
  });

  factory LiveBus.fromBusMoved(BusMoved bus, {required Duration updatedAt}) =>
      LiveBus(
        busId: bus.busId,
        lat: bus.lat,
        lng: bus.lng,
        recordedAt: bus.recordedAt,
        updatedAt: updatedAt,
        speedKmh: bus.speedKmh,
        heading: bus.heading,
        internalNumber: bus.internalNumber,
        plate: bus.plate,
        progressM: bus.progressM,
        avgSpeedKmh: bus.avgSpeedKmh,
        occupancy: bus.occupancy,
        routeId: bus.routeId,
      );

  final String busId;

  final double lat;

  final double lng;

  final DateTime recordedAt;

  final Duration updatedAt;

  final double? speedKmh;

  final double? heading;

  final String? internalNumber;

  final String? plate;

  final int? progressM;

  final double? avgSpeedKmh;

  final Occupancy? occupancy;

  final String? routeId;

  LiveBus moved(LineBusMoved event, {required Duration updatedAt}) => LiveBus(
    busId: busId,
    lat: event.lat,
    lng: event.lng,
    recordedAt: event.recordedAt,
    updatedAt: updatedAt,
    speedKmh: event.speedKmh,
    heading: event.heading,
    internalNumber: event.internalNumber ?? internalNumber,
    plate: plate,
    progressM: event.progressM,
    avgSpeedKmh: event.avgSpeedKmh,
    occupancy: event.occupancy,
    routeId: event.routeId,
  );

  LiveBus withIdentity({String? internalNumber, String? plate}) =>
      (internalNumber == null || this.internalNumber != null) &&
          (plate == null || this.plate != null)
      ? this
      : LiveBus(
          busId: busId,
          lat: lat,
          lng: lng,
          recordedAt: recordedAt,
          updatedAt: updatedAt,
          speedKmh: speedKmh,
          heading: heading,
          internalNumber: this.internalNumber ?? internalNumber,
          plate: this.plate ?? plate,
          progressM: progressM,
          avgSpeedKmh: avgSpeedKmh,
          occupancy: occupancy,
          routeId: routeId,
        );

  LiveBus withFallback(LiveBus? previous) => previous == null
      ? this
      : LiveBus(
          busId: busId,
          lat: lat,
          lng: lng,
          recordedAt: recordedAt,
          updatedAt: updatedAt,
          speedKmh: speedKmh,
          heading: heading,
          internalNumber: internalNumber ?? previous.internalNumber,
          plate: plate ?? previous.plate,
          progressM: progressM,
          avgSpeedKmh: avgSpeedKmh,
          occupancy: occupancy,
          routeId: routeId,
        );
}

final class LiveLineState {
  const LiveLineState({this.buses = const {}, this.hasSnapshot = false});

  static const LiveLineState empty = LiveLineState();

  static const Duration joinWindow = Duration(seconds: 10);

  final Map<String, LiveBus> buses;

  final bool hasSnapshot;

  LiveLineState applySnapshot(
    List<BusMoved> snapshot, {
    required Duration receivedAt,
    required Duration Function(DateTime recordedAt) ageOf,
  }) {
    final next = <String, LiveBus>{};
    for (final bus in snapshot) {
      final previous = buses[bus.busId];
      if (previous != null && !bus.recordedAt.isAfter(previous.recordedAt)) {
        next[bus.busId] = bus.recordedAt.isAtSameMomentAs(previous.recordedAt)
            ? previous.withIdentity(
                internalNumber: bus.internalNumber,
                plate: bus.plate,
              )
            : previous;
        continue;
      }
      next[bus.busId] = LiveBus.fromBusMoved(
        bus,
        updatedAt: _datedAt(receivedAt, bus.recordedAt, ageOf),
      ).withFallback(previous);
    }
    for (final MapEntry(:key, :value) in buses.entries) {
      if (next.containsKey(key)) continue;
      if (receivedAt - value.updatedAt <= joinWindow) next[key] = value;
    }
    return LiveLineState(buses: Map.unmodifiable(next), hasSnapshot: true);
  }

  LiveLineState applyLineBusMoved(
    LineBusMoved event, {
    required Duration receivedAt,
    Duration Function(DateTime recordedAt)? ageOf,
  }) {
    final previous = buses[event.busId];
    if (previous != null && !event.recordedAt.isAfter(previous.recordedAt)) {
      return this;
    }
    receivedAt = _datedAt(receivedAt, event.recordedAt, ageOf);
    final bus = previous == null
        ? LiveBus(
            busId: event.busId,
            lat: event.lat,
            lng: event.lng,
            recordedAt: event.recordedAt,
            updatedAt: receivedAt,
            speedKmh: event.speedKmh,
            heading: event.heading,
            internalNumber: event.internalNumber,
            progressM: event.progressM,
            avgSpeedKmh: event.avgSpeedKmh,
            occupancy: event.occupancy,
            routeId: event.routeId,
          )
        : previous.moved(event, updatedAt: receivedAt);
    return _with(bus);
  }

  LiveLineState applyBusMoved(
    BusMoved event, {
    required Duration receivedAt,
    Duration Function(DateTime recordedAt)? ageOf,
  }) {
    final previous = buses[event.busId];
    if (previous != null && !event.recordedAt.isAfter(previous.recordedAt)) {
      return this;
    }
    receivedAt = _datedAt(receivedAt, event.recordedAt, ageOf);
    return _with(
      LiveBus.fromBusMoved(event, updatedAt: receivedAt).withFallback(previous),
    );
  }

  LiveLineState remove(String busId) {
    if (!buses.containsKey(busId)) return this;
    return LiveLineState(
      buses: Map.unmodifiable({...buses}..remove(busId)),
      hasSnapshot: hasSnapshot,
    );
  }

  LiveLineState _with(LiveBus bus) => LiveLineState(
    buses: Map.unmodifiable({...buses, bus.busId: bus}),
    hasSnapshot: hasSnapshot,
  );
}

Duration _datedAt(
  Duration receivedAt,
  DateTime recordedAt,
  Duration Function(DateTime recordedAt)? ageOf,
) {
  if (ageOf == null) return receivedAt;
  final age = ageOf(recordedAt);
  return age.isNegative ? receivedAt : receivedAt - age;
}

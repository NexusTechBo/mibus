import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../app/activity.dart';
import '../storage/local_store.dart';
import 'geo.dart';
import 'location_gateway.dart';

final locationGatewayProvider = Provider<LocationGateway>(
  (ref) => const GeolocatorLocationGateway(),
);

const String locationAskedKey = 'location-asked';

final locationPermissionProvider =
    NotifierProvider<LocationPermissionController, LocationAccess?>(
      LocationPermissionController.new,
    );

final class LocationPermissionController extends Notifier<LocationAccess?> {
  int _generation = 0;

  @override
  LocationAccess? build() {
    ref.listen(appVisibleProvider, (previous, visible) {
      if (visible && previous == false) unawaited(refresh());
    });
    unawaited(refresh());
    return null;
  }

  Future<void> refresh() => _apply(ref.read(locationGatewayProvider).check);

  Future<void> request() => _apply(ref.read(locationGatewayProvider).request);

  Future<void> askOnce() async {
    final store = ref.read(settingsStoreProvider);
    if (await store.read(locationAskedKey) == true) return;
    final current = state ?? await ref.read(locationGatewayProvider).check();
    if (!ref.mounted || current.granted) return;
    if (current.permission == LocationPermissionState.deniedForever) return;
    await store.write(locationAskedKey, true);
    await request();
  }

  Future<bool> openSettings() =>
      ref.read(locationGatewayProvider).openSettings();

  Future<void> _apply(Future<LocationAccess> Function() call) async {
    final generation = ++_generation;
    final access = await call();
    if (!ref.mounted || generation != _generation) return;
    state = access;
  }
}

sealed class PassengerLocation {
  const PassengerLocation();
}

final class LocationUnknown extends PassengerLocation {
  const LocationUnknown();
}

final class LocationDenied extends PassengerLocation {
  const LocationDenied({
    this.permanently = false,
    this.serviceDisabled = false,
  });

  final bool permanently;

  final bool serviceDisabled;

  @override
  bool operator ==(Object other) =>
      other is LocationDenied &&
      other.permanently == permanently &&
      other.serviceDisabled == serviceDisabled;

  @override
  int get hashCode => Object.hash(permanently, serviceDisabled);
}

final class LocationFix extends PassengerLocation {
  const LocationFix(this.fix, {this.approximate = false});

  final GeoFix fix;

  final bool approximate;

  GeoPoint get point => fix.point;

  @override
  bool operator ==(Object other) =>
      other is LocationFix &&
      other.fix == fix &&
      other.approximate == approximate;

  @override
  int get hashCode => Object.hash(fix, approximate);
}

final passengerLocationProvider =
    NotifierProvider<PassengerLocationController, PassengerLocation>(
      PassengerLocationController.new,
    );

final class PassengerLocationController extends Notifier<PassengerLocation> {
  GeoFix? _lastFix;

  @override
  PassengerLocation build() {
    final access = ref.watch(locationPermissionProvider);
    final visible = ref.watch(appVisibleProvider);
    if (access == null) return const LocationUnknown();
    if (!access.granted) {
      return LocationDenied(
        permanently: access.permission == LocationPermissionState.deniedForever,
      );
    }
    if (!access.serviceEnabled) {
      return const LocationDenied(serviceDisabled: true);
    }
    if (visible) {
      final subscription = ref
          .read(locationGatewayProvider)
          .positions()
          .listen(
            (fix) {
              _lastFix = fix;
              state = LocationFix(fix, approximate: access.approximate);
            },
            onError: (Object _) {
              if (ref.mounted) {
                unawaited(
                  ref.read(locationPermissionProvider.notifier).refresh(),
                );
              }
            },
          );
      ref.onDispose(subscription.cancel);
    }
    final last = _lastFix;
    return last == null
        ? const LocationUnknown()
        : LocationFix(last, approximate: access.approximate);
  }
}

enum OriginSource { location, picked }

final class SearchOrigin {
  const SearchOrigin({
    required this.point,
    required this.source,
    this.approximate = false,
    this.label,
  });

  final GeoPoint point;

  final OriginSource source;

  final bool approximate;

  final String? label;

  @override
  bool operator ==(Object other) =>
      other is SearchOrigin &&
      other.point == point &&
      other.source == source &&
      other.approximate == approximate &&
      other.label == label;

  @override
  int get hashCode => Object.hash(point, source, approximate, label);
}

typedef PickedOrigin = ({GeoPoint point, String? label});

final pickedOriginProvider =
    NotifierProvider<PickedOriginController, PickedOrigin?>(
      PickedOriginController.new,
    );

final class PickedOriginController extends Notifier<PickedOrigin?> {
  @override
  PickedOrigin? build() => null;

  void pick(GeoPoint point, {String? label}) =>
      state = (point: point, label: label);

  void useMyLocation() => state = null;
}

final searchOriginProvider = Provider<SearchOrigin?>((ref) {
  final picked = ref.watch(pickedOriginProvider);
  if (picked != null) {
    return SearchOrigin(
      point: picked.point,
      source: OriginSource.picked,
      label: picked.label,
    );
  }
  return switch (ref.watch(passengerLocationProvider)) {
    LocationFix(:final point, :final approximate) => SearchOrigin(
      point: point,
      source: OriginSource.location,
      approximate: approximate,
    ),
    _ => null,
  };
});

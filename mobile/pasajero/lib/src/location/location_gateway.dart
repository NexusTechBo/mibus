import 'package:flutter/services.dart';
import 'package:geolocator/geolocator.dart';

import 'geo.dart';

enum LocationPermissionState { notDetermined, denied, deniedForever, granted }

final class LocationAccess {
  const LocationAccess({
    required this.permission,
    this.precise = true,
    this.serviceEnabled = true,
  });

  static const LocationAccess unknown = LocationAccess(
    permission: LocationPermissionState.notDetermined,
  );

  final LocationPermissionState permission;

  final bool precise;

  final bool serviceEnabled;

  bool get granted => permission == LocationPermissionState.granted;

  bool get canTrack => granted && serviceEnabled;

  bool get approximate => granted && !precise;

  @override
  bool operator ==(Object other) =>
      other is LocationAccess &&
      other.permission == permission &&
      other.precise == precise &&
      other.serviceEnabled == serviceEnabled;

  @override
  int get hashCode => Object.hash(permission, precise, serviceEnabled);
}

final class GeoFix {
  const GeoFix({required this.point, required this.accuracyM});

  final GeoPoint point;

  final double accuracyM;

  @override
  bool operator ==(Object other) =>
      other is GeoFix && other.point == point && other.accuracyM == accuracyM;

  @override
  int get hashCode => Object.hash(point, accuracyM);
}

abstract interface class LocationGateway {
  Future<LocationAccess> check();

  Future<LocationAccess> request();

  Stream<GeoFix> positions();

  Future<bool> openSettings();
}

final class GeolocatorLocationGateway implements LocationGateway {
  const GeolocatorLocationGateway();

  static const int distanceFilterM = 20;

  @override
  Future<LocationAccess> check() async =>
      _access(await _guard(Geolocator.checkPermission));

  @override
  Future<LocationAccess> request() async =>
      _access(await _guard(Geolocator.requestPermission));

  @override
  Stream<GeoFix> positions() =>
      Geolocator.getPositionStream(
        locationSettings: const LocationSettings(
          accuracy: LocationAccuracy.high,
          distanceFilter: distanceFilterM,
        ),
      ).map(
        (position) => GeoFix(
          point: (lat: position.latitude, lng: position.longitude),
          accuracyM: position.accuracy,
        ),
      );

  @override
  Future<bool> openSettings() async {
    try {
      return await Geolocator.openAppSettings();
    } on PlatformException {
      return false;
    }
  }

  static Future<LocationPermission> _guard(
    Future<LocationPermission> Function() call,
  ) async {
    try {
      return await call();
    } on PlatformException {
      return LocationPermission.unableToDetermine;
    } on PermissionRequestInProgressException {
      return LocationPermission.unableToDetermine;
    }
  }

  static Future<LocationAccess> _access(LocationPermission permission) async {
    final state = switch (permission) {
      LocationPermission.always ||
      LocationPermission.whileInUse => LocationPermissionState.granted,
      LocationPermission.deniedForever => LocationPermissionState.deniedForever,
      LocationPermission.denied => LocationPermissionState.denied,
      LocationPermission.unableToDetermine =>
        LocationPermissionState.notDetermined,
    };
    if (state != LocationPermissionState.granted) {
      return LocationAccess(permission: state);
    }
    final (precise, serviceEnabled) = await (
      _isPrecise(),
      _isServiceEnabled(),
    ).wait;
    return LocationAccess(
      permission: state,
      precise: precise,
      serviceEnabled: serviceEnabled,
    );
  }

  static Future<bool> _isPrecise() async {
    try {
      return await Geolocator.getLocationAccuracy() !=
          LocationAccuracyStatus.reduced;
    } on Exception {
      return true;
    }
  }

  static Future<bool> _isServiceEnabled() async {
    try {
      return await Geolocator.isLocationServiceEnabled();
    } on Exception {
      return true;
    }
  }
}

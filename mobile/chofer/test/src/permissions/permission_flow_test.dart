import 'dart:async';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/permissions/manufacturer_guide.dart';
import 'package:mibus_chofer/src/permissions/permission_flow.dart';
import 'package:mibus_chofer/src/permissions/permission_gateway.dart';

import 'fakes.dart';

void main() {
  late FakePermissionGateway gateway;
  late PermissionFlow flow;

  setUp(() {
    gateway = FakePermissionGateway();
    flow = PermissionFlow(gateway);
  });

  group('PermissionFlow.check', () {
    test('asks the platform for everything at once', () async {
      final gated = _GatedGateway();
      final checking = PermissionFlow(gated).check();
      await pumpEventQueue();

      expect(gated.asked, {
        'locationAccess',
        'isPreciseLocation',
        'isLocationServiceEnabled',
        'notificationsGranted',
        'isIgnoringBatteryOptimizations',
      });

      gated.answerAll(LocationAccess.whileInUse);
      final summary = await checking;

      expect(summary.location, LocationAccess.whileInUse);
      expect(summary.preciseLocation, isTrue);
      expect(summary.canTrack, isTrue);
    });

    test('ignores the precise answer when location is denied', () async {
      final gated = _GatedGateway();
      final checking = PermissionFlow(gated).check();
      await pumpEventQueue();

      gated.answerAll(LocationAccess.denied);
      final summary = await checking;

      expect(summary.preciseLocation, isFalse);
      expect(summary.hasRequiredPermissions, isFalse);
    });

    test('a failing check still fails the whole summary', () async {
      gateway.serviceError = Exception('plataforma');

      await expectLater(flow.check(), throwsException);
    });
  });

  group('PermissionFlow without background location', () {
    test('has no step for background location', () {
      expect(
        PermissionStep.values.map((step) => step.name),
        isNot(contains(matches(RegExp('background', caseSensitive: false)))),
      );
    });

    test('while in use is enough to track', () async {
      gateway.access = LocationAccess.whileInUse;

      final summary = await flow.check();

      expect(summary.hasRequiredPermissions, isTrue);
      expect(summary.canTrack, isTrue);
      expect(summary.blockingReason, isNull);
      expect(flow.nextStep(summary, onboardingCompleted: true), isNull);
    });

    test(
      'never asks again for location once it is granted while in use',
      () async {
        gateway
          ..access = LocationAccess.whileInUse
          ..notifications = false
          ..ignoringBattery = false;
        final summary = await flow.check();
        final handled = <PermissionStep>{};
        final steps = <PermissionStep>[];

        for (
          var step = flow.nextStep(summary, onboardingCompleted: false);
          step != null;
          step = flow.nextStep(
            summary,
            onboardingCompleted: false,
            handled: handled,
          )
        ) {
          steps.add(step);
          handled.add(step);
          await flow.perform(step);
        }

        expect(steps, [
          PermissionStep.notifications,
          PermissionStep.batteryOptimization,
          PermissionStep.manufacturerSettings,
          PermissionStep.forceStopWarning,
        ]);
        expect(gateway.calls, isNot(contains('requestLocation')));
      },
    );

    test('the Android manifest does not declare background location', () {
      final manifest = File('android/app/src/main/AndroidManifest.xml')
          .readAsStringSync();

      expect(manifest, contains('ACCESS_FINE_LOCATION'));
      expect(manifest, isNot(contains('ACCESS_BACKGROUND_LOCATION')));
    });
  });

  group('PermissionFlow location', () {
    test('asks for location first when it was not granted', () async {
      gateway
        ..access = LocationAccess.denied
        ..notifications = false;

      final summary = await flow.check();

      expect(summary.hasRequiredPermissions, isFalse);
      expect(
        flow.nextStep(summary, onboardingCompleted: false),
        PermissionStep.location,
      );
      expect(
        summary.blockingReason,
        'MiBus necesita permiso de ubicación para iniciar.',
      );
    });

    test('asks for location even after the onboarding', () async {
      gateway.access = LocationAccess.denied;

      final summary = await flow.check();

      expect(
        flow.nextStep(summary, onboardingCompleted: true),
        PermissionStep.location,
      );
    });

    test('requests the permission when it can still be asked', () async {
      gateway
        ..access = LocationAccess.denied
        ..onRequestLocation = (() => LocationAccess.whileInUse);

      final summary = await flow.perform(PermissionStep.location);

      expect(gateway.calls, ['requestLocation']);
      expect(summary.location, LocationAccess.whileInUse);
      expect(summary.hasRequiredPermissions, isTrue);
    });

    test('opens the app settings when it was denied forever', () async {
      gateway.access = LocationAccess.deniedForever;

      final summary = await flow.perform(PermissionStep.location);

      expect(gateway.calls, ['openAppSettings']);
      expect(
        summary.blockingReason,
        'La ubicación está denegada. Actívala en los ajustes de la app.',
      );
    });

    test('does not ask about precision before location is granted', () async {
      gateway
        ..access = LocationAccess.denied
        ..precise = true;

      final summary = await flow.check();

      expect(summary.preciseLocation, isFalse);
    });
  });

  group('PermissionFlow approximate location', () {
    test(
      'detects the approximate location and asks for the precise one',
      () async {
        gateway
          ..access = LocationAccess.whileInUse
          ..precise = false;

        final summary = await flow.check();

        expect(summary.location.allowsTracking, isTrue);
        expect(summary.preciseLocation, isFalse);
        expect(summary.hasRequiredPermissions, isFalse);
        expect(summary.canTrack, isFalse);
        expect(
          flow.nextStep(summary, onboardingCompleted: true),
          PermissionStep.preciseLocation,
        );
        expect(summary.blockingReason, contains('ubicación precisa'));
      },
    );

    test('approximate location blocks before the onboarding steps', () async {
      gateway
        ..precise = false
        ..notifications = false;

      final summary = await flow.check();

      expect(
        flow.nextStep(summary, onboardingCompleted: false),
        PermissionStep.preciseLocation,
      );
    });

    test('asking again is enough when the user picks precise', () async {
      gateway
        ..precise = false
        ..onRequestLocation = () {
          gateway.precise = true;
          return LocationAccess.whileInUse;
        };

      final summary = await flow.perform(PermissionStep.preciseLocation);

      expect(gateway.calls, ['requestLocation']);
      expect(summary.preciseLocation, isTrue);
    });

    test('opens the app settings when it is still approximate', () async {
      gateway.precise = false;

      final summary = await flow.perform(PermissionStep.preciseLocation);

      expect(gateway.calls, ['requestLocation', 'openAppSettings']);
      expect(summary.preciseLocation, isFalse);
    });

    test('treats an error reading the precision as unknown and does not '
        'block', () async {
      gateway.preciseError = Exception('sin plugin');

      final summary = await flow.check();

      expect(summary.preciseLocation, isNull);
      expect(summary.hasRequiredPermissions, isTrue);
      expect(summary.blockingReason, isNull);
      expect(flow.nextStep(summary, onboardingCompleted: true), isNull);
    });
  });

  group('PermissionFlow onboarding', () {
    test('goes through the optional steps in order', () async {
      gateway
        ..notifications = false
        ..ignoringBattery = false;
      final summary = await flow.check();

      final order = <PermissionStep?>[];
      final handled = <PermissionStep>{};
      for (var i = 0; i < 5; i++) {
        final step = flow.nextStep(
          summary,
          onboardingCompleted: false,
          handled: handled,
        );
        order.add(step);
        if (step != null) handled.add(step);
      }

      expect(order, [
        PermissionStep.notifications,
        PermissionStep.batteryOptimization,
        PermissionStep.manufacturerSettings,
        PermissionStep.forceStopWarning,
        null,
      ]);
    });

    test('skips what is already granted', () async {
      final summary = await flow.check();

      expect(
        flow.nextStep(summary, onboardingCompleted: false),
        PermissionStep.manufacturerSettings,
      );
    });

    test('shows no optional step after the onboarding', () async {
      gateway
        ..notifications = false
        ..ignoringBattery = false;

      final summary = await flow.check();

      expect(flow.nextStep(summary, onboardingCompleted: true), isNull);
    });

    test('only location steps are required', () {
      expect(
        [
          for (final step in PermissionStep.values)
            if (step.required) step,
        ],
        [PermissionStep.location, PermissionStep.preciseLocation],
      );
    });

    test('each optional step calls its own permission', () async {
      await flow.perform(PermissionStep.notifications);
      await flow.perform(PermissionStep.batteryOptimization);
      await flow.perform(PermissionStep.manufacturerSettings);
      await flow.perform(PermissionStep.forceStopWarning);

      expect(gateway.calls, [
        'requestNotifications',
        'requestIgnoreBatteryOptimizations',
        'openAppSettings',
      ]);
    });

    test('a GPS turned off blocks tracking but not the permissions', () async {
      gateway.serviceEnabled = false;

      final summary = await flow.check();

      expect(summary.hasRequiredPermissions, isTrue);
      expect(summary.canTrack, isFalse);
      expect(
        summary.blockingReason,
        'El GPS del celular está apagado. Enciéndelo para iniciar.',
      );
    });
  });

  group('ManufacturerGuide', () {
    for (final (manufacturer, family) in [
      ('Xiaomi', ManufacturerFamily.xiaomi),
      ('Redmi', ManufacturerFamily.xiaomi),
      ('POCO', ManufacturerFamily.xiaomi),
      ('samsung', ManufacturerFamily.samsung),
      ('TECNO MOBILE LIMITED', ManufacturerFamily.transsion),
      ('INFINIX MOBILITY LIMITED', ManufacturerFamily.transsion),
      ('itel', ManufacturerFamily.transsion),
      ('motorola', ManufacturerFamily.motorola),
      ('HUAWEI', ManufacturerFamily.huawei),
      ('HONOR', ManufacturerFamily.huawei),
      ('Google', ManufacturerFamily.other),
      ('  ', ManufacturerFamily.other),
      (null, ManufacturerFamily.other),
    ]) {
      test('recognizes "$manufacturer"', () {
        expect(ManufacturerFamily.fromManufacturer(manufacturer), family);
      });
    }

    test('Xiaomi: autostart and no restrictions', () {
      final guide = ManufacturerGuide.forManufacturer('Xiaomi');

      expect(guide.title, 'Ajustes de tu celular Xiaomi');
      expect(guide.steps.join(' '), contains('«Inicio automático»'));
      expect(guide.steps.join(' '), contains('«Sin restricciones»'));
    });

    test('Samsung: apps never sleeping', () {
      final guide = ManufacturerGuide.forManufacturer('samsung');

      expect(guide.title, 'Ajustes de tu celular Samsung');
      expect(guide.steps.join(' '), contains('«Apps nunca en suspensión»'));
    });

    test('Tecno, Infinix and itel: Phone Master and lock in recents', () {
      final guide = ManufacturerGuide.forManufacturer('TECNO');

      expect(guide.title, 'Ajustes de tu celular Tecno, Infinix o itel');
      expect(guide.steps.join(' '), contains('«Phone Master»'));
      expect(guide.steps.join(' '), contains('candado'));
    });

    test('Huawei and Honor: app launch', () {
      final guide = ManufacturerGuide.forManufacturer('HONOR');

      expect(guide.steps.join(' '), contains('«Inicio de apps»'));
    });

    test('Motorola has its own guide', () {
      final guide = ManufacturerGuide.forManufacturer('motorola');

      expect(guide.title, 'Ajustes de tu celular Motorola');
      expect(guide.steps, isNotEmpty);
    });

    test('other brands get the generic guide', () {
      final guide = ManufacturerGuide.forManufacturer('Google');

      expect(guide.brand, isNull);
      expect(guide.title, 'Ajustes de batería del celular');
      expect(guide.steps.join(' '), contains('«No optimizar»'));
    });

    test('every family has at least two steps', () {
      for (final family in ManufacturerFamily.values) {
        final guide = ManufacturerGuide.forManufacturer(
          family == ManufacturerFamily.other ? null : family.name,
        );
        expect(guide.steps.length, greaterThanOrEqualTo(2), reason: '$family');
      }
    });
  });
}

final class _GatedGateway implements PermissionGateway {
  final Set<String> asked = {};
  final Completer<LocationAccess> _location = Completer();
  final Map<String, Completer<bool>> _flags = {};

  Future<bool> _flag(String name) {
    asked.add(name);
    return (_flags[name] = Completer()).future;
  }

  void answerAll(LocationAccess access) {
    _location.complete(access);
    for (final completer in _flags.values) {
      completer.complete(true);
    }
  }

  @override
  Future<LocationAccess> locationAccess() {
    asked.add('locationAccess');
    return _location.future;
  }

  @override
  Future<bool> isPreciseLocation() => _flag('isPreciseLocation');

  @override
  Future<bool> isLocationServiceEnabled() => _flag('isLocationServiceEnabled');

  @override
  Future<bool> notificationsGranted() => _flag('notificationsGranted');

  @override
  Future<bool> isIgnoringBatteryOptimizations() =>
      _flag('isIgnoringBatteryOptimizations');

  @override
  Future<LocationAccess> requestLocation() => throw UnimplementedError();

  @override
  Future<bool> requestNotifications() => throw UnimplementedError();

  @override
  Future<bool> requestIgnoreBatteryOptimizations() =>
      throw UnimplementedError();

  @override
  Future<void> openAppSettings() => throw UnimplementedError();
}

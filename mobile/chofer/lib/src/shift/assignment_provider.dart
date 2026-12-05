import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart';

import '../app/providers.dart';
import '../auth/api_client.dart';
import '../auth/token_refresher.dart';

Duration? retryUnlessSessionEnded(int retryCount, Object error) {
  if (error is SessionEndedException || retryCount >= 10) return null;
  final millis = 200 * (1 << retryCount);
  return Duration(milliseconds: millis > 6400 ? 6400 : millis);
}

final assignmentProvider = FutureProvider.autoDispose<DriverAssignmentResponse>(
  (ref) => guardApi(
    () => ref.watch(miBusApiProvider).driverShifts.getDriverAssignment(),
  ),
  retry: retryUnlessSessionEnded,
);

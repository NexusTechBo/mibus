import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import '../auth/api_client.dart';
import '../auth/token_refresher.dart';
import 'position_sender.dart';

ShiftVerifier shiftVerifierFor(DriverShiftsClient client) => () async {
  try {
    final assignment = await guardApi(client.getDriverAssignment);
    return assignment.activeShift == null
        ? ShiftCheck.closed
        : ShiftCheck.active;
  } on SessionEndedException {
    return ShiftCheck.unknown;
  } on ApiProblem {
    return ShiftCheck.unknown;
  }
};

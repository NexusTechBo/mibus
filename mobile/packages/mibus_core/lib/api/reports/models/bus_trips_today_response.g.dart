// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'bus_trips_today_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

BusTripsTodayResponse _$BusTripsTodayResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'busId',
      'completedTrips',
      'incompleteTrips',
      'pendingTrips',
    ],
    disallowNullValues: const [
      'busId',
      'completedTrips',
      'incompleteTrips',
      'pendingTrips',
    ],
  );
  return BusTripsTodayResponse(
    busId: json['busId'] as String,
    completedTrips: BusTripsTodayResponse._read_completedTrips(
      json['completedTrips'],
    ),
    incompleteTrips: BusTripsTodayResponse._read_incompleteTrips(
      json['incompleteTrips'],
    ),
    pendingTrips: BusTripsTodayResponse._read_pendingTrips(
      json['pendingTrips'],
    ),
    additionalProperties:
        BusTripsTodayResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : BusTripsTodayResponse._readExtras(
            BusTripsTodayResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$BusTripsTodayResponseToJson(
  BusTripsTodayResponse instance,
) => <String, dynamic>{
  'busId': instance.busId,
  'completedTrips': ?BusTripsTodayResponse._write_completedTrips(
    instance.completedTrips,
  ),
  'incompleteTrips': ?BusTripsTodayResponse._write_incompleteTrips(
    instance.incompleteTrips,
  ),
  'pendingTrips': ?BusTripsTodayResponse._write_pendingTrips(
    instance.pendingTrips,
  ),
};

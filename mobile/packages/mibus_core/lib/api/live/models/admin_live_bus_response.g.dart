// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'admin_live_bus_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

AdminLiveBusResponse _$AdminLiveBusResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'busId',
      'lineId',
      'direction',
      'lat',
      'lng',
      'speedKmh',
      'heading',
      'recordedAt',
      'internalNumber',
      'plate',
      'progressM',
      'routeLengthM',
      'avgSpeedKmh',
      'occupancy',
      'offRouteM',
      'occupancyReportedAt',
      'receivedAt',
      'shiftId',
      'tripSequence',
      'lineCode',
      'driver',
    ],
    disallowNullValues: const [
      'busId',
      'lineId',
      'direction',
      'lat',
      'lng',
      'recordedAt',
      'shiftId',
      'tripSequence',
      'lineCode',
      'driver',
    ],
  );
  return AdminLiveBusResponse(
    busId: json['busId'] as String,
    lineId: json['lineId'] as String,
    direction: AdminLiveBusResponse._read_direction(json['direction']),
    lat: json['lat'] as num,
    lng: json['lng'] as num,
    speedKmh: json['speedKmh'] as num?,
    heading: json['heading'] as num?,
    recordedAt: AdminLiveBusResponse._read_recordedAt(json['recordedAt']),
    internalNumber: json['internalNumber'] as String?,
    plate: json['plate'] as String?,
    progressM: AdminLiveBusResponse._read_progressM(json['progressM']),
    routeLengthM: AdminLiveBusResponse._read_routeLengthM(json['routeLengthM']),
    avgSpeedKmh: json['avgSpeedKmh'] as num?,
    occupancy: AdminLiveBusResponse._read_occupancy(json['occupancy']),
    offRouteM: json['offRouteM'] as num?,
    occupancyReportedAt: AdminLiveBusResponse._read_occupancyReportedAt(
      json['occupancyReportedAt'],
    ),
    receivedAt: AdminLiveBusResponse._read_receivedAt(json['receivedAt']),
    shiftId: json['shiftId'] as String,
    tripSequence: AdminLiveBusResponse._read_tripSequence(json['tripSequence']),
    lineCode: json['lineCode'] as String,
    driver: ShiftDriverResponse.fromJson(
      json['driver'] as Map<String, dynamic>,
    ),
    additionalProperties:
        AdminLiveBusResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : AdminLiveBusResponse._readExtras(
            AdminLiveBusResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$AdminLiveBusResponseToJson(
  AdminLiveBusResponse instance,
) => <String, dynamic>{
  'busId': instance.busId,
  'lineId': instance.lineId,
  'direction': ?AdminLiveBusResponse._write_direction(instance.direction),
  'lat': instance.lat,
  'lng': instance.lng,
  'speedKmh': instance.speedKmh,
  'heading': instance.heading,
  'recordedAt': ?AdminLiveBusResponse._write_recordedAt(instance.recordedAt),
  'internalNumber': instance.internalNumber,
  'plate': instance.plate,
  'progressM': AdminLiveBusResponse._write_progressM(instance.progressM),
  'routeLengthM': AdminLiveBusResponse._write_routeLengthM(
    instance.routeLengthM,
  ),
  'avgSpeedKmh': instance.avgSpeedKmh,
  'occupancy': AdminLiveBusResponse._write_occupancy(instance.occupancy),
  'offRouteM': instance.offRouteM,
  'occupancyReportedAt': AdminLiveBusResponse._write_occupancyReportedAt(
    instance.occupancyReportedAt,
  ),
  'receivedAt': AdminLiveBusResponse._write_receivedAt(instance.receivedAt),
  'shiftId': instance.shiftId,
  'tripSequence': ?AdminLiveBusResponse._write_tripSequence(
    instance.tripSequence,
  ),
  'lineCode': instance.lineCode,
  'driver': instance.driver.toJson(),
};

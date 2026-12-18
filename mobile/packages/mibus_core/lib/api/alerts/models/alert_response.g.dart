// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'alert_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

AlertResponse _$AlertResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'type',
      'status',
      'lineId',
      'lineCode',
      'busId',
      'internalNumber',
      'plate',
      'shiftId',
      'tripId',
      'direction',
      'driver',
      'startedAt',
      'openedAt',
      'closedAt',
      'closeReason',
      'peakOffRouteM',
      'landmarkName',
      'lat',
      'lng',
      'acknowledgedAt',
      'acknowledgedByName',
      'note',
    ],
    disallowNullValues: const [
      'id',
      'type',
      'status',
      'lineId',
      'lineCode',
      'busId',
      'internalNumber',
      'plate',
      'shiftId',
      'driver',
      'startedAt',
      'openedAt',
    ],
  );
  return AlertResponse(
    id: json['id'] as String,
    type: AlertResponse._read_type(json['type']),
    status: AlertResponse._read_status(json['status']),
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    busId: json['busId'] as String,
    internalNumber: json['internalNumber'] as String,
    plate: json['plate'] as String,
    shiftId: json['shiftId'] as String,
    tripId: json['tripId'] as String?,
    direction: AlertResponse._read_direction(json['direction']),
    driver: ShiftDriverResponse.fromJson(
      json['driver'] as Map<String, dynamic>,
    ),
    startedAt: AlertResponse._read_startedAt(json['startedAt']),
    openedAt: AlertResponse._read_openedAt(json['openedAt']),
    closedAt: AlertResponse._read_closedAt(json['closedAt']),
    closeReason: AlertResponse._read_closeReason(json['closeReason']),
    peakOffRouteM: AlertResponse._read_peakOffRouteM(json['peakOffRouteM']),
    landmarkName: json['landmarkName'] as String?,
    lat: json['lat'] as num?,
    lng: json['lng'] as num?,
    acknowledgedAt: AlertResponse._read_acknowledgedAt(json['acknowledgedAt']),
    acknowledgedByName: json['acknowledgedByName'] as String?,
    note: json['note'] as String?,
    additionalProperties:
        AlertResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : AlertResponse._readExtras(
            AlertResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$AlertResponseToJson(
  AlertResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'type': ?AlertResponse._write_type(instance.type),
  'status': ?AlertResponse._write_status(instance.status),
  'lineId': instance.lineId,
  'lineCode': instance.lineCode,
  'busId': instance.busId,
  'internalNumber': instance.internalNumber,
  'plate': instance.plate,
  'shiftId': instance.shiftId,
  'tripId': instance.tripId,
  'direction': AlertResponse._write_direction(instance.direction),
  'driver': instance.driver.toJson(),
  'startedAt': ?AlertResponse._write_startedAt(instance.startedAt),
  'openedAt': ?AlertResponse._write_openedAt(instance.openedAt),
  'closedAt': AlertResponse._write_closedAt(instance.closedAt),
  'closeReason': AlertResponse._write_closeReason(instance.closeReason),
  'peakOffRouteM': AlertResponse._write_peakOffRouteM(instance.peakOffRouteM),
  'landmarkName': instance.landmarkName,
  'lat': instance.lat,
  'lng': instance.lng,
  'acknowledgedAt': AlertResponse._write_acknowledgedAt(
    instance.acknowledgedAt,
  ),
  'acknowledgedByName': instance.acknowledgedByName,
  'note': instance.note,
};

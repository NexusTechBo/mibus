// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_live_bus_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicLiveBusResponse _$PublicLiveBusResponseFromJson(
  Map<String, dynamic> json,
) {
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
      'routeId',
    ],
    disallowNullValues: const [
      'busId',
      'lineId',
      'direction',
      'lat',
      'lng',
      'recordedAt',
    ],
  );
  return PublicLiveBusResponse(
    busId: json['busId'] as String,
    lineId: json['lineId'] as String,
    direction: PublicLiveBusResponse._read_direction(json['direction']),
    lat: json['lat'] as num,
    lng: json['lng'] as num,
    speedKmh: json['speedKmh'] as num?,
    heading: json['heading'] as num?,
    recordedAt: PublicLiveBusResponse._read_recordedAt(json['recordedAt']),
    internalNumber: json['internalNumber'] as String?,
    plate: json['plate'] as String?,
    progressM: PublicLiveBusResponse._read_progressM(json['progressM']),
    routeLengthM: PublicLiveBusResponse._read_routeLengthM(
      json['routeLengthM'],
    ),
    avgSpeedKmh: json['avgSpeedKmh'] as num?,
    occupancy: PublicLiveBusResponse._read_occupancy(json['occupancy']),
    routeId: json['routeId'] as String?,
    additionalProperties:
        PublicLiveBusResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicLiveBusResponse._readExtras(
            PublicLiveBusResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicLiveBusResponseToJson(
  PublicLiveBusResponse instance,
) => <String, dynamic>{
  'busId': instance.busId,
  'lineId': instance.lineId,
  'direction': ?PublicLiveBusResponse._write_direction(instance.direction),
  'lat': instance.lat,
  'lng': instance.lng,
  'speedKmh': instance.speedKmh,
  'heading': instance.heading,
  'recordedAt': ?PublicLiveBusResponse._write_recordedAt(instance.recordedAt),
  'internalNumber': instance.internalNumber,
  'plate': instance.plate,
  'progressM': PublicLiveBusResponse._write_progressM(instance.progressM),
  'routeLengthM': PublicLiveBusResponse._write_routeLengthM(
    instance.routeLengthM,
  ),
  'avgSpeedKmh': instance.avgSpeedKmh,
  'occupancy': PublicLiveBusResponse._write_occupancy(instance.occupancy),
  'routeId': instance.routeId,
};

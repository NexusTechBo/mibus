// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'next_bus_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

NextBusResponse _$NextBusResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'busId',
      'internalNumber',
      'etaSeconds',
      'distanceM',
      'occupancy',
      'lat',
      'lng',
      'recordedAt',
    ],
    disallowNullValues: const [
      'busId',
      'internalNumber',
      'etaSeconds',
      'distanceM',
      'lat',
      'lng',
      'recordedAt',
    ],
  );
  return NextBusResponse(
    busId: json['busId'] as String,
    internalNumber: json['internalNumber'] as String,
    etaSeconds: NextBusResponse._read_etaSeconds(json['etaSeconds']),
    distanceM: NextBusResponse._read_distanceM(json['distanceM']),
    occupancy: NextBusResponse._read_occupancy(json['occupancy']),
    lat: json['lat'] as num,
    lng: json['lng'] as num,
    recordedAt: NextBusResponse._read_recordedAt(json['recordedAt']),
    additionalProperties:
        NextBusResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : NextBusResponse._readExtras(
            NextBusResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$NextBusResponseToJson(NextBusResponse instance) =>
    <String, dynamic>{
      'busId': instance.busId,
      'internalNumber': instance.internalNumber,
      'etaSeconds': ?NextBusResponse._write_etaSeconds(instance.etaSeconds),
      'distanceM': ?NextBusResponse._write_distanceM(instance.distanceM),
      'occupancy': NextBusResponse._write_occupancy(instance.occupancy),
      'lat': instance.lat,
      'lng': instance.lng,
      'recordedAt': ?NextBusResponse._write_recordedAt(instance.recordedAt),
    };

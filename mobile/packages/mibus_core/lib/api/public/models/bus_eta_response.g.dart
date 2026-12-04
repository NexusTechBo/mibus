// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'bus_eta_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

BusEtaResponse _$BusEtaResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'busId',
      'internalNumber',
      'plate',
      'routeId',
      'progressM',
      'distanceM',
      'etaSeconds',
      'speedKmhUsed',
      'occupancy',
      'recordedAt',
    ],
    disallowNullValues: const [
      'busId',
      'internalNumber',
      'plate',
      'routeId',
      'progressM',
      'distanceM',
      'etaSeconds',
      'speedKmhUsed',
      'recordedAt',
    ],
  );
  return BusEtaResponse(
    busId: json['busId'] as String,
    internalNumber: json['internalNumber'] as String,
    plate: json['plate'] as String,
    routeId: json['routeId'] as String,
    progressM: BusEtaResponse._read_progressM(json['progressM']),
    distanceM: BusEtaResponse._read_distanceM(json['distanceM']),
    etaSeconds: BusEtaResponse._read_etaSeconds(json['etaSeconds']),
    speedKmhUsed: json['speedKmhUsed'] as num,
    occupancy: BusEtaResponse._read_occupancy(json['occupancy']),
    recordedAt: BusEtaResponse._read_recordedAt(json['recordedAt']),
    additionalProperties:
        BusEtaResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : BusEtaResponse._readExtras(
            BusEtaResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$BusEtaResponseToJson(BusEtaResponse instance) =>
    <String, dynamic>{
      'busId': instance.busId,
      'internalNumber': instance.internalNumber,
      'plate': instance.plate,
      'routeId': instance.routeId,
      'progressM': ?BusEtaResponse._write_progressM(instance.progressM),
      'distanceM': ?BusEtaResponse._write_distanceM(instance.distanceM),
      'etaSeconds': ?BusEtaResponse._write_etaSeconds(instance.etaSeconds),
      'speedKmhUsed': instance.speedKmhUsed,
      'occupancy': BusEtaResponse._write_occupancy(instance.occupancy),
      'recordedAt': ?BusEtaResponse._write_recordedAt(instance.recordedAt),
    };

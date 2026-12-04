// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'line_eta_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

LineEtaResponse _$LineEtaResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'lineId',
      'direction',
      'routeId',
      'routeLengthM',
      'passengerProgressM',
      'distanceToRouteM',
      'farFromRoute',
      'computedAt',
      'buses',
    ],
    disallowNullValues: const [
      'lineId',
      'direction',
      'farFromRoute',
      'computedAt',
      'buses',
    ],
  );
  return LineEtaResponse(
    lineId: json['lineId'] as String,
    direction: LineEtaResponse._read_direction(json['direction']),
    routeId: json['routeId'] as String?,
    routeLengthM: LineEtaResponse._read_routeLengthM(json['routeLengthM']),
    passengerProgressM: LineEtaResponse._read_passengerProgressM(
      json['passengerProgressM'],
    ),
    distanceToRouteM: LineEtaResponse._read_distanceToRouteM(
      json['distanceToRouteM'],
    ),
    farFromRoute: json['farFromRoute'] as bool,
    computedAt: LineEtaResponse._read_computedAt(json['computedAt']),
    buses: (json['buses'] as List<dynamic>)
        .map((e) => BusEtaResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    additionalProperties:
        LineEtaResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : LineEtaResponse._readExtras(
            LineEtaResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$LineEtaResponseToJson(
  LineEtaResponse instance,
) => <String, dynamic>{
  'lineId': instance.lineId,
  'direction': ?LineEtaResponse._write_direction(instance.direction),
  'routeId': instance.routeId,
  'routeLengthM': LineEtaResponse._write_routeLengthM(instance.routeLengthM),
  'passengerProgressM': LineEtaResponse._write_passengerProgressM(
    instance.passengerProgressM,
  ),
  'distanceToRouteM': LineEtaResponse._write_distanceToRouteM(
    instance.distanceToRouteM,
  ),
  'farFromRoute': instance.farFromRoute,
  'computedAt': ?LineEtaResponse._write_computedAt(instance.computedAt),
  'buses': instance.buses.map((e) => e.toJson()).toList(),
};

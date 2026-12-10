// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_arrival_direction_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicArrivalDirectionResponse _$PublicArrivalDirectionResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'direction',
      'toName',
      'distanceToRouteM',
      'busesInService',
      'nextBus',
    ],
    disallowNullValues: const ['direction', 'distanceToRouteM'],
  );
  return PublicArrivalDirectionResponse(
    direction: PublicArrivalDirectionResponse._read_direction(
      json['direction'],
    ),
    toName: json['toName'] as String?,
    distanceToRouteM: PublicArrivalDirectionResponse._read_distanceToRouteM(
      json['distanceToRouteM'],
    ),
    busesInService: PublicArrivalDirectionResponse._read_busesInService(
      json['busesInService'],
    ),
    nextBus: json['nextBus'] == null
        ? null
        : NextBusResponse.fromJson(json['nextBus'] as Map<String, dynamic>),
    additionalProperties:
        PublicArrivalDirectionResponse._extras(json, 'additionalProperties') ==
            null
        ? const {}
        : PublicArrivalDirectionResponse._readExtras(
            PublicArrivalDirectionResponse._extras(
              json,
              'additionalProperties',
            ),
          ),
  );
}

Map<String, dynamic> _$PublicArrivalDirectionResponseToJson(
  PublicArrivalDirectionResponse instance,
) => <String, dynamic>{
  'direction': ?PublicArrivalDirectionResponse._write_direction(
    instance.direction,
  ),
  'toName': instance.toName,
  'distanceToRouteM': ?PublicArrivalDirectionResponse._write_distanceToRouteM(
    instance.distanceToRouteM,
  ),
  'busesInService': PublicArrivalDirectionResponse._write_busesInService(
    instance.busesInService,
  ),
  'nextBus': instance.nextBus?.toJson(),
};

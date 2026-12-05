// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'route_end_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

RouteEndResponse _$RouteEndResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['direction', 'fromName', 'toName'],
    disallowNullValues: const ['direction'],
  );
  return RouteEndResponse(
    direction: RouteEndResponse._read_direction(json['direction']),
    fromName: json['fromName'] as String?,
    toName: json['toName'] as String?,
    additionalProperties:
        RouteEndResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : RouteEndResponse._readExtras(
            RouteEndResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$RouteEndResponseToJson(RouteEndResponse instance) =>
    <String, dynamic>{
      'direction': ?RouteEndResponse._write_direction(instance.direction),
      'fromName': instance.fromName,
      'toName': instance.toName,
    };

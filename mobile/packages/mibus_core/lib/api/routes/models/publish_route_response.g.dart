// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'publish_route_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublishRouteResponse _$PublishRouteResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['route', 'warnings'],
    disallowNullValues: const ['route', 'warnings'],
  );
  return PublishRouteResponse(
    route: RouteResponse.fromJson(json['route'] as Map<String, dynamic>),
    warnings: (json['warnings'] as List<dynamic>)
        .map((e) => RouteWarning.fromJson(e as Map<String, dynamic>))
        .toList(),
    additionalProperties:
        PublishRouteResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublishRouteResponse._readExtras(
            PublishRouteResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublishRouteResponseToJson(
  PublishRouteResponse instance,
) => <String, dynamic>{
  'route': instance.route.toJson(),
  'warnings': instance.warnings.map((e) => e.toJson()).toList(),
};

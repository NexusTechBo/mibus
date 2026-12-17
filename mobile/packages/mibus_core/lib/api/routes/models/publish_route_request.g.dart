// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'publish_route_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublishRouteRequest _$PublishRouteRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['rowVersion'],
    disallowNullValues: const ['rowVersion'],
  );
  return PublishRouteRequest(
    rowVersion: PublishRouteRequest._read_rowVersion(json['rowVersion']),
    additionalProperties:
        PublishRouteRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : PublishRouteRequest._readExtras(
            PublishRouteRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublishRouteRequestToJson(
  PublishRouteRequest instance,
) => <String, dynamic>{
  'rowVersion': ?PublishRouteRequest._write_rowVersion(instance.rowVersion),
};

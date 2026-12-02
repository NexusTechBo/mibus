// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'route_warning.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

RouteWarning _$RouteWarningFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['code', 'message'],
    disallowNullValues: const ['code', 'message'],
  );
  return RouteWarning(
    code: json['code'] as String,
    message: json['message'] as String,
    additionalProperties:
        RouteWarning._extras(json, 'additionalProperties') == null
        ? const {}
        : RouteWarning._readExtras(
            RouteWarning._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$RouteWarningToJson(RouteWarning instance) =>
    <String, dynamic>{'code': instance.code, 'message': instance.message};

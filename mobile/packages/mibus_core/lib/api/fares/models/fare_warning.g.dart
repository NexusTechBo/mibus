// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'fare_warning.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

FareWarning _$FareWarningFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['code', 'message'],
    disallowNullValues: const ['code', 'message'],
  );
  return FareWarning(
    code: json['code'] as String,
    message: json['message'] as String,
    additionalProperties:
        FareWarning._extras(json, 'additionalProperties') == null
        ? const {}
        : FareWarning._readExtras(
            FareWarning._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$FareWarningToJson(FareWarning instance) =>
    <String, dynamic>{'code': instance.code, 'message': instance.message};

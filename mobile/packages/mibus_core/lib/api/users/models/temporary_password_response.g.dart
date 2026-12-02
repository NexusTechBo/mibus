// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'temporary_password_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TemporaryPasswordResponse _$TemporaryPasswordResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['temporaryPassword'],
    disallowNullValues: const ['temporaryPassword'],
  );
  return TemporaryPasswordResponse(
    temporaryPassword: json['temporaryPassword'] as String,
    additionalProperties:
        TemporaryPasswordResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : TemporaryPasswordResponse._readExtras(
            TemporaryPasswordResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$TemporaryPasswordResponseToJson(
  TemporaryPasswordResponse instance,
) => <String, dynamic>{'temporaryPassword': instance.temporaryPassword};

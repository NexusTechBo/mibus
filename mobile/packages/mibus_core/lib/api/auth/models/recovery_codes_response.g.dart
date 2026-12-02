// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'recovery_codes_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

RecoveryCodesResponse _$RecoveryCodesResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['recoveryCodes'],
    disallowNullValues: const ['recoveryCodes'],
  );
  return RecoveryCodesResponse(
    recoveryCodes: (json['recoveryCodes'] as List<dynamic>)
        .map((e) => e as String)
        .toList(),
    additionalProperties:
        RecoveryCodesResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : RecoveryCodesResponse._readExtras(
            RecoveryCodesResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$RecoveryCodesResponseToJson(
  RecoveryCodesResponse instance,
) => <String, dynamic>{'recoveryCodes': instance.recoveryCodes};

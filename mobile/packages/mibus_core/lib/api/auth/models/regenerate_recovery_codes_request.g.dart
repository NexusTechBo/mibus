// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'regenerate_recovery_codes_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

RegenerateRecoveryCodesRequest _$RegenerateRecoveryCodesRequestFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['code'],
    disallowNullValues: const ['code'],
  );
  return RegenerateRecoveryCodesRequest(
    code: json['code'] as String,
    additionalProperties:
        RegenerateRecoveryCodesRequest._extras(json, 'additionalProperties') ==
            null
        ? const {}
        : RegenerateRecoveryCodesRequest._readExtras(
            RegenerateRecoveryCodesRequest._extras(
              json,
              'additionalProperties',
            ),
          ),
  );
}

Map<String, dynamic> _$RegenerateRecoveryCodesRequestToJson(
  RegenerateRecoveryCodesRequest instance,
) => <String, dynamic>{'code': instance.code};

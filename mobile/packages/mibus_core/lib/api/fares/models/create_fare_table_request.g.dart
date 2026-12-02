// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_fare_table_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateFareTableRequest _$CreateFareTableRequestFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['lineId'],
    disallowNullValues: const ['lineId'],
  );
  return CreateFareTableRequest(
    lineId: json['lineId'] as String,
    copyFromId: json['copyFromId'] as String?,
    additionalProperties:
        CreateFareTableRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateFareTableRequest._readExtras(
            CreateFareTableRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateFareTableRequestToJson(
  CreateFareTableRequest instance,
) => <String, dynamic>{
  'lineId': instance.lineId,
  'copyFromId': ?instance.copyFromId,
};

// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_driver_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateDriverResponse _$CreateDriverResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['driver', 'pin'],
    disallowNullValues: const ['driver', 'pin'],
  );
  return CreateDriverResponse(
    driver: DriverDetailResponse.fromJson(
      json['driver'] as Map<String, dynamic>,
    ),
    pin: json['pin'] as String,
    additionalProperties:
        CreateDriverResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateDriverResponse._readExtras(
            CreateDriverResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateDriverResponseToJson(
  CreateDriverResponse instance,
) => <String, dynamic>{'driver': instance.driver.toJson(), 'pin': instance.pin};

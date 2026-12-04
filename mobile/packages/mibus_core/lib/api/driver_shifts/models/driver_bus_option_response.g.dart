// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_bus_option_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverBusOptionResponse _$DriverBusOptionResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'internalNumber',
      'plate',
      'lineId',
      'lineCode',
      'inShift',
    ],
    disallowNullValues: const [
      'id',
      'internalNumber',
      'plate',
      'lineId',
      'lineCode',
      'inShift',
    ],
  );
  return DriverBusOptionResponse(
    id: json['id'] as String,
    internalNumber: json['internalNumber'] as String,
    plate: json['plate'] as String,
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    inShift: json['inShift'] as bool,
    additionalProperties:
        DriverBusOptionResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverBusOptionResponse._readExtras(
            DriverBusOptionResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverBusOptionResponseToJson(
  DriverBusOptionResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'internalNumber': instance.internalNumber,
  'plate': instance.plate,
  'lineId': instance.lineId,
  'lineCode': instance.lineCode,
  'inShift': instance.inShift,
};

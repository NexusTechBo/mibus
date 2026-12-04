// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'shift_bus_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ShiftBusResponse _$ShiftBusResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'internalNumber', 'plate'],
    disallowNullValues: const ['id', 'internalNumber', 'plate'],
  );
  return ShiftBusResponse(
    id: json['id'] as String,
    internalNumber: json['internalNumber'] as String,
    plate: json['plate'] as String,
    additionalProperties:
        ShiftBusResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : ShiftBusResponse._readExtras(
            ShiftBusResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ShiftBusResponseToJson(ShiftBusResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'internalNumber': instance.internalNumber,
      'plate': instance.plate,
    };

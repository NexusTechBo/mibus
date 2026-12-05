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
      'routeEnds',
    ],
    disallowNullValues: const [
      'id',
      'internalNumber',
      'plate',
      'lineId',
      'lineCode',
      'inShift',
      'routeEnds',
    ],
  );
  return DriverBusOptionResponse(
    id: json['id'] as String,
    internalNumber: json['internalNumber'] as String,
    plate: json['plate'] as String,
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    inShift: json['inShift'] as bool,
    routeEnds: (json['routeEnds'] as List<dynamic>)
        .map((e) => RouteEndResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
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
  'routeEnds': instance.routeEnds.map((e) => e.toJson()).toList(),
};

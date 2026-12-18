// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'trip_minutes_by_direction.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TripMinutesByDirection _$TripMinutesByDirectionFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(json, requiredKeys: const ['outbound', 'inbound']);
  return TripMinutesByDirection(
    outbound: json['outbound'] as num?,
    inbound: json['inbound'] as num?,
    additionalProperties:
        TripMinutesByDirection._extras(json, 'additionalProperties') == null
        ? const {}
        : TripMinutesByDirection._readExtras(
            TripMinutesByDirection._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$TripMinutesByDirectionToJson(
  TripMinutesByDirection instance,
) => <String, dynamic>{
  'outbound': instance.outbound,
  'inbound': instance.inbound,
};

// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_fare_segment_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicFareSegmentResponse _$PublicFareSegmentResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['originZone', 'destinationZone', 'amounts'],
    disallowNullValues: const ['originZone', 'destinationZone', 'amounts'],
  );
  return PublicFareSegmentResponse(
    originZone: PublicZoneResponse.fromJson(
      json['originZone'] as Map<String, dynamic>,
    ),
    destinationZone: PublicZoneResponse.fromJson(
      json['destinationZone'] as Map<String, dynamic>,
    ),
    amounts: PublicFareAmountsResponse.fromJson(
      json['amounts'] as Map<String, dynamic>,
    ),
    additionalProperties:
        PublicFareSegmentResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicFareSegmentResponse._readExtras(
            PublicFareSegmentResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicFareSegmentResponseToJson(
  PublicFareSegmentResponse instance,
) => <String, dynamic>{
  'originZone': instance.originZone.toJson(),
  'destinationZone': instance.destinationZone.toJson(),
  'amounts': instance.amounts.toJson(),
};

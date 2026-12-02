// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_fare_quote_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicFareQuoteResponse _$PublicFareQuoteResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'fareVersion',
      'originZone',
      'destinationZone',
      'segment',
      'segments',
    ],
    disallowNullValues: const ['segments'],
  );
  return PublicFareQuoteResponse(
    fareVersion: PublicFareQuoteResponse._read_fareVersion(json['fareVersion']),
    originZone: json['originZone'] == null
        ? null
        : PublicZoneResponse.fromJson(
            json['originZone'] as Map<String, dynamic>,
          ),
    destinationZone: json['destinationZone'] == null
        ? null
        : PublicZoneResponse.fromJson(
            json['destinationZone'] as Map<String, dynamic>,
          ),
    segment: json['segment'] == null
        ? null
        : PublicFareSegmentResponse.fromJson(
            json['segment'] as Map<String, dynamic>,
          ),
    segments: (json['segments'] as List<dynamic>)
        .map(
          (e) => PublicFareSegmentResponse.fromJson(e as Map<String, dynamic>),
        )
        .toList(),
    additionalProperties:
        PublicFareQuoteResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicFareQuoteResponse._readExtras(
            PublicFareQuoteResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicFareQuoteResponseToJson(
  PublicFareQuoteResponse instance,
) => <String, dynamic>{
  'fareVersion': PublicFareQuoteResponse._write_fareVersion(
    instance.fareVersion,
  ),
  'originZone': instance.originZone?.toJson(),
  'destinationZone': instance.destinationZone?.toJson(),
  'segment': instance.segment?.toJson(),
  'segments': instance.segments.map((e) => e.toJson()).toList(),
};

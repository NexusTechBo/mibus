// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_line_fares_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicLineFaresResponse _$PublicLineFaresResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(json, requiredKeys: const ['current', 'scheduled']);
  return PublicLineFaresResponse(
    current: json['current'] == null
        ? null
        : PublicFareTableResponse.fromJson(
            json['current'] as Map<String, dynamic>,
          ),
    scheduled: json['scheduled'] == null
        ? null
        : PublicFareTableResponse.fromJson(
            json['scheduled'] as Map<String, dynamic>,
          ),
    additionalProperties:
        PublicLineFaresResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicLineFaresResponse._readExtras(
            PublicLineFaresResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicLineFaresResponseToJson(
  PublicLineFaresResponse instance,
) => <String, dynamic>{
  'current': instance.current?.toJson(),
  'scheduled': instance.scheduled?.toJson(),
};

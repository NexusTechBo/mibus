// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_fare_amounts_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicFareAmountsResponse _$PublicFareAmountsResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['general', 'student', 'senior'],
    disallowNullValues: const ['general'],
  );
  return PublicFareAmountsResponse(
    general: PublicFareAmountsResponse._read_general(json['general']),
    student: PublicFareAmountsResponse._read_student(json['student']),
    senior: PublicFareAmountsResponse._read_senior(json['senior']),
    additionalProperties:
        PublicFareAmountsResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicFareAmountsResponse._readExtras(
            PublicFareAmountsResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicFareAmountsResponseToJson(
  PublicFareAmountsResponse instance,
) => <String, dynamic>{
  'general': ?PublicFareAmountsResponse._write_general(instance.general),
  'student': PublicFareAmountsResponse._write_student(instance.student),
  'senior': PublicFareAmountsResponse._write_senior(instance.senior),
};

// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_line_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicLineSummaryResponse _$PublicLineSummaryResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'code',
      'name',
      'color',
      'centralName',
      'directions',
    ],
    disallowNullValues: const [
      'id',
      'code',
      'name',
      'color',
      'centralName',
      'directions',
    ],
  );
  return PublicLineSummaryResponse(
    id: json['id'] as String,
    code: json['code'] as String,
    name: json['name'] as String,
    color: json['color'] as String,
    centralName: json['centralName'] as String,
    directions: (json['directions'] as List<dynamic>)
        .map(
          (e) =>
              PublicLineDirectionResponse.fromJson(e as Map<String, dynamic>),
        )
        .toList(),
    additionalProperties:
        PublicLineSummaryResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicLineSummaryResponse._readExtras(
            PublicLineSummaryResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicLineSummaryResponseToJson(
  PublicLineSummaryResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'code': instance.code,
  'name': instance.name,
  'color': instance.color,
  'centralName': instance.centralName,
  'directions': instance.directions.map((e) => e.toJson()).toList(),
};

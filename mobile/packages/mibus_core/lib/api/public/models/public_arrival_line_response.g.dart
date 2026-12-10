// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_arrival_line_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicArrivalLineResponse _$PublicArrivalLineResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'lineId',
      'code',
      'name',
      'color',
      'centralName',
      'directions',
    ],
    disallowNullValues: const [
      'lineId',
      'code',
      'name',
      'color',
      'centralName',
      'directions',
    ],
  );
  return PublicArrivalLineResponse(
    lineId: json['lineId'] as String,
    code: json['code'] as String,
    name: json['name'] as String,
    color: json['color'] as String,
    centralName: json['centralName'] as String,
    directions: (json['directions'] as List<dynamic>)
        .map(
          (e) => PublicArrivalDirectionResponse.fromJson(
            e as Map<String, dynamic>,
          ),
        )
        .toList(),
    additionalProperties:
        PublicArrivalLineResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicArrivalLineResponse._readExtras(
            PublicArrivalLineResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicArrivalLineResponseToJson(
  PublicArrivalLineResponse instance,
) => <String, dynamic>{
  'lineId': instance.lineId,
  'code': instance.code,
  'name': instance.name,
  'color': instance.color,
  'centralName': instance.centralName,
  'directions': instance.directions.map((e) => e.toJson()).toList(),
};

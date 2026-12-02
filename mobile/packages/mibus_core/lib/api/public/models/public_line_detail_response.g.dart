// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_line_detail_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicLineDetailResponse _$PublicLineDetailResponseFromJson(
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
      'routes',
      'fares',
    ],
    disallowNullValues: const [
      'id',
      'code',
      'name',
      'color',
      'centralName',
      'routes',
      'fares',
    ],
  );
  return PublicLineDetailResponse(
    id: json['id'] as String,
    code: json['code'] as String,
    name: json['name'] as String,
    color: json['color'] as String,
    centralName: json['centralName'] as String,
    routes: (json['routes'] as List<dynamic>)
        .map((e) => PublicRouteResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    fares: PublicLineFaresResponse.fromJson(
      json['fares'] as Map<String, dynamic>,
    ),
    additionalProperties:
        PublicLineDetailResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicLineDetailResponse._readExtras(
            PublicLineDetailResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicLineDetailResponseToJson(
  PublicLineDetailResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'code': instance.code,
  'name': instance.name,
  'color': instance.color,
  'centralName': instance.centralName,
  'routes': instance.routes.map((e) => e.toJson()).toList(),
  'fares': instance.fares.toJson(),
};

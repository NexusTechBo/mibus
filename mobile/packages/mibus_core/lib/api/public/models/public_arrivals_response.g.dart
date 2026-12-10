// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_arrivals_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicArrivalsResponse _$PublicArrivalsResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['computedAt', 'liveAvailable', 'lines'],
    disallowNullValues: const ['computedAt', 'liveAvailable', 'lines'],
  );
  return PublicArrivalsResponse(
    computedAt: PublicArrivalsResponse._read_computedAt(json['computedAt']),
    liveAvailable: json['liveAvailable'] as bool,
    lines: (json['lines'] as List<dynamic>)
        .map(
          (e) => PublicArrivalLineResponse.fromJson(e as Map<String, dynamic>),
        )
        .toList(),
    additionalProperties:
        PublicArrivalsResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicArrivalsResponse._readExtras(
            PublicArrivalsResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicArrivalsResponseToJson(
  PublicArrivalsResponse instance,
) => <String, dynamic>{
  'computedAt': ?PublicArrivalsResponse._write_computedAt(instance.computedAt),
  'liveAvailable': instance.liveAvailable,
  'lines': instance.lines.map((e) => e.toJson()).toList(),
};

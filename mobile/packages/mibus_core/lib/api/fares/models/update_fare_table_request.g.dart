// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_fare_table_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateFareTableRequest _$UpdateFareTableRequestFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['categories', 'rules'],
    disallowNullValues: const ['categories', 'rules'],
  );
  return UpdateFareTableRequest(
    categories: (json['categories'] as List<dynamic>)
        .map((e) => FareCategoryInput.fromJson(e as Map<String, dynamic>))
        .toList(),
    rules: (json['rules'] as List<dynamic>)
        .map((e) => FareRuleInput.fromJson(e as Map<String, dynamic>))
        .toList(),
    effectiveFrom: UpdateFareTableRequest._read_effectiveFrom(
      json['effectiveFrom'],
    ),
    additionalProperties:
        UpdateFareTableRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateFareTableRequest._readExtras(
            UpdateFareTableRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateFareTableRequestToJson(
  UpdateFareTableRequest instance,
) => <String, dynamic>{
  'categories': instance.categories.map((e) => e.toJson()).toList(),
  'rules': instance.rules.map((e) => e.toJson()).toList(),
  'effectiveFrom': ?UpdateFareTableRequest._write_effectiveFrom(
    instance.effectiveFrom,
  ),
};

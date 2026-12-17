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
    requiredKeys: const ['categories', 'rules', 'rowVersion'],
    disallowNullValues: const ['categories', 'rules', 'rowVersion'],
  );
  return UpdateFareTableRequest(
    categories: (json['categories'] as List<dynamic>)
        .map((e) => FareCategoryInput.fromJson(e as Map<String, dynamic>))
        .toList(),
    rules: (json['rules'] as List<dynamic>)
        .map((e) => FareRuleInput.fromJson(e as Map<String, dynamic>))
        .toList(),
    rowVersion: UpdateFareTableRequest._read_rowVersion(json['rowVersion']),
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
  'rowVersion': ?UpdateFareTableRequest._write_rowVersion(instance.rowVersion),
  'effectiveFrom': ?UpdateFareTableRequest._write_effectiveFrom(
    instance.effectiveFrom,
  ),
};

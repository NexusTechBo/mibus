// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'fare_category_input.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

FareCategoryInput _$FareCategoryInputFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['category', 'calculation'],
    disallowNullValues: const ['category', 'calculation'],
  );
  return FareCategoryInput(
    category: FareCategoryInput._read_category(json['category']),
    calculation: FareCategoryInput._read_calculation(json['calculation']),
    discountPercent: FareCategoryInput._read_discountPercent(
      json['discountPercent'],
    ),
    additionalProperties:
        FareCategoryInput._extras(json, 'additionalProperties') == null
        ? const {}
        : FareCategoryInput._readExtras(
            FareCategoryInput._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$FareCategoryInputToJson(
  FareCategoryInput instance,
) => <String, dynamic>{
  'category': ?FareCategoryInput._write_category(instance.category),
  'calculation': ?FareCategoryInput._write_calculation(instance.calculation),
  'discountPercent': ?FareCategoryInput._write_discountPercent(
    instance.discountPercent,
  ),
};

// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'fare_category_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

FareCategoryResponse _$FareCategoryResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['category', 'calculation', 'discountPercent'],
    disallowNullValues: const ['category', 'calculation'],
  );
  return FareCategoryResponse(
    category: FareCategoryResponse._read_category(json['category']),
    calculation: FareCategoryResponse._read_calculation(json['calculation']),
    discountPercent: FareCategoryResponse._read_discountPercent(
      json['discountPercent'],
    ),
    additionalProperties:
        FareCategoryResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : FareCategoryResponse._readExtras(
            FareCategoryResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$FareCategoryResponseToJson(
  FareCategoryResponse instance,
) => <String, dynamic>{
  'category': ?FareCategoryResponse._write_category(instance.category),
  'calculation': ?FareCategoryResponse._write_calculation(instance.calculation),
  'discountPercent': FareCategoryResponse._write_discountPercent(
    instance.discountPercent,
  ),
};

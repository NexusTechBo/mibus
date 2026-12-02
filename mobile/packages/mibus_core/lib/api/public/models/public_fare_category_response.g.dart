// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_fare_category_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicFareCategoryResponse _$PublicFareCategoryResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['category', 'calculation', 'discountPercent'],
    disallowNullValues: const ['category', 'calculation'],
  );
  return PublicFareCategoryResponse(
    category: PublicFareCategoryResponse._read_category(json['category']),
    calculation: PublicFareCategoryResponse._read_calculation(
      json['calculation'],
    ),
    discountPercent: PublicFareCategoryResponse._read_discountPercent(
      json['discountPercent'],
    ),
    additionalProperties:
        PublicFareCategoryResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicFareCategoryResponse._readExtras(
            PublicFareCategoryResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicFareCategoryResponseToJson(
  PublicFareCategoryResponse instance,
) => <String, dynamic>{
  'category': ?PublicFareCategoryResponse._write_category(instance.category),
  'calculation': ?PublicFareCategoryResponse._write_calculation(
    instance.calculation,
  ),
  'discountPercent': PublicFareCategoryResponse._write_discountPercent(
    instance.discountPercent,
  ),
};

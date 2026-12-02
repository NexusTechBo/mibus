// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_driver_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfDriverResponse _$PagedResultOfDriverResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfDriverResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => DriverResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfDriverResponse._read_total(json['total']),
    page: PagedResultOfDriverResponse._read_page(json['page']),
    pageSize: PagedResultOfDriverResponse._read_pageSize(json['pageSize']),
    additionalProperties:
        PagedResultOfDriverResponse._extras(json, 'additionalProperties') ==
            null
        ? const {}
        : PagedResultOfDriverResponse._readExtras(
            PagedResultOfDriverResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfDriverResponseToJson(
  PagedResultOfDriverResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfDriverResponse._write_total(instance.total),
  'page': ?PagedResultOfDriverResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfDriverResponse._write_pageSize(instance.pageSize),
};

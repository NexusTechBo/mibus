// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_driver_bus_option_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfDriverBusOptionResponse
_$PagedResultOfDriverBusOptionResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfDriverBusOptionResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => DriverBusOptionResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfDriverBusOptionResponse._read_total(json['total']),
    page: PagedResultOfDriverBusOptionResponse._read_page(json['page']),
    pageSize: PagedResultOfDriverBusOptionResponse._read_pageSize(
      json['pageSize'],
    ),
    additionalProperties:
        PagedResultOfDriverBusOptionResponse._extras(
              json,
              'additionalProperties',
            ) ==
            null
        ? const {}
        : PagedResultOfDriverBusOptionResponse._readExtras(
            PagedResultOfDriverBusOptionResponse._extras(
              json,
              'additionalProperties',
            ),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfDriverBusOptionResponseToJson(
  PagedResultOfDriverBusOptionResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfDriverBusOptionResponse._write_total(instance.total),
  'page': ?PagedResultOfDriverBusOptionResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfDriverBusOptionResponse._write_pageSize(
    instance.pageSize,
  ),
};

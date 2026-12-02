// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_bus_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfBusResponse _$PagedResultOfBusResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfBusResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => BusResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfBusResponse._read_total(json['total']),
    page: PagedResultOfBusResponse._read_page(json['page']),
    pageSize: PagedResultOfBusResponse._read_pageSize(json['pageSize']),
    additionalProperties:
        PagedResultOfBusResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PagedResultOfBusResponse._readExtras(
            PagedResultOfBusResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfBusResponseToJson(
  PagedResultOfBusResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfBusResponse._write_total(instance.total),
  'page': ?PagedResultOfBusResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfBusResponse._write_pageSize(instance.pageSize),
};

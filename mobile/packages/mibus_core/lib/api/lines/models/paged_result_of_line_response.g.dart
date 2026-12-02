// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_line_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfLineResponse _$PagedResultOfLineResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfLineResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => LineResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfLineResponse._read_total(json['total']),
    page: PagedResultOfLineResponse._read_page(json['page']),
    pageSize: PagedResultOfLineResponse._read_pageSize(json['pageSize']),
    additionalProperties:
        PagedResultOfLineResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PagedResultOfLineResponse._readExtras(
            PagedResultOfLineResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfLineResponseToJson(
  PagedResultOfLineResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfLineResponse._write_total(instance.total),
  'page': ?PagedResultOfLineResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfLineResponse._write_pageSize(instance.pageSize),
};

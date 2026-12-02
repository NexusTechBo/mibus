// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_zone_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfZoneResponse _$PagedResultOfZoneResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfZoneResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => ZoneResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfZoneResponse._read_total(json['total']),
    page: PagedResultOfZoneResponse._read_page(json['page']),
    pageSize: PagedResultOfZoneResponse._read_pageSize(json['pageSize']),
    additionalProperties:
        PagedResultOfZoneResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PagedResultOfZoneResponse._readExtras(
            PagedResultOfZoneResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfZoneResponseToJson(
  PagedResultOfZoneResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfZoneResponse._write_total(instance.total),
  'page': ?PagedResultOfZoneResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfZoneResponse._write_pageSize(instance.pageSize),
};

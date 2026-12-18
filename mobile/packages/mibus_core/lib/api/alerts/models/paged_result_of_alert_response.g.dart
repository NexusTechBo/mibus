// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_alert_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfAlertResponse _$PagedResultOfAlertResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfAlertResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => AlertResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfAlertResponse._read_total(json['total']),
    page: PagedResultOfAlertResponse._read_page(json['page']),
    pageSize: PagedResultOfAlertResponse._read_pageSize(json['pageSize']),
    additionalProperties:
        PagedResultOfAlertResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PagedResultOfAlertResponse._readExtras(
            PagedResultOfAlertResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfAlertResponseToJson(
  PagedResultOfAlertResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfAlertResponse._write_total(instance.total),
  'page': ?PagedResultOfAlertResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfAlertResponse._write_pageSize(instance.pageSize),
};

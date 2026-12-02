// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_route_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfRouteSummaryResponse _$PagedResultOfRouteSummaryResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfRouteSummaryResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => RouteSummaryResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfRouteSummaryResponse._read_total(json['total']),
    page: PagedResultOfRouteSummaryResponse._read_page(json['page']),
    pageSize: PagedResultOfRouteSummaryResponse._read_pageSize(
      json['pageSize'],
    ),
    additionalProperties:
        PagedResultOfRouteSummaryResponse._extras(
              json,
              'additionalProperties',
            ) ==
            null
        ? const {}
        : PagedResultOfRouteSummaryResponse._readExtras(
            PagedResultOfRouteSummaryResponse._extras(
              json,
              'additionalProperties',
            ),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfRouteSummaryResponseToJson(
  PagedResultOfRouteSummaryResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfRouteSummaryResponse._write_total(instance.total),
  'page': ?PagedResultOfRouteSummaryResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfRouteSummaryResponse._write_pageSize(
    instance.pageSize,
  ),
};

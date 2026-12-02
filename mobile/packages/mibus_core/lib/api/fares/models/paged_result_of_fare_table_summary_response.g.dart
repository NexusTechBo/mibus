// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_fare_table_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfFareTableSummaryResponse
_$PagedResultOfFareTableSummaryResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfFareTableSummaryResponse(
    items: (json['items'] as List<dynamic>)
        .map(
          (e) => FareTableSummaryResponse.fromJson(e as Map<String, dynamic>),
        )
        .toList(),
    total: PagedResultOfFareTableSummaryResponse._read_total(json['total']),
    page: PagedResultOfFareTableSummaryResponse._read_page(json['page']),
    pageSize: PagedResultOfFareTableSummaryResponse._read_pageSize(
      json['pageSize'],
    ),
    additionalProperties:
        PagedResultOfFareTableSummaryResponse._extras(
              json,
              'additionalProperties',
            ) ==
            null
        ? const {}
        : PagedResultOfFareTableSummaryResponse._readExtras(
            PagedResultOfFareTableSummaryResponse._extras(
              json,
              'additionalProperties',
            ),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfFareTableSummaryResponseToJson(
  PagedResultOfFareTableSummaryResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfFareTableSummaryResponse._write_total(instance.total),
  'page': ?PagedResultOfFareTableSummaryResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfFareTableSummaryResponse._write_pageSize(
    instance.pageSize,
  ),
};

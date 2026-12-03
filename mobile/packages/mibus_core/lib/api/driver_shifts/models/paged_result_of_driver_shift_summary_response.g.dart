// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_driver_shift_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfDriverShiftSummaryResponse
_$PagedResultOfDriverShiftSummaryResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfDriverShiftSummaryResponse(
    items: (json['items'] as List<dynamic>)
        .map(
          (e) => DriverShiftSummaryResponse.fromJson(e as Map<String, dynamic>),
        )
        .toList(),
    total: PagedResultOfDriverShiftSummaryResponse._read_total(json['total']),
    page: PagedResultOfDriverShiftSummaryResponse._read_page(json['page']),
    pageSize: PagedResultOfDriverShiftSummaryResponse._read_pageSize(
      json['pageSize'],
    ),
    additionalProperties:
        PagedResultOfDriverShiftSummaryResponse._extras(
              json,
              'additionalProperties',
            ) ==
            null
        ? const {}
        : PagedResultOfDriverShiftSummaryResponse._readExtras(
            PagedResultOfDriverShiftSummaryResponse._extras(
              json,
              'additionalProperties',
            ),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfDriverShiftSummaryResponseToJson(
  PagedResultOfDriverShiftSummaryResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfDriverShiftSummaryResponse._write_total(
    instance.total,
  ),
  'page': ?PagedResultOfDriverShiftSummaryResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfDriverShiftSummaryResponse._write_pageSize(
    instance.pageSize,
  ),
};

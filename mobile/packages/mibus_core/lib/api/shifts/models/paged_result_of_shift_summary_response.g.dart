// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_shift_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfShiftSummaryResponse _$PagedResultOfShiftSummaryResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfShiftSummaryResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => ShiftSummaryResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfShiftSummaryResponse._read_total(json['total']),
    page: PagedResultOfShiftSummaryResponse._read_page(json['page']),
    pageSize: PagedResultOfShiftSummaryResponse._read_pageSize(
      json['pageSize'],
    ),
    additionalProperties:
        PagedResultOfShiftSummaryResponse._extras(
              json,
              'additionalProperties',
            ) ==
            null
        ? const {}
        : PagedResultOfShiftSummaryResponse._readExtras(
            PagedResultOfShiftSummaryResponse._extras(
              json,
              'additionalProperties',
            ),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfShiftSummaryResponseToJson(
  PagedResultOfShiftSummaryResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfShiftSummaryResponse._write_total(instance.total),
  'page': ?PagedResultOfShiftSummaryResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfShiftSummaryResponse._write_pageSize(
    instance.pageSize,
  ),
};

// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_owner_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfOwnerResponse _$PagedResultOfOwnerResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfOwnerResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => OwnerResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfOwnerResponse._read_total(json['total']),
    page: PagedResultOfOwnerResponse._read_page(json['page']),
    pageSize: PagedResultOfOwnerResponse._read_pageSize(json['pageSize']),
    additionalProperties:
        PagedResultOfOwnerResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PagedResultOfOwnerResponse._readExtras(
            PagedResultOfOwnerResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfOwnerResponseToJson(
  PagedResultOfOwnerResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfOwnerResponse._write_total(instance.total),
  'page': ?PagedResultOfOwnerResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfOwnerResponse._write_pageSize(instance.pageSize),
};

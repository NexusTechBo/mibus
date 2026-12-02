// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_tenant_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfTenantResponse _$PagedResultOfTenantResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfTenantResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => TenantResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfTenantResponse._read_total(json['total']),
    page: PagedResultOfTenantResponse._read_page(json['page']),
    pageSize: PagedResultOfTenantResponse._read_pageSize(json['pageSize']),
    additionalProperties:
        PagedResultOfTenantResponse._extras(json, 'additionalProperties') ==
            null
        ? const {}
        : PagedResultOfTenantResponse._readExtras(
            PagedResultOfTenantResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfTenantResponseToJson(
  PagedResultOfTenantResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfTenantResponse._write_total(instance.total),
  'page': ?PagedResultOfTenantResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfTenantResponse._write_pageSize(instance.pageSize),
};

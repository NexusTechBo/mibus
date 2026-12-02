// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'paged_result_of_user_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PagedResultOfUserResponse _$PagedResultOfUserResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['items', 'total', 'page', 'pageSize'],
    disallowNullValues: const ['items', 'total', 'page', 'pageSize'],
  );
  return PagedResultOfUserResponse(
    items: (json['items'] as List<dynamic>)
        .map((e) => UserResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    total: PagedResultOfUserResponse._read_total(json['total']),
    page: PagedResultOfUserResponse._read_page(json['page']),
    pageSize: PagedResultOfUserResponse._read_pageSize(json['pageSize']),
    additionalProperties:
        PagedResultOfUserResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PagedResultOfUserResponse._readExtras(
            PagedResultOfUserResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PagedResultOfUserResponseToJson(
  PagedResultOfUserResponse instance,
) => <String, dynamic>{
  'items': instance.items.map((e) => e.toJson()).toList(),
  'total': ?PagedResultOfUserResponse._write_total(instance.total),
  'page': ?PagedResultOfUserResponse._write_page(instance.page),
  'pageSize': ?PagedResultOfUserResponse._write_pageSize(instance.pageSize),
};

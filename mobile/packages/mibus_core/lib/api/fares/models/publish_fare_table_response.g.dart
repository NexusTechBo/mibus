// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'publish_fare_table_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublishFareTableResponse _$PublishFareTableResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['fareTable', 'warnings'],
    disallowNullValues: const ['fareTable', 'warnings'],
  );
  return PublishFareTableResponse(
    fareTable: FareTableResponse.fromJson(
      json['fareTable'] as Map<String, dynamic>,
    ),
    warnings: (json['warnings'] as List<dynamic>)
        .map((e) => FareWarning.fromJson(e as Map<String, dynamic>))
        .toList(),
    additionalProperties:
        PublishFareTableResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublishFareTableResponse._readExtras(
            PublishFareTableResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublishFareTableResponseToJson(
  PublishFareTableResponse instance,
) => <String, dynamic>{
  'fareTable': instance.fareTable.toJson(),
  'warnings': instance.warnings.map((e) => e.toJson()).toList(),
};

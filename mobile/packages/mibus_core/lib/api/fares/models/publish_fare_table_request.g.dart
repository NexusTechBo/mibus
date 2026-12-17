// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'publish_fare_table_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublishFareTableRequest _$PublishFareTableRequestFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['rowVersion'],
    disallowNullValues: const ['rowVersion'],
  );
  return PublishFareTableRequest(
    rowVersion: PublishFareTableRequest._read_rowVersion(json['rowVersion']),
    additionalProperties:
        PublishFareTableRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : PublishFareTableRequest._readExtras(
            PublishFareTableRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublishFareTableRequestToJson(
  PublishFareTableRequest instance,
) => <String, dynamic>{
  'rowVersion': ?PublishFareTableRequest._write_rowVersion(instance.rowVersion),
};

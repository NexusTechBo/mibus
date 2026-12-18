// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'acknowledge_alert_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

AcknowledgeAlertRequest _$AcknowledgeAlertRequestFromJson(
  Map<String, dynamic> json,
) => AcknowledgeAlertRequest(
  note: json['note'] as String?,
  additionalProperties:
      AcknowledgeAlertRequest._extras(json, 'additionalProperties') == null
      ? const {}
      : AcknowledgeAlertRequest._readExtras(
          AcknowledgeAlertRequest._extras(json, 'additionalProperties'),
        ),
);

Map<String, dynamic> _$AcknowledgeAlertRequestToJson(
  AcknowledgeAlertRequest instance,
) => <String, dynamic>{'note': ?instance.note};

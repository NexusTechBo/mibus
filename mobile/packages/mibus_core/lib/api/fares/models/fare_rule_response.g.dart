// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'fare_rule_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

FareRuleResponse _$FareRuleResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'originZoneId',
      'originZoneName',
      'destinationZoneId',
      'destinationZoneName',
      'category',
      'amountCents',
    ],
    disallowNullValues: const [
      'originZoneId',
      'originZoneName',
      'destinationZoneId',
      'destinationZoneName',
      'category',
    ],
  );
  return FareRuleResponse(
    originZoneId: json['originZoneId'] as String,
    originZoneName: json['originZoneName'] as String,
    destinationZoneId: json['destinationZoneId'] as String,
    destinationZoneName: json['destinationZoneName'] as String,
    category: FareRuleResponse._read_category(json['category']),
    amountCents: FareRuleResponse._read_amountCents(json['amountCents']),
    additionalProperties:
        FareRuleResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : FareRuleResponse._readExtras(
            FareRuleResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$FareRuleResponseToJson(FareRuleResponse instance) =>
    <String, dynamic>{
      'originZoneId': instance.originZoneId,
      'originZoneName': instance.originZoneName,
      'destinationZoneId': instance.destinationZoneId,
      'destinationZoneName': instance.destinationZoneName,
      'category': ?FareRuleResponse._write_category(instance.category),
      'amountCents': FareRuleResponse._write_amountCents(instance.amountCents),
    };

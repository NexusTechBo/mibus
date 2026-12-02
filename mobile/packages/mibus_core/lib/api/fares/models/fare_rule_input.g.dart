// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'fare_rule_input.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

FareRuleInput _$FareRuleInputFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['originZoneId', 'destinationZoneId', 'category'],
    disallowNullValues: const ['originZoneId', 'destinationZoneId', 'category'],
  );
  return FareRuleInput(
    originZoneId: json['originZoneId'] as String,
    destinationZoneId: json['destinationZoneId'] as String,
    category: FareRuleInput._read_category(json['category']),
    amountCents: FareRuleInput._read_amountCents(json['amountCents']),
    additionalProperties:
        FareRuleInput._extras(json, 'additionalProperties') == null
        ? const {}
        : FareRuleInput._readExtras(
            FareRuleInput._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$FareRuleInputToJson(FareRuleInput instance) =>
    <String, dynamic>{
      'originZoneId': instance.originZoneId,
      'destinationZoneId': instance.destinationZoneId,
      'category': ?FareRuleInput._write_category(instance.category),
      'amountCents': ?FareRuleInput._write_amountCents(instance.amountCents),
    };

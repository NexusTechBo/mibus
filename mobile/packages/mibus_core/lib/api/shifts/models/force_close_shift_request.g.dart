// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'force_close_shift_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ForceCloseShiftRequest _$ForceCloseShiftRequestFromJson(
  Map<String, dynamic> json,
) => ForceCloseShiftRequest(
  note: json['note'] as String?,
  additionalProperties:
      ForceCloseShiftRequest._extras(json, 'additionalProperties') == null
      ? const {}
      : ForceCloseShiftRequest._readExtras(
          ForceCloseShiftRequest._extras(json, 'additionalProperties'),
        ),
);

Map<String, dynamic> _$ForceCloseShiftRequestToJson(
  ForceCloseShiftRequest instance,
) => <String, dynamic>{'note': ?instance.note};

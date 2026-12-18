// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'alert_settings_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

AlertSettingsResponse _$AlertSettingsResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'offRouteEnabled',
      'offRouteM',
      'offRouteMinutes',
      'stoppedEnabled',
      'stoppedMinutes',
      'terminalRadiusM',
      'noSignalEnabled',
      'noSignalMinutes',
      'version',
    ],
    disallowNullValues: const [
      'offRouteEnabled',
      'offRouteM',
      'offRouteMinutes',
      'stoppedEnabled',
      'stoppedMinutes',
      'terminalRadiusM',
      'noSignalEnabled',
      'noSignalMinutes',
      'version',
    ],
  );
  return AlertSettingsResponse(
    offRouteEnabled: json['offRouteEnabled'] as bool,
    offRouteM: AlertSettingsResponse._read_offRouteM(json['offRouteM']),
    offRouteMinutes: AlertSettingsResponse._read_offRouteMinutes(
      json['offRouteMinutes'],
    ),
    stoppedEnabled: json['stoppedEnabled'] as bool,
    stoppedMinutes: AlertSettingsResponse._read_stoppedMinutes(
      json['stoppedMinutes'],
    ),
    terminalRadiusM: AlertSettingsResponse._read_terminalRadiusM(
      json['terminalRadiusM'],
    ),
    noSignalEnabled: json['noSignalEnabled'] as bool,
    noSignalMinutes: AlertSettingsResponse._read_noSignalMinutes(
      json['noSignalMinutes'],
    ),
    version: AlertSettingsResponse._read_version(json['version']),
    additionalProperties:
        AlertSettingsResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : AlertSettingsResponse._readExtras(
            AlertSettingsResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$AlertSettingsResponseToJson(
  AlertSettingsResponse instance,
) => <String, dynamic>{
  'offRouteEnabled': instance.offRouteEnabled,
  'offRouteM': ?AlertSettingsResponse._write_offRouteM(instance.offRouteM),
  'offRouteMinutes': ?AlertSettingsResponse._write_offRouteMinutes(
    instance.offRouteMinutes,
  ),
  'stoppedEnabled': instance.stoppedEnabled,
  'stoppedMinutes': ?AlertSettingsResponse._write_stoppedMinutes(
    instance.stoppedMinutes,
  ),
  'terminalRadiusM': ?AlertSettingsResponse._write_terminalRadiusM(
    instance.terminalRadiusM,
  ),
  'noSignalEnabled': instance.noSignalEnabled,
  'noSignalMinutes': ?AlertSettingsResponse._write_noSignalMinutes(
    instance.noSignalMinutes,
  ),
  'version': ?AlertSettingsResponse._write_version(instance.version),
};

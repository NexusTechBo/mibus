// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_alert_settings_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateAlertSettingsRequest _$UpdateAlertSettingsRequestFromJson(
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
  return UpdateAlertSettingsRequest(
    offRouteEnabled: json['offRouteEnabled'] as bool,
    offRouteM: UpdateAlertSettingsRequest._read_offRouteM(json['offRouteM']),
    offRouteMinutes: UpdateAlertSettingsRequest._read_offRouteMinutes(
      json['offRouteMinutes'],
    ),
    stoppedEnabled: json['stoppedEnabled'] as bool,
    stoppedMinutes: UpdateAlertSettingsRequest._read_stoppedMinutes(
      json['stoppedMinutes'],
    ),
    terminalRadiusM: UpdateAlertSettingsRequest._read_terminalRadiusM(
      json['terminalRadiusM'],
    ),
    noSignalEnabled: json['noSignalEnabled'] as bool,
    noSignalMinutes: UpdateAlertSettingsRequest._read_noSignalMinutes(
      json['noSignalMinutes'],
    ),
    version: UpdateAlertSettingsRequest._read_version(json['version']),
    additionalProperties:
        UpdateAlertSettingsRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateAlertSettingsRequest._readExtras(
            UpdateAlertSettingsRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateAlertSettingsRequestToJson(
  UpdateAlertSettingsRequest instance,
) => <String, dynamic>{
  'offRouteEnabled': instance.offRouteEnabled,
  'offRouteM': ?UpdateAlertSettingsRequest._write_offRouteM(instance.offRouteM),
  'offRouteMinutes': ?UpdateAlertSettingsRequest._write_offRouteMinutes(
    instance.offRouteMinutes,
  ),
  'stoppedEnabled': instance.stoppedEnabled,
  'stoppedMinutes': ?UpdateAlertSettingsRequest._write_stoppedMinutes(
    instance.stoppedMinutes,
  ),
  'terminalRadiusM': ?UpdateAlertSettingsRequest._write_terminalRadiusM(
    instance.terminalRadiusM,
  ),
  'noSignalEnabled': instance.noSignalEnabled,
  'noSignalMinutes': ?UpdateAlertSettingsRequest._write_noSignalMinutes(
    instance.noSignalMinutes,
  ),
  'version': ?UpdateAlertSettingsRequest._write_version(instance.version),
};

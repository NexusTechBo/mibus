import 'dart:async';

import 'package:flutter/services.dart';
import 'package:maplibre_gl/maplibre_gl.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'bus_geojson.dart';
import 'bus_map_view.dart';
import 'map_config.dart';

final class MapLibreBusMapView implements BusMapView {
  const MapLibreBusMapView();

  @override
  Widget build({
    Key? key,
    required BusMapConfig config,
    required List<MapBus> buses,
  }) => MapLibreBusMap(key: key, config: config, buses: buses);
}

Future<void> configureMapTileCache() async {
  try {
    await setMaximumAmbientCacheSize(mapTileCacheBytes)
        .timeout(const Duration(seconds: 2));
  } on Exception {
    return;
  }
}

class MapLibreBusMap extends StatefulWidget {
  const MapLibreBusMap({super.key, required this.config, required this.buses});

  final BusMapConfig config;

  final List<MapBus> buses;

  @override
  State<MapLibreBusMap> createState() => _MapLibreBusMapState();
}

class _MapLibreBusMapState extends State<MapLibreBusMap> {
  static const String _sourceId = 'mibus-buses';
  static const String _circleLayerId = 'mibus-buses-circle';
  static const String _labelLayerId = 'mibus-buses-label';

  MapLibreMapController? _controller;
  bool _layersReady = false;
  bool _pushing = false;
  bool _dirty = false;

  @override
  void didUpdateWidget(MapLibreBusMap oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!identical(oldWidget.buses, widget.buses)) _scheduleUpdate();
  }

  @override
  void dispose() {
    _controller = null;
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final config = widget.config;
    return MapLibreMap(
      styleString: config.styleUrl,
      initialCameraPosition: CameraPosition(
        target: LatLng(config.center.lat, config.center.lng),
        zoom: config.zoom,
      ),
      minMaxZoomPreference: const MinMaxZoomPreference(10, 18),
      rotateGesturesEnabled: false,
      tiltGesturesEnabled: false,
      compassEnabled: false,
      attributionEnabled: false,
      logoEnabled: false,
      foregroundLoadColor: MiBusColors.background,
      onMapCreated: (controller) => _controller = controller,
      onStyleLoadedCallback: () => unawaited(_addBusLayers()),
    );
  }

  Future<void> _addBusLayers() async {
    final controller = _controller;
    if (controller == null) return;
    _layersReady = false;
    try {
      await controller.addGeoJsonSource(
        _sourceId,
        busesToGeoJson(widget.buses),
      );
      await controller.addCircleLayer(
        _sourceId,
        _circleLayerId,
        CircleLayerProperties(
          circleRadius: const [
            'interpolate',
            ['linear'],
            ['zoom'],
            11,
            6,
            13,
            9,
            16,
            12,
          ],
          circleColor: [
            'case',
            ['get', 'stale'],
            _hex(MiBusColors.muted),
            _hex(MiBusColors.bus),
          ],
          circleStrokeColor: _hex(MiBusColors.onBus),
          circleStrokeWidth: 1.5,
        ),
        enableInteraction: false,
      );
      await controller.addSymbolLayer(
        _sourceId,
        _labelLayerId,
        SymbolLayerProperties(
          textField: const ['get', 'label'],
          textFont: const [mapLabelFont],
          textSize: const [
            'interpolate',
            ['linear'],
            ['zoom'],
            12,
            9,
            16,
            12,
          ],
          textColor: _hex(MiBusColors.onBus),
          textAllowOverlap: true,
          textIgnorePlacement: true,
        ),
        minzoom: 12,
        enableInteraction: false,
      );
    } on PlatformException {
      return;
    }
    if (!mounted || !identical(controller, _controller)) return;
    _layersReady = true;
    _scheduleUpdate();
  }

  void _scheduleUpdate() {
    if (!_layersReady) return;
    if (_pushing) {
      _dirty = true;
      return;
    }
    unawaited(_pushBuses());
  }

  Future<void> _pushBuses() async {
    _pushing = true;
    try {
      do {
        _dirty = false;
        final controller = _controller;
        if (controller == null || !_layersReady) return;
        await controller.setGeoJsonSource(
          _sourceId,
          busesToGeoJson(widget.buses),
        );
      } while (_dirty && mounted);
    } on PlatformException {
      return;
    } finally {
      _pushing = false;
    }
  }
}

String _hex(Color color) =>
    '#${(color.toARGB32() & 0xFFFFFF).toRadixString(16).padLeft(6, '0')}';

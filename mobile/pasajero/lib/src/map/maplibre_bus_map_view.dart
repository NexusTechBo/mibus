import 'dart:async';

import 'package:flutter/foundation.dart';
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
    GeoPoint? userLocation,
    MapRoute? route,
    MapFocus? focus,
    ValueChanged<GeoPoint>? onLongPress,
    ValueChanged<GeoPoint>? onCameraIdle,
  }) => MapLibreBusMap(
    key: key,
    config: config,
    buses: buses,
    userLocation: userLocation,
    route: route,
    focus: focus,
    onLongPress: onLongPress,
    onCameraIdle: onCameraIdle,
  );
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
  const MapLibreBusMap({
    super.key,
    required this.config,
    required this.buses,
    this.userLocation,
    this.route,
    this.focus,
    this.onLongPress,
    this.onCameraIdle,
  });

  final BusMapConfig config;

  final List<MapBus> buses;

  final GeoPoint? userLocation;

  final MapRoute? route;

  final MapFocus? focus;

  final ValueChanged<GeoPoint>? onLongPress;

  final ValueChanged<GeoPoint>? onCameraIdle;

  @override
  State<MapLibreBusMap> createState() => _MapLibreBusMapState();
}

enum _Source { buses, user, route }

class _MapLibreBusMapState extends State<MapLibreBusMap> {
  static const String _busSource = 'mibus-buses';
  static const String _userSource = 'mibus-user';
  static const String _routeSource = 'mibus-route';

  MapLibreMapController? _controller;
  bool _layersReady = false;
  bool _pushing = false;
  final Set<_Source> _dirty = {};
  int? _appliedFocus;

  @override
  void didUpdateWidget(MapLibreBusMap oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!listEquals(oldWidget.buses, widget.buses)) _schedule(_Source.buses);
    if (oldWidget.userLocation != widget.userLocation) {
      _schedule(_Source.user);
    }
    if (oldWidget.route != widget.route) _schedule(_Source.route);
    if (oldWidget.focus?.revision != widget.focus?.revision) {
      unawaited(_applyFocus());
    }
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
      onStyleLoadedCallback: () => unawaited(_addLayers()),
      onMapLongClick: widget.onLongPress == null
          ? null
          : (_, coordinates) => widget.onLongPress?.call((
              lat: coordinates.latitude,
              lng: coordinates.longitude,
            )),
      onCameraIdle: widget.onCameraIdle == null
          ? null
          : () => unawaited(_reportCenter()),
    );
  }

  Future<void> _reportCenter() async {
    final controller = _controller;
    final callback = widget.onCameraIdle;
    if (controller == null || callback == null) return;
    try {
      final region = await controller.getVisibleRegion();
      if (!mounted) return;
      callback((
        lat: (region.southwest.latitude + region.northeast.latitude) / 2,
        lng: (region.southwest.longitude + region.northeast.longitude) / 2,
      ));
    } on PlatformException {
      return;
    }
  }

  Future<void> _addLayers() async {
    final controller = _controller;
    if (controller == null) return;
    _layersReady = false;
    try {
      await controller.addGeoJsonSource(
        _routeSource,
        routeToGeoJson(widget.route),
      );
      await controller.addLineLayer(
        _routeSource,
        'mibus-route-line',
        const LineLayerProperties(
          lineColor: ['get', 'color'],
          lineWidth: [
            'interpolate',
            ['linear'],
            ['zoom'],
            11,
            3,
            16,
            6,
          ],
          lineOpacity: 0.85,
          lineCap: 'round',
          lineJoin: 'round',
        ),
        enableInteraction: false,
      );
      await controller.addGeoJsonSource(
        _userSource,
        pointToGeoJson(widget.userLocation),
      );
      await controller.addCircleLayer(
        _userSource,
        'mibus-user-halo',
        CircleLayerProperties(
          circleRadius: 18,
          circleColor: colorToHex(MiBusColors.userLocation),
          circleOpacity: 0.15,
        ),
        enableInteraction: false,
      );
      await controller.addCircleLayer(
        _userSource,
        'mibus-user-dot',
        CircleLayerProperties(
          circleRadius: 7,
          circleColor: colorToHex(MiBusColors.userLocation),
          circleStrokeColor: '#ffffff',
          circleStrokeWidth: 3,
        ),
        enableInteraction: false,
      );
      await controller.addGeoJsonSource(
        _busSource,
        busesToGeoJson(widget.buses),
      );
      await controller.addCircleLayer(
        _busSource,
        'mibus-buses-circle',
        CircleLayerProperties(
          circleRadius: const [
            'interpolate',
            ['linear'],
            ['zoom'],
            11,
            7,
            13,
            10,
            16,
            14,
          ],
          circleColor: [
            'case',
            ['get', 'stale'],
            colorToHex(MiBusColors.muted),
            ['get', 'color'],
          ],
          circleStrokeColor: '#ffffff',
          circleStrokeWidth: 2,
        ),
        enableInteraction: false,
      );
      await controller.addSymbolLayer(
        _busSource,
        'mibus-buses-label',
        const SymbolLayerProperties(
          textField: ['get', 'label'],
          textFont: [mapLabelFont],
          textSize: [
            'interpolate',
            ['linear'],
            ['zoom'],
            12,
            9,
            16,
            12,
          ],
          textColor: ['get', 'textColor'],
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
    _dirty.addAll(_Source.values);
    _flush();
    _appliedFocus = null;
    await _applyFocus();
  }

  Future<void> _applyFocus() async {
    final controller = _controller;
    final focus = widget.focus;
    if (controller == null || focus == null || !_layersReady) return;
    if (_appliedFocus == focus.revision) return;
    _appliedFocus = focus.revision;
    final center = focus.center;
    final southwest = focus.southwest;
    final northeast = focus.northeast;
    final CameraUpdate update;
    if (center != null) {
      update = CameraUpdate.newLatLngZoom(
        LatLng(center.lat, center.lng),
        focus.zoom ?? 15,
      );
    } else if (southwest != null && northeast != null) {
      update = CameraUpdate.newLatLngBounds(
        LatLngBounds(
          southwest: LatLng(southwest.lat, southwest.lng),
          northeast: LatLng(northeast.lat, northeast.lng),
        ),
        left: 40,
        top: 40,
        right: 40,
        bottom: 40,
      );
    } else {
      return;
    }
    try {
      await controller.animateCamera(update);
    } on PlatformException {
      return;
    }
  }

  void _schedule(_Source source) {
    _dirty.add(source);
    _flush();
  }

  void _flush() {
    if (!_layersReady || _pushing) return;
    unawaited(_push());
  }

  Future<void> _push() async {
    _pushing = true;
    try {
      while (_dirty.isNotEmpty && mounted) {
        final controller = _controller;
        if (controller == null || !_layersReady) return;
        final source = _dirty.first;
        _dirty.remove(source);
        switch (source) {
          case _Source.buses:
            await controller.setGeoJsonSource(
              _busSource,
              busesToGeoJson(widget.buses),
            );
          case _Source.user:
            await controller.setGeoJsonSource(
              _userSource,
              pointToGeoJson(widget.userLocation),
            );
          case _Source.route:
            await controller.setGeoJsonSource(
              _routeSource,
              routeToGeoJson(widget.route),
            );
        }
      }
    } on PlatformException {
      return;
    } finally {
      _pushing = false;
    }
  }
}

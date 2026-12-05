import 'dart:ui';

import '../realtime/occupancy.dart';

abstract final class MiBusColors {
  static const Color primary = Color(0xFF0E6B55);
  static const Color primaryDark = Color(0xFF0A4F3F);
  static const Color primarySoft = Color(0xFFE3F1EC);
  static const Color bus = Color(0xFFF2B01E);
  static const Color onBus = Color(0xFF3A2A00);
  static const Color ink = Color(0xFF0F1A17);
  static const Color muted = Color(0xFF5A6662);
  static const Color label = Color(0xFF42504B);
  static const Color background = Color(0xFFF4F6F5);
  static const Color surface = Color(0xFFFFFFFF);
  static const Color border = Color(0xFFDDE3E0);
  static const Color borderInput = Color(0xFFCBD3CF);
  static const Color divider = Color(0xFFEEF1EF);
  static const Color userLocation = Color(0xFF2563EB);

  static const Color dangerBackground = Color(0xFFFDE7E5);
  static const Color dangerText = Color(0xFFA11A10);
  static const Color dangerBorder = Color(0xFFF3B8B2);
  static const Color warningBackground = Color(0xFFFCEFD2);
  static const Color warningText = Color(0xFF7A4F00);
  static const Color success = Color(0xFF16A34A);
  static const Color successText = Color(0xFF17603C);
}

final class OccupancyColors {
  const OccupancyColors({
    required this.background,
    required this.text,
    required this.accent,
  });

  factory OccupancyColors.of(Occupancy occupancy) => switch (occupancy) {
    Occupancy.empty => empty,
    Occupancy.seats => seats,
    Occupancy.full => full,
  };

  static const empty = OccupancyColors(
    background: Color(0xFFE2F3E9),
    text: Color(0xFF17603C),
    accent: Color(0xFF2F9E63),
  );

  static const seats = OccupancyColors(
    background: Color(0xFFFCEFD2),
    text: Color(0xFF7A4F00),
    accent: Color(0xFFC98A12),
  );

  static const full = OccupancyColors(
    background: Color(0xFFFDE7E5),
    text: Color(0xFFA11A10),
    accent: Color(0xFFD9443A),
  );

  final Color background;

  final Color text;

  final Color accent;
}

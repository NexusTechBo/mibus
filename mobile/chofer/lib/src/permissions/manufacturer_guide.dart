enum ManufacturerFamily {
  xiaomi,
  samsung,
  transsion,
  motorola,
  huawei,
  other;

  static ManufacturerFamily fromManufacturer(String? manufacturer) {
    final name = manufacturer?.trim().toLowerCase() ?? '';
    bool matches(List<String> brands) => brands.any(name.contains);
    if (matches(const ['xiaomi', 'redmi', 'poco'])) return xiaomi;
    if (matches(const ['samsung'])) return samsung;
    if (matches(const ['tecno', 'infinix', 'itel', 'transsion'])) {
      return transsion;
    }
    if (matches(const ['motorola', 'moto'])) return motorola;
    if (matches(const ['huawei', 'honor'])) return huawei;
    return other;
  }
}

final class ManufacturerGuide {
  const ManufacturerGuide({
    required this.family,
    required this.brand,
    required this.steps,
  });

  factory ManufacturerGuide.forManufacturer(String? manufacturer) {
    final family = ManufacturerFamily.fromManufacturer(manufacturer);
    return ManufacturerGuide(
      family: family,
      brand: _brands[family],
      steps: _steps[family]!,
    );
  }

  final ManufacturerFamily family;

  final String? brand;

  final List<String> steps;

  String get title => brand == null
      ? 'Ajustes de batería del celular'
      : 'Ajustes de tu celular $brand';

  static const Map<ManufacturerFamily, String?> _brands = {
    ManufacturerFamily.xiaomi: 'Xiaomi',
    ManufacturerFamily.samsung: 'Samsung',
    ManufacturerFamily.transsion: 'Tecno, Infinix o itel',
    ManufacturerFamily.motorola: 'Motorola',
    ManufacturerFamily.huawei: 'Huawei u Honor',
    ManufacturerFamily.other: null,
  };

  static const Map<ManufacturerFamily, List<String>> _steps = {
    ManufacturerFamily.xiaomi: [
      'En los ajustes de MiBus activa «Inicio automático».',
      'En «Ahorro de batería» elige «Sin restricciones».',
      'En la pantalla de apps recientes deja presionada la tarjeta de MiBus '
          'y toca el candado.',
    ],
    ManufacturerFamily.samsung: [
      'En los ajustes de MiBus entra a «Batería» y elige «Sin restricciones».',
      'En Ajustes → Batería → «Límites de uso en segundo plano» agrega MiBus '
          'a «Apps nunca en suspensión».',
    ],
    ManufacturerFamily.transsion: [
      'Abre «Phone Master» → «Inicio automático» y permite MiBus.',
      'En los ajustes de MiBus entra a «Batería» y permite que funcione en '
          'segundo plano.',
      'En la pantalla de apps recientes baja la tarjeta de MiBus para '
          'bloquearla con el candado.',
    ],
    ManufacturerFamily.motorola: [
      'En los ajustes de MiBus entra a «Batería» y elige «Sin restricciones».',
      'En «Datos móviles» permite el uso de datos en segundo plano.',
    ],
    ManufacturerFamily.huawei: [
      'En Ajustes → Batería → «Inicio de apps» busca MiBus y desactiva '
          '«Administrar automáticamente».',
      'Deja activados «Inicio automático», «Inicio secundario» y «Ejecutar '
          'en segundo plano».',
    ],
    ManufacturerFamily.other: [
      'En los ajustes de MiBus entra a «Batería» y elige «Sin restricciones» '
          'o «No optimizar».',
      'Si tu celular tiene una app para limpiar memoria o ahorrar batería, '
          'deja a MiBus fuera de la limpieza.',
    ],
  };
}

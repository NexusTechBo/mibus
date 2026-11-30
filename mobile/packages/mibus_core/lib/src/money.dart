/// Formats an amount in [cents] of boliviano as text for the UI (es-BO).
///
/// Amounts are stored and transported in cents as `int` (`300` is
/// Bs 3,00). The result uses a comma as decimal separator, a dot as
/// thousands separator and always two decimals:
///
/// ```dart
/// formatBs(300); // 'Bs 3,00'
/// formatBs(50); // 'Bs 0,50'
/// formatBs(123456); // 'Bs 1.234,56'
/// formatBs(-300); // '-Bs 3,00'
/// ```
///
/// Negative amounts put the minus sign before the currency symbol
/// (`-Bs 3,00`), so the sign stays visible at the start of the text.
String formatBs(int cents) {
  final sign = cents < 0 ? '-' : '';
  // Work with the magnitude as a string to avoid overflow on `int.abs()`
  // with the minimum 64-bit value.
  final digits = cents.toString().replaceFirst('-', '').padLeft(3, '0');
  final integerPart = digits.substring(0, digits.length - 2);
  final decimalPart = digits.substring(digits.length - 2);
  return '${sign}Bs ${_groupThousands(integerPart)},$decimalPart';
}

/// Inserts a dot every three digits, counting from the right.
String _groupThousands(String digits) {
  final buffer = StringBuffer();
  for (var i = 0; i < digits.length; i++) {
    if (i > 0 && (digits.length - i) % 3 == 0) buffer.write('.');
    buffer.write(digits[i]);
  }
  return buffer.toString();
}

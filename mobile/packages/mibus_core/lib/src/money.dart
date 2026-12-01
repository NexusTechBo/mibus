String formatBs(int cents) {
  final sign = cents < 0 ? '-' : '';
  final digits = cents.toString().replaceFirst('-', '').padLeft(3, '0');
  final integerPart = digits.substring(0, digits.length - 2);
  final decimalPart = digits.substring(digits.length - 2);
  return '${sign}Bs ${_groupThousands(integerPart)},$decimalPart';
}

String _groupThousands(String digits) {
  final buffer = StringBuffer();
  for (var i = 0; i < digits.length; i++) {
    if (i > 0 && (digits.length - i) % 3 == 0) buffer.write('.');
    buffer.write(digits[i]);
  }
  return buffer.toString();
}

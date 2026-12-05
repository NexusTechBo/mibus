import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../app/theme.dart';

class PinDots extends StatelessWidget {
  const PinDots({super.key, required this.length, required this.filled});

  final int length;

  final int filled;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      label: 'PIN: $filled de $length dígitos',
      excludeSemantics: true,
      child: Row(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          for (var i = 0; i < length; i++)
            Container(
              key: ValueKey('pin-dot-$i'),
              width: 22,
              height: 22,
              margin: const EdgeInsets.symmetric(horizontal: 8),
              decoration: BoxDecoration(
                shape: BoxShape.circle,
                color: i < filled ? MiBusColors.ink : MiBusColors.surface,
                border: Border.all(
                  color: i < filled ? MiBusColors.ink : MiBusColors.borderInput,
                  width: 2,
                ),
              ),
            ),
        ],
      ),
    );
  }
}

class PinPad extends StatelessWidget {
  const PinPad({
    super.key,
    required this.onDigit,
    required this.onBackspace,
    this.enabled = true,
  });

  final ValueChanged<String> onDigit;

  final VoidCallback onBackspace;

  final bool enabled;

  @override
  Widget build(BuildContext context) {
    const rows = [
      ['1', '2', '3'],
      ['4', '5', '6'],
      ['7', '8', '9'],
    ];
    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        for (final row in rows)
          _KeyRow(
            children: [
              for (final digit in row)
                _DigitKey(
                  digit: digit,
                  onPressed: enabled ? () => onDigit(digit) : null,
                ),
            ],
          ),
        _KeyRow(
          children: [
            const SizedBox.shrink(),
            _DigitKey(
              digit: '0',
              onPressed: enabled ? () => onDigit('0') : null,
            ),
            _PadKey(
              key: const ValueKey('pin-backspace'),
              semanticsLabel: 'Borrar',
              onPressed: enabled ? onBackspace : null,
              child: const Icon(Icons.backspace_outlined, size: 28),
            ),
          ],
        ),
      ],
    );
  }
}

class _KeyRow extends StatelessWidget {
  const _KeyRow({required this.children});

  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Row(
        children: [
          for (var i = 0; i < children.length; i++) ...[
            if (i > 0) const SizedBox(width: 10),
            Expanded(
              child: SizedBox(
                height: ChoferSizes.keypadKey,
                child: children[i],
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class _DigitKey extends StatelessWidget {
  const _DigitKey({required this.digit, required this.onPressed});

  final String digit;

  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    return _PadKey(
      key: ValueKey('pin-key-$digit'),
      semanticsLabel: digit,
      onPressed: onPressed,
      child: Text(
        digit,
        style: const TextStyle(fontSize: 28, fontWeight: FontWeight.w600),
      ),
    );
  }
}

class _PadKey extends StatelessWidget {
  const _PadKey({
    super.key,
    required this.semanticsLabel,
    required this.onPressed,
    required this.child,
  });

  final String semanticsLabel;

  final VoidCallback? onPressed;

  final Widget child;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      button: true,
      label: semanticsLabel,
      excludeSemantics: true,
      child: OutlinedButton(
        onPressed: onPressed,
        style: OutlinedButton.styleFrom(
          foregroundColor: MiBusColors.ink,
          padding: EdgeInsets.zero,
          minimumSize: const Size.fromHeight(ChoferSizes.keypadKey),
        ),
        child: child,
      ),
    );
  }
}

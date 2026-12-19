import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../app/routes.dart';
import '../app/theme.dart';
import '../app/widgets.dart';
import 'auth_controller.dart';
import 'auth_repository.dart';
import 'login_controller.dart';
import 'pin_pad.dart';

const int pinLength = 6;

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final _ci = TextEditingController();
  String _pin = '';

  @override
  void initState() {
    super.initState();
    _ci.addListener(_onChanged);
  }

  @override
  void dispose() {
    _ci.dispose();
    super.dispose();
  }

  void _onChanged() {
    ref.read(loginControllerProvider.notifier).clearError();
    setState(() {});
  }

  void _addDigit(String digit) {
    if (_pin.length >= pinLength) return;
    ref.read(loginControllerProvider.notifier).clearError();
    setState(() => _pin += digit);
  }

  void _backspace() {
    if (_pin.isEmpty) return;
    setState(() => _pin = _pin.substring(0, _pin.length - 1));
  }

  void _pickRecent(RecentDriver driver) {
    _ci.text = driver.ci;
    setState(() => _pin = '');
  }

  bool get _canSubmit =>
      normalizeCi(_ci.text).isNotEmpty && _pin.length == pinLength;

  Future<void> _submit() async {
    FocusScope.of(context).unfocus();
    final result = await ref
        .read(loginControllerProvider.notifier)
        .submit(ci: _ci.text, pin: _pin);
    if (!mounted || result == null) return;
    switch (result) {
      case LoginNeedsTenant():
        setState(() => _pin = '');
        context.go(AppRoutes.tenant);
      case LoginFailed():
        setState(() => _pin = '');
      case LoginSucceeded():
        break;
    }
  }

  @override
  Widget build(BuildContext context) {
    final form = ref.watch(loginControllerProvider);
    final auth = ref.watch(authControllerProvider);
    final recent = ref.watch(recentDriversProvider);
    final notice = auth is SignedOut ? auth.notice : null;
    final textTheme = Theme.of(context).textTheme;
    return Scaffold(
      body: SafeArea(
        child: CustomScrollView(
          slivers: [
            SliverFillRemaining(
              hasScrollBody: false,
              child: Padding(
                padding: const EdgeInsets.fromLTRB(20, 24, 20, 24),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Text('MiBus Chofer', style: textTheme.headlineMedium),
                    const SizedBox(height: 4),
                    Text(
                      'Ingresa con tu CI y el PIN que te dio la central.',
                      style: textTheme.bodyLarge?.copyWith(
                        color: MiBusColors.muted,
                      ),
                    ),
                    if (notice != null) ...[
                      const SizedBox(height: 16),
                      MessageBanner(message: notice, tone: BannerTone.warning),
                    ],
                    if (recent.isNotEmpty) ...[
                      const SizedBox(height: 20),
                      Text(
                        'Usados en este celular',
                        style: textTheme.labelLarge,
                      ),
                      const SizedBox(height: 8),
                      for (final driver in recent)
                        Padding(
                          padding: const EdgeInsets.only(bottom: 8),
                          child: _RecentDriverTile(
                            driver: driver,
                            selected: normalizeCi(_ci.text) == driver.ci,
                            onTap: form.busy ? null : () => _pickRecent(driver),
                          ),
                        ),
                    ],
                    const SizedBox(height: 20),
                    TextField(
                      key: const ValueKey('login-ci'),
                      controller: _ci,
                      enabled: !form.busy,
                      textCapitalization: TextCapitalization.characters,
                      keyboardType: TextInputType.text,
                      textInputAction: TextInputAction.done,
                      autocorrect: false,
                      enableSuggestions: false,
                      style: const TextStyle(
                        fontSize: 22,
                        fontWeight: FontWeight.w600,
                      ),
                      decoration: const InputDecoration(
                        labelText: 'CI',
                        hintText: 'Ej.: 7000001',
                      ),
                      onSubmitted: (_) => FocusScope.of(context).unfocus(),
                    ),
                    const Spacer(),
                    const SizedBox(height: 20),
                    Text('PIN', style: textTheme.labelLarge),
                    const SizedBox(height: 10),
                    PinDots(length: pinLength, filled: _pin.length),
                    const SizedBox(height: 14),
                    PinPad(
                      enabled: !form.busy,
                      onDigit: _addDigit,
                      onBackspace: _backspace,
                    ),
                    if (form.error case final error?) ...[
                      const SizedBox(height: 12),
                      MessageBanner(message: error),
                    ],
                    const SizedBox(height: 16),
                    PrimaryActionButton(
                      key: const ValueKey('login-submit'),
                      label: 'Ingresar',
                      busy: form.busy,
                      onPressed: _canSubmit ? _submit : null,
                    ),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _RecentDriverTile extends StatelessWidget {
  const _RecentDriverTile({
    required this.driver,
    required this.selected,
    required this.onTap,
  });

  final RecentDriver driver;

  final bool selected;

  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    return Material(
      color: selected ? MiBusColors.primarySoft : MiBusColors.surface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(14),
        side: BorderSide(
          color: selected ? MiBusColors.primary : MiBusColors.border,
          width: selected ? 2 : 1,
        ),
      ),
      child: InkWell(
        borderRadius: BorderRadius.circular(14),
        onTap: onTap,
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: ChoferSizes.minTouch),
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
            child: Row(
              children: [
                const Icon(Icons.person_outline, size: 28),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      Text(
                        driver.name,
                        style: const TextStyle(
                          fontSize: 17,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                      Text(
                        'CI ${driver.ci}',
                        style: const TextStyle(
                          fontSize: 15,
                          color: MiBusColors.muted,
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../providers/teams_provider.dart';

/// One change at a time on a teams screen: [busy] while it is being sent, the
/// server's reason when it refuses.
mixin BusyWrites<T extends ConsumerStatefulWidget> on ConsumerState<T> {
  /// Every button that changes something waits while this is true.
  bool busy = false;

  /// Someone else may have changed it: show it as the server has it now.
  void onRefused() => ref.invalidate(adminTeamsProvider);

  Future<void> write(Future<void> Function() change) async {
    if (busy) return;
    setState(() => busy = true);
    try {
      await change();
    } catch (e) {
      if (mounted) {
        AppSnackBar.showError(context, message: userMessage(e));
        onRefused();
      }
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }
}

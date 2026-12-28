import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/connected_apps/providers/connected_apps_provider.dart';

import 'fakes.dart';

/// TC-REP-R85-01 (app part): one person's connections are never shown to the
/// next person on the same device.
void main() {
  late FakeAuth auth;
  late FakeRepository repository;
  late ProviderContainer container;

  setUp(() {
    auth = FakeAuth();
    repository = FakeRepository()..apps = [app(1, 'Claude Code')];
    container = ProviderContainer(
      overrides: [
        authStateProvider.overrideWith((ref) => auth),
        connectedAppsRepositoryProvider.overrideWithValue(repository),
      ],
    );
    addTearDown(container.dispose);
  });

  test('TC-REP-R85-01 the next person gets their own list, and has none of '
      'the last one while it loads', () async {
    final mine = container.listen(connectedAppsProvider, (_, _) {});
    final all = container.listen(everyonesAppsProvider, (_, _) {});
    addTearDown(mine.close);
    addTearDown(all.close);
    await container.read(connectedAppsProvider.future);
    await container.read(everyonesAppsProvider.future);

    repository.apps = [app(2, 'ChatGPT')];
    auth.enter(2);
    await container.pump();

    expect(container.read(connectedAppsProvider).asData, isNull);
    expect(container.read(everyonesAppsProvider).asData, isNull);
    final next = await container.read(connectedAppsProvider.future);
    expect(next.apps.single.app, 'ChatGPT');
  });
}

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../repositories/parent_links_repository.dart';

/// The repository, as a provider so a test can stand in for the network.
final parentLinksRepositoryProvider = Provider<ParentLinksRepository>(
  (ref) => ParentLinksRepository(),
);

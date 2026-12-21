import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/missing_details.dart';
import '../repositories/missing_details_repository.dart';

/// The classes with a missing start date, language or city.
final missingDetailsProvider =
    FutureProvider.autoDispose<List<MissingDetailsClass>>(
      (ref) => MissingDetailsRepository().getClasses(),
      retry: (retryCount, error) => null,
    );

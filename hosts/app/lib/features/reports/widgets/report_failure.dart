import '../../../core/network/api_client.dart';

/// What a report screen says when its report did not load: the server's own
/// words when it refused the period (too long), otherwise [fallback].
String reportFailure(
  Object error, {
  String fallback = 'The report could not be loaded.',
}) =>
    error is ApiException && error.statusCode == 422 ? error.message : fallback;

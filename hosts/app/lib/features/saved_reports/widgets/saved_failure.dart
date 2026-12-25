import 'package:flutter/material.dart';

import '../../../core/network/api_client.dart';

/// Refusals the server explains in words meant for the reader. Asking again
/// gets the same answer.
const _refusals = {403, 404, 422};

/// Failures that may pass: no connection, a timeout, a report not ready in time.
const _passing = {0, 408, 503};

/// The server's words for a failure it explains, otherwise [fallback].
String savedFailureText(Object error, String fallback) =>
    error is ApiException &&
        (_refusals.contains(error.statusCode) ||
            _passing.contains(error.statusCode))
    ? error.message
    : fallback;

/// Why something did not load, with Try again unless the server refused it.
class SavedFailure extends StatelessWidget {
  const SavedFailure({
    super.key,
    required this.error,
    required this.fallback,
    required this.onRetry,
  });

  final Object error;
  final String fallback;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final failure = error;
    final refused =
        failure is ApiException && _refusals.contains(failure.statusCode);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(savedFailureText(failure, fallback)),
        if (!refused) ...[
          const SizedBox(height: 12),
          ElevatedButton(onPressed: onRetry, child: const Text('Try again')),
        ],
      ],
    );
  }
}

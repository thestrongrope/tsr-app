/// Where a feedback item stands (#459). The server works it out.
enum FeedbackState {
  received('received', 'Received'),
  inProgress('in_progress', 'In progress'),
  closed('closed', 'Closed');

  const FeedbackState(this.wire, this.label);

  final String wire;
  final String label;

  /// Null when the server sends none, or one this app does not know.
  static FeedbackState? fromWire(Object? value) {
    for (final state in values) {
      if (state.wire == value) return state;
    }
    return null;
  }
}

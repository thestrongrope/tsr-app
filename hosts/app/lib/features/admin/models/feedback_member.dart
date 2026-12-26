/// A member a request can be recorded for (#460).
class FeedbackMember {
  const FeedbackMember({required this.token, required this.name});

  final int token;
  final String name;

  /// Two members can share a name, so the number always stands with it.
  String get displayName =>
      '${name.trim().isEmpty ? 'No name' : name.trim()} ($token)';

  factory FeedbackMember.fromJson(Map<String, dynamic> json) => FeedbackMember(
    token: json['token'] as int,
    name: json['name'] as String? ?? '',
  );
}

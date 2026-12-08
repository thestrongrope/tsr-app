/// The server's answer to `POST /classes/join`. [success] is false for "You
/// are already enrolled in this class"; either way [message] is for the member.
class JoinResult {
  const JoinResult({required this.success, required this.message});

  final bool success;
  final String message;

  factory JoinResult.fromJson(Map<String, dynamic> json) => JoinResult(
    success: json['success'] == true,
    message: (json['message'] as String?) ?? '',
  );
}

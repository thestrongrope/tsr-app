// `GET /admin/parent-links` (GRD-R20): the parent-child links of every member
// the caller may manage, a page at a time. Shapes:
// domains/membership/spec/api.yaml. The dates arrive as `Y-m-d H:i:s` UTC text
// and are shown as sent, as the web page does.

String? _textOrNull(Object? value) =>
    value is String && value.isNotEmpty ? value : null;

class ParentLink {
  const ParentLink({
    required this.id,
    required this.parentToken,
    required this.parentName,
    required this.childToken,
    required this.childName,
    required this.childGender,
    required this.relationship,
    required this.status,
    required this.source,
    required this.createdAt,
    required this.createdByName,
    required this.revokedAt,
    required this.revokedByName,
  });

  final int id;
  final int? parentToken;
  final String? parentName;
  final int childToken;
  final String? childName;

  /// 1 gents, 2 ladies, else 0.
  final int childGender;
  final String? relationship;
  final String status;
  final String source;
  final String createdAt;
  final String? createdByName;
  final String? revokedAt;
  final String? revokedByName;

  bool get isActive => status == 'active';

  factory ParentLink.fromJson(Map<String, dynamic> json) => ParentLink(
    id: json['id'] as int,
    parentToken: json['parent_token'] as int?,
    parentName: _textOrNull(json['parent_name']),
    childToken: json['child_token'] as int,
    childName: _textOrNull(json['child_name']),
    childGender: json['child_gender'] as int? ?? 0,
    relationship: _textOrNull(json['relationship']),
    status: json['status'] as String? ?? '',
    source: json['source'] as String? ?? '',
    createdAt: json['created_at'] as String? ?? '',
    createdByName: _textOrNull(json['created_by_name']),
    revokedAt: _textOrNull(json['revoked_at']),
    revokedByName: _textOrNull(json['revoked_by_name']),
  );
}

class ParentLinksPage {
  const ParentLinksPage({
    required this.total,
    required this.page,
    required this.pageSize,
    required this.items,
  });

  final int total;
  final int page;
  final int pageSize;
  final List<ParentLink> items;

  bool get hasMore => page * pageSize < total;

  factory ParentLinksPage.fromJson(Object? json) {
    if (json is! Map<String, dynamic> ||
        json['items'] is! List ||
        json['total'] is! int) {
      throw const FormatException('Unexpected parent links response');
    }
    return ParentLinksPage(
      total: json['total'] as int,
      page: json['page'] as int? ?? 1,
      pageSize: json['pageSize'] as int? ?? 50,
      items: (json['items'] as List)
          .map((e) => ParentLink.fromJson(e as Map<String, dynamic>))
          .toList(),
    );
  }
}

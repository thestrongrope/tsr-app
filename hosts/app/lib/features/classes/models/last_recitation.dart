/// Where a class's recitation stopped: the surah (named) and verse of its
/// latest conducted session that records a surah. Shown for reference only.
class LastRecitation {
  final int surah;
  final String? surahName;
  final int? verse;

  const LastRecitation({required this.surah, this.surahName, this.verse});

  /// Null when the server sent none (no conducted session records a surah, the
  /// caller may not conduct the class, or the server predates the field).
  static LastRecitation? fromJson(dynamic json) {
    if (json is! Map) return null;
    final surah = (json['surah'] as num?)?.toInt();
    if (surah == null) return null;
    final name = (json['surahName'] as String?)?.trim();
    return LastRecitation(
      surah: surah,
      surahName: (name == null || name.isEmpty) ? null : name,
      verse: (json['verse'] as num?)?.toInt(),
    );
  }

  /// "Last recited: Al-Baqara, verse 5"; the surah's number stands in for a
  /// missing name, and the verse is left out when none was recorded.
  String get text {
    final name = surahName ?? 'Surah $surah';
    return verse == null
        ? 'Last recited: $name'
        : 'Last recited: $name, verse $verse';
  }

  @override
  bool operator ==(Object other) =>
      other is LastRecitation &&
      other.surah == surah &&
      other.surahName == surahName &&
      other.verse == verse;

  @override
  int get hashCode => Object.hash(surah, surahName, verse);
}

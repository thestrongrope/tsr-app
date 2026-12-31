/// One how-to video, as `GET /video-guides` sends it.
class VideoGuide {
  const VideoGuide({
    required this.title,
    required this.description,
    required this.url,
  });

  factory VideoGuide.fromJson(Object? json) {
    if (json case {
      'title': final String title,
      'description': final String description,
      'url': final String url,
    } when Uri.tryParse(url)?.scheme == 'https') {
      return VideoGuide(title: title, description: description, url: url);
    }
    throw const FormatException('video guide: unexpected entry');
  }

  static List<VideoGuide> listFromJson(Object? json) {
    if (json is List<dynamic>) {
      return [for (final entry in json) VideoGuide.fromJson(entry)];
    }
    throw const FormatException('video guides: no list');
  }

  final String title;
  final String description;
  final String url;
}

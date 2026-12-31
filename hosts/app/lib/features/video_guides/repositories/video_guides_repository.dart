import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/video_guide.dart';

class VideoGuidesRepository {
  VideoGuidesRepository({ApiClient? apiClient}) : _given = apiClient;

  final ApiClient? _given;

  /// The guides the server lists for the signed-in member.
  Future<List<VideoGuide>> mine() async => VideoGuide.listFromJson(
    await (_given ?? ApiClient()).get<dynamic>(
      AppConstants.videoGuidesEndpoint,
    ),
  );
}

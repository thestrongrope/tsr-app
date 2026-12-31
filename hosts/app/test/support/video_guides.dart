import 'package:the_strong_rope/features/video_guides/models/video_guide.dart';
import 'package:the_strong_rope/features/video_guides/repositories/video_guides_repository.dart';

const classFormsGuide = VideoGuide(
  title: 'How to fill class forms',
  description: 'Filling in the class form after a class.',
  url: 'https://content.example.invalid/forms.mp4',
);

const mcqGuide = VideoGuide(
  title: 'How to conduct MCQs',
  description: 'Running an MCQ with your class.',
  url: 'https://content.example.invalid/mcq.mp4',
);

/// Answers [guides], or throws while [down].
class FakeVideoGuides extends VideoGuidesRepository {
  FakeVideoGuides([this.guides = const []]);

  List<VideoGuide> guides;
  bool down = false;
  int asked = 0;

  @override
  Future<List<VideoGuide>> mine() async {
    asked++;
    if (down) throw Exception('down');
    return guides;
  }
}

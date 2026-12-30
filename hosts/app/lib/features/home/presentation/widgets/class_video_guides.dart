import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../../core/constants/app_constants.dart';

/// The how-to videos the web's index shows above "Classes (Conducting)": how to
/// fill the class forms, and how to conduct MCQs; and, for a class admin or a
/// super admin, the tour of what a class admin can do. All open outside the
/// app. The caller decides whether to show them.
class ClassVideoGuides extends StatelessWidget {
  const ClassVideoGuides({
    super.key,
    this.launch = openInBrowser,
    this.showClassAdminTour = false,
  });

  /// True for a member who is class admin of a class, and for a super admin.
  final bool showClassAdminTour;

  /// Opens a URL outside the app; false when it could not be opened.
  final Future<bool> Function(Uri) launch;

  static Future<bool> openInBrowser(Uri uri) =>
      launchUrl(uri, mode: LaunchMode.externalApplication);

  @override
  Widget build(BuildContext context) {
    return Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        _VideoButton(
          label: 'How to fill class forms (Video)',
          url: AppConstants.classFormsVideoUrl,
          launch: launch,
        ),
        _VideoButton(
          label: 'How to conduct MCQs (Video)',
          url: AppConstants.mcqVideoUrl,
          launch: launch,
        ),
        if (showClassAdminTour)
          _VideoButton(
            label: 'Class admin tour (Video)',
            url: AppConstants.classAdminTourVideoUrl,
            launch: launch,
          ),
      ],
    );
  }
}

class _VideoButton extends StatelessWidget {
  const _VideoButton({
    required this.label,
    required this.url,
    required this.launch,
  });

  final String label;
  final String url;
  final Future<bool> Function(Uri) launch;

  Future<void> _open(BuildContext context) async {
    final messenger = ScaffoldMessenger.of(context);
    if (!await launch(Uri.parse(url))) {
      messenger.showSnackBar(
        const SnackBar(content: Text("Couldn't open the video.")),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    return OutlinedButton.icon(
      onPressed: () => _open(context),
      icon: const Icon(Icons.play_circle_outline_rounded, size: 18),
      label: Text(label),
    );
  }
}

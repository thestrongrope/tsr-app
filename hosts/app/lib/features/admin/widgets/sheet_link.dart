import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

/// Opens a URL outside the app; false when it could not be opened. Screens
/// take it as a parameter so a test can record the address instead.
typedef OpenUrl = Future<bool> Function(Uri uri);

Future<bool> openInBrowser(Uri uri) =>
    launchUrl(uri, mode: LaunchMode.externalApplication);

/// The address of a Google Sheet, as the PHP admin pages linked it. The id is
/// encoded as one path segment.
Uri googleSheetUri(String sheetId) => Uri(
  scheme: 'https',
  host: 'docs.google.com',
  pathSegments: ['spreadsheets', 'd', sheetId, 'edit'],
  fragment: 'gid=0',
);

/// A link to a Google Sheet, opened outside the app. A caller draws it only
/// for a sheet that is configured.
class SheetLink extends StatelessWidget {
  const SheetLink({
    super.key,
    required this.label,
    required this.sheetId,
    required this.open,
  });

  final String label;
  final String sheetId;
  final OpenUrl open;

  @override
  Widget build(BuildContext context) {
    return TextButton.icon(
      onPressed: () => open(googleSheetUri(sheetId)),
      icon: const Icon(Icons.open_in_new, size: 18),
      label: Text(label),
    );
  }
}

import 'dart:typed_data';

import 'package:file_selector/file_selector.dart';
import 'package:flutter/material.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../../../core/utils/user_message.dart';
import '../../grand_quiz/widgets/quiz_banner_picture.dart';

/// The two pictures a quiz and a theme have.
enum QuizPictureSlot {
  banner('banner', 'Banner', 'The banner', 'Best shape 4:1 (1600 x 400).'),
  frame(
    'frame',
    'Winners frame',
    'The winners frame',
    'Best shape 16:9 (1920 x 1080).',
  );

  const QuizPictureSlot(this.path, this.title, this.named, this.shape);

  /// The slot's name in the API's addresses.
  final String path;
  final String title;

  /// As a refusal names it.
  final String named;
  final String shape;
}

/// One picture of a quiz or a theme: shown, chosen, replaced and removed. A
/// change is sent at once, apart from any Save.
class QuizPictureField extends StatefulWidget {
  const QuizPictureField({
    super.key,
    required this.slot,
    required this.keyPrefix,
    required this.address,
    required this.upload,
    required this.remove,
    required this.onChanged,
  });

  final QuizPictureSlot slot;
  final String keyPrefix;

  /// The picture's address on the API, or null when there is none.
  final String? address;

  /// Each answers the picture's address afterwards.
  final Future<String?> Function(Uint8List bytes) upload;
  final Future<String?> Function() remove;
  final ValueChanged<String?> onChanged;

  @override
  State<QuizPictureField> createState() => _QuizPictureFieldState();
}

class _QuizPictureFieldState extends State<QuizPictureField> {
  String? _message;
  bool _busy = false;

  Future<void> _choose() async {
    final file = await openFile(
      acceptedTypeGroups: const [
        XTypeGroup(
          label: 'JPG or PNG',
          extensions: ['jpg', 'jpeg', 'png'],
          mimeTypes: ['image/jpeg', 'image/png'],
          uniformTypeIdentifiers: ['public.jpeg', 'public.png'],
        ),
      ],
    );
    if (file == null || !mounted) return;
    await _change(() async {
      if (await file.length() > AppConstants.quizPictureMaxBytes) {
        throw ApiException(
          '${widget.slot.named} must be 2 MB or smaller.',
          413,
        );
      }
      return widget.upload(await file.readAsBytes());
    });
  }

  Future<void> _change(Future<String?> Function() change) async {
    setState(() {
      _busy = true;
      _message = null;
    });
    try {
      final address = await change();
      if (mounted) widget.onChanged(address);
    } catch (e) {
      if (mounted) setState(() => _message = userMessage(e));
    }
    if (mounted) setState(() => _busy = false);
  }

  Widget _preview(String address) => switch (widget.slot) {
    QuizPictureSlot.banner => QuizBannerPicture(path: address),
    QuizPictureSlot.frame => SizedBox(
      height: 180,
      child: Image.network(
        '${AppConstants.baseUrl}$address',
        fit: BoxFit.contain,
        alignment: Alignment.centerLeft,
        semanticLabel: widget.slot.title,
        errorBuilder: (context, error, stack) => const SizedBox.shrink(),
      ),
    ),
  };

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      Padding(
        padding: const EdgeInsets.only(top: 12, bottom: 8),
        child: Text(
          widget.slot.title,
          style: Theme.of(context).textTheme.titleMedium,
        ),
      ),
      if (widget.address case final address?)
        Padding(
          key: Key('${widget.keyPrefix}-preview'),
          padding: const EdgeInsets.only(bottom: 8),
          child: _preview(address),
        ),
      Wrap(
        spacing: 8,
        crossAxisAlignment: WrapCrossAlignment.center,
        children: [
          OutlinedButton(
            key: Key('${widget.keyPrefix}-choose'),
            onPressed: _busy ? null : _choose,
            child: Text(
              widget.address == null ? 'Choose picture' : 'Replace picture',
            ),
          ),
          if (widget.address != null)
            TextButton(
              key: Key('${widget.keyPrefix}-remove'),
              onPressed: _busy ? null : () => _change(widget.remove),
              child: const Text('Remove picture'),
            ),
        ],
      ),
      Padding(
        padding: const EdgeInsets.only(top: 4, bottom: 4),
        child: Text(
          '${widget.slot.shape} JPG or PNG, up to 2 MB. '
          'It is saved as soon as you choose it.',
        ),
      ),
      if (_message case final message?)
        Text(message, key: Key('${widget.keyPrefix}-message')),
    ],
  );
}

import 'package:flutter/material.dart';

/// A figure that opens the rows it counts (416): underlined and a button when
/// [onTap] is set, plain text when there are no rows to open.
class FigureLink extends StatelessWidget {
  const FigureLink(
    this.text, {
    super.key,
    this.onTap,
    this.style,
    this.minHeight = 48,
  });

  final String text;
  final VoidCallback? onTap;
  final TextStyle? style;

  /// The least height of the tap target; a table cell has less to give.
  final double minHeight;

  @override
  Widget build(BuildContext context) {
    if (onTap == null) return Text(text, style: style);
    return Semantics(
      button: true,
      child: InkWell(
        onTap: onTap,
        child: ConstrainedBox(
          constraints: BoxConstraints(minWidth: 48, minHeight: minHeight),
          child: Align(
            alignment: AlignmentDirectional.centerStart,
            widthFactor: 1,
            heightFactor: 1,
            child: Text(
              text,
              style: (style ?? const TextStyle()).copyWith(
                decoration: TextDecoration.underline,
              ),
            ),
          ),
        ),
      ),
    );
  }
}

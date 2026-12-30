import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

/// Opens the winners page of quiz [id]; shown once its winners are published.
class QuizWinnersLink extends StatelessWidget {
  const QuizWinnersLink({super.key, required this.id});

  final int id;

  @override
  Widget build(BuildContext context) => TextButton(
    key: const Key('quiz-winners'),
    onPressed: () => context.push('/quiz/$id/winners'),
    child: const Text('See the winners'),
  );
}

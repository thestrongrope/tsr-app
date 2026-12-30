import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/features/classes/models/class_model.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/home/presentation/widgets/my_classes_widget.dart';

class _FixedClasses extends StateNotifier<ClassesState>
    implements ClassesNotifier {
  _FixedClasses(super.state);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

ClassModel _class(int id, String role, {bool mcqAdmin = false}) => ClassModel(
  id: id,
  code: 'C$id',
  name: 'Class $id',
  level: 1,
  gender: 1,
  status: 'active',
  role: role,
  mcqAdmin: mcqAdmin,
);

const _formsLabel = 'How to fill class forms (Video)';
const _mcqLabel = 'How to conduct MCQs (Video)';
const _tourLabel = 'Class admin tour (Video)';

/// The two how-to video links on Home's My Classes, as the web's index shows
/// them: above "Classes (Conducting)" for a conductor, and above "Classes
/// (Attending)" for a member who is MCQ admin of an attended class.
void main() {
  Future<List<Uri>> pump(
    WidgetTester tester,
    List<ClassModel> classes, {
    List<String> permissions = const [],
  }) async {
    final launched = <Uri>[];
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          classesProvider.overrideWith(
            (ref) => _FixedClasses(ClassesState(classes: classes)),
          ),
          capabilitiesProvider.overrideWithValue(
            Capabilities.of(
              payload: PermissionsPayload(
                version: 5,
                permissions: permissions,
                issuedAt: '',
              ),
              classes: classes,
            ),
          ),
        ],
        child: MaterialApp(
          home: Scaffold(
            body: SingleChildScrollView(
              child: MyClassesWidget(
                launch: (uri) async {
                  launched.add(uri);
                  return true;
                },
              ),
            ),
          ),
        ),
      ),
    );
    await tester.pump();
    return launched;
  }

  testWidgets('a conductor sees both links', (tester) async {
    await pump(tester, [_class(1, 'conducting')]);

    expect(find.text(_formsLabel), findsOneWidget);
    expect(find.text(_mcqLabel), findsOneWidget);
  });

  testWidgets('a conductor of a class beyond the two shown still sees them', (
    tester,
  ) async {
    await pump(tester, [
      _class(1, 'attending'),
      _class(2, 'attending'),
      _class(3, 'conducting'),
    ]);

    expect(find.text(_formsLabel), findsOneWidget);
  });

  testWidgets('an attendee or a manager who conducts nothing sees neither', (
    tester,
  ) async {
    await pump(tester, [_class(1, 'attending'), _class(2, 'managing')]);

    expect(find.text(_formsLabel), findsNothing);
    expect(find.text(_mcqLabel), findsNothing);
  });

  testWidgets('an attendee who is MCQ admin of a class sees both links', (
    tester,
  ) async {
    await pump(tester, [
      _class(1, 'attending'),
      _class(2, 'attending', mcqAdmin: true),
    ]);

    expect(find.text(_formsLabel), findsOneWidget);
    expect(find.text(_mcqLabel), findsOneWidget);
  });

  testWidgets('a plain attendee sees neither', (tester) async {
    await pump(tester, [_class(1, 'attending'), _class(2, 'attending')]);

    expect(find.text(_formsLabel), findsNothing);
  });

  testWidgets('a conductor and an MCQ admin still see one pair', (
    tester,
  ) async {
    await pump(tester, [
      _class(1, 'conducting'),
      _class(2, 'attending', mcqAdmin: true),
    ]);

    expect(find.text(_formsLabel), findsOneWidget);
  });

  test('mcqAdmin is read from the list, and false when it is absent', () {
    Map<String, dynamic> json({Object? mcqAdmin}) => {
      'id': 1,
      'code': 'C1',
      'name': 'N',
      'level': 1,
      'gender': 1,
      'status': 'A',
      'role': 'attending',
      'mcqAdmin': ?mcqAdmin,
    };

    expect(ClassModel.fromJson(json(mcqAdmin: true)).mcqAdmin, isTrue);
    expect(ClassModel.fromJson(json(mcqAdmin: false)).mcqAdmin, isFalse);
    expect(ClassModel.fromJson(json(mcqAdmin: null)).mcqAdmin, isFalse);
    expect(ClassModel.fromJson(json()).mcqAdmin, isFalse);
  });

  testWidgets('no classes, no links', (tester) async {
    await pump(tester, const []);

    expect(find.text(_formsLabel), findsNothing);
  });

  testWidgets('each link opens its own address', (tester) async {
    final launched = await pump(tester, [_class(1, 'conducting')]);

    await tester.tap(find.text(_formsLabel));
    await tester.pump();
    await tester.tap(find.text(_mcqLabel));
    await tester.pump();

    expect(launched, [
      Uri.parse(AppConstants.classFormsVideoUrl),
      Uri.parse(AppConstants.mcqVideoUrl),
    ]);
  });

  testWidgets('a link that cannot be opened says so', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          classesProvider.overrideWith(
            (ref) =>
                _FixedClasses(ClassesState(classes: [_class(1, 'conducting')])),
          ),
        ],
        child: MaterialApp(
          home: Scaffold(
            body: SingleChildScrollView(
              child: MyClassesWidget(launch: (_) async => false),
            ),
          ),
        ),
      ),
    );
    await tester.pump();

    await tester.tap(find.text(_mcqLabel));
    await tester.pump();

    expect(find.text("Couldn't open the video."), findsOneWidget);
  });

  testWidgets('a class admin also sees the class admin tour', (tester) async {
    final launched = await pump(tester, [
      _class(1, 'attending', mcqAdmin: true),
    ]);

    expect(find.text(_tourLabel), findsOneWidget);

    await tester.tap(find.text(_tourLabel));
    await tester.pump();
    expect(launched, [Uri.parse(AppConstants.classAdminTourVideoUrl)]);
  });

  testWidgets('a conductor who is class admin of nothing sees no tour', (
    tester,
  ) async {
    await pump(tester, [_class(1, 'conducting')]);

    expect(find.text(_formsLabel), findsOneWidget);
    expect(find.text(_tourLabel), findsNothing);
  });

  for (final role in ['conducting', 'managing']) {
    testWidgets('a super admin $role a class sees all three', (tester) async {
      await pump(
        tester,
        [_class(1, role)],
        permissions: ['permissions:manage:all'],
      );

      expect(find.text(_formsLabel), findsOneWidget);
      expect(find.text(_mcqLabel), findsOneWidget);
      expect(find.text(_tourLabel), findsOneWidget);
    });
  }

  testWidgets('a gents admin who only teaches sees no tour', (tester) async {
    await pump(
      tester,
      [_class(1, 'conducting')],
      permissions: ['class-access:manage:gender'],
    );

    expect(find.text(_formsLabel), findsOneWidget);
    expect(find.text(_tourLabel), findsNothing);
  });

  test('the class admin tour is on the content host', () {
    expect(
      AppConstants.classAdminTourVideoUrl,
      'https://content.thestrongrope.com/video-guides/class-admin-tour.mp4',
    );
  });

  test('the video addresses are on the content host', () {
    expect(
      AppConstants.classFormsVideoUrl,
      'https://content.thestrongrope.com/video-guides/class-form-guide.mp4',
    );
    expect(
      AppConstants.mcqVideoUrl,
      'https://content.thestrongrope.com/video-guides/mcq-conduction-guide.mp4',
    );
  });
}

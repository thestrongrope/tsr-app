import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/class_manage.dart';
import 'package:the_strong_rope/features/classes/utils/student_copy_text.dart';

void main() {
  group('studentCopyLine', () {
    test('holds name, token, mobile and email separated by tabs', () {
      const s = ManagedStudent(
        token: 900001,
        name: 'Ann Example',
        mobile: '+10000000001',
        email: 'ann@example.invalid',
      );

      expect(
        studentCopyLine(s),
        'Ann Example\t900001\t+10000000001\tann@example.invalid',
      );
    });

    test(
      'keeps the columns: a missing middle field is empty, trailing ones drop',
      () {
        const noContact = ManagedStudent(token: 900002, name: 'Bo Example');
        const emailOnly = ManagedStudent(
          token: 900003,
          name: 'Cy Example',
          email: 'cy@example.invalid',
        );
        const emptyMobile = ManagedStudent(
          token: 900004,
          name: 'Di Example',
          mobile: '',
        );

        expect(studentCopyLine(noContact), 'Bo Example\t900002');
        expect(
          studentCopyLine(emailOnly),
          'Cy Example\t900003\t\tcy@example.invalid',
        );
        expect(studentCopyLine(emptyMobile), 'Di Example\t900004');
      },
    );
  });

  test('studentsCopyText is one line per student in the order given', () {
    const students = [
      ManagedStudent(token: 2, name: 'Zed'),
      ManagedStudent(token: 1, name: 'Amy', mobile: '123'),
    ];

    expect(studentsCopyText(students), 'Zed\t2\nAmy\t1\t123');
  });

  test('studentsCopyText of nobody is empty', () {
    expect(studentsCopyText(const []), '');
  });
}

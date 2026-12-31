import 'dart:io';

import 'package:hive_ce/hive.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/class_model.dart';

Map<String, dynamic> _json(String? role) => {
  'id': 10,
  'code': 'C10',
  'name': 'Class 10',
  'level': 1,
  'gender': 2,
  'status': 'A',
  'role': role,
};

void main() {
  test('mcqAdmin is read from the list, and false when it is absent', () {
    bool read(Object? mcqAdmin) => ClassModel.fromJson({
      ..._json('attending'),
      'mcqAdmin': ?mcqAdmin,
    }).mcqAdmin;

    expect(read(true), isTrue);
    expect(read(false), isFalse);
    expect(read(null), isFalse);
  });

  test('managing is neither conducting nor attending', () {
    final cls = ClassModel.fromJson(_json('managing'));
    expect(cls.isManaging, isTrue);
    expect(cls.isConducting, isFalse);
    expect(cls.isAttending, isFalse);
    expect(cls.isStaff, isTrue);
  });

  test('conducting is staff, not attending', () {
    final cls = ClassModel.fromJson(_json('conducting'));
    expect(cls.isConducting, isTrue);
    expect(cls.isManaging, isFalse);
    expect(cls.isAttending, isFalse);
    expect(cls.isStaff, isTrue);
  });

  test('attending and a missing role are attending, not staff', () {
    for (final role in ['attending', null]) {
      final cls = ClassModel.fromJson(_json(role));
      expect(cls.isAttending, isTrue);
      expect(cls.isStaff, isFalse);
    }
  });

  test('gender carries the same values as scopes.gender', () {
    final cls = ClassModel.fromJson(_json('managing'));
    expect(cls.gender, 2);
    expect(cls.isLadies, isTrue);
  });

  test('formDates is read, and is empty when the server sends none', () {
    final json = {
      ..._json('conducting'),
      'formDates': ['2026-12-24'],
    };

    expect(ClassModel.fromJson(json).formDates, ['2026-12-24']);
    expect(ClassModel.fromJson(_json('conducting')).formDates, isEmpty);
  });

  test('the saved copy of the class list keeps formDates', () async {
    final dir = await Directory.systemTemp.createTemp('hive_class_copy');
    Hive.init(dir.path);
    addTearDown(() async {
      await Hive.close();
      await dir.delete(recursive: true);
    });
    final repository = _Repository([
      {
        ..._json('conducting'),
        'formDates': ['2026-12-24'],
      },
    ]);
    await repository.getEnrolledClasses();
    repository.offline = true;

    final saved = await repository.getEnrolledClasses();

    expect(saved.single.formDates, ['2026-12-24']);
  });
}

class _Repository extends ClassesRepository {
  _Repository(this.answer) : super(owner: () => 100);

  final List<Map<String, dynamic>> answer;
  var offline = false;

  @override
  Future<List<Map<String, dynamic>>> fetchClassJson() async {
    if (offline) throw const ApiException('offline', 0);
    return answer;
  }
}

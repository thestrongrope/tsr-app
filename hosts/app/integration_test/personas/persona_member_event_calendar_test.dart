import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/intl.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import '../harness/network_switch.dart';
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/global_search_screen.dart';

const _harbour = 'patrol-harbour';
const _meadow = 'patrol-meadow';
const _occasion = 'patrol-lantern-night';
const _shift = 'my_calendars_shift_${_harbour}_1448_7';
const _wait = Duration(seconds: 30);

/// Persona journey: a member with a class reads today on Home, opens the event
/// calendar from it, looks at the month, a week and a day, reads an event, follows a second calendar, shifts a month for their moon
/// sighting, signs out and in, and reads the calendar offline (issues
/// 407 and 441).
///
/// The list is db/synthetic/patrol-event-calendar.sql (invented names); the
/// class times are AYD1's. The dates are read from the lane's answer, since the
/// database and the phone may not agree on today. The journey writes nothing to
/// the server.
void main() {
  patrolAppTest('member follows calendars, shifts a month and reads offline', (
    $,
  ) async {
    await signInAs($, Persona.member);
    await refreshHome($);

    final printed = await _occasionDates();
    final harbour = printed[_harbour]!;
    final meadow = printed[_meadow]!;
    String entry(DateTime date) =>
        'event_calendar_event_${_occasion}_${_iso(date)}';

    // Home says what today is.
    final now = DateTime.now();
    final today = DateTime.utc(now.year, now.month, now.day);
    await $(_key('home_calendar')).scrollTo();
    await _seeIn($, 'home_calendar', _heading(today));
    await _seeIn($, 'home_calendar', 'Harbour Remembrance');
    await _seeIn($, 'home_calendar', 'Occasion, mourning');
    await _seeIn($, 'home_calendar', RegExp(r'1448 \(Harbour Almanac\)$'));

    // The card opens the calendar on today: month, week and day.
    await _openCalendar($);
    await _seeIn($, 'event_calendar_day_panel', _heading(today));
    await _tap($, 'event_calendar_view_week');
    await _seeIn(
      $,
      'event_calendar_week_${_iso(today)}',
      'Harbour Remembrance',
    );
    await _tap($, 'event_calendar_next_month');
    final later = today.add(const Duration(days: 7));
    await _seeKey($, 'event_calendar_week_${_iso(later)}');
    await $.tester.ensureVisible(find.text(_heading(later)));
    await $.pumpAndSettle(timeout: _wait);
    await $.tester.tap(find.text(_heading(later)));
    await $.pumpAndSettle(timeout: _wait);
    await _seeIn($, 'event_calendar_day_panel', _heading(later));
    await _seeKey($, 'event_calendar_hours');
    await _expectClassAtItsHour($);
    await _tap($, 'event_calendar_today');
    await _seeIn($, 'event_calendar_day_panel', 'Occasion, mourning');
    await _seeKey($, 'event_calendar_now');
    await _tap($, 'event_calendar_view_month');

    // Month view, the occasion's day and its detail.
    await _see($, 'Hijri date: Harbour Almanac');
    await _tap($, 'event_calendar_day_${_iso(harbour)}');
    await _tap($, entry(harbour));
    await _seeKey($, 'event_calendar_detail');
    await _see($, 'Lantern Night');
    await _see($, 'Occasion, celebration');
    await _see($, 'Hijri date: 10 Rajab 1448');
    await _see($, 'English date: ${_long(harbour)} (Harbour Almanac)');
    await _see($, 'Meadow Almanac');
    await _see($, _long(meadow));
    await _back($);

    // Agenda: the occasion, the quiz and the class times, not the other
    // calendar's date.
    await _tap($, 'event_calendar_view_agenda');
    await _seeKey($, 'event_calendar_agenda');
    await _seeKey($, entry(harbour));
    await _expectEndAbovePhoneBar($);
    await _see($, 'Harbour Quiz');
    expect(_classEntries(), findsWidgets);
    expect(_key(entry(meadow)), findsNothing);

    // My calendars: follow the second calendar.
    await _tap($, 'event_calendar_my_calendars');
    await _seeKey($, 'my_calendars_sheet');
    await _see($, RegExp('^Kept on this device only'));
    await _tap($, 'my_calendars_follow_$_meadow');
    await _tap($, 'my_calendars_close');
    await _seeKey($, entry(meadow));

    // A day earlier: the printed date stays on show; undo puts it back.
    final earlier = harbour.subtract(const Duration(days: 1));
    await _shiftMonth($, 'earlier');
    await _seeKey($, entry(earlier));
    await _see($, 'Printed ${_dayMonth(harbour)}, moved by you');
    await _see($, RegExp('^Moved by you: Rajab 1448, Harbour Almanac'));
    await _tap($, 'event_calendar_undo_${_harbour}_1448_7');
    await _seeKey($, entry(harbour));
    expect(_key(entry(earlier)), findsNothing);

    // A day later, both calendars now give one date: shown once, both named.
    await _shiftMonth($, 'later');
    await _expectShiftedLater($, entry, harbour, meadow);

    // A class time opens its class page, in the tabs.
    await $.tester.ensureVisible(_classEntries().first);
    await $.pumpAndSettle(timeout: _wait);
    await $.tester.tap(_classEntries().first);
    await $(
      'Class Dashboard',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    await _see($, RegExp('AYD1'));

    // Search finds the calendar and opens it over itself.
    await openTab($, 'Home');
    final search = GlobalSearchScreenObject($);
    await search.homeSearchButton.tap();
    await search.field.enterText('calendar');
    await $(ListTile).$('Calendar').waitUntilVisible(timeout: _wait);
    await $(ListTile).$('Calendar').tap();
    await _seeKey($, 'event_calendar_month_title');
    await _back($);
    await search.field.waitUntilVisible();
    await _back($);

    // Sign out and in: what the member follows and shifted is still there.
    await _signOut($);
    await signInAs($, Persona.member);
    await refreshHome($);
    await _openCalendar($);
    await _tap($, 'event_calendar_view_agenda');
    await _expectShiftedLater($, entry, harbour, meadow);
    expect(_classEntries(), findsWidgets);

    // Offline: reopening shows the saved calendar with the date it was saved.
    final updated = $.tester
        .widget<Text>(find.textContaining('Last updated '))
        .data!;
    await _back($);
    final network = NetworkSwitch($)..cutRequests();
    // Past the minute of the last save, so a fetch that got through would show.
    await Future<void>.delayed(const Duration(seconds: 61));
    await _openCalendar($);
    await _see($, updated);
    await _tap($, 'event_calendar_view_agenda');
    await _expectShiftedLater($, entry, harbour, meadow);
    expect(_classEntries(), findsWidgets);
    network.restoreRequests();
  });
}

/// The occasion's printed date in each calendar, as the lane answers it.
Future<Map<String, DateTime>> _occasionDates() async {
  final answer = await ApiClient().get<Map<String, dynamic>>('/calendar');
  final occasion = (answer['events'] as List<dynamic>)
      .cast<Map<String, dynamic>>()
      .singleWhere((event) => event['id'] == _occasion);
  return {
    for (final given
        in (occasion['dates'] as List<dynamic>).cast<Map<String, dynamic>>())
      given['calendar'] as String: DateTime.parse(
        '${given['date'] as String}T00:00:00Z',
      ),
  };
}

String _iso(DateTime date) => DateFormat('yyyy-MM-dd').format(date);
String _long(DateTime date) => DateFormat('d MMMM y').format(date);
String _heading(DateTime date) => DateFormat('EEEE d MMMM y').format(date);
String _dayMonth(DateTime date) => DateFormat('d MMM').format(date);

Finder _key(String key) => find.byKey(ValueKey<String>(key));

Finder _classEntries() => find.byWidgetPredicate(
  (widget) =>
      widget.key is ValueKey<String> &&
      (widget.key! as ValueKey<String>).value.startsWith(
        'event_calendar_class_',
      ),
);

Future<void> _see(PatrolIntegrationTester $, Pattern text) =>
    $(text).first.waitUntilExists(timeout: _wait);

Future<void> _seeKey(PatrolIntegrationTester $, String key) =>
    $(_key(key)).waitUntilExists(timeout: _wait);

Future<void> _seeIn(PatrolIntegrationTester $, String key, Pattern text) => $(
  find.descendant(of: _key(key), matching: find.textContaining(text)),
).first.waitUntilExists(timeout: _wait);

/// Scrolls only to what is off screen: on a day cell already on screen a scroll
/// would turn the grid's month page.
Future<void> _tap(PatrolIntegrationTester $, String key) async {
  final finder = _key(key);
  await _seeKey($, key);
  if (finder.hitTestable().evaluate().isEmpty) {
    await $.tester.ensureVisible(finder);
    await $.pumpAndSettle(timeout: _wait);
  }
  await $.tester.tap(finder);
  await $.pumpAndSettle(timeout: _wait);
}

/// Day by day to the next class, which the hours open at, on screen.
Future<void> _expectClassAtItsHour(PatrolIntegrationTester $) async {
  for (var day = 0; day < 7 && _classEntries().evaluate().isEmpty; day++) {
    await _tap($, 'event_calendar_next_month');
  }
  await $.tester.ensureVisible(_key('event_calendar_hours'));
  await $.pumpAndSettle(timeout: _wait);
  expect(_classEntries().hitTestable(), findsWidgets);
}

/// Pulled to its end and let go, the list rests with its last item above the
/// home indicator.
Future<void> _expectEndAbovePhoneBar(PatrolIntegrationTester $) async {
  final list = _key('event_calendar_screen_list');
  await $.tester.fling(list, const Offset(0, -6000), 6000);
  await $.pumpAndSettle(timeout: _wait);
  final page = MediaQuery.of($.tester.element(list));
  expect(page.padding.bottom, greaterThan(0));
  expect(
    $.tester.getBottomLeft(_key('event_calendar_agenda')).dy,
    lessThanOrEqualTo(page.size.height - page.padding.bottom),
  );
}

Future<void> _openCalendar(PatrolIntegrationTester $) async {
  await $(const ValueKey<String>('home_calendar')).scrollTo().tap();
  await $.pumpAndSettle(timeout: _wait);
  await _seeKey($, 'event_calendar_month_title');
}

/// The app bar's back button, from the calendar or an event.
Future<void> _back(PatrolIntegrationTester $) async {
  await $(BackButton).tap();
  await $.pumpAndSettle(timeout: _wait);
}

Future<void> _shiftMonth(PatrolIntegrationTester $, String to) async {
  await _tap($, 'event_calendar_my_calendars');
  await _tap($, '${_shift}_$to');
  await _tap($, 'my_calendars_close');
}

/// Both calendars followed and the first a day later: the occasion is on the
/// second calendar's date only, with both names and the printed date.
Future<void> _expectShiftedLater(
  PatrolIntegrationTester $,
  String Function(DateTime date) entry,
  DateTime harbour,
  DateTime meadow,
) async {
  await _seeKey($, entry(meadow));
  expect(_key(entry(harbour)), findsNothing);
  await _see($, 'Harbour Almanac, Meadow Almanac');
  await _see($, 'Harbour Almanac: printed ${_dayMonth(harbour)}, moved by you');
  await _seeKey($, 'event_calendar_undo_${_harbour}_1448_7');
}

Future<void> _signOut(PatrolIntegrationTester $) async {
  await openTab($, 'Me');
  await $('Profile').tap();
  await $.pumpAndSettle(timeout: _wait);
  await $('Sign Out').scrollTo().tap();
  await $.pumpAndSettle(timeout: _wait);
  await $(AlertDialog).$(TextButton).$('Sign Out').tap();
  await $.pumpAndSettle(timeout: _wait);
}

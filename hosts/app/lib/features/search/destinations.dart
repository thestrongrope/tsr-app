import '../../core/constants/app_constants.dart';
import '../../core/permissions/capabilities.dart';
import '../../core/permissions/capabilities_classes.dart';
import '../../core/permissions/capabilities_manage.dart';
import '../../core/router/route_config.dart';
import '../saved_reports/models/saved_report_list.dart';
import 'models/search_result.dart';

/// A place in the app that search can open (#557): a screen in Manage, a
/// report, or a screen Home links to or the Me tab lists. It is data, not records, so it needs no server: the app lists its own
/// destinations and keeps those the person may open, each gated by the same
/// [Capabilities] fact the Manage tab and the reports list use.
class SearchDestination {
  const SearchDestination({
    required this.title,
    required this.subtitle,
    required this.route,
    required this.allowed,
    this.signedInOnly = false,
    this.keywords = const [],
  });

  final String title;

  /// `Manage`, `Report`, `Home` or `Me`, so two similar names can be told apart.
  final String subtitle;

  /// A route in the app, or an `https://` address for a page outside it.
  final String route;
  final bool Function(Capabilities) allowed;

  /// The member's own screen, which a guest has nothing to see on.
  final bool signedInOnly;
  final List<String> keywords;
}

bool _reports(Capabilities c) => c.canReadReports;

/// A Me screen with no permission of its own.
bool _everyone(Capabilities c) => true;

final List<SearchDestination> searchDestinations = [
  // Screens that were on the Manage tab and the reports list but not here
  // until 10 Dec 2026. Quiz admin and the MCQ tools are permissions now
  // (`quiz:admin`, `standard-mcqs:update`), so they filter as the rest do.
  SearchDestination(
    title: 'This week',
    subtitle: 'Manage',
    route: AppRoutes.adminThisWeek,
    allowed: _reports,
    keywords: const ['monitoring', 'weekly'],
  ),
  SearchDestination(
    title: 'Class events',
    subtitle: 'Manage',
    route: AppRoutes.adminClassEvents,
    allowed: (c) => c.canManageClassEvents,
    keywords: const ['event', 'registration'],
  ),
  SearchDestination(
    title: 'Feedback',
    subtitle: 'Manage',
    route: AppRoutes.adminFeedback,
    allowed: (c) => c.canReviewFeedback,
    keywords: const ['complaints', 'requests', 'suggestions', 'comments'],
  ),
  SearchDestination(
    title: 'Search report',
    subtitle: 'Manage',
    route: AppRoutes.adminSearchReport,
    allowed: (c) => c.canReadSearchReport,
    keywords: const ['library searches', 'found nothing'],
  ),
  SearchDestination(
    title: 'Standard MCQs',
    subtitle: 'Manage',
    route: AppRoutes.adminStandardMcqs,
    allowed: (c) => c.canUpdateStandardMcqs,
    keywords: const ['mcq updates', 'standard mcqs', 'questions'],
  ),
  SearchDestination(
    title: 'MCQs to check',
    subtitle: 'Manage',
    route: AppRoutes.mcqReviews,
    allowed: (c) => c.canReviewStandardMcqs,
    keywords: const ['mcq review', 'translations', 'proofread'],
  ),
  SearchDestination(
    title: 'Copy MCQ',
    subtitle: 'Manage',
    route: AppRoutes.adminMcqCopy,
    allowed: (c) => ManageCapabilities(c).canCopyMcqs,
    keywords: const ['mcq copy', 'questions'],
  ),
  SearchDestination(
    title: 'Quiz admin',
    subtitle: 'Manage',
    route: AppRoutes.adminQuiz,
    allowed: (c) => c.canAdminQuiz,
    keywords: const ['grand quiz', 'mega quiz', 'winners', 'scoreboard'],
  ),
  SearchDestination(
    title: 'CC admins',
    subtitle: 'Manage',
    route: AppRoutes.adminClassAccess,
    allowed: (c) => c.canManageClassAccess,
    keywords: const [
      'coordinators',
      'class access',
      'data admin',
      'mcq admin',
      'class admin',
      'cc admin',
    ],
  ),
  SearchDestination(
    title: 'Enrol by token',
    subtitle: 'Manage',
    route: AppRoutes.adminEnrolByToken,
    allowed: (c) => c.canEnrolByToken,
    keywords: const ['enroll', 'add a student', 'enrol', 'add student'],
  ),
  SearchDestination(
    title: 'Student Matrix',
    subtitle: 'Report',
    route: AppRoutes.adminStudentMatrix,
    allowed: _reports,
    keywords: const ['attendance', 'mcqs', 'teaching'],
  ),
  SearchDestination(
    title: 'Notifications',
    subtitle: 'Manage',
    route: AppRoutes.adminNotifications,
    allowed: (c) => c.canBroadcast,
    keywords: const ['announcement', 'send', 'alert', 'push', 'broadcast'],
  ),
  SearchDestination(
    title: 'Syllabus Management',
    subtitle: 'Manage',
    route: AppRoutes.adminSyllabus,
    allowed: (c) => c.canUpdateSyllabus,
    keywords: const ['curriculum', 'books', 'syllabus', 'pdf'],
  ),
  SearchDestination(
    title: 'Syllabus hard copies',
    subtitle: 'Manage',
    route: AppRoutes.adminSyllabusCopies,
    allowed: (c) => c.canManageSyllabusCopies,
    keywords: const ['print', 'printed', 'copies', 'books', 'syllabus'],
  ),
  SearchDestination(
    title: 'Reports',
    subtitle: 'Manage',
    route: AppRoutes.adminReports,
    allowed: _reports,
    keywords: const ['report'],
  ),
  SearchDestination(
    title: 'Classes with missing details',
    subtitle: 'Manage',
    route: AppRoutes.adminClassesMissingDetails,
    allowed: (c) => c.canListClassesMissingDetails,
    keywords: const ['missing', 'incomplete', 'start date', 'language', 'city'],
  ),
  SearchDestination(
    title: 'Deactivated Classes',
    subtitle: 'Manage',
    route: AppRoutes.adminDeactivatedClasses,
    allowed: (c) => c.canManageDeactivatedClasses,
    keywords: const ['retire', 'closed', 'archive'],
  ),
  SearchDestination(
    title: 'Transfers & Promotions',
    subtitle: 'Manage',
    route: AppRoutes.adminTransfers,
    allowed: (c) => c.canTransferStudents,
    keywords: const [
      'move students',
      'change class',
      'transfer',
      'promote',
      'move',
    ],
  ),
  SearchDestination(
    title: 'Teams',
    subtitle: 'Manage',
    route: AppRoutes.adminTeams,
    allowed: (c) => c.canManageTeams,
    keywords: const ['team', 'group', 'hr', 'data administrator'],
  ),
  SearchDestination(
    title: 'Teachers',
    subtitle: 'Manage',
    route: AppRoutes.adminTeachers,
    allowed: (c) => c.canManageTeachers,
    keywords: const ['teacher training', 'training', 'trained'],
  ),
  SearchDestination(
    title: 'WhatsApp Reminders',
    subtitle: 'Manage',
    route: AppRoutes.adminWhatsappReminders,
    allowed: (c) => c.canManageWhatsappReminders,
    keywords: const ['remind', 'message'],
  ),
  SearchDestination(
    title: 'Registrations',
    subtitle: 'Manage',
    route: AppRoutes.adminPlaceRegistrants,
    allowed: (c) => c.canReadRegistrations,
    keywords: const [
      'new students',
      'new registrations',
      'student registrations',
      'waiting list',
      'place students',
      'class requests',
      'applications',
      'admissions',
      'waiting',
      'place',
      'reject',
      'registered',
    ],
  ),
  SearchDestination(
    title: 'Parent links',
    subtitle: 'Manage',
    route: AppRoutes.adminParentLinks,
    allowed: (c) => c.canManageParentLinks,
    keywords: const ['parent', 'child', 'guardian', 'revoke'],
  ),
  SearchDestination(
    title: 'Donors',
    subtitle: 'Manage',
    route: AppRoutes.adminDonors,
    allowed: (c) => c.canReadDonors,
    keywords: const ['donations', 'donation', 'donate'],
  ),
  SearchDestination(
    title: 'Deletion requests',
    subtitle: 'Manage',
    route: AppRoutes.adminDeletionRequests,
    allowed: (c) => c.canManageDeletionRequests,
    keywords: const ['account', 'delete', 'privacy'],
  ),
  SearchDestination(
    title: 'Guides',
    subtitle: 'Manage',
    route: AppRoutes.adminGuides,
    allowed: (c) => c.canManageGuides,
    keywords: const ['edit guide', 'author'],
  ),
  SearchDestination(
    title: 'Access log',
    subtitle: 'Manage',
    route: AppRoutes.adminAccessLog,
    allowed: (c) => c.canReadAuditLog,
    keywords: const ['audit', 'admin activity'],
  ),
  SearchDestination(
    title: 'Access',
    subtitle: 'Manage',
    route: AppRoutes.adminPermissions,
    allowed: (c) => c.canManagePermissions,
    keywords: const ['user rights', 'permissions', 'grant', 'roles'],
  ),
  SearchDestination(
    title: 'Conduction Report',
    subtitle: 'Report',
    route: AppRoutes.adminConductionReport,
    allowed: _reports,
    keywords: const ['weekly conduction', 'classes met'],
  ),
  SearchDestination(
    title: 'Student Performance',
    subtitle: 'Report',
    route: AppRoutes.adminStudentPerformance,
    allowed: _reports,
    keywords: const [
      'student attendance',
      'absent',
      'marks',
      'scores',
      'attendance',
      'students',
    ],
  ),
  SearchDestination(
    title: 'TSR at a Glance',
    subtitle: 'Report',
    route: AppRoutes.adminTsrReport,
    allowed: _reports,
    keywords: const ['overview', 'by level'],
  ),
  SearchDestination(
    title: 'Pending Work',
    subtitle: 'Report',
    route: AppRoutes.adminPendingReport,
    allowed: _reports,
    keywords: const ['pending forms', 'forms', 'c-form', 'not filled', 'mcqs'],
  ),
  SearchDestination(
    title: 'Class Sessions',
    subtitle: 'Report',
    route: AppRoutes.adminClassSessions,
    allowed: _reports,
    keywords: const ['last class', 'sessions recorded'],
  ),
  SearchDestination(
    title: 'MCQ Summary',
    subtitle: 'Report',
    route: AppRoutes.adminMcqSummary,
    allowed: _reports,
    keywords: const ['mcq results', 'scores', 'quiz'],
  ),
  SearchDestination(
    title: 'Quran Leaderboard',
    subtitle: 'Report',
    route: AppRoutes.adminQuranLeaderboard,
    allowed: (c) => c.canReadQuranLeaderboard,
    keywords: const ['recitation', 'ranked'],
  ),
  SearchDestination(
    title: 'Registrations',
    subtitle: 'Report',
    route: AppRoutes.adminRegistrations,
    allowed: (c) => c.canReadRegistrations,
    keywords: const [
      'new students',
      'newly registered',
      'student registrations',
      'removed students',
      'dropped out',
      'waiting',
      'place',
      'registered',
    ],
  ),
  SearchDestination(
    title: 'Calendar',
    subtitle: 'Home',
    route: AppRoutes.eventCalendar,
    allowed: _everyone,
    signedInOnly: true,
    keywords: const [
      'hijri',
      'islamic date',
      'islamic calendar',
      'events',
      'occasions',
      'class times',
      'agenda',
    ],
  ),
  SearchDestination(
    title: 'My class alerts',
    subtitle: 'Home',
    route: AppRoutes.myClassAlerts,
    allowed: _everyone,
    signedInOnly: true,
    keywords: const ['reminders', 'class events'],
  ),
  SearchDestination(
    title: 'Profile',
    subtitle: 'Me',
    route: AppRoutes.profile,
    allowed: _everyone,
    signedInOnly: true,
    keywords: const ['my details', 'account', 'token'],
  ),
  SearchDestination(
    title: 'My Children',
    subtitle: 'Me',
    route: AppRoutes.myChildren,
    allowed: _everyone,
    signedInOnly: true,
    keywords: const ['child', 'kids', 'parent'],
  ),
  SearchDestination(
    title: 'My Parents',
    subtitle: 'Me',
    route: AppRoutes.myParents,
    allowed: (c) => c.canManageOwnParents,
    signedInOnly: true,
    keywords: const ['parent', 'father', 'mother'],
  ),
  SearchDestination(
    title: 'Notifications',
    subtitle: 'Me',
    route: AppRoutes.notifications,
    allowed: _everyone,
    signedInOnly: true,
    keywords: const ['inbox', 'alerts', 'messages'],
  ),
  SearchDestination(
    title: 'About',
    subtitle: 'Me',
    route: AppRoutes.about,
    allowed: _everyone,
    keywords: const ['the strong rope', 'tsr'],
  ),
  SearchDestination(
    title: 'Accreditation',
    subtitle: 'Me',
    route: AppRoutes.accreditation,
    allowed: _everyone,
    keywords: const ['certificate', 'recognition'],
  ),
  SearchDestination(
    title: 'Contact',
    subtitle: 'Me',
    route: AppRoutes.contact,
    allowed: _everyone,
    keywords: const ['email', 'whatsapp', 'reach us', 'help'],
  ),
  SearchDestination(
    title: 'Send feedback',
    subtitle: 'Me',
    route: AppRoutes.sendFeedback,
    allowed: _everyone,
    signedInOnly: true,
    keywords: const ['suggestion', 'bug', 'problem', 'report an issue'],
  ),
  SearchDestination(
    title: 'My feedback',
    subtitle: 'Me',
    route: AppRoutes.myFeedback,
    allowed: _everyone,
    signedInOnly: true,
    keywords: const ['my requests', 'my suggestions', 'reply'],
  ),
  SearchDestination(
    title: 'Donate',
    subtitle: 'Me',
    route: AppConstants.donateUrl,
    allowed: _everyone,
    keywords: const ['donation', 'contribution', 'contribute', 'support'],
  ),
];

/// The saved reports the server names, as places search can open.
List<SearchDestination> savedReportDestinations(
  List<SavedReportGroup> groups,
) => [
  for (final group in groups)
    for (final report in group.reports)
      SearchDestination(
        title: report.title,
        subtitle: 'Report',
        route: AppRoutes.adminSavedReportPath(report.key),
        allowed: _reports,
        keywords: [
          report.description.toLowerCase(),
          ...?_savedReportWords[report.key],
        ],
      ),
];

/// The names and everyday words of the old reports, which now find the saved
/// report that replaced each ([AppRoutes.replacedReports]).
const _savedReportWords = {
  'weekly': ['weekly report', 'week by week'],
  'class-summary': ['class summary', 'summary'],
  'subjects-taught': ['subject conduction', 'topics', 'subjects'],
  'mcq-adherence': ['mcq adherence', 'standard mcqs'],
  'active-teachers': ['active teachers', 'list of teachers', 'who is teaching'],
};

/// Words that say nothing about the screen looked for.
const _smallWords = {
  'a', 'an', 'and', 'the', 'of', 'for', 'to', 'in', 'on', 'my', 'all', //
  'see', 'show', 'find', 'list', 'page', 'where', 'how', 'who', 'is', 'are',
};

/// The words of [text] in lower case and in the singular, so "students" finds
/// "student" and the other way round.
Iterable<String> _words(String text) => text
    .toLowerCase()
    .split(RegExp('[^a-z0-9]+'))
    .where((word) => word.isNotEmpty)
    .map(_singular);

String _singular(String word) {
  if (word.endsWith('sses')) return word.substring(0, word.length - 2);
  if (word.length <= 3 || word.endsWith('ss') || !word.endsWith('s')) {
    return word;
  }
  return word.substring(0, word.length - 1);
}

/// The destinations the person may open for [query] (at least two letters, any
/// case): those whose title contains it, then those with a keyword that does.
/// When there are none, those where every word of it begins a word of the title or
/// the keywords, in any order. Nothing before the server has answered, and a
/// guest is not offered a member's own screens. [listed] are the destinations the
/// server names ([savedReportDestinations]).
List<SearchResult> matchDestinations(
  String query,
  Capabilities capabilities, {
  required bool signedIn,
  List<SearchDestination> listed = const [],
}) {
  final needle = query.trim().toLowerCase();
  if (!capabilities.hasAnswer || needle.length < 2) return const [];
  final open = [
    for (final d in [...searchDestinations, ...listed])
      if (d.allowed(capabilities) && (signedIn || !d.signedInOnly)) d,
  ];
  bool inTitle(SearchDestination d) => d.title.toLowerCase().contains(needle);
  final byPhrase = [
    ...open.where(inTitle),
    ...open.where(
      (d) => !inTitle(d) && d.keywords.any((k) => k.contains(needle)),
    ),
  ];
  final found = byPhrase.isNotEmpty ? byPhrase : _byWords(needle, open);
  return [
    for (final d in found)
      SearchResult(
        kind: SearchKind.destination,
        id: 0,
        title: d.title,
        subtitle: d.subtitle,
        target: d.route,
      ),
  ];
}

List<SearchDestination> _byWords(String needle, List<SearchDestination> open) {
  final asked = _words(needle).where((w) => !_smallWords.contains(w)).toList();
  if (asked.isEmpty) return const [];
  return [
    for (final d in open)
      if (_hasEvery(asked, _words([d.title, ...d.keywords].join(' ')).toSet()))
        d,
  ];
}

bool _hasEvery(List<String> asked, Set<String> has) =>
    asked.every((word) => has.any((w) => w.startsWith(word)));

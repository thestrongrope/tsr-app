import 'package:dio/dio.dart';
import 'package:intl/intl.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import 'persona_session.dart';

const _authHost = String.fromEnvironment('TSR_AUTH_EMULATOR_HOST');
const _password = String.fromEnvironment('TSR_PERSONA_PASSWORD');

/// The quiz admin on another device, for what happens to a member's screen
/// while it is open: signs in at the lane's Auth emulator and calls the API
/// with that token, without touching the app's own sign-in.
class QuizAdminElsewhere {
  QuizAdminElsewhere._(this._api);

  final Dio _api;

  static Future<QuizAdminElsewhere> signIn() async {
    const timeout = Duration(seconds: 20);
    final options = BaseOptions(
      connectTimeout: timeout,
      receiveTimeout: timeout,
    );
    final signedIn = await Dio(options).post<Map<String, dynamic>>(
      'http://$_authHost/identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key=local',
      data: {
        'email': Persona.superAdmin.email,
        'password': _password,
        'returnSecureToken': true,
      },
    );
    return QuizAdminElsewhere._(
      Dio(
        options.copyWith(
          baseUrl: ApiClient().dio.options.baseUrl,
          headers: {'Authorization': 'Bearer ${signedIn.data!['idToken']}'},
        ),
      ),
    );
  }

  static String _indiaTime(Duration fromNow) =>
      DateFormat("yyyy-MM-dd'T'HH:mm:ss'+05:30'").format(
        DateTime.now().toUtc().add(
          const Duration(hours: 5, minutes: 30) + fromNow,
        ),
      );

  /// Moves the end of quiz [id] to [fromNow], as a save in the editor does.
  Future<void> moveEnd(int id, Duration fromNow) async {
    final path = '/admin/competitions/$id';
    final quiz = await _api.get<Map<String, dynamic>>(path);
    await _api.put<dynamic>(
      path,
      data: {...quiz.data!, 'ends_at': _indiaTime(fromNow)},
    );
  }

  /// How many entries quiz [id] has.
  Future<int> entries(int id) async {
    final run = await _api.get<Map<String, dynamic>>(
      '/admin/competitions/$id/run',
    );
    return run.data!['entries'] as int;
  }

  /// Closes all entries of quiz [id], or opens them again, as the run screen
  /// does.
  Future<void> setEntries(int id, {required bool open}) async {
    final run = await _api.get<Map<String, dynamic>>(
      '/admin/competitions/$id/run',
    );
    await _api.post<dynamic>(
      '/admin/competitions/$id/entries',
      data: {'open': open, 'version': run.data!['version']},
    );
  }
}

import '../version/update_audience.dart';
import 'capabilities.dart';

/// Which release notes are for the member (issue 470).
extension UpdateCapabilities on Capabilities {
  /// The member's audiences. Without the server's answer that is everyone, and
  /// parents when they have a linked child.
  Set<Audience> updateAudiences({required bool hasChildren}) {
    final scopes = payload?.scopes;
    return {
      Audience.everyone,
      if (scopes?.enrolled.isNotEmpty ?? false) Audience.students,
      if (hasChildren) Audience.parents,
      if (scopes?.taught.isNotEmpty ?? false) Audience.teachers,
      if (scopes?.assigned.isNotEmpty ?? false) Audience.coordinators,
      if (genderScope != null || can('classes:read')) Audience.admins,
    };
  }
}

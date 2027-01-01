using NUnit.Framework;

namespace Tsr.Host.Api.Tests;

/// <summary>
/// A domain library exposes only its module class and its listed public interface. Slices, value
/// objects and plumbing are internal, so another domain cannot call a slice even when it lists the
/// dependency (domains/CLAUDE.md rules 1 and 2). Adding a public type means adding it here, where
/// a reviewer sees it.
/// </summary>
public sealed class PublicSurfaceTests
{
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        // identity: the module; UserDirectory with the record it returns (UserRef); IProfileSink, the one port it declares (membership supplies it); IdentityCommands (published commands: the email change, the link's lock and retirement of a user).
        // Also IMemberErasure, the second port (membership supplies it: account deletion anonymises its tables).
        ["identity"] = ["IdentityModule", "UserDirectory", "UserRef", "IProfileSink", "IMemberErasure", "IdentityCommands"],
        // access: the module; Permissions (the interface every domain calls) and the types in its signatures
        // (AccessTarget, Reach, SearchReach, UserAccess, AccessScopes); IClassScopes, the one port classes will supply, with the
        // two records it returns (ClassMemberships, ClassFacts); AccessCommands (published commands: removing a role); TeamChanges (the published command and read of teams for a connected AI app) with the change it takes, and the line and result it answers; MeetingReports (the published read of the meetings report for a connected AI app). Nothing else.
        ["access"] =
        [
            "AccessModule", "Permissions", "AccessTarget", "Reach", "SearchReach", "UserAccess", "AccessScopes",
            "IClassScopes", "ClassMemberships", "ClassFacts", "AccessCommands", "TeamChanges", "TeamChangeAsk", "MeetingReports",
        ],
        // platform: the module; Lookups and Geo (read interfaces) with the two records Geo returns (GeoCountryInfo, GeoPlace); PlatformCommands (published commands: the admin audit row, the delivery queue's claim and result commands) with the record the claim returns (ClaimedMessage) and the one a report run takes (ReportRun); ReportMessages (the record of the WhatsApp messages opened from the saved reports) with the record it takes, its result and the last opening it answers; MadeReports (the reports people make and the questions they asked, kept here so that account deletion reaches them) with the records it answers and the result of a save; ReportHistory (the runs of each person's reports, kept here for the same reason) with the run it takes and the run and entry it answers; ReportExport (xlsx and PDF downloads) with the types in its signatures (ReportFormat, ReportSection); ConnectedChanges (the proposals and the record of the changes made through AI apps) with the records it takes and answers; FeedbackChanges (listing, previewing and making the changes of feedback asked for through AI apps); IFeedbackNotice with its record, the port notifications supplies to tell a member that their feedback is handled or their request recorded.
        ["platform"] = ["PlatformModule", "Lookups", "Geo", "GeoCountryInfo", "GeoPlace", "PlatformCommands", "ClaimedMessage", "ReportExport", "ReportFormat", "ReportSection", "IFeedbackNotice", "FeedbackNotice", "ReportRun", "ReportMessages", "ReportMessageOpened", "ReportMessageResult", "ReportMessageOpening", "MadeReports", "MadeReportSaved", "MadeReportSaving", "ReportQuestion", "ReportHistory", "ReportHistoryRun", "ReportHistoryRow", "ReportHistoryItem", "ConnectedChanges", "ProposedChange", "StoredChange", "MadeChange", "MadeChanges", "FeedbackChanges"],
        // membership: the module; MemberNames (read interface); IClassEnrolments, the one port classes will supply; MembershipCommands (published commands).
        ["membership"] = ["MembershipModule", "MemberNames", "IClassEnrolments", "MembershipCommands"],
        ["content"] = ["ContentModule"],
        // classes: the module; ClassReports (the class data reporting runs its saved reports over, already limited to the reader) with its source, what is asked of it and the records it returns; ClassLookups (the people and class lookups of a connected AI app) with the same.
        ["classes"] =
        [
            "ClassesModule", "ClassReports", "RecordAsk", "RecordAttendance", "RecordMcq", "RecordMcqs", "RecordRecited", "RecordRecitation", "StudentRecord", "RecordResult", "ClassLookups", "PeopleAsk", "PersonClass", "FoundPerson", "PeopleResult", "ClassAsk", "ClosedHow", "FoundClass", "ClassTime", "ClassDetails", "ClassChanges", "ClassesResult", "McqAsk", "FoundMcq", "McqsResult", "AttendanceAsk", "AttendanceData", "AttendanceResult", "AttendedStudent", "AttendedDay", "ClassReportSource", "ClassReportAsk", "ClassReportData", "ClassReportResult", "ReportClass", "ListedClass", "ReportItem", "McqItem", "ClassCounts", "HeldCounts", "McqCounts", "TeacherMessage", "TeacherMessageResult",
        ],
        ["reporting"] = ["ReportingModule"],
        // assessment: the module; AssessmentCommands (published commands: moving a member's quiz records, and account deletion's emptying of a winner's name and city).
        ["assessment"] = ["AssessmentModule", "AssessmentCommands"],
        // notifications: the module; NotificationsErasure (account deletion deletes a member's devices); NotificationsCommands (announce to members) with the record it takes (Announcement) and the one it answers (AnnounceResult); IConductionReport with its two records is the port classes supplies for the WhatsApp reminder runs.
        ["notifications"] = ["NotificationsModule", "NotificationsErasure", "NotificationsCommands", "Announcement", "AnnounceResult", "IConductionReport", "ConductionQuery", "ConductionMessage"],
        ["search"] = ["SearchModule"],
    };

    public static IEnumerable<string> ModuleNames() => Modules.All.Select(m => m.Name);

    [TestCaseSource(nameof(ModuleNames))]
    public void Module_exposes_only_its_listed_public_types(string name)
    {
        Assert.That(Allowed.ContainsKey(name), Is.True, "No public surface listed for " + name + ": add it to Allowed.");
        var module = Modules.All.Single(m => m.Name == name);

        var exposed = module.Assembly.GetExportedTypes()
            .Where(t => !IsEfMigration(t))
            .Select(t => t.Name)
            .Order()
            .ToList();

        Assert.That(exposed, Is.EqualTo(Allowed[name].Order().ToList()));
    }

    /// <summary>
    /// EF Core generates migration classes (and may generate the model snapshot) as public, and only
    /// EF uses them, so they are not part of a domain's surface. Matched by base type, not by
    /// namespace, so nothing else can hide in a Migrations folder.
    /// </summary>
    private static bool IsEfMigration(Type type) =>
        type.BaseType?.FullName is "Microsoft.EntityFrameworkCore.Migrations.Migration"
            or "Microsoft.EntityFrameworkCore.Infrastructure.ModelSnapshot";
}

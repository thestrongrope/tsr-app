using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Identity.Api;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>Closing a team or a group, account deletion, the locks and the pool (TEAM R40, R58).</summary>
public sealed partial class MeetingsTests
{
    private async Task DeleteAccountAsync(int token)
    {
        var request = await TestDeletionKit.AddRequestAsync(token);
        await OkAsync(Super, HttpMethod.Post, $"/admin/deletion-requests/{request}/complete", "{}");
    }

    private static async Task<long> RowsAboutAsync(int token) =>
        await CountAsync("access.meeting_people", $"token = {token} or stands_in_for @> array[{token}]")
        + await CountAsync("access.meetings", $"led_by = {token}")
        + await CountAsync("access.meeting_changes", $"token = {token}");

    [Test]
    public async Task TC_R40_01_a_deletion_leaves_no_row_holding_their_number_and_the_meetings_stand()
    {
        var held = await GroupMeetingAsync(Past);
        var body = TeamBody(Next);
        body["led_by_number"] = Coord;
        var coming = await ScheduledAsync(Coord, body);
        await RecordAsync(held, Lead, Marks((Coord, "absent"), (StandIn, "present"), (Guest, "present")), "m");
        await RecordAsync(held, Lead, Marks((Coord, "present"), (StandIn, "present"), (Guest, "present")), "m");
        Assert.That(await RowsAboutAsync(Coord), Is.GreaterThan(3));

        await DeleteAccountAsync(Coord);

        Assert.That(await RowsAboutAsync(Coord), Is.Zero);
        Assert.That(await CountAsync("access.meetings"), Is.EqualTo(2));
        Assert.That((await OpenAsync(coming, DataAdmin))["led_by"], Is.Null);
        Assert.That(Names(await OpenAsync(held, Lead)), Is.EqualTo(Of("Mt Guest", "Mt Lead", "Mt Second", "Mt Standin")));
    }

    [Test]
    public async Task TC_R58_01_closing_a_team_cancels_its_coming_meetings_and_keeps_the_past_ones()
    {
        var held = await TeamMeetingAsync(Past);
        var coming = await TeamMeetingAsync();
        var ofGroup = await GroupMeetingAsync();
        await RecordAsync(held, Coord, minutes: "m");

        await OkAsync(Super, HttpMethod.Post, $"/admin/teams/{team}/close", "{}");

        Assert.That((await MineAsync(Member)).Select(m => $"{m["id"]}:{m["status"]}:{m["cancel_reason"]}"), Is.EqualTo(Of($"{held}:held:", $"{coming}:cancelled:The team was closed.")));
        Assert.That(await CountAsync("access.meetings", $"id = {ofGroup} and status = 'planned'"), Is.EqualTo(1));
        Refused(await CancelAsync(coming, Coord), HttpStatusCode.Forbidden, NotTeamRunner);
        Refused(await ScheduleAsync(Coord, TeamBody("2027-03-15")), HttpStatusCode.NotFound, "Team not found");
        Assert.That(await CountAsync("access.meeting_changes", $"meeting_id = {coming} and change = 'cancelled'"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_R58_01_closing_a_group_cancels_its_coming_meetings_and_keeps_the_past_ones()
    {
        var body = GroupBody(Past);
        body["led_by_number"] = Coord2;
        var held = await ScheduledAsync(Lead, body);
        var coming = await GroupMeetingAsync();
        await RecordAsync(held, Lead, minutes: "m");

        await OkAsync(Super, HttpMethod.Post, $"/admin/team-groups/{group}/close", "{}");

        Assert.That((await MineAsync(Coord2)).Select(m => $"{m["id"]}:{m["status"]}:{m["cancel_reason"]}"), Is.EqualTo(Of($"{held}:held:", $"{coming}:cancelled:The group was closed.")));
        Refused(await RecordAsync(held, Lead), HttpStatusCode.Forbidden, NotLeader);
        Refused(await RecordAsync(held, Coord2), HttpStatusCode.Forbidden, NotLeader);
        Assert.That((string)(await OpenAsync(held, Lead))["minutes"]!, Is.EqualTo("m"));
    }

    // Holds the member's lock as an account deletion does, and shows that the write waits for it before it writes a row about them.
    private static async Task WaitsForMemberLockAsync(int token, Func<Task<MembershipTestKit.Reply>> write)
    {
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var holder = await connection.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand($"select pg_advisory_xact_lock(6001, {token})", connection, holder))
        {
            await hold.ExecuteNonQueryAsync();
        }

        var before = await WrittenAsync();
        var pending = write();
        await Assert.ThatAsync(() => pending.WaitAsync(TimeSpan.FromSeconds(1.5)), Throws.InstanceOf<TimeoutException>());
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
        await holder.CommitAsync();
        var reply = await pending;
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    [Test]
    public async Task TC_R27_02_who_may_not_write_is_refused_without_waiting_for_a_lock()
    {
        var ofTeam = await TeamMeetingAsync();
        var ofGroup = await GroupMeetingAsync();
        var past = await TeamMeetingAsync(Past);
        (int, string?)[] many = [.. Enumerable.Range(Stranger, 21).Select(number => (number, (string?)"present"))];
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var holder = await connection.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand($"select pg_advisory_xact_lock(6002), pg_advisory_xact_lock(6001, {Stranger})", connection, holder))
        {
            await hold.ExecuteNonQueryAsync();
        }

        var limit = TimeSpan.FromSeconds(3);
        Refused(await RecordAsync(past, Coord, Marks(many)).WaitAsync(limit), HttpStatusCode.TooManyRequests, "Too many lookups. Please wait a minute and try again.");
        await using (var hold = new NpgsqlCommand($"select 1 from access.teams where id = {team} for update", connection, holder))
        {
            await hold.ExecuteNonQueryAsync();
        }

        Refused(await ScheduleAsync(Stranger, GroupBody(Next, "15:00")).WaitAsync(limit), HttpStatusCode.NotFound, "Group not found");
        Refused(await ScheduleAsync(Stranger, TeamBody(Next, "15:00")).WaitAsync(limit), HttpStatusCode.NotFound, "Team not found");
        Refused(await CancelAsync(ofGroup, Stranger).WaitAsync(limit), HttpStatusCode.NotFound, NotFound);
        Refused(await CancelAsync(ofTeam, Stranger).WaitAsync(limit), HttpStatusCode.NotFound, NotFound);
    }

    [Test]
    public async Task TC_R40_02_recording_adding_and_closing_wait_for_the_members_lock()
    {
        var past = await TeamMeetingAsync(Past);
        var coming = await TeamMeetingAsync();

        await WaitsForMemberLockAsync(Member, () => RecordAsync(past, Coord));
        await WaitsForMemberLockAsync(Guest, () => InviteAsync(coming, Guest, Coord));
        await WaitsForMemberLockAsync(Member, () => kit.SendAsync(Super, HttpMethod.Post, $"/admin/teams/{team}/close", "{}"));
    }

    [Test]
    public async Task TC_R40_03_a_deletion_a_closing_and_a_recording_at_once_never_deadlock_or_leave_a_row_about_the_deleted_person([Range(1, 6)] int round)
    {
        var body = GroupBody(Past);
        body["led_by_number"] = Coord;
        var ofGroup = await ScheduledAsync(Lead, body);
        var past = await TeamMeetingAsync(Past);
        await TeamMeetingAsync();
        await GroupMeetingAsync();
        var request = await TestDeletionKit.AddRequestAsync(Coord);
        var closes = round % 2 == 0 ? $"/admin/teams/{team}/close" : $"/admin/team-groups/{group}/close";

        var replies = await Task.WhenAll(
            kit.SendAsync(Super, HttpMethod.Post, $"/admin/deletion-requests/{request}/complete", "{}"),
            kit.SendAsync(Super, HttpMethod.Post, closes, "{}"),
            RecordAsync(ofGroup, Lead, Marks((StandIn, "present")), "g"),
            RecordAsync(past, DataAdmin, Marks((Member, "present")), "t"));

        Assert.That(replies.Select(r => (int)r.Status), Is.All.LessThan(500), string.Join(' ', replies.Select(r => r.Body)));
        Assert.That(replies[0].Status, Is.EqualTo(HttpStatusCode.OK), replies[0].Body);
        Assert.That(replies[1].Status, Is.EqualTo(HttpStatusCode.OK), replies[1].Body);
        Assert.That(await RowsAboutAsync(Coord), Is.Zero);
    }

    [Test]
    public async Task TC_R21_03_every_meeting_route_answers_with_a_pool_of_one_connection()
    {
        using var one = new MembershipTestKit(services =>
        {
            services.AddSingleton<IFirebaseAccounts>(new FakeFirebase());
            services.AddSingleton<TimeProvider>(clock);
            services.AddSingleton<NpgsqlDataSource>(provider =>
            {
                var connection = new NpgsqlConnectionStringBuilder(provider.GetRequiredService<DbSettings>().ConnectionString) { Pooling = true, MaxPoolSize = 1, Timeout = 5, CommandTimeout = 5 };
                return new NpgsqlSlimDataSourceBuilder(connection.ConnectionString).EnableArrays().EnableTransportSecurity().Build();
            });
        });
        var id = await TeamMeetingAsync(Past);
        var other = await TeamMeetingAsync();
        var routes = new (HttpMethod Method, string Path, string? Json)[]
        {
            (HttpMethod.Get, $"{Meetings}?from={Past}&to={Next}", null),
            (HttpMethod.Get, $"{Meetings}/{id}", null),
            (HttpMethod.Post, Meetings, TeamBody("2027-03-15").ToJsonString()),
            (HttpMethod.Patch, $"{Meetings}/{other}", """{"place":"x"}"""),
            (HttpMethod.Get, $"{Meetings}/{other}/person?number={Guest}", null),
            (HttpMethod.Post, $"{Meetings}/{other}/people", $$"""{"number":{{Guest}}}"""),
            (HttpMethod.Delete, $"{Meetings}/{other}/people/{Guest}", null),
            (HttpMethod.Post, $"{Meetings}/{other}/cancel", """{"reason":"r"}"""),
            (HttpMethod.Post, $"{Meetings}/{id}/record", """{"marks":[]}"""),
        };

        foreach (var (method, path, json) in routes)
        {
            var reply = await one.SendAsync(Coord, method, path, json);
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), path + " " + reply.Body);
        }
    }
}

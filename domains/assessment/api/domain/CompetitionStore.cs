using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>A quiz as the database holds it.</summary>
internal sealed record StoredCompetition(
    int Id, int Version, string State, Competition Settings, IReadOnlyList<CompetitionEpisode> Episodes, string? BannerUrl, string? FrameUrl, bool EntriesClosed);

/// <summary>
/// The tables of the quiz competitions (assessment.competitions, competition_episodes, competition_questions). A change locks the quiz row first and is made at the version the admin read,
/// so of two admins the second is refused instead of replacing the first one's save.
/// </summary>
internal static class CompetitionStore
{
    private const int MaxRows = 100;

    public static IResult Changed() =>
        Problem.Detail(StatusCodes.Status409Conflict, "Someone else saved this quiz. Open it again and make your change there.");

    /// <summary>Locks the quiz until the transaction ends and answers its version, or null when there is none.</summary>
    public static Task<int?> LockAsync(DbTx tx, int id, CancellationToken ct) =>
        tx.ScalarAsync<int>($"select version from assessment.competitions where id = {id} for update", ct);

    /// <summary>Keeps a change of the quiz out until the transaction ends; several entries share it. Null when there is no quiz.</summary>
    public static Task<int?> ShareAsync(DbTx tx, int id, CancellationToken ct) =>
        tx.ScalarAsync<int>($"select version from assessment.competitions where id = {id} for share", ct);

    public static async Task<StoredCompetition?> FindAsync(DbTx tx, int id, CancellationToken ct)
    {
        // The version first: a save between the two reads then leaves the reader with an old version, which the next save refuses.
        var found = await tx.ListAsync(
            $"""
            select version as "Version", state::text as "State", kind::text as "Kind", title::text as "Title", series::text as "Series",
                   registration_at as "RegistrationAt", ends_at as "EndsAt", leaves_home_at as "LeavesHomeAt",
                   passing_percent as "PassingPercent", prizes::text as "Prizes", excluded_countries as "Countries", minimum_episodes as "Minimum",
                   recent_winner_episodes as "Recent", rules_text as "RulesText", entries_closed_at is not null as "EntriesClosed",
                   (select p.key::text from assessment.competition_pictures p where p.competition_id = {id} and p.slot = 'banner') as "BannerKey",
                   (select p.key::text from assessment.competition_pictures p where p.competition_id = {id} and p.slot = 'frame') as "FrameKey"
            from assessment.competitions where id = {id}
            """,
            row => new StoredCompetition(
                id,
                row.Int("Version"),
                row.Text("State"),
                new Competition(
                    row.Text("Kind"),
                    row.Text("Title"),
                    row.Text("Series"),
                    row.InstantOrNull("RegistrationAt"),
                    row.InstantOrNull("EndsAt"),
                    row.InstantOrNull("LeavesHomeAt"),
                    row.Int("PassingPercent"),
                    JsonSerializer.Deserialize(row.Text("Prizes"), AssessmentJson.Competitions.IReadOnlyListPrize)!,
                    row.TextArray("Countries"),
                    row.IntOrNull("Minimum"),
                    row.Int("Recent"),
                    row.Text("RulesText")),
                [],
                CompetitionPictureStore.Address(id, PictureSlot.Banner, row.TextOrNull("BannerKey")),
                CompetitionPictureStore.Address(id, PictureSlot.Frame, row.TextOrNull("FrameKey")),
                row.Bool("EntriesClosed")),
            ct);
        return found.Count == 0 ? null : found[0] with { Episodes = await EpisodesAsync(tx, id, ct) };
    }

    /// <summary>A new quiz in testing with <paramref name="episodes"/> episodes that have no start and no question.</summary>
    public static async Task<int> InsertAsync(DbTx tx, Competition quiz, int episodes, int token, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var id = (await tx.ScalarAsync<int>(
            $"""
            insert into assessment.competitions
                (kind, title, series, registration_at, ends_at, leaves_home_at, passing_percent, prizes, excluded_countries,
                 minimum_episodes, recent_winner_episodes, rules_text, state, version, created_at, created_by, updated_at, updated_by)
            values ({quiz.Kind}, {quiz.Title}, {quiz.Series}, {quiz.RegistrationAt}, {quiz.EndsAt},
                    {quiz.LeavesHomeAt}, {quiz.PassingPercent}, {Json(quiz.Prizes)}::jsonb, {quiz.ExcludedCountries.ToArray()}, {quiz.MinimumEpisodes}, {quiz.RecentWinnerEpisodes}, {quiz.RulesText},
                    'testing', 1,
                    {now}, {token}, {now}, {token})
            returning id
            """,
            ct))!.Value;
        await tx.ExecuteAsync($"insert into assessment.competition_episodes (competition_id, number) select {id}, n from generate_series(1, {episodes}) n", ct);
        return id;
    }

    /// <summary>Saves the settings as the next version. The kind and the series stay.</summary>
    public static Task<int> UpdateAsync(DbTx tx, int id, Competition quiz, int token, TimeProvider clock, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"""
            update assessment.competitions
            set title = {quiz.Title},
                registration_at = {quiz.RegistrationAt}, ends_at = {quiz.EndsAt}, leaves_home_at = {quiz.LeavesHomeAt}, passing_percent = {quiz.PassingPercent},
                prizes = {Json(quiz.Prizes)}::jsonb, excluded_countries = {quiz.ExcludedCountries.ToArray()}, minimum_episodes = {quiz.MinimumEpisodes},
                recent_winner_episodes = {quiz.RecentWinnerEpisodes}, rules_text = {quiz.RulesText}, version = version + 1, updated_at = {clock.GetUtcNow()}, updated_by = {token}
            where id = {id}
            """,
            ct);

    /// <summary>What a picked theme gives the quiz besides its pictures, as the next version.</summary>
    public static Task<int> SetThemeAsync(DbTx tx, int id, string series, string rulesText, int token, TimeProvider clock, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"update assessment.competitions set series = {series}, rules_text = {rulesText}, version = version + 1, updated_at = {clock.GetUtcNow()}, updated_by = {token} where id = {id}",
            ct);

    /// <summary>The next version of a quiz whose questions changed.</summary>
    public static Task<int> TouchAsync(DbTx tx, int id, int token, TimeProvider clock, CancellationToken ct) =>
        tx.ExecuteAsync($"update assessment.competitions set version = version + 1, updated_at = {clock.GetUtcNow()}, updated_by = {token} where id = {id}", ct);

    /// <summary>Makes the quiz's episodes those of <paramref name="episodes"/>: a kept one moves with its questions, a left out one goes with them.</summary>
    public static async Task SaveEpisodesAsync(DbTx tx, int id, IReadOnlyList<CompetitionEpisode> episodes, CancellationToken ct)
    {
        int[] kept = [.. episodes.Select(e => e.Id).OfType<int>()];
        await tx.ExecuteAsync($"delete from assessment.competition_episodes where competition_id = {id} and id <> all({kept})", ct);
        // Out of the way first: two episodes may swap numbers, and a number is used once.
        await tx.ExecuteAsync($"update assessment.competition_episodes set number = -number where competition_id = {id}", ct);
        foreach (var episode in episodes)
        {
            await tx.ExecuteAsync(
                episode.Id is { } existing
                    ? (Sql)$"update assessment.competition_episodes set number = {episode.Number}, starts_at = {episode.StartsAt} where id = {existing} and competition_id = {id}"
                    : (Sql)$"insert into assessment.competition_episodes (competition_id, number, starts_at) values ({id}, {episode.Number}, {episode.StartsAt})",
                ct);
        }
    }

    public static Task<List<CompetitionQuestion>> QuestionsAsync(DbTx tx, int episodeId, CancellationToken ct) =>
        tx.ListAsync(
            $"""
            select id as "Id", text::text as "Text", options::text as "Options", correct_option as "Correct"
            from assessment.competition_questions where episode_id = {episodeId} order by position limit {MaxRows}
            """,
            row => new CompetitionQuestion(
                row.Text("Text"), JsonSerializer.Deserialize(row.Text("Options"), AssessmentJson.Competitions.TextList)!, row.Int("Correct"), row.Int("Id")),
            ct);

    /// <summary>Makes the episode's questions those of <paramref name="questions"/>, in that order: a kept one keeps its id, a left out one goes.</summary>
    public static async Task SaveQuestionsAsync(DbTx tx, int episodeId, IReadOnlyList<CompetitionQuestion> questions, CancellationToken ct)
    {
        int[] kept = [.. questions.Select(q => q.Id).OfType<int>()];
        await tx.ExecuteAsync($"delete from assessment.competition_questions where episode_id = {episodeId} and id <> all({kept})", ct);
        // Out of the way first: two questions may swap places, and a position is used once.
        await tx.ExecuteAsync($"update assessment.competition_questions set position = -position where episode_id = {episodeId}", ct);
        foreach (var (question, index) in questions.Select((q, i) => (q, i)))
        {
            var options = JsonSerializer.Serialize([.. question.Options!.Select(o => o!)], AssessmentJson.Competitions.TextList);
            await tx.ExecuteAsync(
                question.Id is { } existing
                    ? (Sql)$"""
                        update assessment.competition_questions set position = {index + 1}, text = {question.Text}, options = {options}::jsonb, correct_option = {question.CorrectOption}
                        where id = {existing} and episode_id = {episodeId}
                        """
                    : (Sql)$"""
                        insert into assessment.competition_questions (episode_id, position, text, options, correct_option)
                        values ({episodeId}, {index + 1}, {question.Text}, {options}::jsonb, {question.CorrectOption})
                        """,
                ct);
        }
    }

    /// <summary>Changes the state as the next version. Making a quiz live also opens its entries, so members are never told about a closed quiz.</summary>
    public static async Task SetStateAsync(DbTx tx, int id, string state, int token, TimeProvider clock, CancellationToken ct)
    {
        var live = state == Competition.Live;
        await tx.ExecuteAsync(
            $"""
            update assessment.competitions set state = {state}, entries_closed_at = case when {live} then null else entries_closed_at end,
                version = version + 1, updated_at = {clock.GetUtcNow()}, updated_by = {token} where id = {id}
            """,
            ct);
    }

    /// <summary>Closes all entries, or opens them again, as the next version. The dates stay.</summary>
    public static async Task SetEntriesClosedAsync(DbTx tx, int id, bool closed, int token, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        DateTimeOffset? closedAt = closed ? now : null;
        await tx.ExecuteAsync(
            $"update assessment.competitions set entries_closed_at = {closedAt}, version = version + 1, updated_at = {now}, updated_by = {token} where id = {id}", ct);
    }

    public static async Task<bool> WasAnnouncedAsync(DbTx tx, int id, CancellationToken ct) =>
        (await tx.ScalarAsync<bool>($"select announced_at is not null from assessment.competitions where id = {id}", ct))!.Value;

    public static async Task SetAnnouncedAsync(DbTx tx, int id, DateTimeOffset at, CancellationToken ct) =>
        await tx.ExecuteAsync($"update assessment.competitions set announced_at = {at} where id = {id}", ct);

    public static async Task<CompetitionPage> ListAsync(DbTx tx, Paging paging, TimeProvider clock, CancellationToken ct)
    {
        var total = (await tx.ScalarAsync<int>($"select count(*)::int from assessment.competitions", ct))!.Value;
        var items = await tx.ListAsync(
            $"""
            select id as "Id", kind::text as "Kind", title::text as "Title", series::text as "Series", state::text as "State", ends_at as "EndsAt"
            from assessment.competitions order by id desc limit {paging.PageSize} offset {paging.Offset}
            """,
            row => new CompetitionItem(
                row.Int("Id"), row.Text("Kind"), row.Text("Title"), row.Text("Series"), row.Text("State"), CompetitionBody.InIndia(row.InstantOrNull("EndsAt"))),
            ct);
        var warnings = await CompetitionWarnings.OfAsync(tx, [.. items.Select(i => i.Id)], clock, ct);
        items = [.. items.Select(i => warnings.TryGetValue(i.Id, out var sentences) ? i with { Warning = string.Join(' ', sentences) } : i)];
        var hasNext = (decimal)(paging.Page - 1) * paging.PageSize + items.Count < total;
        return new CompetitionPage(total, paging.Page, paging.PageSize, hasNext, items);
    }

    public static Task EventAsync(DbTx tx, int id, string action, TimeProvider clock, CancellationToken ct) =>
        Outbox.WriteAsync(tx, "assessment.competition_changed", new CompetitionChanged(id, action), AssessmentJson.Default.CompetitionChanged, clock, ct);

    private static Task<List<CompetitionEpisode>> EpisodesAsync(DbTx tx, int id, CancellationToken ct) =>
        tx.ListAsync(
            $"""
            select e.id as "Id", e.number as "Number", e.starts_at as "StartsAt",
                   (select count(*)::int from assessment.competition_questions q where q.episode_id = e.id) as "Questions"
            from assessment.competition_episodes e where e.competition_id = {id} order by e.number limit {MaxRows}
            """,
            row => new CompetitionEpisode(row.Int("Id"), row.Int("Number"), row.InstantOrNull("StartsAt"), row.Int("Questions")),
            ct);

    private static string Json(IReadOnlyList<Prize> prizes) => JsonSerializer.Serialize(prizes, AssessmentJson.Competitions.IReadOnlyListPrize);
}

using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// The quiz themes (assessment.competition_themes) and their pictures (competition_theme_pictures). A quiz that picks a theme takes copies, so nothing here
/// is read for a quiz afterwards. A change locks the theme row first; a pick shares it, so it never copies half of a change.
/// </summary>
internal static class CompetitionThemeStore
{
    public const int MaxThemes = 100;

    public static IResult NotFound() => Problem.Detail(StatusCodes.Status404NotFound, "Theme not found");

    public static IResult NameInUse() => Problem.Detail(StatusCodes.Status409Conflict, "A theme already has this name.");

    public static string? Address(int themeId, string slot, string? key) => key is null ? null : $"/competition-themes/{themeId}/pictures/{slot}/{key}";

    /// <summary>Locks the theme until the transaction ends and answers its version, or null when there is none.</summary>
    public static Task<int?> LockAsync(DbTx tx, int id, CancellationToken ct) =>
        tx.ScalarAsync<int>($"select version from assessment.competition_themes where id = {id} for update", ct);

    public static Task<int?> ShareAsync(DbTx tx, int id, CancellationToken ct) =>
        tx.ScalarAsync<int>($"select version from assessment.competition_themes where id = {id} for share", ct);

    public static async Task<IReadOnlyList<ThemeBody>> ListAsync(DbTx tx, CancellationToken ct) =>
        await tx.ListAsync(
            $"""
            select t.id as "Id", t.version as "Version", t.name::text as "Name", t.rules_text as "RulesText",
                   (select p.key::text from assessment.competition_theme_pictures p where p.theme_id = t.id and p.slot = 'banner') as "BannerKey",
                   (select p.key::text from assessment.competition_theme_pictures p where p.theme_id = t.id and p.slot = 'frame') as "FrameKey"
            from assessment.competition_themes t order by t.name limit {MaxThemes}
            """,
            row =>
            {
                var id = row.Int("Id");
                return new ThemeBody(
                    id,
                    row.Int("Version"),
                    row.Text("Name"),
                    row.Text("RulesText"),
                    Address(id, PictureSlot.Banner, row.TextOrNull("BannerKey")),
                    Address(id, PictureSlot.Frame, row.TextOrNull("FrameKey")));
            },
            ct);

    public static async Task<ThemeBody?> FindAsync(DbTx tx, int id, CancellationToken ct) =>
        (await ListAsync(tx, ct)).FirstOrDefault(theme => theme.Id == id);

    public static async Task<int> CountAsync(DbTx tx, CancellationToken ct) =>
        (await tx.ScalarAsync<int>($"select count(*)::int from assessment.competition_themes", ct))!.Value;

    /// <summary>The new theme's id, or null when its name is in use.</summary>
    public static Task<int?> InsertAsync(DbTx tx, string name, string rulesText, int token, TimeProvider clock, CancellationToken ct) =>
        tx.ScalarAsync<int>(
            $"""
            insert into assessment.competition_themes (name, rules_text, version, updated_at, updated_by)
            values ({name}, {rulesText}, 1, {clock.GetUtcNow()}, {token})
            on conflict (name) do nothing
            returning id
            """,
            ct);

    public static Task<int> UpdateAsync(DbTx tx, int id, string name, string rulesText, int token, TimeProvider clock, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"""
            update assessment.competition_themes
            set name = {name}, rules_text = {rulesText}, version = version + 1, updated_at = {clock.GetUtcNow()}, updated_by = {token}
            where id = {id}
            """,
            ct);

    public static Task<int> DeleteAsync(DbTx tx, int id, CancellationToken ct) =>
        tx.ExecuteAsync($"delete from assessment.competition_themes where id = {id}", ct);

    public static async Task<string> SavePictureAsync(DbTx tx, int themeId, string slot, Picture picture, int token, TimeProvider clock, CancellationToken ct)
    {
        var key = PictureUpload.NewKey();
        await tx.ExecuteAsync(
            $"""
            insert into assessment.competition_theme_pictures (theme_id, slot, key, content_type, image, changed_at, changed_by)
            values ({themeId}, {slot}, {key}, {picture.ContentType}, {picture.Image}, {clock.GetUtcNow()}, {token})
            on conflict (theme_id, slot) do update
                set key = excluded.key, content_type = excluded.content_type, image = excluded.image, changed_at = excluded.changed_at, changed_by = excluded.changed_by
            """,
            ct);
        return Address(themeId, slot, key)!;
    }

    public static Task<int> DeletePictureAsync(DbTx tx, int themeId, string slot, CancellationToken ct) =>
        tx.ExecuteAsync($"delete from assessment.competition_theme_pictures where theme_id = {themeId} and slot = {slot}", ct);

    public static async Task<Picture?> FindPictureAsync(DbTx tx, int themeId, string slot, string key, CancellationToken ct)
    {
        var found = await tx.ListAsync(
            $"""
            select content_type::text as "ContentType", image as "Image"
            from assessment.competition_theme_pictures where theme_id = {themeId} and slot = {slot} and key = {key}
            """,
            row => new Picture(row.Text("ContentType"), row.Bytes("Image")),
            ct);
        return found.Count == 0 ? null : found[0];
    }
}

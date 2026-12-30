using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// assessment.competition_pictures: a quiz's pictures, one for each slot, in a table of its own so that reading a quiz never reads them (a read asks for the keys alone).
/// Each upload has a new key (domain/PictureUpload.cs).
/// </summary>
internal static class CompetitionPictureStore
{
    public static string? Address(int competitionId, string slot, string? key) => key is null ? null : $"/competitions/{competitionId}/pictures/{slot}/{key}";

    public static async Task<string> SaveAsync(DbTx tx, int competitionId, string slot, Picture picture, int token, TimeProvider clock, CancellationToken ct)
    {
        var key = PictureUpload.NewKey();
        await tx.ExecuteAsync(
            $"""
            insert into assessment.competition_pictures (competition_id, slot, key, content_type, image, changed_at, changed_by)
            values ({competitionId}, {slot}, {key}, {picture.ContentType}, {picture.Image}, {clock.GetUtcNow()}, {token})
            on conflict (competition_id, slot) do update
                set key = excluded.key, content_type = excluded.content_type, image = excluded.image, changed_at = excluded.changed_at, changed_by = excluded.changed_by
            """,
            ct);
        return Address(competitionId, slot, key)!;
    }

    /// <summary>Gives <paramref name="to"/> the pictures of <paramref name="from"/>, each at a key of its own.</summary>
    public static async Task CopyAsync(DbTx tx, int from, int to, int token, TimeProvider clock, CancellationToken ct)
    {
        foreach (var slot in PictureSlot.All)
        {
            await tx.ExecuteAsync(
                $"""
                insert into assessment.competition_pictures (competition_id, slot, key, content_type, image, changed_at, changed_by)
                select {to}, slot, {PictureUpload.NewKey()}, content_type, image, {clock.GetUtcNow()}, {token}
                from assessment.competition_pictures where competition_id = {from} and slot = {slot}
                """,
                ct);
        }
    }

    /// <summary>Makes the quiz's pictures those of the theme: a slot the theme leaves empty is emptied.</summary>
    public static async Task TakeFromThemeAsync(DbTx tx, int themeId, int competitionId, int token, TimeProvider clock, CancellationToken ct)
    {
        await tx.ExecuteAsync($"delete from assessment.competition_pictures where competition_id = {competitionId}", ct);
        foreach (var slot in PictureSlot.All)
        {
            await tx.ExecuteAsync(
                $"""
                insert into assessment.competition_pictures (competition_id, slot, key, content_type, image, changed_at, changed_by)
                select {competitionId}, slot, {PictureUpload.NewKey()}, content_type, image, {clock.GetUtcNow()}, {token}
                from assessment.competition_theme_pictures where theme_id = {themeId} and slot = {slot}
                """,
                ct);
        }
    }

    public static Task<int> DeleteAsync(DbTx tx, int competitionId, string slot, CancellationToken ct) =>
        tx.ExecuteAsync($"delete from assessment.competition_pictures where competition_id = {competitionId} and slot = {slot}", ct);

    /// <summary>The picture at this address, or null: an old or wrong key finds nothing.</summary>
    public static async Task<Picture?> FindAsync(DbTx tx, int competitionId, string slot, string key, CancellationToken ct)
    {
        var found = await tx.ListAsync(
            $"""
            select content_type::text as "ContentType", image as "Image"
            from assessment.competition_pictures where competition_id = {competitionId} and slot = {slot} and key = {key}
            """,
            row => new Picture(row.Text("ContentType"), row.Bytes("Image")),
            ct);
        return found.Count == 0 ? null : found[0];
    }
}

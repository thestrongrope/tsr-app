using System.Security.Cryptography;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>A banner as it is served.</summary>
internal sealed record Banner(string ContentType, byte[] Image);

/// <summary>
/// assessment.competition_banners: one picture for a quiz, in a table of its own so that reading a quiz never reads it (a read asks for the key alone).
/// Each upload has a new unguessable key, which is what makes its public address safe to cache for long.
/// </summary>
internal static class CompetitionBannerStore
{
    public static string? Address(int competitionId, string? key) => key is null ? null : $"/competitions/{competitionId}/banner/{key}";

    public static async Task<string> SaveAsync(DbTx tx, int competitionId, string contentType, byte[] image, int token, TimeProvider clock, CancellationToken ct)
    {
        var key = NewKey();
        await tx.ExecuteAsync(
            $"""
            insert into assessment.competition_banners (competition_id, key, content_type, image, changed_at, changed_by)
            values ({competitionId}, {key}, {contentType}, {image}, {clock.GetUtcNow()}, {token})
            on conflict (competition_id) do update
                set key = excluded.key, content_type = excluded.content_type, image = excluded.image, changed_at = excluded.changed_at, changed_by = excluded.changed_by
            """,
            ct);
        return Address(competitionId, key)!;
    }

    /// <summary>Gives <paramref name="to"/> the picture of <paramref name="from"/>, if it has one, at a key of its own.</summary>
    public static Task<int> CopyAsync(DbTx tx, int from, int to, int token, TimeProvider clock, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"""
            insert into assessment.competition_banners (competition_id, key, content_type, image, changed_at, changed_by)
            select {to}, {NewKey()}, content_type, image, {clock.GetUtcNow()}, {token} from assessment.competition_banners where competition_id = {from}
            """,
            ct);

    public static Task<int> DeleteAsync(DbTx tx, int competitionId, CancellationToken ct) =>
        tx.ExecuteAsync($"delete from assessment.competition_banners where competition_id = {competitionId}", ct);

    /// <summary>The picture at this address, or null: an old or wrong key finds nothing.</summary>
    public static async Task<Banner?> FindAsync(DbTx tx, int competitionId, string key, CancellationToken ct)
    {
        var found = await tx.ListAsync(
            $"""
            select content_type::text as "ContentType", image as "Image" from assessment.competition_banners where competition_id = {competitionId} and key = {key}
            """,
            row => new Banner(row.Text("ContentType"), row.Bytes("Image")),
            ct);
        return found.Count == 0 ? null : found[0];
    }

    private static string NewKey() => RandomNumberGenerator.GetHexString(32, lowercase: true);
}

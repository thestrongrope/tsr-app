using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>The teachers' numbers a reader may see, by member token: a teacher's mobile is shown only for a teacher <see cref="TeacherView"/> allows (teachers:lookup, decided per gender: every listed teacher teaches).</summary>
internal static class TeacherMobiles
{
    private sealed record TeacherRow(int Token, string? Gender, string? Mobile, string? Country);

    // PHP teacherMobiles: a teacher's mobile only where TeachersModel::canView allows; the decision depends on the teacher's gender alone (every listed teacher teaches a class).
    public static async Task<Dictionary<int, string>> LoadAsync(NpgsqlDataSource db, Permissions permissions, Caller caller, int[] tokens, CancellationToken ct)
    {
        if (tokens.Length == 0 || !await permissions.CanAsync(caller, "teachers:lookup", AccessTarget.None, ct))
        {
            return [];
        }

        var rows = await db.ListAsync(
            $"""
                select m.token as "Token", m.gender::text as "Gender", m.mobile::text as "Mobile", m.country::text as "Country" from membership.v_members m
                where m.token = any({tokens}) order by m.user_id
                """,
            r => new TeacherRow(r.Int("Token"), r.TextOrNull("Gender"), r.TextOrNull("Mobile"), r.TextOrNull("Country")),
            ct);
        var genders = new Dictionary<int, int>();
        foreach (var row in rows)
        {
            genders.TryAdd(row.Token, (int)PhpValue.IntOfText(row.Gender ?? string.Empty));
        }

        var visible = new Dictionary<int, bool>();
        var mobiles = new Dictionary<int, string>();
        foreach (var token in tokens)
        {
            var gender = genders.GetValueOrDefault(token);
            if (!visible.TryGetValue(gender, out var ok))
            {
                ok = await TeacherView.CanViewAsync(permissions, caller, gender, () => Task.FromResult(true), ct);
                visible[gender] = ok;
            }

            if (!ok)
            {
                continue;
            }

            // In full, with the teacher's own country code; one that cannot be completed is left out, as a teacher with no number is.
            var mobile = rows.Where(r => r.Token == token).Select(r => DialableNumber.Of(r.Mobile, r.Country)).LastOrDefault(number => number.Length > 0);
            if (mobile is not null)
            {
                mobiles[token] = mobile;
            }
        }

        return mobiles;
    }
}

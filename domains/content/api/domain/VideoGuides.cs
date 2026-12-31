using System.Text.Json;
using Tsr.Access.Api;

namespace Tsr.Content.Api.Domain;

internal sealed record VideoGuide(string Title = "", string Description = "", string Url = "", IReadOnlyList<string>? Audiences = null);

/// <summary>The video guides and who sees each (VID-R1, VID-R2, VID-R4). The released list is <c>video-guides.json</c>, built into the assembly.</summary>
internal sealed record VideoGuideList(IReadOnlyList<VideoGuide> Guides)
{
    private const string File = "video-guides.json";
    private const string Members = "members";
    private const string Teachers = "teachers";
    private const string ClassAdmins = "class-admins";
    private const string CcAdmins = "cc-admins";
    private const int SuperAdminRole = 1;
    private const int CcAdminRole = 5;

    private static readonly string[] KnownAudiences = [Members, Teachers, ClassAdmins, CcAdmins];

    public static VideoGuideList Released()
    {
        using var stream = typeof(VideoGuideList).Assembly.GetManifestResourceStream(File)
            ?? throw new InvalidOperationException(File + " is not built into the assembly");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static VideoGuideList Parse(string json)
    {
        var guides = JsonSerializer.Deserialize(json, ContentJson.Default.VideoGuideFile)
            ?? throw new InvalidDataException(File + " holds no list");
        var addresses = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < guides.Count; i++)
        {
            if (Fault(guides[i], addresses) is { } fault)
            {
                throw new InvalidDataException($"{File}, entry {i + 1} ({guides[i]?.Title}): {fault}");
            }
        }

        return new VideoGuideList(guides);
    }

    /// <summary>The guides of the caller's groups, in the list's order. A super admin (role 1) gets every one; token 0 gets none.</summary>
    public IReadOnlyList<VideoGuide> For(int token, int roleId, AccessScopes scopes)
    {
        if (token <= 0)
        {
            return [];
        }

        if (roleId == SuperAdminRole)
        {
            return Guides;
        }

        var held = new HashSet<string>(StringComparer.Ordinal) { Members };
        if (scopes.Taught.Count > 0)
        {
            held.Add(Teachers);
        }

        // Own is the taught and the flagged classes together.
        if (scopes.Own.Except(scopes.Taught).Any())
        {
            held.Add(ClassAdmins);
        }

        if (roleId == CcAdminRole)
        {
            held.Add(CcAdmins);
        }

        return [.. Guides.Where(g => g.Audiences!.Any(held.Contains))];
    }

    private static string? Fault(VideoGuide? guide, HashSet<string> addresses)
    {
        if (guide is null)
        {
            return "empty entry";
        }

        if (string.IsNullOrWhiteSpace(guide.Title))
        {
            return "no title";
        }

        if (string.IsNullOrWhiteSpace(guide.Description))
        {
            return "no description";
        }

        if (!Uri.TryCreate(guide.Url, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps)
        {
            return "not an https address";
        }

        if (!addresses.Add(guide.Url))
        {
            return "repeated address";
        }

        if (guide.Audiences is null or { Count: 0 })
        {
            return "no audience";
        }

        var unknown = guide.Audiences.FirstOrDefault(a => !KnownAudiences.Contains(a, StringComparer.Ordinal));
        return unknown is null ? null : $"unknown audience '{unknown}'";
    }
}

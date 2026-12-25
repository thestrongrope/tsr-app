using System.Globalization;
using Microsoft.AspNetCore.Http;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Domain;

/// <summary>At most <see cref="CategoryDownload.MaxPeople"/> people; <paramref name="Complete"/> is false when there were more.</summary>
internal sealed record Capped<T>(IReadOnlyList<T> Items, bool Complete);

/// <summary>A category of the Registrations page as a file: its title and base file name, and the table as the screen shows it, without the numbering column.</summary>
internal sealed record CategoryFile(string Title, string FileName, int Gender, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<object?>> Rows, bool Complete);

/// <summary>The limits of the two categories beside the waiting list (issue 391) and the one way their files are made.</summary>
internal static class CategoryDownload
{
    public const int MaxPeople = 5000;

    /// <summary>A PDF of more people takes too long to draw; Excel holds the whole list.</summary>
    private const int MaxPdfPeople = 1000;

    /// <summary>Keeps the first <see cref="MaxPeople"/> of a list read with a limit of one more.</summary>
    public static Capped<T> Cap<T>(List<T> items) => new([.. items.Take(MaxPeople)], items.Count <= MaxPeople);

    /// <summary>The download: numbered rows under "As of today", for the gender asked about; 422 for a PDF of too many people.</summary>
    public static async Task<IResult> AsFileAsync(ReportExport export, CategoryFile file, ReportFormat format, TimeProvider clock, CancellationToken ct)
    {
        if (format == ReportFormat.Pdf && file.Rows.Count > MaxPdfPeople)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This list is too long for a PDF. Share it as Excel.");
        }

        var day = clock.GetUtcNow().UtcDateTime;
        var gender = file.Gender == 2 ? "Ladies" : "Gents";
        var heading = "As of " + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (file.Complete ? string.Empty : $", the {MaxPeople} most recent only");
        IReadOnlyList<IReadOnlyList<object?>> numbered = [.. file.Rows.Select(IReadOnlyList<object?> (row, i) => [i + 1, .. row])];
        return await export.DownloadAsync(
            format, file.Title + ": " + gender, [new ReportSection(heading, ["Sr. No.", .. file.Headers], numbered)], file.FileName + "-" + gender + "-" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture), ct);
    }
}

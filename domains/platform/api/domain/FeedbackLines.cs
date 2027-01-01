using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Domain;

/// <summary>
/// What one change of feedback does, in words. A message is quoted from the <see cref="FeedbackNotice"/> that is sent. A line holds no id or time that the change itself makes,
/// so the same change says the same words when it is run again.
/// Beside each line is its confirm text, one line too: what is done, to which item, who gets a message and the words the reviewer wrote, or "no message".
/// </summary>
internal static class FeedbackLines
{
    private const int LongestWords = 200;

    public static ChangeLine Marked(FeedbackStep step, string before, FeedbackWrites.Marked marked)
    {
        var item = marked.Item!;
        return step.Action == FeedbackSteps.Close
            ? Of(Closed(step, marked), before, item, Confirm($"Close {Named(item)}{Released(item)}", item, marked.Notice is not null, "Note", item.ToldNote))
            : Of(Reopened(item), before, item, Confirm($"Reopen {Named(item)}", item));
    }

    public static ChangeLine Started(FeedbackStep step, string before, FeedbackReviewItem item)
    {
        var what = step.Action == FeedbackSteps.Start ? $"Mark {Named(item)} In progress" : $"Move {Named(item)} back to Received";
        return Of(what + ".", before, item, Confirm(what, item));
    }

    public static ChangeLine Recorded(FeedbackWrites.Recorded recorded)
    {
        var (item, notice) = (recorded.Item!, recorded.Notice!);
        var operational = item.IsOperational ? ", operational" : string.Empty;
        return Of(
            $"Record as feedback of {Who(item)}{operational}: \"{item.Text}\". It cannot be changed or taken back. They get this message: \"{notice.Title}\": {notice.InboxBody}",
            null, item, Confirm($"Record a request of {Who(item)}{operational}", item, true, "Text", item.Text));
    }

    private static string Closed(FeedbackStep step, FeedbackWrites.Marked marked)
    {
        var item = marked.Item!;
        var start = $"Close {Named(item)}{Released(item)}.";
        if (marked.Notice is { } notice)
        {
            var bare = item.ToldNote is null && item.ReleasedVersion is null ? " " + WillSee(item) : string.Empty;
            return $"{start} They get this message: \"{notice.Title}\": {notice.InboxBody}{bare}";
        }

        var dropped = step.NoteGiven ? " The note is not kept." : string.Empty;
        return $"{start} No message is sent: {WhyNot(marked)}. {WillSee(item)}{dropped}";
    }

    private static string Released(FeedbackReviewItem item) => item.ReleasedVersion is null ? string.Empty : $", released in version {item.ReleasedVersion}";

    // A member's name or the words cannot break the line, so none of them can pass for a change of its own.
    private static string Confirm(string what, FeedbackReviewItem item, bool message = false, string label = "", string? words = null)
    {
        var said = words is null ? string.Empty : $" {label}: \"{Cut(words)}\"";
        var line = message ? $"{what}: message to {Who(item)}.{said}" : $"{what}: no message.";
        return string.Concat(line.Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c));
    }

    // Counted in code points, as the limits of feedback are.
    private static string Cut(string words)
    {
        var kept = 0;
        var points = 0;
        foreach (var rune in words.EnumerateRunes())
        {
            if (++points > LongestWords)
            {
                return words[..kept] + "\u2026";
            }

            kept += rune.Utf16SequenceLength;
        }

        return words;
    }

    private static string WhyNot(FeedbackWrites.Marked marked) => marked.TellResult switch
    {
        TellResult.AlreadyTold => $"they were told on {Day(marked.Item!.ToldAt!)}",
        TellResult.NoAccount => "the sender has no account",
        _ => "you chose not to tell them",
    };

    // What My feedback shows of a closed item: the note they were sent, now or before, and the version.
    private static string WillSee(FeedbackReviewItem item) => (item.ToldNote, item.ReleasedVersion) switch
    {
        (null, null) => "In My feedback they will see only \"Closed\".",
        (null, { } version) => $"In My feedback they will see \"Closed\" and \"Released in version {version}\".",
        ({ } note, null) => $"In My feedback they will see \"Closed\" and the note sent then: \"{note}\".",
        ({ } note, { } version) => $"In My feedback they will see \"Closed\", \"Released in version {version}\" and the note sent then: \"{note}\".",
    };

    private static string Reopened(FeedbackReviewItem item)
    {
        var told = item.ToldAt is null ? string.Empty : $" They were told on {Day(item.ToldAt)}, so closing it again sends no message.";
        return $"Reopen {Named(item)}. The released version and the start of work are cleared.{told}";
    }

    private static string Named(FeedbackReviewItem item) => string.Create(CultureInfo.InvariantCulture, $"feedback {item.Id} of {Who(item)}");

    private static int? NumberOf(FeedbackReviewItem item) => item.AccountToken ?? item.Sender.Token;

    private static string Who(FeedbackReviewItem item) =>
        NumberOf(item) is int number ? string.Create(CultureInfo.InvariantCulture, $"{item.Sender.Name} ({number})") : item.Sender.Name;

    private static string Day(string stamp) => DateTime.Parse(stamp, CultureInfo.InvariantCulture).ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    private static ChangeLine Of(string text, string? before, FeedbackReviewItem item, string confirm) =>
        new(text, before, item.State, NumberOf(item) is int number ? [number] : [], confirm);
}

using System.Text.RegularExpressions;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// What a translation must keep of its English text before it is put in use (MCQT-R1, R3): the same questions, the same other answers and
/// reasons filled, and every passage of Arabic in a field of a question, in that field, letter for letter and mark for mark. Arabic that a
/// translation adds, and Arabic in a lesson or name, is not looked at.
/// </summary>
internal static partial class McqCheck
{
    // A letter or a mark of the Arabic blocks; punctuation and digits are neither.
    private const string Arabic = @"[\p{IsArabic}\u0750-\u077F\u08A0-\u08FF\uFB50-\uFDFF\uFE70-\uFEFF-[^\p{L}\p{M}]]";

    private static readonly (string Name, Func<McqQuestion, string?> Value, bool Optional)[] Fields =
    [
        ("question", q => q.Question, false),
        ("right answer", q => q.Answer, false),
        ("first other answer", q => q.Option1, true),
        ("second other answer", q => q.Option2, true),
        ("third other answer", q => q.Option3, true),
        ("reason of the first other answer", q => q.Reason1, true),
        ("reason of the second other answer", q => q.Reason2, true),
        ("reason of the third other answer", q => q.Reason3, true),
    ];

    /// <summary>
    /// Everything that keeps a translation out of use beyond what every text needs: the English in use, the checks against it and the agreed names.
    /// Nothing for a lesson without an English text.
    /// </summary>
    public static IReadOnlyList<string> Faults(McqStored? english, McqContent translation, McqTerms terms)
    {
        if (english is null)
        {
            return [];
        }

        var faults = english.State == McqStore.Draft ? ["The English is being changed. Put it in use first."] : new List<string>();
        faults.AddRange(Faults(english.Content, translation));
        faults.AddRange(terms.Faults(english.Content));
        return faults;
    }

    /// <summary>Only on two cleaned texts. Empty when the translation may be put in use.</summary>
    public static IReadOnlyList<string> Faults(McqContent english, McqContent translation)
    {
        var from = english.Questions!;
        var to = translation.Questions!;
        var faults = Enumerable.Range(0, Math.Min(from.Count, to.Count)).SelectMany(i => OfQuestion(i + 1, from[i], to[i])).ToList();
        faults.AddRange(Enumerable.Range(to.Count + 1, Math.Max(0, from.Count - to.Count)).Select(n => $"Question {n} of the English is missing."));
        faults.AddRange(Enumerable.Range(from.Count + 1, Math.Max(0, to.Count - from.Count)).Select(n => $"Question {n} is not in the English."));
        return faults;
    }

    private static IEnumerable<string> OfQuestion(int number, McqQuestion english, McqQuestion translation)
    {
        foreach (var (name, value, optional) in Fields)
        {
            var from = value(english) ?? string.Empty;
            var to = value(translation) ?? string.Empty;
            if (optional && from.Length > 0 != to.Length > 0)
            {
                yield return $"Question {number}: the {name} is {(from.Length > 0 ? "filled in the English and empty here" : "empty in the English and filled here")}.";
            }
            else if (!KeepsArabic(from, to))
            {
                yield return $"Question {number}: the Arabic of the {name} is not as in the English.";
            }
        }
    }

    // A passage must stand alone: a letter or mark right before or after it would make it another word.
    private static bool KeepsArabic(string english, string translation)
    {
        var spaced = Spaces().Replace(translation, " ");
        return Passages().Matches(english).All(passage =>
            Regex.IsMatch(spaced, $"(?<!{Arabic}){Regex.Escape(Spaces().Replace(passage.Value, " ")).Replace(@"\ ", " ", StringComparison.Ordinal)}(?!{Arabic})", RegexOptions.None, TimeSpan.FromSeconds(1)));
    }

    [GeneratedRegex(Arabic + @"+(?:\s+" + Arabic + "+)*", RegexOptions.None, 1000)]
    private static partial Regex Passages();

    [GeneratedRegex(@"\s+", RegexOptions.None, 1000)]
    private static partial Regex Spaces();
}

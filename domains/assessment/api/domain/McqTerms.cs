using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>An agreed name: of a topic or subject, or a word beside them.</summary>
internal sealed record McqTerm(string Kind, string English, string Text);

/// <summary>
/// The agreed names of one language (MCQT-R2, R8). A translation's topic and subject are those of its lesson's English text through them,
/// whatever was typed; without a name the English one stands, and the text cannot be put in use. A lesson without an English text keeps
/// what is typed. Nothing enforces a word: the list is for those who translate.
/// </summary>
internal sealed record McqTerms(McqLanguage Language, IReadOnlyList<McqTerm> All)
{
    public const string Topic = "topic";
    public const string Subject = "subject";
    public const string Word = "word";

    private const int MaxTerms = 5000;

    public static async Task<McqTerms> LoadAsync(DbTx tx, McqLanguage language, CancellationToken ct) => new(language, await tx.ListAsync(
        $"""
        select kind::text as "Kind", english::text as "English", text as "Text" from assessment.mcq_terms
        where language = {language.Id}::citext
        order by array_position(array['topic', 'subject', 'word'], kind::text), english
        limit {MaxTerms}
        """,
        row => new McqTerm(row.Text("Kind"), row.Text("English"), row.Text("Text")),
        ct));

    /// <summary>The translation with the names of its English text; English itself and a lesson without an English text are as they were.</summary>
    public McqContent Apply(McqContent translation, McqContent? english) => Language.Id == McqLanguage.English || english is null
        ? translation
        : translation with { Topic = NameOf(Topic, english.Topic!), Subject = NameOf(Subject, english.Subject!) };

    /// <summary>The names still to be agreed before a translation of this English text can be put in use.</summary>
    public IEnumerable<string> Faults(McqContent english) => new[] { (Topic, english.Topic!), (Subject, english.Subject!) }
        .Where(name => name.Item2.Length > 0 && Find(name.Item1, name.Item2) is null)
        .Select(name => $"The {name.Item1} {name.Item2} has no {Language.Name} name yet. Add it under Terms.");

    private string NameOf(string kind, string english) => Find(kind, english) ?? english;

    private string? Find(string kind, string english) =>
        All.FirstOrDefault(t => t.Kind == kind && string.Equals(t.English, english, StringComparison.OrdinalIgnoreCase))?.Text;
}

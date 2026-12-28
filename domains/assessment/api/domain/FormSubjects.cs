namespace Tsr.Assessment.Api.Domain;

/// <summary>Which subject of the class form a standard MCQ's topic belongs to (MCQFORM-R7). The names are those of the standard MCQs in every language they exist in; a name not listed has none.</summary>
internal static class FormSubjects
{
    private static readonly Dictionary<string, string> ByTopic = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Arabic"] = "arabic",
        ["અરબી"] = "arabic",
        ["Quran"] = "quran",
        ["કુરઆન"] = "quran",
        ["Aqaed"] = "aqaed",
        ["અકાએદ"] = "aqaed",
        ["Ahkam"] = "ahkam",
        ["એહકામ"] = "ahkam",
        ["ફારસી"] = "other",
        ["ઉર્દુ"] = "other",
    };

    public static string? Of(string topic) => ByTopic.GetValueOrDefault(topic.Trim());
}

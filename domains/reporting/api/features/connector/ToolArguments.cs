using System.Text.Json;
using Tsr.Reporting.Api.Domain;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>The arguments of a call, as sent. A JSON null is an argument not given. The first one of the wrong kind is kept in <see cref="Refusal"/>.</summary>
internal sealed class ToolArguments(IDictionary<string, JsonElement>? sent)
{
    private const int LongestName = 100;
    private const int LongestSearch = 100;

    private static readonly string[] ConditionProperties = ["field", "is", "value", "values"];

    public string? Refusal { get; private set; }

    /// <summary>A tool's own refusal of an argument; the first one is kept.</summary>
    public void Refuse(string refusal) => Refusal ??= refusal;

    /// <summary>A name the caller sent, cut short, so that a refusal can name it.</summary>
    public static string Short(string name) => name.Length <= LongestName ? name : name[..LongestName];

    /// <summary>Refuses an argument the tool does not take, or a property of a condition there is not: the rest would look like the whole answer.</summary>
    public string? Unknown(IReadOnlyList<string> taken)
    {
        if (sent?.Keys.FirstOrDefault(k => !taken.Contains(k, StringComparer.Ordinal)) is { } name)
        {
            return "Unknown argument: " + Short(name);
        }

        var conditions = Value("conditions");
        var property = conditions.ValueKind != JsonValueKind.Array ? null : conditions.EnumerateArray()
            .Where(c => c.ValueKind == JsonValueKind.Object)
            .SelectMany(c => c.EnumerateObject().Select(p => p.Name))
            .FirstOrDefault(p => !ConditionProperties.Contains(p, StringComparer.Ordinal));
        return property is null ? null : "Unknown condition property: " + Short(property);
    }

    /// <summary>The argument as sent; of the kind Undefined when not given.</summary>
    public JsonElement Value(string name) => sent is not null && sent.TryGetValue(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : default;

    public string? Text(string name)
    {
        var value = Value(name);
        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        if (value.ValueKind != JsonValueKind.Undefined)
        {
            Refusal ??= $"The argument {name} must be a text";
        }

        return null;
    }

    public int? Whole(string name, string refusal, int least = 0, int most = int.MaxValue)
    {
        var value = Value(name);
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= least && number <= most)
        {
            return number;
        }

        Refusal ??= refusal;
        return null;
    }

    public string Required(string name)
    {
        var text = Text(name);
        if (text is null)
        {
            Refusal ??= $"The argument {name} is required";
        }

        return text ?? string.Empty;
    }

    public ReportFilters Filters() => new(
        Whole("gender", "The argument gender must be 1 (gents) or 2 (ladies)", 1, 2)?.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Text("from"), Text("to"), Text("level"), Text("country"), Text("city"), Search());

    // A search is kept with the question, so it has an end.
    private string? Search()
    {
        var text = Text("search");
        if (text?.Length > LongestSearch)
        {
            Refusal ??= $"The argument search must be at most {LongestSearch} characters";
        }

        return text;
    }

    public int Offset() => Whole("offset", "The argument offset must be a whole number of 0 or more") ?? 0;
}

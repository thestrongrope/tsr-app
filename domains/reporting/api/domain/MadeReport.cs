using System.Globalization;
using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

internal enum Comparison
{
    AtLeast,
    AtMost,
    EqualTo,
}

/// <summary>A row is listed when the figure, as it is shown, is at least, at most or equal to the number.</summary>
internal sealed record FigureCondition(ReportColumn Figure, Comparison Is, decimal Value);

/// <summary>A class counts when its level, country or city is one of these, ignoring case.</summary>
internal sealed record PlaceCondition(ReportColumn Field, IReadOnlyList<string> OneOf);

/// <summary>
/// A report someone made: any columns of <see cref="FigureCatalog"/> with conditions, a grouping and an order. <paramref name="Columns"/> are the ones it shows: with a grouping, the group and its number of classes come first.
/// <paramref name="GroupBy"/> is null for a row a class, <paramref name="OrderBy"/> for the class order.
/// </summary>
internal sealed record MadeReport(
    IReadOnlyList<ReportColumn> Columns, IReadOnlyList<PlaceCondition> Places, IReadOnlyList<FigureCondition> Conditions, ReportColumn? GroupBy, ReportColumn? OrderBy, bool Descending)
{
    private const int MostConditions = 20;
    private const int MostChoices = 100;
    private const int MostText = 100;
    private const decimal MostValue = 1_000_000_000;

    private static readonly string[] Groupings = ["teacher", "level", "city", "country"];
    private static readonly string[] PlaceFields = ["level", "country", "city"];

    /// <summary>Whether a figure shown or asked about follows the period; a report without one states none.</summary>
    public bool HasPeriod => Columns.Concat(Conditions.Select(c => c.Figure)).Any(FigureCatalog.FollowsThePeriod);

    /// <summary>
    /// Reads <c>{columns: [key], conditions: [{field, is: atLeast|atMost|equal, value} or {field, is: oneOf, values: [text]}], groupBy, orderBy, descending}</c>. What it does not know is refused by name, never left out:
    /// the rest would look like the whole report.
    /// </summary>
    public static Result<MadeReport> Parse(JsonBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var (group, badGroup) = GroupOf(body.Get("groupBy"));
        if (badGroup is not null)
        {
            return Result.Fail<MadeReport>(badGroup);
        }

        var (columns, badColumn) = ColumnsOf(body.Get("columns"), group);
        if (badColumn is not null)
        {
            return Result.Fail<MadeReport>(badColumn);
        }

        var asked = body.Get("conditions");
        if (!IsMissing(asked) && asked.ValueKind != JsonValueKind.Array)
        {
            return Result.Fail<MadeReport>("Conditions must be a list");
        }

        List<PlaceCondition> places = [];
        List<FigureCondition> conditions = [];
        foreach (var one in IsMissing(asked) ? [] : asked.EnumerateArray().ToList())
        {
            var (place, figure, bad) = ConditionOf(one, group is not null);
            if (bad is not null)
            {
                return Result.Fail<MadeReport>(bad);
            }

            places.AddRange(place is null ? [] : [place]);
            conditions.AddRange(figure is null ? [] : [figure]);
        }

        if (places.Count + conditions.Count > MostConditions)
        {
            return Result.Fail<MadeReport>("Too many conditions: at most 20");
        }

        var (order, badOrder) = OrderOf(body.Get("orderBy"), columns);
        var descending = body.Get("descending");
        if (badOrder is null && !IsMissing(descending) && descending.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            badOrder = "Descending must be true or false";
        }

        return badOrder is null
            ? Result.Ok(new MadeReport(columns, places, conditions, group, order, descending.ValueKind == JsonValueKind.True))
            : Result.Fail<MadeReport>(badOrder);
    }

    /// <summary>The conditions, the grouping and the order in words; empty when there are none.</summary>
    public string InWords()
    {
        List<string> words = [];
        if (Places.Count > 0)
        {
            words.Add("Only classes with " + string.Join(" and ", Places.Select(p => $"{Lower(p.Field)} {string.Join(" or ", p.OneOf)}")));
        }

        if (Conditions.Count > 0)
        {
            words.Add("Only rows with " + string.Join(" and ", Conditions.Select(Words)));
        }

        if (GroupBy is not null)
        {
            words.Add("One row for each " + Lower(GroupBy));
        }

        if (OrderBy is not null)
        {
            words.Add($"Ordered by {OrderBy.Label}, {OrderWords()}");
        }

        return string.Join(". ", words);
    }

    private static string Lower(ReportColumn field) => field.Label.ToLowerInvariant();

    private static string Words(FigureCondition condition)
    {
        var comparison = condition.Is switch
        {
            Comparison.AtLeast => "at least",
            Comparison.AtMost => "at most",
            _ => "equal to",
        };
        var unit = condition.Figure.Kind == ColumnKind.Percent ? "%" : string.Empty;
        return $"{condition.Figure.Label} {comparison} {condition.Value.ToString("0.############", CultureInfo.InvariantCulture)}{unit}";
    }

    private string OrderWords()
    {
        if (OrderBy!.Key == "level")
        {
            return Descending ? "last level first" : "first level first";
        }

        if (OrderBy.Kind == ColumnKind.Text)
        {
            return Descending ? "Z to A" : "A to Z";
        }

        return Descending ? "highest first" : "lowest first";
    }

    private static (ReportColumn? Group, string? Bad) GroupOf(JsonElement asked)
    {
        if (IsMissing(asked))
        {
            return (null, null);
        }

        var key = Name(asked);
        return Groupings.Contains(key) ? (FigureCatalog.Fields.Single(f => f.Key == key), null) : (null, "Unknown grouping: " + key);
    }

    private static (IReadOnlyList<ReportColumn> Columns, string? Bad) ColumnsOf(JsonElement asked, ReportColumn? group)
    {
        if (asked.ValueKind != JsonValueKind.Array)
        {
            return ([], "Columns must be a list");
        }

        List<ReportColumn> columns = [];
        foreach (var one in asked.EnumerateArray())
        {
            var key = Name(one);
            var figure = FigureCatalog.Figures.FirstOrDefault(c => c.Key == key);
            var column = figure ?? FigureCatalog.Fields.FirstOrDefault(c => c.Key == key);
            if (column is null)
            {
                return ([], "Unknown column: " + key);
            }

            if (group is not null && figure is null)
            {
                return ([], "A grouped report shows only figures: " + key);
            }

            if (columns.Any(c => c.Key == key))
            {
                return ([], "A column is chosen twice: " + key);
            }

            columns.Add(column with { OpensClasses = group is not null });
        }

        if (group is not null)
        {
            return ([group, FigureCatalog.NumberOfClasses with { OpensClasses = true }, .. columns], null);
        }

        return columns.Count == 0 ? ([], "Choose at least one column") : (columns, null);
    }

    private static (PlaceCondition? Place, FigureCondition? Figure, string? Bad) ConditionOf(JsonElement asked, bool grouped)
    {
        if (asked.ValueKind != JsonValueKind.Object)
        {
            return (null, null, "A condition must be an object");
        }

        var key = Name(Property(asked, "field"));
        var comparison = Name(Property(asked, "is"));
        if (PlaceFields.Contains(key))
        {
            var (values, bad) = comparison == "oneOf" ? ValuesOf(Property(asked, "values"), key) : ([], $"Unknown comparison for {key}: {comparison}");
            return bad is null ? (new PlaceCondition(FigureCatalog.Fields.Single(f => f.Key == key), values), null, null) : (null, null, bad);
        }

        var figure = grouped && key == FigureCatalog.Classes ? FigureCatalog.NumberOfClasses : FigureCatalog.Figures.FirstOrDefault(c => c.Key == key);
        if (figure is null)
        {
            return (null, null, "Unknown condition: " + key);
        }

        Comparison? known = comparison switch
        {
            "atLeast" => Comparison.AtLeast,
            "atMost" => Comparison.AtMost,
            "equal" => Comparison.EqualTo,
            _ => null,
        };
        if (known is not { } compare)
        {
            return (null, null, $"Unknown comparison for {key}: {comparison}");
        }

        var number = Property(asked, "value");
        return number.ValueKind == JsonValueKind.Number && number.TryGetDecimal(out var value) && value is >= 0 and <= MostValue
            ? (null, new FigureCondition(figure, compare, value), null)
            : (null, null, $"The condition on {key} needs a number of 0 or more");
    }

    private static (IReadOnlyList<string> Values, string? Bad) ValuesOf(JsonElement asked, string key)
    {
        var values = asked.ValueKind == JsonValueKind.Array ? asked.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : string.Empty).ToList() : [];
        return values.Count is > 0 and <= MostChoices && values.TrueForAll(v => v.Length is > 0 and <= MostText)
            ? ([.. values.Distinct(StringComparer.OrdinalIgnoreCase)], null)
            : ([], $"The condition on {key} needs 1 to 100 names");
    }

    private static (ReportColumn? Order, string? Bad) OrderOf(JsonElement asked, IReadOnlyList<ReportColumn> columns)
    {
        if (IsMissing(asked))
        {
            return (null, null);
        }

        var key = Name(asked);
        var order = columns.FirstOrDefault(c => c.Key == key);
        return order is null ? (null, "The order must be a column of the report: " + key) : (order, null);
    }

    private static bool IsMissing(JsonElement value) => value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;

    private static JsonElement Property(JsonElement of, string name) => of.TryGetProperty(name, out var value) ? value : default;

    // As it was sent, cut short, so that a refusal can name it.
    private static string Name(JsonElement value)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : "(not a name)";
        return text.Length <= MostText ? text : text[..MostText];
    }
}

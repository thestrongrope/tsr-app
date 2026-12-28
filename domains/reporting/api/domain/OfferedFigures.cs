namespace Tsr.Reporting.Api.Domain;

/// <summary>What a report of one's own can be made of: the form's choices and the connector's.</summary>
internal static class OfferedFigures
{
    internal sealed record FigureAnswer(string Key, string Label, string Kind, string? Rule);

    internal sealed record FigureGroup(string Title, IReadOnlyList<FigureAnswer> Figures);

    internal sealed record Answer(
        IReadOnlyList<FigureAnswer> Fields, IReadOnlyList<FigureGroup> Groups, IReadOnlyList<string> Groupings, IReadOnlyList<string> Places, IReadOnlyList<int> Days);

    public static Answer All { get; } = new(
        [.. FigureCatalog.Fields.Select(Of)], [.. FigureCatalog.Groups.Select(g => new FigureGroup(g.Title, [.. g.Figures.Select(Of)]))], MadeReport.Groupings, MadeReport.PlaceFields, MadeReport.Periods);

    private static FigureAnswer Of(ReportColumn column) => new(column.Key, column.Label, ColumnAnswer.KindName(column.Kind), column.Rule);
}

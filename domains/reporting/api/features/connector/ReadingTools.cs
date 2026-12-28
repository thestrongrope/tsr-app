using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>Each tool runs the code behind the route of the same report, as the member. ConnectorSlice has checked the limits, the access and the argument names before.</summary>
internal static class ReadingTools
{
    private const int MostRows = 200;
    private const string OneClass = "A row of this report is one class: leave out level, country, city and search";
    private const string NoPeriod = "The period of this report cannot be chosen: leave out from, to and days";

    public static async Task<ToolOutcome> ListReportsAsync(ToolCall call)
    {
        var services = call.Context.RequestServices;
        var groups = await ReportShelves.ListAsync(services.GetRequiredService<NpgsqlDataSource>(), call.Caller, ReportShelves.Entry.ForTool, call.Ct);
        var canAsk = await services.GetRequiredService<Permissions>().CanAsync(call.Caller, ReportMakers.Permission, AccessTarget.None, call.Ct);
        return new ToolOutcome(JsonSerializer.Serialize(new ReportsAnswer(groups, canAsk), ReportingJson.Answers.ReportsAnswer), false, Rows: groups.Sum(g => g.Reports.Count));
    }

    public static Task<ToolOutcome> ListFiguresAsync(ToolCall call)
    {
        var offered = OfferedFigures.All;
        var count = offered.Fields.Count + offered.Groups.Sum(g => g.Figures.Count);
        return Task.FromResult(new ToolOutcome(JsonSerializer.Serialize(offered, ReportingJson.Answers.FiguresAnswer), false, Rows: count));
    }

    public static async Task<ToolOutcome> RunReportAsync(ToolCall call)
    {
        var (key, filters, offset) = (call.Arguments.Required("key"), call.Arguments.Filters(), call.Arguments.Offset());
        if (call.Arguments.Refusal is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var (definition, saved, unknown) = await FindAsync(call, key);
        if (definition is null)
        {
            return await call.RefuseAsync(unknown!);
        }

        // A made report names its maker to the app's readers; an AI app is not told who.
        var description = saved is null || saved.MakerId == call.Caller.UserId ? definition.Description : ReportShelves.SharedByStaff;
        return await TableAsync(call, definition, description, filters, offset);
    }

    public static async Task<ToolOutcome> AskAsync(ToolCall call)
    {
        var (filters, offset) = (call.Arguments.Filters(), call.Arguments.Offset());
        if (call.Arguments.Refusal is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var asksDays = call.Arguments.Value("days").ValueKind != JsonValueKind.Undefined;
        if (asksDays && (filters.From ?? filters.To) is not null)
        {
            return ToolOutcome.Refused("Give days, or from and to, not both");
        }

        var made = MadeReport.Parse(BodyOf(call.Arguments));
        if (!made.IsSuccess)
        {
            return ToolOutcome.Refused(made.Error!);
        }

        if (asksDays && !made.Value!.HasPeriod)
        {
            return ToolOutcome.Refused(NoPeriod);
        }

        // The body holds the gender, as for a preview.
        var definition = ReportFinder.DefinitionOf("preview", 1, "Preview", "A report being made; it is not saved.", made.Value!);
        return await TableAsync(call, definition, definition.Description, filters, offset, asked: made.Value);
    }

    public static async Task<ToolOutcome> OpenFigureAsync(ToolCall call)
    {
        var (key, figureKey) = (call.Arguments.Required("key"), call.Arguments.Required("figure"));
        var row = call.Arguments.Whole("row", "The argument row must be a whole number of 0 or more");
        var (filters, offset) = (call.Arguments.Filters(), call.Arguments.Offset());
        if ((call.Arguments.Refusal ?? (row is null ? "The argument row is required" : null)) is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var (definition, _, unknown) = await FindAsync(call, key);
        if (definition is null)
        {
            return await call.RefuseAsync(unknown!);
        }

        if (!TakesPeriod(definition) && (filters.From ?? filters.To) is not null)
        {
            return ToolOutcome.Refused(NoPeriod, definition.Key, definition.Version);
        }

        if (definition.Made is null && (filters.Level ?? filters.Country ?? filters.City ?? filters.Search) is not null)
        {
            return ToolOutcome.Refused(OneClass, definition.Key, definition.Version);
        }

        var services = call.Context.RequestServices;
        var (reports, limits) = (services.GetRequiredService<ClassReports>(), services.GetRequiredService<ReportLimits>());
        var id = row!.Value.ToString(CultureInfo.InvariantCulture);
        var (opened, refusal) = definition.Made is null
            ? await ClassRows.OpenAsync(id, figureKey, call.Context, call.Caller, definition, filters, reports, limits, call.Ct)
            : await GroupRows.OpenAsync(id, figureKey, call.Context, call.Caller, definition, filters, reports, limits, call.Ct);
        if (opened is null)
        {
            return await call.RefuseAsync(refusal!, definition.Key, definition.Version);
        }

        var (data, by, figure, found) = (opened.Data, opened.By, opened.Figure, WithoutReasons(opened.Answer));
        if (OtherGender(filters, data) is { } other)
        {
            return ToolOutcome.Refused(other, definition.Key, definition.Version);
        }

        var answer = new FigureRowsAnswer(
            found.Title, opened.Definition.Title, new ToolFigure(figure.Key, figure.Label, figure.Rule ?? figure.Label + " of the class."),
            ReportRunning.PeriodOf(definition, data), new AppliedFilters(data.Gender, by.Level, by.Country, by.City, by.Search), definition.ScopeNote,
            [.. found.Columns.Select(ToolColumn.Of)], [.. found.Rows.Skip(offset).Take(MostRows)], found.Rows.Count, Next(offset, found.Rows.Count));
        return new ToolOutcome(
            JsonSerializer.Serialize(answer, ReportingJson.Answers.FigureRowsAnswer), false, definition.Key, definition.Version, data.Gender, by.Level, by.Search is not null, found.Rows.Count);
    }

    private static Task<(ReportDefinition? Definition, Platform.Api.MadeReportSaved? Saved, Microsoft.AspNetCore.Http.IResult? Refusal)> FindAsync(ToolCall call, string key) =>
        ReportFinder.FindAsync(call.Context.RequestServices.GetRequiredService<NpgsqlDataSource>(), call.Caller, key, call.Ct);

    private static async Task<ToolOutcome> TableAsync(ToolCall call, ReportDefinition definition, string description, ReportFilters filters, int offset, MadeReport? asked = null)
    {
        if (!TakesPeriod(definition) && (filters.From ?? filters.To) is not null)
        {
            return ToolOutcome.Refused(NoPeriod, definition.Key, definition.Version);
        }

        var services = call.Context.RequestServices;
        // Not the screen's most rows: this answer is read in parts.
        var (report, refusal) = await ReportOpening.OpenFilteredAsync(
            call.Context, services.GetRequiredService<ClassReports>(), call.Caller, definition, filters, services.GetRequiredService<ReportLimits>(), call.Ct);
        if (report is null)
        {
            return await call.RefuseAsync(refusal!, definition.Key, definition.Version);
        }

        var (data, table, by, total) = (report.Data, report.Table, report.By, report.Lines.Count);
        if ((OtherGender(filters, data) ?? UnknownPlace(asked, table)) is { } wrong)
        {
            return ToolOutcome.Refused(wrong, definition.Key, definition.Version);
        }

        // A question has no key for open_figure.
        var columns = report.Definition.Columns.Select(ToolColumn.Of).Select(c => asked is null ? c : c with { Opens = false });
        var answer = new TableAnswer(
            definition.Title, description, ReportRunning.PeriodOf(definition, data),
            new ToolFilters(data.Gender, data.GenderChoices, by.Level, table.Levels, by.Country, table.Countries, by.City, table.Cities, by.Search),
            definition.ScopeNote, [.. columns],
            [.. report.Lines.Skip(offset).Take(MostRows).Select(l => new ToolRow(l.ClassId, l.Cells))], total, Next(offset, total));
        return new ToolOutcome(
            JsonSerializer.Serialize(answer, ReportingJson.Answers.TableAnswer), false, definition.Key, definition.Version, data.Gender, by.Level, by.Search is not null, total);
    }

    // The screen shows the gender the person may see instead of the one asked for; an AI app would give the figures the wrong name.
    private static string? OtherGender(ReportFilters filters, ClassReportData data) =>
        filters.Gender is null || filters.Gender == data.Gender.ToString(CultureInfo.InvariantCulture)
            ? null
            : $"You may see only the {(data.Gender == 2 ? "ladies'" : "gents'")} classes: leave gender out, or give {data.Gender}";

    // A misspelt place matches no class, which would read as "none".
    private static string? UnknownPlace(MadeReport? asked, ReportTable table)
    {
        foreach (var (field, values) in asked?.Places ?? [])
        {
            var known = field.Key switch
            {
                "level" => table.Levels,
                "country" => table.Countries,
                _ => table.Cities,
            };
            if (values.FirstOrDefault(v => !known.Contains(v, StringComparer.OrdinalIgnoreCase)) is { } value)
            {
                return $"Unknown {field.Key}: {ToolArguments.Short(value)}";
            }
        }

        return null;
    }

    // Why a class was not held is typed freely and can name a student.
    private static RowsAnswer WithoutReasons(RowsAnswer found)
    {
        var kept = Enumerable.Range(0, found.Columns.Count).Where(i => found.Columns[i].Key != ReportCatalog.ReasonKey).ToList();
        return found with { Columns = [.. kept.Select(i => found.Columns[i])], Rows = [.. found.Rows.Select(r => new DetailRow([.. kept.Select(i => r.Cells[i])]))] };
    }

    private static bool TakesPeriod(ReportDefinition definition) => definition.PeriodCanChange && definition.Made is not { HasPeriod: false };

    private static int? Next(int offset, int total) => (long)offset + MostRows < total ? offset + MostRows : null;

    // The arguments that are the body of a preview.
    private static JsonBody BodyOf(ToolArguments arguments)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            foreach (var name in new[] { "columns", "conditions", "groupBy", "orderBy", "descending", "gender", "days" })
            {
                if (arguments.Value(name) is { ValueKind: not JsonValueKind.Undefined } value)
                {
                    json.WritePropertyName(name);
                    value.WriteTo(json);
                }
            }

            json.WriteEndObject();
        }

        return JsonBody.Parse(buffer.ToArray()).Value!;
    }
}

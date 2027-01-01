using System.Text.Json;
using System.Text.Json.Nodes;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// One change after another on the caller's transaction, each by the checks and writes of the route that does the same (<see cref="ClassWrites"/>) and in the route's order, and the line that says
/// what it did. A change that would change nothing is refused, which the routes answer quietly. Opening and correcting are here; days, times and closing are in the other file.
/// </summary>
internal sealed partial class ClassChangeSteps(DbTx tx, TimeProvider clock, int by, CancellationToken ct)
{
    private const int MaxRows = 20000;

    private readonly HashSet<int> _opened = [];

    // What a class holds now; Teacher is 0 when none.
    private sealed record Present(string? StartedOn, int? LanguageId, string Format, string? Address, string? City, string? Country, string? Location, int Teacher, int[] Tags);

    private sealed record Head(string Code, string Level, int? Teacher, string TeacherName)
    {
        public string Words => ClassChangeLines.Class(Code, Level, Teacher, TeacherName);
    }

    public Task<Result<ChangeLine>> ApplyAsync(ClassChangeAsk ask) => ask.Action switch
    {
        ClassChangeAsks.Open => OpenAsync(ask),
        ClassChangeAsks.Change => ChangeAsync(ask),
        ClassChangeAsks.Close => CloseAsync(ask),
        _ => TimesAsync(ask),
    };

    /// <summary>A class to open, as the route reads it.</summary>
    public async Task<Result<ClassWrites.NewClass>> NewClassAsync(ClassChangeAsk ask)
    {
        if (!PhpValue.IsInt(ask.Get("gender"), out var gender) || gender is not (1 or 2))
        {
            return Result.Fail<ClassWrites.NewClass>("gender must be 1 (gents) or 2 (ladies)");
        }

        var level = ClassChangeAsks.IdOfName(ask.Get("level"), await LevelsAsync(), "level");
        var tags = ClassChangeAsks.TagIds(ask.Get("tags"), await TagsAsync());
        var slots = ClassChangeAsks.SlotsOf(ask.Get("times"));
        if (!level.IsSuccess || !tags.IsSuccess || !slots.IsSuccess)
        {
            return Result.Fail<ClassWrites.NewClass>(level.Error ?? tags.Error ?? slots.Error!);
        }

        var body = ClassChangeAsks.Body(new JsonObject
        {
            ["levelId"] = level.Value,
            ["location"] = ClassChangeAsks.Raw(ask.Get("location")),
            ["city"] = ClassChangeAsks.Raw(ask.Get("city")),
            ["country"] = ClassChangeAsks.Raw(ask.Get("country")),
            ["teacher"] = ClassChangeAsks.Raw(ask.Get("teacher")),
            ["tags"] = tags.Value,
            ["schedules"] = slots.Value,
        });
        if (!body.IsSuccess)
        {
            return Result.Fail<ClassWrites.NewClass>(body.Error!);
        }

        var input = await ClassWrites.ParseNewAsync(tx, body.Value!, (int)gender, ct);
        return input.IsSuccess ? input : Result.Fail<ClassWrites.NewClass>(ClassChangeAsks.WithZones(input.Error!));
    }

    private async Task<Result<ChangeLine>> OpenAsync(ClassChangeAsk ask)
    {
        var input = await NewClassAsync(ask);
        if (!input.IsSuccess)
        {
            return Result.Fail<ChangeLine>(input.Error!);
        }

        var optional = Optional(ask);
        if (!optional.IsSuccess)
        {
            return Result.Fail<ChangeLine>(optional.Error!);
        }

        var opened = input.Value!;
        if (!_opened.Add(ClassWrites.Signature(opened)))
        {
            return Result.Fail<ChangeLine>(ClassChanges.JustCreated);
        }

        var (id, _) = await ClassWrites.CreateAsync(tx, clock, opened, by, ct);
        await ClassWrites.SaveOptionalAsync(tx, id, optional.Value!, ct);
        var head = await HeadAsync(id);
        var tags = (await TagsAsync()).Where(t => opened.Tags.Contains(t.Id)).Select(t => t.Name);
        var times = opened.Slots.Select(s => ClassChangeLines.TimeOf(s.Day, s.Hour, s.Minute, s.Timezone));
        return Result.Ok(ClassChangeLines.Opened(head.Code, head.Level, opened, head.TeacherName, times, optional.Value!, tags));
    }

    private static Result<ClassWrites.Optional> Optional(ClassChangeAsk ask)
    {
        var language = ClassChangeAsks.IdOfName(ask.Get("language"), ClassWrites.Languages, "language");
        if (!language.IsSuccess)
        {
            return Result.Fail<ClassWrites.Optional>(language.Error!);
        }

        var body = ClassChangeAsks.Body(new JsonObject
        {
            ["startedOn"] = ClassChangeAsks.Raw(ask.Get("start_date")),
            ["languageId"] = language.Value,
            ["format"] = ClassChangeAsks.FormatOf(ask.Get("format")),
            ["address"] = ClassChangeAsks.Raw(ask.Get("address")),
        });
        return body.IsSuccess ? ClassWrites.ParseOptional(body.Value!) : Result.Fail<ClassWrites.Optional>(body.Error!);
    }

    private async Task<Result<ChangeLine>> ChangeAsync(ClassChangeAsk ask)
    {
        var id = ask.ClassId!.Value;
        if (await ClassGuards.FindActiveClassAsync(tx, id, ct) is not { } guard)
        {
            return Result.Fail<ChangeLine>(Refusals.ClassNotFoundDetail);
        }

        var head = await HeadAsync(id);
        var present = await PresentAsync(id);
        var tagNames = await TagsAsync();
        var edit = await EditAsync(ask, guard, present, tagNames);
        if (!edit.IsSuccess)
        {
            return Result.Fail<ChangeLine>(edit.Error!);
        }

        var (same, differences) = await DifferencesAsync(ask, present, edit.Value!, tagNames);
        if (same)
        {
            return Nothing(head);
        }

        await ClassWrites.SaveDetailsAsync(tx, id, edit.Value!, by, ct);
        await ClassWrites.WriteUpdatedAsync(tx, clock, id, by, ct);
        var teachers = await TeachersAsync(head, edit.Value!.Teacher);
        return Result.Ok(ClassChangeLines.Changed(head.Words, head.Teacher, differences, teachers));
    }

    // The route's reader gets the named values, and for the rest ones it always takes; those are then put back as the class holds them, so that nothing unnamed is rewritten.
    private async Task<Result<ClassWrites.ClassEdit>> EditAsync(ClassChangeAsk ask, ClassGuards.ClassHead guard, Present present, IReadOnlyList<(int Id, string Name)> tagNames)
    {
        var language = ClassChangeAsks.IdOfName(ask.Get("language"), ClassWrites.Languages, "language");
        var tags = ask.Has("tags")
            ? ClassChangeAsks.TagIds(ask.Get("tags"), tagNames)
            : Result.Ok<JsonNode?>(new JsonArray([.. present.Tags.Select(t => (JsonNode?)JsonValue.Create(t))]));
        if (!language.IsSuccess || !tags.IsSuccess)
        {
            return Result.Fail<ClassWrites.ClassEdit>(language.Error ?? tags.Error!);
        }

        var body = ClassChangeAsks.Body(new JsonObject
        {
            ["languageId"] = language.Value,
            ["startedOn"] = ClassChangeAsks.Raw(ask.Get("start_date")),
            ["format"] = ask.Has("format") ? ClassChangeAsks.FormatOf(ask.Get("format")) : JsonValue.Create("Offline"),
            ["address"] = ClassChangeAsks.Raw(ask.Get("address")),
            ["city"] = ClassChangeAsks.Raw(ask.Get("city")),
            ["country"] = ClassChangeAsks.Raw(ask.Get("country")),
            ["location"] = ClassChangeAsks.Raw(ask.Get("location")),
            ["teacher"] = ask.Has("teacher") ? ClassChangeAsks.Raw(ask.Get("teacher")) : JsonValue.Create(present.Teacher),
            ["tags"] = tags.Value,
            ["schedules"] = new JsonArray(),
        });
        if (!body.IsSuccess)
        {
            return Result.Fail<ClassWrites.ClassEdit>(body.Error!);
        }

        var read = await ClassWrites.ParseUpdateAsync(tx, body.Value!, guard, ct);
        if (!read.IsSuccess)
        {
            return read;
        }

        var edit = read.Value!;
        var text = new Dictionary<string, string?>
        {
            ["address"] = ask.Has("address") ? edit.Text["address"] : present.Address,
            ["city"] = ask.Has("city") ? edit.Text["city"] : present.City,
            ["country"] = ask.Has("country") ? edit.Text["country"] : present.Country,
            ["location"] = ask.Has("location") ? edit.Text["location"] : present.Location,
        };
        return Result.Ok(edit with
        {
            LanguageId = ask.Has("language") ? edit.LanguageId : present.LanguageId,
            StartedOn = ask.Has("start_date") ? edit.StartedOn : present.StartedOn,
            Format = ask.Has("format") ? edit.Format : present.Format,
            Text = text,
        });
    }

    // Each named detail as it was and as it will be, in the order the screen has them, and whether all are the same. They are compared as they are, and worded for a line after.
    private async Task<(bool Same, List<ClassChangeLines.Difference> Named)> DifferencesAsync(ClassChangeAsk ask, Present was, ClassWrites.ClassEdit will, IReadOnlyList<(int Id, string Name)> tagNames)
    {
        string? Tags(IEnumerable<int> ids)
        {
            var names = tagNames.Where(t => ids.Contains(t.Id)).Select(t => t.Name).ToList();
            return names.Count == 0 ? null : string.Join(", ", names);
        }

        List<(string Name, string Label, string? Old, string? New)> all =
        [
            ("teacher", "teacher", await PersonAsync(was.Teacher), await PersonAsync(will.Teacher)),
            ("start_date", "start date", was.StartedOn, will.StartedOn),
            ("language", "language", ClassWrites.LanguageName(was.LanguageId), ClassWrites.LanguageName(will.LanguageId)),
            ("format", "format", was.Format.ToLowerInvariant(), will.Format.ToLowerInvariant()),
            ("location", "location", Quoted(was.Location), Quoted(will.Text["location"])),
            ("address", "address", Quoted(was.Address), Quoted(will.Text["address"])),
            ("city", "city", Quoted(was.City), Quoted(will.Text["city"])),
            ("country", "country", Quoted(was.Country), Quoted(will.Text["country"])),
            ("tags", "tags", Tags(was.Tags), Tags(will.Tags)),
        ];
        var named = all.Where(d => ask.Has(d.Name)).ToList();
        return (named.All(d => d.Old == d.New), [.. named.Select(d => new ClassChangeLines.Difference(d.Label, Worded(d.Name, d.Old), Worded(d.Name, d.New)))]);
    }

    private static string? Quoted(string? text) => string.IsNullOrEmpty(text) ? null : PhpText.HtmlDecode(text);

    // A typed text is quoted on the line; a teacher's and a tag's name cannot hold a quotation mark of their own there either.
    private static string Worded(string name, string? value) => value switch
    {
        null => "none",
        _ when name is "location" or "address" or "city" or "country" => $"\"{ClassChangeLines.Typed(value)}\"",
        _ => ClassChangeLines.Typed(value),
    };

    private static Result<ChangeLine> Nothing(Head head) => Result.Fail<ChangeLine>($"Nothing would change in class {head.Code}");

    // The old and the new teacher when they differ, each with their number.
    private async Task<(int From, string FromWords, int To, string ToWords)?> TeachersAsync(Head head, int teacher) =>
        head.Teacher is int old && old != teacher ? (old, await PersonAsync(old) ?? "none", teacher, await PersonAsync(teacher) ?? "none") : null;

    private async Task<string?> PersonAsync(int token) => token <= 0 ? null : ClassChangeLines.Person(token, await NameAsync(token));

    private async Task<string> NameAsync(int token) =>
        PhpText.HtmlDecode((await tx.ListAsync(
            $"""select coalesce(name, '') as "Value" from membership.v_members where token = {token} limit 1""", row => row.Text("Value"), ct)).FirstOrDefault() ?? string.Empty);

    private async Task<Head> HeadAsync(int classId) =>
        (await tx.ListAsync(
            $"""
            select c.code as "Code", coalesce(cl.name, '') as "Level", c.teacher as "Teacher", coalesce(m.name, '') as "Name"
            from classes.classes c
            left join classes.class_levels cl on cl.id = c.class_level_id
            left join membership.v_members m on m.token = c.teacher
            where c.id = {classId}
            limit 1
            """,
            row => new Head(row.Text("Code"), row.Text("Level"), row.IntOrNull("Teacher"), PhpText.HtmlDecode(row.Text("Name"))),
            ct)).Single();

    private async Task<Present> PresentAsync(int classId) =>
        (await tx.ListAsync(
            $"""
            select to_char(c.started_on, 'YYYY-MM-DD') as "StartedOn", c.language_id as "LanguageId", c.format::text as "Format", c.address::text as "Address",
                   c.city::text as "City", c.country::text as "Country", c.location::text as "Location", coalesce(c.teacher, 0) as "Teacher",
                   array(select t.id::text from classes.class_tags ct join classes.tags t on t.id = ct.tag_id
                         where ct.class_id = c.id and ct.deleted_at is null and t.deleted_at is null order by t.id) as "Tags"
            from classes.classes c
            where c.id = {classId}
            """,
            row => new Present(
                row.TextOrNull("StartedOn"), row.IntOrNull("LanguageId"), row.Text("Format"), row.TextOrNull("Address"), row.TextOrNull("City"), row.TextOrNull("Country"),
                row.TextOrNull("Location"), row.Int("Teacher"), [.. row.TextArray("Tags").Select(t => int.Parse(t, System.Globalization.CultureInfo.InvariantCulture))]),
            ct)).Single();

    private async Task<IReadOnlyList<(int Id, string Name)>> LevelsAsync() =>
        await tx.ListAsync(
            $"""select id as "Id", name as "Name" from classes.class_levels order by sort_order, id limit {MaxRows}""", row => (row.Int("Id"), row.Text("Name")), ct);

    private async Task<IReadOnlyList<(int Id, string Name)>> TagsAsync() =>
        await tx.ListAsync(
            $"""select id as "Id", name as "Name" from classes.tags where deleted_at is null order by rtrim(name::text) collate "geo_ci_ai" nulls first, id limit {MaxRows}""",
            row => (row.Int("Id"), PhpText.HtmlDecode(row.Text("Name"))),
            ct);
}

using Tsr.Classes.Api.Domain;

namespace Tsr.Classes.Api;

/// <summary>What Class summary counts for a class in a period. <paramref name="NotFilled"/> is counted class by class, so that of several classes is their sum and not Expected less Filled.</summary>
public sealed record HeldCounts(
    int Expected, int Filled, int Held, int NotFilled, long Attended, long Marked, int WithLength, long Minutes, int Arabic, int Aqaed, int Ahkam, int Akhlaq, int Other);

/// <summary>The standard MCQs of a class as they stand now.</summary>
public sealed record McqCounts(int Expected, int Conducted, int Pending);

/// <summary>
/// The counts behind every figure of a class, or of several classes added up, and the one place where they become shares and averages: with the arithmetic of Class summary and MCQ adherence, so a share of several classes
/// is never an average of percentages. <paramref name="Held"/> is null when no class was scheduled in the period, <paramref name="Mcqs"/> when there is no standard MCQ: there is nothing to count.
/// </summary>
public sealed record ClassCounts(HeldCounts? Held, int Late, McqCounts? Mcqs)
{
    public static ClassCounts Sum(IReadOnlyList<ClassCounts> of)
    {
        ArgumentNullException.ThrowIfNull(of);
        var held = of.Select(c => c.Held).OfType<HeldCounts>().ToList();
        var mcqs = of.Select(c => c.Mcqs).OfType<McqCounts>().ToList();
        return new ClassCounts(held.Count == 0 ? null : held.Aggregate(Add), of.Sum(c => c.Late), mcqs.Count == 0 ? null : mcqs.Aggregate(Add));
    }

    /// <summary>The figures by name: whole numbers, and the MCQ adherence with one decimal. One with nothing to count, or nothing to divide by, is not there.</summary>
    public IReadOnlyDictionary<string, object> Figures()
    {
        var figures = new Dictionary<string, object> { ["late"] = Late };
        if (Held is { } held)
        {
            AddHeld(figures, held);
        }

        if (Mcqs is { } mcqs)
        {
            figures["mcqExpected"] = mcqs.Expected;
            figures["mcqConducted"] = mcqs.Conducted;
            figures["mcqPending"] = mcqs.Pending;
            figures["mcqSkipped"] = mcqs.Expected - mcqs.Conducted - mcqs.Pending;
            figures["mcqAdherence"] = McqAdherence.Percent(mcqs.Conducted, mcqs.Expected);
        }

        return figures;
    }

    private static void AddHeld(Dictionary<string, object> figures, HeldCounts c)
    {
        var worked = SummaryFigures.Of(new SummaryFigures.Sums(c.Expected, c.Filled, c.Held, c.Attended, c.Marked, c.WithLength, c.Minutes, c.Arabic, c.Aqaed, c.Ahkam, c.Akhlaq, c.Other));
        figures["expected"] = c.Expected;
        figures["filled"] = c.Filled;
        figures["held"] = c.Held;
        figures["notHeld"] = worked.NotConducted;
        figures["notFilled"] = c.NotFilled;
        AddWhen(c.Expected > 0, "heldOfExpected", worked.PercentConduction);
        AddWhen(c.Filled > 0, "heldOfForms", ClassFigures.Share(c.Held, c.Filled));
        AddWhen(c.Marked > 0, "attendance", worked.PercentAttendance);
        AddWhen(c.Held > 0, "students", worked.AvgStudents);
        AddWhen(c.WithLength > 0, "minutes", worked.AvgDuration);
        figures["arabic"] = c.Arabic;
        figures["aqaed"] = c.Aqaed;
        figures["ahkam"] = c.Ahkam;
        figures["akhlaq"] = c.Akhlaq;
        figures["other"] = c.Other;

        void AddWhen(bool countable, string name, int value)
        {
            if (countable)
            {
                figures[name] = value;
            }
        }
    }

    private static HeldCounts Add(HeldCounts a, HeldCounts b) => new(
        a.Expected + b.Expected, a.Filled + b.Filled, a.Held + b.Held, a.NotFilled + b.NotFilled, a.Attended + b.Attended, a.Marked + b.Marked, a.WithLength + b.WithLength, a.Minutes + b.Minutes,
        a.Arabic + b.Arabic, a.Aqaed + b.Aqaed, a.Ahkam + b.Ahkam, a.Akhlaq + b.Akhlaq, a.Other + b.Other);

    private static McqCounts Add(McqCounts a, McqCounts b) => new(a.Expected + b.Expected, a.Conducted + b.Conducted, a.Pending + b.Pending);
}

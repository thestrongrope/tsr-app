using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace Tsr.Assessment.Api.Tests;

/// <summary>The tables of schema "assessment", read from the model alone (no database). The migrated database is checked in db/tests.</summary>
public sealed class AssessmentContextTests
{
    private static readonly string[] Expected =
    [
        "spot_quiz_questions",
        "spot_quiz_responses",
        "spot_quiz_submissions",
        "spot_quizzes",
        "standard_mcq_questions",
        "standard_mcqs",
        "mcq_sets",
        "mcq_texts",
        "mcq_text_history",
        "mcq_archive",
        "mcq_assignments",
        "mcq_terms",
        "quiz_campaigns",
        "quiz_state",
        "quiz_registrations",
        "quiz_responses",
        "competitions",
        "competition_episodes",
        "competition_questions",
        "competition_entries",
        "competition_winners",
        "competition_left_out",
        "competition_invited",
        "competition_pictures",
        "competition_themes",
        "competition_theme_pictures",
    ];

    [Test]
    public void The_context_owns_exactly_its_tables_in_its_schema()
    {
        var options = new DbContextOptionsBuilder<AssessmentContext>().UseNpgsql("Host=unused").Options;
        using var context = new AssessmentContext(options);

        var model = context.GetService<IDesignTimeModel>().Model;
        var tables = model.GetEntityTypes().Select(e => e.GetTableName()).Order().ToList();

        Assert.That(model.GetDefaultSchema(), Is.EqualTo("assessment"));
        Assert.That(tables, Is.EqualTo(Expected.Order().ToList()));
    }
}

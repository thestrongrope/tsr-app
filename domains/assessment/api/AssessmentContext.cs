using Microsoft.EntityFrameworkCore;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api;

/// <summary>
/// assessment's tables, schema "assessment": spot quizzes with their questions, submissions and responses, the standard MCQ bank and the MCQ page's own tables
/// and the quiz campaigns. Names, keys and indexes follow PHP's, so the data move is a copy. A class, level, language, topic or member
/// is a plain integer (another domain's row): no foreign key leaves the schema, and PHP declared none inside it. PHP's spot quiz
/// trigger (a random unique <c>code</c> on insert) is not ported: the slice that creates a quiz will do it.
/// </summary>
internal sealed class AssessmentContext(DbContextOptions<AssessmentContext> options) : TsrDbContext(options, SchemaName)
{
    public const string SchemaName = "assessment";

    private const string Now = "now()";

    public DbSet<SpotQuiz> SpotQuizzes => Set<SpotQuiz>();

    public DbSet<SpotQuizQuestion> SpotQuizQuestions => Set<SpotQuizQuestion>();

    public DbSet<SpotQuizSubmission> SpotQuizSubmissions => Set<SpotQuizSubmission>();

    public DbSet<SpotQuizResponse> SpotQuizResponses => Set<SpotQuizResponse>();

    public DbSet<StandardMcq> StandardMcqs => Set<StandardMcq>();

    public DbSet<StandardMcqQuestion> StandardMcqQuestions => Set<StandardMcqQuestion>();

    public DbSet<McqSetRow> McqSets => Set<McqSetRow>();

    public DbSet<McqTextRow> McqTexts => Set<McqTextRow>();

    public DbSet<McqTextHistoryRow> McqTextHistory => Set<McqTextHistoryRow>();

    public DbSet<McqArchiveRow> McqArchive => Set<McqArchiveRow>();

    public DbSet<McqAssignmentRow> McqAssignments => Set<McqAssignmentRow>();

    public DbSet<McqTermRow> McqTerms => Set<McqTermRow>();

    public DbSet<QuizCampaign> QuizCampaigns => Set<QuizCampaign>();

    public DbSet<QuizState> QuizStates => Set<QuizState>();

    public DbSet<QuizRegistration> QuizRegistrations => Set<QuizRegistration>();

    public DbSet<QuizResponse> QuizResponses => Set<QuizResponse>();

    public DbSet<CompetitionRow> Competitions => Set<CompetitionRow>();

    public DbSet<CompetitionEpisodeRow> CompetitionEpisodes => Set<CompetitionEpisodeRow>();

    public DbSet<CompetitionQuestionRow> CompetitionQuestions => Set<CompetitionQuestionRow>();

    public DbSet<CompetitionEntryRow> CompetitionEntries => Set<CompetitionEntryRow>();

    public DbSet<CompetitionWinnerRow> CompetitionWinners => Set<CompetitionWinnerRow>();

    public DbSet<CompetitionLeftOutRow> CompetitionLeftOut => Set<CompetitionLeftOutRow>();

    public DbSet<CompetitionInvitedRow> CompetitionInvited => Set<CompetitionInvitedRow>();

    public DbSet<CompetitionPictureRow> CompetitionPictures => Set<CompetitionPictureRow>();

    public DbSet<CompetitionThemeRow> CompetitionThemes => Set<CompetitionThemeRow>();

    public DbSet<CompetitionThemePictureRow> CompetitionThemePictures => Set<CompetitionThemePictureRow>();

    protected override void Configure(ModelBuilder modelBuilder)
    {
        ConfigureCompetitions(modelBuilder);
        ConfigureSpotQuizzes(modelBuilder);
        ConfigureStandardMcqs(modelBuilder);
        ConfigureMcqPage(modelBuilder);

        modelBuilder.Entity<QuizState>(state =>
        {
            state.ToTable("quiz_state");
            state.HasKey(q => q.Name);
            state.Property(q => q.Name).HasMaxLength(50);
            state.Property(q => q.Document).HasColumnType("jsonb");
            state.Property(q => q.UpdatedAt).HasDefaultValueSql(Now);
        });

        modelBuilder.Entity<QuizCampaign>(campaign => campaign.Property(c => c.Name).HasMaxLength(300));

        // PHP's names (no snake case): the columns the extra-student link reads as identity user ids keep 'userid'.
        modelBuilder.Entity<QuizRegistration>(registration =>
        {
            registration.Property(r => r.CampaignId).HasColumnName("campaignid");
            registration.Property(r => r.UserId).HasColumnName("userid");
            registration.Property(r => r.Score).HasDefaultValue(0);
        });

        modelBuilder.Entity<QuizResponse>(response =>
        {
            response.Property(r => r.QuizId).HasColumnName("quizid");
            response.Property(r => r.UserId).HasColumnName("userid");
            response.Property(r => r.QuestionId).HasColumnName("questionid");
        });
    }

    private const string SlotCheck = "slot in ('banner', 'frame')";

    private static void ConfigureCompetitions(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CompetitionRow>(competition =>
        {
            competition.ToTable("competitions");
            competition.Property(c => c.Prizes).HasColumnType("jsonb");
            competition.Property(c => c.RecentWinnerEpisodes).HasDefaultValue(2);
            competition.Property(c => c.RulesText).HasDefaultValue(string.Empty);
        });

        modelBuilder.Entity<CompetitionEpisodeRow>(episode =>
        {
            episode.ToTable("competition_episodes");
            episode.HasOne<CompetitionRow>().WithMany().HasForeignKey(e => e.CompetitionId).OnDelete(DeleteBehavior.Cascade);
            episode.HasIndex(e => new { e.CompetitionId, e.Number }).IsUnique().HasDatabaseName("competition_episodes_number");
        });

        modelBuilder.Entity<CompetitionQuestionRow>(question =>
        {
            question.ToTable("competition_questions");
            question.Property(q => q.Options).HasColumnType("jsonb");
            question.HasOne<CompetitionEpisodeRow>().WithMany().HasForeignKey(q => q.EpisodeId).OnDelete(DeleteBehavior.Cascade);
            question.HasIndex(q => new { q.EpisodeId, q.Position }).IsUnique().HasDatabaseName("competition_questions_position");
        });

        modelBuilder.Entity<CompetitionEntryRow>(entry =>
        {
            entry.ToTable("competition_entries");
            entry.Property(e => e.Answers).HasColumnType("jsonb");
            entry.HasOne<CompetitionEpisodeRow>().WithMany().HasForeignKey(e => e.EpisodeId).OnDelete(DeleteBehavior.Cascade);
            entry.HasIndex(e => new { e.EpisodeId, e.Token }).IsUnique().HasDatabaseName("competition_entries_member");
        });

        modelBuilder.Entity<CompetitionWinnerRow>(winner =>
        {
            winner.ToTable("competition_winners");
            winner.HasOne<CompetitionRow>().WithMany().HasForeignKey(w => w.CompetitionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CompetitionLeftOutRow>(member =>
        {
            member.ToTable("competition_left_out");
            member.HasKey(m => new { m.CompetitionId, m.Token });
            member.HasOne<CompetitionRow>().WithMany().HasForeignKey(m => m.CompetitionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CompetitionInvitedRow>(member =>
        {
            member.ToTable("competition_invited");
            member.HasKey(m => new { m.CompetitionId, m.Token });
            member.HasOne<CompetitionRow>().WithMany().HasForeignKey(m => m.CompetitionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CompetitionPictureRow>(picture =>
        {
            picture.ToTable("competition_pictures", table => table.HasCheckConstraint("competition_pictures_slot", SlotCheck));
            picture.HasKey(p => new { p.CompetitionId, p.Slot });
            picture.HasOne<CompetitionRow>().WithMany().HasForeignKey(p => p.CompetitionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CompetitionThemeRow>(theme =>
        {
            theme.ToTable("competition_themes");
            theme.HasIndex(t => t.Name).IsUnique().HasDatabaseName("competition_themes_name");
        });

        modelBuilder.Entity<CompetitionThemePictureRow>(picture =>
        {
            picture.ToTable("competition_theme_pictures", table => table.HasCheckConstraint("competition_theme_pictures_slot", SlotCheck));
            picture.HasKey(p => new { p.ThemeId, p.Slot });
            picture.HasOne<CompetitionThemeRow>().WithMany().HasForeignKey(p => p.ThemeId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureSpotQuizzes(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SpotQuiz>(quiz =>
        {
            quiz.Property(q => q.Code).HasMaxLength(100);
            quiz.Property(q => q.McqCode).HasMaxLength(200);
            quiz.Property(q => q.Name).HasMaxLength(300);
            quiz.Property(q => q.Topic).HasMaxLength(300);
            quiz.Property(q => q.RestrictToClass).HasDefaultValue((short)1);
            quiz.Property(q => q.CreatedAt).HasDefaultValueSql(Now);
            quiz.HasIndex(q => new { q.ClassId, q.PublishedAt }).HasDatabaseName("idx_sq_class_published");
            quiz.HasIndex(q => q.Code).IsUnique().HasDatabaseName("spot_quizzes_code");
        });

        modelBuilder.Entity<SpotQuizQuestion>(question =>
        {
            question.Property(q => q.Question).HasMaxLength(1000);
            question.Property(q => q.Option1).HasMaxLength(1000);
            question.Property(q => q.Option2).HasMaxLength(1000);
            question.Property(q => q.Option3).HasMaxLength(1000);
            question.Property(q => q.Option4).HasMaxLength(1000);
            question.Property(q => q.Option5).HasMaxLength(1000);
            question.Property(q => q.CreatedAt).HasDefaultValueSql(Now);
            question.Property(q => q.OptionDisplayOrder).HasMaxLength(50);
            question.HasIndex(q => q.SpotQuizId).HasDatabaseName("idx_sqq_quiz");
        });

        modelBuilder.Entity<SpotQuizSubmission>(submission => submission.Property(s => s.CreatedAt).HasDefaultValueSql(Now));

        modelBuilder.Entity<SpotQuizResponse>(response =>
        {
            response.Property(r => r.Response).HasMaxLength(1000);
            response.Property(r => r.CorrectResponse).HasMaxLength(1000);
            response.Property(r => r.CreatedAt).HasDefaultValueSql(Now);
            response.HasIndex(r => new { r.SpotQuizQuestionId, r.Token }).IsUnique().HasDatabaseName("spot_quiz_responses_question_token");
            response.HasIndex(r => new { r.SpotQuizId, r.Token }).HasDatabaseName("idx_sqr_quiz_token");
            response.HasIndex(r => r.Token).HasDatabaseName("idx_sqr_token");
        });
    }

    private static void ConfigureStandardMcqs(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StandardMcq>(mcq =>
        {
            mcq.Property(m => m.Code).HasMaxLength(200);
            mcq.Property(m => m.Topic).HasMaxLength(500);
            mcq.Property(m => m.Subject).HasMaxLength(500);
            mcq.Property(m => m.Lesson).HasMaxLength(500);
            mcq.Property(m => m.Name).HasMaxLength(100);
            mcq.Property(m => m.CreatedAt).HasDefaultValueSql(Now);
        });

        modelBuilder.Entity<StandardMcqQuestion>(question =>
        {
            question.Property(q => q.McqCode).HasMaxLength(200);
            question.Property(q => q.Question).HasMaxLength(500);
            question.Property(q => q.Answer).HasMaxLength(500);
            question.Property(q => q.Option1).HasMaxLength(500);
            question.Property(q => q.Option2).HasMaxLength(500);
            question.Property(q => q.Option3).HasMaxLength(500);
            question.Property(q => q.ReasonOption1).HasMaxLength(500);
            question.Property(q => q.ReasonOption2).HasMaxLength(500);
            question.Property(q => q.ReasonOption3).HasMaxLength(500);
            question.Property(q => q.CreatedAt).HasDefaultValueSql(Now);
        });
    }

    // The MCQ page (issue 648): one lesson is one set with up to three texts; only approving copies a text into the standard MCQ tables.
    private static void ConfigureMcqPage(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<McqSetRow>(set =>
        {
            set.ToTable("mcq_sets");
            set.Property(s => s.CodeTail).HasColumnType("citext");
            set.HasIndex(s => s.CodeTail).IsUnique().HasDatabaseName("mcq_sets_code_tail");
        });

        modelBuilder.Entity<McqTextRow>(text =>
        {
            text.ToTable("mcq_texts", table =>
            {
                table.HasCheckConstraint("mcq_texts_language", "language in ('en', 'ur', 'gu')");
                table.HasCheckConstraint("mcq_texts_state", "state in ('draft', 'in_use', 'look_again')");
            });
            text.HasKey(t => new { t.SetId, t.Language });
            text.Property(t => t.Language).HasColumnType("citext");
            text.Property(t => t.Code).HasColumnType("citext");
            text.Property(t => t.Topic).HasColumnType("citext");
            text.Property(t => t.Subject).HasColumnType("citext");
            text.Property(t => t.Lesson).HasColumnType("citext");
            text.Property(t => t.Name).HasColumnType("citext");
            text.Property(t => t.Questions).HasColumnType("jsonb");
            text.Property(t => t.State).HasColumnType("citext");
            text.HasOne<McqSetRow>().WithMany().HasForeignKey(t => t.SetId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<McqTextHistoryRow>(entry =>
        {
            entry.ToTable("mcq_text_history");
            entry.Property(e => e.Language).HasColumnType("citext");
            entry.Property(e => e.Action).HasColumnType("citext");
            entry.Property(e => e.Before).HasColumnType("jsonb");
            entry.Property(e => e.At).HasDefaultValueSql(Now);
            entry.HasOne<McqSetRow>().WithMany().HasForeignKey(e => e.SetId).OnDelete(DeleteBehavior.Cascade);
            entry.HasIndex(e => new { e.SetId, e.Language }).HasDatabaseName("idx_mcq_text_history_text");
        });

        modelBuilder.Entity<McqArchiveRow>(archive =>
        {
            archive.ToTable("mcq_archive");
            archive.HasKey(a => a.Code);
            archive.Property(a => a.Code).HasColumnType("citext");
            archive.Property(a => a.Headings).HasColumnType("jsonb");
            archive.Property(a => a.Questions).HasColumnType("jsonb");
            archive.HasOne<McqSetRow>().WithMany().HasForeignKey(a => a.Covers).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<McqAssignmentRow>(assignment =>
        {
            assignment.ToTable("mcq_assignments", table => table.HasCheckConstraint("mcq_assignments_language", "language in ('ur', 'gu')"));
            assignment.HasKey(a => new { a.SetId, a.Language });
            assignment.Property(a => a.Language).HasColumnType("citext");
            assignment.HasOne<McqSetRow>().WithMany().HasForeignKey(a => a.SetId).OnDelete(DeleteBehavior.Cascade);
            assignment.HasIndex(a => a.Token).HasDatabaseName("idx_mcq_assignments_token");
        });

        modelBuilder.Entity<McqTermRow>(term =>
        {
            term.ToTable("mcq_terms", table =>
            {
                table.HasCheckConstraint("mcq_terms_language", "language in ('ur', 'gu')");
                table.HasCheckConstraint("mcq_terms_kind", "kind in ('topic', 'subject', 'word')");
            });
            term.HasKey(t => new { t.Language, t.Kind, t.English });
            term.Property(t => t.Language).HasColumnType("citext");
            term.Property(t => t.Kind).HasColumnType("citext");
            term.Property(t => t.English).HasColumnType("citext");
        });
    }
}

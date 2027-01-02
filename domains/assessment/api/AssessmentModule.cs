using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tsr.Assessment.Api.Domain;
using Tsr.Assessment.Api.Features.AdminCompetition;
using Tsr.Assessment.Api.Features.AdminCompetitionPictures;
using Tsr.Assessment.Api.Features.AdminCompetitionThemePick;
using Tsr.Assessment.Api.Features.AdminCompetitionThemePictures;
using Tsr.Assessment.Api.Features.AdminCompetitionThemes;
using Tsr.Assessment.Api.Features.AdminCompetitionCopy;
using Tsr.Assessment.Api.Features.AdminCompetitionInvited;
using Tsr.Assessment.Api.Features.AdminCompetitionQuestions;
using Tsr.Assessment.Api.Features.AdminCompetitions;
using Tsr.Assessment.Api.Features.AdminQuiz;
using Tsr.Assessment.Api.Features.AdminQuizDownload;
using Tsr.Assessment.Api.Features.AdminQuizPublish;
using Tsr.Assessment.Api.Features.AdminQuizReset;
using Tsr.Assessment.Api.Features.AdminQuizSettingsRefresh;
using Tsr.Assessment.Api.Features.AdminQuizStats;
using Tsr.Assessment.Api.Features.AdminQuizStatsMembers;
using Tsr.Assessment.Api.Features.AdminQuizWinnersGenerate;
using Tsr.Assessment.Api.Features.AdminQuizWinnersRegenerate;
using Tsr.Assessment.Api.Features.ChildScores;
using Tsr.Assessment.Api.Features.CompetitionPictures;
using Tsr.Assessment.Api.Features.ClassMyScores;
using Tsr.Assessment.Api.Features.ClassQuizzes;
using Tsr.Assessment.Api.Features.CopyClasses;
using Tsr.Assessment.Api.Features.CopyQuizzes;
using Tsr.Assessment.Api.Features.CopyTopics;
using Tsr.Assessment.Api.Features.ManageCopy;
using Tsr.Assessment.Api.Features.ManageCreate;
using Tsr.Assessment.Api.Features.ManageDeactivate;
using Tsr.Assessment.Api.Features.ManageList;
using Tsr.Assessment.Api.Features.ManageOffline;
using Tsr.Assessment.Api.Features.ManageOfflineSave;
using Tsr.Assessment.Api.Features.ManagePublish;
using Tsr.Assessment.Api.Features.ManageQuiz;
using Tsr.Assessment.Api.Features.ManageScoreAnswers;
using Tsr.Assessment.Api.Features.ManageScores;
using Tsr.Assessment.Api.Features.ManageSheet;
using Tsr.Assessment.Api.Features.ManageStandard;
using Tsr.Assessment.Api.Features.ManageStandardCopy;
using Tsr.Assessment.Api.Features.ManageTopics;
using Tsr.Assessment.Api.Features.ManageUpdate;
using Tsr.Assessment.Api.Features.MyMcqReviews;
using Tsr.Assessment.Api.Features.OpenQuizzes;
using Tsr.Assessment.Api.Features.QuizByCode;
using Tsr.Assessment.Api.Features.QuizDetail;
using Tsr.Assessment.Api.Features.QuizInfo;
using Tsr.Assessment.Api.Features.QuizMyScore;
using Tsr.Assessment.Api.Features.QuizQuestions;
using Tsr.Assessment.Api.Features.QuizSubmit;
using Tsr.Assessment.Api.Features.StandardMcqAssign;
using Tsr.Assessment.Api.Features.StandardMcqReviewers;
using Tsr.Assessment.Api.Features.StandardMcqSets;
using Tsr.Assessment.Api.Features.StandardMcqTerms;
using Tsr.Assessment.Api.Features.StandardMcqSet;
using Tsr.Assessment.Api.Features.StandardMcqSetCreate;
using Tsr.Assessment.Api.Features.StandardMcqTextSave;
using Tsr.Assessment.Api.Features.StandardMcqTextApprove;
using Tsr.Assessment.Api.Features.StandardMcqTextWithdraw;
using Tsr.Assessment.Api.Features.StandardMcqTextHistory;
using Tsr.Assessment.Api.Features.StandardMcqPaste;
using Tsr.Assessment.Api.Features.StandardMcqSheetGone;
using Tsr.Assessment.Api.Features.AdminCompetitionDraw;
using Tsr.Assessment.Api.Features.AdminCompetitionRun;
using Tsr.Assessment.Api.Features.AdminCompetitionState;
using Tsr.Assessment.Api.Features.CompetitionEpisodes;
using Tsr.Assessment.Api.Features.CompetitionRulesPage;
using Tsr.Assessment.Api.Features.CompetitionWinnersPublic;
using Tsr.Assessment.Api.Workers;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api;

/// <summary>
/// assessment: spot quizzes, standard MCQs and quiz campaigns. Tables and every route of the MCQ surface; no public interface.
/// </summary>
public static class AssessmentModule
{
    /// <summary>Other domain modules this one may use (domains/CLAUDE.md rule 7). access (permissions); notifications (the quiz announcement command); platform (ReportExport: the PDF of a quiz sheet); classes, membership and identity are read through their v_* views.</summary>
    public static readonly IReadOnlyList<string> Dependencies = ["access", "notifications", "platform"];

    /// <summary>
    /// Registers assessment's context and migrations for the migrate job only (Entity Framework is JIT only). The host calls it
    /// in migrate mode just before <see cref="AddAssessment"/>, so the migration order is unchanged.
    /// </summary>
    [RequiresUnreferencedCode("Entity Framework is JIT only: it reflects over the context.")]
    [RequiresDynamicCode("Entity Framework is JIT only: it reflects over the context.")]
    public static IServiceCollection AddAssessmentMigrations(this IServiceCollection services)
    {
        services.AddDomainContext<AssessmentContext>(AssessmentContext.SchemaName);
        return services;
    }

    public static IServiceCollection AddAssessment(this IServiceCollection services)
    {
        services.AddTsrDataSource();
        // Google Sheets: one client for the process (it caches the access token); the credential is an optional setting, so the API starts without it and a sheet route then answers 502 or "could not be read".
        services.AddOptions<GoogleSheetsSettings>().Configure<IConfiguration>((settings, configuration) =>
        {
            settings.ServiceAccountB64 = configuration[GoogleSheetsSettings.Key];
            settings.QuizSettingsSheetId = configuration[GoogleSheetsSettings.QuizSettingsSheetKey];
        });
        services.AddSingleton<IQuizRandom, CryptoQuizRandom>();
        services.AddSingleton<SheetReadBackoff>();
        services.AddSingleton<ISheets>(provider => new GoogleSheets(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient("google-sheets"),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<GoogleSheetsSettings>>(),
            provider.GetRequiredService<TimeProvider>()));
        services.AddHttpClient("google-sheets", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.MaxResponseContentBufferSize = 20_000_000;
        });
        return services;
    }

    /// <summary>The background workers this domain owns, by the name written in <c>TSR_WORKERS</c>.</summary>
    public static readonly IReadOnlyList<string> WorkerNames = [QuizReminderWorker.WorkerName];

    /// <summary>Registers the workers named in <paramref name="enabled"/> (the host has already refused unknown names). Called only in the run mode <c>--workers</c>.</summary>
    public static IServiceCollection AddAssessmentWorkers(this IServiceCollection services, IReadOnlySet<string> enabled)
    {
        ArgumentNullException.ThrowIfNull(enabled);
        if (enabled.Contains(QuizReminderWorker.WorkerName))
        {
            services.AddHostedService<QuizReminderWorker>();
        }

        return services;
    }

    public static IEndpointRouteBuilder MapAssessment(this IEndpointRouteBuilder routes)
    {
        routes.MapQuizDetail();
        routes.MapQuizInfo();
        routes.MapQuizQuestions();
        routes.MapQuizMyScore();
        routes.MapChildScores();
        routes.MapClassMyScores();
        routes.MapClassQuizzes();
        routes.MapOpenQuizzes();
        routes.MapQuizByCode();
        routes.MapQuizSubmit();
        routes.MapStandardMcqSets();
        routes.MapStandardMcqSet();
        routes.MapStandardMcqSetCreate();
        routes.MapStandardMcqTextSave();
        routes.MapStandardMcqTextApprove();
        routes.MapStandardMcqTextWithdraw();
        routes.MapStandardMcqTextHistory();
        routes.MapStandardMcqPaste();
        routes.MapStandardMcqSheetGone();
        routes.MapStandardMcqAssign();
        routes.MapStandardMcqReviewers();
        routes.MapStandardMcqTerms();
        routes.MapMyMcqReviews();
        routes.MapAdminCompetitions();
        routes.MapAdminCompetition();
        routes.MapAdminCompetitionCopy();
        routes.MapAdminCompetitionPictures();
        routes.MapAdminCompetitionThemes();
        routes.MapAdminCompetitionThemePictures();
        routes.MapAdminCompetitionThemePick();
        routes.MapAdminCompetitionQuestions();
        routes.MapAdminCompetitionState();
        routes.MapAdminCompetitionRun();
        routes.MapAdminCompetitionInvited();
        routes.MapAdminCompetitionDraw();
        routes.MapCompetitionEpisode();
        routes.MapCompetitionRules();
        routes.MapCompetitionWinners();
        routes.MapCompetitionPictures();
        routes.MapAdminQuiz();
        routes.MapAdminQuizDownload();
        routes.MapAdminQuizPublish();
        routes.MapAdminQuizReset();
        routes.MapAdminQuizSettingsRefresh();
        routes.MapAdminQuizStats();
        routes.MapAdminQuizStatsMembers();
        routes.MapAdminQuizWinnersGenerate();
        routes.MapAdminQuizWinnersRegenerate();
        routes.MapCopyClasses();
        routes.MapCopyTopics();
        routes.MapCopyQuizzes();
        routes.MapManageList();
        routes.MapManageDeactivate();
        routes.MapManageStandard();
        routes.MapManageTopics();
        routes.MapManageQuiz();
        routes.MapManageUpdate();
        routes.MapManageCreate();
        routes.MapManageStandardCopy();
        routes.MapManageCopy();
        routes.MapManageScores();
        routes.MapManageScoreAnswers();
        routes.MapManageOffline();
        routes.MapManageOfflineSave();
        routes.MapManageSheet();
        routes.MapManagePublish();
        return routes;
    }
}

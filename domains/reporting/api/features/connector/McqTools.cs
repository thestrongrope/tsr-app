using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>
/// The two tools of translating standard MCQs. assessment's published functions hold the rules (whose MCQs, what may be written over, the checks); here are the
/// argument names. The run-log row has the number of MCQs and no text. ConnectorSlice has checked the consent and the permission before.
/// </summary>
internal static class McqTools
{
    public const string Find = "find_mcqs_to_translate";
    public const string Save = "save_mcq_drafts";

    private const string BadLanguage = "The argument language must be ur or gu";

    public static async Task<ToolOutcome> FindAsync(ToolCall call)
    {
        var (language, subject, offset) = (call.Arguments.Required("language"), call.Arguments.Text("subject"), call.Arguments.Offset());
        if ((call.Arguments.Refusal ?? LanguageFault(language)) is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var services = call.Context.RequestServices;
        var (answer, count) = await AssessmentCommands.FindMcqsToTranslateAsync(
            services.GetRequiredService<NpgsqlDataSource>(), services.GetRequiredService<Permissions>(), call.Caller, language, subject, offset, call.Ct);
        return new ToolOutcome(answer, false, Rows: count);
    }

    public static async Task<ToolOutcome> SaveAsync(ToolCall call)
    {
        var language = call.Arguments.Required("language");
        if ((call.Arguments.Refusal ?? LanguageFault(language)) is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var services = call.Context.RequestServices;
        var (refusal, answer, count) = await AssessmentCommands.SaveMcqDraftsAsync(
            services.GetRequiredService<NpgsqlDataSource>(), services.GetRequiredService<Permissions>(), call.Caller, language, call.Arguments.Value("drafts"),
            call.Context.GetConnectedApp()!, services.GetRequiredService<TimeProvider>(), call.Ct);
        return refusal is null ? new ToolOutcome(answer, false, Rows: count) : ToolOutcome.Refused(refusal);
    }

    private static string? LanguageFault(string language) => language is "ur" or "gu" ? null : BadLanguage;
}

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tsr.Access.Api;
using Tsr.Reporting.Api.Features.Connector;
using Tsr.Reporting.Api.Features.ReportList;
using Tsr.Reporting.Api.Features.ReportMake;
using Tsr.Reporting.Api.Features.ReportMessage;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>What reporting writes as JSON, without reflection. The types a cell can hold are listed, because a cell is an <c>object</c>.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ReportListSlice.Answer), TypeInfoPropertyName = "ListAnswer")]
[JsonSerializable(typeof(ReportRunning.Answer), TypeInfoPropertyName = "RunAnswer")]
[JsonSerializable(typeof(RowsAnswer), TypeInfoPropertyName = "DetailAnswer")]
[JsonSerializable(typeof(ReportMakeSlice.SavedAnswer))]
[JsonSerializable(typeof(ReportMakeSlice.DefinitionAnswer))]
[JsonSerializable(typeof(OfferedFigures.Answer), TypeInfoPropertyName = "FiguresAnswer")]
[JsonSerializable(typeof(ReportsAnswer))]
[JsonSerializable(typeof(TableAnswer))]
[JsonSerializable(typeof(FigureRowsAnswer))]
[JsonSerializable(typeof(QuestionsAnswer))]
[JsonSerializable(typeof(HistoryAnswer))]
[JsonSerializable(typeof(RunsAnswer))]
[JsonSerializable(typeof(LatestAnswer))]
[JsonSerializable(typeof(KeptAnswer))]
[JsonSerializable(typeof(StudentAnswer))]
[JsonSerializable(typeof(WhichAnswer))]
[JsonSerializable(typeof(RecordAnswer))]
[JsonSerializable(typeof(StudentQuestion))]
[JsonSerializable(typeof(PeopleAnswer))]
[JsonSerializable(typeof(ClassesAnswer))]
[JsonSerializable(typeof(McqsAnswer))]
[JsonSerializable(typeof(ReportMessageSlice.Answer), TypeInfoPropertyName = "MessageAnswer")]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(PhpFloat))]
[JsonSerializable(typeof(ProposalAnswer))]
[JsonSerializable(typeof(IReadOnlyList<TeamChangeLine>))]
internal sealed partial class ReportingJson : JsonSerializerContext
{
    /// <summary>For the answer: the host's own options (web defaults and the relaxed encoder, so '+' and non-ASCII text stay as written).</summary>
    public static ReportingJson Answers { get; } = new(new JsonSerializerOptions(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}

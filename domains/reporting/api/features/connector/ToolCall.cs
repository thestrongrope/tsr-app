using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>What a tool answers, and what its row in the run log says. <paramref name="Gender"/> 0 and no <paramref name="Key"/>: no report was run. <paramref name="ClassId"/>: the one class a question about students was of. <paramref name="Named"/>: it names a student, so it is answered only when its row is written.</summary>
internal sealed record ToolOutcome(string Text, bool IsError, string Key = "", int Version = 0, int Gender = 0, string? Level = null, bool Searched = false, int Rows = 0, int? ClassId = null, bool Named = false)
{
    public static ToolOutcome Refused(string detail, string key = "", int version = 0) => new(detail, true, key, version);
}

/// <summary>One call of a tool by a member's AI app.</summary>
internal sealed record ToolCall(HttpContext Context, Caller Caller, ToolArguments Arguments, CancellationToken Ct)
{
    /// <summary>A route's refusal as a tool error, in the route's words.</summary>
    public async Task<ToolOutcome> RefuseAsync(IResult refusal, string key = "", int version = 0)
    {
        using var body = new MemoryStream();
        var written = new DefaultHttpContext { RequestServices = Context.RequestServices };
        written.Response.Body = body;
        await refusal.ExecuteAsync(written);
        body.Position = 0;
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: Ct);
        return ToolOutcome.Refused(json.RootElement.GetProperty("detail").GetString()!, key, version);
    }
}

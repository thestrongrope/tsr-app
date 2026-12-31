using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tsr.Content.Api.Features.HolyQuran;
using Tsr.Content.Api.Features.ListPublishedArticles;
using Tsr.Content.Api.Features.VideoGuides;

namespace Tsr.Content.Api.Domain;

/// <summary>
/// The answers of content that are written from a value, the video guide list as it is read, the event calendar's list as it is read and stored, and the latest videos as they are saved, without reflection (web defaults, as the host's <c>Results.Json</c> uses).
/// The six <c>/api/v1/</c> answers and the copy's hash are written by hand with <c>Utf8JsonWriter</c> and need nothing here. Content writes no event.
/// <c>ContentJson.Tests.cs</c> writes each with reflection off.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(List<HolyQuranSlice.SurahItem>), TypeInfoPropertyName = "SurahList")]
[JsonSerializable(typeof(ListPublishedArticlesResponse))]
[JsonSerializable(typeof(List<VideoGuide>), TypeInfoPropertyName = "VideoGuideFile")]
[JsonSerializable(typeof(List<VideoGuidesSlice.VideoGuideItem>), TypeInfoPropertyName = "VideoGuideAnswer")]
[JsonSerializable(typeof(EventCalendarList))]
[JsonSerializable(typeof(EventCalendar))]
[JsonSerializable(typeof(IReadOnlyList<FeedVideo>), TypeInfoPropertyName = "VideoList")]
internal sealed partial class ContentJson : JsonSerializerContext
{
    /// <summary>
    /// For the answers: the host's own options (web defaults and the relaxed encoder ASP.NET Core's JSON options use, so '+' and the Arabic surah names stay as written, not \uXXXX).
    /// </summary>
    public static ContentJson Answers { get; } = new(new JsonSerializerOptions(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}

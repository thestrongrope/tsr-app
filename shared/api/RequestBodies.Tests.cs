using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;

namespace Tsr.Shared.Api.Tests;

/// <summary>The typed body of a write: read with a source-generated serializer, within the size limit, refused by name.</summary>
public sealed partial class RequestBodiesTests
{
    internal sealed record Sent(string? Name, int Count);

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(Sent))]
    internal sealed partial class SentJson : JsonSerializerContext;

    private static Task<(Sent? Body, IResult? Refusal)> ReadAsync(string body)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        return RequestBodies.ReadAsync(context.Request, SentJson.Default.Sent, CancellationToken.None);
    }

    private static int? Status(IResult? refusal) => (refusal as IStatusCodeHttpResult)?.StatusCode;

    [Test]
    public async Task An_object_is_read_into_its_type()
    {
        var (body, refusal) = await ReadAsync("""{"name":"a","count":2}""");

        Assert.That(refusal, Is.Null);
        Assert.That(body, Is.EqualTo(new Sent("a", 2)));
    }

    [TestCase("")]
    [TestCase("null")]
    [TestCase("[1]")]
    [TestCase("{\"count\":\"many\"}")]
    [TestCase("{\"name\":\"\\ud800\"}")]
    public async Task Anything_that_is_not_the_object_is_422(string text)
    {
        var (body, refusal) = await ReadAsync(text);

        Assert.That(body, Is.Null);
        Assert.That(Status(refusal), Is.EqualTo(422));
    }

    [Test]
    public async Task A_body_over_a_megabyte_is_413()
    {
        var (_, refusal) = await ReadAsync(new string(' ', RequestBodies.MaxBytes + 1));

        Assert.That(Status(refusal), Is.EqualTo(413));
    }
}

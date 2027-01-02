using System.Globalization;
using System.Text.Json.Serialization;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Domain;

/// <summary>The JSON bodies of the connector's routes (shapes: spec/api.yaml).</summary>
internal static class ConnectorAnswers
{
    internal sealed record ProtectedResource(
        [property: JsonPropertyName("resource")] string Resource,
        [property: JsonPropertyName("authorization_servers")] string[] AuthorizationServers,
        [property: JsonPropertyName("scopes_supported")] string[] ScopesSupported,
        [property: JsonPropertyName("bearer_methods_supported")] string[] BearerMethodsSupported);

    internal sealed record AuthorizationServer(
        [property: JsonPropertyName("issuer")] string Issuer,
        [property: JsonPropertyName("authorization_endpoint")] string AuthorizationEndpoint,
        [property: JsonPropertyName("token_endpoint")] string TokenEndpoint,
        [property: JsonPropertyName("registration_endpoint")] string RegistrationEndpoint,
        [property: JsonPropertyName("response_types_supported")] string[] ResponseTypesSupported,
        [property: JsonPropertyName("grant_types_supported")] string[] GrantTypesSupported,
        [property: JsonPropertyName("code_challenge_methods_supported")] string[] CodeChallengeMethodsSupported,
        [property: JsonPropertyName("token_endpoint_auth_methods_supported")] string[] TokenEndpointAuthMethodsSupported,
        [property: JsonPropertyName("client_id_metadata_document_supported")] bool ClientIdMetadataDocumentSupported,
        [property: JsonPropertyName("authorization_response_iss_parameter_supported")] bool AuthorizationResponseIssParameterSupported,
        [property: JsonPropertyName("scopes_supported")] string[] ScopesSupported);

    internal sealed record Registered(
        [property: JsonPropertyName("client_id")] string ClientId,
        [property: JsonPropertyName("redirect_uris")] string[] RedirectUris,
        [property: JsonPropertyName("token_endpoint_auth_method")] string TokenEndpointAuthMethod,
        [property: JsonPropertyName("grant_types")] string[] GrantTypes,
        [property: JsonPropertyName("response_types")] string[] ResponseTypes);

    internal sealed record Keys(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("token_type")] string TokenType,
        [property: JsonPropertyName("expires_in")] int ExpiresIn,
        [property: JsonPropertyName("refresh_token")] string RefreshToken,
        [property: JsonPropertyName("scope")] string Scope);

    internal sealed record Refused([property: JsonPropertyName("error")] string Error);

    /// <summary><paramref name="Changes"/>: allowing the app lets it make changes, so the page says what; <paramref name="Feedback"/>: the page offers to let it read members' feedback and answer it; <paramref name="Mcqs"/>: to let it save draft translations of MCQs; <paramref name="Reports"/>: the person may open reports, so the page says what the app reads of them.</summary>
    internal sealed record RequestingApp(string App, bool Changes, bool Feedback, bool Mcqs, bool Reports);

    internal sealed record ReturnTo(string Redirect);

    internal sealed record Connection(int Id, string App, string ConnectedAt, string? LastUsedAt);

    internal sealed record Mine(bool CanConnect, string Address, Connection[] Apps);

    internal sealed record PersonConnection(int Id, string App, string ConnectedAt, string? LastUsedAt, string Person);

    internal sealed record Everyone(PersonConnection[] Apps);

    public static Connection Of(ConnectionRow row) => new(row.Id, ConnectedAppTitles.Of(row.App), Instant(row.CreatedAt), Used(row));

    public static PersonConnection OfPerson(ConnectionRow row) => new(row.Id, ConnectedAppTitles.Of(row.App), Instant(row.CreatedAt), Used(row), row.Person ?? string.Empty);

    private static string? Used(ConnectionRow row) => row.LastUsedAt is { } used ? Instant(used) : null;

    private static string Instant(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}

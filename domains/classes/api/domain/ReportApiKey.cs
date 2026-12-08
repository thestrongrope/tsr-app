using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The key the WhatsApp notifier sends as <c>X-API-Key</c> to read the missing-conduction report (PHP: <c>report_api_key</c> in the settings): the optional setting <c>TSR_REPORT_API_KEY</c>.
/// Absent or empty, the API still starts and the report answers 500; when present it must be at least 32 characters. The key is compared in constant time and never logged.
/// </summary>
internal sealed class ReportApiKey
{
    public const string SettingName = "TSR_REPORT_API_KEY";
    public const int MinLength = 32;

    /// <summary>What the check of a request's key decided.</summary>
    internal enum Outcome
    {
        NotConfigured,
        Refused,
        Accepted,
    }

    public string? Value { get; set; }

    /// <summary>Absent (null or empty) is valid; anything else must be at least <see cref="MinLength"/> characters.</summary>
    public static bool IsValid(string? configured) => string.IsNullOrEmpty(configured) || configured.Length >= MinLength;

    /// <summary>PHP <c>checkApiKey</c>: no configured key is "not configured" whatever the header says; then a missing or different header is refused; the same key is accepted (<c>hash_equals</c>).</summary>
    public static Outcome Check(string? configured, string? header)
    {
        if (string.IsNullOrEmpty(configured))
        {
            return Outcome.NotConfigured;
        }

        if (string.IsNullOrEmpty(header))
        {
            return Outcome.Refused;
        }

        var same = CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(configured), Encoding.UTF8.GetBytes(header));
        return same ? Outcome.Accepted : Outcome.Refused;
    }

    public static IServiceCollection AddReportApiKey(IServiceCollection services)
    {
        services.AddOptions<ReportApiKey>()
            .Configure<IConfiguration>((settings, configuration) => settings.Value = configuration[SettingName])
            .Validate(settings => IsValid(settings.Value), SettingName + " is shorter than " + MinLength + " characters. Leave it out to run without the report.")
            .ValidateOnStart();
        return services;
    }
}

using Microsoft.Extensions.Configuration;

namespace Tsr.Shared.Api;

/// <summary>
/// The address every link handed out to share starts with (a class join link, a quiz link, a parent invite, a claim link, a guide link): the web app's public address where the deployment names
/// it (<c>TSR_APP_WEB_BASE</c>; owner's decision, 11 Dec 2026), else the public base PHP built its links on (<c>TSR_PUBLIC_WEB_BASE</c>). No final slash; empty with neither setting, and each
/// caller says what that means for its link. The one reading of the two settings.
/// </summary>
public static class ShareLinks
{
    public static string Base(IConfiguration configuration)
    {
        var webApp = (configuration["TSR_APP_WEB_BASE"] ?? string.Empty).TrimEnd('/');
        if (webApp.Length > 0)
        {
            return webApp;
        }

        return (configuration["TSR_PUBLIC_WEB_BASE"] ?? string.Empty).TrimEnd('/');
    }
}

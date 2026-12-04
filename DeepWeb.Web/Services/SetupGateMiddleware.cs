namespace DeepWeb.Web.Services;

/// <summary>
/// Dopóki serwis nie przeszedł kreatora konfiguracji, kieruje wszystkie żądania na /setup.
/// Sam kreator wymaga zalogowania administratora, więc obcy nie skonfiguruje świeżej instalacji.
/// </summary>
public sealed class SetupGateMiddleware(RequestDelegate next)
{
    private static readonly PathString[] AllowedPrefixes =
    [
        "/setup",
        "/admin/login",
        "/admin/logout",
        "/Error"
    ];

    public async Task InvokeAsync(HttpContext context, ISiteSettingsProvider settingsProvider)
    {
        if (!AllowedPrefixes.Any(prefix => context.Request.Path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            var settings = await settingsProvider.GetAsync(context.RequestAborted);
            if (!settings.IsSetupCompleted)
            {
                context.Response.Redirect("/setup");
                return;
            }
        }

        await next(context);
    }
}

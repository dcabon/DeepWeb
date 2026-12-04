namespace DeepWeb.Web.Services;

/// <summary>
/// Katalog na dane konkretnej strony: wgrane pliki (uploads/) i zainstalowane motywy (themes/).
/// Domyślnie wwwroot; <c>Storage:Path</c> pozwala trzymać je poza kodem (wolumen Dockera, testy).
/// Pliki są serwowane pod /uploads/... i /themes/... niezależnie od położenia.
/// </summary>
public sealed class SiteStoragePaths
{
    public SiteStoragePaths(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var configured = configuration["Storage:Path"];
        Root = string.IsNullOrWhiteSpace(configured)
            ? environment.WebRootPath
            : Path.GetFullPath(configured, environment.ContentRootPath);
        IsSeparateFromWebRoot = !string.Equals(Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(environment.WebRootPath).TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal);
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }
    public bool IsSeparateFromWebRoot { get; }
}

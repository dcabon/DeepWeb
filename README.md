# DeepWeb

DeepWeb is an ASP.NET Core (Razor Pages, .NET 10, SQLite) framework for article-based sites:
articles with sections, categories, tags, quizzes, search, RSS, sitemap, an admin panel with an audit log,
**colour themes** and **API blocks**. Each deployment is configured on first run (name, logo, theme, SEO),
so the same code can power several different sites.

## Projects

| Project | Contents |
|---|---|
| `DeepWeb.Core` | Entities (`Article`, `SiteSettings`, `Theme`, `ApiBlock`, ...) |
| `DeepWeb.Infrastructure` | `AppDbContext`, EF Core migrations, minimal seeding |
| `DeepWeb.Web` | Razor Pages, admin panel, modules (`Modules/ApiBlocks`, `Modules/Themes`) |
| `DeepWeb.Tests` | Integration tests (xUnit + `WebApplicationFactory`) |

## Getting started

```bash
dotnet run --project DeepWeb.Web
```

1. In development the admin login is `admin` / `TwojeHaslo123!` (`appsettings.Development.json`).
   In production set `Admin__Username` and `Admin__Password` (min. 12 characters): the app refuses to start
   without them or with the sample password.
2. Open the site. Until setup is finished **every page redirects to `/setup`**, which requires the admin login.
3. The wizard has four steps, each saved immediately:
   1. **Name** – site name, home page heading and tagline,
   2. **Appearance** – logo, favicon and colour theme,
   3. **SEO** – default meta description and keywords (with a search-result preview),
   4. **Summary** – *Finish* unlocks the site.

The wizard can be re-run any time from **Admin → Site settings → Run wizard**.
The database (`deepweb.db`), uploads (`uploads/`) and installed themes (`themes/`) are per-site data
and are not in git. Uploads and themes go to `wwwroot` by default; set `Storage:Path` (e.g. a Docker volume)
to keep them outside the code — they are still served under `/uploads/…` and `/themes/…`.

After the wizard finishes, the site gets one **Example article** and one **Example quiz** that show every
feature (sections with a table of contents, tags, images, formatting, quiz questions with images).
Edit or delete them in the admin panel.

## Deploying to Linux (Nginx / Apache)

See [`deploy/README.md`](deploy/README.md). In short: `deploy/publish.sh x64` builds a self-contained package,
`sudo ./install.sh` on the server installs it as a systemd service listening on `127.0.0.1:5000`, and the
included Nginx or Apache config (plus `certbot`) puts HTTPS in front of it. All site data (database, uploads,
themes, login keys) lives in `/var/lib/deepweb`, so it survives restarts and code updates; `deepweb-backup`
makes consistent backups.

## Themes

A theme is a set of CSS variables for light and dark mode, plus an optional extra stylesheet and assets.
Manage them in **Admin → Themes**:

- **Creator** – colour pickers for every variable in both modes with a live preview,
  plus free-form extra variables (e.g. fonts).
- **Install from .zip** – uploading a package with an existing `key` updates that theme.
- **Export .zip** – any theme (including ones made in the creator) can be exported as a package,
  ready to install on another site or to sell in a theme shop.
- Built-in themes (`classic`, `ocean`, `forest`) can't be edited or deleted — duplicate them instead.

### Package format (`deepweb-theme`, version 1)

```
theme.json            required
theme.css             optional, loaded after site.css
preview.png|jpg|webp  optional, shown in the theme list
assets/…              optional: png, jpg, webp, gif, avif, woff, woff2, ttf, otf, css
```

```json
{
  "format": "deepweb-theme",
  "formatVersion": 1,
  "key": "midnight",
  "name": "Midnight",
  "version": "1.0.0",
  "author": "Studio",
  "description": "Navy backgrounds, gold accent.",
  "variables": {
    "light": { "--accent": "#b7791f", "--font-display": "Georgia, serif" },
    "dark":  { "--accent": "#ecc94b", "--bg-primary": "#0b1020" }
  }
}
```

Rules enforced on install: max 10 MB zipped / 30 MB unzipped / 300 files; `key` is `a-z`, `0-9`, `-`
(2–60 chars); variable names match `--[a-z0-9-]+`; values may not contain `; { } < > \` or line breaks;
no paths outside the package, no `.svg`, `.js` or `.html` (everything is served from the site's own domain).
Zipping the folder itself (`midnight/theme.json`) works too; `__MACOSX` and `.DS_Store` are ignored.

Editable variables: `--accent`, `--accent-hover`, `--bg-primary`, `--bg-secondary`, `--text-primary`,
`--text-secondary`, `--text-muted`, `--text-light`, `--border-color`, `--border-dark`
(plus any other `--*` variable, e.g. `--font-body`, `--font-display`).

A sample package lives in `samples/themes/midnight` — build it with
`cd samples/themes/midnight && zip -r ../midnight-1.0.0.zip .`

## API blocks

Blocks show data from external APIs in fixed places: home sidebar, above the home articles,
and under an article. The server fetches the data (API keys never reach the browser), caches it
for `CacheSeconds`, and the browser can refresh a block every `RefreshSeconds` via `GET /blocks/{id}`.
Broken blocks are hidden from visitors; a logged-in admin sees the reason and an edit link.

Manage them in **Admin → API blocks**; **Test (without saving)** shows the rendered block and the raw JSON.

### Built-in type: JSON + HTML template

The template is HTML written by the admin; every value taken from the API is HTML-encoded.

| Syntax | Meaning |
|---|---|
| `{{ a.b.c }}`, `{{ list.0.name }}` | value at a path |
| `{{ x \| number:2 }}` | filters: `number[:N]`, `round`, `date[:format]` (ISO or Unix s/ms), `upper`, `lower`, `count`, `default:text` |
| `{{#each list}}…{{/each}}` | loop; inside: `{{ this }}`, `{{ this.field }}`, `{{ @index }}`, `{{ @number }}`, `{{ @root.field }}` |
| `{{#if x}}…{{else}}…{{/if}}` | condition (empty, `0`, `false`, `null`, `[]` are false) |

Example (live ISS position) — endpoint `https://api.wheretheiss.at/v1/satellites/25544`:

```html
<p>Over: <strong>{{ latitude | number:2 }}°, {{ longitude | number:2 }}°</strong></p>
<p>{{ altitude | round }} km · {{ velocity | round }} km/h</p>
<small>{{ timestamp | date:HH:mm:ss }}</small>
```

Security: only `http(s)`, a 10 s timeout, a 1 MB response limit and **no requests to private/local
addresses** (loopback, 10/8, 172.16/12, 192.168/16, 169.254/16 incl. cloud metadata, IPv6 ULA/link-local),
checked when the connection is made, so redirects and DNS rebinding can't get around it. For intranet APIs set
`ApiBlocks:AllowPrivateNetworks` to `true`. The auth header value is never sent back to the form and is
masked (`***`) in the audit log.

### Custom block type (in C#)

```csharp
public sealed class ExchangeRatesHandler : IApiBlockHandler
{
    public string Key => "nbp-rates";
    public string DisplayName => "NBP exchange rates";
    public string Description => "EUR/USD/CHF from the NBP API.";
    public bool UsesTemplate => false;

    public async Task<ApiBlockRenderResult> RenderAsync(ApiBlockContext context, CancellationToken ct)
    {
        // Fetcher = safe HTTP client (limits, SSRF protection, auth header from the block).
        var json = await context.Fetcher.GetJsonAsync(context.Block, ct);
        var rates = json![0]!["rates"]!.AsArray()
            .Where(r => r!["code"]!.GetValue<string>() is "EUR" or "USD" or "CHF");
        var html = string.Concat(rates.Select(r =>
            $"<li>{HtmlEncoder.Default.Encode(r!["code"]!.GetValue<string>())}: {r["mid"]}</li>"));
        return ApiBlockRenderResult.Ok($"<ul>{html}</ul>", json);
    }
}

// Program.cs
builder.Services.AddApiBlockHandler<ExchangeRatesHandler>();
```

The new type then appears in the block form's type list. Handlers are scoped,
so they can inject `AppDbContext`, `IMemoryCache`, configuration, etc.

## Tests

```bash
dotnet test
```

Tests run the app in Production mode against a temporary SQLite database.
`DeepWebFactory` marks setup as completed; `FreshInstallFactory` starts from a fresh install.

## Migrations

```bash
dotnet ef migrations add <Name> -p DeepWeb.Infrastructure -s DeepWeb.Web
```

Migrations are applied automatically on startup.

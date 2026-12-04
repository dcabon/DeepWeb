using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using DeepWeb.Web.Modules.ApiBlocks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Web.Pages.Admin.Blocks;

public class EditModel(AppDbContext context, ApiBlockService service) : PageModel
{
    /// <summary>Wartość w polu sekretu oznaczająca "bez zmian" — zapisanego klucza nie odsyłamy do przeglądarki.</summary>
    public const string SecretPlaceholder = "••••••••";

    [BindProperty] public BlockInput Input { get; set; } = new();

    public int? BlockId { get; private set; }
    public bool HasStoredSecret { get; private set; }
    public IReadOnlyList<IApiBlockHandler> Handlers => service.Handlers;

    public ApiBlockRenderResult? Preview { get; private set; }
    public string? PreviewJson { get; private set; }

    [TempData] public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id == null)
        {
            Input = new BlockInput { HandlerKey = Handlers.FirstOrDefault()?.Key ?? "json-template" };
            return Page();
        }

        var block = await context.ApiBlocks.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id);
        if (block == null)
        {
            return NotFound();
        }

        BlockId = block.Id;
        HasStoredSecret = !string.IsNullOrEmpty(block.AuthHeaderValue);
        Input = BlockInput.From(block);
        return Page();
    }

    /// <summary>Podgląd bez zapisu: pobiera API z bieżącymi ustawieniami formularza.</summary>
    public async Task<IActionResult> OnPostPreviewAsync(int? id)
    {
        var stored = id == null ? null : await context.ApiBlocks.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id);
        BlockId = stored?.Id;
        HasStoredSecret = !string.IsNullOrEmpty(stored?.AuthHeaderValue);
        ValidateInput();

        var block = new ApiBlock { Id = stored?.Id ?? 0 };
        Input.ApplyTo(block, stored?.AuthHeaderValue);
        Preview = await service.RenderAsync(block, HttpContext.RequestAborted);
        PreviewJson = Preview.Data == null
            ? null
            : Truncate(Preview.Data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), 20_000);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        ApiBlock? block = null;
        if (id != null)
        {
            block = await context.ApiBlocks.FirstOrDefaultAsync(b => b.Id == id);
            if (block == null)
            {
                return NotFound();
            }

            BlockId = block.Id;
            HasStoredSecret = !string.IsNullOrEmpty(block.AuthHeaderValue);
        }

        ValidateInput();
        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (block == null)
        {
            block = new ApiBlock();
            context.ApiBlocks.Add(block);
        }
        else
        {
            block.UpdatedAt = DateTime.UtcNow;
        }

        Input.ApplyTo(block, block.AuthHeaderValue);
        await context.SaveChangesAsync();
        StatusMessage = $"Zapisano blok „{block.Name}”.";
        return Redirect($"/admin/blocks/edit/{block.Id}");
    }

    private void ValidateInput()
    {
        var handler = service.FindHandler(Input.HandlerKey);
        if (handler == null)
        {
            ModelState.AddModelError("Input.HandlerKey", "Wybierz typ bloku.");
            return;
        }

        if (handler.RequiresEndpoint && ApiBlockFetcher.ValidateEndpoint(Input.EndpointUrl) == null)
        {
            ModelState.AddModelError("Input.EndpointUrl", "Podaj pełny adres API zaczynający się od https:// lub http://.");
        }

        if (handler.UsesTemplate && string.IsNullOrWhiteSpace(Input.Template))
        {
            ModelState.AddModelError("Input.Template", "Ten typ bloku wymaga szablonu.");
        }

        if (!string.IsNullOrWhiteSpace(Input.AuthHeaderName) &&
            !System.Text.RegularExpressions.Regex.IsMatch(Input.AuthHeaderName.Trim(), "^[A-Za-z0-9-]{1,100}$"))
        {
            ModelState.AddModelError("Input.AuthHeaderName", "Nazwa nagłówka: litery, cyfry i myślnik (np. X-Api-Key).");
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "\n…";

    public class BlockInput
    {
        [Required(ErrorMessage = "Podaj nazwę bloku.")]
        [StringLength(100)]
        public string Name { get; set; } = string.Empty;

        [StringLength(120)]
        public string? Title { get; set; }

        [Required]
        public string HandlerKey { get; set; } = "json-template";

        [StringLength(500)]
        public string? EndpointUrl { get; set; }

        [StringLength(100)]
        public string? AuthHeaderName { get; set; }

        [StringLength(500)]
        public string? AuthHeaderValue { get; set; }

        [StringLength(8000)]
        public string? Template { get; set; }

        public ApiBlockPlacement Placement { get; set; } = ApiBlockPlacement.HomeSidebar;

        [Range(-1000, 1000)]
        public int SortOrder { get; set; }

        [Range(0, 86400, ErrorMessage = "Cache: 0–86400 s.")]
        public int CacheSeconds { get; set; } = 300;

        [Range(0, 3600, ErrorMessage = "Odświeżanie: 0–3600 s.")]
        public int RefreshSeconds { get; set; }

        public bool IsActive { get; set; } = true;

        public static BlockInput From(ApiBlock block) => new()
        {
            Name = block.Name,
            Title = block.Title,
            HandlerKey = block.HandlerKey,
            EndpointUrl = block.EndpointUrl,
            AuthHeaderName = block.AuthHeaderName,
            AuthHeaderValue = string.IsNullOrEmpty(block.AuthHeaderValue) ? null : SecretPlaceholder,
            Template = block.Template,
            Placement = block.Placement,
            SortOrder = block.SortOrder,
            CacheSeconds = block.CacheSeconds,
            RefreshSeconds = block.RefreshSeconds,
            IsActive = block.IsActive
        };

        public void ApplyTo(ApiBlock block, string? storedSecret)
        {
            block.Name = Name.Trim();
            block.Title = string.IsNullOrWhiteSpace(Title) ? null : Title.Trim();
            block.HandlerKey = HandlerKey;
            block.EndpointUrl = string.IsNullOrWhiteSpace(EndpointUrl) ? null : EndpointUrl.Trim();
            block.AuthHeaderName = string.IsNullOrWhiteSpace(AuthHeaderName) ? null : AuthHeaderName.Trim();
            block.AuthHeaderValue = AuthHeaderValue == SecretPlaceholder
                ? storedSecret
                : string.IsNullOrEmpty(AuthHeaderValue) ? null : AuthHeaderValue;
            block.Template = Template;
            block.Placement = Placement;
            block.SortOrder = SortOrder;
            block.CacheSeconds = CacheSeconds;
            block.RefreshSeconds = RefreshSeconds;
            block.IsActive = IsActive;
        }
    }
}

using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using DeepWeb.Web.Modules.ApiBlocks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Web.Pages.Admin.Blocks;

public class IndexModel(AppDbContext context, ApiBlockService service) : PageModel
{
    public List<ApiBlock> Blocks { get; private set; } = [];

    [TempData] public string? StatusMessage { get; set; }

    public string HandlerName(string key) => service.FindHandler(key)?.DisplayName ?? $"{key} (brak handlera)";

    public async Task OnGetAsync()
    {
        Blocks = await context.ApiBlocks.AsNoTracking()
            .OrderBy(b => b.Placement).ThenBy(b => b.SortOrder).ThenBy(b => b.Id)
            .ToListAsync();
    }

    public async Task<IActionResult> OnPostToggleAsync(int id)
    {
        var block = await context.ApiBlocks.FirstOrDefaultAsync(b => b.Id == id);
        if (block == null)
        {
            return NotFound();
        }

        block.IsActive = !block.IsActive;
        block.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        StatusMessage = block.IsActive ? $"Włączono blok „{block.Name}”." : $"Wyłączono blok „{block.Name}”.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var block = await context.ApiBlocks.FirstOrDefaultAsync(b => b.Id == id);
        if (block == null)
        {
            return NotFound();
        }

        context.ApiBlocks.Remove(block);
        await context.SaveChangesAsync();
        StatusMessage = $"Usunięto blok „{block.Name}”.";
        return RedirectToPage();
    }
}

namespace DeepWeb.Web.Modules.ApiBlocks;

/// <summary>Wbudowany handler: pobiera JSON i wypełnia nim szablon <see cref="MiniTemplate"/>.</summary>
public sealed class JsonTemplateHandler : IApiBlockHandler
{
    public string Key => "json-template";
    public string DisplayName => "JSON + szablon HTML";
    public string Description => "Pobiera JSON z adresu API i wstawia pola do szablonu, np. {{ data.temperature | number:1 }}.";

    public async Task<ApiBlockRenderResult> RenderAsync(ApiBlockContext context, CancellationToken cancellationToken)
    {
        var data = await context.Fetcher.GetJsonAsync(context.Block, cancellationToken);
        if (string.IsNullOrWhiteSpace(context.Block.Template))
        {
            return ApiBlockRenderResult.Fail("Blok nie ma szablonu.", data);
        }

        try
        {
            return ApiBlockRenderResult.Ok(MiniTemplate.Render(context.Block.Template, data), data);
        }
        catch (TemplateException ex)
        {
            return ApiBlockRenderResult.Fail($"Błąd szablonu: {ex.Message}", data);
        }
    }
}

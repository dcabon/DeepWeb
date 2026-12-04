using DeepWeb.Core.Entities;
using Microsoft.AspNetCore.Mvc;

namespace DeepWeb.Web.Modules.ApiBlocks;

public static class ApiBlocksModule
{
    /// <summary>Rejestruje moduł z wbudowanym handlerem JSON + szablon.</summary>
    public static IServiceCollection AddApiBlocks(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMemoryCache();
        services.AddHttpClient(ApiBlockFetcher.ClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(10);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("DeepWeb-ApiBlocks/1.0");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            })
            .ConfigurePrimaryHttpMessageHandler(() =>
                ApiBlockFetcher.CreatePrimaryHandler(configuration.GetValue<bool>("ApiBlocks:AllowPrivateNetworks")));

        services.AddScoped<IApiBlockFetcher, ApiBlockFetcher>();
        services.AddScoped<ApiBlockService>();
        services.AddApiBlockHandler<JsonTemplateHandler>();
        return services;
    }

    /// <summary>Dodaje własny typ bloku. Handler jest scoped, więc może wstrzykiwać np. AppDbContext.</summary>
    public static IServiceCollection AddApiBlockHandler<THandler>(this IServiceCollection services)
        where THandler : class, IApiBlockHandler
    {
        services.AddScoped<IApiBlockHandler, THandler>();
        return services;
    }

    /// <summary>GET /blocks/{id} — świeży HTML bloku dla odświeżania w przeglądarce.</summary>
    public static IEndpointRouteBuilder MapApiBlocks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/blocks/{id:int}", async (int id, ApiBlockService service, CancellationToken ct) =>
        {
            var rendered = await service.RenderActiveByIdAsync(id, ct);
            if (rendered == null)
            {
                return Results.NotFound();
            }

            return rendered.Result.Success
                ? Results.Content(rendered.Result.Html, "text/html; charset=utf-8")
                : Results.StatusCode(StatusCodes.Status502BadGateway);
        });

        return endpoints;
    }

    public static string DisplayName(this ApiBlockPlacement placement) => placement switch
    {
        ApiBlockPlacement.HomeSidebar => "Strona główna — panel boczny",
        ApiBlockPlacement.HomeTop => "Strona główna — nad artykułami",
        ApiBlockPlacement.ArticleBottom => "Artykuł — pod treścią",
        _ => placement.ToString()
    };
}

public sealed class ApiBlocksViewComponent(ApiBlockService service) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(ApiBlockPlacement placement)
    {
        var blocks = await service.RenderPlacementAsync(placement, HttpContext.RequestAborted);
        return View(blocks);
    }
}

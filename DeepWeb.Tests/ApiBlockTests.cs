using System.Net;
using System.Text.Json.Nodes;
using DeepWeb.Core.Entities;
using DeepWeb.Web.Modules.ApiBlocks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DeepWeb.Tests;

/// <summary>Handler testowy — pokazuje też, jak programista dodaje własny typ bloku.</summary>
public sealed class FakeWeatherHandler : IApiBlockHandler
{
    public string Key => "fake-weather";
    public string DisplayName => "Testowa pogoda";
    public string Description => "Dane na sztywno, bez sieci.";
    public bool RequiresEndpoint => false;

    public Task<ApiBlockRenderResult> RenderAsync(ApiBlockContext context, CancellationToken cancellationToken)
    {
        var data = JsonNode.Parse("""{"city":"Kraków <PL>","temp":3.456}""");
        return Task.FromResult(ApiBlockRenderResult.Ok(MiniTemplate.Render(context.Block.Template ?? "", data), data));
    }
}

public sealed class ApiBlocksFactory : DeepWebFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddApiBlockHandler<FakeWeatherHandler>());
    }
}

public class ApiBlockTests : IClassFixture<ApiBlocksFactory>
{
    private readonly ApiBlocksFactory _factory;

    public ApiBlockTests(ApiBlocksFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Custom_handler_renders_its_block_on_the_home_page_and_refresh_endpoint()
    {
        var id = await AddBlockAsync(new ApiBlock
        {
            Name = "Pogoda", Title = "Pogoda teraz", HandlerKey = "fake-weather",
            Template = "<p class=\"w\">{{ city }}: {{ temp | number:1 }}°C</p>", RefreshSeconds = 60
        });

        var client = _factory.CreateHttpsClient();
        var html = await client.GetStringAsync("/");
        Assert.Contains("Pogoda teraz", html);
        Assert.Contains("<p class=\"w\">Kraków &lt;PL&gt;: 3,5°C</p>", html);
        Assert.Contains($"data-api-block=\"{id}\"", html);

        var fragment = await client.GetStringAsync($"/blocks/{id}");
        Assert.Equal("<p class=\"w\">Kraków &lt;PL&gt;: 3,5°C</p>", fragment);
    }

    [Fact]
    public async Task Broken_or_inactive_blocks_are_hidden_from_visitors_but_explained_to_admins()
    {
        var broken = await AddBlockAsync(new ApiBlock
        {
            Name = "Zepsuty-xyz", HandlerKey = "fake-weather", Template = "{{#each city}}"
        });
        var inactive = await AddBlockAsync(new ApiBlock
        {
            Name = "Ukryty", HandlerKey = "fake-weather", Template = "<i>nieaktywny-blok-xyz</i>", IsActive = false
        });

        var anonymousHtml = await _factory.CreateHttpsClient().GetStringAsync("/");
        Assert.DoesNotContain("Zepsuty-xyz", anonymousHtml);
        Assert.DoesNotContain("nieaktywny-blok-xyz", anonymousHtml);
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.CreateHttpsClient().GetAsync($"/blocks/{inactive}")).StatusCode);

        var admin = await _factory.CreateAdminClientAsync();
        var adminHtml = await admin.GetStringAsync("/");
        Assert.Contains("Blok „Zepsuty-xyz” nie działa", adminHtml);
        Assert.Contains($"/admin/blocks/edit/{broken}", adminHtml);
    }

    [Theory]
    [InlineData("http://127.0.0.1:9/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://localhost:9/")]
    public async Task Json_blocks_cannot_reach_private_network_addresses(string url)
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ApiBlockService>();

        var result = await service.RenderAsync(new ApiBlock
        {
            Name = "SSRF", HandlerKey = "json-template", EndpointUrl = url, Template = "{{ x }}"
        });

        Assert.False(result.Success);
        Assert.Contains("sieć prywatną", result.Error);
    }

    [Fact]
    public async Task Api_key_is_masked_in_the_audit_log_and_never_sent_back_to_the_form()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/admin/blocks/edit");

        var create = await admin.PostAsync("/admin/blocks/edit", SecurityTests.Form(token,
            ("Input.Name", "Z kluczem"), ("Input.HandlerKey", "fake-weather"), ("Input.Template", "<p>x</p>"),
            ("Input.Placement", "HomeSidebar"), ("Input.CacheSeconds", "60"), ("Input.RefreshSeconds", "0"),
            ("Input.SortOrder", "0"), ("Input.IsActive", "true"),
            ("Input.AuthHeaderName", "X-Api-Key"), ("Input.AuthHeaderValue", "super-tajny-klucz")));
        Assert.Equal(HttpStatusCode.Redirect, create.StatusCode);

        var block = await _factory.WithDbAsync(db => db.ApiBlocks.SingleAsync(b => b.Name == "Z kluczem"));
        Assert.Equal("super-tajny-klucz", block.AuthHeaderValue);

        var form = await admin.GetStringAsync($"/admin/blocks/edit/{block.Id}");
        Assert.DoesNotContain("super-tajny-klucz", form);

        var audit = await _factory.WithDbAsync(db => db.AdminAuditChanges
            .Where(c => c.Event.EntityType == nameof(ApiBlock) && c.Event.EntityId == block.Id.ToString())
            .ToListAsync());
        Assert.Contains(audit, c => c is { PropertyName: "AuthHeaderValue", NewValue: "***" });
        Assert.DoesNotContain(audit, c => c.NewValue == "super-tajny-klucz" || c.OldValue == "super-tajny-klucz");
    }

    [Theory]
    [InlineData("10.0.0.1", true)]
    [InlineData("172.20.1.1", true)]
    [InlineData("192.168.1.1", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("fd00::1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2606:4700:4700::1111", false)]
    public void Private_address_detection(string address, bool isPrivate)
    {
        Assert.Equal(isPrivate, ApiBlockFetcher.IsPrivateAddress(IPAddress.Parse(address)));
    }

    private Task<int> AddBlockAsync(ApiBlock block) => _factory.WithDbAsync(async db =>
    {
        db.ApiBlocks.Add(block);
        await db.SaveChangesAsync();
        return block.Id;
    });
}

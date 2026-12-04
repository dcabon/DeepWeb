using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DeepWeb.Web.Modules.ApiBlocks;

namespace DeepWeb.Tests;

public class MiniTemplateTests
{
    private static readonly JsonNode Data = JsonNode.Parse("""
        {
          "name": "<script>alert(1)</script>",
          "price": 1234.5678,
          "timestamp": 1767225600,
          "empty": "",
          "people": [ { "name": "Ada", "craft": "ISS" }, { "name": "Jan", "craft": "Tiangong" } ],
          "nested": { "deep": { "value": 42 } }
        }
        """)!;

    [Fact]
    public void Values_from_the_api_are_html_encoded_but_the_template_is_not()
    {
        var html = MiniTemplate.Render("<b>{{ name }}</b>", Data);
        Assert.Equal("<b>&lt;script&gt;alert(1)&lt;/script&gt;</b>", html);
    }

    [Fact]
    public void Paths_loops_conditions_and_filters_work()
    {
        var template = """
            {{ nested.deep.value }}|{{ people.1.name }}|{{ price | number:2 }}|{{ price | round }}|{{ people | count }}
            {{#each people}}[{{ @number }}.{{ this.name | upper }}@{{ craft }}/{{ @root.nested.deep.value }}]{{/each}}
            {{#if empty}}yes{{else}}no{{/if}}{{#if people}}+{{/if}}{{ missing | default:brak }}
            {{ timestamp | date:yyyy-MM-dd }}
            """;

        var lines = MiniTemplate.Render(template, Data).Split('\n');

        Assert.Equal("42|Jan|1 234,57|1 235|2", Regex.Replace(lines[0], "&#x(A0|202F);", " "));
        Assert.Equal("[1.ADA@ISS/42][2.JAN@Tiangong/42]", lines[1]);
        Assert.Equal("no+brak", lines[2]);
        Assert.Matches(@"^(2025-12-31|2026-01-01)$", lines[3]);
    }

    [Theory]
    [InlineData("{{#each people}}x", "Niezamknięty")]
    [InlineData("{{/if}}", "Nieoczekiwane")]
    [InlineData("{{ name | nope }}", "Nieznany filtr")]
    public void Broken_templates_report_a_readable_error(string template, string expected)
    {
        var error = Assert.Throws<TemplateException>(() => MiniTemplate.Render(template, Data));
        Assert.Contains(expected, error.Message);
    }
}

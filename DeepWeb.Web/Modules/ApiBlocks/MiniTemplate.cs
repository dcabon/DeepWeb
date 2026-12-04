using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DeepWeb.Web.Modules.ApiBlocks;

public sealed class TemplateException(string message) : Exception(message);

/// <summary>
/// Minimalny silnik szablonów dla bloków API. Szablon (HTML) pisze administrator, a każda wartość z API
/// jest kodowana HTML-em, więc odpowiedź zewnętrznego serwisu nie może wstrzyknąć znaczników.
///
/// Składnia:
///   {{ sciezka.do.pola }}                 wartość, np. {{ data.0.name }}
///   {{ pole | number:2 }}                 filtry: number[:N], round, upper, lower, date[:format], count, default:tekst
///   {{#each lista}} ... {{/each}}         pętla; wewnątrz {{this}}, {{this.pole}}, {{@index}}, {{@number}}
///   {{#if pole}} ... {{else}} ... {{/if}} warunek (puste/0/false/null = fałsz)
///   {{ @root.pole }}                      odwołanie do korzenia odpowiedzi z wnętrza pętli
/// </summary>
public static partial class MiniTemplate
{
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(UnicodeRanges.All);

    [GeneratedRegex(@"\{\{\s*(.*?)\s*\}\}", RegexOptions.Singleline)]
    private static partial Regex TagRegex();

    public static string Render(string template, JsonNode? data)
    {
        var nodes = Parse(template);
        var output = new StringBuilder();
        RenderNodes(nodes, new Scope(data, null, null), output);
        return output.ToString();
    }

    // ---------- parsowanie ----------

    private abstract record Node;
    private sealed record TextNode(string Text) : Node;
    private sealed record ValueNode(string Expression) : Node;
    private sealed record EachNode(string Path, List<Node> Body) : Node;
    private sealed record IfNode(string Path, List<Node> Then, List<Node> Else) : Node;

    private static List<Node> Parse(string template)
    {
        var root = new List<Node>();
        // Stos otwartych bloków: (rodzaj, lista do której dopisujemy, węzeł).
        var stack = new Stack<(string Kind, List<Node> Target, Node Owner)>();
        var current = root;
        var position = 0;

        foreach (Match match in TagRegex().Matches(template))
        {
            if (match.Index > position)
            {
                current.Add(new TextNode(template[position..match.Index]));
            }

            position = match.Index + match.Length;
            var tag = match.Groups[1].Value.Trim();

            if (tag.StartsWith("#each ", StringComparison.Ordinal))
            {
                var node = new EachNode(tag[6..].Trim(), []);
                current.Add(node);
                stack.Push(("each", current, node));
                current = node.Body;
            }
            else if (tag.StartsWith("#if ", StringComparison.Ordinal))
            {
                var node = new IfNode(tag[4..].Trim(), [], []);
                current.Add(node);
                stack.Push(("if", current, node));
                current = node.Then;
            }
            else if (tag == "else")
            {
                if (stack.Count == 0 || stack.Peek().Owner is not IfNode ifNode)
                {
                    throw new TemplateException("{{else}} bez otwartego {{#if}}.");
                }

                current = ifNode.Else;
            }
            else if (tag is "/each" or "/if")
            {
                var kind = tag[1..];
                if (stack.Count == 0 || stack.Peek().Kind != kind)
                {
                    throw new TemplateException($"Nieoczekiwane {{{{{tag}}}}} — brak pasującego {{{{#{kind}}}}}.");
                }

                current = stack.Pop().Target;
            }
            else if (tag.Length == 0)
            {
                throw new TemplateException("Pusty znacznik {{ }}.");
            }
            else
            {
                current.Add(new ValueNode(tag));
            }
        }

        if (stack.Count > 0)
        {
            throw new TemplateException($"Niezamknięty blok {{{{#{stack.Peek().Kind}}}}}.");
        }

        if (position < template.Length)
        {
            current.Add(new TextNode(template[position..]));
        }

        return root;
    }

    // ---------- renderowanie ----------

    private sealed record Scope(JsonNode? Data, Scope? Parent, int? Index)
    {
        public Scope Root => Parent?.Root ?? this;
    }

    private static void RenderNodes(List<Node> nodes, Scope scope, StringBuilder output)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case TextNode text:
                    output.Append(text.Text);
                    break;
                case ValueNode value:
                    output.Append(Encoder.Encode(Evaluate(value.Expression, scope)));
                    break;
                case EachNode each:
                    if (Resolve(each.Path, scope) is JsonArray array)
                    {
                        for (var i = 0; i < array.Count; i++)
                        {
                            RenderNodes(each.Body, new Scope(array[i], scope, i), output);
                        }
                    }
                    break;
                case IfNode conditional:
                    RenderNodes(IsTruthy(Resolve(conditional.Path, scope)) ? conditional.Then : conditional.Else,
                        scope, output);
                    break;
            }
        }
    }

    private static string Evaluate(string expression, Scope scope)
    {
        var parts = expression.Split('|');
        var path = parts[0].Trim();

        if (path is "@index" or "@number")
        {
            var index = FindIndex(scope);
            return index == null ? string.Empty : (path == "@index" ? index : index + 1).ToString()!;
        }

        var node = Resolve(path, scope);
        var text = ToText(node);

        foreach (var rawFilter in parts.Skip(1))
        {
            var filter = rawFilter.Trim();
            var separator = filter.IndexOf(':');
            var name = separator < 0 ? filter : filter[..separator].Trim();
            var argument = separator < 0 ? null : filter[(separator + 1)..].Trim();
            text = ApplyFilter(name, argument, node, text);
        }

        return text;
    }

    private static int? FindIndex(Scope scope)
    {
        for (var s = scope; s != null; s = s.Parent)
        {
            if (s.Index != null)
            {
                return s.Index;
            }
        }

        return null;
    }

    private static string ApplyFilter(string name, string? argument, JsonNode? node, string text)
    {
        switch (name)
        {
            case "number":
            case "round":
                if (!TryGetNumber(node, text, out var number))
                {
                    return text;
                }

                var decimals = name == "round" ? 0 : int.TryParse(argument, out var d) ? Math.Clamp(d, 0, 10) : 0;
                return number.ToString("N" + decimals, CultureInfo.GetCultureInfo("pl-PL"));
            case "upper":
                return text.ToUpperInvariant();
            case "lower":
                return text.ToLowerInvariant();
            case "count":
                return node is JsonArray array ? array.Count.ToString(CultureInfo.InvariantCulture) : "0";
            case "default":
                return string.IsNullOrEmpty(text) ? argument ?? string.Empty : text;
            case "date":
                var format = string.IsNullOrWhiteSpace(argument) ? "dd.MM.yyyy HH:mm" : argument;
                return TryGetDate(node, text, out var date)
                    ? date.ToLocalTime().ToString(format, CultureInfo.GetCultureInfo("pl-PL"))
                    : text;
            default:
                throw new TemplateException($"Nieznany filtr \"{name}\".");
        }
    }

    private static JsonNode? Resolve(string path, Scope scope)
    {
        if (path == "this")
        {
            return scope.Data;
        }

        IEnumerable<Scope> candidates;
        if (path.StartsWith("this.", StringComparison.Ordinal))
        {
            path = path[5..];
            candidates = [scope];
        }
        else if (path.StartsWith("@root.", StringComparison.Ordinal))
        {
            path = path[6..];
            candidates = [scope.Root];
        }
        else if (path == "@root")
        {
            return scope.Root.Data;
        }
        else
        {
            // Najpierw bieżący element pętli, potem kolejne poziomy wyżej.
            candidates = Ancestors(scope);
        }

        var segments = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
        foreach (var candidate in candidates)
        {
            if (TryWalk(candidate.Data, segments, out var found))
            {
                return found;
            }
        }

        return null;
    }

    private static IEnumerable<Scope> Ancestors(Scope scope)
    {
        for (var s = scope; s != null; s = s.Parent)
        {
            yield return s;
        }
    }

    private static bool TryWalk(JsonNode? node, string[] segments, out JsonNode? result)
    {
        result = node;
        foreach (var segment in segments)
        {
            switch (result)
            {
                case JsonObject obj when obj.TryGetPropertyValue(segment, out var child):
                    result = child;
                    break;
                case JsonArray array when int.TryParse(segment, out var index) && index >= 0 && index < array.Count:
                    result = array[index];
                    break;
                default:
                    result = null;
                    return false;
            }
        }

        return true;
    }

    private static string ToText(JsonNode? node)
    {
        if (node is not JsonValue value)
        {
            return node?.ToJsonString() ?? string.Empty;
        }

        var element = value.GetValue<JsonElement>();
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? string.Empty,
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
            _ => element.GetRawText()
        };
    }

    private static bool IsTruthy(JsonNode? node) => node switch
    {
        null => false,
        JsonArray array => array.Count > 0,
        JsonObject => true,
        JsonValue value => value.GetValue<JsonElement>() switch
        {
            { ValueKind: JsonValueKind.False or JsonValueKind.Null } => false,
            { ValueKind: JsonValueKind.String } e => !string.IsNullOrEmpty(e.GetString()),
            { ValueKind: JsonValueKind.Number } e => e.GetDouble() != 0,
            _ => true
        },
        _ => false
    };

    private static bool TryGetNumber(JsonNode? node, string text, out double number)
    {
        if (node is JsonValue value && value.GetValue<JsonElement>() is { ValueKind: JsonValueKind.Number } element)
        {
            number = element.GetDouble();
            return true;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }

    private static bool TryGetDate(JsonNode? node, string text, out DateTimeOffset date)
    {
        if (TryGetNumber(node, text, out var number))
        {
            // Liczby traktujemy jak znacznik czasu Unix — w sekundach albo milisekundach.
            date = number > 100_000_000_000
                ? DateTimeOffset.FromUnixTimeMilliseconds((long)number)
                : DateTimeOffset.FromUnixTimeSeconds((long)number);
            return true;
        }

        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out date);
    }
}

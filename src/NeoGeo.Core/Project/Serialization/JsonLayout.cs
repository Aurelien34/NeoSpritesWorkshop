using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace NeoGeo.Core.Project.Serialization;

/// <summary>
/// Re-indents compact JSON for Git-friendly files: 2-space indentation, LF, and any object or array whose members
/// are all primitives and whose one-line form fits in <see cref="InlineLimit"/> characters is written on one line
/// (palette colors, tiles, flags…). Primitive tokens are copied verbatim, so escaping is unchanged.
/// </summary>
internal static class JsonLayout
{
    public const int InlineLimit = 160;

    public static string Format(ReadOnlySpan<byte> compactUtf8)
    {
        using var doc = JsonDocument.Parse(compactUtf8.ToArray());
        var sb = new StringBuilder(compactUtf8.Length * 2);
        Write(sb, doc.RootElement, 0);
        sb.Append('\n');
        return sb.ToString();
    }

    private static void Write(StringBuilder sb, JsonElement e, int depth)
    {
        if (TryInline(e, out var inline))
        {
            sb.Append(inline);
            return;
        }

        var isObject = e.ValueKind == JsonValueKind.Object;
        sb.Append(isObject ? '{' : '[');
        var first = true;
        if (isObject)
        {
            foreach (var p in e.EnumerateObject())
            {
                NewItem(sb, depth + 1, ref first);
                sb.Append(JsonEncodedName(p)).Append(": ");
                Write(sb, p.Value, depth + 1);
            }
        }
        else
        {
            foreach (var item in e.EnumerateArray())
            {
                NewItem(sb, depth + 1, ref first);
                Write(sb, item, depth + 1);
            }
        }

        if (!first)
        {
            sb.Append('\n').Append(' ', depth * 2);
        }

        sb.Append(isObject ? '}' : ']');
    }

    private static void NewItem(StringBuilder sb, int depth, ref bool first)
    {
        if (!first)
        {
            sb.Append(',');
        }

        first = false;
        sb.Append('\n').Append(' ', depth * 2);
    }

    private static bool TryInline(JsonElement e, out string text)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                {
                    var parts = new List<string>();
                    foreach (var p in e.EnumerateObject())
                    {
                        if (p.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                        {
                            text = string.Empty;
                            return false;
                        }

                        parts.Add(JsonEncodedName(p) + ": " + p.Value.GetRawText());
                    }

                    text = parts.Count == 0 ? "{ }" : "{ " + string.Join(", ", parts) + " }";
                    break;
                }

            case JsonValueKind.Array:
                {
                    var parts = new List<string>();
                    foreach (var item in e.EnumerateArray())
                    {
                        if (item.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                        {
                            text = string.Empty;
                            return false;
                        }

                        parts.Add(item.GetRawText());
                    }

                    text = "[" + string.Join(", ", parts) + "]";
                    break;
                }

            default:
                text = e.GetRawText();
                return true;
        }

        return text.Length <= InlineLimit;
    }

    private static string JsonEncodedName(JsonProperty p) =>
        "\"" + JsonEncodedText.Encode(p.Name, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString() + "\"";
}

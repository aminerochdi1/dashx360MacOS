using System.Text;

namespace DashX360.Core.Library;

/// <summary>Reads Valve's text KeyValues format (.vdf, .acf).</summary>
public sealed class VdfNode
{
    public string? Value { get; private init; }
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    public VdfNode? this[string key] => Children.GetValueOrDefault(key);

    public static VdfNode Parse(string text)
    {
        var position = 0;
        return ParseObject(text, ref position, isRoot: true);
    }

    private static VdfNode ParseObject(string text, ref int position, bool isRoot)
    {
        var node = new VdfNode();
        while (true)
        {
            var key = NextToken(text, ref position, out var quoted);
            if (key is null)
                return isRoot ? node : throw new FormatException("Unexpected end of VDF data.");
            if (!quoted && key == "}")
                return !isRoot ? node : throw new FormatException("Unexpected '}' in VDF data.");

            var value = NextToken(text, ref position, out quoted)
                ?? throw new FormatException($"Missing value for VDF key '{key}'.");
            node.Children[key] = !quoted && value == "{"
                ? ParseObject(text, ref position, isRoot: false)
                : new VdfNode { Value = value };
        }
    }

    private static string? NextToken(string text, ref int position, out bool quoted)
    {
        quoted = false;
        while (position < text.Length)
        {
            if (char.IsWhiteSpace(text[position]) || text[position] == '\uFEFF')
                position++;
            else if (text[position] == '/' && position + 1 < text.Length && text[position + 1] == '/')
                while (position < text.Length && text[position] != '\n') position++;
            else
                break;
        }
        if (position >= text.Length) return null;

        if (text[position] is '{' or '}')
            return text[position++].ToString();

        var result = new StringBuilder();
        if (text[position] == '"')
        {
            quoted = true;
            position++;
            while (position < text.Length && text[position] != '"')
            {
                if (text[position] == '\\' && position + 1 < text.Length)
                {
                    position++;
                    result.Append(text[position] switch { 'n' => '\n', 't' => '\t', var c => c });
                }
                else result.Append(text[position]);
                position++;
            }
            if (position >= text.Length) throw new FormatException("Unterminated string in VDF data.");
            position++;
            return result.ToString();
        }
        while (position < text.Length && !char.IsWhiteSpace(text[position]) && text[position] is not ('{' or '}' or '"'))
            result.Append(text[position++]);
        return result.ToString();
    }
}

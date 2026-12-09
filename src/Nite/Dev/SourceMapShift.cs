using System.Text;
using System.Text.Json.Nodes;

namespace Nite.Dev;

/// <summary>
/// Inserts text into compiled code and moves the inline source map's columns to match, so
/// breakpoints and stack traces still point at the right place. Inserted text must not contain a
/// newline: lines never move, only columns after an insertion on the same line.
/// </summary>
internal static class SourceMapShift
{
    private const string InlinePrefix = "//# sourceMappingURL=data:application/json;base64,";
    private const string Base64Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

    public static string ApplyEdits(string code, IReadOnlyList<RefreshTransform.Edit> edits)
    {
        if (edits.Count == 0)
        {
            return code;
        }
        var ordered = edits.OrderBy(e => e.Offset).ThenBy(e => e.Order).ToList();
        var lineStarts = LineStarts(code);
        var shifts = new Dictionary<int, List<(int Column, int Length)>>();

        var builder = new StringBuilder(code.Length + ordered.Sum(e => e.Text.Length));
        var position = 0;
        foreach (var edit in ordered)
        {
            if (edit.Text.Contains('\n'))
            {
                throw new ArgumentException("Inserted text must stay on one line.", nameof(edits));
            }
            builder.Append(code, position, edit.Offset - position).Append(edit.Text);
            position = edit.Offset;
            var line = LineOf(lineStarts, edit.Offset);
            if (!shifts.TryGetValue(line, out var list))
            {
                shifts[line] = list = [];
            }
            list.Add((edit.Offset - lineStarts[line], edit.Text.Length));
        }
        builder.Append(code, position, code.Length - position);
        var result = builder.ToString();

        var mapAt = result.LastIndexOf(InlinePrefix, StringComparison.Ordinal);
        if (mapAt < 0)
        {
            return result;
        }
        var end = result.IndexOf('\n', mapAt) is var newline and >= 0 ? newline : result.Length;
        var encoded = result[(mapAt + InlinePrefix.Length)..end].Trim();
        string shifted;
        try
        {
            shifted = ShiftMap(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)), shifts);
        }
        catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException or InvalidOperationException)
        {
            return result; // A map we cannot read is left as it was.
        }
        return result[..(mapAt + InlinePrefix.Length)] + Convert.ToBase64String(Encoding.UTF8.GetBytes(shifted)) + result[end..];
    }

    /// <summary>Moves generated columns in a source map's <c>mappings</c> by the insertions on each line.</summary>
    internal static string ShiftMap(string json, IReadOnlyDictionary<int, List<(int Column, int Length)>> shifts)
    {
        var map = JsonNode.Parse(json)!.AsObject();
        var mappings = map["mappings"]?.GetValue<string>() ?? "";
        var lines = mappings.Split(';');
        for (var line = 0; line < lines.Length; line++)
        {
            if (lines[line].Length == 0 || !shifts.TryGetValue(line, out var inserts))
            {
                continue;
            }
            var segments = lines[line].Split(',');
            var column = 0;
            var previousShifted = 0;
            var output = new List<string>(segments.Length);
            foreach (var segment in segments)
            {
                var fields = Decode(segment);
                column += fields[0];
                // Text inserted at a column goes before the character that was there.
                var moved = column + inserts.Where(i => i.Column <= column).Sum(i => i.Length);
                fields[0] = moved - previousShifted;
                previousShifted = moved;
                output.Add(Encode(fields));
            }
            lines[line] = string.Join(',', output);
        }
        map["mappings"] = string.Join(';', lines);
        return map.ToJsonString();
    }

    private static List<int> Decode(string segment)
    {
        var values = new List<int>(5);
        var value = 0;
        var shift = 0;
        foreach (var c in segment)
        {
            var digit = Base64Digits.IndexOf(c);
            if (digit < 0)
            {
                throw new FormatException($"Bad VLQ digit '{c}'.");
            }
            value += (digit & 31) << shift;
            if ((digit & 32) != 0)
            {
                shift += 5;
                continue;
            }
            values.Add((value & 1) != 0 ? -(value >> 1) : value >> 1);
            value = 0;
            shift = 0;
        }
        return values;
    }

    private static string Encode(List<int> values)
    {
        var builder = new StringBuilder();
        foreach (var number in values)
        {
            var value = number < 0 ? (-number << 1) | 1 : number << 1;
            do
            {
                var digit = value & 31;
                value >>= 5;
                if (value > 0)
                {
                    digit |= 32;
                }
                builder.Append(Base64Digits[digit]);
            } while (value > 0);
        }
        return builder.ToString();
    }

    private static List<int> LineStarts(string code)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < code.Length; i++)
        {
            if (code[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }
        return starts;
    }

    private static int LineOf(List<int> starts, int offset)
    {
        var index = starts.BinarySearch(offset);
        return index >= 0 ? index : ~index - 1;
    }
}

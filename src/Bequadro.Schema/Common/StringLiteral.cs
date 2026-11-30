using System.Globalization;
using System.Text;

namespace Bequadro.Schema.Common;

/// <summary>
/// Double-quoted string literals for generated code. C#, TypeScript and Python read the same escapes in a double-quoted
/// literal, so one form serves every target.
/// </summary>
internal static class StringLiteral
{
    /// <summary>
    /// Quotes text, escaping backslashes, double quotes and the characters that would end the line, be invisible in the
    /// generated file or change the order it displays in: C0 and C1 controls, DEL, the line and paragraph separators,
    /// the bidirectional marks, embeddings, overrides and isolates, and the invisible format characters: the soft
    /// hyphen, the Mongolian vowel separator, the zero-width space, non-joiner and joiner, the word joiner, the invisible
    /// operators, the deprecated format characters, the byte order mark and the interlinear annotation characters.
    /// Other characters, surrogate pairs included, are kept as they are. The set is fixed rather than taken from Unicode
    /// categories, which differ between .NET and .NET Framework, so every host generates the same text.
    /// </summary>
    public static string Quote(string text)
    {
        var builder = new StringBuilder(text.Length + 2).Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                case < ' '
                or (>= '\u007F' and <= '\u009F')
                or '\u00ad'
                or '\u061c'
                or '\u180e'
                or (>= '\u200b' and <= '\u200f')
                or (>= '\u2028' and <= '\u202e')
                or (>= '\u2060' and <= '\u206f')
                or '\ufeff'
                or (>= '\ufff9' and <= '\ufffb'):
                    builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.Append('"').ToString();
    }
}

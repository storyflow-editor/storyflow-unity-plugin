using System;
using System.Text;
using System.Text.RegularExpressions;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// How the dialogue templates put story text on screen, as StoryFlow Editor's templates do: never read as markup,
    /// and on one line where a template collapses it.
    /// </summary>
    public static class StoryFlowTemplateText
    {
        private const string NoParseEnd = "</noparse>";
        private static readonly Regex WhiteSpace = new Regex("[ \t\n\r\f]+");

        /// <summary>
        /// <paramref name="text"/> with each run of spaces, tabs, line breaks and form feeds made one space and none at
        /// either end. Null gives "".
        /// </summary>
        public static string Collapse(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return WhiteSpace.Replace(text, " ").Trim(' ');
        }

        /// <summary>
        /// Rich text that shows <paramref name="text"/> as written, for a label whose rich text stays on for markup of
        /// the template's own: the text inside a noparse tag, each closing noparse tag in it split so that TextMeshPro
        /// reads neither half as a tag. Null and "" give "".
        /// </summary>
        public static string Literal(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var literal = new StringBuilder("<noparse>", text.Length + 40);
            int start = 0;
            for (int at = text.IndexOf(NoParseEnd, StringComparison.OrdinalIgnoreCase); at >= 0;
                 at = text.IndexOf(NoParseEnd, start, StringComparison.OrdinalIgnoreCase))
            {
                literal.Append(text, start, at + 5 - start).Append("</noparse><noparse>").Append(text, at + 5, NoParseEnd.Length - 5);
                start = at + NoParseEnd.Length;
            }
            return literal.Append(text, start, text.Length - start).Append(NoParseEnd).ToString();
        }
    }
}

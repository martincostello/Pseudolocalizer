namespace PseudoLocalizer.Core
{
    internal static class EscapeHelpers
    {
        internal enum TextType
        {
            None = 0,
            Format,
            HtmlSelfClosing,
            HtmlStart,
            HtmlEnd,
        }

        internal static bool MayNeedEscaping(string value)
        {
            return (value.IndexOf('{') >= 0 && value.IndexOf('}') >= 0) ||
                   (value.IndexOf('<') >= 0 && value.IndexOf('>') >= 0);
        }

        internal static bool ShouldTransform(string value, char ch, ref int i)
            => ShouldTransform(value, ch, ref i, out var _);

        internal static bool ShouldTransform(string value, char ch, ref int i, out TextType textType)
        {
            // Are we at the start of a potential placeholder (e.g. "{?...}")
            if (ch == '{' && i < value.Length - 2)
            {
                int j = i;

                while (j < value.Length - 1 && char.IsDigit(value[++j]))
                {
                    // Consume all the digits
                }

                if (value[j] == ':')
                {
                    while (j < value.Length - 1 && value[++j] != '}')
                    {
                        // Consume all of any format specifier (e.g. "{0:yyyy}" for a DateTime)
                    }
                }

                if (value[j] == '}')
                {
                    i = j;
                    textType = TextType.Format;
                    return false;
                }
            }
            else if (ch == '<' && i < value.Length - 2)
            {
                // Are we at the start of a potential HTML tag (e.g. "<a/>")
                int j = i;

                textType = TextType.HtmlSelfClosing;

                char next = value[i + 1];

                if ((next >= 'a' && next <= 'z') || (next >= 'A' && next <= 'Z') || next == '/')
                {
                    if (next == '/')
                    {
                        textType = TextType.HtmlEnd;
                    }

                    while (j < value.Length - 1 && value[++j] != '>')
                    {
                        // Consume all of the tag
                    }

                    if (textType != TextType.HtmlEnd && value[j - 1] != '/')
                    {
                        textType = TextType.HtmlStart;
                    }

                    if (value[j] == '>')
                    {
                        i = j;
                        return false;
                    }
                }
            }

            textType = TextType.None;
            return true;
        }
    }
}

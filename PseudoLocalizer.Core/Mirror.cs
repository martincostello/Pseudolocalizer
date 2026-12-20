namespace PseudoLocalizer.Core
{
    using System;
    using System.Text;

    /// <summary>
    /// A transform which reverses (mirrors) all strings. This class cannot be inherited.
    /// </summary>
    public sealed class Mirror : ITransformer
    {
        /// <summary>
        /// Gets the singleton instance of <see cref="Mirror"/>.
        /// </summary>
        public static Mirror Instance { get; } = new Mirror();

        /// <inheritdoc />
        public string Transform(string value)
            // Slower path to not break formatting strings by flipping placeholders or breaking HTML
            => EscapeHelpers.MayNeedEscaping(value) ? MirrorSlow(value) : MirrorFast(value);

        private static string MirrorFast(string value)
        {
            if (value.Length == 0)
            {
                return value;
            }

            char[] result = new char[value.Length];

            for (int i = 0, j = result.Length - 1; i < value.Length; i++, j--)
            {
                result[j] = FlipIfSpecial(value[i]);
            }

            return new string(result);
        }

        private static string MirrorSlow(string value)
        {
            // The mirrored string is built up by prepending to what has been built so far,
            // so the buffers are filled from the end towards the start so that prepending
            // does not need to move the existing content. The result is never longer than
            // the input, as each character of the input is written to the output at most once.
            char[] result = new char[value.Length];
            int resultStart = result.Length;

            // The inner text of the current HTML tag, which is allocated on first use
            char[] current = null;
            int currentStart = value.Length;

            StringBuilder startTag = null;

            bool isInsideTag = false;

            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                int indexBefore = i;

                if (EscapeHelpers.ShouldTransform(value, ch, ref i, out var textType))
                {
                    if (isInsideTag)
                    {
                        // Build the reversed inner text of the HTML tag
                        current ??= new char[value.Length];
                        current[--currentStart] = FlipIfSpecial(ch);
                    }
                    else
                    {
                        result[--resultStart] = FlipIfSpecial(ch);
                    }
                }
                else
                {
                    // Transformation should be skipped due to formatting placeholder or HTML
                    int count = i + 1 - indexBefore;

                    if (textType == EscapeHelpers.TextType.Format)
                    {
                        if (isInsideTag)
                        {
                            // Add the escaped string to the start of the
                            // inner text for the tag in left-to-right order
                            current ??= new char[value.Length];
                            currentStart -= count;
                            value.CopyTo(indexBefore, current, currentStart, count);
                        }
                        else
                        {
                            // Add the format string to the left-hand-side
                            // of the result in left-to-right order
                            resultStart -= count;
                            value.CopyTo(indexBefore, result, resultStart, count);
                        }
                    }
                    else if (textType == EscapeHelpers.TextType.HtmlSelfClosing)
                    {
                        // Add the escaped string to the start
                        // of the result in left-to-right order
                        resultStart -= count;
                        value.CopyTo(indexBefore, result, resultStart, count);
                    }
                    else if (textType == EscapeHelpers.TextType.HtmlStart)
                    {
                        // Store the start tag for use once it's closed
                        isInsideTag = true;

                        startTag ??= new StringBuilder();
                        startTag.Append(value, indexBefore, count);
                    }
                    else if (textType == EscapeHelpers.TextType.HtmlEnd)
                    {
                        // Flush the tag to the result, starting with the tag end as it is the suffix
                        resultStart -= count;
                        value.CopyTo(indexBefore, result, resultStart, count);

                        // Add the inner text
                        if (current != null)
                        {
                            int innerLength = current.Length - currentStart;
                            resultStart -= innerLength;
                            Array.Copy(current, currentStart, result, resultStart, innerLength);
                            currentStart = current.Length;
                        }

                        // Add the tag start as a prefix to the inner text
                        if (startTag != null && startTag.Length > 0)
                        {
                            resultStart -= startTag.Length;
                            startTag.CopyTo(0, result, resultStart, startTag.Length);
                            startTag.Clear();
                        }

                        isInsideTag = false;
                    }
                }
            }

            // Flush any remaining characters
            if (current != null && currentStart < current.Length)
            {
                int innerLength = current.Length - currentStart;
                resultStart -= innerLength;
                Array.Copy(current, currentStart, result, resultStart, innerLength);
            }

            return new string(result, resultStart, result.Length - resultStart);
        }

        private static char FlipIfSpecial(char ch)
        {
            return ch switch
            {
                '[' => ']',
                ']' => '[',
                '(' => ')',
                ')' => '(',
                '{' => '}',
                '}' => '{',
                _ => ch,
            };
        }
    }
}

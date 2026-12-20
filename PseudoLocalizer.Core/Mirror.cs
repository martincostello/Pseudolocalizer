namespace PseudoLocalizer.Core
{
    using System;
    using System.Collections.Generic;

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
            int start = result.Length;

            for (int i = 0; i < value.Length; i++)
            {
                start = Prepend(result, start, value, ref i);
            }

            return new string(result);
        }

        private static string MirrorSlow(string value)
        {
            // The mirrored string is built up by prepending to what has been built so far,
            // so the buffer is filled from the end towards the start so that prepending does
            // not need to move the existing content. The result is the same length as the
            // input, as each character of the input is written to the output exactly once.
            char[] result = new char[value.Length];
            int start = result.Length;

            // The HTML tags that have been opened but not yet closed, innermost last
            List<OpenTag> openTags = null;

            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                int indexBefore = i;

                if (EscapeHelpers.ShouldTransform(value, ch, ref i, out var textType))
                {
                    start = Prepend(result, start, value, ref i);
                    continue;
                }

                // Transformation should be skipped due to formatting placeholder or HTML
                int count = i + 1 - indexBefore;

                if (textType == EscapeHelpers.TextType.HtmlStart)
                {
                    // Remember where the content of the tag starts so that the tag can be
                    // placed around its mirrored content once it is known how it is closed.
                    openTags ??= new List<OpenTag>();
                    openTags.Add(new OpenTag(indexBefore, count, start));
                    continue;
                }

                int match = -1;

                if (textType == EscapeHelpers.TextType.HtmlEnd && openTags != null)
                {
                    match = FindOpenTag(value, openTags, indexBefore);
                }

                if (match < 0)
                {
                    // Add the format string, self-closing tag or end tag that
                    // was never opened to the start in left-to-right order.
                    start -= count;
                    value.CopyTo(indexBefore, result, start, count);
                    continue;
                }

                // Any tags opened inside the tag being closed were never closed themselves
                for (int j = openTags.Count - 1; j > match; j--)
                {
                    start = InsertUnclosedTag(result, start, value, openTags[j]);
                }

                var tag = openTags[match];
                openTags.RemoveRange(match, openTags.Count - match);

                // Add the tag end as a suffix to the mirrored content of the tag
                start = Insert(result, start, tag.ContentEnd, value, indexBefore, count);

                // Add the tag start as a prefix to the mirrored content of the tag
                start -= tag.Length;
                value.CopyTo(tag.Index, result, start, tag.Length);
            }

            if (openTags != null)
            {
                for (int j = openTags.Count - 1; j >= 0; j--)
                {
                    start = InsertUnclosedTag(result, start, value, openTags[j]);
                }
            }

            return new string(result, start, result.Length - start);
        }

        private static int Prepend(char[] buffer, int start, string value, ref int index)
        {
            char ch = value[index];

            // Do not reverse the two halves of a surrogate pair, which would make the string invalid
            if (char.IsHighSurrogate(ch) && index < value.Length - 1 && char.IsLowSurrogate(value[index + 1]))
            {
                buffer[--start] = value[++index];
                buffer[--start] = ch;
            }
            else
            {
                buffer[--start] = FlipIfSpecial(ch);
            }

            return start;
        }

        private static int Insert(char[] buffer, int start, int end, string value, int index, int count)
        {
            // Move the content written to the buffer before the specified
            // end to make space to add the text immediately after it.
            Array.Copy(buffer, start, buffer, start - count, end - start);
            value.CopyTo(index, buffer, end - count, count);

            return start - count;
        }

        private static int InsertUnclosedTag(char[] buffer, int start, string value, OpenTag tag)
        {
            // A tag that is never closed (e.g. "<br>") has no content, so the text that
            // came after it in the original string comes before it once it is mirrored.
            return Insert(buffer, start, tag.ContentEnd, value, tag.Index, tag.Length);
        }

        private static int FindOpenTag(string value, List<OpenTag> openTags, int endTagIndex)
        {
            // Skip the "</" to get the name of the tag being closed
            int nameIndex = endTagIndex + 2;
            int nameLength = GetTagNameLength(value, nameIndex);

            for (int i = openTags.Count - 1; i >= 0; i--)
            {
                // Skip the "<" to get the name of the tag that was opened
                int openNameIndex = openTags[i].Index + 1;

                if (GetTagNameLength(value, openNameIndex) == nameLength &&
                    string.Compare(value, openNameIndex, value, nameIndex, nameLength, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return i;
                }
            }

            // The tags are mismatched, so close the innermost tag
            return openTags.Count - 1;
        }

        private static int GetTagNameLength(string value, int index)
        {
            int end = index;

            while (end < value.Length)
            {
                char ch = value[end];

                if (ch == '>' || ch == '/' || char.IsWhiteSpace(ch))
                {
                    break;
                }

                end++;
            }

            return end - index;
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

        private readonly struct OpenTag
        {
            public OpenTag(int index, int length, int contentEnd)
            {
                Index = index;
                Length = length;
                ContentEnd = contentEnd;
            }

            // The index of the tag in the original string.
            public int Index { get; }

            // The length of the tag in the original string.
            public int Length { get; }

            // The index in the buffer of the end of the tag's mirrored content.
            public int ContentEnd { get; }
        }
    }
}

namespace PseudoLocalizer.Core
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A transform which reverses (mirrors) all strings. This class cannot be inherited.
    /// </summary>
    public sealed class Mirror : ITransformer
    {
        // The maximum number of open HTML tags to search for the one that matches
        // an end tag before the number of open tags with each name is tracked.
        private const int MaximumOpenTagsToSearch = 8;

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
                char ch = value[i];

                // Do not reverse the two halves of a surrogate pair, which would make the string invalid
                if (IsSurrogatePair(value, i))
                {
                    result[j] = value[++i];
                    result[--j] = ch;
                }
                else
                {
                    result[j] = FlipIfSpecial(ch);
                }
            }

            return new string(result);
        }

        private static string MirrorSlow(string value)
        {
            // Find the format strings and HTML tags, and which tags open and close each other
            var tokens = FindTokens(value);

            if (tokens == null)
            {
                return MirrorFast(value);
            }

            // Mirroring reverses the order of the items within a container, which is either the
            // whole string or the content of an HTML tag, but does not change the length of any
            // item. The position of every item in the result can therefore be calculated from
            // its position in the original string, so each character is written exactly once.
            char[] result = new char[value.Length];

            // The end of the content of the current container in the original
            // string and the start of the content of the container in the result.
            int contentEnd = value.Length;
            int resultStart = 0;

            Stack<Container> containers = null;
            int next = 0;
            int index = 0;

            while (index < value.Length)
            {
                if (next == tokens.Count || tokens[next].Index != index)
                {
                    char ch = value[index];

                    // Do not reverse the two halves of a surrogate pair, which would make the string invalid
                    if (IsSurrogatePair(value, index))
                    {
                        index += 2;
                        result[resultStart + contentEnd - index] = ch;
                        result[resultStart + contentEnd - index + 1] = value[index - 1];
                    }
                    else
                    {
                        index++;
                        result[resultStart + contentEnd - index] = FlipIfSpecial(ch);
                    }

                    continue;
                }

                var token = tokens[next++];
                index += token.Length;

                if (token.Type == TokenType.Verbatim)
                {
                    // Copy the format string, self-closing tag, or tag which
                    // was never opened or closed, in left-to-right order.
                    value.CopyTo(token.Index, result, resultStart + contentEnd - index, token.Length);
                }
                else if (token.Type == TokenType.TagStart)
                {
                    // Copy the start and end of the tag to either side of where its mirrored content will go
                    var tagEnd = tokens[token.Partner];
                    int elementStart = resultStart + contentEnd - (tagEnd.Index + tagEnd.Length);

                    value.CopyTo(token.Index, result, elementStart, token.Length);
                    value.CopyTo(tagEnd.Index, result, elementStart + tagEnd.Index - token.Index, tagEnd.Length);

                    containers ??= new Stack<Container>();
                    containers.Push(new Container(contentEnd, resultStart));

                    contentEnd = tagEnd.Index;
                    resultStart = elementStart + token.Length;
                }
                else
                {
                    // The end of the tag was copied with its start, so return to its parent
                    var parent = containers.Pop();

                    contentEnd = parent.ContentEnd;
                    resultStart = parent.ResultStart;
                }
            }

            return new string(result);
        }

        private static List<Token> FindTokens(string value)
        {
            List<Token> tokens = null;

            // The indexes of the tokens for the HTML tags that have been opened but not yet closed, innermost last
            List<int> openTags = null;

            // The number of tags that are open for each name, which is only used once many tags
            // are open so that an end tag that does not match any of them can be identified
            // without searching all of the open tags, which would otherwise be quadratic.
            Dictionary<string, int> openTagCounts = null;

            for (int i = 0; i < value.Length; i++)
            {
                int index = i;

                if (EscapeHelpers.ShouldTransform(value, value[i], ref i, out var textType))
                {
                    continue;
                }

                // Transformation should be skipped due to formatting placeholder or HTML
                int length = i + 1 - index;
                var type = TokenType.Verbatim;

                tokens ??= new List<Token>();

                if (textType == EscapeHelpers.TextType.HtmlStart)
                {
                    // The tag is only treated as the start of a tag once it is closed
                    openTags ??= new List<int>();
                    openTags.Add(tokens.Count);

                    tokens.Add(new Token(index, length, type, -1));

                    if (openTagCounts != null)
                    {
                        AddOpenTag(openTagCounts, GetTagName(value, index));
                    }
                    else if (openTags.Count > MaximumOpenTagsToSearch)
                    {
                        openTagCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                        foreach (int openTag in openTags)
                        {
                            AddOpenTag(openTagCounts, GetTagName(value, tokens[openTag].Index));
                        }
                    }

                    continue;
                }

                if (textType == EscapeHelpers.TextType.HtmlEnd && openTags != null && openTags.Count > 0)
                {
                    int match = FindOpenTag(value, tokens, openTags, openTagCounts, index);
                    var start = tokens[openTags[match]];

                    tokens[openTags[match]] = new Token(start.Index, start.Length, TokenType.TagStart, tokens.Count);
                    type = TokenType.TagEnd;

                    // Any tags opened inside the tag being closed were never closed themselves
                    if (openTagCounts != null)
                    {
                        for (int j = openTags.Count - 1; j >= match; j--)
                        {
                            openTagCounts[GetTagName(value, tokens[openTags[j]].Index)]--;
                        }
                    }

                    openTags.RemoveRange(match, openTags.Count - match);
                }

                tokens.Add(new Token(index, length, type, -1));
            }

            return tokens;
        }

        private static void AddOpenTag(Dictionary<string, int> openTagCounts, string name)
        {
            openTagCounts.TryGetValue(name, out int count);
            openTagCounts[name] = count + 1;
        }

        private static int FindOpenTag(
            string value,
            List<Token> tokens,
            List<int> openTags,
            Dictionary<string, int> openTagCounts,
            int endTagIndex)
        {
            int innermost = openTags.Count - 1;

            GetTagName(value, endTagIndex, out int nameIndex, out int nameLength);

            if (openTagCounts != null &&
                (!openTagCounts.TryGetValue(value.Substring(nameIndex, nameLength), out int count) || count < 1))
            {
                // The tags are mismatched, so close the innermost tag
                return innermost;
            }

            for (int i = innermost; i >= 0; i--)
            {
                GetTagName(value, tokens[openTags[i]].Index, out int openNameIndex, out int openNameLength);

                if (openNameLength == nameLength &&
                    string.Compare(value, openNameIndex, value, nameIndex, nameLength, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return i;
                }
            }

            // The tags are mismatched, so close the innermost tag
            return innermost;
        }

        private static string GetTagName(string value, int tagIndex)
        {
            GetTagName(value, tagIndex, out int index, out int length);
            return value.Substring(index, length);
        }

        private static void GetTagName(string value, int tagIndex, out int index, out int length)
        {
            // Skip the "<" or "</" to get the name of the tag
            index = tagIndex + 1;

            if (index < value.Length && value[index] == '/')
            {
                index++;
            }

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

            length = end - index;
        }

        private static bool IsSurrogatePair(string value, int index)
            => char.IsHighSurrogate(value[index]) && index < value.Length - 1 && char.IsLowSurrogate(value[index + 1]);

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

        private enum TokenType
        {
            Verbatim = 0,
            TagStart,
            TagEnd,
        }

        private readonly struct Container
        {
            public Container(int contentEnd, int resultStart)
            {
                ContentEnd = contentEnd;
                ResultStart = resultStart;
            }

            // The index of the end of the container's content in the original string.
            public int ContentEnd { get; }

            // The index of the start of the container's content in the result.
            public int ResultStart { get; }
        }

        private readonly struct Token
        {
            public Token(int index, int length, TokenType type, int partner)
            {
                Index = index;
                Length = length;
                Type = type;
                Partner = partner;
            }

            // The index of the token in the original string.
            public int Index { get; }

            // The length of the token in the original string.
            public int Length { get; }

            // The type of the token.
            public TokenType Type { get; }

            // The index of the token for the end of the tag if this is the start of a tag.
            public int Partner { get; }
        }
    }
}

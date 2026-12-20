namespace PseudoLocalizer.Core
{
    using System;

    /// <summary>
    /// A transform which makes all words approximately one third longer. This class cannot be inherited.
    /// </summary>
    public sealed class ExtraLength : ITransformer
    {
        private readonly bool _isReadOnly;
        private char _lengthenChar;

        /// <summary>
        /// Gets the singleton instance of <see cref="ExtraLength"/>.
        /// </summary>
        public static ExtraLength Instance { get; } = new ExtraLength(isReadOnly: true);

        /// <summary>
        /// Initializes a new instance of the <see cref="ExtraLength"/> class.
        /// </summary>
        public ExtraLength()
            : this(isReadOnly: false)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ExtraLength"/> class.
        /// </summary>
        /// <param name="isReadOnly">Whether the properties of the instance are read-only.</param>
        private ExtraLength(bool isReadOnly)
        {
            _isReadOnly = isReadOnly;
            _lengthenChar = 'x';
        }

        /// <summary>
        /// Gets or sets the character used to lengthen strings.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown if the instance is equal to the value of <see cref="Instance"/>.
        /// </exception>
        public char LengthenCharacter
        {
            get => _lengthenChar;
            set
            {
                if (_isReadOnly)
                {
                    throw new InvalidOperationException("This property's value cannot be changed for the default instance.");
                }

                _lengthenChar = value;
            }
        }

        /// <inheritdoc />
        public string Transform(string value)
        {
            if (value.Length == 0)
            {
                return value;
            }

            // Words are delimited by spaces and, if the string contains any,
            // by format placeholders and HTML tags, which are copied verbatim.
            // The slower path is to not break formatting strings by removing
            // their digits or break HTML tags.
            bool mayNeedEscaping = EscapeHelpers.MayNeedEscaping(value);

            // Each word grows by at most one character for each character it contains
            char[] buffer = new char[value.Length * 2];
            int length = 0;
            int wordLength = 0;

            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                int indexBefore = i;

                if (!mayNeedEscaping || EscapeHelpers.ShouldTransform(value, ch, ref i))
                {
                    if (ch == ' ')
                    {
                        length = Lengthen(buffer, length, wordLength);
                        wordLength = 0;
                    }
                    else
                    {
                        wordLength++;
                    }

                    buffer[length++] = ch;
                }
                else
                {
                    // Transformation should be skipped due to formatting placeholder or HTML
                    length = Lengthen(buffer, length, wordLength);
                    wordLength = 0;

                    // Add the skipped range
                    int count = i + 1 - indexBefore;
                    value.CopyTo(indexBefore, buffer, length, count);
                    length += count;
                }
            }

            length = Lengthen(buffer, length, wordLength);

            return new string(buffer, 0, length);
        }

        private int Lengthen(char[] buffer, int index, int wordLength)
        {
            int count = (wordLength + 2) / 3;
            char ch = _lengthenChar;

            for (int i = 0; i < count; i++)
            {
                buffer[index++] = ch;
            }

            return index;
        }
    }
}

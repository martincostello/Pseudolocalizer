namespace PseudoLocalizer.Core
{
    /// <summary>
    /// A transform which replaces all characters with underscores. This class cannot be inherited.
    /// </summary>
    public sealed class Underscores : ITransformer
    {
        /// <summary>
        /// Gets the singleton instance of <see cref="Underscores"/>.
        /// </summary>
        public static Underscores Instance { get; } = new Underscores();

        /// <inheritdoc />
        public string Transform(string value)
        {
            // Slower path to not break formatting strings by removing their digits or break HTML tags
            if (EscapeHelpers.MayNeedEscaping(value))
            {
                char[] array = value.ToCharArray();

                for (int i = 0; i < array.Length; i++)
                {
                    // The original string is used to find the text to skip as only
                    // characters before the current index are modified in the array.
                    if (EscapeHelpers.ShouldTransform(value, value[i], ref i))
                    {
                        array[i] = '_';
                    }
                }

                return new string(array);
            }
            else
            {
                return new string('_', value.Length);
            }
        }
    }
}

using Humanizer;
using PseudoLocalizer.Core;

namespace PseudoLocalizer.Humanizer
{
    /// <summary>
    /// A class representing configuration for applying pseudo-localization for Humanzier.
    /// </summary>
    public class PseudoHumanizer : ITransformer
    {
        private const int ExtraLengthOption = 1;
        private const int AccentsOption = 2;
        private const int BracketsOption = 4;
        private const int MirrorOption = 8;
        private const int UnderscoresOption = 16;

        // The transformers used are all immutable singletons, so the pipeline for each
        // combination of options is cached and shared, rather than creating a new one
        // every time a string is transformed when the configuration is not frozen.
        private static readonly ITransformer[] Pipelines = new ITransformer[32];

        /// <summary>
        /// Initializes a new instance of the <see cref="PseudoHumanizer"/> class
        /// using the default base locale and pseudo-locale.
        /// </summary>
        public PseudoHumanizer()
            : this(DefaultBaseLocale)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="PseudoHumanizer"/> class
        /// using the specified base locale and the default pseudo-locale.
        /// </summary>
        /// <param name="baseLocale">The base locale culture to use to humanize values.</param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="baseLocale"/> is <see langword="null"/>.
        /// </exception>
        public PseudoHumanizer(CultureInfo baseLocale)
            : this(baseLocale, DefaultPseudoLocale)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="PseudoHumanizer"/> class
        /// using the specified base locale and the pseudo-locale.
        /// </summary>
        /// <param name="baseLocale">The base locale culture to use to humanize values.</param>
        /// <param name="pseudoLocale">The pseudo-locale culture to register usage for.</param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="baseLocale"/> or <paramref name="pseudoLocale"/> is <see langword="null"/>.
        /// </exception>
        public PseudoHumanizer(CultureInfo baseLocale, CultureInfo pseudoLocale)
        {
            BaseLocale = baseLocale ?? throw new ArgumentNullException(nameof(baseLocale));
            PseudoLocale = pseudoLocale ?? throw new ArgumentNullException(nameof(pseudoLocale));
        }

        /// <summary>
        /// Gets the default base locale culture. The locale is <c>en</c>.
        /// </summary>
        public static CultureInfo DefaultBaseLocale { get; } = new CultureInfo("en");

        /// <summary>
        /// Gets the default pseudo-locale culture. The locale is <c>qps-Ploc</c>.
        /// </summary>
        public static CultureInfo DefaultPseudoLocale { get; } = new CultureInfo("qps-Ploc");

        /// <summary>
        /// Gets the base locale to use to humanize values.
        /// </summary>
        public CultureInfo BaseLocale { get; }

        /// <summary>
        /// Gets the pseudo-locale culture to register usage for.
        /// </summary>
        public CultureInfo PseudoLocale { get; }

        /// <summary>
        /// Gets the locale code associated with this instance.
        /// </summary>
        public string LocaleCode => PseudoLocale.Name;

        /// <summary>
        /// Gets or sets a value indicating whether to use the default options.
        /// </summary>
        /// <remarks>
        /// The default options are <see cref="EnableExtraLength"/>,
        /// <see cref="EnableAccents"/> and <see cref="EnableBrackets"/>.
        /// </remarks>
        public bool UseDefaultOptions { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether to add extra length to strings.
        /// </summary>
        public bool EnableExtraLength { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether to enable use of accents for substitutions.
        /// </summary>
        public bool EnableAccents { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether to add brackets to strings.
        /// </summary>
        public bool EnableBrackets { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether to mirror strings.
        /// </summary>
        public bool EnableMirror { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether to replace spaces with underscores.
        /// </summary>
        public bool EnableUnderscores { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="ITransformer"/> to use if the configuration is frozen.
        /// </summary>
        private ITransformer Transformer { get; set; }

        /// <inheritdoc />
        public virtual string Transform(string value)
            => (Transformer ?? CreateTransformer()).Transform(value);

        /// <summary>
        /// Registers the locale associated with this instance with the Humanizer <see cref="Configurator"/>
        /// to enable pseudo-localization for the locale specified by <see cref="LocaleCode"/>.
        /// </summary>
        /// <returns>
        /// The current <see cref="PseudoHumanizer"/> instance.
        /// </returns>
        public PseudoHumanizer Register()
        {
            Configurator.CollectionFormatters.Register(LocaleCode, new PseudoCollectionFormatter(this));
            Configurator.DateToOrdinalWordsConverters.Register(LocaleCode, new PseudoDateToOrdinalWordConverter(this));
            Configurator.Formatters.Register(LocaleCode, new PseudoFormatter(this));
            Configurator.NumberToWordsConverters.Register(LocaleCode, new PseudoNumberToWordsConverter(this));
            Configurator.Ordinalizers.Register(LocaleCode, new PseudoOrdinalizer(this));

            return this;
        }

        /// <summary>
        /// Freezes the configuration of this <see cref="PseudoHumanizer"/> instance.
        /// </summary>
        /// <returns>
        /// The current <see cref="PseudoHumanizer"/> instance.
        /// </returns>
        /// <remarks>
        /// If the configuration is frozen, changes to the configuration properties will no longer have any effect.
        /// </remarks>
        public PseudoHumanizer Freeze()
        {
            Transformer = CreateTransformer();
            return this;
        }

        private ITransformer CreateTransformer()
        {
            int options = 0;

            if (EnableExtraLength || UseDefaultOptions)
            {
                options |= ExtraLengthOption;
            }

            if (EnableAccents || UseDefaultOptions)
            {
                options |= AccentsOption;
            }

            if (EnableBrackets || UseDefaultOptions)
            {
                options |= BracketsOption;
            }

            if (EnableMirror)
            {
                options |= MirrorOption;
            }

            if (EnableUnderscores)
            {
                options |= UnderscoresOption;
            }

            // A race to create the pipeline is benign as any instance created is equivalent
            var pipeline = Volatile.Read(ref Pipelines[options]);

            if (pipeline == null)
            {
                pipeline = CreatePipeline(options);
                Volatile.Write(ref Pipelines[options], pipeline);
            }

            return pipeline;
        }

        private static Pipeline CreatePipeline(int options)
        {
            var transformers = new List<ITransformer>(5);

            if ((options & ExtraLengthOption) != 0)
            {
                transformers.Add(ExtraLength.Instance);
            }

            if ((options & AccentsOption) != 0)
            {
                transformers.Add(Accents.Instance);
            }

            if ((options & BracketsOption) != 0)
            {
                transformers.Add(Brackets.Instance);
            }

            if ((options & MirrorOption) != 0)
            {
                transformers.Add(Mirror.Instance);
            }

            if ((options & UnderscoresOption) != 0)
            {
                transformers.Add(Underscores.Instance);
            }

            return new Pipeline(transformers);
        }
    }
}

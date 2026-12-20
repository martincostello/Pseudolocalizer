namespace PseudoLocalizer.Core
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Runtime.CompilerServices;
    using System.Text;
    using System.Xml;

    /// <summary>
    /// Applies transforms to string values in Xlf resource files.
    /// </summary>
    public sealed class XlfProcessor : XmlProcessor
    {
        // The minimum number of digits used for the index of an inline element in its
        // placeholder, so that the placeholders do not collide with real format strings.
        private const int MinimumPlaceholderDigits = 4;

        // The versions are held weakly so that the processor does not keep every
        // document it has ever processed, and all of their nodes, alive in memory.
        private readonly ConditionalWeakTable<XmlDocument, Version> _versionCache = new();

        /// <summary>
        /// Initializes a new instance of the <see cref="XlfProcessor"/> class.
        /// </summary>
        public XlfProcessor()
            : this("qps-Ploc")
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="XlfProcessor"/> class.
        /// </summary>
        /// <param name="culture">The name of the culture to output.</param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="culture"/> is <see langword="null"/>.
        /// </exception>
        public XlfProcessor(string culture)
        {
            Culture = culture ?? throw new ArgumentNullException(nameof(culture));
        }

        /// <summary>
        /// Gets the culture code associated with the processor.
        /// </summary>
        public string Culture { get; }

        /// <inheritdoc />
        protected override void OnProcessed(XmlDocument document, XmlNamespaceManager nsmgr, bool modified)
        {
            if (!modified)
            {
                return;
            }

            if (!nsmgr.HasNamespace("x"))
            {
                nsmgr.AddNamespace("x", document.DocumentElement.NamespaceURI);
            }

            var version = GetXliffVersion(document);

            string xpath;
            string name;

            if (version.Major == 1)
            {
                xpath = "/x:xliff/x:file";
                name = "target-language";
            }
            else if (version.Major == 2)
            {
                xpath = "/x:xliff";
                name = "trgLang";
            }
            else
            {
                throw new NotSupportedException($"XLIFF version {version} is not supported.");
            }

            var file = document.SelectSingleNode(xpath, nsmgr);
            var attribute = file.Attributes[name];

            if (attribute != null)
            {
                attribute.Value = Culture;
            }
        }

        /// <inheritdoc />
        protected override XmlNodeList SelectNodes(XmlDocument document, XmlNamespaceManager nsmgr)
        {
            if (!nsmgr.HasNamespace("x"))
            {
                nsmgr.AddNamespace("x", document.DocumentElement.NamespaceURI);
            }

            var version = GetXliffVersion(document);

            string xpath;

            if (version.Major == 1)
            {
                xpath = "/x:xliff/x:file/x:body/x:trans-unit|/x:xliff/x:file/x:body/x:group/x:trans-unit";
            }
            else if (version.Major == 2)
            {
                xpath = "/x:xliff/x:file/x:unit";
            }
            else
            {
                throw new NotSupportedException($"XLIFF version {version} is not supported.");
            }

            return document.SelectNodes(xpath, nsmgr);
        }

        /// <inheritdoc />
        protected override bool Visit(XmlNode node, XmlNamespaceManager nsmgr)
        {
            var version = GetXliffVersion(node.OwnerDocument);

            if (version.Major == 1)
            {
                return Visit10(node);
            }
            else if (version.Major == 2)
            {
                return Visit20(node);
            }
            else
            {
                throw new NotSupportedException($"XLIFF version {version} is not supported.");
            }
        }

        private Version GetXliffVersion(XmlDocument document)
            => _versionCache.GetValue(document, ParseXliffVersion);

        private static Version ParseXliffVersion(XmlDocument document)
        {
            var versionString = document.DocumentElement.Attributes["version"]?.Value ?? string.Empty;

            if (!Version.TryParse(versionString, out Version version))
            {
                version = new Version(1, 0);
            }

            return version;
        }

        private bool Visit10(XmlNode node)
        {
            // Equivalent to the XPath queries "x:source" and "x:target", but without the
            // cost of parsing and evaluating two XPath expressions for every translation unit.
            string namespaceUri = node.OwnerDocument.DocumentElement.NamespaceURI;

            return TransformSourceToTarget(
                FindChildElement(node, "source", namespaceUri),
                FindChildElement(node, "target", namespaceUri));
        }

        private bool Visit20(XmlNode node)
        {
            string namespaceUri = node.OwnerDocument.DocumentElement.NamespaceURI;
            bool modified = false;

            // A unit may contain many segments, each of which has its own source and target
            for (var child = node.FirstChild; child != null; child = child.NextSibling)
            {
                if (IsElement(child, "segment", namespaceUri))
                {
                    modified |= TransformSourceToTarget(
                        FindChildElement(child, "source", namespaceUri),
                        FindChildElement(child, "target", namespaceUri));
                }
            }

            return modified;
        }

        private static XmlNode FindChildElement(XmlNode parent, string localName, string namespaceUri)
        {
            for (var child = parent.FirstChild; child != null; child = child.NextSibling)
            {
                if (IsElement(child, localName, namespaceUri))
                {
                    return child;
                }
            }

            return null;
        }

        private static bool IsElement(XmlNode node, string localName, string namespaceUri)
        {
            return node.NodeType == XmlNodeType.Element &&
                   string.Equals(node.LocalName, localName, StringComparison.Ordinal) &&
                   string.Equals(node.NamespaceURI, namespaceUri, StringComparison.Ordinal);
        }

        private static XmlElement CreateTargetElement(XmlNode source)
        {
            var document = source.OwnerDocument;
            var parent = source.ParentNode;
            string namespaceUri = document.DocumentElement.NamespaceURI;

            // The target must be a sibling of the source and come after it, and
            // for XLIFF 1.2 after its segmented equivalent if there is one, but
            // before any other elements, such as notes, for the file to be valid.
            XmlNode previous = source;

            for (var sibling = source.NextSibling; sibling != null; sibling = sibling.NextSibling)
            {
                if (IsElement(sibling, "seg-source", namespaceUri))
                {
                    previous = sibling;
                    break;
                }
            }

            var newTarget = document.CreateElement("target", namespaceUri);
            parent.InsertAfter(newTarget, previous);

            // Indent the target in the same way as the source
            var whitespace = source.PreviousSibling;

            if (whitespace != null &&
                (whitespace.NodeType == XmlNodeType.Whitespace || whitespace.NodeType == XmlNodeType.SignificantWhitespace))
            {
                parent.InsertBefore(whitespace.CloneNode(deep: false), newTarget);
            }

            return newTarget;
        }

        private static bool IsText(XmlNode node)
            => node.NodeType == XmlNodeType.Text || node.NodeType == XmlNodeType.SignificantWhitespace;

        private static int GetPlaceholderDigits(XmlNode source, int count)
        {
            // The placeholder for an inline element is "{1N}", where N is the index of the
            // element padded with zeros to a fixed number of digits. Using more digits than
            // any number that follows a brace in the text ensures that a placeholder is never
            // the same as text that is already present, such as a format string like "{0}".
            int digits = MinimumPlaceholderDigits;

            // Ensure that there are enough digits for the index of every inline element
            for (long limit = 10_000; limit < count; limit *= 10)
            {
                digits++;
            }

            for (var child = source.FirstChild; child != null; child = child.NextSibling)
            {
                if (!IsText(child))
                {
                    continue;
                }

                string text = child.Value;
                int index = 0;

                while ((index = text.IndexOf('{', index)) >= 0)
                {
                    int start = ++index;

                    while (index < text.Length && IsDigit(text[index]))
                    {
                        index++;
                    }

                    digits = Math.Max(digits, index - start);
                }
            }

            return digits;
        }

        private static bool IsDigit(char ch)
            => ch >= '0' && ch <= '9';

        private static bool TryParsePlaceholder(string value, int index, int digits, int count, out int inlineIndex)
        {
            // Matches "{1N}" at the specified index, where N is the index of
            // an inline element padded with zeros to the specified number of digits.
            inlineIndex = -1;

            int end = index + digits + 2;

            if (end >= value.Length || value[index + 1] != '1' || value[end] != '}')
            {
                return false;
            }

            int number = 0;

            for (int i = index + 2; i < end; i++)
            {
                char ch = value[i];

                if (!IsDigit(ch))
                {
                    return false;
                }

                number = (number * 10) + (ch - '0');

                if (number >= count)
                {
                    return false;
                }
            }

            inlineIndex = number;
            return true;
        }

        private bool TransformSourceToTarget(XmlNode source, XmlNode existingTarget)
        {
            if (source == null || source.NodeType != XmlNodeType.Element)
            {
                return false;
            }

            // Collect inline (non-text) child nodes
            List<XmlNode> inlineNodes = null;

            for (var child = source.FirstChild; child != null; child = child.NextSibling)
            {
                if (!IsText(child))
                {
                    inlineNodes ??= new List<XmlNode>();
                    inlineNodes.Add(child);
                }
            }

            if (inlineNodes != null)
            {
                return TransformWithInlineElements(source, existingTarget, inlineNodes);
            }

            return TransformTextOnly(source, existingTarget);
        }

        private bool TransformTextOnly(XmlNode source, XmlNode existingTarget)
        {
            var original = source.InnerText;
            var transformed = Transform(original);

            if (transformed == original)
            {
                return false;
            }

            var target = existingTarget ?? CreateTargetElement(source);

            target.Attributes["state"]?.Value = "translated";
            target.InnerText = transformed;
            return true;
        }

        private bool TransformWithInlineElements(
            XmlNode source,
            XmlNode existingTarget,
            List<XmlNode> inlineNodes)
        {
            var document = source.OwnerDocument;

            // Build a combined string with format-string placeholders for inline elements.
            // Placeholders use {N} syntax which EscapeHelpers preserves through all transforms.
            int digits = GetPlaceholderDigits(source, inlineNodes.Count);

            var combined = new StringBuilder();
            int inlineIndex = 0;

            for (var child = source.FirstChild; child != null; child = child.NextSibling)
            {
                if (IsText(child))
                {
                    combined.Append(child.Value);
                }
                else
                {
                    combined
                        .Append("{1")
                        .Append(inlineIndex.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0'))
                        .Append('}');
                    inlineIndex++;
                }
            }

            var originalCombined = combined.ToString();
            var transformedCombined = Transform(originalCombined);

            if (transformedCombined == originalCombined)
            {
                return false;
            }

            var target = existingTarget ?? CreateTargetElement(source);
            target.Attributes["state"]?.Value = "translated";

            // Clear existing children (preserving element attributes)
            while (target.HasChildNodes)
            {
                target.RemoveChild(target.FirstChild);
            }

            // Reconstruct target by splitting transformed text at placeholder positions
            // in a single pass, rather than searching for every placeholder in turn.
            int textStart = 0;
            int index = 0;

            while ((index = transformedCombined.IndexOf('{', index)) >= 0)
            {
                if (!TryParsePlaceholder(transformedCombined, index, digits, inlineNodes.Count, out int nodeIndex))
                {
                    index++;
                    continue;
                }

                if (index > textStart)
                {
                    target.AppendChild(document.CreateTextNode(transformedCombined.Substring(textStart, index - textStart)));
                }

                target.AppendChild(inlineNodes[nodeIndex].CloneNode(deep: true));

                index += digits + 3;
                textStart = index;
            }

            if (textStart < transformedCombined.Length)
            {
                target.AppendChild(document.CreateTextNode(transformedCombined.Substring(textStart)));
            }

            return true;
        }
    }
}

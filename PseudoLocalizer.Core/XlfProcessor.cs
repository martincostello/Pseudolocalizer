namespace PseudoLocalizer.Core
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using System.Text;
    using System.Xml;

    /// <summary>
    /// Applies transforms to string values in Xlf resource files.
    /// </summary>
    public sealed class XlfProcessor : XmlProcessor
    {
        // Use a high base index for the placeholders used for inline elements
        // to avoid collisions with real format strings in the text.
        private const int PlaceholderBase = 10_000;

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
                FindChildElement(node, "target", namespaceUri),
                node);
        }

        private bool Visit20(XmlNode node)
        {
            // Equivalent to the XPath queries "x:segment/x:source" and "x:segment/x:target", but
            // without the cost of parsing and evaluating two XPath expressions for every unit.
            string namespaceUri = node.OwnerDocument.DocumentElement.NamespaceURI;

            return TransformSourceToTarget(
                FindSegmentChildElement(node, "source", namespaceUri),
                FindSegmentChildElement(node, "target", namespaceUri),
                node);
        }

        private static XmlNode FindChildElement(XmlNode parent, string localName, string namespaceUri)
        {
            for (var child = parent.FirstChild; child != null; child = child.NextSibling)
            {
                if (child.NodeType == XmlNodeType.Element &&
                    string.Equals(child.LocalName, localName, StringComparison.Ordinal) &&
                    string.Equals(child.NamespaceURI, namespaceUri, StringComparison.Ordinal))
                {
                    return child;
                }
            }

            return null;
        }

        private static XmlNode FindSegmentChildElement(XmlNode unit, string localName, string namespaceUri)
        {
            for (var child = unit.FirstChild; child != null; child = child.NextSibling)
            {
                if (child.NodeType == XmlNodeType.Element &&
                    string.Equals(child.LocalName, "segment", StringComparison.Ordinal) &&
                    string.Equals(child.NamespaceURI, namespaceUri, StringComparison.Ordinal))
                {
                    var result = FindChildElement(child, localName, namespaceUri);

                    if (result != null)
                    {
                        return result;
                    }
                }
            }

            return null;
        }

        private static XmlElement CreateTargetElement(XmlNode parent)
        {
            var document = parent.OwnerDocument;
            var newTarget = document.CreateElement("target", document.DocumentElement.NamespaceURI);
            parent.AppendChild(newTarget);
            return newTarget;
        }

        private static bool IsText(XmlNode node)
            => node.NodeType == XmlNodeType.Text || node.NodeType == XmlNodeType.SignificantWhitespace;

        private static bool TryParsePlaceholder(string value, int index, int count, out int inlineIndex, out int length)
        {
            // Matches "{N}" at the specified index where N is the canonical decimal
            // representation of an integer in the range used for the inline elements.
            const int MaxDigits = 10;

            inlineIndex = -1;
            length = 0;

            long number = 0;
            int i = index + 1;

            for (; i < value.Length && i - index <= MaxDigits; i++)
            {
                char ch = value[i];

                if (ch < '0' || ch > '9')
                {
                    break;
                }

                number = (number * 10) + (ch - '0');
            }

            // The base index is not zero, so a placeholder never has a leading zero
            if (i == index + 1 || i >= value.Length || value[i] != '}' || value[index + 1] == '0')
            {
                return false;
            }

            number -= PlaceholderBase;

            if (number < 0 || number >= count)
            {
                return false;
            }

            inlineIndex = (int)number;
            length = i + 1 - index;

            return true;
        }

        private bool TransformSourceToTarget(
            XmlNode source,
            XmlNode existingTarget,
            XmlNode targetParent)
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
                return TransformWithInlineElements(source, existingTarget, targetParent, inlineNodes);
            }

            return TransformTextOnly(source, existingTarget, targetParent);
        }

        private bool TransformTextOnly(
            XmlNode source,
            XmlNode existingTarget,
            XmlNode targetParent)
        {
            var original = source.InnerText;
            var transformed = Transform(original);

            if (transformed == original)
            {
                return false;
            }

            var target = existingTarget ?? CreateTargetElement(targetParent);

            target.Attributes["state"]?.Value = "translated";
            target.InnerText = transformed;
            return true;
        }

        private bool TransformWithInlineElements(
            XmlNode source,
            XmlNode existingTarget,
            XmlNode targetParent,
            List<XmlNode> inlineNodes)
        {
            var document = source.OwnerDocument;

            // Build a combined string with format-string placeholders for inline elements.
            // Placeholders use {N} syntax which EscapeHelpers preserves through all transforms.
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
                    combined.Append('{').Append(PlaceholderBase + inlineIndex).Append('}');
                    inlineIndex++;
                }
            }

            var originalCombined = combined.ToString();
            var transformedCombined = Transform(originalCombined);

            if (transformedCombined == originalCombined)
            {
                return false;
            }

            var target = existingTarget ?? CreateTargetElement(targetParent);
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
                if (!TryParsePlaceholder(transformedCombined, index, inlineNodes.Count, out int nodeIndex, out int length))
                {
                    index++;
                    continue;
                }

                if (index > textStart)
                {
                    target.AppendChild(document.CreateTextNode(transformedCombined.Substring(textStart, index - textStart)));
                }

                target.AppendChild(inlineNodes[nodeIndex].CloneNode(deep: true));

                index += length;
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

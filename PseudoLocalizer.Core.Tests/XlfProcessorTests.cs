namespace PseudoLocalizer.Core.Tests
{
    using System.IO;
    using System.Text;
    using NUnit.Framework;

    [TestFixture]
    public class XlfProcessorTests
    {
        private const string Xlf12FileName = "1.2.xlf";
        private const string Xlf20FileName = "2.0.xlf";
        private const string Xlf12InlineFileName = "1.2-inline.xlf";
        private const string Xlf20InlineFileName = "2.0-inline.xlf";
        private const string OutputFileName = "out.xlf";

        [SetUp]
        public void SetUp()
        {
            DeleteOutputFile();
        }

        [Test]
        [TestCase(Xlf12FileName)]
        [TestCase(Xlf20FileName)]
        public void ShouldLeaveTheXmlUntouchedWhenUsingAnIdentityTransformation(string inputFileName)
        {
            using (var inputStream = new FileStream(inputFileName, FileMode.Open, FileAccess.Read))
            using (var outputStream = new FileStream(OutputFileName, FileMode.Create, FileAccess.Write))
            {
                var processor = new XlfProcessor();
                processor.Transform(inputStream, outputStream);
            }

            Assert.That(File.ReadAllBytes(inputFileName), Is.EqualTo(File.ReadAllBytes(OutputFileName)), "the output file is identical to the input file.");
        }

        [Test]
        [TestCase(Xlf12FileName)]
        [TestCase(Xlf20FileName)]
        public void ShouldReverseStringsButLeaveTheCommentsUntouchedWhenTransformingWithAStringReverseTransformation(string inputFileName)
        {
            using (var inputStream = new FileStream(inputFileName, FileMode.Open, FileAccess.Read))
            using (var outputStream = new FileStream(OutputFileName, FileMode.Create, FileAccess.Write))
            {
                var processor = new XlfProcessor();
                processor.TransformString += (_, e) => e.Value = Mirror.Instance.Transform(e.Value);
                processor.Transform(inputStream, outputStream);
            }

            var original = File.ReadAllText(Xlf12FileName);
            var transformed = File.ReadAllText(OutputFileName);

            Assert.That(original.Contains("<source>Something</source>"));
            Assert.That(!original.Contains("<target state=\"translated\">gnihtemoS</target>"));
            Assert.That(transformed.Contains("<target state=\"translated\">gnihtemoS</target>"));
            Assert.That(!transformed.Contains("<target state=\"translated\">Something</target>"));
            Assert.That(transformed.Contains("=\"qps-Ploc\""));
            Assert.That(!transformed.Contains("=\"ja-JP\""));
        }

        [Test]
        [TestCase(Xlf12FileName)]
        [TestCase(Xlf20FileName)]
        public void ShouldAddFunnyAccentsWhenTransformingWithTheAccenterTransformation(string inputFileName)
        {
            using (var inputStream = new FileStream(inputFileName, FileMode.Open, FileAccess.Read))
            using (var outputStream = new FileStream(OutputFileName, FileMode.Create, FileAccess.Write))
            {
                var processor = new XlfProcessor();
                processor.TransformString += (_, e) => e.Value = Accents.Instance.Transform(e.Value);
                processor.Transform(inputStream, outputStream);
            }

            var transformed = File.ReadAllText(OutputFileName);

            Assert.That(!transformed.Contains("<target>Dude</target>"));
            Assert.That(transformed.Contains("<target>\u00d0\u00fb\u00f0\u00e9</target>"));
        }

        [Test]
        [TestCase(Xlf12FileName)]
        [TestCase(Xlf20FileName)]
        public void ShouldApplyMultipleTransformationsXlf(string inputFileName)
        {
            using (var inputStream = new FileStream(inputFileName, FileMode.Open, FileAccess.Read))
            using (var outputStream = new FileStream(OutputFileName, FileMode.Create, FileAccess.Write))
            {
                var processor = new XlfProcessor();
                processor.TransformString += (_, e) => e.Value += "1";
                processor.TransformString += (_, e) => e.Value = Brackets.Instance.Transform(e.Value);
                processor.TransformString += (_, e) => e.Value += "2";
                processor.Transform(inputStream, outputStream);
            }

            var original = File.ReadAllText(Xlf12FileName);
            var transformed = File.ReadAllText(OutputFileName);

            Assert.That(original.Contains("<source>Dude</source>"));
            Assert.That(original.Contains("<source>Whatever</source>"));
            Assert.That(original.Contains("<source>Something</source>"));
            Assert.That(original.Contains("<source>Anything</source>"));
            Assert.That(transformed.Contains("<target>[Dude1]2</target>"));
            Assert.That(transformed.Contains("<target>[Whatever1]2</target>"));
            Assert.That(transformed.Contains("<target state=\"translated\">[Something1]2</target>"));
            Assert.That(transformed.Contains("<target state=\"translated\">[Anything1]2</target>"));
            Assert.That(transformed.Contains("=\"qps-Ploc\""));
            Assert.That(!transformed.Contains("=\"ja-JP\""));
        }

        [Test]
        [TestCase(Xlf12InlineFileName)]
        [TestCase(Xlf20InlineFileName)]
        public void ShouldLeaveTheXmlUntouchedWhenUsingAnIdentityTransformationWithInlineElements(string inputFileName)
        {
            using (var inputStream = new FileStream(inputFileName, FileMode.Open, FileAccess.Read))
            using (var outputStream = new FileStream(OutputFileName, FileMode.Create, FileAccess.Write))
            {
                var processor = new XlfProcessor();
                processor.Transform(inputStream, outputStream);
            }

            Assert.That(File.ReadAllBytes(inputFileName), Is.EqualTo(File.ReadAllBytes(OutputFileName)), "the output file is identical to the input file.");
        }

        [Test]
        [TestCase(Xlf12InlineFileName)]
        [TestCase(Xlf20InlineFileName)]
        public void ShouldPreserveInlineElementsWhenTransformingWithAccents(string inputFileName)
        {
            using (var inputStream = new FileStream(inputFileName, FileMode.Open, FileAccess.Read))
            using (var outputStream = new FileStream(OutputFileName, FileMode.Create, FileAccess.Write))
            {
                var processor = new XlfProcessor();
                processor.TransformString += (_, e) => e.Value = Accents.Instance.Transform(e.Value);
                processor.Transform(inputStream, outputStream);
            }

            var transformed = File.ReadAllText(OutputFileName);

            // Inline <x> elements should be preserved in target
            Assert.That(transformed, Does.Contain("equiv-text=\"{{ count }}\""), "The count interpolation element should be preserved.");
            Assert.That(transformed, Does.Contain("equiv-text=\"{{ name }}\""), "The name interpolation element should be preserved.");
            Assert.That(transformed, Does.Contain("equiv-text=\"{{ place }}\""), "The place interpolation element should be preserved.");

            // Text around inline elements should be transformed
            Assert.That(transformed, Does.Not.Contain("<target>All ("), "The text should be transformed with accents.");
            Assert.That(transformed, Does.Not.Contain("<target>Hello "), "The text should be transformed with accents.");

            // Plain text entry should also be transformed
            Assert.That(transformed, Does.Contain("<target>"), "There should be target elements.");
        }

        [Test]
        public void ShouldPreserveInlineElementsWhenTheirOrderIsChangedByTheTransformation()
        {
            const string Input =
                "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:1.2\" version=\"1.2\">" +
                "<file source-language=\"en\" target-language=\"de\" datatype=\"plaintext\" original=\"x\"><body>" +
                "<trans-unit id=\"1\"><source>Hello <x id=\"a\"/> world {0} <g id=\"b\">inner</g>!</source><target state=\"new\">old</target></trans-unit>" +
                "</body></file></xliff>";

            var processor = new XlfProcessor();
            processor.TransformString += (_, e) => e.Value = Mirror.Instance.Transform(e.Value);

            string transformed = Transform(processor, Input);

            Assert.That(
                transformed,
                Does.Contain("<target state=\"translated\">!<g id=\"b\">inner</g> {0} dlrow <x id=\"a\" /> olleH</target>"));
        }

        [Test]
        public void ShouldTransformDocumentsOfDifferentVersionsWithTheSameProcessor()
        {
            const string Xlf12 =
                "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:1.2\" version=\"1.2\">" +
                "<file source-language=\"en\" target-language=\"de\" datatype=\"plaintext\" original=\"x\"><body>" +
                "<trans-unit id=\"1\"><note>A note</note><source>One</source><target>Eins</target></trans-unit>" +
                "</body></file></xliff>";

            const string Xlf20 =
                "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.0\" srcLang=\"en\" trgLang=\"de\">" +
                "<file id=\"f\"><unit id=\"1\"><notes><note>A note</note></notes>" +
                "<segment><source>Two</source><target>Zwei</target></segment>" +
                "</unit></file></xliff>";

            var processor = new XlfProcessor();
            processor.TransformString += (_, e) => e.Value = Brackets.Instance.Transform(e.Value);

            for (int i = 0; i < 2; i++)
            {
                string transformed12 = Transform(processor, Xlf12);
                string transformed20 = Transform(processor, Xlf20);

                Assert.That(transformed12, Does.Contain("<note>A note</note><source>One</source><target>[One]</target>"));
                Assert.That(transformed12, Does.Contain("target-language=\"qps-Ploc\""));
                Assert.That(transformed20, Does.Contain("<segment><source>Two</source><target>[Two]</target></segment>"));
                Assert.That(transformed20, Does.Contain("trgLang=\"qps-Ploc\""));
            }
        }

        [Test]
        public void ShouldAddTheTargetAfterTheSourceForXliff12()
        {
            const string Input =
                "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:1.2\" version=\"1.2\">" +
                "<file source-language=\"en\" target-language=\"de\" datatype=\"plaintext\" original=\"x\"><body>" +
                "<trans-unit id=\"1\"><source>One</source><note>A note</note></trans-unit>" +
                "<trans-unit id=\"2\"><source>Two</source><seg-source><mrk mtype=\"seg\" mid=\"1\">Two</mrk></seg-source><note>A note</note></trans-unit>" +
                "<trans-unit id=\"3\">\n  <source>Three</source>\n  <note>A note</note>\n</trans-unit>" +
                "</body></file></xliff>";

            var processor = new XlfProcessor();
            processor.TransformString += (_, e) => e.Value = Brackets.Instance.Transform(e.Value);

            string transformed = Transform(processor, Input);

            Assert.That(transformed, Does.Contain("<source>One</source><target>[One]</target><note>A note</note>"));
            Assert.That(transformed, Does.Contain("</seg-source><target>[Two]</target><note>A note</note>"));
            Assert.That(transformed, Does.Match(@"\n  <source>Three</source>\r?\n  <target>\[Three\]</target>\r?\n  <note>A note</note>\r?\n</trans-unit>"));
        }

        [Test]
        public void ShouldAddTheTargetToEverySegmentForXliff20()
        {
            const string Input =
                "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.0\" srcLang=\"en\" trgLang=\"de\">" +
                "<file id=\"f\"><unit id=\"1\">" +
                "<segment><source>One</source></segment>" +
                "<segment><source>Two</source><target>Zwei</target></segment>" +
                "<segment><source>Three</source></segment>" +
                "</unit></file></xliff>";

            var processor = new XlfProcessor();
            processor.TransformString += (_, e) => e.Value = Brackets.Instance.Transform(e.Value);

            string transformed = Transform(processor, Input);

            Assert.That(
                transformed,
                Does.Contain(
                    "<unit id=\"1\">" +
                    "<segment><source>One</source><target>[One]</target></segment>" +
                    "<segment><source>Two</source><target>[Two]</target></segment>" +
                    "<segment><source>Three</source><target>[Three]</target></segment>" +
                    "</unit>"));
        }

        [Test]
        [TestCase("Value {10000} <x id=\"a\"/> and {10001}", "[Value {10000} <x id=\"a\" /> and {10001}]")]
        [TestCase("<x id=\"a\"/>{123456}<x id=\"b\"/>{1000000}", "[<x id=\"a\" />{123456}<x id=\"b\" />{1000000}]")]
        [TestCase("<x id=\"a\"/>{10001}<x id=\"b\"/>{10003}<x id=\"c\"/>{10007}", "[<x id=\"a\" />{10001}<x id=\"b\" />{10003}<x id=\"c\" />{10007}]")]
        [TestCase("{10002}{10001}{10000}<x id=\"a\"/>{010003}{10003", "[{10002}{10001}{10000}<x id=\"a\" />{010003}{10003]")]
        [TestCase("{1000000000000000000}<x id=\"a\"/>{99999999999999999999999999999999}", "[{1000000000000000000}<x id=\"a\" />{99999999999999999999999999999999}]")]
        public void ShouldNotReplaceTextThatLooksLikeAnInlineElementPlaceholder(string source, string expected)
        {
            string input =
                "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:1.2\" version=\"1.2\">" +
                "<file source-language=\"en\" target-language=\"de\" datatype=\"plaintext\" original=\"x\"><body>" +
                "<trans-unit id=\"1\"><source>" + source + "</source></trans-unit>" +
                "</body></file></xliff>";

            var processor = new XlfProcessor();
            processor.TransformString += (_, e) => e.Value = Brackets.Instance.Transform(e.Value);

            string transformed = Transform(processor, input);

            Assert.That(transformed, Does.Contain("<target>" + expected + "</target>"));
        }

        [Test]
        public void ShouldMirrorStringsContainingSurrogatePairs()
        {
            const string Input =
                "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:1.2\" version=\"1.2\">" +
                "<file source-language=\"en\" target-language=\"de\" datatype=\"plaintext\" original=\"x\"><body>" +
                "<trans-unit id=\"1\"><source>Hi \ud83d\ude00</source></trans-unit>" +
                "</body></file></xliff>";

            var processor = new XlfProcessor();
            processor.TransformString += (_, e) => e.Value = Mirror.Instance.Transform(e.Value);

            string transformed = Transform(processor, Input);

            Assert.That(transformed, Does.Contain("<target>\ud83d\ude00 iH</target>"));
        }

        private static string Transform(XlfProcessor processor, string xml)
        {
            using var inputStream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            using var outputStream = new MemoryStream();

            processor.Transform(inputStream, outputStream);

            return Encoding.UTF8.GetString(outputStream.ToArray());
        }

        private static void DeleteOutputFile()
        {
            if (File.Exists(OutputFileName))
            {
                File.Delete(OutputFileName);
                Assert.That(!File.Exists(OutputFileName));
            }
        }
    }
}

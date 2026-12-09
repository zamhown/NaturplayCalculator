using Naturplay.Handwriting;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Presentation.Handwriting;

namespace Naturplay.Handwriting.Evaluation;

/// <summary>Suites that read a formula the way the calculator does: the printed formula on
/// its page, with what is written beside it, into the formula it would store.</summary>
internal static class PageSuites
{
    private const double Size = 44;
    private static TexRenderResult Print(string source) => new TexLayoutEngine().Render(ExpressionPreview.Create(source, true).Formula.Latex, Size);
    // What a stored formula looks like on the page: two formulas are the same when this is.
    private static string Shown(string source) => ExpressionPreview.ToTex(source) ?? source;

    private static EvaluationCase Page(string name, string suite, string printed, string expected, Func<TexRenderResult?, Node?>? written = null)
    {
        HandwritingReading? reading = null;
        return new EvaluationCase(name, suite, () => new float[InkRaster.Size * InkRaster.Size], Shown(expected), "ei", true, (recognizer, _) =>
        {
            var layout = printed.Length == 0 ? null : Print(printed);
            var node = written?.Invoke(layout);
            RecognitionResult? last = null;
            reading = HandwritingReader.Read(new HandwritingPage { Layout = layout }, Array.Empty<InkStroke>(),
                (picture, request) => last = recognizer.Recognize(picture, request), node == null ? null : picture =>
                {
                    // Handwriting as tall as the print, from the right edge of the formula.
                    var box = layout == null ? new InkBounds(0, 0, 0, Size) : HandwritingPlacement.InkBox(layout);
                    var composer = new Composer { Picture = picture, H = Size * .62, Random = new Random(name.Aggregate(17, (seed, c) => seed * 31 + c)) };
                    node.Measure(composer);
                    node.Draw(composer, box.Right + Size * .12, box.CenterY);
                });
            var best = new RecognitionCandidate(reading.Success ? Shown(reading.Source) : "(not read) " + last?.Best.Latex, last?.Best.Confidence ?? 0);
            return new StoredReading(best, last);
        });
    }

    /// <summary>The printed formula alone: reading must give it back unchanged.</summary>
    public static IEnumerable<EvaluationCase> Printed()
    {
        int index = 0;
        foreach (string line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Resources", "expressions.txt")))
            if (line.Trim().Length > 0 && !line.StartsWith('#')) yield return Page($"t{index++:00}", "typeset", line.Trim(), line.Trim());
    }

    private static Node Hand(string text, double size = 1) => text.Length == 1 ? new Ink(text, size) : new Row(text.Select(c => (Node)new Ink(c.ToString(), size)).ToArray());

    /// <summary>A printed formula continued by hand, with real handwritten symbols.</summary>
    public static IEnumerable<EvaluationCase> Handwritten()
    {
        yield return Page("c01", "continued", "12+38", "12+38+7", _ => Hand("+7"));
        yield return Page("c02", "continued", "12+38", "12+38*29", _ => Hand("*29"));
        yield return Page("c03", "continued", "((1)/(2))", "((1)/(2))+((3)/(8))", _ => new Row(new Ink("+"), new Frac(Hand("3"), Hand("8"))));
        yield return Page("c04", "continued", "(1+2)", "(1+2)*9", _ => Hand("*9"));
        yield return Page("c05", "continued", "sin(30)", "sin(30)+2", _ => Hand("+2"));
        yield return Page("c06", "continued", "sqrt(2)", "sqrt(2)*(1+8)", _ => Hand("*(1+8)"));
        yield return Page("c07", "continued", "2*3", "2*3-((7)/(9))", _ => new Row(new Ink("-"), new Frac(Hand("7"), Hand("9"))));
        yield return Page("c08", "continued", "9.8", "9.8*12", _ => Hand("*12"));
        yield return Page("c09", "continued", "2 π", "2 π+30", _ => Hand("+30"));
        yield return Page("c10", "continued", "5!", "5!-20", _ => Hand("-20"));
        yield return Page("c11", "continued", "", "93+28", _ => Hand("93+28"));
        yield return Page("c12", "continued", "", "((32)/(89))", _ => new Frac(Hand("32"), Hand("89")));
    }

    private sealed class StoredReading : RecognitionResult
    {
        public StoredReading(RecognitionCandidate best, RecognitionResult? last) : base(new[] { best }, true, last?.EncodeMilliseconds ?? 0, last?.DecodeMilliseconds ?? 0) { }
    }
}

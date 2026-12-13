using System;
using System.Linq;
using Naturplay.Handwriting;
using Xunit;

namespace NaturplayCalculator.Tests;

// The picture the model is given: the drawing trimmed to its ink, scaled to fit a square of
// 448 pixels from the top left, and normalized the way the model was trained.
public sealed class InkRasterTests
{
    private const float White = (1 - 0.9545467f) / 0.15394445f, Black = (0 - 0.9545467f) / 0.15394445f;
    private static InkStroke Stroke(double width, params (double X, double Y)[] points) =>
        new(points.Select(p => new InkPoint(p.X, p.Y)).ToArray(), width);
    private static float At(float[] image, int x, int y) => image[y * InkRaster.Size + x];

    [Fact]
    public void AWideDrawingFillsTheWidthAndLeavesTheRestAsPadding()
    {
        var picture = new InkPicture();
        picture.Add(Stroke(4, (100, 50), (300, 50)));
        picture.Add(Stroke(4, (100, 90), (300, 90)));
        var image = InkRaster.Render(picture);
        Assert.Equal(InkRaster.Size * InkRaster.Size, image.Length);
        // 204 by 44 units of ink, scaled by 448 / 204: the strokes lie along the top and the bottom of the content.
        double scale = 448.0 / 204;
        int first = (int)(2 * scale), second = (int)(42 * scale), middle = (int)(22 * scale);
        Assert.Equal(Black, At(image, 224, first), 3);
        Assert.Equal(Black, At(image, 224, second), 3);
        Assert.Equal(White, At(image, 224, middle), 3);
        // Below the content the image is padding, which is zero after normalization.
        Assert.Equal(0f, At(image, 224, (int)(44 * scale) + 6));
        Assert.Equal(0f, At(image, 224, 440));
    }

    [Fact]
    public void ATallDrawingFillsTheHeight()
    {
        var picture = new InkPicture();
        picture.Add(Stroke(2, (10, 0), (10, 400)));
        picture.Add(Stroke(2, (60, 0), (60, 400)));
        var image = InkRaster.Render(picture);
        double scale = 448.0 / 402;
        Assert.Equal(Black, At(image, (int)(1 * scale), 224), 3);
        Assert.Equal(Black, At(image, (int)(51 * scale), 224), 3);
        Assert.Equal(White, At(image, (int)(26 * scale), 224), 3);
        Assert.Equal(0f, At(image, 300, 224));
    }

    [Fact]
    public void ThePenIsAsWideAsItWasDrawn()
    {
        var thin = new InkPicture(); thin.Add(Stroke(2, (0, 0), (200, 0))); thin.Add(Stroke(2, (0, 100), (200, 100)));
        var thick = new InkPicture(); thick.Add(Stroke(12, (0, 0), (200, 0))); thick.Add(Stroke(12, (0, 100), (200, 100)));
        int Dark(float[] image) => Enumerable.Range(0, InkRaster.Size).Count(y => At(image, 224, y) < (White + Black) / 2);
        int thinRows = Dark(InkRaster.Render(thin)), thickRows = Dark(InkRaster.Render(thick));
        Assert.InRange(thinRows, 6, 12);
        Assert.InRange(thickRows, 44, 56);
    }

    [Fact]
    public void ASingleDotIsNotBlownUpToFillThePicture()
    {
        var picture = new InkPicture();
        picture.Add(Stroke(3, (40, 40)));
        var image = InkRaster.Render(picture);
        int dark = image.Count(v => v < (White + Black) / 2);
        Assert.InRange(dark, 200, 448 * 448 / 20);
    }

    [Fact]
    public void APrintedSymbolIsDrawnInItsPlace()
    {
        // A mask that is dark in its left half, placed to the right of a stroke.
        var coverage = new byte[8 * 8];
        for (int y = 0; y < 8; y++) for (int x = 0; x < 4; x++) coverage[y * 8 + x] = 255;
        var picture = new InkPicture();
        picture.Add(Stroke(2, (0, 0), (0, 100)));
        picture.Add(new InkMask(coverage, 8, 8), new InkBounds(100, 0, 200, 100));
        var image = InkRaster.Render(picture);
        double scale = 448.0 / 201;
        Assert.Equal(Black, At(image, (int)(126 * scale), 224), 3);
        Assert.Equal(White, At(image, (int)(176 * scale), 224), 3);
        Assert.Equal(White, At(image, (int)(60 * scale), 224), 3);
    }

    [Fact]
    public void AnImageIsTrimmedToItsInkAndScaledTheSameWay()
    {
        // A black bar in the middle of a white page.
        var gray = Enumerable.Repeat((byte)255, 300 * 200).ToArray();
        for (int y = 90; y < 110; y++) for (int x = 50; x < 250; x++) gray[y * 300 + x] = 0;
        var image = InkRaster.Render(new GrayImage(gray, 300, 200));
        // The bar alone remains: 200 by 20, scaled to the full width.
        Assert.Equal(Black, At(image, 224, 20), 2);
        Assert.Equal(0f, At(image, 224, 60));
    }

    [Fact]
    public void AnEmptyPictureCannotBeRead()
    {
        Assert.Throws<ArgumentException>(() => InkRaster.Render(new InkPicture()));
        Assert.True(new InkPicture().IsEmpty);
    }
}

// The model writes LaTeX one token at a time. Only tokens that keep the text a formula the
// calculator can read are allowed, which removes whole classes of misreadings (a seven read
// as n, a zero as a degree sign).
public sealed class LatexGrammarTests
{
    private static bool Accepts(string text, string letters = "ei", bool whole = true)
    {
        var state = LatexGrammar.Start(letters);
        return state.TryAppend(text, out var next) && (!whole || next.CanEnd);
    }

    [Theory]
    [InlineData(@"\[\frac{1}{2}+ \frac{3}{8}\]")]
    [InlineData(@"9+\left(6\right)")]
    [InlineData(@"\sqrt[3]{8}+\sqrt{2}")]
    [InlineData(@"2^{30}")]
    [InlineData(@"3.14\times 2\div 7\cdot 9")]
    [InlineData(@"\sin(30)+\ln 2-\log 8")]
    [InlineData(@"50\%")]
    [InlineData(@"(2+3)!")]
    [InlineData(@"\left|1-5\right|+|2|")]
    [InlineData(@"2\pi e^{i}")]
    [InlineData(@"\frac{ \square}{ \square}+\sqrt{}")]
    // An unfinished parenthesis and a trailing sign are what a hand writes halfway.
    // A single digit or letter is an operand without braces.
    [InlineData(@"2^3+\frac12-\sqrt2")]
    [InlineData("9+(6")]
    [InlineData("12+38=")]
    [InlineData("2+")]
    public void AFormulaTheCalculatorReadsIsAccepted(string text) => Assert.True(Accepts(text), text);

    [Theory]
    [InlineData(@"\alpha")]
    [InlineData(@"x_{1}")]
    [InlineData(@"\frac{1}}")]
    [InlineData("7n")]
    [InlineData(@"0^{\circ}")]
    [InlineData(@"\overline{8}")]
    [InlineData(@"1+2\]")]
    [InlineData(@"\[1+2\]3")]
    [InlineData("2)")]
    [InlineData(@"\left[1\right]")]
    [InlineData(@"\mathrm{I}")]
    [InlineData("6||")]
    [InlineData("1=2")]
    [InlineData("=")]
    [InlineData("+!")]
    public void AnythingElseIsRefusedAsSoonAsItIsWritten(string text) => Assert.False(Accepts(text, whole: false), text);

    [Theory]
    [InlineData(@"\frac{1}{")]
    [InlineData(@"\frac{1}")]
    [InlineData(@"\fra")]
    [InlineData("2^")]
    [InlineData(@"\[1+2")]
    [InlineData(@"\sqrt[3]")]
    [InlineData(@"\left")]
    public void AnUnfinishedStructureCannotEndTheFormula(string text)
    {
        Assert.True(Accepts(text, whole: false), text);
        Assert.False(Accepts(text), text);
    }

    [Fact]
    public void TheTextMayArriveInAnyPieces()
    {
        foreach (var pieces in new[] { new[] { "\\", "frac", "{", "1", "}{", "2}" }, new[] { "\\fra", "c{1", "}", "{2", "}" }, new[] { "\\frac{1}{2}" } })
        {
            var state = LatexGrammar.Start("");
            foreach (string piece in pieces) Assert.True(state.TryAppend(piece, out state), piece);
            Assert.True(state.CanEnd);
        }
    }

    [Fact]
    public void OnlyTheLettersOfTheCurrentAlphabetAreVariables()
    {
        Assert.True(Accepts("2x+y", "xy"));
        Assert.False(Accepts("2x+y", "x", whole: false));
        Assert.False(Accepts("o", "ei", whole: false));
        // A function is a command, whatever the alphabet.
        Assert.True(Accepts(@"\cos 0", ""));
    }
}

public sealed class HandwritingRuntimeTests
{
    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "getenv")]
    private static extern IntPtr NativeVariable(string name);

    [Fact]
    public void TheRuntimeIsToldNotToReportBeforeItIsLoaded()
    {
        string nowhere = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(HandwritingRecognizer.IsSupported(new HandwritingModel(nowhere)));
        string told = OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("ORT_DISABLE_TELEMETRY")
            : System.Runtime.InteropServices.Marshal.PtrToStringUTF8(NativeVariable("ORT_DISABLE_TELEMETRY"));
        Assert.Equal("1", told);
    }
}

/// <summary>A test that reads handwriting with the real model. It is skipped where the model
/// cannot run: on a processor the runtime has no build for.</summary>
public sealed class ModelFactAttribute : FactAttribute
{
    public ModelFactAttribute() { if (!HandwritingRecognizer.IsSupported()) Skip = "The handwriting model cannot run on this machine."; }
}

public sealed class RecognizerFixture : IDisposable
{
    private readonly Lazy<HandwritingRecognizer> recognizer = new(() => new HandwritingRecognizer());
    public HandwritingRecognizer Recognizer => recognizer.Value;
    public void Dispose() { if (recognizer.IsValueCreated) recognizer.Value.Dispose(); }
}

public sealed class HandwritingRecognizerTests : IClassFixture<RecognizerFixture>
{
    private readonly RecognizerFixture fixture;
    public HandwritingRecognizerTests(RecognizerFixture fixture) { this.fixture = fixture; }

    private static InkStroke Line(params (double X, double Y)[] points) => new(points.Select(p => new InkPoint(p.X, p.Y)).ToArray(), 3);

    // Symbols made of straight strokes, 60 units tall, written from a left edge.
    private static void Seven(InkPicture picture, double x) => picture.Add(Line((x, 0), (x + 34, 0), (x + 12, 60)));
    private static void Four(InkPicture picture, double x) { picture.Add(Line((x + 26, 0), (x, 40), (x + 40, 40))); picture.Add(Line((x + 28, 14), (x + 28, 60))); }
    private static void Plus(InkPicture picture, double x) { picture.Add(Line((x, 32), (x + 30, 32))); picture.Add(Line((x + 15, 17), (x + 15, 47))); }
    private static void Minus(InkPicture picture, double x) => picture.Add(Line((x, 32), (x + 30, 32)));

    private static InkPicture SevenPlusFour()
    {
        var picture = new InkPicture();
        Seven(picture, 0); Plus(picture, 52); Four(picture, 100);
        return picture;
    }

    [ModelFact]
    public void TheModelBesideTheTestsIsThePublishedOne() => Assert.True(new HandwritingModel().Verify());

    [ModelFact]
    public void ADrawingIsReadIntoLatex()
    {
        var result = fixture.Recognizer.Recognize(SevenPlusFour());
        Assert.Equal("7+4", result.Best.Latex.Replace(" ", ""));
        Assert.True(result.Accepted);
        Assert.InRange(result.Best.Confidence, .2, 1);
        Assert.True(result.EncodeMilliseconds > 0 && result.DecodeMilliseconds > 0);
    }

    [ModelFact]
    public void AFractionIsReadWithItsTwoLevels()
    {
        var picture = new InkPicture();
        Seven(picture, 10); picture.Add(Line((0, 76), (60, 76))); Four(picture, 8); 
        // The four is written under the bar.
        var lowered = new InkPicture();
        foreach (var stroke in picture.Strokes.Take(2)) lowered.Add(stroke);
        foreach (var stroke in picture.Strokes.Skip(2)) lowered.Add(stroke.Transform(1, 0, 92));
        Assert.Equal(@"\frac{7}{4}", fixture.Recognizer.Recognize(lowered).Best.Latex.Replace(" ", ""));
    }

    [ModelFact]
    public void AReadingTheCallerRefusesGivesWayToTheNextOne()
    {
        string first = fixture.Recognizer.Recognize(SevenPlusFour()).Best.Latex;
        var result = fixture.Recognizer.Recognize(SevenPlusFour(), new RecognitionRequest { Accept = latex => latex != first });
        Assert.True(result.Accepted);
        Assert.NotEqual(first, result.Best.Latex);
        Assert.Contains(result.Candidates, candidate => candidate.Latex == first);
        // With nothing acceptable, the likeliest reading stays first and is marked as refused.
        var refused = fixture.Recognizer.Recognize(SevenPlusFour(), new RecognitionRequest { Accept = _ => false });
        Assert.False(refused.Accepted);
        Assert.Equal(first, refused.Best.Latex);
        Assert.True(refused.Candidates.Count > 1);
    }

    [ModelFact]
    public void ARecognitionThatIsNoLongerWantedStops()
    {
        using var cancelled = new System.Threading.CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => fixture.Recognizer.Recognize(SevenPlusFour(), null, cancelled.Token));
        // The recognizer is still usable afterwards.
        Assert.Equal("7+4", fixture.Recognizer.Recognize(SevenPlusFour()).Best.Latex.Replace(" ", ""));
    }

    [ModelFact]
    public void ReadingTheSamePictureAgainCostsTheTextOnly()
    {
        var picture = new InkPicture();
        Four(picture, 0); Minus(picture, 60); Seven(picture, 104); Plus(picture, 150); Four(picture, 196);
        var first = fixture.Recognizer.Recognize(picture);
        var again = fixture.Recognizer.Recognize(picture, new RecognitionRequest { Also = 2 });
        Assert.Equal(first.Best.Latex, again.Best.Latex);
        // Seeing the picture takes a few hundred milliseconds; finding it seen already, next to none.
        Assert.True(first.EncodeMilliseconds > 40, first.EncodeMilliseconds.ToString());
        Assert.True(again.EncodeMilliseconds < 20, again.EncodeMilliseconds.ToString());
    }

    [ModelFact]
    public void ASuperscriptThePlacesOfTheStrokesShowIsRead()
    {
        // A four, and a small seven raised beside it.
        var picture = new InkPicture();
        Four(picture, 0);
        picture.Add(Line((48, -16), (64, -16), (54, 12)));
        Assert.Equal(1, InkEvidence.Raised(picture));
        var result = fixture.Recognizer.Recognize(picture, new RecognitionRequest { Superscripts = InkEvidence.Raised(picture), Forbidden = InkEvidence.Unwritten(picture) });
        Assert.Contains('^', result.Best.Latex);
        Assert.StartsWith("4", result.Best.Latex.TrimStart());
    }

    [ModelFact]
    public void OnlyTheLettersAskedForAreRead()
    {
        // A minus sign and a seven: never a letter when no letter is a variable.
        var picture = new InkPicture();
        Minus(picture, 0); Seven(picture, 46);
        string latex = fixture.Recognizer.Recognize(picture, new RecognitionRequest { Letters = "" }).Best.Latex;
        Assert.DoesNotContain(latex, c => char.IsLetter(c));
    }

    [ModelFact]
    public void OtherReadingsAreGivenBesideTheChosenOne()
    {
        var result = fixture.Recognizer.Recognize(SevenPlusFour(), new RecognitionRequest { Also = 2 });
        Assert.True(result.Accepted);
        Assert.Equal("7+4", result.Best.Latex.Replace(" ", ""));
        // A drawing the model is sure of has no other reading worth offering; an unsure one has up to two.
        Assert.InRange(result.Candidates.Count, 1, 3);
        Assert.Equal(result.Candidates.Count, result.Candidates.Select(c => c.Latex).Distinct().Count());
        // Only readings the caller can use are offered.
        var usable = fixture.Recognizer.Recognize(SevenPlusFour(), new RecognitionRequest { Also = 2, Accept = latex => latex.Contains('7') });
        Assert.All(usable.Candidates, candidate => Assert.Contains('7', candidate.Latex));
    }

    [ModelFact]
    public void ASignThatIsForbiddenIsNeverWritten()
    {
        var picture = new InkPicture();
        Seven(picture, 0); Plus(picture, 52); Four(picture, 100);
        string latex = fixture.Recognizer.Recognize(picture, new RecognitionRequest { Forbidden = "+" }).Best.Latex;
        Assert.DoesNotContain('+', latex);
    }
}

public sealed class LatexGrammarForbiddenTests
{
    [Theory]
    [InlineData("8/0", "/")]
    [InlineData("6!", "!")]
    [InlineData("6.3", ".")]
    [InlineData("|2|", "|")]
    [InlineData("1+2=", "=")]
    [InlineData(@"6\div 2", "÷")]
    public void AForbiddenSignIsRefused(string text, string forbidden)
    {
        Assert.True(LatexGrammar.Start("ei").TryAppend(text, out _), text);
        // The space ends a command, so that a forbidden one is seen whole.
        Assert.False(LatexGrammar.Start("ei", forbidden).TryAppend(text + " ", out _), text);
    }
}

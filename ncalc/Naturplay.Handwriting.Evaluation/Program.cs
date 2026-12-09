// Measures how well and how fast handwriting is read.
//
//   fetch                   download the public handwriting into artifacts/handwriting-eval
//   run [suite ...]         public, composed, decimal, box, random, typeset, continued, blank (all by default)
//       --check             fail when a suite reads fewer formulas than Resources/baseline.json records
//       --unconstrained     let the model write any LaTeX, as it does without this package
//       --threads N         threads for one recognition (the recognizer chooses by default)
//       --affinity HEX      pin the process to processors; timing on unequal cores is otherwise unstable
//       --count N --seed N  size and seed of the random suite (300 and 7 by default)
//       --dump DIRECTORY    write the picture given to the model for every formula that was misread
//       --verbose           print every formula that was misread
using System.Diagnostics;
using System.Text.Json;
using Naturplay.Handwriting;
using Naturplay.Handwriting.Evaluation;

var names = args.Where(a => !a.StartsWith("--")).ToList();
string Option(string name, string fallback)
{
    int at = Array.IndexOf(args, "--" + name);
    if (at >= 0 && at + 1 < args.Length) { names.Remove(args[at + 1]); return args[at + 1]; }
    return fallback;
}
bool Flag(string name) => args.Contains("--" + name);
int threads = int.Parse(Option("threads", "0")), count = int.Parse(Option("count", "300")), seed = int.Parse(Option("seed", "7"));
string dump = Option("dump", ""), affinity = Option("affinity", "");
InkRaster.WidestPen = double.Parse(Option("widest-pen", "28"), System.Globalization.CultureInfo.InvariantCulture);
HandwritingRecognizer.RaiseScore = double.Parse(Option("raise-score", "0"), System.Globalization.CultureInfo.InvariantCulture);
HandwritingRecognizer.RaiseWithSymbolScore = double.Parse(Option("raise-symbol-score", "0"), System.Globalization.CultureInfo.InvariantCulture);
HandwritingRecognizer.RaiseTries = int.Parse(Option("raise-tries", "6"));
if (affinity.Length > 0 && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
    Process.GetCurrentProcess().ProcessorAffinity = (IntPtr)Convert.ToInt64(affinity, 16);
string command = names.Count > 0 ? names[0] : "run";
var chosen = names.Skip(1).ToHashSet();

if (command == "fetch") { await PublicData.Fetch(); return 0; }
if (command == "trace")
{
    // trace <scene>: every step of reading one composed formula.
    GlyphBank.Build((await PublicData.Load("handwrite-train.parquet")).Concat(await PublicData.Load("handwrite-test.parquet")));
    var scene = Scenes.Fixed().Concat(Scenes.Random(count, seed)).First(s => s.Name == names[1]);
    using var tracer = new HandwritingRecognizer();
    Console.WriteLine("want " + scene.Expected);
    var traced = scene.Compose();
    Console.WriteLine("got  " + tracer.Recognize(InkRaster.Render(traced), new RecognitionRequest
    {
        Letters = scene.Letters, Constrain = !Flag("unconstrained"), Trace = Console.WriteLine,
        Forbidden = Flag("no-evidence") ? "" : InkEvidence.Unwritten(traced), Superscripts = Flag("no-evidence") ? 0 : InkEvidence.Raised(traced)
    }).Best.Latex);
    return 0;
}
if (command == "evidence")
{
    // evidence <scene> [png]: what the marks of one composed formula show, and its picture.
    GlyphBank.Build((await PublicData.Load("handwrite-train.parquet")).Concat(await PublicData.Load("handwrite-test.parquet")));
    var scene = Scenes.Fixed().Concat(Scenes.Random(count, seed)).First(s => s.Name == names[1]);
    var marks = scene.Compose();
    InkEvidence.Trace = Console.WriteLine;
    Console.WriteLine($"want {scene.Expected}\nunwritten {InkEvidence.Unwritten(marks)}\nraised {InkEvidence.Raised(marks)}");
    if (names.Count > 2) File.WriteAllBytes(names[2], Png.EncodeModelInput(InkRaster.Render(marks)));
    var b = marks.Bounds;
    Console.WriteLine($"bounds {b.Left:0},{b.Top:0} {b.Width:0}x{b.Height:0}; scale to picture {Math.Min(448 / b.Width, 448 / b.Height):0.00}");
    return 0;
}
if (command == "raised")
{
    // raised: how the superscripts the marks show compare with those of the formula, over the composed suites.
    GlyphBank.Build((await PublicData.Load("handwrite-train.parquet")).Concat(await PublicData.Load("handwrite-test.parquet")));
    int same = 0, fewer = 0, more = 0;
    foreach (var scene in Scenes.Fixed().Concat(Scenes.Random(count, seed)))
    {
        int shown = InkEvidence.Raised(scene.Compose()), written = scene.Expected.Count(c => c == '^');
        if (shown == written) same++; else if (shown < written) fewer++; else { more++; Console.WriteLine($"{scene.Name}: {shown} shown, {written} written  {scene.Expected}"); }
    }
    Console.WriteLine($"the same {same}, fewer shown {fewer}, more shown {more}");
    return 0;
}
if (command != "run") { Console.Error.WriteLine("Unknown command: " + command); return 2; }
if (!HandwritingRecognizer.IsSupported()) { Console.Error.WriteLine("The handwriting model cannot run here."); return 2; }

var cases = new List<EvaluationCase>();
bool Wanted(string suite) => chosen.Count == 0 || chosen.Contains(suite);
if (PublicData.IsAvailable)
{
    var test = await PublicData.Load("handwrite-test.parquet");
    if (Wanted("public"))
        // The bare model on real handwriting: these formulas use letters and signs no calculator reads.
        cases.AddRange(test.Select((sample, i) => new EvaluationCase($"p{i:00}", "public", () => InkRaster.Render(Png.Decode(sample.Png)), sample.Label, "", false)));
    if (new[] { "composed", "decimal", "box", "random", "continued", "blank" }.Any(Wanted))
    {
        GlyphBank.Build((await PublicData.Load("handwrite-train.parquet")).Concat(test));
        Console.WriteLine("handwritten symbols: " + GlyphBank.Summary);
        foreach (var scene in Scenes.Fixed().Concat(Scenes.Random(count, seed)).Where(scene => Wanted(scene.Suite)))
            cases.Add(new EvaluationCase(scene.Name, scene.Suite, () => InkRaster.Render(scene.Compose()), scene.Expected, scene.Letters, !Flag("unconstrained")) { Picture = scene.Compose });
        cases.AddRange(PageSuites.Handwritten().Where(c => Wanted(c.Suite)));
    }
}
else Console.WriteLine("The public handwriting is not downloaded (run 'fetch'): only the suites that need none are run.");
cases.AddRange(PageSuites.Printed().Where(c => Wanted(c.Suite)));
if (cases.Count == 0) { Console.Error.WriteLine("Nothing to run."); return 2; }

var load = Stopwatch.StartNew();
using var recognizer = new HandwritingRecognizer(null, new HandwritingOptions { Threads = threads });
recognizer.Warm();
Console.WriteLine($"model loaded and warmed in {load.ElapsedMilliseconds} ms");

var score = new SortedDictionary<string, (int Right, int All)>(StringComparer.Ordinal);
var time = new Dictionary<string, (double Encode, double Decode, int Count)>();
void Count(string key, bool right) { score.TryGetValue(key, out var s); score[key] = (s.Right + (right ? 1 : 0), s.All + 1); }
if (dump.Length > 0) Directory.CreateDirectory(dump);
foreach (var item in cases)
{
    // The shapes and places of the marks are evidence too, as in the calculator: unless told to look at the picture alone.
    var picture = item.Constrain && !Flag("no-evidence") ? item.Picture?.Invoke() : null;
    var image = picture != null ? InkRaster.Render(picture) : item.Image();
    var result = item.Read != null ? item.Read(recognizer, image)
        : recognizer.Recognize(image, new RecognitionRequest
        {
            Letters = item.Letters, Constrain = item.Constrain,
            Forbidden = picture == null || Flag("no-signs") ? "" : InkEvidence.Unwritten(picture),
            Superscripts = picture == null || Flag("no-raised") ? 0 : InkEvidence.Raised(picture)
        });
    string got = item.Read != null ? result.Best.Latex : Latex.Normalize(result.Best.Latex), want = item.Read != null ? item.Expected : Latex.Normalize(item.Expected);
    bool right = got == want;
    Count(item.Suite, right);
    if (item.Suite == "random")
    {
        int symbols = Latex.Symbols(item.Expected);
        Count("random, " + (symbols <= 6 ? " 1-6 symbols" : symbols <= 12 ? " 7-12 symbols" : symbols <= 20 ? "13-20 symbols" : "21+ symbols"), right);
    }
    time.TryGetValue(item.Suite, out var t);
    time[item.Suite] = (t.Encode + result.EncodeMilliseconds, t.Decode + result.DecodeMilliseconds, t.Count + 1);
    if (right) continue;
    if (Flag("verbose")) Console.WriteLine($"{item.Name} {item.Suite}\n   want {want}\n   got  {got}");
    if (dump.Length > 0) File.WriteAllBytes(Path.Combine(dump, item.Name + ".png"), Png.EncodeModelInput(image));
}

Console.WriteLine();
foreach (var (key, (right, all)) in score)
{
    string timing = time.TryGetValue(key, out var t) ? $"   {(t.Encode + t.Decode) / t.Count,6:0} ms each (picture {t.Encode / t.Count:0} + text {t.Decode / t.Count:0})" : "";
    Console.WriteLine($"{key,-24} {right,4}/{all,-4} {100.0 * right / all,5:0.0}%{timing}");
}
Console.WriteLine($"peak memory {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MB");

if (!Flag("check")) return 0;
// The suites must not read fewer formulas than the recorded baseline.
using var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "baseline.json")));
int failures = 0;
foreach (var entry in baseline.RootElement.GetProperty("atLeast").EnumerateObject())
{
    if (!score.TryGetValue(entry.Name, out var s)) continue;
    if (s.Right >= entry.Value.GetInt32()) continue;
    Console.Error.WriteLine($"{entry.Name}: {s.Right} read, the baseline is {entry.Value.GetInt32()}");
    failures++;
}
Console.WriteLine(failures == 0 ? "no suite fell below its baseline" : "below the baseline");
return failures == 0 ? 0 : 1;

/// <summary>One formula to read. <see cref="Read"/>, when set, reads it the way the
/// calculator does and gives the source it would store; otherwise the LaTeX is compared.</summary>
internal sealed record EvaluationCase(string Name, string Suite, Func<float[]> Image, string Expected, string Letters, bool Constrain,
    Func<HandwritingRecognizer, float[], RecognitionResult>? Read = null)
{
    /// <summary>The marks of the formula, where they are known apart from the picture.</summary>
    public Func<InkPicture>? Picture { get; init; }
}

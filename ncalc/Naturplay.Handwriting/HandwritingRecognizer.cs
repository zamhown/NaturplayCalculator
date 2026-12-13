using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.ML.OnnxRuntime;

namespace Naturplay.Handwriting;

/// <summary>The files of the model, as build/Naturplay.Handwriting.Model.targets places them.</summary>
public sealed class HandwritingModel
{
    public const string EncoderFile = "encoder.onnx", DecoderFile = "decoder.onnx", VocabularyFile = "tokenizer.json";

    /// <summary>The SHA-256 of each file as published (see Model/MODEL.md).</summary>
    public static IReadOnlyDictionary<string, string> Sha256 { get; } = new Dictionary<string, string>
    {
        [EncoderFile] = "f6757c000c4cda7f6286a999193446b6618735e97cf2b46b8e0d62e51cfc71a8",
        [DecoderFile] = "2590040b23aa50e76af8ad6c211edd34c1ed47439e31fd7b4ff935051b2efcac",
        [VocabularyFile] = "ec4ca954798a092faf6fefcfa47fb5f85d76cdf6ab170b624ae1a683d53dae14"
    };

    /// <summary>The Handwriting folder beside the executable.</summary>
    public static string DefaultDirectory => Path.Combine(AppContext.BaseDirectory, "Handwriting");

    public HandwritingModel(string? directory = null) { Directory = directory ?? DefaultDirectory; }
    public string Directory { get; }
    public string PathOf(string file) => Path.Combine(Directory, file);
    public bool IsPresent => Sha256.Keys.All(file => File.Exists(PathOf(file)));

    /// <summary>Whether every file is the published one. Reads all of them: for tests and tools.</summary>
    public bool Verify()
    {
        foreach (var (file, expected) in Sha256)
        {
            if (!File.Exists(PathOf(file))) return false;
            using var stream = File.OpenRead(PathOf(file));
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}

public sealed class HandwritingOptions
{
    /// <summary>Threads for one recognition. Zero chooses: half the processors, four at most.
    /// The default of the runtime, every core, is slower on processors with unequal cores.</summary>
    public int Threads { get; init; }
}

public sealed class RecognitionRequest
{
    /// <summary>The letters that may stand as variables or constants.</summary>
    public string Letters { get; init; } = "ei";
    /// <summary>Whether a reading is usable. When the first is not, the readings that differ
    /// from it where the model was least sure are tried in turn.</summary>
    public Func<string, bool>? Accept { get; init; }
    /// <summary>How many other readings are tried at most.</summary>
    public int Alternatives { get; init; } = 3;
    public int MaxTokens { get; init; } = 160;
    /// <summary>Whether the text is held to what the calculator reads. Off for measuring the bare model.</summary>
    public bool Constrain { get; init; } = true;
    /// <summary>Signs that may not be written; see <see cref="LatexGrammar.Start"/>.</summary>
    public string Forbidden { get; init; } = "";
    /// <summary>How many other readings to give beside the chosen one, for the writer to pick from.</summary>
    public int Also { get; init; }
    /// <summary>How many superscripts the places of the strokes show (see <see cref="InkEvidence.Raised"/>).
    /// A reading with fewer took one for a digit of the row, or missed it: the superscript is
    /// then put where the model itself thought of one.</summary>
    public int Superscripts { get; init; }
    /// <summary>Receives, for every step, the token taken and the likelier ones that were refused.</summary>
    internal Action<string>? Trace { get; init; }
}

/// <param name="Latex">The formula, without the display brackets the model writes around it.</param>
/// <param name="Confidence">How sure the model was of its least sure token, from 0 to 1.</param>
public sealed record RecognitionCandidate(string Latex, double Confidence);

public class RecognitionResult
{
    protected internal RecognitionResult(IReadOnlyList<RecognitionCandidate> candidates, bool accepted, double encode, double decode)
    { Candidates = candidates; Accepted = accepted; EncodeMilliseconds = encode; DecodeMilliseconds = decode; }
    /// <summary>The readings, the chosen one first.</summary>
    public IReadOnlyList<RecognitionCandidate> Candidates { get; }
    public RecognitionCandidate Best => Candidates[0];
    /// <summary>False when no reading passed <see cref="RecognitionRequest.Accept"/>.</summary>
    public bool Accepted { get; }
    public double EncodeMilliseconds { get; }
    public double DecodeMilliseconds { get; }
}

/// <summary>Reads handwritten mathematics into LaTeX with the TexTeller 3 model, on the
/// processor of this device. Loading takes about a second and several hundred megabytes;
/// create one when handwriting begins and dispose of it afterwards. One recognition runs
/// at a time.</summary>
public sealed class HandwritingRecognizer : IDisposable
{
    private const string TelemetrySwitch = "ORT_DISABLE_TELEMETRY";
    [DllImport("libc", EntryPoint = "setenv")] private static extern int SetNativeVariable(IntPtr name, IntPtr value, int overwrite);
    [DllImport("ucrtbase.dll", EntryPoint = "_putenv_s", CallingConvention = CallingConvention.Cdecl)] private static extern int SetRuntimeLibraryVariable(IntPtr name, IntPtr value);
    private static readonly bool silent;

    static HandwritingRecognizer()
    {
        Environment.SetEnvironmentVariable(TelemetrySwitch, "1");
        IntPtr name = Marshal.StringToCoTaskMemUTF8(TelemetrySwitch), value = Marshal.StringToCoTaskMemUTF8("1");
        try
        {
            if (OperatingSystem.IsWindows()) { SetRuntimeLibraryVariable(name, value); silent = true; }
            else silent = SetNativeVariable(name, value, 1) == 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { silent = OperatingSystem.IsWindows(); }
        finally { Marshal.FreeCoTaskMem(name); Marshal.FreeCoTaskMem(value); }
    }

    private static readonly Lazy<bool> runtime = new(() =>
    {
        // The native library exists for 64-bit Windows, Linux and Apple silicon only.
        if (!silent) return false;
        try { OrtEnv.Instance(); return true; }
        catch (Exception ex) when (ex is DllNotFoundException or TypeInitializationException or EntryPointNotFoundException
            or BadImageFormatException or OnnxRuntimeException) { return false; }
    });

    /// <summary>Whether handwriting can be read here: the model is installed and the runtime loads.</summary>
    public static bool IsSupported(HandwritingModel? model = null) => (model ?? new HandwritingModel()).IsPresent && runtime.Value;

    private readonly InferenceSession encoder, decoder;
    private readonly string?[] tokens;
    private readonly int start, end;
    private readonly string[] encoderInputs, encoderOutputs, decoderInputs, decoderOutputs;
    private readonly int[] presentOf;
    private readonly int logits;
    // The tokens that begin a superscript, the bare one among them, and the tokens that are numbers.
    private readonly int[] caretTokens;
    private readonly int bareCaret;
    private readonly Dictionary<string, int> numberTokens = new();
    private readonly OrtValue[] empty;
    private readonly long[] inputId = new long[1];
    private readonly bool[] useCache = new bool[1];
    private readonly OrtValue inputIdValue, useCacheValue;
    private readonly object gate = new();
    private bool disposed;
    private float[]? lastImage;
    private IDisposableReadOnlyCollection<OrtValue>? lastEncoded;

    public HandwritingRecognizer(HandwritingModel? model = null, HandwritingOptions? options = null)
    {
        model ??= new HandwritingModel();
        if (!model.IsPresent) throw new FileNotFoundException("The handwriting model is not installed.", model.PathOf(HandwritingModel.EncoderFile));
        if (!silent) throw new PlatformNotSupportedException("The runtime of the model cannot be kept from reporting here.");
        (tokens, start, end) = ReadVocabulary(model.PathOf(HandwritingModel.VocabularyFile));
        caretTokens = Enumerable.Range(0, tokens.Length).Where(i => tokens[i] is { } text && text.TrimStart().StartsWith('^')).ToArray();
        bareCaret = Array.IndexOf(tokens, "^");
        for (int i = 0; i < tokens.Length; i++)
            if (tokens[i] is { } text && text.TrimStart() is { Length: > 0 } digits && digits.Length >= text.Length - 1 && digits.All(char.IsAsciiDigit)) numberTokens[text] = i;
        int threads = options?.Threads > 0 ? options.Threads : Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        using var session = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL, IntraOpNumThreads = threads, InterOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
        };
        encoder = new InferenceSession(model.PathOf(HandwritingModel.EncoderFile), session);
        decoder = new InferenceSession(model.PathOf(HandwritingModel.DecoderFile), session);
        encoderInputs = encoder.InputMetadata.Keys.ToArray(); encoderOutputs = encoder.OutputMetadata.Keys.Take(1).ToArray();
        decoderInputs = decoder.InputMetadata.Keys.ToArray(); decoderOutputs = decoder.OutputMetadata.Keys.ToArray();
        logits = Array.IndexOf(decoderOutputs, "logits");
        if (logits < 0 || Array.IndexOf(decoderInputs, "use_cache_branch") < 0) throw new InvalidDataException("The decoder is not a merged decoder with a cache.");
        // Each cached tensor of a step is the input of the next under a matching name.
        presentOf = new int[decoderInputs.Length]; empty = new OrtValue[decoderInputs.Length];
        for (int i = 0; i < decoderInputs.Length; i++)
        {
            presentOf[i] = -1;
            if (!decoderInputs[i].StartsWith("past_key_values.", StringComparison.Ordinal)) continue;
            presentOf[i] = Array.IndexOf(decoderOutputs, "present" + decoderInputs[i]["past_key_values".Length..]);
            if (presentOf[i] < 0) throw new InvalidDataException("The decoder does not return " + decoderInputs[i] + ".");
            var shape = decoder.InputMetadata[decoderInputs[i]].Dimensions;
            // The first step has no past: the model takes a placeholder of one zero position.
            empty[i] = OrtValue.CreateTensorValueFromMemory(new float[shape[1] * shape[3]], new long[] { 1, shape[1], 1, shape[3] });
        }
        inputIdValue = OrtValue.CreateTensorValueFromMemory(inputId, new long[] { 1, 1 });
        useCacheValue = OrtValue.CreateTensorValueFromMemory(useCache, new long[] { 1 });
    }

    private static (string?[] Tokens, int Start, int End) ReadVocabulary(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var vocabulary = document.RootElement.GetProperty("model").GetProperty("vocab");
        var entries = new List<(int Id, string Text)>();
        foreach (var entry in vocabulary.EnumerateObject()) entries.Add((entry.Value.GetInt32(), entry.Name));
        var tokens = new string?[entries.Max(e => e.Id) + 1];
        int start = -1, end = -1;
        foreach (var (id, text) in entries)
        {
            if (text == "<s>") start = id; else if (text == "</s>") end = id;
            // Byte-level pieces: Ġ is a space and Ċ a line break. A piece with any other
            // character outside ASCII, or a marker in angle brackets, is never part of a formula.
            string plain = text.Replace('Ġ', ' ').Replace('Ċ', '\n');
            tokens[id] = plain.Length > 0 && plain.All(c => c < 0x7F) && !(plain.StartsWith('<') && plain.EndsWith('>') && plain.Length > 2) ? plain : null;
        }
        if (start < 0 || end < 0) throw new InvalidDataException("The vocabulary has no start or end marker.");
        return (tokens, start, end);
    }

    /// <summary>Runs the model once on an empty page, so that the first real recognition
    /// does not pay for the first run.</summary>
    public void Warm()
    {
        var blank = new float[InkRaster.Size * InkRaster.Size];
        Recognize(blank, new RecognitionRequest { MaxTokens = 2, Alternatives = 0 });
    }

    public RecognitionResult Recognize(InkPicture picture, RecognitionRequest? request = null, CancellationToken cancellation = default) =>
        Recognize(InkRaster.Render(picture), request, cancellation);

    /// <param name="image">A picture from <see cref="InkRaster"/>.</param>
    public RecognitionResult Recognize(float[] image, RecognitionRequest? request = null, CancellationToken cancellation = default)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (image.Length != InkRaster.Size * InkRaster.Size) throw new ArgumentException("The picture has the size of the model's input.", nameof(image));
        request ??= new RecognitionRequest();
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            cancellation.ThrowIfCancellationRequested();
            using var run = new RunOptions();
            // A recognition that is no longer wanted stops inside the model, not after it.
            using var stop = cancellation.Register(() => { try { run.Terminate = true; } catch (ObjectDisposedException) { } });
            try
            {
                var watch = Stopwatch.StartNew();
                // The picture that was read last stays encoded: reading it again, for other
                // readings of it, costs the text only.
                if (lastEncoded == null || lastImage == null || !image.AsSpan().SequenceEqual(lastImage))
                {
                    using var pixels = OrtValue.CreateTensorValueFromMemory(image, new long[] { 1, 1, InkRaster.Size, InkRaster.Size });
                    var fresh = encoder.Run(run, encoderInputs, new[] { pixels }, encoderOutputs);
                    lastEncoded?.Dispose(); lastEncoded = fresh; lastImage = (float[])image.Clone();
                }
                var encoded = lastEncoded;
                double encode = watch.Elapsed.TotalMilliseconds; watch.Restart();
                var carets = request.Constrain && request.Superscripts > 0 ? new List<(int[] Forced, double Score)>() : null;
                var first = Decode(run, encoded[0], request, Array.Empty<int>(), out var steps, out int cut, carets, cancellation);
                // An equals sign ends a formula. One after which the model meant to go on was a
                // minus sign beside a fraction bar: it is read as the model's next choice instead.
                for (int attempt = 0; attempt < 2 && cut >= 0 && steps[cut].Other >= 0; attempt++)
                {
                    carets?.Clear();
                    first = Decode(run, encoded[0], request, steps.Take(cut).Select(s => s.Token).Append(steps[cut].Other).ToArray(), out steps, out cut, carets, cancellation);
                }
                var candidates = new List<RecognitionCandidate> { first };
                bool accepted = request.Accept == null || request.Accept(first.Latex);
                if (carets != null && request.Superscripts > Superscripts(first.Latex) && Raise(run, encoded[0], request, first, carets, cancellation) is { } raised)
                { candidates.Insert(0, raised); accepted = true; }
                if (!accepted)
                    // Where the model hesitated most, its second choice is the likeliest other reading.
                    foreach (var fork in steps.Where(s => s.Other >= 0).OrderByDescending(s => s.OtherProbability).Take(Math.Max(0, request.Alternatives)))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        var forced = steps.Take(fork.Index).Select(s => s.Token).Append(fork.Other).ToArray();
                        var other = Decode(run, encoded[0], request, forced, out _, out _, null, cancellation);
                        if (candidates.Any(c => c.Latex == other.Latex)) continue;
                        if (request.Accept!(other.Latex)) { candidates.Insert(0, other); accepted = true; break; }
                        candidates.Add(other);
                    }
                // Other readings for the writer to pick from: the model's second choices where
                // it hesitated most, each read on to the end.
                if (accepted && request.Also > 0)
                {
                    int tried = 0;
                    foreach (var fork in steps.Where(s => s.Other >= 0 && s.OtherProbability >= .02).OrderByDescending(s => s.OtherProbability))
                    {
                        if (candidates.Count > request.Also || tried++ >= request.Also + 2) break;
                        cancellation.ThrowIfCancellationRequested();
                        var other = Decode(run, encoded[0], request, steps.Take(fork.Index).Select(s => s.Token).Append(fork.Other).ToArray(), out _, out _, null, cancellation);
                        if (other.Latex.Length == 0 || candidates.Any(c => c.Latex == other.Latex) || request.Accept != null && !request.Accept(other.Latex)) continue;
                        candidates.Add(other);
                    }
                }
                return new RecognitionResult(candidates, accepted, encode, watch.Elapsed.TotalMilliseconds);
            }
            catch (OnnxRuntimeException) when (cancellation.IsCancellationRequested) { throw new OperationCanceledException(cancellation); }
        }
    }

    private readonly record struct Step(int Index, int Token, int Other, double OtherProbability);

    // How sure the model must have been of a superscript for it to be put in: where the
    // symbols stay the same and one is only raised, and where a symbol comes with it. On the
    // formulas of the evaluation the places of the strokes were never wrong about a
    // superscript, and asking nothing of the model read the most of them: both are zero.
    internal static double RaiseScore = 0, RaiseWithSymbolScore = 0;
    internal static int RaiseTries = 6;

    private static int Superscripts(string latex) => latex.Count(c => c == '^');
    private static string Symbols(string latex) => string.Concat(latex.Where(c => c != '^' && c != '{' && c != '}' && !char.IsWhiteSpace(c)));

    // The places of the strokes show a superscript that the reading lacks: it was read as a
    // digit of the row, or missed. It is put where the model itself thought of one most,
    // and taken when the other symbols stay as they were read.
    private RecognitionCandidate? Raise(RunOptions run, OrtValue hidden, RecognitionRequest request, RecognitionCandidate first,
        List<(int[] Forced, double Score)> carets, CancellationToken cancellation)
    {
        string plain = Symbols(first.Latex);
        foreach (var (forced, score) in carets.Where(c => c.Score >= RaiseScore).OrderByDescending(c => c.Score).Take(RaiseTries))
        {
            cancellation.ThrowIfCancellationRequested();
            var other = Decode(run, hidden, request, forced, out _, out _, null, cancellation);
            request.Trace?.Invoke($"raise {score:0.0000} after [{string.Concat(forced.Select(t => tokens[t]))}] gives {other.Latex}");
            if (Superscripts(other.Latex) <= Superscripts(first.Latex) || request.Accept != null && !request.Accept(other.Latex)) continue;
            string symbols = Symbols(other.Latex);
            if (symbols == plain) return other;
            // A superscript that was missed altogether brings its symbol with it.
            int at = 0;
            foreach (char symbol in plain) { at = symbols.IndexOf(symbol, at) + 1; if (at == 0) break; }
            if (at > 0 && score >= RaiseWithSymbolScore && symbols.Length <= plain.Length + 2) return other;
        }
        return null;
    }

    // Greedy decoding. The attention keys and values of earlier steps stay inside the
    // runtime and are handed back as they are, so each step computes one position only.
    private RecognitionCandidate Decode(RunOptions run, OrtValue hidden, RecognitionRequest request, int[] forced, out List<Step> steps, out int cut,
        List<(int[] Forced, double Score)>? carets, CancellationToken cancellation)
    {
        steps = new List<Step>(); cut = -1;
        var text = new StringBuilder();
        var grammar = LatexGrammar.Start(request.Letters, request.Forbidden);
        double confidence = 1;
        var inputs = new OrtValue[decoderInputs.Length];
        IDisposableReadOnlyCollection<OrtValue>? initial = null, previous = null;
        try
        {
            int token = start; bool awaitsEnd = false;
            Span<int> refused = stackalloc int[48];
            for (int index = 0; index < request.MaxTokens; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                inputId[0] = token; useCache[0] = index > 0;
                for (int i = 0; i < inputs.Length; i++)
                    inputs[i] = decoderInputs[i] switch
                    {
                        "input_ids" => inputIdValue,
                        "encoder_hidden_states" => hidden,
                        "use_cache_branch" => useCacheValue,
                        // What attends to the picture is computed once, in the first step.
                        _ => index == 0 ? empty[i] : decoderInputs[i].Contains(".encoder.", StringComparison.Ordinal) ? initial![presentOf[i]] : previous![presentOf[i]]
                    };
                var output = decoder.Run(run, decoderInputs, inputs, decoderOutputs);
                if (previous != null && !ReferenceEquals(previous, initial)) previous.Dispose();
                previous = output; initial ??= output;
                // The scores of the newest position, one for every token the model knows.
                var scores = output[logits].GetTensorDataAsSpan<float>();
                scores = scores[^(int)output[logits].GetTensorTypeAndShape().Shape[^1]..];
                if (awaitsEnd)
                {
                    // After an equals sign the model should have nothing more to write.
                    int favourite = 0;
                    for (int i = 1; i < scores.Length; i++) if (scores[i] > scores[favourite]) favourite = i;
                    string? wanted = favourite < tokens.Length ? tokens[favourite]?.Trim() : null;
                    if (favourite != end && wanted is not (@"\]" or "]" or "")) cut = steps.Count - 1;
                }
                int chosen = -1, other = -1; double chosenProbability = 0, otherProbability = 0;
                var next = grammar;
                if (index < forced.Length)
                {
                    chosen = forced[index]; chosenProbability = Probability(scores, chosen);
                    if (chosen != end && request.Constrain && !grammar.TryAppend(tokens[chosen]!, out next)) chosen = -1;
                }
                // The likeliest token that keeps the text a formula, and the one after it.
                int refusals = 0;
                while (chosen < 0 || other < 0)
                {
                    int best = -1;
                    for (int i = 0; i < scores.Length; i++)
                        if (i != chosen && (best < 0 || scores[i] > scores[best]) && (refusals == 0 || refused[..refusals].IndexOf(i) < 0)) best = i;
                    if (best < 0) break;
                    var after = grammar;
                    bool allowed = best == end ? !request.Constrain || grammar.CanEnd
                        : best < tokens.Length && tokens[best] != null && (!request.Constrain || grammar.TryAppend(tokens[best]!, out after));
                    if (!allowed) { if (refusals == refused.Length) break; refused[refusals++] = best; }
                    else if (chosen < 0) { chosen = best; chosenProbability = Probability(scores, best); next = after; }
                    else { other = best; otherProbability = Probability(scores, best); }
                }
                if (request.Trace != null)
                {
                    var refusedText = new List<string>();
                    for (int i = 0; i < refusals; i++) refusedText.Add(refused[i] < tokens.Length && tokens[refused[i]] != null ? "[" + tokens[refused[i]] + "]" : "#" + refused[i]);
                    request.Trace($"{index,3} [{(chosen < 0 ? "none" : chosen == end ? "END" : tokens[chosen])}] {chosenProbability:0.00}  refused: {string.Join(" ", refusedText)}");
                }
                // Where a superscript could begin instead: before this token, or within a number of several digits.
                if (carets != null)
                {
                    int caret = -1;
                    foreach (int candidate in caretTokens)
                        if (candidate != chosen && (caret < 0 || scores[candidate] > scores[caret]) && grammar.TryAppend(tokens[candidate]!, out _)) caret = candidate;
                    var written = steps.Select(s => s.Token).ToArray();
                    if (caret >= 0) carets.Add((written.Append(caret).ToArray(), Probability(scores, caret)));
                    if (chosen >= 0 && chosen != end && bareCaret >= 0 && tokens[chosen]!.TrimStart() is { Length: > 1 } digits && digits.All(char.IsAsciiDigit))
                    {
                        string lead = tokens[chosen]![..(tokens[chosen]!.Length - digits.Length)];
                        for (int length = 1; length < digits.Length; length++)
                            if ((numberTokens.TryGetValue(lead + digits[..length], out int part) || numberTokens.TryGetValue(digits[..length], out part))
                                && grammar.TryAppend(tokens[part]!, out _))
                                carets.Add((written.Append(part).Append(bareCaret).ToArray(), Probability(scores, part)));
                    }
                }
                // Nothing fits: the formula ends where it stands.
                if (chosen < 0 || chosen == end) break;
                confidence = Math.Min(confidence, chosenProbability);
                steps.Add(new Step(index, chosen, index < forced.Length ? -1 : other, otherProbability));
                text.Append(tokens[chosen]); grammar = next; token = chosen;
                awaitsEnd = request.Constrain && tokens[chosen]!.Contains('=');
            }
        }
        finally
        {
            if (previous != null && !ReferenceEquals(previous, initial)) previous.Dispose();
            initial?.Dispose();
        }
        return new RecognitionCandidate(Clean(text.ToString()), confidence);
    }

    private static double Probability(ReadOnlySpan<float> scores, int token)
    {
        float highest = float.MinValue;
        foreach (float score in scores) if (score > highest) highest = score;
        double total = 0;
        foreach (float score in scores) total += Math.Exp(score - highest);
        return Math.Exp(scores[token] - highest) / total;
    }

    // The model writes display brackets around its answer; they are not part of the formula.
    private static string Clean(string text)
    {
        text = text.Trim();
        if (text.StartsWith(@"\[", StringComparison.Ordinal)) text = text[2..];
        if (text.EndsWith(@"\]", StringComparison.Ordinal)) text = text[..^2];
        return text.Trim();
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            inputIdValue.Dispose(); useCacheValue.Dispose();
            foreach (var value in empty) value?.Dispose();
            lastEncoded?.Dispose(); lastEncoded = null; lastImage = null;
            encoder.Dispose(); decoder.Dispose();
        }
    }
}

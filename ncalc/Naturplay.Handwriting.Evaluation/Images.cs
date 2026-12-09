using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Naturplay.Handwriting;
using Parquet;

namespace Naturplay.Handwriting.Evaluation;

/// <summary>Reads and writes the few PNG images the evaluation needs, without platform graphics.</summary>
internal static class Png
{
    public static GrayImage Decode(byte[] data)
    {
        int at = 8, width = 0, height = 0, color = 0;
        using var compressed = new MemoryStream();
        while (at + 8 <= data.Length)
        {
            int length = (data[at] << 24) | (data[at + 1] << 16) | (data[at + 2] << 8) | data[at + 3];
            string type = Encoding.ASCII.GetString(data, at + 4, 4);
            if (type == "IHDR")
            {
                width = (data[at + 8] << 24) | (data[at + 9] << 16) | (data[at + 10] << 8) | data[at + 11];
                height = (data[at + 12] << 24) | (data[at + 13] << 16) | (data[at + 14] << 8) | data[at + 15];
                color = data[at + 17];
                if (data[at + 16] != 8 || data[at + 20] != 0 || color is not (0 or 2 or 4 or 6))
                    throw new NotSupportedException("Only 8-bit PNG images without interlacing are read.");
            }
            else if (type == "IDAT") compressed.Write(data, at + 8, length);
            else if (type == "IEND") break;
            at += 12 + length;
        }
        int channels = color switch { 0 => 1, 2 => 3, 4 => 2, _ => 4 }, stride = width * channels;
        compressed.Position = 0;
        var raw = new byte[height * (stride + 1)];
        using (var inflate = new ZLibStream(compressed, CompressionMode.Decompress)) inflate.ReadExactly(raw);
        var pixels = new byte[height * stride];
        for (int y = 0; y < height; y++)
        {
            int filter = raw[y * (stride + 1)], row = y * stride, source = y * (stride + 1) + 1;
            for (int x = 0; x < stride; x++)
            {
                int left = x >= channels ? pixels[row + x - channels] : 0, up = y > 0 ? pixels[row - stride + x] : 0;
                int corner = x >= channels && y > 0 ? pixels[row - stride + x - channels] : 0, predicted = 0;
                if (filter == 1) predicted = left;
                else if (filter == 2) predicted = up;
                else if (filter == 3) predicted = (left + up) / 2;
                else if (filter == 4)
                {
                    int p = left + up - corner, a = Math.Abs(p - left), b = Math.Abs(p - up), c = Math.Abs(p - corner);
                    predicted = a <= b && a <= c ? left : b <= c ? up : corner;
                }
                pixels[row + x] = (byte)(raw[source + x] + predicted);
            }
        }
        // Gray on white paper.
        var gray = new byte[width * height];
        for (int i = 0; i < gray.Length; i++)
        {
            int p = i * channels;
            double value = channels >= 3 ? .299 * pixels[p] + .587 * pixels[p + 1] + .114 * pixels[p + 2] : pixels[p];
            double alpha = channels is 2 or 4 ? pixels[p + channels - 1] / 255.0 : 1;
            gray[i] = (byte)Math.Round(value * alpha + 255 * (1 - alpha));
        }
        return new GrayImage(gray, width, height);
    }

    /// <summary>The picture given to the model, as a gray PNG for looking at.</summary>
    public static byte[] EncodeModelInput(float[] image)
    {
        int size = InkRaster.Size;
        var raw = new byte[size * (size + 1)];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                raw[y * (size + 1) + 1 + x] = (byte)Math.Clamp(Math.Round((image[y * size + x] * 0.15394445 + 0.9545467) * 255), 0, 255);
        using var output = new MemoryStream();
        output.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var header = new byte[13];
        header[2] = (byte)(size >> 8); header[3] = (byte)size; header[6] = (byte)(size >> 8); header[7] = (byte)size; header[8] = 8;
        Chunk(output, "IHDR", header);
        using (var packed = new MemoryStream())
        {
            using (var deflate = new ZLibStream(packed, CompressionLevel.Optimal, true)) deflate.Write(raw);
            Chunk(output, "IDAT", packed.ToArray());
        }
        Chunk(output, "IEND", Array.Empty<byte>());
        return output.ToArray();
    }

    private static void Chunk(Stream output, string type, byte[] data)
    {
        var name = Encoding.ASCII.GetBytes(type);
        output.Write(new[] { (byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length });
        output.Write(name); output.Write(data);
        uint crc = 0xFFFFFFFF;
        foreach (byte b in name.Concat(data))
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        crc ^= 0xFFFFFFFF;
        output.Write(new[] { (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc });
    }
}

internal static class Latex
{
    /// <summary>Removes what does not change a formula: spacing, \left and \right, display
    /// brackets, braces around one token, and other names for the same sign.</summary>
    public static string Normalize(string latex)
    {
        string s = latex.Replace(@"\[", "").Replace(@"\]", "").Replace(@"\left", "").Replace(@"\right", "").Replace(@"\dfrac", @"\frac");
        s = Regex.Replace(s, @"\\to(?![a-zA-Z])", @"\rightarrow");
        s = Regex.Replace(s, @"\\(ldots|cdots|dots)(?![a-zA-Z])", @"\dots");
        s = Regex.Replace(s, @"\\(Box|square)(?![a-zA-Z])", @"\square");
        s = Regex.Replace(s, @"\\[!,;:]|~", "");
        s = Regex.Replace(s, @"\s+", "");
        s = s.Replace("{}", "");
        return Regex.Replace(s, @"\{([^{}\\])\}", "$1");
    }

    /// <summary>How many symbols a formula has: a short sum is not a nested fraction.</summary>
    public static int Symbols(string latex) => Regex.Replace(Regex.Replace(latex, @"\\[a-zA-Z]+", "#"), @"[{}\s^]", "").Length;
}

/// <summary>The public handwriting the evaluation uses. It is listed in
/// Resources/public-datasets.json, downloaded on request and checked against the recorded
/// hashes; it is never part of the repository.</summary>
internal static class PublicData
{
    public static string Cache
    {
        get
        {
            if (Environment.GetEnvironmentVariable("NATURPLAY_EVAL_CACHE") is { Length: > 0 } chosen) return chosen;
            // The repository root, found from where the tool was built.
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")) && Directory.Exists(Path.Combine(directory.FullName, "ncalc")))
                    return Path.Combine(directory.FullName, "artifacts", "handwriting-eval");
            return Path.Combine(Environment.CurrentDirectory, "handwriting-eval");
        }
    }

    private static JsonDocument Manifest() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "public-datasets.json")));

    private static bool Matches(string path, string sha256)
    {
        if (!File.Exists(path)) return false;
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsAvailable
    {
        get
        {
            using var manifest = Manifest();
            return manifest.RootElement.GetProperty("files").EnumerateArray().All(file =>
                Matches(Path.Combine(Cache, file.GetProperty("name").GetString()!), file.GetProperty("sha256").GetString()!));
        }
    }

    public static async Task Fetch()
    {
        using var manifest = Manifest();
        string endpoint = Environment.GetEnvironmentVariable(manifest.RootElement.GetProperty("endpointVariable").GetString()!) is { Length: > 0 } mirror
            ? mirror : manifest.RootElement.GetProperty("endpoint").GetString()!;
        Directory.CreateDirectory(Cache);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        foreach (var file in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            string path = Path.Combine(Cache, file.GetProperty("name").GetString()!), sha256 = file.GetProperty("sha256").GetString()!;
            if (Matches(path, sha256)) { Console.WriteLine($"present   {path}"); continue; }
            string url = endpoint.TrimEnd('/') + "/" + file.GetProperty("path").GetString();
            Console.WriteLine($"download  {url}");
            await File.WriteAllBytesAsync(path + ".part", await http.GetByteArrayAsync(url));
            if (!Matches(path + ".part", sha256)) { File.Delete(path + ".part"); throw new InvalidDataException("The downloaded file is not the recorded one: " + url); }
            File.Move(path + ".part", path, true);
        }
    }

    /// <summary>The images of a set with their LaTeX.</summary>
    public static async Task<List<(byte[] Png, string Label)>> Load(string name)
    {
        var samples = new List<(byte[], string)>();
        using var stream = File.OpenRead(Path.Combine(Cache, name));
        using var reader = await ParquetReader.CreateAsync(stream);
        var fields = reader.Schema.GetDataFields();
        for (int g = 0; g < reader.RowGroupCount; g++)
        {
            using var group = reader.OpenRowGroupReader(g);
            var images = (byte[][])(await group.ReadColumnAsync(fields.First(f => f.Name == "bytes"))).Data;
            var labels = (string[])(await group.ReadColumnAsync(fields.First(f => f.Name == "text"))).Data;
            for (int i = 0; i < images.Length; i++) samples.Add((images[i], labels[i]));
        }
        return samples;
    }
}

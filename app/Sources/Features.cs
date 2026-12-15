using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text.Json;

namespace ScreenshotUploader;

sealed record Receipt(string Target, string Remote, string Digest, DateTime At);
sealed record Day(DateTime Date, int Count, long Bytes, long Millis);
sealed class Features
{
    static string FileName => Path.Combine(Store.Dir, "features.json");
    public static Features Current = new();
    public int? InkArgb { get; set; }
    public int Stroke { get; set; } = 1;
    public bool Paused { get; set; }
    public bool Dual { get; set; } = true;
    public bool Warm { get; set; } = true;
    public bool Updates { get; set; } = true;
    public bool Cache { get; set; } = true;
    public DateTime Checked { get; set; }
    public int Mode { get; set; }
    public string? CleanupTarget { get; set; }
    public int Days { get; set; }
    public long Count { get; set; }
    public long Errors { get; set; }
    public long Bytes { get; set; }
    public long Millis { get; set; }
    public long Saved { get; set; }
    public List<Day> Trend { get; set; } = [];
    public List<Receipt> Files { get; set; } = [];

    public static void Load()
    {
        if (Store.Demo || !File.Exists(FileName)) return;
        try
        {
            var f = JsonSerializer.Deserialize<Features>(File.ReadAllText(FileName)) ?? new();
            f.Files ??= [];
            f.Files.RemoveAll(x => x == null || string.IsNullOrEmpty(x.Remote) || string.IsNullOrEmpty(x.Digest) || string.IsNullOrEmpty(x.Target));
            f.Trend ??= [];
            f.Trend.RemoveAll(x => x == null);
            if (f.Days is not (1 or 7 or 30)) f.Days = 0;
            f.Mode = Math.Clamp(f.Mode, 0, 2);
            Current = f;
        }
        catch (Exception e) { Log.Warn(e.Message); }
    }

    public void Save()
    {
        if (Store.Demo) return;
        try { Store.WriteAtomic(FileName, JsonSerializer.Serialize(this, Store.JsonOut)); }
        catch (Exception e) { Log.Warn(e.Message); }
    }

    public static string Key(Server s) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new { s.Key, s.Target, s.Port, s.IdentityFile, s.Path })));

    public void Add(Server server, string remote, int size, int original, string digest, long ms)
    {
        Count++; Bytes += size; Millis += ms; Saved += original - size;
        var date = DateTime.Today;
        var d = Trend.Find(x => x.Date == date) ?? new(date, 0, 0, 0);
        Trend.RemoveAll(x => x.Date <= date.AddDays(-30) || x.Date == date);
        Trend.Add(new(date, d.Count + 1, d.Bytes + size, d.Millis + ms));
        Files.Add(new(Key(server), remote, digest, DateTime.UtcNow));
        if (Files.Count > 5000) Files.RemoveRange(0, Files.Count - 5000);
        Save();
    }

    public IEnumerable<Receipt> Due(Server s, int days)
    {
        if (days is not (1 or 7 or 30)) return [];
        var target = Key(s);
        var cutoff = DateTime.UtcNow.AddDays(-days);
        return Files.Where(x => x.Target == target && x.At.Kind == DateTimeKind.Utc && x.At < cutoff && Uploader.ValidReceipt(x));
    }

    public static string Size(long bytes) => bytes >= 1048576 ? $"{bytes / 1048576d:N1} MB" : $"{bytes / 1024d:N0} KB";
}

static class Pictures
{
    public const int Limit = 48 * 1024 * 1024;
    public static Bitmap Decode(byte[] png)
    {
        using var stream = new MemoryStream(png);
        using var image = Image.FromStream(stream);
        if ((long)image.Width * image.Height > 50000000) throw new InvalidDataException("Image exceeds 50 MP");
        return new Bitmap(image);
    }
    public static byte[] Encode(Image image)
    {
        using var output = new MemoryStream();
        image.Save(output, ImageFormat.Png);
        return output.ToArray();
    }
    internal static Bitmap Scale(Image image, int edge)
    {
        var ratio = Math.Min(1, (double)edge / Math.Max(image.Width, image.Height));
        var b = new Bitmap(Math.Max(1, (int)Math.Round(image.Width * ratio)), Math.Max(1, (int)Math.Round(image.Height * ratio)));
        using var g = Graphics.FromImage(b);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(image, 0, 0, b.Width, b.Height);
        return b;
    }
    public static byte[] Optimize(byte[] png, int mode)
    {
        if (mode == 0 || mode == 1 && png.Length > 12 * 1024 * 1024) return png;
        using var b = Decode(png);
        if (mode == 2 && Math.Max(b.Width, b.Height) > 2560)
        {
            using var small = Scale(b, 2560);
            return Encode(small);
        }
        // Recompression is used only for images with identical decoded pixels.
        if (mode != 1 || (long)b.Width * b.Height > 12000000) return png;
        var packed = Encode(b);
        if (packed.Length >= png.Length) return png;
        using var a = new MemoryStream(png);
        using var z = new MemoryStream(packed);
        using var before = new Bitmap(a);
        using var after = new Bitmap(z);
        return Pixels(before).AsSpan().SequenceEqual(Pixels(after)) ? packed : png;
    }
    static byte[] Pixels(Bitmap b)
    {
        var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[b.Width * b.Height * 4];
            for (int i = 0; i < b.Height; i++)
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + i * data.Stride, bytes, i * b.Width * 4, b.Width * 4);
            return bytes;
        }
        finally { b.UnlockBits(data); }
    }
    static string CacheDir => Path.Combine(Store.Dir, "previews");
    public static string FileFor(string remote, bool thumb = false) => Path.Combine(CacheDir,
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(remote))) + (thumb ? ".thumb.png" : ".png"));
    public static void Cache(string remote, byte[] png, byte[]? thumb)
    {
        if (Store.Demo || !Features.Current.Cache) return;
        try
        {
            Directory.CreateDirectory(CacheDir);
            if (thumb != null) File.WriteAllBytes(FileFor(remote, true), thumb);
            File.WriteAllBytes(FileFor(remote), png);
            Prune();
        }
        catch (Exception e) { Log.Warn(e.Message); }
    }
    public static void Prune()
    {
        if (Store.Demo || !Directory.Exists(CacheDir)) return;
        try
        {
            var all = new DirectoryInfo(CacheDir).GetFiles("*.png").OrderByDescending(x => x.LastWriteTimeUtc);
            long bytes = 0;
            int images = 0, thumbs = 0;
            foreach (var f in all)
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(f.Name, @"^[A-F0-9]{64}(\.thumb)?\.png$")) continue;
                if (!Features.Current.Cache || (f.Name.Contains(".thumb.") ? ++thumbs > 15 : ++images > 15 || (bytes += f.Length) > 100 * 1024 * 1024)) f.Delete();
            }
        }
        catch (Exception e) { Log.Warn(e.Message); }
    }
}

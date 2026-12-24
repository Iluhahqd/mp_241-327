using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;
using Spektr.Core;

namespace Spektr.Desktop;

public enum MediaFormat { Png, Jpeg, Webp, Gif, Mp4 }
public record ExportOptions(MediaFormat Format, int Width, int Height, int Quality = 92,
    int Fps = 24, double Seconds = 6, bool Transparent = true, double Time = 0)
{
    public int Frames => (int)Math.Max(1, Math.Round(Seconds * Fps));
    public void Validate()
    {
        if (Width is < 1 or > 8192 || Height is < 1 or > 8192 || (long)Width * Height > 20_000_000)
            throw new ArgumentException("Введите размеры до 8192 пикселей по стороне и до 20 Мп по площади.");
        if (Fps is < 1 or > 60 || Seconds is not (>= .1 and <= 1200) || Quality is < 1 or > 100)
            throw new ArgumentException("Проверьте качество, длительность и частоту кадров.");
        if (Format == MediaFormat.Mp4 && ((Width | Height) & 1) == 1)
            throw new ArgumentException("Для MP4 ширина и высота должны быть чётными.");
    }
}

public static class GradientImage
{
    public static void SavePng(Gradient gradient, Stream output) =>
        Write(gradient, new(MediaFormat.Png, 1080, 1920), output, null, default);

    public static string? FindEncoder()
    {
        string executable = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Concat([AppContext.BaseDirectory, "/opt/homebrew/bin", "/usr/local/bin"]);
        var installed = paths.Where(Path.IsPathFullyQualified).Select(p => Path.Combine(p, executable))
            .Prepend(Environment.GetEnvironmentVariable("SPEKTR_FFMPEG")).FirstOrDefault(File.Exists);
        if (installed != null || !OperatingSystem.IsWindows()) return installed;

        // Пакет imageio-ffmpeg хранит версионный исполняемый файл вне PATH.
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Python");
        try
        {
            if (Directory.Exists(root))
                foreach (var python in Directory.EnumerateDirectories(root, "Python3*"))
                {
                    var folder = Path.Combine(python, "Lib", "site-packages", "imageio_ffmpeg", "binaries");
                    if (Directory.Exists(folder) && Directory.EnumerateFiles(folder, "ffmpeg-win-*.exe").FirstOrDefault() is { } path)
                        return path;
                }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    public static Task SaveAsync(string path, Gradient gradient, ExportOptions options,
        IProgress<double>? progress, CancellationToken token) => Task.Run(() =>
    {
        options.Validate();
        string target = Path.GetFullPath(path);
        string temp = Path.Combine(Path.GetDirectoryName(target)!, $".spektr-{Guid.NewGuid():N}.tmp");
        try
        {
            if (options.Format == MediaFormat.Mp4) Movie(temp, gradient, options, progress, token);
            else
            {
                using var output = File.Create(temp);
                Write(gradient, options, output, progress, token);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, target, true);
            progress?.Report(1);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }, token);

    public static void Write(Gradient gradient, ExportOptions options, Stream output,
        IProgress<double>? progress, CancellationToken token)
    {
        options.Validate();
        if (options.Format == MediaFormat.Gif)
        {
            using var gif = new GifEncoder(output, options.Width, options.Height, options.Transparent,
                gradient.Motion.Loops, options.Quality);
            Frames(gradient, options, progress, token, (pixels, i) =>
            {
                int Tick(int n) => (int)Math.Round(n * 100d / options.Fps);
                gif.Frame(pixels, Tick(i + 1) - Tick(i), token);
            });
            return;
        }
        var format = options.Format switch
        {
            MediaFormat.Png => SKEncodedImageFormat.Png, MediaFormat.Webp => SKEncodedImageFormat.Webp,
            MediaFormat.Jpeg => SKEncodedImageFormat.Jpeg, _ => throw new ArgumentException("Выберите статичный формат.")
        };
        var frame = GradientRenderer.Render(gradient, options.Width, options.Height, options.Time,
            token, !options.Transparent || options.Format == MediaFormat.Jpeg);
        progress?.Report(.65);
        using var bitmap = new SKBitmap(options.Width, options.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        Marshal.Copy(frame, 0, bitmap.GetPixels(), frame.Length);
        token.ThrowIfCancellationRequested();
        if (!bitmap.Encode(output, format, options.Quality)) throw new IOException("Не удалось записать изображение.");
    }

    private static void Frames(Gradient gradient, ExportOptions o, IProgress<double>? progress,
        CancellationToken token, Action<int[], int> write)
    {
        int[] pixels = new int[o.Width * o.Height];
        for (int i = 0; i < o.Frames; i++)
        {
            // В архив кадров не дублируем первый кадр следующего цикла.
            GradientRenderer.RenderInto(gradient, o.Width, o.Height, pixels, o.Seconds * i / o.Frames, token,
                !o.Transparent || o.Format == MediaFormat.Mp4);
            write(pixels, i);
            progress?.Report(.98 * (i + 1) / o.Frames);
        }
    }

    private static void Movie(string path, Gradient gradient, ExportOptions options,
        IProgress<double>? progress, CancellationToken token)
    {
        string encoder = FindEncoder() ?? throw new FileNotFoundException("Установите локальный FFmpeg с libx264.");
        var start = new ProcessStartInfo(encoder)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (var arg in new[] { "-v", "error", "-f", "rawvideo", "-pixel_format", "bgra", "-video_size",
            $"{options.Width}x{options.Height}", "-framerate", options.Fps.ToString(), "-i", "pipe:0", "-an",
            "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", (40 - options.Quality * 28 / 100).ToString(),
            "-movflags", "+faststart", "-f", "mp4", path }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("FFmpeg не запустился.");
        var errors = process.StandardError.ReadToEndAsync();
        void Stop()
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
        }
        using var cancel = token.Register(Stop);
        try
        {
            using (var input = process.StandardInput.BaseStream)
                Frames(gradient, options, progress, token, (pixels, _) => input.Write(MemoryMarshal.AsBytes(pixels.AsSpan())));
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0) throw new IOException("FFmpeg " + errors.GetAwaiter().GetResult());
        }
        finally
        {
            Stop();
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
        }
    }
}

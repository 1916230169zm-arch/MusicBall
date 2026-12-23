using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MusicBall;

public static class Media
{
    public static Task DecodeAsync(string source, string wav, CancellationToken ct) =>
        Task.Run(() => ConvertFile(source, wav, ct, (input, output) =>
        {
            Run([
                "-protocol_whitelist", "file", "-i", input, "-map", "0:a:0", "-map_metadata", "-1",
                "-ac", "2", "-ar", "44100", "-c:a", "pcm_s16le", "-fflags", "+bitexact", "-f", "wav", output
            ], ct);
            if (new FileInfo(output).Length <= 44)
                throw new InvalidDataException("没有可用的音频数据，请换一个文件。");
        }), ct);

    public static Task EncodeAsync(string wav, string destination, int width, int height, int fps,
        double start, double duration, Action<IntPtr, double> draw, Action<double> progress, CancellationToken ct, double tail=0) =>
        Task.Run(() =>
        {
            if (width <= 0 || height <= 0 || (width | height) % 2 != 0 || fps <= 0)
                throw new ArgumentException("视频宽高应为正偶数，帧率应大于零。");
            if (!double.IsFinite(start + duration) || start < 0 || duration <= 0)
                throw new ArgumentException("请选择有效的导出区间。");

            static string Sec(double t) => t.ToString("0.#########", CultureInfo.InvariantCulture);
            int frames = Math.Max(1, checked((int)Math.Ceiling((duration+tail) * fps - 1e-8)));
            int bytes = checked(width * height * 4);
            progress(0);
            ConvertFile(wav, destination, ct, (input, output) =>
            {
                // Trim only the audio input. The video pipe already starts at the selected instant.
                Run([
                    "-f", "rawvideo", "-pixel_format", "bgra", "-video_size", $"{width}x{height}",
                    "-framerate", fps.ToString(CultureInfo.InvariantCulture), "-i", "pipe:0",
                    "-ss", Sec(start), "-t", Sec(duration), "-i", input,
                    "-map", "0:v:0", "-map", "1:a:0", "-map_metadata", "-1",
                    ..(tail>0 ? new[]{"-af","apad=pad_dur="+Sec(tail)} : Array.Empty<string>()),
                    "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p,setsar=1," +
                           "setparams=color_primaries=bt709:color_trc=bt709:colorspace=bt709",
                    "-c:v", "libx264", "-preset", "veryfast", "-crf", "16",
                    "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", "-f", "mp4", output
                ], ct, pipe =>
                {
                    // Render on this worker while the previous frame travels to FFmpeg.
                    byte[][] buffers = [GC.AllocateUninitializedArray<byte>(bytes, pinned: true),
                                        GC.AllocateUninitializedArray<byte>(bytes, pinned: true)];
                    var timer = Stopwatch.StartNew();
                    Task pending = Task.CompletedTask;
                    try
                    {
                        for (int i = 0; i < frames; i++)
                        {
                            ct.ThrowIfCancellationRequested();
                            var buffer = buffers[i & 1];
                            draw(Marshal.UnsafeAddrOfPinnedArrayElement(buffer, 0), start + (double)i / fps);
                            pending.GetAwaiter().GetResult();
                            pending = pipe.WriteAsync(buffer, 0, bytes, ct);
                            if (timer.ElapsedMilliseconds >= 100)
                            {
                                progress(0.99 * (i + 1) / frames);
                                timer.Restart();
                            }
                        }
                    }
                    finally
                    {
                        pending.GetAwaiter().GetResult();
                    }
                });
            });
            progress(1);
        }, ct);

    // Keep a previous export intact on cancellation, write errors and failed encoding.
    private static void ConvertFile(string source, string destination, CancellationToken ct, Action<string, string> convert)
    {
        source = Path.GetFullPath(source);
        destination = Path.GetFullPath(destination);
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new IOException("输出文件不能与源文件同名同路径。");
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, $".musicball-{Guid.NewGuid():N}.tmp");
        try
        {
            ct.ThrowIfCancellationRequested();
            convert(source, temp);
            RetrySharingViolation(() =>
            {
                ct.ThrowIfCancellationRequested();
                File.Move(temp, destination, overwrite: true);
            });
        }
        finally
        {
            if (File.Exists(temp)) RetrySharingViolation(() => File.Delete(temp));
        }
    }

    // After cancellation Windows can briefly retain the encoder's open file handle.
    private static void RetrySharingViolation(Action change)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { change(); return; }
            catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33 && attempt < 6)
            {
                Thread.Sleep(20 << attempt);
            }
        }
    }

    private static void Run(string[] args, CancellationToken ct, Action<Stream>? write = null)
    {
        string ffmpeg = Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg.exe");
        if (!File.Exists(ffmpeg))
            throw new FileNotFoundException("找不到 tools\\ffmpeg.exe，请保留程序附带的 tools 文件夹。", ffmpeg);
        var info = new ProcessStartInfo(ffmpeg)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = write != null,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
            ArgumentList = { "-hide_banner", "-loglevel", "error", "-nostdin", "-n" }
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new IOException("无法启动 FFmpeg。");
        var error = process.StandardError.ReadToEndAsync();
        void Stop()
        {
            try { process.Kill(); }
            catch (InvalidOperationException) { } // Already exited.
            catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
        }
        // On Windows cancelling a synchronous pipe write alone cannot reliably unblock it.
        using var registration = ct.Register(Stop);
        try
        {
            IOException? pipeError = null;
            if (write != null)
            {
                using Stream pipe = process.StandardInput.BaseStream;
                try { write(pipe); }
                catch (IOException e) { pipeError = e; }
            }
            process.WaitForExit();
            string detail = error.GetAwaiter().GetResult().Trim();
            ct.ThrowIfCancellationRequested();
            if (process.ExitCode != 0 || pipeError != null)
            {
                string summary = write == null ? "音频读取失败，请检查文件是否包含有效音轨。" : "视频编码失败，请检查保存位置和剩余空间。";
                if (detail.Length > 500) detail = detail[..500] + "…";
                throw new IOException(summary + (detail.Length > 0 ? "\n" + detail : ""), pipeError);
            }
        }
        catch
        {
            if (!process.HasExited) Stop();
            process.WaitForExit();
            ct.ThrowIfCancellationRequested();
            throw;
        }
    }
}

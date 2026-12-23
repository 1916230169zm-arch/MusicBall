// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;

namespace MusicBall;

public partial class Studio
{
    // Portable releases omit FFmpeg. This prompt is only used by the GUI,
    // only when the local copy is missing, and never during batch rendering.
    async Task OfferFFmpegAsync()
    {
        var tools = Path.Combine(AppContext.BaseDirectory, "tools");
        if (File.Exists(Path.Combine(tools, "ffmpeg.exe"))) return;
        const string ask = """
            音视频导入和导出需要 FFmpeg。现在从 PyPI 下载并校验吗？
            音声・動画の入出力用に FFmpeg を PyPI からダウンロードしますか？
            Download and verify FFmpeg from PyPI for media import and export?

            imageio-ffmpeg 0.8.2 · 37 MiB · tools\ffmpeg.exe
            """;
        if (MessageBox.Show(this, ask, "MusicBall · FFmpeg", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        var label = Localize.Index switch {1=>"FFmpeg を準備中", 2=>"Setting up FFmpeg", _=>"正在准备 FFmpeg"};
        BeginJob(label, "files.pythonhosted.org · 37 MiB", true);
        var token = job!.Token;
        try { await Task.Run(() => FFmpegInstall.FetchAsync(tools, token), token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!closeRequested) Inform("""
                下载失败。请手动将 FFmpeg 放入 tools 文件夹。
                ダウンロードできません。手動で tools フォルダーに配置してください。
                Download failed. Copy ffmpeg.exe to the tools folder manually.
                """ + "\n\n" + ex.Message);
        }
        finally { EndJob(); }
    }
}

internal static class FFmpegInstall
{
    // Pinned wheel and binary. Extract only the named executable, not the Python package.
    const string Url = "https://files.pythonhosted.org/packages/d9/07/73b19acba7237928a8199c5526d9370b842bf51db457c4cbe835d7d2b9cd/imageio_ffmpeg-0.8.2-py3-none-win_amd64.whl";
    const string WheelHash = "C5D528E1DAA9C17C71D7A600C31E1A0983CA739A20DD014159B2B7431B0B1EA7";
    const string ToolHash = "3256173F3F8BFFD7DF12227C68ADF68025EDB1832273A9530688A7BB1ED8EDEC";
    const string Member = "imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe";

    internal static async Task FetchAsync(string tools, CancellationToken token)
    {
        var target = Path.Combine(tools, "ffmpeg.exe");
        if (File.Exists(target)) return;
        Directory.CreateDirectory(tools);
        using var client = new HttpClient { MaxResponseContentBufferSize = 40 * 1024 * 1024, Timeout = TimeSpan.FromMinutes(4) };
        var bytes = await client.GetByteArrayAsync(Url, token);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != WheelHash)
            throw new InvalidDataException("FFmpeg package verification failed.");
        using var zip = new ZipArchive(new MemoryStream(bytes, false), ZipArchiveMode.Read);
        var exe = zip.GetEntry(Member) ?? throw new InvalidDataException("Missing FFmpeg executable.");
        var temp = Path.Combine(tools, ".ffmpeg-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                using var input = exe.Open();
                await input.CopyToAsync(output, token);
                output.Position = 0;
                if (Convert.ToHexString(await SHA256.HashDataAsync(output, token)) != ToolHash)
                    throw new InvalidDataException("FFmpeg executable verification failed.");
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, target, false);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

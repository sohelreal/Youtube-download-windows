using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CleanTubeTurbo
{
    public sealed class DownloadPreset
    {
        public string Label { get; }
        public bool IsAudio { get; }
        public int MaxHeight { get; }
        public string AudioQuality { get; }

        public DownloadPreset(string label, bool isAudio, int maxHeight, string audioQuality = "2")
        {
            Label = label;
            IsAudio = isAudio;
            MaxHeight = maxHeight;
            AudioQuality = audioQuality;
        }
    }

    public static class VideoDownloader
    {
        private const string YtDlpUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
        private const string FfmpegZipUrl = "https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";

        private static readonly HttpClient Http = new()
        {
            Timeout = TimeSpan.FromMinutes(10)
        };

        private static readonly SemaphoreSlim ToolsLock = new(1, 1);

        public static string ToolsDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CleanTubeTurbo",
            "tools"
        );

        public static string DownloadsDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads",
            "CleanTube"
        );

        public static string YtDlpPath => Path.Combine(ToolsDir, "yt-dlp.exe");
        public static string FfmpegPath => Path.Combine(ToolsDir, "ffmpeg.exe");

        public static bool AreToolsReady => File.Exists(YtDlpPath) && File.Exists(FfmpegPath);

        /// <summary>
        /// Silently pre-warms yt-dlp + FFmpeg in the background on app launch
        /// so the very first click on MP3 or Video starts immediately.
        /// </summary>
        public static void PrewarmToolsInBackground()
        {
            if (AreToolsReady) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    await EnsureToolsAsync((_, _) => { }, CancellationToken.None);
                }
                catch { }
            });
        }

        public static async Task EnsureToolsAsync(Action<string, int> reportProgress, CancellationToken ct)
        {
            if (AreToolsReady) return;

            await ToolsLock.WaitAsync(ct);
            try
            {
                if (AreToolsReady) return;

                Directory.CreateDirectory(ToolsDir);
                Directory.CreateDirectory(DownloadsDir);

                if (!File.Exists(YtDlpPath))
                {
                    reportProgress("One-time setup: downloading yt-dlp engine...", 10);
                    await DownloadFileAsync(YtDlpUrl, YtDlpPath, p =>
                        reportProgress($"One-time setup: yt-dlp ({p}%)...", 10 + (int)(p * 0.3)), ct);
                }

                if (!File.Exists(FfmpegPath))
                {
                    string tempZip = Path.Combine(ToolsDir, "ffmpeg_download.zip");
                    try
                    {
                        reportProgress("One-time setup: downloading FFmpeg...", 40);
                        await DownloadFileAsync(FfmpegZipUrl, tempZip, p =>
                            reportProgress($"One-time setup: FFmpeg ({p}%)...", 40 + (int)(p * 0.45)), ct);

                        reportProgress("One-time setup: extracting FFmpeg...", 88);
                        await Task.Run(() =>
                        {
                            using var archive = ZipFile.OpenRead(tempZip);
                            foreach (var entry in archive.Entries)
                            {
                                if (entry.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ||
                                    entry.Name.Equals("ffprobe.exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    string dest = Path.Combine(ToolsDir, entry.Name);
                                    entry.ExtractToFile(dest, overwrite: true);
                                }
                            }
                        }, ct);
                    }
                    finally
                    {
                        if (File.Exists(tempZip))
                        {
                            try { File.Delete(tempZip); } catch { }
                        }
                    }
                }
            }
            finally
            {
                ToolsLock.Release();
            }
        }

        private static async Task DownloadFileAsync(string url, string destinationPath, Action<int> onPercent, CancellationToken ct)
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength;
            string tempFile = destinationPath + ".part";

            await using (var input = await response.Content.ReadAsStreamAsync(ct))
            await using (var output = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 131072, true))
            {
                var buffer = new byte[131072];
                long readTotal = 0;
                int lastPercent = -1;
                int bytesRead;

                while ((bytesRead = await input.ReadAsync(buffer, ct)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                    readTotal += bytesRead;
                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        int pct = (int)Math.Clamp(readTotal * 100 / totalBytes.Value, 0, 100);
                        if (pct != lastPercent)
                        {
                            lastPercent = pct;
                            onPercent(pct);
                        }
                    }
                }
            }

            File.Move(tempFile, destinationPath, overwrite: true);
        }

        public static async Task DownloadMediaAsync(
            string videoUrl,
            DownloadPreset preset,
            Action<string, int> reportProgress,
            CancellationToken ct)
        {
            await EnsureToolsAsync(reportProgress, ct);

            Directory.CreateDirectory(DownloadsDir);
            string outputTemplate = Path.Combine(DownloadsDir, $"%(title).120B [{preset.Label}].%(ext)s");

            // High-speed flags: 16 concurrent fragments + 10MB HTTP chunks to bypass throttling
            const string speedFlags = "--concurrent-fragments 16 --http-chunk-size 10M --buffer-size 16K --no-part --no-playlist --no-mtime --newline";

            string args;
            if (preset.IsAudio)
            {
                // Download smallest/fastest bestaudio stream and convert quickly to MP3
                args =
                    $"{speedFlags} --ffmpeg-location \"{ToolsDir}\" " +
                    $"-f \"bestaudio[ext=m4a]/bestaudio\" -x --audio-format mp3 --audio-quality {preset.AudioQuality} " +
                    $"-o \"{outputTemplate}\" \"{videoUrl}\"";
            }
            else
            {
                // Prefer native MP4+M4A streams so FFmpeg does an instant stream-copy merge (zero re-encoding)
                string formatSelector = preset.MaxHeight > 0
                    ? $"bv*[height<={preset.MaxHeight}][ext=mp4]+ba[ext=m4a]/bv*[height<={preset.MaxHeight}]+ba/b[height<={preset.MaxHeight}]/b"
                    : "bv*[ext=mp4]+ba[ext=m4a]/bv*+ba/b";

                args =
                    $"{speedFlags} --ffmpeg-location \"{ToolsDir}\" " +
                    $"-f \"{formatSelector}\" --merge-output-format mp4 " +
                    $"-o \"{outputTemplate}\" \"{videoUrl}\"";
            }

            reportProgress($"Downloading {preset.Label}...", 2);

            var psi = new ProcessStartInfo
            {
                FileName = YtDlpPath,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start yt-dlp.");
            using var reg = ct.Register(() =>
            {
                try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
            });

            var pctRegex = new Regex(@"(\d{1,3}(?:\.\d+)?)%", RegexOptions.Compiled);
            var speedRegex = new Regex(@"at\s+([^\s]+/s)", RegexOptions.Compiled);
            string lastError = "";

            var stdoutTask = Task.Run(async () =>
            {
                while (!proc.StandardOutput.EndOfStream)
                {
                    string? line = await proc.StandardOutput.ReadLineAsync();
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    if (line.Contains("[download]", StringComparison.OrdinalIgnoreCase))
                    {
                        var pctMatch = pctRegex.Match(line);
                        if (pctMatch.Success && double.TryParse(pctMatch.Groups[1].Value, CultureInfo.InvariantCulture, out double pct))
                        {
                            var speedMatch = speedRegex.Match(line);
                            string speed = speedMatch.Success ? $" • {speedMatch.Groups[1].Value}" : "";
                            reportProgress($"Downloading {preset.Label} • {(int)pct}%{speed}", (int)Math.Clamp(pct, 0, 100));
                        }
                    }
                    else if (line.Contains("[Merger]", StringComparison.OrdinalIgnoreCase) ||
                             line.Contains("[ExtractAudio]", StringComparison.OrdinalIgnoreCase))
                    {
                        reportProgress($"Finalizing {preset.Label}...", 97);
                    }
                }
            }, ct);

            var stderrTask = Task.Run(async () =>
            {
                while (!proc.StandardError.EndOfStream)
                {
                    string? line = await proc.StandardError.ReadLineAsync();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        lastError = line;
                    }
                }
            }, ct);

            await Task.WhenAll(stdoutTask, stderrTask, proc.WaitForExitAsync(ct));

            if (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException();
            }

            if (proc.ExitCode != 0)
            {
                throw new Exception(string.IsNullOrWhiteSpace(lastError)
                    ? $"yt-dlp exited with code {proc.ExitCode}."
                    : lastError);
            }

            reportProgress($"Done! Saved {preset.Label} to Downloads\\CleanTube", 100);
        }
    }
}

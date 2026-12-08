using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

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
        private const string DenoZipUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";
        private const string Aria2ZipUrl = "https://github.com/aria2/aria2/releases/download/release-1.37.0/aria2-1.37.0-win-64bit-build1.zip";
        private const string FfmpegPrimaryUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
        private const string FfmpegFallbackUrl = "https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";

        private static readonly HttpClient Http = CreateHttpClient();
        private static readonly SemaphoreSlim ToolsLock = new(1, 1);

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(10)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("CleanTubeTurbo/6.0");
            return client;
        }

        public static string ToolsDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CleanTubeTurbo",
            "tools"
        );

        // Saves directly to the user's Windows Downloads folder by default
        public static string DownloadsDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads"
        );

        public static string YtDlpPath => Path.Combine(ToolsDir, "yt-dlp.exe");
        public static string DenoPath => Path.Combine(ToolsDir, "deno.exe");
        public static string Aria2Path => Path.Combine(ToolsDir, "aria2c.exe");
        public static string FfmpegPath => Path.Combine(ToolsDir, "ffmpeg.exe");

        public static bool AreToolsReady =>
            File.Exists(YtDlpPath) &&
            File.Exists(DenoPath) &&
            File.Exists(Aria2Path) &&
            File.Exists(FfmpegPath);

        public static string NormalizeVideoUrl(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)) return rawUrl;
            string trimmed = rawUrl.Trim();
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return trimmed;

            string host = uri.Host.ToLowerInvariant();
            if (host.Contains("youtu.be"))
            {
                string id = uri.AbsolutePath.Trim('/');
                if (!string.IsNullOrEmpty(id))
                    return $"https://www.youtube.com/watch?v={id}";
            }
            else if (host.Contains("youtube.com"))
            {
                if (uri.AbsolutePath.StartsWith("/shorts/", StringComparison.OrdinalIgnoreCase))
                {
                    string id = uri.AbsolutePath.Substring("/shorts/".Length).Trim('/');
                    if (!string.IsNullOrEmpty(id))
                        return $"https://www.youtube.com/watch?v={id}";
                }

                var query = HttpUtility.ParseQueryString(uri.Query);
                string? v = query["v"];
                if (!string.IsNullOrEmpty(v))
                    return $"https://www.youtube.com/watch?v={v}";
            }

            return trimmed;
        }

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

                int pYt = File.Exists(YtDlpPath) ? 100 : 0;
                int pDeno = File.Exists(DenoPath) ? 100 : 0;
                int pAria = File.Exists(Aria2Path) ? 100 : 0;
                int pFfmpeg = File.Exists(FfmpegPath) ? 100 : 0;

                void UpdateSetupProgress(string stage)
                {
                    int overall = (pYt + pDeno + pAria + pFfmpeg) / 4;
                    reportProgress($"One-time fast engine setup ({overall}%): {stage}", overall);
                }

                var tasks = new List<Task>();

                if (!File.Exists(YtDlpPath))
                {
                    tasks.Add(Task.Run(async () =>
                    {
                        await DownloadFileAsync(YtDlpUrl, YtDlpPath, pct =>
                        {
                            pYt = pct;
                            UpdateSetupProgress("downloading yt-dlp...");
                        }, ct);
                        pYt = 100;
                    }, ct));
                }

                if (!File.Exists(DenoPath))
                {
                    tasks.Add(Task.Run(async () =>
                    {
                        string tempZip = Path.Combine(ToolsDir, "deno_win64.zip");
                        try
                        {
                            await DownloadFileAsync(DenoZipUrl, tempZip, pct =>
                            {
                                pDeno = (int)(pct * 0.9);
                                UpdateSetupProgress("downloading Deno runtime...");
                            }, ct);

                            ExtractSingleBinary(tempZip, "deno.exe", DenoPath);
                            pDeno = 100;
                        }
                        finally
                        {
                            TryDelete(tempZip);
                        }
                    }, ct));
                }

                if (!File.Exists(Aria2Path))
                {
                    tasks.Add(Task.Run(async () =>
                    {
                        string tempZip = Path.Combine(ToolsDir, "aria2_win64.zip");
                        try
                        {
                            await DownloadFileAsync(Aria2ZipUrl, tempZip, pct =>
                            {
                                pAria = (int)(pct * 0.9);
                                UpdateSetupProgress("downloading 16x accelerator (aria2c)...");
                            }, ct);

                            ExtractSingleBinary(tempZip, "aria2c.exe", Aria2Path);
                            pAria = 100;
                        }
                        finally
                        {
                            TryDelete(tempZip);
                        }
                    }, ct));
                }

                if (!File.Exists(FfmpegPath))
                {
                    tasks.Add(Task.Run(async () =>
                    {
                        string tempZip = Path.Combine(ToolsDir, "ffmpeg_win64.zip");
                        try
                        {
                            try
                            {
                                await DownloadFileAsync(FfmpegPrimaryUrl, tempZip, pct =>
                                {
                                    pFfmpeg = (int)(pct * 0.85);
                                    UpdateSetupProgress("downloading FFmpeg...");
                                }, ct);
                            }
                            catch
                            {
                                await DownloadFileAsync(FfmpegFallbackUrl, tempZip, pct =>
                                {
                                    pFfmpeg = (int)(pct * 0.85);
                                    UpdateSetupProgress("downloading FFmpeg (mirror)...");
                                }, ct);
                            }

                            UpdateSetupProgress("extracting FFmpeg...");
                            ExtractSingleBinary(tempZip, "ffmpeg.exe", FfmpegPath);
                            pFfmpeg = 100;
                        }
                        finally
                        {
                            TryDelete(tempZip);
                        }
                    }, ct));
                }

                await Task.WhenAll(tasks);
                reportProgress("Fast download engine ready!", 100);
            }
            finally
            {
                ToolsLock.Release();
            }
        }

        private static void ExtractSingleBinary(string zipPath, string exeName, string destPath)
        {
            using var archive = ZipFile.OpenRead(zipPath);
            foreach (var entry in archive.Entries)
            {
                if (entry.Name.Equals(exeName, StringComparison.OrdinalIgnoreCase))
                {
                    entry.ExtractToFile(destPath, overwrite: true);
                    return;
                }
            }
        }

        private static void TryDelete(string path)
        {
            if (File.Exists(path))
            {
                try { File.Delete(path); } catch { }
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

        public static async Task<string> UpdateEngineAsync(Action<string, int> reportProgress, CancellationToken ct)
        {
            await EnsureToolsAsync(reportProgress, ct);

            var psi = new ProcessStartInfo
            {
                FileName = YtDlpPath,
                Arguments = "-U",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start yt-dlp.");
            string output = await proc.StandardOutput.ReadToEndAsync(ct);
            string err = await proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);

            string result = (output + " " + err).Trim();
            return string.IsNullOrWhiteSpace(result) ? "yt-dlp engine is up to date." : result;
        }

        public static async Task DownloadMediaAsync(
            string rawVideoUrl,
            DownloadPreset preset,
            string? cookiesFilePath,
            Action<string, int> reportProgress,
            CancellationToken ct)
        {
            await EnsureToolsAsync(reportProgress, ct);

            string videoUrl = NormalizeVideoUrl(rawVideoUrl);
            Directory.CreateDirectory(DownloadsDir);
            string outputTemplate = Path.Combine(DownloadsDir, $"%(title).120B [{preset.Label}].%(ext)s");

            // First try with 16-connection aria2c accelerator for maximum bandwidth saturation
            if (File.Exists(Aria2Path))
            {
                var (ok, err) = await RunYtDlpProcessAsync(videoUrl, preset, outputTemplate, cookiesFilePath, useAria2: true, reportProgress, ct);
                if (ok || ct.IsCancellationRequested)
                {
                    if (ct.IsCancellationRequested) throw new OperationCanceledException();
                    reportProgress($"Saved {preset.Label} to Downloads folder!", 100);
                    return;
                }

                // If aria2c encountered a stream-specific issue (e.g. HLS-only stream), retry seamlessly with native multi-fragment downloader
                reportProgress($"Switching to native stream mode ({preset.Label})...", 5);
                var (okFallback, fallbackErr) = await RunYtDlpProcessAsync(videoUrl, preset, outputTemplate, cookiesFilePath, useAria2: false, reportProgress, ct);
                if (!okFallback)
                {
                    throw new Exception(string.IsNullOrWhiteSpace(fallbackErr) ? err : fallbackErr);
                }
            }
            else
            {
                var (ok, err) = await RunYtDlpProcessAsync(videoUrl, preset, outputTemplate, cookiesFilePath, useAria2: false, reportProgress, ct);
                if (!ok)
                {
                    throw new Exception(err);
                }
            }

            reportProgress($"Saved {preset.Label} to Downloads folder!", 100);
        }

        private static async Task<(bool Success, string ErrorMessage)> RunYtDlpProcessAsync(
            string videoUrl,
            DownloadPreset preset,
            string outputTemplate,
            string? cookiesFilePath,
            bool useAria2,
            Action<string, int> reportProgress,
            CancellationToken ct)
        {
            string cookieFlag = !string.IsNullOrWhiteSpace(cookiesFilePath) && File.Exists(cookiesFilePath)
                ? $"--cookies \"{cookiesFilePath}\" "
                : "";

            string accelFlags = useAria2
                ? $"--downloader \"{Aria2Path}\" --downloader-args \"aria2c:-x 16 -s 16 -k 1M --file-allocation=none --console-log-level=warn --summary-interval=1\" "
                : "--concurrent-fragments 16 ";

            string baseFlags =
                $"--js-runtimes \"deno:{DenoPath}\" " +
                $"--ffmpeg-location \"{ToolsDir}\" " +
                cookieFlag +
                accelFlags +
                "--retries 5 --fragment-retries 5 --no-part --no-playlist --no-mtime --no-warnings --force-overwrites --newline";

            string args;
            if (preset.IsAudio)
            {
                args =
                    $"{baseFlags} " +
                    $"-f \"bestaudio[ext=m4a]/bestaudio\" -x --audio-format mp3 --audio-quality {preset.AudioQuality} " +
                    $"--postprocessor-args \"ffmpeg:-threads 0\" " +
                    $"-o \"{outputTemplate}\" \"{videoUrl}\"";
            }
            else
            {
                string formatSelector = preset.MaxHeight > 0
                    ? $"bv*[height<={preset.MaxHeight}][ext=mp4]+ba[ext=m4a]/bv*[height<={preset.MaxHeight}]+ba/b[height<={preset.MaxHeight}]/b"
                    : "bv*[ext=mp4]+ba[ext=m4a]/bv*+ba/b";

                args =
                    $"{baseFlags} " +
                    $"-f \"{formatSelector}\" --merge-output-format mp4 " +
                    $"-o \"{outputTemplate}\" \"{videoUrl}\"";
            }

            reportProgress($"Fetching {preset.Label}...", 2);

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

            // Matches both yt-dlp ([download] 45.2% ... at 12.5MiB/s) and aria2c ((45%) CN:16 DL:12.5MiB)
            var ytPctRegex = new Regex(@"\[download\]\s+(\d{1,3}(?:\.\d+)?)%(?:.*?at\s+([^\s]+/s))?", RegexOptions.Compiled | RegexOptions.IgnoreCase);
            var ariaPctRegex = new Regex(@"\(\s*(\d{1,3})%\).*?DL:([^\s\]]+)", RegexOptions.Compiled);
            string lastError = "";

            var stdoutTask = Task.Run(async () =>
            {
                string? line;
                while ((line = await proc.StandardOutput.ReadLineAsync(ct)) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    var ytMatch = ytPctRegex.Match(line);
                    if (ytMatch.Success && double.TryParse(ytMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ytPct))
                    {
                        int pct = (int)Math.Clamp(ytPct, 0, 100);
                        string speed = ytMatch.Groups[2].Success ? $" • {ytMatch.Groups[2].Value}" : "";
                        reportProgress($"Downloading {preset.Label}{speed}", pct);
                        continue;
                    }

                    var ariaMatch = ariaPctRegex.Match(line);
                    if (ariaMatch.Success && int.TryParse(ariaMatch.Groups[1].Value, out int ariaPct))
                    {
                        int pct = Math.Clamp(ariaPct, 0, 100);
                        string speed = ariaMatch.Groups[2].Success ? $" • {ariaMatch.Groups[2].Value}/s" : "";
                        reportProgress($"Downloading {preset.Label}{speed}", pct);
                        continue;
                    }

                    if (line.Contains("[Merger]", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains("[ExtractAudio]", StringComparison.OrdinalIgnoreCase))
                    {
                        reportProgress($"Finalizing {preset.Label}...", 97);
                    }
                }
            }, ct);

            var stderrTask = Task.Run(async () =>
            {
                string? line;
                while ((line = await proc.StandardError.ReadLineAsync(ct)) != null)
                {
                    if (!string.IsNullOrWhiteSpace(line) &&
                        !line.StartsWith("WARNING:", StringComparison.OrdinalIgnoreCase))
                    {
                        lastError = line;
                    }
                }
            }, ct);

            await Task.WhenAll(stdoutTask, stderrTask, proc.WaitForExitAsync(ct));

            if (ct.IsCancellationRequested)
            {
                return (false, "Cancelled");
            }

            if (proc.ExitCode != 0)
            {
                return (false, string.IsNullOrWhiteSpace(lastError)
                    ? $"Download exited with code {proc.ExitCode}."
                    : lastError);
            }

            return (true, "");
        }
    }
}

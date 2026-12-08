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
        private const string DenoZipUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";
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
            client.DefaultRequestHeaders.UserAgent.ParseAdd("CleanTubeTurbo/5.0");
            return client;
        }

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
        public static string DenoPath => Path.Combine(ToolsDir, "deno.exe");
        public static string FfmpegPath => Path.Combine(ToolsDir, "ffmpeg.exe");

        public static bool AreToolsReady =>
            File.Exists(YtDlpPath) && File.Exists(DenoPath) && File.Exists(FfmpegPath);

        /// <summary>
        /// Strips playlist/tracking parameters so yt-dlp extracts the single video 2x-3x faster.
        /// </summary>
        public static string NormalizeVideoUrl(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)) return rawUrl;
            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)) return rawUrl.Trim();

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

                var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
                string? v = query["v"];
                if (!string.IsNullOrEmpty(v))
                    return $"https://www.youtube.com/watch?v={v}";
            }

            return rawUrl.Trim();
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
                int pFfmpeg = File.Exists(FfmpegPath) ? 100 : 0;

                void UpdateSetupProgress(string stage)
                {
                    int overall = (pYt + pDeno + pFfmpeg) / 3;
                    reportProgress($"One-time engine setup ({overall}%): {stage}", overall);
                }

                var tasks = new System.Collections.Generic.List<Task>();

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
                        string tempDenoZip = Path.Combine(ToolsDir, "deno_win64.zip");
                        try
                        {
                            await DownloadFileAsync(DenoZipUrl, tempDenoZip, pct =>
                            {
                                pDeno = (int)(pct * 0.9);
                                UpdateSetupProgress("downloading JS runtime (Deno)...");
                            }, ct);

                            using var archive = ZipFile.OpenRead(tempDenoZip);
                            foreach (var entry in archive.Entries)
                            {
                                if (entry.Name.Equals("deno.exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    entry.ExtractToFile(DenoPath, overwrite: true);
                                    break;
                                }
                            }
                            pDeno = 100;
                        }
                        finally
                        {
                            if (File.Exists(tempDenoZip))
                            {
                                try { File.Delete(tempDenoZip); } catch { }
                            }
                        }
                    }, ct));
                }

                if (!File.Exists(FfmpegPath))
                {
                    tasks.Add(Task.Run(async () =>
                    {
                        string tempFfmpegZip = Path.Combine(ToolsDir, "ffmpeg_win64.zip");
                        try
                        {
                            try
                            {
                                await DownloadFileAsync(FfmpegPrimaryUrl, tempFfmpegZip, pct =>
                                {
                                    pFfmpeg = (int)(pct * 0.85);
                                    UpdateSetupProgress("downloading FFmpeg...");
                                }, ct);
                            }
                            catch
                            {
                                await DownloadFileAsync(FfmpegFallbackUrl, tempFfmpegZip, pct =>
                                {
                                    pFfmpeg = (int)(pct * 0.85);
                                    UpdateSetupProgress("downloading FFmpeg (mirror)...");
                                }, ct);
                            }

                            UpdateSetupProgress("extracting FFmpeg...");
                            using var archive = ZipFile.OpenRead(tempFfmpegZip);
                            foreach (var entry in archive.Entries)
                            {
                                if (entry.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    entry.ExtractToFile(FfmpegPath, overwrite: true);
                                    break;
                                }
                            }
                            pFfmpeg = 100;
                        }
                        finally
                        {
                            if (File.Exists(tempFfmpegZip))
                            {
                                try { File.Delete(tempFfmpegZip); } catch { }
                            }
                        }
                    }, ct));
                }

                await Task.WhenAll(tasks);
                reportProgress("Engine ready!", 100);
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
            Action<string, int> reportProgress,
            CancellationToken ct)
        {
            await EnsureToolsAsync(reportProgress, ct);

            string videoUrl = NormalizeVideoUrl(rawVideoUrl);
            Directory.CreateDirectory(DownloadsDir);
            string outputTemplate = Path.Combine(DownloadsDir, $"%(title).120B [{preset.Label}].%(ext)s");

            // 2026 yt-dlp high-speed configuration:
            // - Uses Deno JS runtime to solve YouTube EJS challenges (prevents 403 & throttling)
            // - Uses 8 concurrent fragments (-N 8) without artificial chunk-size throttling
            string baseFlags =
                $"--js-runtimes \"deno:{DenoPath}\" " +
                $"--ffmpeg-location \"{ToolsDir}\" " +
                $"--concurrent-fragments 8 --retries 5 --fragment-retries 5 " +
                $"--no-part --no-playlist --no-mtime --no-warnings --force-overwrites --newline";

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

            reportProgress($"Connecting to YouTube ({preset.Label})...", 2);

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
                string? line;
                while ((line = await proc.StandardOutput.ReadLineAsync(ct)) != null)
                {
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
                throw new OperationCanceledException();
            }

            if (proc.ExitCode != 0)
            {
                throw new Exception(string.IsNullOrWhiteSpace(lastError)
                    ? $"yt-dlp exited with code {proc.ExitCode}."
                    : lastError);
            }

            reportProgress($"Saved {preset.Label} to Downloads\\CleanTube", 100);
        }
    }
}

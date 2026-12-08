using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CleanTubeTurbo
{
    public class MainForm : Form
    {
        private sealed class BrowserTab
        {
            public WebView2 WebView { get; init; } = null!;
            public Panel HeaderPanel { get; init; } = null!;
            public Label TitleLabel { get; init; } = null!;
            public Button CloseButton { get; init; } = null!;
            public string Title { get; set; } = "Tab";
        }

        private sealed class DarkMenuColors : ProfessionalColorTable
        {
            public override Color MenuItemSelected => Color.FromArgb(48, 48, 48);
            public override Color MenuItemBorder => Color.FromArgb(64, 64, 64);
            public override Color MenuBorder => Color.FromArgb(45, 45, 45);
            public override Color ToolStripDropDownBackground => Color.FromArgb(24, 24, 24);
            public override Color ImageMarginGradientBegin => Color.FromArgb(24, 24, 24);
            public override Color ImageMarginGradientMiddle => Color.FromArgb(24, 24, 24);
            public override Color ImageMarginGradientEnd => Color.FromArgb(24, 24, 24);
        }

        private readonly Panel tabStripPanel;
        private readonly FlowLayoutPanel tabFlow;
        private readonly Button btnAddTab;

        private readonly Panel topBar;
        private readonly Button btnBack;
        private readonly Button btnForward;
        private readonly Button btnReload;
        private readonly Button btnYouTubeHome;
        private readonly Button btnFacebookTab;
        private readonly Button btnDownloadMp3;
        private readonly Button btnDownloadVideo;
        private readonly Button btnAdBlock;
        private readonly Button btnSponsorBlock;
        private readonly Button btnPin;
        private readonly Button btnMoreMenu;

        private readonly ContextMenuStrip videoResolutionMenu;
        private readonly ContextMenuStrip moreOptionsMenu;

        // Clear, High-Visibility Bottom Download Progress Bar
        private readonly Panel downloadBar;
        private readonly Label lblDownloadStatus;
        private readonly ModernProgressBar dlProgressBar;
        private readonly Button btnOpenFolder;
        private readonly Button btnCancelDownload;
        private CancellationTokenSource? downloadCts;
        private bool isBusyDownloading = false;

        private readonly Panel contentHost;
        private readonly List<BrowserTab> tabs = new();
        private BrowserTab? activeTab;
        private CoreWebView2Environment? sharedEnv;

        private bool adBlockEnabled = true;
        private bool sponsorBlockEnabled = true;
        private bool isFullscreen = false;
        private FormWindowState previousWindowState = FormWindowState.Normal;
        private FormBorderStyle previousBorderStyle = FormBorderStyle.Sizable;
        private Rectangle previousBounds;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        public MainForm()
        {
            Text = "CleanTube Turbo";
            Width = 1260;
            Height = 780;
            MinimumSize = new Size(800, 500);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(15, 15, 15);
            KeyPreview = true;

            EnableDarkTitleBar();

            // 1. Browser-Style Dark Tab Strip
            tabStripPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 34,
                BackColor = Color.FromArgb(10, 10, 10),
                Padding = new Padding(6, 4, 6, 0)
            };

            tabFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoScroll = false,
                BackColor = Color.Transparent
            };

            btnAddTab = new Button
            {
                Text = "+",
                Width = 30,
                Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(26, 26, 26),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(4, 1, 0, 0),
                TabStop = false
            };
            btnAddTab.FlatAppearance.BorderSize = 0;
            btnAddTab.FlatAppearance.MouseOverBackColor = Color.FromArgb(52, 52, 52);
            var addTip = new ToolTip();
            addTip.SetToolTip(btnAddTab, "New YouTube Tab (Ctrl+T)");

            tabFlow.Controls.Add(btnAddTab);
            tabStripPanel.Controls.Add(tabFlow);

            // 2. Clean Professional Toolbar (YouTube + Facebook + One-Click Downloads)
            topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Color.FromArgb(18, 18, 18),
                Padding = new Padding(6, 5, 6, 5)
            };

            btnBack = CreateToolbarButton("◀", "Back (Alt+Left)", 30);
            btnForward = CreateToolbarButton("▶", "Forward (Alt+Right)", 30);
            btnReload = CreateToolbarButton("↻", "Reload (F5)", 30);
            btnYouTubeHome = CreateToolbarButton("▶ YouTube", "Open / Switch to YouTube", 78, Color.FromArgb(44, 44, 44));
            btnFacebookTab = CreateToolbarButton("f Facebook", "Open / Switch to Facebook (Groups, Reels, Profiles)", 84, Color.FromArgb(24, 119, 242));
            btnDownloadMp3 = CreateToolbarButton("🎵 MP3", "One-click fast MP3 download to Downloads folder (Ctrl+M)", 74, Color.FromArgb(196, 12, 48));
            btnDownloadVideo = CreateToolbarButton("⬇ Video ▾", "Select resolution & download MP4 to Downloads folder (Ctrl+D)", 90, Color.FromArgb(0, 150, 80));
            btnAdBlock = CreateToolbarButton("AdBlock: ON", "Toggle YouTube Ad Blocker", 84, Color.FromArgb(24, 92, 55));
            btnSponsorBlock = CreateToolbarButton("Sponsor: ON", "Auto-skip YouTube sponsors", 86, Color.FromArgb(24, 92, 55));
            btnPin = CreateToolbarButton("Pin: OFF", "Always on Top (Ctrl+P)", 66);
            btnMoreMenu = CreateToolbarButton("⚙", "More tools & updates", 30);

            // Resolution Dropdown Menu
            videoResolutionMenu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
                ShowImageMargin = false,
                BackColor = Color.FromArgb(24, 24, 24),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f)
            };

            AddResolutionMenuItem("360p (Fast / Small)", new DownloadPreset("360p", false, 360));
            AddResolutionMenuItem("480p (SD)", new DownloadPreset("480p", false, 480));
            AddResolutionMenuItem("720p (HD)", new DownloadPreset("720p HD", false, 720));
            AddResolutionMenuItem("1080p (Full HD)", new DownloadPreset("1080p", false, 1080));
            AddResolutionMenuItem("1440p (2K)", new DownloadPreset("1440p 2K", false, 1440));
            AddResolutionMenuItem("2160p (4K UHD)", new DownloadPreset("2160p 4K", false, 2160));
            videoResolutionMenu.Items.Add(new ToolStripSeparator());
            AddResolutionMenuItem("Best Available Quality (MP4)", new DownloadPreset("Best MP4", false, 0));

            // More Tools Dropdown Menu
            moreOptionsMenu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
                ShowImageMargin = false,
                BackColor = Color.FromArgb(24, 24, 24),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.2f)
            };

            var itemOpenFolder = new ToolStripMenuItem("Open Downloads Folder") { ForeColor = Color.White };
            itemOpenFolder.Click += (_, _) => OpenDownloadsFolder();

            var itemPasteMp3 = new ToolStripMenuItem("Download Copied Link (MP3)") { ForeColor = Color.White };
            itemPasteMp3.Click += (_, _) => DownloadFromClipboard(isVideo: false);

            var itemPasteVideo = new ToolStripMenuItem("Download Copied Link (1080p MP4)") { ForeColor = Color.White };
            itemPasteVideo.Click += (_, _) => DownloadFromClipboard(isVideo: true);

            var itemUpdateEngine = new ToolStripMenuItem("Update Downloader Engine (yt-dlp)") { ForeColor = Color.White };
            itemUpdateEngine.Click += async (_, _) => await RunEngineUpdateAsync();

            moreOptionsMenu.Items.Add(itemOpenFolder);
            moreOptionsMenu.Items.Add(new ToolStripSeparator());
            moreOptionsMenu.Items.Add(itemPasteMp3);
            moreOptionsMenu.Items.Add(itemPasteVideo);
            moreOptionsMenu.Items.Add(new ToolStripSeparator());
            moreOptionsMenu.Items.Add(itemUpdateEngine);

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.Transparent
            };

            flow.Controls.AddRange(new Control[]
            {
                btnBack, btnForward, btnReload,
                btnYouTubeHome, btnFacebookTab,
                btnDownloadMp3, btnDownloadVideo,
                btnAdBlock, btnSponsorBlock, btnPin, btnMoreMenu
            });

            topBar.Controls.Add(flow);

            // 3. High-Visibility Custom Download Progress Bar
            downloadBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                BackColor = Color.FromArgb(22, 22, 22),
                Padding = new Padding(12, 7, 10, 7),
                Visible = false
            };
            downloadBar.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(48, 48, 48), 1);
                e.Graphics.DrawLine(pen, 0, 0, downloadBar.Width, 0);
            };

            lblDownloadStatus = new Label
            {
                Text = "Ready",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Regular),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };

            dlProgressBar = new ModernProgressBar
            {
                Dock = DockStyle.Right,
                Width = 230,
                Value = 0,
                Margin = new Padding(8, 0, 8, 0)
            };

            var spacer1 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = Color.Transparent };
            var spacer2 = new Panel { Dock = DockStyle.Right, Width = 6, BackColor = Color.Transparent };

            btnOpenFolder = CreateToolbarButton("Open Downloads", "Open Windows Downloads folder", 104, Color.FromArgb(42, 42, 42));
            btnOpenFolder.Dock = DockStyle.Right;
            btnOpenFolder.Click += (_, _) => OpenDownloadsFolder();

            btnCancelDownload = CreateToolbarButton("✕", "Cancel / Hide bar", 30, Color.FromArgb(95, 30, 30));
            btnCancelDownload.Dock = DockStyle.Right;
            btnCancelDownload.Click += (_, _) =>
            {
                if (isBusyDownloading)
                {
                    downloadCts?.Cancel();
                }
                else
                {
                    downloadBar.Visible = false;
                }
            };

            downloadBar.Controls.Add(lblDownloadStatus);
            downloadBar.Controls.Add(spacer1);
            downloadBar.Controls.Add(dlProgressBar);
            downloadBar.Controls.Add(spacer2);
            downloadBar.Controls.Add(btnOpenFolder);
            downloadBar.Controls.Add(btnCancelDownload);

            // 4. Multi-Tab WebView2 Host
            contentHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(15, 15, 15)
            };

            Controls.Add(contentHost);
            Controls.Add(downloadBar);
            Controls.Add(topBar);
            Controls.Add(tabStripPanel);

            WireEvents();
            Load += async (_, _) =>
            {
                VideoDownloader.PrewarmToolsInBackground();
                await InitializeDefaultTabsAsync();
            };
        }

        private void AddResolutionMenuItem(string label, DownloadPreset preset)
        {
            var item = new ToolStripMenuItem(label) { ForeColor = Color.White };
            item.Click += async (_, _) => await StartActiveTabDownloadAsync(preset);
            videoResolutionMenu.Items.Add(item);
        }

        private static void OpenDownloadsFolder()
        {
            try
            {
                Directory.CreateDirectory(VideoDownloader.DownloadsDir);
                Process.Start(new ProcessStartInfo("explorer.exe", VideoDownloader.DownloadsDir) { UseShellExecute = true });
            }
            catch { }
        }

        private void DownloadFromClipboard(bool isVideo)
        {
            string clip = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
            if (!Uri.TryCreate(clip, UriKind.Absolute, out _))
            {
                MessageBox.Show("Copy a video link (YouTube, Facebook, Reel, etc.) first, then try again.", "CleanTube Turbo",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var preset = isVideo
                ? new DownloadPreset("1080p", false, 1080)
                : new DownloadPreset("MP3", true, 0, "2");
            _ = RunBackgroundDownloadAsync(clip, preset);
        }

        private void EnableDarkTitleBar()
        {
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            }
            catch { }
        }

        private static Button CreateToolbarButton(string text, string tooltip, int width, Color? backColor = null)
        {
            var btn = new Button
            {
                Text = text,
                Width = width,
                Height = 26,
                FlatStyle = FlatStyle.Flat,
                BackColor = backColor ?? Color.FromArgb(34, 34, 34),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.3f, backColor.HasValue ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 5, 0),
                TabStop = false
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(55, 55, 55);
            var tip = new ToolTip();
            tip.SetToolTip(btn, tooltip);
            return btn;
        }

        private void WireEvents()
        {
            btnAddTab.Click += async (_, _) => await AddTabAsync("https://www.youtube.com", "YouTube", switchToTab: true);

            btnBack.Click += (_, _) =>
            {
                if (activeTab?.WebView.CoreWebView2?.CanGoBack == true)
                    activeTab.WebView.CoreWebView2.GoBack();
            };

            btnForward.Click += (_, _) =>
            {
                if (activeTab?.WebView.CoreWebView2?.CanGoForward == true)
                    activeTab.WebView.CoreWebView2.GoForward();
            };

            btnReload.Click += (_, _) => activeTab?.WebView.CoreWebView2?.Reload();

            btnYouTubeHome.Click += async (_, _) =>
            {
                var ytTab = tabs.Find(t => (t.WebView.CoreWebView2?.Source ?? "").Contains("youtube.com", StringComparison.OrdinalIgnoreCase));
                if (ytTab != null)
                {
                    SwitchToTab(ytTab);
                }
                else
                {
                    await AddTabAsync("https://www.youtube.com", "YouTube", switchToTab: true);
                }
            };

            btnFacebookTab.Click += async (_, _) =>
            {
                var fbTab = tabs.Find(t => (t.WebView.CoreWebView2?.Source ?? "").Contains("facebook.com", StringComparison.OrdinalIgnoreCase));
                if (fbTab != null)
                {
                    SwitchToTab(fbTab);
                }
                else
                {
                    await AddTabAsync("https://www.facebook.com", "Facebook", switchToTab: true);
                }
            };

            btnDownloadMp3.Click += async (_, _) =>
                await StartActiveTabDownloadAsync(new DownloadPreset("MP3", true, 0, "2"));

            btnDownloadVideo.Click += (_, _) =>
                videoResolutionMenu.Show(btnDownloadVideo, new Point(0, btnDownloadVideo.Height));

            btnMoreMenu.Click += (_, _) =>
                moreOptionsMenu.Show(btnMoreMenu, new Point(0, btnMoreMenu.Height));

            btnAdBlock.Click += async (_, _) =>
            {
                adBlockEnabled = !adBlockEnabled;
                btnAdBlock.Text = adBlockEnabled ? "AdBlock: ON" : "AdBlock: OFF";
                btnAdBlock.BackColor = adBlockEnabled ? Color.FromArgb(24, 92, 55) : Color.FromArgb(110, 35, 35);
                foreach (var tab in tabs)
                {
                    if (tab.WebView.CoreWebView2 != null)
                    {
                        await tab.WebView.CoreWebView2.ExecuteScriptAsync($"window.__ctAdBlock = {(adBlockEnabled ? "true" : "false")};");
                    }
                }
                activeTab?.WebView.CoreWebView2?.Reload();
            };

            btnSponsorBlock.Click += async (_, _) =>
            {
                sponsorBlockEnabled = !sponsorBlockEnabled;
                btnSponsorBlock.Text = sponsorBlockEnabled ? "Sponsor: ON" : "Sponsor: OFF";
                btnSponsorBlock.BackColor = sponsorBlockEnabled ? Color.FromArgb(24, 92, 55) : Color.FromArgb(50, 50, 50);
                foreach (var tab in tabs)
                {
                    if (tab.WebView.CoreWebView2 != null)
                    {
                        await tab.WebView.CoreWebView2.ExecuteScriptAsync($"window.__ctSponsorBlock = {(sponsorBlockEnabled ? "true" : "false")};");
                    }
                }
            };

            btnPin.Click += (_, _) => ToggleAlwaysOnTop();

            KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.F11)
                {
                    SetFullscreen(!isFullscreen);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.F5)
                {
                    activeTab?.WebView.CoreWebView2?.Reload();
                    e.Handled = true;
                }
                else if (e.Control && e.KeyCode == Keys.T)
                {
                    await AddTabAsync("https://www.youtube.com", "YouTube", switchToTab: true);
                    e.Handled = true;
                }
                else if (e.Control && e.KeyCode == Keys.W)
                {
                    if (activeTab != null) CloseTab(activeTab);
                    e.Handled = true;
                }
                else if (e.Control && e.KeyCode == Keys.Tab)
                {
                    if (tabs.Count > 1 && activeTab != null)
                    {
                        int next = (tabs.IndexOf(activeTab) + 1) % tabs.Count;
                        SwitchToTab(tabs[next]);
                    }
                    e.Handled = true;
                }
                else if (e.Control && e.KeyCode == Keys.M)
                {
                    await StartActiveTabDownloadAsync(new DownloadPreset("MP3", true, 0, "2"));
                    e.Handled = true;
                }
                else if (e.Control && e.KeyCode == Keys.D)
                {
                    btnDownloadVideo.PerformClick();
                    e.Handled = true;
                }
                else if (e.Control && e.KeyCode == Keys.P)
                {
                    ToggleAlwaysOnTop();
                    e.Handled = true;
                }
                else if (e.Alt && e.KeyCode == Keys.Home)
                {
                    activeTab?.WebView.CoreWebView2?.Navigate("https://www.youtube.com");
                    e.Handled = true;
                }
            };
        }

        private async Task<string> ResolveDownloadUrlForActiveTabAsync()
        {
            var core = activeTab?.WebView.CoreWebView2;
            string currentUrl = core?.Source ?? "";
            if (core == null || string.IsNullOrWhiteSpace(currentUrl)) return currentUrl;

            // If user is scrolling a Facebook Group / Page / Profile feed, grab the visible playing video's post link!
            if (currentUrl.Contains("facebook.com", StringComparison.OrdinalIgnoreCase) &&
                !IsDirectFacebookVideoUrl(currentUrl))
            {
                try
                {
                    string rawJson = await core.ExecuteScriptAsync("window.__ctGetActiveFacebookVideoUrl ? window.__ctGetActiveFacebookVideoUrl() : ''");
                    string detected = JsonSerializer.Deserialize<string>(rawJson) ?? "";
                    if (!string.IsNullOrWhiteSpace(detected) && detected.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    {
                        return detected;
                    }
                }
                catch { }
            }

            return currentUrl;
        }

        private async Task StartActiveTabDownloadAsync(DownloadPreset preset)
        {
            string url = await ResolveDownloadUrlForActiveTabAsync();
            if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("Open a video on YouTube or Facebook first, or right-click any video.", "CleanTube Turbo",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            await RunBackgroundDownloadAsync(url, preset);
        }

        private async Task<string?> ExportCookiesIfNeededAsync(string url)
        {
            try
            {
                var core = activeTab?.WebView.CoreWebView2;
                if (core == null) return null;

                bool isFacebook = url.Contains("facebook.com", StringComparison.OrdinalIgnoreCase) ||
                                  url.Contains("fb.watch", StringComparison.OrdinalIgnoreCase);
                if (!isFacebook) return null;

                var cookies = await core.CookieManager.GetCookiesAsync("https://www.facebook.com");
                if (cookies == null || cookies.Count == 0) return null;

                var sb = new StringBuilder();
                sb.AppendLine("# Netscape HTTP Cookie File");
                foreach (var c in cookies)
                {
                    string domain = c.Domain.StartsWith('.') ? c.Domain : "." + c.Domain;
                    string includeSubdomains = "TRUE";
                    string path = string.IsNullOrEmpty(c.Path) ? "/" : c.Path;
                    string secure = c.IsSecure ? "TRUE" : "FALSE";
                    long expires = c.Expires > DateTime.UnixEpoch
                        ? new DateTimeOffset(c.Expires).ToUnixTimeSeconds()
                        : DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();
                    sb.AppendLine($"{domain}\t{includeSubdomains}\t{path}\t{secure}\t{expires}\t{c.Name}\t{c.Value}");
                }

                string cookieFile = Path.Combine(Path.GetTempPath(), $"ct_fb_cookies_{Guid.NewGuid():N}.txt");
                await File.WriteAllTextAsync(cookieFile, sb.ToString());
                return cookieFile;
            }
            catch
            {
                return null;
            }
        }

        private async Task RunBackgroundDownloadAsync(string url, DownloadPreset preset)
        {
            if (isBusyDownloading)
            {
                MessageBox.Show("A download is already in progress. Wait for it to finish or click ✕ to cancel.",
                    "CleanTube Turbo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            downloadCts?.Dispose();
            downloadCts = new CancellationTokenSource();
            isBusyDownloading = true;
            downloadBar.Visible = true;
            dlProgressBar.FillColor = preset.IsAudio ? Color.FromArgb(220, 38, 70) : Color.FromArgb(0, 184, 92);
            dlProgressBar.Value = 0;
            dlProgressBar.OverlayText = "0%";
            lblDownloadStatus.Text = $"Preparing {preset.Label}...";

            string? cookieFile = null;
            try
            {
                cookieFile = await ExportCookiesIfNeededAsync(url);

                await VideoDownloader.DownloadMediaAsync(
                    url,
                    preset,
                    cookieFile,
                    (status, pct) =>
                    {
                        if (!IsDisposed)
                        {
                            BeginInvoke(() =>
                            {
                                lblDownloadStatus.Text = status;
                                dlProgressBar.Value = Math.Clamp(pct, 0, 100);
                            });
                        }
                    },
                    downloadCts.Token);
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                {
                    lblDownloadStatus.Text = "Download cancelled.";
                    dlProgressBar.Value = 0;
                    dlProgressBar.OverlayText = "Cancelled";
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    lblDownloadStatus.Text = "Error: " + ex.Message;
                    dlProgressBar.OverlayText = "Failed";
                }
            }
            finally
            {
                isBusyDownloading = false;
                if (!string.IsNullOrEmpty(cookieFile) && File.Exists(cookieFile))
                {
                    try { File.Delete(cookieFile); } catch { }
                }
            }
        }

        private async Task RunEngineUpdateAsync()
        {
            if (isBusyDownloading) return;

            downloadCts?.Dispose();
            downloadCts = new CancellationTokenSource();
            isBusyDownloading = true;
            downloadBar.Visible = true;
            dlProgressBar.FillColor = Color.FromArgb(33, 150, 243);
            dlProgressBar.Value = 25;
            dlProgressBar.OverlayText = "Updating...";
            lblDownloadStatus.Text = "Updating yt-dlp engine...";

            try
            {
                string msg = await VideoDownloader.UpdateEngineAsync((status, pct) =>
                {
                    if (!IsDisposed)
                    {
                        BeginInvoke(() =>
                        {
                            dlProgressBar.Value = Math.Clamp(pct, 0, 100);
                            lblDownloadStatus.Text = status;
                        });
                    }
                }, downloadCts.Token);

                if (!IsDisposed)
                {
                    dlProgressBar.Value = 100;
                    dlProgressBar.OverlayText = "Updated";
                    lblDownloadStatus.Text = msg;
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    dlProgressBar.Value = 0;
                    dlProgressBar.OverlayText = "Error";
                    lblDownloadStatus.Text = "Update error: " + ex.Message;
                }
            }
            finally
            {
                isBusyDownloading = false;
            }
        }

        private static bool IsLikelyVideoLink(string url)
        {
            return url.Contains("youtube.com/watch", StringComparison.OrdinalIgnoreCase) ||
                   url.Contains("youtu.be/", StringComparison.OrdinalIgnoreCase) ||
                   url.Contains("youtube.com/shorts/", StringComparison.OrdinalIgnoreCase) ||
                   IsDirectFacebookVideoUrl(url);
        }

        private static bool IsDirectFacebookVideoUrl(string url)
        {
            return url.Contains("facebook.com/watch", StringComparison.OrdinalIgnoreCase) ||
                   url.Contains("facebook.com/reel/", StringComparison.OrdinalIgnoreCase) ||
                   url.Contains("facebook.com/share/r/", StringComparison.OrdinalIgnoreCase) ||
                   url.Contains("facebook.com/share/v/", StringComparison.OrdinalIgnoreCase) ||
                   url.Contains("/videos/", StringComparison.OrdinalIgnoreCase) ||
                   url.Contains("fb.watch/", StringComparison.OrdinalIgnoreCase);
        }

        private void ToggleAlwaysOnTop()
        {
            TopMost = !TopMost;
            btnPin.Text = TopMost ? "Pin: ON" : "Pin: OFF";
            btnPin.BackColor = TopMost ? Color.FromArgb(30, 80, 140) : Color.FromArgb(34, 34, 34);
        }

        private void SetFullscreen(bool fullscreen)
        {
            if (isFullscreen == fullscreen) return;
            isFullscreen = fullscreen;

            if (fullscreen)
            {
                previousWindowState = WindowState;
                previousBorderStyle = FormBorderStyle;
                previousBounds = Bounds;

                tabStripPanel.Visible = false;
                topBar.Visible = false;
                downloadBar.Visible = false;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Normal;
                Bounds = Screen.FromControl(this).Bounds;
            }
            else
            {
                FormBorderStyle = previousBorderStyle;
                WindowState = previousWindowState;
                if (previousWindowState == FormWindowState.Normal)
                {
                    Bounds = previousBounds;
                }
                topBar.Visible = true;
                tabStripPanel.Visible = true;
                if (isBusyDownloading) downloadBar.Visible = true;
            }
        }

        private async Task InitializeDefaultTabsAsync()
        {
            try
            {
                string userDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CleanTubeTurbo",
                    "WebView2Cache"
                );

                var options = new CoreWebView2EnvironmentOptions(
                    "--autoplay-policy=no-user-gesture-required " +
                    "--enable-gpu-rasterization " +
                    "--disable-background-timer-throttling"
                );

                sharedEnv = await CoreWebView2Environment.CreateAsync(null, userDataFolder, options);

                // Open YouTube as Tab 1 and Facebook as Tab 2 by default
                await AddTabAsync("https://www.youtube.com", "YouTube", switchToTab: true);
                await AddTabAsync("https://www.facebook.com", "Facebook", switchToTab: false);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Could not start Microsoft Edge WebView2 Runtime.\n\n" + ex.Message,
                    "CleanTube Turbo",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
        }

        private async Task AddTabAsync(string url, string initialTitle, bool switchToTab)
        {
            if (sharedEnv == null) return;

            var wv = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(15, 15, 15),
                Visible = false
            };

            var headerPanel = new Panel
            {
                Width = 172,
                Height = 29,
                BackColor = Color.FromArgb(24, 24, 24),
                Margin = new Padding(0, 1, 4, 0),
                Padding = new Padding(8, 0, 4, 0),
                Cursor = Cursors.Hand
            };

            var titleLabel = new Label
            {
                Text = initialTitle,
                ForeColor = Color.FromArgb(210, 210, 210),
                Font = new Font("Segoe UI", 8.5f),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Cursor = Cursors.Hand
            };

            var closeBtn = new Button
            {
                Text = "×",
                Dock = DockStyle.Right,
                Width = 22,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(170, 170, 170),
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                TabStop = false
            };
            closeBtn.FlatAppearance.BorderSize = 0;
            closeBtn.FlatAppearance.MouseOverBackColor = Color.FromArgb(70, 70, 70);

            headerPanel.Controls.Add(titleLabel);
            headerPanel.Controls.Add(closeBtn);

            var tab = new BrowserTab
            {
                WebView = wv,
                HeaderPanel = headerPanel,
                TitleLabel = titleLabel,
                CloseButton = closeBtn,
                Title = initialTitle
            };

            headerPanel.Click += (_, _) => SwitchToTab(tab);
            titleLabel.Click += (_, _) => SwitchToTab(tab);
            headerPanel.MouseUp += (_, e) => { if (e.Button == MouseButtons.Middle) CloseTab(tab); };
            titleLabel.MouseUp += (_, e) => { if (e.Button == MouseButtons.Middle) CloseTab(tab); };
            closeBtn.Click += (_, _) => CloseTab(tab);

            tabs.Add(tab);
            contentHost.Controls.Add(wv);

            tabFlow.Controls.Add(headerPanel);
            tabFlow.Controls.SetChildIndex(headerPanel, tabFlow.Controls.IndexOf(btnAddTab));

            if (switchToTab || activeTab == null)
            {
                SwitchToTab(tab);
            }

            await wv.EnsureCoreWebView2Async(sharedEnv);
            ConfigureCoreWebView(tab);
            wv.CoreWebView2.Navigate(url);
        }

        private void SwitchToTab(BrowserTab target)
        {
            activeTab = target;
            foreach (var tab in tabs)
            {
                bool isActive = tab == target;
                tab.WebView.Visible = isActive;
                tab.HeaderPanel.BackColor = isActive ? Color.FromArgb(38, 38, 38) : Color.FromArgb(20, 20, 20);
                tab.TitleLabel.ForeColor = isActive ? Color.White : Color.FromArgb(165, 165, 165);
                tab.TitleLabel.Font = new Font("Segoe UI", 8.5f, isActive ? FontStyle.Bold : FontStyle.Regular);
            }
            target.WebView.BringToFront();
            Text = string.IsNullOrWhiteSpace(target.Title) ? "CleanTube Turbo" : $"{target.Title} - CleanTube Turbo";
        }

        private void CloseTab(BrowserTab tab)
        {
            if (tabs.Count <= 1)
            {
                tab.WebView.CoreWebView2?.Navigate("https://www.youtube.com");
                return;
            }

            int idx = tabs.IndexOf(tab);
            tabs.Remove(tab);
            tabFlow.Controls.Remove(tab.HeaderPanel);
            contentHost.Controls.Remove(tab.WebView);
            tab.HeaderPanel.Dispose();
            tab.WebView.Dispose();

            if (activeTab == tab)
            {
                int nextIdx = Math.Clamp(idx, 0, tabs.Count - 1);
                SwitchToTab(tabs[nextIdx]);
            }
        }

        private void ConfigureCoreWebView(BrowserTab tab)
        {
            var core = tab.WebView.CoreWebView2;

            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.IsZoomControlEnabled = true;
            core.Settings.AreBrowserAcceleratorKeysEnabled = true;

            // Block ad network requests ONLY on YouTube so Facebook login/media stays 100% intact
            string[] ytAdFilters =
            {
                "*://*.doubleclick.net/*",
                "*://*.googlesyndication.com/*",
                "*://*.googleadservices.com/*",
                "*://*.adservice.google.com/*",
                "*://*.adservice.google.ca/*",
                "*://*.youtube.com/pagead/*",
                "*://*.youtube.com/ptracking*",
                "*://*.youtube.com/api/stats/ads*",
                "*://*.youtube.com/youtubei/v1/player/ad_break*",
                "*://*.youtube.com/youtubei/v1/log_event*",
                "*://*.youtube.com/get_midroll_*",
                "*://*.googlevideo.com/videogoodput*",
                "*://play.google.com/log*"
            };

            foreach (string pattern in ytAdFilters)
            {
                core.AddWebResourceRequestedFilter(pattern, CoreWebView2WebResourceContext.All);
            }

            core.WebResourceRequested += (_, args) =>
            {
                if (adBlockEnabled)
                {
                    args.Response = core.Environment.CreateWebResourceResponse(null, 204, "No Content", "");
                }
            };

            core.ContainsFullScreenElementChanged += (_, _) =>
            {
                if (tab == activeTab)
                {
                    SetFullscreen(core.ContainsFullScreenElement);
                }
            };

            core.ContextMenuRequested += (_, args) =>
            {
                string? linkUri = args.ContextMenuTarget.HasLinkUri ? args.ContextMenuTarget.LinkUri : null;
                if (!string.IsNullOrWhiteSpace(linkUri) && linkUri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    var openNewTabItem = core.Environment.CreateContextMenuItem(
                        "Open in New Tab", null, CoreWebView2ContextMenuItemKind.Command);
                    openNewTabItem.CustomItemSelected += async (_, _) =>
                        await AddTabAsync(linkUri, "Video", switchToTab: true);

                    var openBgTabItem = core.Environment.CreateContextMenuItem(
                        "Open in Background Tab", null, CoreWebView2ContextMenuItemKind.Command);
                    openBgTabItem.CustomItemSelected += async (_, _) =>
                        await AddTabAsync(linkUri, "Video", switchToTab: false);

                    args.MenuItems.Insert(0, openNewTabItem);
                    args.MenuItems.Insert(1, openBgTabItem);

                    if (IsLikelyVideoLink(linkUri))
                    {
                        var mp3Item = core.Environment.CreateContextMenuItem(
                            "Download MP3 (Fast)", null, CoreWebView2ContextMenuItemKind.Command);
                        mp3Item.CustomItemSelected += (_, _) =>
                            _ = RunBackgroundDownloadAsync(linkUri, new DownloadPreset("MP3", true, 0, "2"));

                        var hdItem = core.Environment.CreateContextMenuItem(
                            "Download 1080p MP4", null, CoreWebView2ContextMenuItemKind.Command);
                        hdItem.CustomItemSelected += (_, _) =>
                            _ = RunBackgroundDownloadAsync(linkUri, new DownloadPreset("1080p", false, 1080));

                        var hd720Item = core.Environment.CreateContextMenuItem(
                            "Download 720p MP4", null, CoreWebView2ContextMenuItemKind.Command);
                        hd720Item.CustomItemSelected += (_, _) =>
                            _ = RunBackgroundDownloadAsync(linkUri, new DownloadPreset("720p HD", false, 720));

                        args.MenuItems.Insert(2, mp3Item);
                        args.MenuItems.Insert(3, hdItem);
                        args.MenuItems.Insert(4, hd720Item);
                    }
                }
            };

            core.WebMessageReceived += async (_, args) =>
            {
                string msg = args.TryGetWebMessageAsString();
                if (msg.StartsWith("OPEN_TAB_BG:", StringComparison.Ordinal))
                {
                    await AddTabAsync(msg.Substring("OPEN_TAB_BG:".Length), "Tab", switchToTab: false);
                }
                else if (msg.StartsWith("OPEN_TAB:", StringComparison.Ordinal))
                {
                    await AddTabAsync(msg.Substring("OPEN_TAB:".Length), "Tab", switchToTab: true);
                }
                else if (msg.StartsWith("DL_VIDEO:", StringComparison.Ordinal))
                {
                    string url = msg.Substring("DL_VIDEO:".Length);
                    await RunBackgroundDownloadAsync(url, new DownloadPreset("1080p", false, 1080));
                }
                else if (msg.StartsWith("DL_MP3:", StringComparison.Ordinal))
                {
                    string url = msg.Substring("DL_MP3:".Length);
                    await RunBackgroundDownloadAsync(url, new DownloadPreset("MP3", true, 0, "2"));
                }
            };

            core.NewWindowRequested += async (_, args) =>
            {
                string uri = args.Uri ?? "";
                if (uri.StartsWith("https://accounts.google.com", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (uri.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
                    uri.Contains("youtu.be", StringComparison.OrdinalIgnoreCase) ||
                    uri.Contains("facebook.com", StringComparison.OrdinalIgnoreCase) ||
                    uri.Contains("fb.watch", StringComparison.OrdinalIgnoreCase))
                {
                    args.Handled = true;
                    await AddTabAsync(uri, "Tab", switchToTab: true);
                    return;
                }

                args.Handled = true;
                try
                {
                    Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                }
                catch { }
            };

            core.DocumentTitleChanged += (_, _) =>
            {
                string raw = core.DocumentTitle ?? "";
                string title = raw
                    .Replace(" - YouTube", "")
                    .Replace(" | Facebook", "")
                    .Trim();
                if (string.IsNullOrWhiteSpace(title))
                {
                    title = (core.Source ?? "").Contains("facebook.com", StringComparison.OrdinalIgnoreCase)
                        ? "Facebook"
                        : "YouTube";
                }
                tab.Title = title;
                tab.TitleLabel.Text = title;
                if (tab == activeTab)
                {
                    Text = $"{title} - CleanTube Turbo";
                }
            };

            _ = core.AddScriptToExecuteOnDocumentCreatedAsync(GetInjectedScript());
        }

        private string GetInjectedScript()
        {
            return $@"
(function () {{
  if (window.__ctInitialized) return;
  window.__ctInitialized = true;
  window.__ctAdBlock = {(adBlockEnabled ? "true" : "false")};
  window.__ctSponsorBlock = {(sponsorBlockEnabled ? "true" : "false")};

  const isYouTube = location.hostname.includes('youtube.com');
  const isFacebook = location.hostname.includes('facebook.com');

  // 1. Middle-click & Ctrl+Click any link -> Open in New Tab
  document.addEventListener('auxclick', (e) => {{
    if (e.button !== 1) return;
    const a = e.target && e.target.closest ? e.target.closest('a[href]') : null;
    if (a && a.href && a.href.startsWith('http')) {{
      e.preventDefault();
      e.stopPropagation();
      window.chrome.webview.postMessage('OPEN_TAB_BG:' + a.href);
    }}
  }}, true);

  document.addEventListener('click', (e) => {{
    if (!e.ctrlKey && !e.metaKey) return;
    const a = e.target && e.target.closest ? e.target.closest('a[href]') : null;
    if (a && a.href && a.href.startsWith('http')) {{
      e.preventDefault();
      e.stopPropagation();
      window.chrome.webview.postMessage('OPEN_TAB:' + a.href);
    }}
  }}, true);

  // 2. YouTube-only Ad Blocker & SponsorBlock
  if (isYouTube) {{
    const style = document.createElement('style');
    style.id = 'cleantube-turbo-css';
    style.textContent = `
      ytd-ad-slot-renderer,
      ytd-in-feed-ad-layout-renderer,
      ytd-promoted-sparkles-web-renderer,
      ytd-promoted-video-renderer,
      ytd-display-ad-renderer,
      ytd-companion-slot-renderer,
      ytd-action-companion-ad-renderer,
      ytd-banner-promo-renderer,
      ytd-statement-banner-renderer,
      ytd-video-masthead-ad-v3-renderer,
      ytd-primetime-promo-renderer,
      #masthead-ad,
      #player-ads,
      .ytp-ad-overlay-container,
      .ytp-ad-message-container,
      .ytd-merch-shelf-renderer,
      ytd-enforcement-message-view-model,
      #cinematics,
      #cinematics-container {{
        display: none !important;
      }}
    `;

    const attachCss = () => {{
      if (!document.getElementById('cleantube-turbo-css') && (document.head || document.documentElement)) {{
        (document.head || document.documentElement).appendChild(style);
      }}
    }};
    attachCss();
    document.addEventListener('DOMContentLoaded', attachCss, {{ once: true }});

    const skipSelectors = '.ytp-skip-ad-button, .ytp-ad-skip-button, .ytp-ad-skip-button-modern, button[id^=""skip-button""]';
    setInterval(() => {{
      if (!window.__ctAdBlock) return;
      const player = document.getElementById('movie_player');
      if (player && (player.classList.contains('ad-showing') || player.classList.contains('ad-interrupting'))) {{
        const video = player.querySelector('video.html5-main-video');
        if (video) {{
          video.muted = true;
          if (isFinite(video.duration) && video.duration > 0) {{
            video.currentTime = video.duration;
          }} else {{
            video.playbackRate = 16;
          }}
        }}
        const skipBtn = document.querySelector(skipSelectors);
        if (skipBtn) skipBtn.click();
      }}

      const enforcement = document.querySelector('ytd-enforcement-message-view-model');
      if (enforcement) {{
        const dialog = enforcement.closest('tp-yt-paper-dialog');
        if (dialog) dialog.remove();
        const backdrop = document.querySelector('tp-yt-iron-overlay-backdrop');
        if (backdrop) backdrop.remove();
        const video = document.querySelector('video.html5-main-video');
        if (video && video.paused) video.play().catch(() => {{}});
      }}
    }}, 500);

    let lastVideoId = null;
    let sponsorSegments = [];

    async function loadSponsorSegments(videoId) {{
      sponsorSegments = [];
      if (!videoId || !window.__ctSponsorBlock) return;
      try {{
        const resp = await fetch(
          'https://sponsor.ajay.app/api/skipSegments?videoID=' +
          encodeURIComponent(videoId) +
          '&categories=' + encodeURIComponent(JSON.stringify(['sponsor', 'selfpromo']))
        );
        if (resp.ok) {{
          const data = await resp.json();
          if (Array.isArray(data)) {{
            sponsorSegments = data.map(item => item.segment).filter(Boolean);
          }}
        }}
      }} catch (_) {{}}
    }}

    setInterval(() => {{
      if (!window.__ctSponsorBlock) return;
      const params = new URLSearchParams(location.search);
      const vid = params.get('v');
      if (vid !== lastVideoId) {{
        lastVideoId = vid;
        loadSponsorSegments(vid);
      }}
      if (sponsorSegments.length > 0) {{
        const video = document.querySelector('video.html5-main-video');
        if (video && !video.paused) {{
          const t = video.currentTime;
          for (const [start, end] of sponsorSegments) {{
            if (t >= start && t < end - 0.5) {{
              video.currentTime = end;
              break;
            }}
          }}
        }}
      }}
    }}, 800);
  }}

  // 3. Facebook Group / Page / Profile / Reels Video Detector & One-Click Overlay
  if (isFacebook) {{
    function findPostVideoUrl(videoEl) {{
      if (location.pathname.includes('/reel/') ||
          location.pathname.includes('/watch') ||
          location.pathname.includes('/videos/')) {{
        return location.href;
      }}
      const article = videoEl ? (videoEl.closest('[role=""article""]') || videoEl.parentElement?.parentElement?.parentElement) : null;
      if (article) {{
        const links = article.querySelectorAll('a[href]');
        for (const a of links) {{
          const href = a.href || '';
          if (href.includes('/reel/') ||
              href.includes('/videos/') ||
              href.includes('/watch') ||
              href.includes('/posts/') ||
              href.includes('/permalink/')) {{
            return href.split('&__cft__')[0].split('?__cft__')[0];
          }}
        }}
      }}
      return location.href;
    }}

    window.__ctGetActiveFacebookVideoUrl = function() {{
      const videos = Array.from(document.querySelectorAll('video'));
      const playing = videos.find(v => !v.paused && v.offsetHeight > 80);
      if (playing) return findPostVideoUrl(playing);

      // Otherwise find the video closest to viewport center
      const centerY = window.innerHeight / 2;
      let best = null;
      let bestDist = Infinity;
      for (const v of videos) {{
        const r = v.getBoundingClientRect();
        if (r.height < 80) continue;
        const dist = Math.abs((r.top + r.height / 2) - centerY);
        if (dist < bestDist) {{
          bestDist = dist;
          best = v;
        }}
      }}
      return best ? findPostVideoUrl(best) : location.href;
    }};

    setInterval(() => {{
      const videos = document.querySelectorAll('video');
      for (const v of videos) {{
        if (v.__ctFbBadgeAttached || v.offsetHeight < 100) continue;
        const container = v.parentElement;
        if (!container) continue;
        v.__ctFbBadgeAttached = true;

        if (getComputedStyle(container).position === 'static') {{
          container.style.position = 'relative';
        }}

        const bar = document.createElement('div');
        bar.style.cssText = 'position:absolute;top:10px;right:10px;z-index:99999;display:flex;gap:6px;background:rgba(15,15,15,0.86);padding:5px 8px;border-radius:8px;border:1px solid rgba(255,255,255,0.2);backdrop-filter:blur(6px);';

        const btnMp4 = document.createElement('button');
        btnMp4.textContent = '⬇ MP4';
        btnMp4.style.cssText = 'background:#009650;color:#fff;border:none;border-radius:5px;padding:4px 8px;font-size:12px;font-weight:700;cursor:pointer;';
        btnMp4.addEventListener('click', (ev) => {{
          ev.preventDefault();
          ev.stopPropagation();
          const url = findPostVideoUrl(v);
          window.chrome.webview.postMessage('DL_VIDEO:' + url);
        }});

        const btnMp3 = document.createElement('button');
        btnMp3.textContent = '🎵 MP3';
        btnMp3.style.cssText = 'background:#c40c30;color:#fff;border:none;border-radius:5px;padding:4px 8px;font-size:12px;font-weight:700;cursor:pointer;';
        btnMp3.addEventListener('click', (ev) => {{
          ev.preventDefault();
          ev.stopPropagation();
          const url = findPostVideoUrl(v);
          window.chrome.webview.postMessage('DL_MP3:' + url);
        }});

        bar.appendChild(btnMp4);
        bar.appendChild(btnMp3);
        container.appendChild(bar);
      }}
    }}, 1200);
  }}
}})();
";
        }
    }
}

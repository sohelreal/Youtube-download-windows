using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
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
            public string Title { get; set; } = "YouTube";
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
        private readonly Button btnHome;
        private readonly Button btnDownloadMp3;
        private readonly Button btnDownloadVideo;
        private readonly Button btnAdBlock;
        private readonly Button btnSponsorBlock;
        private readonly Button btnPin;
        private readonly Button btnMoreMenu;

        private readonly ContextMenuStrip videoResolutionMenu;
        private readonly ContextMenuStrip moreOptionsMenu;

        // Non-blocking bottom download progress bar
        private readonly Panel downloadBar;
        private readonly Label lblDownloadStatus;
        private readonly ProgressBar dlProgressBar;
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
            Width = 1240;
            Height = 760;
            MinimumSize = new Size(760, 480);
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
            addTip.SetToolTip(btnAddTab, "New Tab (Ctrl+T)");

            tabFlow.Controls.Add(btnAddTab);
            tabStripPanel.Controls.Add(tabFlow);

            // 2. Clean, Compact Professional Toolbar (fits comfortably on any laptop screen)
            topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Color.FromArgb(18, 18, 18),
                Padding = new Padding(6, 5, 6, 5)
            };

            btnBack = CreateToolbarButton("◀", "Back (Alt+Left)", 32);
            btnForward = CreateToolbarButton("▶", "Forward (Alt+Right)", 32);
            btnReload = CreateToolbarButton("↻", "Reload (F5)", 32);
            btnHome = CreateToolbarButton("Home", "YouTube Home (Alt+Home)", 52);
            btnDownloadMp3 = CreateToolbarButton("🎵 MP3", "One-click fast MP3 download (Ctrl+M)", 76, Color.FromArgb(196, 12, 48));
            btnDownloadVideo = CreateToolbarButton("⬇ Video ▾", "Select resolution & download MP4 (Ctrl+D)", 92, Color.FromArgb(25, 118, 210));
            btnAdBlock = CreateToolbarButton("AdBlock: ON", "Toggle Ad Blocker", 86, Color.FromArgb(24, 92, 55));
            btnSponsorBlock = CreateToolbarButton("Sponsor: ON", "Auto-skip in-video sponsors", 88, Color.FromArgb(24, 92, 55));
            btnPin = CreateToolbarButton("Pin: OFF", "Always on Top (Ctrl+P)", 68);
            btnMoreMenu = CreateToolbarButton("⚙", "More tools & updates", 32);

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

            var itemPasteDownload = new ToolStripMenuItem("Download Copied Link (MP3)") { ForeColor = Color.White };
            itemPasteDownload.Click += (_, _) => DownloadFromClipboard(isVideo: false);

            var itemPasteVideo = new ToolStripMenuItem("Download Copied Link (1080p MP4)") { ForeColor = Color.White };
            itemPasteVideo.Click += (_, _) => DownloadFromClipboard(isVideo: true);

            var itemUpdateEngine = new ToolStripMenuItem("Update Downloader Engine (yt-dlp)") { ForeColor = Color.White };
            itemUpdateEngine.Click += async (_, _) => await RunEngineUpdateAsync();

            moreOptionsMenu.Items.Add(itemOpenFolder);
            moreOptionsMenu.Items.Add(new ToolStripSeparator());
            moreOptionsMenu.Items.Add(itemPasteDownload);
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
                btnBack, btnForward, btnReload, btnHome,
                btnDownloadMp3, btnDownloadVideo,
                btnAdBlock, btnSponsorBlock, btnPin, btnMoreMenu
            });

            topBar.Controls.Add(flow);

            // 3. Non-Blocking Bottom Download Progress Bar
            downloadBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                BackColor = Color.FromArgb(20, 20, 20),
                Padding = new Padding(10, 5, 10, 5),
                Visible = false
            };

            lblDownloadStatus = new Label
            {
                Text = "",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5f),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };

            dlProgressBar = new ProgressBar
            {
                Dock = DockStyle.Right,
                Width = 170,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };

            btnOpenFolder = CreateToolbarButton("Open Folder", "Open Downloads\\CleanTube", 90, Color.FromArgb(40, 40, 40));
            btnOpenFolder.Dock = DockStyle.Right;
            btnOpenFolder.Click += (_, _) => OpenDownloadsFolder();

            btnCancelDownload = CreateToolbarButton("✕", "Cancel / Dismiss", 30, Color.FromArgb(85, 28, 28));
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
            downloadBar.Controls.Add(dlProgressBar);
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
                await InitializeFirstTabAsync();
            };
        }

        private void AddResolutionMenuItem(string label, DownloadPreset preset)
        {
            var item = new ToolStripMenuItem(label) { ForeColor = Color.White };
            item.Click += (_, _) => StartActiveTabDownload(preset);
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
            if (!IsYouTubeVideoUrl(clip))
            {
                MessageBox.Show("Copy a YouTube video link first, then try again.", "CleanTube Turbo",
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
                Font = new Font("Segoe UI", 8.4f, backColor.HasValue ? FontStyle.Bold : FontStyle.Regular),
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
            btnAddTab.Click += async (_, _) => await AddTabAsync("https://www.youtube.com", switchToTab: true);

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
            btnHome.Click += (_, _) => activeTab?.WebView.CoreWebView2?.Navigate("https://www.youtube.com");

            btnDownloadMp3.Click += (_, _) =>
                StartActiveTabDownload(new DownloadPreset("MP3", true, 0, "2"));

            btnDownloadVideo.Click += (_, _) =>
            {
                string url = activeTab?.WebView.CoreWebView2?.Source ?? "";
                if (!IsYouTubeVideoUrl(url))
                {
                    MessageBox.Show("Open a YouTube video first to select a resolution.", "CleanTube Turbo",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                videoResolutionMenu.Show(btnDownloadVideo, new Point(0, btnDownloadVideo.Height));
            };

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
                    await AddTabAsync("https://www.youtube.com", switchToTab: true);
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
                    StartActiveTabDownload(new DownloadPreset("MP3", true, 0, "2"));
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

        private void StartActiveTabDownload(DownloadPreset preset)
        {
            string url = activeTab?.WebView.CoreWebView2?.Source ?? "";
            if (!IsYouTubeVideoUrl(url))
            {
                MessageBox.Show("Open a YouTube video first, or right-click any video thumbnail.", "CleanTube Turbo",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _ = RunBackgroundDownloadAsync(url, preset);
        }

        private async Task RunBackgroundDownloadAsync(string url, DownloadPreset preset)
        {
            if (isBusyDownloading)
            {
                MessageBox.Show("A download or setup task is currently running. Wait for it to finish or click ✕ to cancel.",
                    "CleanTube Turbo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            downloadCts?.Dispose();
            downloadCts = new CancellationTokenSource();
            isBusyDownloading = true;
            downloadBar.Visible = true;
            dlProgressBar.Value = 0;
            lblDownloadStatus.Text = $"Preparing {preset.Label}...";

            try
            {
                await VideoDownloader.DownloadMediaAsync(
                    url,
                    preset,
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
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    lblDownloadStatus.Text = "Error: " + ex.Message;
                }
            }
            finally
            {
                isBusyDownloading = false;
            }
        }

        private async Task RunEngineUpdateAsync()
        {
            if (isBusyDownloading) return;

            downloadCts?.Dispose();
            downloadCts = new CancellationTokenSource();
            isBusyDownloading = true;
            downloadBar.Visible = true;
            dlProgressBar.Style = ProgressBarStyle.Marquee;
            lblDownloadStatus.Text = "Updating yt-dlp engine...";

            try
            {
                string msg = await VideoDownloader.UpdateEngineAsync((status, pct) =>
                {
                    if (!IsDisposed)
                    {
                        BeginInvoke(() =>
                        {
                            dlProgressBar.Style = ProgressBarStyle.Continuous;
                            dlProgressBar.Value = Math.Clamp(pct, 0, 100);
                            lblDownloadStatus.Text = status;
                        });
                    }
                }, downloadCts.Token);

                if (!IsDisposed)
                {
                    dlProgressBar.Style = ProgressBarStyle.Continuous;
                    dlProgressBar.Value = 100;
                    lblDownloadStatus.Text = msg;
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    dlProgressBar.Style = ProgressBarStyle.Continuous;
                    dlProgressBar.Value = 0;
                    lblDownloadStatus.Text = "Update error: " + ex.Message;
                }
            }
            finally
            {
                isBusyDownloading = false;
            }
        }

        private static bool IsYouTubeVideoUrl(string url)
        {
            return url.Contains("youtube.com/watch", StringComparison.OrdinalIgnoreCase) ||
                   url.Contains("youtu.be/", StringComparison.OrdinalIgnoreCase) ||
                   url.Contains("youtube.com/shorts/", StringComparison.OrdinalIgnoreCase);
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

        private async Task InitializeFirstTabAsync()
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
                await AddTabAsync("https://www.youtube.com", switchToTab: true);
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

        private async Task AddTabAsync(string url, bool switchToTab)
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
                Width = 176,
                Height = 29,
                BackColor = Color.FromArgb(24, 24, 24),
                Margin = new Padding(0, 1, 4, 0),
                Padding = new Padding(8, 0, 4, 0),
                Cursor = Cursors.Hand
            };

            var titleLabel = new Label
            {
                Text = "Loading...",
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
                CloseButton = closeBtn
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

            string[] adFilters =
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

            foreach (string pattern in adFilters)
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
                        await AddTabAsync(linkUri, switchToTab: true);

                    var openBgTabItem = core.Environment.CreateContextMenuItem(
                        "Open in Background Tab", null, CoreWebView2ContextMenuItemKind.Command);
                    openBgTabItem.CustomItemSelected += async (_, _) =>
                        await AddTabAsync(linkUri, switchToTab: false);

                    args.MenuItems.Insert(0, openNewTabItem);
                    args.MenuItems.Insert(1, openBgTabItem);

                    if (IsYouTubeVideoUrl(linkUri))
                    {
                        var mp3Item = core.Environment.CreateContextMenuItem(
                            "Download MP3 (One-Click)", null, CoreWebView2ContextMenuItemKind.Command);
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
                    await AddTabAsync(msg.Substring("OPEN_TAB_BG:".Length), switchToTab: false);
                }
                else if (msg.StartsWith("OPEN_TAB:", StringComparison.Ordinal))
                {
                    await AddTabAsync(msg.Substring("OPEN_TAB:".Length), switchToTab: true);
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
                    uri.Contains("youtu.be", StringComparison.OrdinalIgnoreCase))
                {
                    args.Handled = true;
                    await AddTabAsync(uri, switchToTab: true);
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
                string title = (core.DocumentTitle ?? "").Replace(" - YouTube", "").Trim();
                if (string.IsNullOrWhiteSpace(title)) title = "YouTube";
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
}})();
";
        }
    }
}

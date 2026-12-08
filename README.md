# CleanTube Turbo for Windows — v4 (Fast One-Click Downloader)

A native, superfast Windows YouTube player built with **C# (.NET 10) + Microsoft Edge WebView2**—with **Multi-Tab Browsing** and a **High-Speed One-Click MP3 & Video Downloader**.

## What's New in v4
- **One-Click `🎵 MP3` Button:** Click once (or press `Ctrl+M`) to immediately download MP3 in the background—no popup dialog.
- **One-Click `⬇ Video ▾` Button:** Click once (or press `Ctrl+D`) to open an instant resolution menu (`360p`, `480p`, `720p HD`, `1080p Full HD`, `1440p 2K`, `2160p 4K`, `Best MP4`). Pick a resolution and it downloads immediately.
- **Much Faster Downloads:**
  - Uses `--concurrent-fragments 16` and `--http-chunk-size 10M` to bypass YouTube's single-stream throttling.
  - Prefers native `mp4 + m4a` streams so FFmpeg merges instantly without slow re-encoding.
  - Pre-downloads `yt-dlp` and `FFmpeg` silently in the background on app launch.
- **Non-Blocking Bottom Progress Bar:** Keep watching or switching tabs while downloads run, with live speed, **Open Folder**, and **Cancel**.

## How to Build on GitHub (Free)
1. Upload all files from this ZIP (including `.github/workflows/build-windows.yml`) to your GitHub repository.
2. Open the **Actions** tab and wait for **Build CleanTube Turbo (Windows)** to finish.
3. Download **CleanTubeTurbo-Windows** from **Artifacts**, unzip it, and run `CleanTubeTurbo.exe`.

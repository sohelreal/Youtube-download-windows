# CleanTube Turbo for Windows — v5

A clean, fast native Windows YouTube player built with **C# (.NET 10) + Microsoft Edge WebView2**—featuring **Multi-Tab Browsing** and a **High-Speed One-Click MP3 & Video Downloader**.

## What Was Fixed in v5
1. **Added Deno JavaScript Runtime (`deno.exe`):** Required by `yt-dlp` for YouTube's EJS player challenges so downloads start reliably without HTTP 403 errors or throttling.
2. **Parallel Lightweight Tool Setup:** Downloads `yt-dlp.exe`, `deno.exe`, and the compact `ffmpeg-release-essentials.zip` in parallel with real-time progress instead of stalling on a 140 MB archive.
3. **Removed Throttling Flags & Cleaned URLs:** Strips playlist/radio parameters before extraction, uses `--concurrent-fragments 8` without forced `--http-chunk-size` splits, and uses all CPU threads (`-threads 0`) for instant MP3 conversion.
4. **Compact Laptop-Friendly Toolbar:** Fits cleanly on 1366×768 and 1920×1080 laptop screens with one-click **`🎵 MP3`**, **`⬇ Video ▾`** resolution menu, and **`⚙`** tools menu.

## How to Build on GitHub
1. Make sure no old `.cs` files (such as `DownloadDialog.cs`) remain in your repository.
2. Upload all 7 files from this ZIP (including `.github/workflows/build-windows.yml`).
3. Open the **Actions** tab and download **CleanTubeTurbo-Windows** once the green checkmark appears.

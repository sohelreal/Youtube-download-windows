# CleanTube Turbo for Windows — v6

A fast, clean native Windows video player and downloader built with **C# (.NET 10) + Microsoft Edge WebView2**—supporting **YouTube**, **Facebook (Groups, Pages, Profiles, Reels)**, and **1,000+ video sites**.

## What's New in v6
1. **16-Connection Multi-Threaded Accelerator (`aria2c.exe`):** Uses `aria2c -x 16 -s 16` alongside `yt-dlp`, `deno`, and `FFmpeg` to saturate your full internet speed, with automatic fallback for HLS streams.
2. **Default Windows `Downloads` Folder + Custom Progress Bar:** Saves directly to `%USERPROFILE%\Downloads` by default with a rounded live progress bar showing percentage and `MB/s` speed.
3. **Built-In Facebook Tab & Group/Profile/Reels Downloader:**
   - Opens with both **YouTube** and **Facebook** tabs ready (`▶ YouTube` and `f Facebook` toolbar buttons).
   - Automatically passes your logged-in WebView2 Facebook cookies to `yt-dlp` so private/group/profile/reel videos download effortlessly.
   - Adds one-click **`⬇ MP4`** and **`🎵 MP3`** buttons right on Facebook videos in Groups, Pages, Profiles, and Reels.

## How to Build on GitHub
1. Make sure only the 8 files from this ZIP are in your repository (remove any leftover `.cs` files from older versions).
2. Upload all files (including `.github/workflows/build-windows.yml`).
3. Open the **Actions** tab and download **CleanTubeTurbo-Windows** once the green checkmark appears.

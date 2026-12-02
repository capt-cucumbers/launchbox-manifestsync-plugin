# Manifest Sync Plugin (LaunchBox)

[![CI](https://github.com/capt-cucumbers/launchbox-manifestsync-plugin/actions/workflows/ci.yml/badge.svg)](https://github.com/capt-cucumbers/launchbox-manifestsync-plugin/actions/workflows/ci.yml)
[![Release](https://github.com/capt-cucumbers/launchbox-manifestsync-plugin/actions/workflows/release.yml/badge.svg)](https://github.com/capt-cucumbers/launchbox-manifestsync-plugin/actions/workflows/release.yml)
[![.NET 9.0](https://img.shields.io/badge/.NET-9.0-512BD4.svg)](https://dotnet.microsoft.com/)
[![Platform: Windows](https://img.shields.io/badge/platform-Windows-0078D6.svg)](https://www.microsoft.com/windows)

C# WPF plugin for LaunchBox (`Manifest Sync Plugin`) that syncs game records and media from external v3 JSON manifest files directly inside LaunchBox.

## What It Does

- Adds **Tools > Manifest Sync Plugin** (with per-source quick actions and **Sync ALL Games**) to run manifest syncs from inside LaunchBox.
- Opens a management dialog showing each source's manifest status and game count, per-source **Games Only** / **Media Only** / **Games & Media** + **Sync**, and an **All Sources** panel for bulk **Sync All**.
- Adds a right-click **Manifest Sync Plugin** submenu on games with a `Game ID` custom field (`Sync Game Data`, `Sync Game Media`, or `Sync Game Data & Media`).
- Shows live progress output and errors in a progress dialog themed to match LaunchBox.

---

## Requirements

**Windows only.** Targets LaunchBox's WPF desktop plugin API.

### Runtime
- Windows 10/11 (64-bit)
- LaunchBox 13.x or higher

### Building from Source
- [.NET SDK 9.0+](https://dotnet.microsoft.com/download/dotnet/9.0)

## Installation & Build

### Option 1: Pre-compiled Release

1. Download the latest `launchbox-manifestsync-plugin.zip` release asset.
2. Extract `Manifest Sync Plugin` into your LaunchBox `Plugins\` folder:
   ```text
   C:\LaunchBox\Plugins\Manifest Sync Plugin\
   ```
3. Run `setup.bat` inside that folder to copy `config.dist.json` to `config.json`.

### Option 2: Compiling from Source

1. Build the plugin and optionally run the test suite:
   ```powershell
   dotnet build -c Release
   dotnet test tests\LaunchBoxSyncPlugin.sln -c Release
   ```
2. Copy the compiled `releases\Manifest Sync Plugin\` folder into `C:\LaunchBox\Plugins\`.
3. Run `setup.bat` inside `C:\LaunchBox\Plugins\Manifest Sync Plugin\` to create `config.json` from `config.dist.json`.

---

## Configuration

Edit `config.json` inside the plugin folder to point to your v3 manifest files:

```json
{
  "windows_local": {
    "manifest_name": "Windows - Local",
    "manifest_path": "C:\\Path\\To\\manifests\\local.json"
  },
  "ms-dos_exodos": {
    "manifest_name": "MS-DOS - eXoDOS",
    "manifest_path": "C:\\Path\\To\\eXoDOS.json"
  }
}
```

You can also add `"source_id"`, `"source_name"`, `"platform_id"`, or `"platform_name"` on an entry to set defaults or override the LaunchBox `Source` and `Platform` display names mapped from manifest entries.

---

## Usage

1. Open LaunchBox.
2. Open **Tools > Manifest Sync Plugin** to sync a single source directly, run **Sync ALL Games**, or click to open the manager window.
3. In the manager window, choose **Games Only**, **Media Only**, or **Games & Media** for any source and click **Sync**, or use **All Sources** -> **Sync All** to load every configured manifest at once.
4. To sync individual titles, right-click selected games with a `Game ID` custom field and pick **Manifest Sync Plugin**.

## Related Projects

- **[`launchbox-gameboxsync-plugin`](https://github.com/capt-cucumbers/launchbox-gameboxsync-plugin)** — **GameBox Sync Plugin (LaunchBox)** API-driven companion that syncs game manifest data directly over GameBox's HTTP API.
- **[`game-box`](https://github.com/capt-cucumbers/game-box)** — Desktop/web game library manager that generates v3 manifest files across stores.
- **[`launchbox-game-updater`](https://github.com/capt-cucumbers/launchbox-game-updater)** — Standalone CLI/TUI tool for pushing manifests and artwork into LaunchBox XMLs while LaunchBox is closed.
- **[`exo-unpacker`](https://github.com/capt-cucumbers/exo-unpacker)** — Extracts eXo retro collections and writes compatible v3 manifests.

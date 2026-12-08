<div align="center">

<img src="assets/github-banner.png" alt="vivo Office Kit — 100% English Edition by X APPs" width="100%" />

<br />

# vivo Office Kit — 100% English Edition
### Complete UI, Origin Notes AI, Remote PC, Timezones & Error Localization for OriginOS PC Suite
**Crafted & Maintained by [X APPs (`@xApps-lk`)](https://github.com/xApps-lk)**

[![Latest Release](https://img.shields.io/github/v/release/xApps-lk/vivo-office-kit-english?style=for-the-badge&color=E41E2C&label=Download%20Setup)](https://github.com/xApps-lk/vivo-office-kit-english/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/xApps-lk/vivo-office-kit-english/total?style=for-the-badge&color=181A24&label=Total%20Downloads)](https://github.com/xApps-lk/vivo-office-kit-english/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(x64)-0078D4?style=for-the-badge&logo=windows)](https://github.com/xApps-lk/vivo-office-kit-english/releases/latest)
[![Brand](https://img.shields.io/badge/By-X%20APPs-E41E2C?style=for-the-badge)](https://github.com/xApps-lk)

<br />

### [**⬇ Download `vivo-Office-Kit-English-Setup-by-X-APPs.exe` (1-Click Windows Setup)**](https://github.com/xApps-lk/vivo-office-kit-english/releases/latest/download/vivo-Office-Kit-English-Setup-by-X-APPs.exe)

</div>

---

## Why This Exists

The official Chinese **vivo Office Kit (`vivo办公套件` v7.2.x)** is required for **OriginOS (CN ROM)** phones (vivo X100 / X200 / iQOO series) because global PC builds do not connect to CN vivo Cloud accounts or OriginOS Cross-Device services. However, the official Chinese PC client ships with thousands of hardcoded Chinese UI menus, TinyMCE Notes editor dialogs, Remote PC controls, world timezones, right-click shell menus, and error popups.

**vivo Office Kit — 100% English Edition by [X APPs](https://github.com/xApps-lk)** converts **every single screen, sub-app, tooltip, context menu, and error message into natural English** in seconds — while keeping **100% native OriginOS & CN vivo Cloud connectivity** intact.

---

## Setup Preview

<div align="center">
  <img src="assets/setup-preview.png" alt="X APPs vivo Office Kit English Setup GUI" width="760" />
</div>

---

## Key Highlights

| Module / Feature | What X APPs English Edition Fixes |
| :--- | :--- |
| **100% English Main UI & Error Popups** | Localizes **2,712+** hardcoded strings across 126 Electron modules, dialogs, connection alerts, QR prompts, and toast notifications — zero remaining Chinese UI or error messages. |
| **OriginOS & CN vivo Cloud Intact** | Preserves internal CN Cloud endpoints, QR login handshakes, P2P Mirroring, Screen Expansion, File Transfer, and Clipboard Sync with OriginOS phones. |
| **Origin Notes, AI Creation & TinyMCE** | Translates all 23 TinyMCE rich-text editor plugins (`en_US_in.js`), AI Note Polish/Summary prompts, Mind Map views, and default To-Do categories (`NoteSync.db`). |
| **vivo Remote PC (`vivo远控PC` v3.0.x)** | Localizes the bundled `vivoControl` app (29 modules), remote desktop HUD, keyboard/mouse controls, and third-party wallpaper conflict alerts. |
| **Calendar & 350 World Timezones** | Translates all 350 world cities/countries in the Calendar timezone selector and disables Chinese Lunar sub-labels cleanly (`Config.db`). |
| **Native Windows Integration** | Localizes Windows Explorer right-click menu (*"Send to vivo device with vivo Office Kit"*), native `pc_toast.exe` notification popups, Virtual Camera Qt resources, and Screen Mirroring UI (`vivoScreenUI.dll`). |
| **Electron SHA-256 Integrity Verified** | Recomputes 4 MB block-level & full-file `SHA-256` Electron ASAR integrity hashes on the fly and creates `.bak` backups for **1-Click Restore to Original Chinese** anytime. |

---

## Quick 3-Step Installation

1. **Install Official vivo Office Kit (Chinese)**  
   Download and install the official Chinese client (`v7.2.1` recommended) from [**pcsuite.vivo.com.cn**](https://pcsuite.vivo.com.cn/) if you haven't already.
2. **Run the X APPs English Setup**  
   Download [**`vivo-Office-Kit-English-Setup-by-X-APPs.exe`**](https://github.com/xApps-lk/vivo-office-kit-english/releases/latest/download/vivo-Office-Kit-English-Setup-by-X-APPs.exe) and launch it (click **Yes** on the Windows Administrator UAC prompt so it can update `C:\Program Files (x86)\pcsuite`).
3. **Click `Install English Edition`**  
   The patcher automatically backs up stock files (`.bak`), patches all ASAR & native modules with SHA-256 verification, updates user configs, and launches **vivo Office Kit** in 100% English!

> **Note on Windows SmartScreen:** Because this community open-source patcher is self-compiled without a paid EV Microsoft certificate, if Windows SmartScreen shows *"Windows protected your PC"*, click **More info** -> **Run anyway**. You can inspect the complete C# source code in [`src/Program.cs`](src/Program.cs).

---

## Command-Line / Silent Verification

Power users and maintainers can inspect or dry-run the installer from PowerShell without modifying `Program Files`:

```powershell
# Dry-run patch into an isolated folder and verify SHA-256 output
.\vivo-Office-Kit-English-Setup-by-X-APPs.exe --dry-run "C:\Temp\pcsuite-en-test" --source "C:\Program Files (x86)\pcsuite"
```

### Building From Source

The installer is written in zero-dependency C# targeting the built-in Windows `.NET Framework 4.x` (`csc.exe` + Windows 10/11 `winsqlite3.dll`):

```powershell
# 1. Generate X APPs brand assets (requires Pillow)
python .\tools\generate_brand_assets.py --logo path\to\xapps-logo.jpg

# 2. Build binary delta pack from stock (.bak) + localized pcsuite directory
python .\tools\build_xapps_patchpack.py --pcsuite "C:\Program Files (x86)\pcsuite"

# 3. Compile standalone single-file Setup .EXE
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

---

## Restoring Original Chinese Files

Want to revert before an official vivo OTA update? Simply open `vivo-Office-Kit-English-Setup-by-X-APPs.exe` and click **`Restore Original`** — all stock `.bak` files are restored in one click. (After updating vivo Office Kit, just run the X APPs Setup again!)

---

## About X APPs

<img src="assets/xapps-logo.png" alt="X APPs Logo" width="84" align="left" />

**X APPs** builds clean, high-performance utilities, cross-device mods, and user-focused software tools.  
If this project helped make your OriginOS vivo / iQOO workflow seamless on Windows:

- **Star this repository** on GitHub to help other vivo & OriginOS users find it!
- Follow **[`@xApps-lk`](https://github.com/xApps-lk)** on GitHub for updates and new releases.
- Share the release link in vivo / OriginOS / iQOO communities!

<br clear="left" />

---

## Disclaimer & License

Released under the [MIT License](LICENSE) by **X APPs (`xApps-lk`)**.  
*vivo, OriginOS, vivo Office Kit (`vivo办公套件`), and vivo Remote PC (`vivo远控PC`) are trademarks of vivo Mobile Communication Co., Ltd. This repository contains only X APPs patcher source code and build tooling; no proprietary vivo binaries are stored in this Git repository.*

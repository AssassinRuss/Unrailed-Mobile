<div align="center">

# 🚂 Unrailed! Mobile (Unofficial Android Port)

**English** | **[Русский](README.ru.md)** | **[Releases](https://github.com/AssassinRuss/Unrailed-Mobile/releases)**

*Unrailed Mobile is an unofficial (fan-made) mobile version of the game **Unrailed!** optimized for a wide range of Android devices and featuring online multiplayer capabilities.*

![Platform](https://img.shields.io/badge/Platform-Android%207.0%2B%20(arm64--v8a)-3DDC84?logo=android&logoColor=white)
[![Latest Release](https://img.shields.io/github/v/release/AssassinRuss/Unrailed-Mobile?label=Latest%20APK&color=2EA44F)](https://github.com/AssassinRuss/Unrailed-Mobile/releases/latest)
![Multiplayer](https://img.shields.io/badge/Multiplayer-Crossplay%20Online%20%26%20LAN-blue)
![Controls](https://img.shields.io/badge/Controls-Touch%20%2B%20Gamepad-orange)
![AI Assisted](https://img.shields.io/badge/Developed%20with-AI%20Assistance-purple)
![License](https://img.shields.io/badge/License-MIT-green)

</div>

---

## 📑 Table of Contents

- [About & AI Disclosure](#about--ai-disclosure)
- [Screenshots](#screenshots)
- [Features](#features)
- [On-Screen Buttons & Controls](#on-screen-buttons--controls)
  - [Top-Right Utility Bar (`STAT` / `PAD` / `NET`)](#top-right-utility-bar-stat--pad--net)
  - [Top-Left Quick Row (`ESC` / `HERO` / `PIN✕`)](#top-left-quick-row-esc--hero--pin)
  - [Gameplay Controls & Gamepad](#gameplay-controls--gamepad)
- [Graphics & Performance Settings](#graphics--performance-settings)
- [Installation & Safe Updating](#installation--safe-updating)
- [Building from Source](#building-from-source)
- [Disclaimer](#disclaimer)

---

## 🤖 About & AI Disclosure

- **Author:** **[AssassinRuss](https://github.com/AssassinRuss)**
- **Development method:** Created **with the help of AI (neural networks)** under human direction, system architecture guidance, testing, and quality assurance on real Android hardware.

The goal of this project is to bring a smooth, universal, well-optimized mobile experience of **Unrailed!** across a wide range of Android `arm64-v8a` smartphones and tablets (MediaTek Dimensity/Helio, Qualcomm Snapdragon, Exynos, Tensor, etc.) — from budget/mid-range devices to high-refresh-rate flagships.

---

## 📸 Screenshots

| Main Menu & Touch Controls | Online Lobby (Gamepad Mode) |
| :---: | :---: |
| ![Main Menu & Touch Controls](docs/screenshots/menu_touch.jpg) | ![Gamepad Mode](docs/screenshots/gamepad_mode.jpg) |
| **Live Touch Layout Editor (`PAD`)** | **Compact Telemetry HUD (`STAT` Long Press)** |
| ![PAD Layout Editor](docs/screenshots/pad_editor.jpg) | ![STAT Telemetry HUD](docs/screenshots/stat_hud.jpg) |

---

## ✨ Features

- **Wide Device Support:** Targets `Android 7.0+` (API 24+, `arm64-v8a`), dynamically scales to any screen resolution and aspect ratio, and runs cool with low CPU usage thanks to native ARM64 AOT + LLVM compilation and mobile TBDR GPU optimizations.
- **Online Crossplay & LAN Multiplayer:**
  - **Official Online:** Sign in with your **Epic Games** account and play crossplay lobbies with PC and mobile players (create rooms, join by Session ID, or join random games). **Requires a legally owned copy of Unrailed! in your Epic Games library** — ownership is verified directly by Epic's servers (this port does **not** bypass DRM or ownership checks).
  - **LAN / Direct IP:** Play locally over Wi-Fi or VPN without an Epic account.
- **Native Android Keyboard for Text Input:** Entering a **Session ID** or **Map Seed** automatically opens a native Android input dialog with the soft keyboard and a one-tap **Paste** button.
- **Customizable Touch Controls + Native Gamepad:** Includes a built-in live layout editor (`PAD`) and full untouched Bluetooth/USB hardware controller support.
- **Background Lobby Keepalive:** Briefly switching apps (e.g., to pair a Bluetooth controller or answer a message) starts a temporary background keepalive service for up to **5 minutes**, preventing Android 15/16 from immediately dropping your online session socket.
- **Built-in Telemetry & Performance HUD:** Record up to 5 minutes of frame timing, CPU/GPU, RAM, and thermal metrics and share the report in one tap (`STAT`).
- **Mobile Quality-of-Life Tweaks:** Extra in-game graphics controls (MSAA, Shadow Resolution, Render Resolution scaling) and automatic skipping of intrusive full-screen dimmed spotlight tutorial popups.

---

## 🎮 On-Screen Buttons & Controls

### Top-Right Utility Bar (`STAT` / `PAD` / `NET`)

In the top-right corner of the screen there are **three utility buttons** that work at any time without restarting the game:

| Button | Action | What it does |
| :--- | :--- | :--- |
| **`STAT`** *(Green)* | **Short tap** | Exports a detailed performance report for the last **≤ 5 minutes** (average FPS, 1% / 0.1% lows, frame times, CPU/GPU metrics, RAM usage, battery & temperature) and opens the Android Share sheet so you can send the `.txt` file. |
| **`STAT`** *(Green)* | **Long press** | Toggles a compact **live FPS / CPU / RAM / Temp HUD** on screen. Long press `STAT` again to hide it. |
| **`PAD`** *(Dark)* | **Tap** | Opens the **live Touch Layout Editor**:<br>• **Drag** any button or the joystick anywhere on the screen.<br>• **Target (`Цель`)** — switch between resizing **All** controls or one specific button (or tap a button directly).<br>• **Size (`Размер`)** — adjust scale from `55%` to `175%`.<br>• **Opacity (`Прозр.`)** — adjust transparency from `15%` to `100%`.<br>• **Shown / Hidden (`Показано` / `Скрыто`)** — hide on-screen controls completely (ideal when playing with a physical gamepad).<br>• **Reset (`Сброс`)** / **Done (`Готово`)** — reset to defaults or save your layout. |
| **`NET`** *(Blue)* | **Tap** | Opens **Multiplayer & Account Settings**:<br>• Switch between **Official Online (Epic + Crossplay)** *(requires Unrailed! in your Epic Games library)* and **LAN / Direct IP** *(no Epic account required)*.<br>• **Sign in / Sign out** of your Epic Games account via browser device code.<br>• Enter the **Host IP** (and see your own device's local IPs) for LAN or VPN sessions. |

> [!TIP]
> **Online won't connect even though Epic Games is signed in?** Open **`NET`**, sign out of your Epic Games account, and sign back in — this refreshes the session and fixes most connection errors.

### Top-Left Quick Row (`ESC` / `HERO` / `PIN✕`)

In the top-left corner there is a row of **three quick buttons**:

| Button | What it does |
| :--- | :--- |
| **`ESC`** | Opens the Pause / Settings menu or goes back. |
| **`HERO`** | Cycles through your unlocked characters with a single button (also acts as Secondary Action / Info where applicable). |
| **`PIN✕`** | Instantly removes both active (in-progress) and already-placed map pings/markers created by tapping the screen. |

### Gameplay Controls & Gamepad

- **Left Virtual Stick:** Move your character.
- **`ACT`:** Main action (pick up, drop, mine, chop, place tracks, interact).
- **`DASH`:** Dash / throw.
- **`OK`:** Confirm / accept in menus.
- **`EMOTE`:** Open the emoji wheel.
- **Direct Screen Tap:** Tap UI elements or place map pings.
- **Hardware Gamepad (Bluetooth / USB):** Plug-and-play with the original PC/console control scheme. You can also hide touch buttons anytime via `PAD` → `Hidden`.

---

## ⚙️ Graphics & Performance Settings

Extra mobile-oriented options are integrated directly into the game's native **Settings → Graphics** menu (available in both the 3D lobby menu and the 2D `ESC` menu) and apply immediately:

- **Resolution:** Aspect-matched scaling steps from **40%** to **100%** of your screen resolution.
- **MSAA (Anti-Aliasing):** `Off` / `2x` *(default)* / `4x`.
- **Shadow Resolution:** `Off` / `512` / `1024` / `2048` *(default)* / `4096`.

### Recommended Presets

| Device Class | Resolution | MSAA | Shadows |
| :--- | :--- | :--- | :--- |
| **Budget / Older phones (Android 7–11)** | `50%–70%` | `Off` | `Off` or `512` |
| **Mid-range phones (e.g. Mali-G68 / Snapdragon 6/7-series)** | `70%–85%` | `Off` or `2x` | `1024` |
| **Flagship phones (Dimensity 9000+ / Snapdragon 8-series)** | `90%–100%` | `2x` | `2048` |

---

## 📲 Installation & Safe Updating

- **Download:** Grab the latest APK from **[GitHub Releases](https://github.com/AssassinRuss/Unrailed-Mobile/releases/latest)**.
- **Requirements:** Android **7.0+** (`arm64-v8a` / 64-bit device), ~500 MB free storage.
- **Updating to a newer version:** Simply install the new APK **directly on top** of your existing installation (tap **Update**). **Do not uninstall** the old version first — this preserves all your saves, graphics settings, `PAD` layout, and Epic Games sign-in.
- **Auto-updates via Obtainium:** You can add `https://github.com/AssassinRuss/Unrailed-Mobile` in **[Obtainium](https://obtainium.imranr.dev/)** to track and install new APK releases automatically.
- **Install failed?** Make sure the APK download finished completely, your device runs `arm64-v8a` Android 7.0+, **"Install unknown apps"** is enabled for your browser/file manager, and no third-party re-signed build is already installed with the same package ID.

---

## 🛠️ Building from Source

> **Note:** No copyrighted retail game files or assets are included in this repository. To build your own APK, you must provide the game files from a **legally owned PC copy of Unrailed!**.

High-level build pipeline:
1. **Prerequisites:** `.NET 9 SDK` (`android` workload), Android SDK (`android-35`), Android NDK `27.x`, CMake + Ninja, JDK 21.
2. **Native libraries:** Build ARM64 `.so` libraries (`SDL2`, `SDL2_image`, `FreeType`, `MojoShader`, `FAudio`, custom bridge & stubs) via `native/build_native.ps1`.
3. **Unpack & Patch:** Extract and patch the managed game assemblies using `tools/unpack` and `tools/patcher`.
4. **Bundle Assets & Build APK:** Package the game's `Content/` folder into `app/Assets/unrailed_content.zip` and run:
   ```powershell
   dotnet build app/UnrailedAndroid.csproj -c Release -p:AndroidPackageFormat=apk
   ```

---

## ⚖️ Disclaimer

**Unrailed! Mobile** is an **unofficial, non-commercial, fan-made port wrapper** created for educational and personal use. It is **not affiliated with, endorsed by, or connected to Indoor Astronaut or Daedalic Entertainment**.

- **No copyrighted assets or game binaries** are distributed in this repository.
- **No DRM or ownership bypass:** Official online crossplay requires owning **Unrailed!** in your Epic Games library and authenticates directly against Epic's official ownership verification.
- All trademarks, game assets, and copyrights belong to their respective owners. Please support the original developers by purchasing **Unrailed!** on official platforms.

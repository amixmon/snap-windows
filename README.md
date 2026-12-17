<img src="src/Snap/Assets/Snap-logo.png" width="96" height="96" alt="Snap logo">

# Snap

**Open. Select. Capture.** A native Windows screenshot and screen recording tool inspired by Ubuntu’s GNOME overlay, built with WPF and .NET 8.

[![Download Snap for Windows](docs/assets/download-windows.svg)](https://github.com/amixmon/snap-windows/releases/download/v0.1.0/Snap-Setup-0.1.0-x64.exe)

Open Snap, choose an area, screen or window and press **Enter**. Snap saves your screenshot and copies it to the clipboard. It remembers your last area, display, mode and pointer setting. Press **O** for options or **Ctrl+E** to mark up a screenshot before saving.

## See Snap in action

These previews show the 0.2.0 overlay rendered with a sample background.

**Select and refine.** Drag to select an area, then move or resize the frame before capturing.

![Snap screenshot overlay with a selected area, resize handles, and capture bar](docs/screenshots/selection.png)

**Switch to recording.** Choose video mode and use the red capture button. Audio is off by default. Here the microphone is enabled for one recording.

![Snap in recording mode with the video toggle selected and a red capture button](docs/screenshots/recording.png)

**Keep the result.** PNG screenshots save automatically to **Pictures/Screenshots** and copy to the clipboard for pasting.

![A PNG screenshot captured with Snap](docs/screenshots/captured.png)

## Get Snap

The downloads below are **0.1.0**. For the 0.2.0 features described here, [build from source](#build-from-source).

**[Download the Windows installer](https://github.com/amixmon/snap-windows/releases/download/v0.1.0/Snap-Setup-0.1.0-x64.exe)** for the easiest setup. Prefer a portable app? [Download the ZIP](https://github.com/amixmon/snap-windows/releases/download/v0.1.0/Snap-Windows-x64.zip), or [build Snap from source](#build-from-source).

Requires **Windows 10 version 2004 (build 19041) or later, or Windows 11, on an x64 PC**. ARM64 and 32-bit Windows are not supported by these packages.

| Download | How to use it |
| --- | --- |
| [Snap-Setup-0.1.0-x64.exe](https://github.com/amixmon/snap-windows/releases/download/v0.1.0/Snap-Setup-0.1.0-x64.exe) — recommended | Run the setup wizard. Installs for your Windows account with Start menu shortcuts, an optional desktop shortcut, and an uninstaller. |
| [Snap-Windows-x64.zip](https://github.com/amixmon/snap-windows/releases/download/v0.1.0/Snap-Windows-x64.zip) | Extract the whole ZIP and open `Snap/Snap.exe`. Keep all files in the extracted folder together. |

[Release notes](https://github.com/amixmon/snap-windows/releases/tag/v0.1.0) · [SHA-256 checksums](https://github.com/amixmon/snap-windows/releases/download/v0.1.0/SHA256SUMS.txt)

Self-contained builds include the .NET runtime and work offline. The app and installer are currently **unsigned**; Windows may display an unknown-publisher or SmartScreen reputation warning.

Uninstall through **Settings → Apps → Installed apps → Snap**. Your screenshots and recordings are preserved.

## Capture in seconds

1. Open **Snap** from Start, a desktop shortcut, or `Snap.exe`.
2. Choose **Selection**, **Screen**, or **Window**. Draw a selection, drag inside it to move it, or resize with its edges and corner handles.
3. Click the round capture button or press **Enter**. Press **Esc** to cancel.

Releasing the mouse keeps the overlay open so you can refine the selection. The pointer button controls whether the mouse pointer appears in your capture.

Open **⋯** to choose save folders or set a one-time delay of 3, 5 or 10 seconds. For a delayed screenshot, Snap waits before reading the screen so you can open a menu or arrange a window.

- **Screenshots** save to **Pictures/Screenshots** and copy to the clipboard. **Clipboard only** skips the file. To mark up a shot, press **Ctrl+E** or choose **Annotate or redact** before capturing. Use arrows, rectangles, text, highlights, pen or solid black redaction. **Done** saves and copies the flattened image according to your preferences. Cancelling discards the edit.
- **Recordings** save to **Videos/Screencasts** as H.264 MP4. Choose an area, a display or a window. Drag the timer to move it and use the buttons to pause, resume or stop. The size shown during recording is an estimate. The saved notification shows the file size.
- **Video options** include Balanced (default), Compact and High. All three preserve the selected resolution apart from rounding odd dimensions down to even pixels. Choose microphone, system audio or both for a single recording. Audio is encoded as stereo AAC.
- **Local storage** keeps preferences in `%LocalAppData%\Snap\settings.json`. Snap does not upload captures or require an account.

| Overlay shortcut | Action |
| --- | --- |
| S / C / W | Selection / Screen / Window |
| Arrow keys / Shift+arrows | Move the selection by 1 / 10 pixels |
| O | Open capture options |
| Ctrl+E | Annotate or redact a screenshot |
| P | Toggle mouse pointer |
| V | Switch screenshot / recording mode |
| Enter / Space / Ctrl+C | Capture or start recording |
| Esc | Cancel |

## Optional tray mode

For shortcuts while other apps are active, open **Snap (background mode)** from Start, or run:

```powershell
.\Snap.exe --background
```

| Global shortcut | Action |
| --- | --- |
| Print Screen or Ctrl+Alt+S | Open the capture overlay |
| Alt+Print Screen | Capture the focused window |
| Shift+Print Screen | Capture the whole desktop directly |
| Ctrl+Alt+D | Take a screenshot of the previous selection without opening the overlay |
| Ctrl+Alt+Shift+R | Open recording mode, or stop an active recording |

Windows or another app may already use a shortcut. If registration fails, open Snap from the tray instead. Customize the five tray shortcuts under **⋯ → Keyboard shortcuts**. Print Screen is an additional shortcut when available. Enable **Start in tray at login** if you want background mode each time you sign in. Both background mode and login startup are optional.

Quit from the tray menu, or run `Snap.exe --quit`.

## Build from source

On Windows, install the **.NET 8 SDK**, open PowerShell in the repository root, then run:

```powershell
.\build.ps1 -SelfContained -Test
.\dist\Snap\Snap.exe
```

This publishes an x64 build with the runtime included and runs the built-in checks. Omit `-SelfContained` for a smaller build that requires the **.NET 8 Desktop Runtime** on the target computer. Build outputs and locally installed tools are excluded from Git.

To build the setup wizard, install the official **Inno Setup compiler**; versions **6.7.3** and **7.1.0** are supported. The compiler is not bundled in this repository. Then run:

```powershell
.\build-installer.ps1 -Test
```

If needed, supply the compiler location with `-Compiler 'C:\Program Files\Inno Setup 7\ISCC.exe'`. The output and checksum are written to `dist/installer`. See the [installer guide](installer/README.md) for packaging and release checks.

## Status and limitations

The 0.2.0 source build passed **16 built-in tests**. See [verification notes](docs/VERIFICATION.md) for the recording comparison, test scope and remaining manual checks.

- Window previews depend on how each app responds to Windows' `PrintWindow` API. Keep the target window open and restored. Minimizing it or closing it can stop recording. Protected or GPU-rendered content may be unavailable.
- On two 8-second 1080p text samples, Balanced produced files 65–69% smaller than 0.1.0. Other content and encoders will vary.
- Live microphone and playback mixing, mixed-DPI monitor transitions and clean-machine installation still need verification.

The workflow follows Ubuntu 22.04 and later's GNOME overlay. Snap is an independent Windows project. See [research and platform notes](docs/RESEARCH.md) for the intended behavior and primary references.

## Contribute

Bug reports, practical Windows compatibility feedback, and focused improvements are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) to build, verify changes, and report issues without exposing sensitive desktop content.

## License and artwork

Snap is available under the **MIT License**; see [LICENSE](LICENSE). Bundled .NET runtime components retain their own license and third-party notices in release packages.

Snap’s orange mark is an [original SVG](src/Snap/Assets/Snap-logo.svg). Python renders the checked-in Windows and installer artwork. See [branding notes](docs/BRANDING.md).

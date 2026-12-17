# Verification

## 0.2.0 · 17 December 2026

The self-contained .NET 8 Release build for Windows x64 passed all 16 built-in checks on Windows 11 Pro build 26300. New coverage includes persisted settings, invalid settings, detached monitors, toolbar placement, pixel coverage for redaction, quality presets, pause timing, stopping while paused and an MP4 with synthetic stereo audio. The tests use generated content. The video and AAC tracks decoded successfully.

### File size comparison

On the same Intel Core i9-14900HX machine, the old and new Windows Media Foundation writers received identical silent 1920 × 1080 RGB frames at 30 fps. Each eight-second sample contains a page of 15 px text, charts and a moving marker. The scrolling version moves the page vertically. Numbers are decimal MB for one encode per configuration.

| Sample | 0.1.0 | Compact | Balanced | High |
| --- | ---: | ---: | ---: | ---: |
| Mostly still | 13.61 | 2.59 | 4.80 | 7.87 |
| Scrolling | 16.41 | 2.57 | 5.12 | 9.38 |

Balanced used 65% and 69% less storage respectively. Decoded text remained readable at the midpoint of the scrolling clip. At that frame, luma PSNR relative to the source was 35.37 dB before and 35.16 dB on Balanced. The still-page equivalents were 36.64 dB and 36.59 dB. These are single-frame checks, and file size varies with content, device and audio. The existing hardware-transform preference remains enabled. The encoder selected by Windows was not identified.

### Interaction and packaging

A local WPF harness exercised the toolbar, options, saved selection, clipboard-only toggle, markup request and pause, resume and stop controls with synthetic input. The README images use the WPF overlay rendered against a sample background. A separate offscreen test window was moved and resized while recording. Its decoded image retained the original video frame size. Markup checks used a 1283 × 641 sample and confirmed that undo restored the image and opaque masks covered fractional drag boundaries.

The system playback endpoint initialized without starting capture. Separate synthetic audio checks covered silence, packet timing and a 440 Hz test tone. Live microphone and playback mixing, cross-application clipboard paste, tray shortcut conflicts, sign-in startup and physical mixed-DPI displays remain manual checks. No private desktop or microphone samples were used.

The unsigned installer compiled with Inno Setup. The workstation already has Snap installed. The real install, upgrade and uninstall tests require a clean account and were not repeated for 0.2.0.

## 0.1.0 history

Verified on 22 October 2026 on the current Windows workstation.

`./build.ps1 -SelfContained -Test` publishes a Windows x64 application with the .NET Desktop Runtime included. The Release build completed without warnings or errors. All 11 built-in checks passed; the detailed report is generated at `artifacts/self-test/results.txt`.

The checks cover selection initialization, negative desktop coordinates, clamping, move/resize behavior, reverse dragging, pixel rounding, invalid capture dimensions, PNG pixel preservation, native H.264 encoding, MP4 finalization, and native Windows decoding. The decoded test video has a 320 × 180 visible image, with the expected red top and blue bottom; Windows reports a padded 320 × 192 storage surface, which the test handles through the display aperture.

The live standalone application was also opened and inspected through Windows accessibility tools. Region drawing kept the overlay open after mouse release; window mode displayed selectable previews; video mode disabled window selection and changed the shutter to red. A real region capture produced a 262 × 175 PNG in Pictures/Screenshots. Escape dismissed the final standalone build and ended the process.

Clipboard persistence across destination applications, real recording stop interaction, global shortcuts from another application, and mixed-DPI multi-monitor hardware remain manual checks. The automated recording test uses generated pixels; it does not record the desktop. Window preview fallbacks are visible for applications that cannot render through PrintWindow, as described in the research notes.

The packaged `dist/Snap-Windows-x64.zip` contains the `Snap` output folder. Keep its files together when moving it to another Windows x64 machine.

## Launch timing (23 October 2026)

Shortcut launches, including requests forwarded to an existing background instance, and tray capture actions now wait 400 ms before the overlay freezes the desktop. This gives Start/search and tray menus time to finish their closing animation. Hotkey captures remain immediate. Application shutdown cancels the pending wait.

The self-contained Release build passed all 11 self-tests, and the updated installer compiled successfully. Process checks also passed for normal launch and shutdown, shortcut relaunch into a background instance, and quitting during a pending launcher capture, with no new application errors. Their report is generated at `artifacts/launch-check-results.txt`. Visual checks of Start/search and tray-menu closing remain manual; the 400 ms allowance does not observe animation completion on unusually slow systems. The existing ZIP has not been repackaged for this change.

## Branding and setup wizard

The generated source logo has a transparent background and measures 1254 × 1254 pixels. Windows icon frames cover 16, 20, 24, 32, 40, 48, 64, 128 and 256 pixels. The embedded executable icon was extracted and visually checked at Windows icon size. The source and setup use the same mark.

`build-installer.ps1 -Test` completed with Inno Setup 7.1.0, producing the offline, per-user x64 setup. The compiler download's SHA-256 matched its official release asset and its Authenticode signature was valid for Pyrsys B.V. The generated Snap setup is unsigned.

The actual setup executable passed four smoke-test groups on Windows 11: fresh installation with bundled runtime, notices, shortcuts and uninstall registration; all 11 app self-tests from the installed executable; reinstall/update with graceful closure of background mode; and uninstall with removal of tracked payload/shortcuts/registration while preserving a user-created file. These tests used a temporary project directory and the real setup/uninstaller. Logs and results are under `artifacts/installer-smoke`.

No clean Windows 10 machine or code-signing certificate was available for testing. The installer declares Windows 10 build 19041 or later on x64; other architectures are rejected. The setup wizard's generated artwork is checked separately from its installation behavior.

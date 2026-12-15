# Nothing Headphone (a) — Windows Control

A lightweight, native, zero-dependency Windows desktop utility for **Nothing Headphone (a)** (`B186` / `B198`) inspired by the minimalist **Nothing OS** design language.

Built in pure C# (WinForms + GDI+ + Win32 Bluetooth RFCOMM / Winsock2 `AF_BTH`). Compiles into a single standalone **~95 KB `.exe`** with no Electron, no Node.js, and no external NuGet packages.

> **Disclaimer:** This is an unofficial open-source community project and is not affiliated with, endorsed by, or connected to Nothing Technology Limited.

---

## Screenshots

<p align="center">
  <img src="screenshots/home.png" alt="Home Screen — Battery, ANC, Spatial Audio, LDAC" width="320" />
  &nbsp;&nbsp;&nbsp;
  <img src="screenshots/equalizer.png" alt="8-Band Parametric Equalizer & Ultra Bass" width="320" />
</p>

<p align="center">
  <strong>Always-visible minimalist taskbar battery pill</strong> (Red = ANC · Blue = Transparency · Gray = Off)<br/><br/>
  <img src="screenshots/taskbar-pill.png" alt="Taskbar Battery Pill States" />
</p>

---

## Features / Возможности

- **Always-Visible Taskbar Battery Pill** — Minimalist dot + percentage widget docked directly on the Windows taskbar (no need to open the hidden tray!).
  - **Red dot:** Active Noise Cancellation (ANC)
  - **Blue dot:** Transparency Mode
  - **Gray dot:** Off
  - Draggable anywhere on the taskbar, DPI-aware, automatically hides in fullscreen games/video.
- **Noise Control (ANC / Transparency / Off)** — Full support for Low, Mid, High, and Adaptive ANC levels, synced live with the physical headphone button.
- **Global Hotkey (`Ctrl + Alt + N`)** — Cycle ANC → Transparency → Off from any game or app.
- **Nothing X Equalizer**:
  - **Simple Mode:** Balanced, Voice, More Treble, More Bass, and Custom 3-band EQ (`140 Hz`, `980 Hz`, `3.5 kHz`, -6 to +6 dB with automatic anti-clipping `totalGain`).
  - **Advanced 8-Band Parametric EQ:** Interactive 20 Hz – 20 kHz logarithmic frequency response graph with draggable nodes, frequency, gain, and Q-factor control.
  - **Ultra Bass (Bass Enhance):** Toggle + 5 intensity levels.
- **Spatial Audio:** Concert Mode, Cinema/Theatre Mode, and Off (`Концерт` / `Театр` / `Выкл`).
- **High-Quality Audio (AAC ⇄ LDAC):** Toggles headphone-side LDAC mode with automatic reconnect after headphone reboot.
  - *Note:* Windows' built-in Bluetooth A2DP driver only supports SBC/AAC out of the box. To stream LDAC from Windows, use an LDAC-capable A2DP driver/streamer (such as Alternative A2DP Driver or open-source user-mode LDAC solutions).
- **Auto-Launch on Bluetooth Connect (`--watch`):** Quietly monitors your paired Nothing Headphone (a) and automatically opens the app & taskbar pill when you turn the headphones on.

---

## Build from Source / Сборка из исходников

No Visual Studio or SDK installation is required — Windows 10/11 already includes the C# compiler (`csc.exe` in `.NET Framework 4.x`).

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The standalone executable will be created at `bin\NothingHeadphoneA.exe`.

### Optional: Desktop Shortcut & Auto-Launch on Connect

```powershell
powershell -ExecutionPolicy Bypass -File .\install_shortcut.ps1
```

---

## Linux Support (Beta)

A zero-dependency Python 3 Linux version (**GUI + CLI + Waybar panel module**) using native `socket.AF_BLUETOOTH` + BlueZ is available in [`linux/`](linux/LINUX.md):

```bash
# Nothing OS GUI (requires python3-tk)
python3 linux/nothing_headphone_a.py

# CLI & Waybar panel battery pill
python3 linux/nothing_headphone_a.py --status
python3 linux/nothing_headphone_a.py --waybar
python3 linux/nothing_headphone_a.py --anc high
python3 linux/nothing_headphone_a.py --spatial concert
```

See [linux/LINUX.md](linux/LINUX.md) for full Linux & Waybar setup instructions.

---

## Notes / Примечания

- **Dual Connection (Phone + PC):** Nothing Headphone (a) exposes a single `NT LINK` RFCOMM control channel (Port 15). If your phone's Nothing X app is actively holding the control channel via Dual Connection, Windows may receive a timeout (`WSA 10051 / 10060`) until Nothing X on the phone is closed or Bluetooth is briefly reconnected.
- **Windows SmartScreen:** Because prebuilt `.exe` binaries in Releases are unsigned, Windows SmartScreen may show a warning (*More info → Run anyway*). You can always inspect the source code and compile locally in 1 second with `build.ps1`.
- **Protocol Diagnostics:** Click the `⚙` icon in the top-right corner to view live Bluetooth TX/RX protocol logs (also saved to `%AppData%\NothingHeadphoneA\debug.log`).

---

## License

MIT License — see [LICENSE](LICENSE).

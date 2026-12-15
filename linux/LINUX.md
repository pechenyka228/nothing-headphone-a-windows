# Nothing Headphone (a) — Linux Control (Beta)

Native Linux GUI, CLI, and Waybar/Polybar integration for **Nothing Headphone (a)** (`B186` / `B198`).

- **Zero `pip` dependencies** — uses Python 3 standard library (`socket.AF_BLUETOOTH` + BlueZ `bluetoothctl` + `tkinter` for GUI).
- Supports **Battery**, **ANC (Low / Mid / High / Adaptive / Transparency / Off)**, **Simple & 8-Band Parametric EQ**, **Ultra Bass**, **Spatial Audio (Concert / Cinema / Off)**, and **AAC ⇄ LDAC** (bonus: PipeWire on Linux streams LDAC natively out of the box!).

> *Note: Built directly from the hardware-verified Windows protocol implementation. Community feedback and bug reports on Linux distros are very welcome!*

---

## Requirements

- Linux with **BlueZ** (`bluetoothctl`) and **Python 3.8+** compiled with `AF_BLUETOOTH` (default on Arch, Ubuntu, Fedora, Debian, SteamOS).
- For GUI mode only: `tkinter`
  - Ubuntu / Debian: `sudo apt install python3-tk`
  - Arch / EndeavourOS: `sudo pacman -S tk`
  - Fedora: `sudo dnf install python3-tkinter`

---

## Usage

### 1. GUI (Nothing OS style)

```bash
python3 linux/nothing_headphone_a.py
```

### 2. CLI

```bash
# Show battery, ANC, EQ, Spatial Audio, LDAC & firmware
python3 linux/nothing_headphone_a.py --status

# Switch Noise Control
python3 linux/nothing_headphone_a.py --anc high
python3 linux/nothing_headphone_a.py --anc transparency
python3 linux/nothing_headphone_a.py --anc off

# Spatial Audio (Concert / Cinema / Off)
python3 linux/nothing_headphone_a.py --spatial concert
python3 linux/nothing_headphone_a.py --spatial cinema
python3 linux/nothing_headphone_a.py --spatial off

# Equalizer & Ultra Bass
python3 linux/nothing_headphone_a.py --eq bass
python3 linux/nothing_headphone_a.py --bass on --bass-level 4

# High-Quality Audio (LDAC)
python3 linux/nothing_headphone_a.py --ldac on
```

*(Pass `--mac XX:XX:XX:XX:XX:XX` if you want to skip `bluetoothctl` auto-detection.)*

### 3. Waybar Panel Pill (Battery + ANC Dot)

Add to your Waybar `config.jsonc`:

```jsonc
"custom/nothing-headphone": {
  "exec": "python3 /path/to/linux/nothing_headphone_a.py --waybar",
  "return-type": "json",
  "interval": 30,
  "on-click": "python3 /path/to/linux/nothing_headphone_a.py"
}
```

And in `style.css`:

```css
#custom-nothing-headphone.anc { color: #D71921; }
#custom-nothing-headphone.transparency { color: #3898FF; }
#custom-nothing-headphone.off { color: #A1A1AA; }
#custom-nothing-headphone.disconnected { color: #52525B; }
```

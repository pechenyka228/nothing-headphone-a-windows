#!/usr/bin/env python3
"""
Nothing Headphone (a) — Linux Control App (GUI + CLI + Waybar)
Zero external pip dependencies: uses Python 3 stdlib (AF_BLUETOOTH + tkinter).
"""

import argparse
import json
import math
import sys
import threading
import time
from typing import List, Optional

import bt_linux
import nothing_protocol as proto


# ---- CLI / Waybar Mode (works headless without tkinter) ----

def run_cli(args: argparse.Namespace) -> int:
    dev = bt_linux.find_nothing_device(args.mac)
    if not dev:
        if args.waybar:
            print(json.dumps({"text": "○ --", "tooltip": "Nothing Headphone (a) not paired", "class": "disconnected"}))
            return 0
        print("Error: No paired Nothing Headphone (a) found. Pair via Bluetooth or pass --mac.", file=sys.stderr)
        return 1

    state = {
        "battery": -1,
        "charging": False,
        "anc": proto.AncMode.UNKNOWN,
        "eq": proto.SimpleEqPreset.BALANCED,
        "spatial": proto.SpatialAudioMode.OFF,
        "ldac": False,
        "fw": "",
    }
    got_battery = threading.Event()
    got_anc = threading.Event()

    def handle_pkt(pkt: proto.NothingPacket) -> None:
        rc = pkt.request_cmd
        if rc in (proto.CMD_GET_BATTERY, proto.CMD_EVENT_BATTERY):
            bi = proto.parse_battery(pkt.payload)
            if bi.level >= 0:
                state["battery"] = bi.level
                state["charging"] = bi.is_charging
                got_battery.set()
        elif rc in (proto.CMD_GET_ANC, proto.CMD_EVENT_ANC_CHANGED):
            m = proto.parse_anc(pkt.payload)
            if m != proto.AncMode.UNKNOWN:
                state["anc"] = m
                got_anc.set()
        elif rc == proto.CMD_GET_EQ_MODE:
            state["eq"] = proto.parse_eq_mode(pkt.payload)
        elif rc == proto.CMD_GET_SPATIAL_AUDIO:
            state["spatial"] = proto.parse_spatial_audio(pkt.payload)
        elif rc == proto.CMD_GET_LHDC_LDAC:
            state["ldac"] = proto.parse_ldac_enabled(pkt.payload)
        elif rc == proto.CMD_GET_FIRMWARE:
            fw = proto.parse_ascii_string(pkt.payload)
            if fw:
                state["fw"] = fw

    client = bt_linux.LinuxRfcommClient()
    client.on_packet = handle_pkt
    if not client.connect(dev.mac, dev.name, args.port):
        if args.waybar:
            print(json.dumps({"text": "○ --", "tooltip": f"{dev.name} disconnected", "class": "disconnected"}))
            return 0
        print(f"Error: Failed to connect to {dev.name} ({dev.mac}).", file=sys.stderr)
        return 1

    try:
        # Wait briefly for initial activation + query responses
        got_battery.wait(timeout=2.5)
        got_anc.wait(timeout=1.0)

        did_action = False
        if args.anc:
            anc_map = {
                "high": proto.AncMode.HIGH,
                "mid": proto.AncMode.MID,
                "low": proto.AncMode.LOW,
                "adaptive": proto.AncMode.ADAPTIVE,
                "transparency": proto.AncMode.TRANSPARENCY,
                "off": proto.AncMode.OFF,
            }
            mode = anc_map[args.anc]
            client.send_command(proto.CMD_SET_ANC, proto.build_set_anc_payload(mode))
            state["anc"] = mode
            did_action = True
            time.sleep(0.25)

        if args.spatial:
            sp_map = {
                "concert": proto.SpatialAudioMode.CONCERT,
                "cinema": proto.SpatialAudioMode.CINEMA,
                "theatre": proto.SpatialAudioMode.CINEMA,
                "off": proto.SpatialAudioMode.OFF,
            }
            sm = sp_map[args.spatial]
            client.send_command(proto.CMD_SET_SPATIAL_AUDIO, proto.build_set_spatial_audio_payload(sm))
            state["spatial"] = sm
            did_action = True
            time.sleep(0.25)

        if args.eq:
            eq_map = {
                "balanced": proto.SimpleEqPreset.BALANCED,
                "voice": proto.SimpleEqPreset.VOICE,
                "treble": proto.SimpleEqPreset.MORE_TREBLE,
                "bass": proto.SimpleEqPreset.MORE_BASS,
            }
            pr = eq_map[args.eq]
            client.send_command(proto.CMD_SET_ADVANCE_EQ_MODE, proto.build_set_advance_eq_mode_payload(False))
            client.send_command(proto.CMD_SET_EQ_MODE, proto.build_set_eq_mode_payload(pr))
            state["eq"] = pr
            did_action = True
            time.sleep(0.25)

        if args.bass:
            en = args.bass == "on"
            lvl = max(1, min(5, args.bass_level))
            client.send_command(proto.CMD_SET_BASS_BOOST, proto.build_set_bass_boost_payload(en, lvl))
            did_action = True
            time.sleep(0.25)

        if args.ldac:
            en = args.ldac == "on"
            client.send_command(proto.CMD_SET_LHDC_LDAC, proto.build_set_ldac_payload(en))
            state["ldac"] = en
            did_action = True
            time.sleep(0.3)

        if args.waybar:
            anc = state["anc"]
            is_anc = anc in (proto.AncMode.HIGH, proto.AncMode.MID, proto.AncMode.LOW, proto.AncMode.ADAPTIVE)
            cls = "anc" if is_anc else ("transparency" if anc == proto.AncMode.TRANSPARENCY else "off")
            pct = f"{state['battery']}%" if state["battery"] >= 0 else "..."
            bolt = "⚡" if state["charging"] else ""
            tip = (
                f"{dev.name} ({state['fw'] or 'Connected'})\n"
                f"Battery: {pct}{bolt}\n"
                f"Noise Control: {anc.name.title()}\n"
                f"Spatial Audio: {state['spatial'].name.title()}\n"
                f"Codec: {'LDAC' if state['ldac'] else 'AAC'}"
            )
            print(json.dumps({"text": f"● {pct}{bolt}", "tooltip": tip, "class": cls}))
        elif args.status or not did_action:
            pct = f"{state['battery']}%" if state["battery"] >= 0 else "Unknown"
            print(f"Device:        {dev.name} [{dev.mac}]")
            if state["fw"]:
                print(f"Firmware:      {state['fw']}")
            print(f"Battery:       {pct}{' (Charging)' if state['charging'] else ''}")
            print(f"Noise Control: {state['anc'].name.title()}")
            print(f"Equalizer:     {state['eq'].name.title()}")
            print(f"Spatial Audio: {state['spatial'].name.title()}")
            print(f"Audio Codec:   {'LDAC' if state['ldac'] else 'AAC'}")
        else:
            print("OK")
    finally:
        client.disconnect()
    return 0


# ---- Minimalist Nothing OS GUI (stdlib tkinter — zero pip installs) ----

BG_WIN = "#000000"
BG_CARD = "#141416"
BG_PILL = "#1E1E22"
BG_PILL_HOVER = "#2A2A30"
BORDER = "#26262C"
FG_PRIMARY = "#F5F5F7"
FG_SECONDARY = "#8E8E98"
FG_MUTED = "#5C5C66"
ACCENT_RED = "#D71921"
ACCENT_BLUE = "#3898FF"
ACCENT_WHITE = "#F2F2F5"


def run_gui(explicit_mac: Optional[str], port: int) -> int:
    try:
        import tkinter as tk
    except ImportError:
        print(
            "tkinter is not installed. Install python3-tk (e.g. `sudo apt install python3-tk` "
            "or `sudo pacman -S tk`), or use CLI/Waybar mode (`--status`, `--waybar`, `--anc`, etc.).",
            file=sys.stderr,
        )
        return 1

    class NothingLinuxApp:
        def __init__(self, root: tk.Tk):
            self.root = root
            self.root.title("Nothing Headphone (a)")
            self.root.configure(bg=BG_WIN)
            self.root.geometry("400x700")
            self.root.resizable(False, False)

            self.client = bt_linux.LinuxRfcommClient()
            self.client.on_packet = lambda p: self.root.after(0, self._on_packet, p)
            self.client.on_connection_changed = lambda c, m: self.root.after(0, self._on_conn, c, m)
            self.client.on_log = lambda line: self.root.after(0, self._append_log, line)

            self.connected = False
            self.battery = -1
            self.charging = False
            self.anc = proto.AncMode.UNKNOWN
            self.last_anc = proto.AncMode.HIGH
            self.eq_preset = proto.SimpleEqPreset.BALANCED
            self.advance_eq = False
            self.bands8: List[proto.EqBand] = proto.create_default_8_bands()
            self.sel_band = 0
            self.spatial = proto.SpatialAudioMode.OFF
            self.bass_on = False
            self.bass_lvl = 3
            self.ldac = False
            self.fw = ""
            self.status_msg = "Disconnected"
            self.active_tab = "home"
            self.devices: List[bt_linux.LinuxBtDevice] = []

            self._build_ui()
            self._refresh_devices()
            self.root.after(300, self._auto_connect)
            self._schedule_poll()
            self.root.protocol("WM_DELETE_WINDOW", self._on_close)

        def _make_card(self, parent: tk.Widget, pady=(0, 10)) -> tk.Frame:
            f = tk.Frame(parent, bg=BG_CARD, highlightbackground=BORDER, highlightthickness=1)
            f.pack(fill="x", pady=pady)
            return f

        def _make_btn(self, parent: tk.Widget, text: str, cmd, width=None) -> tk.Button:
            b = tk.Button(
                parent,
                text=text,
                command=cmd,
                bg=BG_PILL,
                fg=FG_PRIMARY,
                activebackground=BG_PILL_HOVER,
                activeforeground=FG_PRIMARY,
                relief="flat",
                bd=0,
                font=("Sans", 9, "bold"),
                cursor="hand2",
                padx=8,
                pady=7,
            )
            if width:
                b.configure(width=width)
            return b

        def _build_ui(self) -> None:
            # Header
            hdr = tk.Frame(self.root, bg=BG_WIN, padx=16, pady=12)
            hdr.pack(fill="x")
            self.lbl_dot = tk.Label(hdr, text="●", bg=BG_WIN, fg=FG_MUTED, font=("Sans", 11))
            self.lbl_dot.pack(side="left")
            tk.Label(
                hdr, text=" HEADPHONE (a)", bg=BG_WIN, fg=FG_PRIMARY, font=("Monospace", 13, "bold")
            ).pack(side="left")
            self.btn_gear = self._make_btn(hdr, "⚙", lambda: self._switch_tab("settings" if self.active_tab != "settings" else "home"))
            self.btn_gear.configure(padx=8, pady=3)
            self.btn_gear.pack(side="right")

            # Content host
            self.host = tk.Frame(self.root, bg=BG_WIN, padx=16)
            self.host.pack(fill="both", expand=True)

            self.page_home = tk.Frame(self.host, bg=BG_WIN)
            self.page_eq = tk.Frame(self.host, bg=BG_WIN)
            self.page_settings = tk.Frame(self.host, bg=BG_WIN)

            self._build_home()
            self._build_eq()
            self._build_settings()

            # Bottom navigation
            nav = tk.Frame(self.root, bg=BG_WIN, padx=16, pady=12)
            nav.pack(fill="x", side="bottom")
            self.btn_nav_home = self._make_btn(nav, "Home", lambda: self._switch_tab("home"))
            self.btn_nav_home.pack(side="left", fill="x", expand=True, padx=(0, 5))
            self.btn_nav_eq = self._make_btn(nav, "Equalizer", lambda: self._switch_tab("eq"))
            self.btn_nav_eq.pack(side="left", fill="x", expand=True, padx=(5, 0))

            self._switch_tab("home")
            self._update_ui()

        def _build_home(self) -> None:
            # Hero Battery Card
            hero = self._make_card(self.page_home)
            top = tk.Frame(hero, bg=BG_CARD, padx=14, pady=12)
            top.pack(fill="x")
            self.lbl_bat = tk.Label(top, text="--%", bg=BG_CARD, fg=FG_MUTED, font=("Monospace", 26, "bold"))
            self.lbl_bat.pack(side="left")
            self.btn_conn = self._make_btn(top, "Connect", self._toggle_connect)
            self.btn_conn.pack(side="right")
            self.lbl_status = tk.Label(hero, text="Disconnected", bg=BG_CARD, fg=FG_SECONDARY, font=("Sans", 9), anchor="w")
            self.lbl_status.pack(fill="x", padx=14, pady=(0, 10))

            # Noise Control Card
            anc_card = self._make_card(self.page_home)
            tk.Label(anc_card, text="NOISE CONTROL", bg=BG_CARD, fg=FG_MUTED, font=("Monospace", 8, "bold"), anchor="w").pack(fill="x", padx=14, pady=(10, 6))
            row1 = tk.Frame(anc_card, bg=BG_CARD, padx=14)
            row1.pack(fill="x", pady=(0, 8))
            self.btn_anc = self._make_btn(row1, "ANC", lambda: self._set_anc(self.last_anc))
            self.btn_trans = self._make_btn(row1, "Transparency", lambda: self._set_anc(proto.AncMode.TRANSPARENCY))
            self.btn_off = self._make_btn(row1, "Off", lambda: self._set_anc(proto.AncMode.OFF))
            self.btn_anc.pack(side="left", fill="x", expand=True, padx=(0, 4))
            self.btn_trans.pack(side="left", fill="x", expand=True, padx=4)
            self.btn_off.pack(side="left", fill="x", expand=True, padx=(4, 0))

            self.anc_lvl_frame = tk.Frame(anc_card, bg=BG_CARD, padx=14)
            self.anc_lvl_frame.pack(fill="x", pady=(0, 10))
            self.anc_lvl_btns = {}
            for lbl, m in (("Low", proto.AncMode.LOW), ("Mid", proto.AncMode.MID), ("High", proto.AncMode.HIGH), ("Adaptive", proto.AncMode.ADAPTIVE)):
                b = self._make_btn(self.anc_lvl_frame, lbl, lambda mode=m: self._set_anc(mode))
                b.configure(pady=4, font=("Sans", 8, "bold"))
                b.pack(side="left", fill="x", expand=True, padx=2)
                self.anc_lvl_btns[m] = b

            # Quick EQ Card
            eq_card = self._make_card(self.page_home)
            tk.Label(eq_card, text="EQUALIZER", bg=BG_CARD, fg=FG_MUTED, font=("Monospace", 8, "bold"), anchor="w").pack(fill="x", padx=14, pady=(10, 6))
            qrow = tk.Frame(eq_card, bg=BG_CARD, padx=14)
            qrow.pack(fill="x", pady=(0, 12))
            self.quick_eq_btns = {}
            for lbl, pr in (("Balanced", proto.SimpleEqPreset.BALANCED), ("Voice", proto.SimpleEqPreset.VOICE), ("Treble+", proto.SimpleEqPreset.MORE_TREBLE), ("Bass+", proto.SimpleEqPreset.MORE_BASS)):
                b = self._make_btn(qrow, lbl, lambda p=pr: self._set_simple_eq(p))
                b.configure(font=("Sans", 8, "bold"))
                b.pack(side="left", fill="x", expand=True, padx=2)
                self.quick_eq_btns[pr] = b

            # Spatial Audio Card
            sp_card = self._make_card(self.page_home)
            tk.Label(sp_card, text="SPATIAL AUDIO", bg=BG_CARD, fg=FG_MUTED, font=("Monospace", 8, "bold"), anchor="w").pack(fill="x", padx=14, pady=(10, 6))
            srow = tk.Frame(sp_card, bg=BG_CARD, padx=14)
            srow.pack(fill="x", pady=(0, 12))
            self.sp_btns = {}
            for lbl, sm in (("Concert", proto.SpatialAudioMode.CONCERT), ("Cinema", proto.SpatialAudioMode.CINEMA), ("Off", proto.SpatialAudioMode.OFF)):
                b = self._make_btn(srow, lbl, lambda m=sm: self._set_spatial(m))
                b.pack(side="left", fill="x", expand=True, padx=3)
                self.sp_btns[sm] = b

            # LDAC Card
            ldac_card = self._make_card(self.page_home)
            lrow = tk.Frame(ldac_card, bg=BG_CARD, padx=14, pady=12)
            lrow.pack(fill="x")
            left = tk.Frame(lrow, bg=BG_CARD)
            left.pack(side="left", fill="x", expand=True)
            tk.Label(left, text="High-Quality Audio (LDAC)", bg=BG_CARD, fg=FG_PRIMARY, font=("Sans", 9, "bold"), anchor="w").pack(fill="x")
            self.lbl_ldac = tk.Label(left, text="AAC · Standard", bg=BG_CARD, fg=FG_SECONDARY, font=("Sans", 8), anchor="w")
            self.lbl_ldac.pack(fill="x")
            self.btn_ldac = self._make_btn(lrow, "OFF", self._toggle_ldac)
            self.btn_ldac.pack(side="right")

        def _build_eq(self) -> None:
            # 8-Band Parametric EQ Graph + Band controls
            card = self._make_card(self.page_eq)
            tk.Label(card, text="8-BAND PARAMETRIC EQ", bg=BG_CARD, fg=FG_MUTED, font=("Monospace", 8, "bold"), anchor="w").pack(fill="x", padx=14, pady=(10, 6))
            self.eq_canvas = tk.Canvas(card, width=338, height=130, bg="#08080A", highlightthickness=0)
            self.eq_canvas.pack(padx=14, pady=(0, 8))

            brow = tk.Frame(card, bg=BG_CARD, padx=14)
            brow.pack(fill="x", pady=(0, 8))
            self.band_btns = []
            for i in range(8):
                b = self._make_btn(brow, str(i + 1), lambda idx=i: self._select_band(idx))
                b.configure(padx=2, pady=3, font=("Monospace", 8, "bold"))
                b.pack(side="left", fill="x", expand=True, padx=2)
                self.band_btns.append(b)

            self.lbl_band_info = tk.Label(card, text="Band 1: 55 Hz · 0.0 dB · Q 1.00", bg=BG_CARD, fg=FG_SECONDARY, font=("Monospace", 8))
            self.lbl_band_info.pack(fill="x", padx=14)

            self.scl_gain = tk.Scale(
                card, from_=-6.0, to=6.0, resolution=0.5, orient="horizontal",
                bg=BG_CARD, fg=FG_PRIMARY, troughcolor=BG_PILL, highlightthickness=0,
                label="Gain (dB)", command=self._on_band_slider
            )
            self.scl_gain.pack(fill="x", padx=14, pady=(2, 4))

            arow = tk.Frame(card, bg=BG_CARD, padx=14)
            arow.pack(fill="x", pady=(4, 12))
            self._make_btn(arow, "Reset", self._reset_8_eq).pack(side="left", fill="x", expand=True, padx=(0, 4))
            b_apply = self._make_btn(arow, "Apply 8-Band EQ", self._apply_8_eq)
            b_apply.configure(bg=ACCENT_RED, fg="white")
            b_apply.pack(side="left", fill="x", expand=True, padx=(4, 0))

            # Ultra Bass Card
            ub = self._make_card(self.page_eq)
            tk.Label(ub, text="ULTRA BASS", bg=BG_CARD, fg=FG_MUTED, font=("Monospace", 8, "bold"), anchor="w").pack(fill="x", padx=14, pady=(10, 6))
            urow = tk.Frame(ub, bg=BG_CARD, padx=14)
            urow.pack(fill="x", pady=(0, 12))
            self.btn_bass_off = self._make_btn(urow, "Off", lambda: self._set_bass(False, self.bass_lvl))
            self.btn_bass_off.pack(side="left", fill="x", expand=True, padx=2)
            self.bass_btns = []
            for lvl in range(1, 6):
                b = self._make_btn(urow, str(lvl), lambda lv=lvl: self._set_bass(True, lv))
                b.pack(side="left", fill="x", expand=True, padx=2)
                self.bass_btns.append(b)

        def _build_settings(self) -> None:
            card = self._make_card(self.page_settings)
            tk.Label(card, text="BLUETOOTH DEVICE", bg=BG_CARD, fg=FG_MUTED, font=("Monospace", 8, "bold"), anchor="w").pack(fill="x", padx=14, pady=(10, 6))
            self.dev_var = tk.StringVar(value="")
            self.dev_menu = tk.OptionMenu(card, self.dev_var, "")
            self.dev_menu.configure(bg=BG_PILL, fg=FG_PRIMARY, highlightthickness=0, bd=0)
            self.dev_menu.pack(fill="x", padx=14, pady=(0, 8))
            self._make_btn(card, "Refresh Devices", self._refresh_devices).pack(fill="x", padx=14, pady=(0, 12))

            log_card = self._make_card(self.page_settings)
            tk.Label(log_card, text="PROTOCOL LOG", bg=BG_CARD, fg=FG_MUTED, font=("Monospace", 8, "bold"), anchor="w").pack(fill="x", padx=14, pady=(10, 4))
            self.txt_log = tk.Text(log_card, height=18, bg="#0A0A0C", fg="#AAD7AF", bd=0, font=("Monospace", 8))
            self.txt_log.pack(fill="both", expand=True, padx=12, pady=(0, 12))

        def _switch_tab(self, name: str) -> None:
            self.active_tab = name
            for p in (self.page_home, self.page_eq, self.page_settings):
                p.pack_forget()
            if name == "home":
                self.page_home.pack(fill="both", expand=True)
            elif name == "eq":
                self.page_eq.pack(fill="both", expand=True)
                self._draw_eq_graph()
            else:
                self.page_settings.pack(fill="both", expand=True)
            self._update_ui()

        def _refresh_devices(self) -> None:
            self.devices = bt_linux.discover_paired_devices()
            if explicit_mac and not any(d.mac == explicit_mac.upper() for d in self.devices):
                self.devices.insert(0, bt_linux.LinuxBtDevice(explicit_mac.upper(), "Nothing Headphone (a)", True))
            menu = self.dev_menu["menu"]
            menu.delete(0, "end")
            for d in self.devices:
                label = str(d)
                menu.add_command(label=label, command=lambda v=label: self.dev_var.set(v))
            if self.devices:
                self.dev_var.set(str(self.devices[0]))

        def _selected_device(self) -> Optional[bt_linux.LinuxBtDevice]:
            cur = self.dev_var.get()
            for d in self.devices:
                if str(d) == cur:
                    return d
            return self.devices[0] if self.devices else None

        def _auto_connect(self) -> None:
            d = self._selected_device()
            if d and (d.looks_like_nothing or explicit_mac):
                self._connect_async(d)

        def _toggle_connect(self) -> None:
            if self.client.is_connected:
                self.client.disconnect()
                return
            d = self._selected_device()
            if d:
                self._connect_async(d)

        def _connect_async(self, d: bt_linux.LinuxBtDevice) -> None:
            self.status_msg = f"Connecting to {d.name}..."
            self._update_ui()
            threading.Thread(target=self.client.connect, args=(d.mac, d.name, port), daemon=True).start()

        def _set_anc(self, mode: proto.AncMode) -> None:
            if mode in (proto.AncMode.HIGH, proto.AncMode.MID, proto.AncMode.LOW, proto.AncMode.ADAPTIVE):
                self.last_anc = mode
            self.anc = mode
            self._update_ui()
            if self.client.is_connected:
                self.client.send_command(proto.CMD_SET_ANC, proto.build_set_anc_payload(mode))

        def _set_simple_eq(self, pr: proto.SimpleEqPreset) -> None:
            self.advance_eq = False
            self.eq_preset = pr
            self._update_ui()
            if self.client.is_connected:
                self.client.send_command(proto.CMD_SET_ADVANCE_EQ_MODE, proto.build_set_advance_eq_mode_payload(False))
                self.client.send_command(proto.CMD_SET_EQ_MODE, proto.build_set_eq_mode_payload(pr))

        def _set_spatial(self, sm: proto.SpatialAudioMode) -> None:
            self.spatial = sm
            self._update_ui()
            if self.client.is_connected:
                self.client.send_command(proto.CMD_SET_SPATIAL_AUDIO, proto.build_set_spatial_audio_payload(sm))

        def _set_bass(self, en: bool, lvl: int) -> None:
            self.bass_on = en
            self.bass_lvl = lvl
            self._update_ui()
            if self.client.is_connected:
                self.client.send_command(proto.CMD_SET_BASS_BOOST, proto.build_set_bass_boost_payload(en, lvl))

        def _toggle_ldac(self) -> None:
            if not self.client.is_connected:
                return
            self.ldac = not self.ldac
            self._update_ui()
            self.client.send_command(proto.CMD_SET_LHDC_LDAC, proto.build_set_ldac_payload(self.ldac))

        def _select_band(self, idx: int) -> None:
            self.sel_band = idx
            b = self.bands8[idx]
            self.scl_gain.set(b.gain)
            self._update_band_label()
            self._draw_eq_graph()
            self._update_ui()

        def _on_band_slider(self, val: str) -> None:
            self.bands8[self.sel_band].gain = float(val)
            self._update_band_label()
            self._draw_eq_graph()

        def _update_band_label(self) -> None:
            b = self.bands8[self.sel_band]
            f_txt = f"{b.frequency/1000:.1f} kHz" if b.frequency >= 1000 else f"{int(b.frequency)} Hz"
            self.lbl_band_info.configure(text=f"Band {self.sel_band + 1}: {f_txt} · {b.gain:+.1f} dB · Q {b.q:.2f}")

        def _reset_8_eq(self) -> None:
            self.bands8 = proto.create_default_8_bands()
            self._select_band(self.sel_band)
            self._apply_8_eq()

        def _apply_8_eq(self) -> None:
            self.advance_eq = True
            self._update_ui()
            if self.client.is_connected:
                self.client.send_command(proto.CMD_SET_ADVANCE_EQ_MODE, proto.build_set_advance_eq_mode_payload(True))
                self.client.send_command(proto.CMD_SET_ADVANCE_EQ_VALUE, proto.build_set_advance_eq_value_payload(0, self.bands8))

        def _draw_eq_graph(self) -> None:
            c = self.eq_canvas
            c.delete("all")
            w, h = 338, 130
            c.create_line(14, h / 2, w - 14, h / 2, fill="#2A2A32")
            pts = []
            log_min, log_max = math.log10(20.0), math.log10(20000.0)
            for i, b in enumerate(self.bands8):
                nx = (math.log10(max(20.0, min(20000.0, b.frequency))) - log_min) / (log_max - log_min)
                x = 18 + nx * (w - 36)
                y = 18 + ((6.0 - b.gain) / 12.0) * (h - 36)
                pts.append((x, y))
            for i in range(len(pts) - 1):
                c.create_line(pts[i][0], pts[i][1], pts[i + 1][0], pts[i + 1][1], fill=ACCENT_WHITE, width=2, smooth=True)
            for i, (x, y) in enumerate(pts):
                sel = (i == self.sel_band)
                r = 6 if sel else 4
                c.create_oval(x - r, y - r, x + r, y + r, fill=ACCENT_RED if sel else BG_CARD, outline=ACCENT_WHITE, width=1.5)

        def _on_packet(self, pkt: proto.NothingPacket) -> None:
            rc = pkt.request_cmd
            if rc in (proto.CMD_GET_BATTERY, proto.CMD_EVENT_BATTERY):
                bi = proto.parse_battery(pkt.payload)
                if bi.level >= 0:
                    self.battery, self.charging = bi.level, bi.is_charging
            elif rc in (proto.CMD_GET_ANC, proto.CMD_EVENT_ANC_CHANGED):
                m = proto.parse_anc(pkt.payload)
                if m != proto.AncMode.UNKNOWN:
                    self.anc = m
                    if m in (proto.AncMode.HIGH, proto.AncMode.MID, proto.AncMode.LOW, proto.AncMode.ADAPTIVE):
                        self.last_anc = m
            elif rc == proto.CMD_GET_EQ_MODE:
                self.eq_preset = proto.parse_eq_mode(pkt.payload)
            elif rc == proto.CMD_GET_ADVANCE_EQ_MODE:
                self.advance_eq = proto.parse_advance_eq_mode(pkt.payload)
            elif rc == proto.CMD_GET_ADVANCE_EQ_VALUE:
                b8 = proto.parse_advance_eq_value(pkt.payload)
                if b8 and len(b8) == 8:
                    self.bands8 = b8
                    self._select_band(self.sel_band)
            elif rc == proto.CMD_GET_BASS_BOOST:
                res = proto.parse_bass_boost(pkt.payload)
                if res:
                    self.bass_on, self.bass_lvl = res
            elif rc == proto.CMD_GET_SPATIAL_AUDIO:
                self.spatial = proto.parse_spatial_audio(pkt.payload)
            elif rc == proto.CMD_GET_LHDC_LDAC:
                self.ldac = proto.parse_ldac_enabled(pkt.payload)
            elif rc == proto.CMD_GET_FIRMWARE:
                fw = proto.parse_ascii_string(pkt.payload)
                if fw:
                    self.fw = fw
            self._update_ui()

        def _on_conn(self, connected: bool, msg: str) -> None:
            self.connected = connected
            self.status_msg = msg
            if not connected:
                self.battery = -1
                self.charging = False
            self._update_ui()

        def _append_log(self, line: str) -> None:
            self.txt_log.insert("end", line + "\n")
            self.txt_log.see("end")

        def _update_ui(self) -> None:
            self.lbl_dot.configure(fg=ACCENT_RED if self.connected else FG_MUTED)
            self.lbl_bat.configure(
                text=f"{self.battery}%" if (self.connected and self.battery >= 0) else ("..." if self.connected else "--%"),
                fg=ACCENT_WHITE if (self.connected and self.battery >= 0) else FG_MUTED,
            )
            sub = self.status_msg if not self.connected else (f"{'Charging ⚡' if self.charging else 'Connected'}" + (f" · {self.fw}" if self.fw else ""))
            self.lbl_status.configure(text=sub)
            self.btn_conn.configure(
                text="Disconnect" if self.connected else "Connect",
                bg=BG_PILL if self.connected else ACCENT_RED,
                fg=FG_PRIMARY if self.connected else "white",
            )

            is_anc = self.anc in (proto.AncMode.HIGH, proto.AncMode.MID, proto.AncMode.LOW, proto.AncMode.ADAPTIVE)
            self.btn_anc.configure(bg=ACCENT_RED if is_anc else BG_PILL, fg="white" if is_anc else FG_PRIMARY)
            self.btn_trans.configure(bg=ACCENT_BLUE if self.anc == proto.AncMode.TRANSPARENCY else BG_PILL, fg="white" if self.anc == proto.AncMode.TRANSPARENCY else FG_PRIMARY)
            self.btn_off.configure(bg=ACCENT_WHITE if self.anc == proto.AncMode.OFF else BG_PILL, fg="#0B0B0D" if self.anc == proto.AncMode.OFF else FG_PRIMARY)

            for m, b in self.anc_lvl_btns.items():
                act = self.anc == m
                b.configure(bg=ACCENT_WHITE if act else BG_PILL, fg="#0B0B0D" if act else FG_PRIMARY)

            for pr, b in self.quick_eq_btns.items():
                act = (not self.advance_eq) and (self.eq_preset == pr)
                b.configure(bg=ACCENT_WHITE if act else BG_PILL, fg="#0B0B0D" if act else FG_PRIMARY)

            for sm, b in self.sp_btns.items():
                act = self.spatial == sm
                col = ACCENT_RED if sm != proto.SpatialAudioMode.OFF else ACCENT_WHITE
                fg = "white" if sm != proto.SpatialAudioMode.OFF else "#0B0B0D"
                b.configure(bg=col if act else BG_PILL, fg=fg if act else FG_PRIMARY)

            self.lbl_ldac.configure(text="LDAC · Hi-Res Audio" if self.ldac else "AAC · Standard")
            self.btn_ldac.configure(text="LDAC" if self.ldac else "AAC", bg=ACCENT_RED if self.ldac else BG_PILL, fg="white" if self.ldac else FG_PRIMARY)

            for i, b in enumerate(self.band_btns):
                b.configure(bg=ACCENT_RED if i == self.sel_band else BG_PILL, fg="white" if i == self.sel_band else FG_PRIMARY)

            self.btn_bass_off.configure(bg=ACCENT_WHITE if not self.bass_on else BG_PILL, fg="#0B0B0D" if not self.bass_on else FG_PRIMARY)
            for i, b in enumerate(self.bass_btns):
                act = self.bass_on and (self.bass_lvl == i + 1)
                b.configure(bg=ACCENT_RED if act else BG_PILL, fg="white" if act else FG_PRIMARY)

            self.btn_nav_home.configure(bg=ACCENT_WHITE if self.active_tab == "home" else BG_PILL, fg="#0B0B0D" if self.active_tab == "home" else FG_PRIMARY)
            self.btn_nav_eq.configure(bg=ACCENT_WHITE if self.active_tab == "eq" else BG_PILL, fg="#0B0B0D" if self.active_tab == "eq" else FG_PRIMARY)

        def _schedule_poll(self) -> None:
            if self.client.is_connected:
                self.client.send_command(proto.CMD_GET_BATTERY, None)
            self.root.after(30000, self._schedule_poll)

        def _on_close(self) -> None:
            self.client.disconnect()
            self.root.destroy()

    root = tk.Tk()
    NothingLinuxApp(root)
    root.mainloop()
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description="Nothing Headphone (a) — Linux Control App (GUI + CLI + Waybar)")
    ap.add_argument("--mac", help="Bluetooth MAC address (auto-detected via bluetoothctl if omitted)")
    ap.add_argument("--port", type=int, default=proto.DEFAULT_RFCOMM_PORT, help="RFCOMM port (default: 15)")
    ap.add_argument("--status", action="store_true", help="Print current headphone status and exit")
    ap.add_argument("--waybar", action="store_true", help="Output Waybar JSON (battery + ANC dot class)")
    ap.add_argument("--anc", choices=["high", "mid", "low", "adaptive", "transparency", "off"], help="Set Noise Control mode")
    ap.add_argument("--spatial", choices=["concert", "cinema", "theatre", "off"], help="Set Spatial Audio mode")
    ap.add_argument("--eq", choices=["balanced", "voice", "treble", "bass"], help="Set Simple EQ preset")
    ap.add_argument("--bass", choices=["on", "off"], help="Toggle Ultra Bass")
    ap.add_argument("--bass-level", type=int, default=3, help="Ultra Bass level 1..5 (default: 3)")
    ap.add_argument("--ldac", choices=["on", "off"], help="Toggle LDAC / AAC")
    args = ap.parse_args()

    cli_mode = any([args.status, args.waybar, args.anc, args.spatial, args.eq, args.bass, args.ldac])
    if cli_mode:
        return run_cli(args)
    return run_gui(args.mac, args.port)


if __name__ == "__main__":
    sys.exit(main())

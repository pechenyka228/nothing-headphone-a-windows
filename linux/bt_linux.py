"""
Native Linux Bluetooth RFCOMM client for Nothing Headphone (a).
Uses Python 3 stdlib socket.AF_BLUETOOTH + BlueZ bluetoothctl for discovery.
"""

import re
import socket
import subprocess
import threading
import time
from dataclasses import dataclass
from typing import Callable, List, Optional

import nothing_protocol as proto

NOTHING_MAC_PREFIXES = ("2C:BE:EE", "2C:BE:EB", "3C:B0:ED", "04:5A:3D")


@dataclass
class LinuxBtDevice:
    mac: str
    name: str
    connected: bool = False

    @property
    def looks_like_nothing(self) -> bool:
        low = self.name.lower()
        if any(k in low for k in ("nothing", "headphone", "cmf", "ear (")):
            return True
        return self.mac.upper().startswith(NOTHING_MAC_PREFIXES)

    def __str__(self) -> str:
        dot = "●" if self.connected else "○"
        return f"{dot} {self.name or self.mac} [{self.mac}]"


def discover_paired_devices() -> List[LinuxBtDevice]:
    """Query BlueZ paired devices via bluetoothctl (no extra pip packages needed)."""
    devices: List[LinuxBtDevice] = []
    try:
        out = subprocess.check_output(
            ["bluetoothctl", "devices", "Paired"],
            stderr=subprocess.DEVNULL,
            text=True,
            timeout=4,
        )
    except Exception:
        try:
            out = subprocess.check_output(
                ["bluetoothctl", "paired-devices"],
                stderr=subprocess.DEVNULL,
                text=True,
                timeout=4,
            )
        except Exception:
            return devices

    connected_macs = set()
    try:
        conn_out = subprocess.check_output(
            ["bluetoothctl", "devices", "Connected"],
            stderr=subprocess.DEVNULL,
            text=True,
            timeout=4,
        )
        for line in conn_out.splitlines():
            m = re.match(r"Device\s+([0-9A-Fa-f:]{17})", line.strip())
            if m:
                connected_macs.add(m.group(1).upper())
    except Exception:
        pass

    for line in out.splitlines():
        m = re.match(r"Device\s+([0-9A-Fa-f:]{17})\s*(.*)", line.strip())
        if m:
            mac = m.group(1).upper()
            name = m.group(2).strip() or mac
            devices.append(LinuxBtDevice(mac=mac, name=name, connected=(mac in connected_macs)))

    devices.sort(key=lambda d: (not d.looks_like_nothing, not d.connected, d.name.lower()))
    return devices


def find_nothing_device(explicit_mac: Optional[str] = None) -> Optional[LinuxBtDevice]:
    if explicit_mac:
        return LinuxBtDevice(mac=explicit_mac.upper(), name="Nothing Headphone (a)", connected=True)
    devs = discover_paired_devices()
    for d in devs:
        if d.looks_like_nothing:
            return d
    return devs[0] if devs else None


class LinuxRfcommClient:
    def __init__(self):
        self._sock: Optional[socket.socket] = None
        self._tx_lock = threading.Lock()
        self._rx_thread: Optional[threading.Thread] = None
        self._running = False
        self._fsn = 1
        self._control = proto.CONTROL_HEADPHONE_A
        self._use_endpoint = True
        self._rx_count = 0

        self.connected_mac: str = ""
        self.connected_name: str = ""

        self.on_packet: Optional[Callable[[proto.NothingPacket], None]] = None
        self.on_log: Optional[Callable[[str], None]] = None
        self.on_connection_changed: Optional[Callable[[bool, str], None]] = None

    @property
    def is_connected(self) -> bool:
        return self._running and self._sock is not None

    def _log(self, msg: str) -> None:
        if self.on_log:
            self.on_log(time.strftime("%H:%M:%S ") + msg)

    def _emit_conn(self, connected: bool, msg: str) -> None:
        if self.on_connection_changed:
            self.on_connection_changed(connected, msg)

    def connect(self, mac: str, name: str = "Nothing Headphone (a)", port: int = proto.DEFAULT_RFCOMM_PORT) -> bool:
        self.disconnect()
        self._log(f"Connecting to {name} ({mac}) on RFCOMM port {port}...")

        if not hasattr(socket, "AF_BLUETOOTH"):
            err = "Python was built without AF_BLUETOOTH support"
            self._log(err)
            self._emit_conn(False, err)
            return False

        ports_to_try = [port] + [p for p in (15, 14, 16, 12, 1) if p != port]
        sock = None
        last_err = ""
        for p in ports_to_try:
            s = socket.socket(socket.AF_BLUETOOTH, socket.SOCK_STREAM, socket.BTPROTO_RFCOMM)
            s.settimeout(5.0)
            try:
                s.connect((mac, p))
                s.settimeout(1.0)
                sock = s
                self._log(f"Connected on RFCOMM port {p}")
                break
            except OSError as exc:
                last_err = str(exc)
                self._log(f"  port {p}: {last_err}")
                try:
                    s.close()
                except OSError:
                    pass

        if sock is None:
            err = f"RFCOMM failed ({last_err}). Close Nothing X on phone or reconnect Bluetooth."
            self._emit_conn(False, err)
            return False

        self._sock = sock
        self.connected_mac = mac
        self.connected_name = name
        self._running = True
        self._rx_count = 0
        self._control = proto.CONTROL_HEADPHONE_A
        self._use_endpoint = True

        self._rx_thread = threading.Thread(target=self._rx_loop, daemon=True)
        self._rx_thread.start()
        self._emit_conn(True, f"Connected: {name}")

        threading.Thread(target=self._activate_and_query, daemon=True).start()
        return True

    def _activate_and_query(self) -> None:
        self.send_command(proto.CMD_GET_PROTOCOL_VERSION, None)
        time.sleep(0.5)
        if self._running and self._rx_count == 0:
            self._use_endpoint = False
            self.send_command(proto.CMD_GET_PROTOCOL_VERSION, None)
            time.sleep(0.5)
        if self._running and self._rx_count == 0:
            self._control = proto.CONTROL_ALT
            self.send_command(proto.CMD_GET_PROTOCOL_VERSION, None)
            time.sleep(0.4)
        if self._running:
            self.query_all_states()

    def query_all_states(self) -> None:
        if not self.is_connected:
            return
        queries = [
            (proto.CMD_GET_BATTERY, None),
            (proto.CMD_GET_ANC, proto.build_get_anc_payload()),
            (proto.CMD_GET_EQ_MODE, None),
            (proto.CMD_GET_SIMPLE_CUSTOM_EQ, None),
            (proto.CMD_GET_ADVANCE_EQ_MODE, None),
            (proto.CMD_GET_ADVANCE_EQ_VALUE, proto.build_get_advance_eq_value_payload(0xFF)),
            (proto.CMD_GET_BASS_BOOST, None),
            (proto.CMD_GET_SPATIAL_AUDIO, None),
            (proto.CMD_GET_LHDC_LDAC, None),
            (proto.CMD_GET_FIRMWARE, None),
        ]
        for cmd, payload in queries:
            if not self.is_connected:
                break
            self.send_command(cmd, payload)
            time.sleep(0.08)

    def send_command(self, command: int, payload: Optional[bytes] = None) -> bool:
        with self._tx_lock:
            if not self._running or self._sock is None:
                return False
            fsn = self._fsn
            self._fsn = (self._fsn % 255) + 1
            actual = payload
            if self._use_endpoint and not actual:
                actual = bytes([proto.ENDPOINT_HEADPHONE_A])
            pkt = proto.build_packet(self._control, command, fsn, actual)
            self._log(f"TX 0x{command:04X} ({len(pkt)}B): {pkt.hex(' ').upper()}")
            try:
                self._sock.sendall(pkt)
                return True
            except OSError as exc:
                self._handle_disconnect(f"Send error: {exc}")
                return False

    def _rx_loop(self) -> None:
        rx_buf = bytearray()
        while self._running and self._sock is not None:
            try:
                chunk = self._sock.recv(1024)
                if not chunk:
                    self._handle_disconnect("Headphones disconnected")
                    break
                rx_buf.extend(chunk)
                for pkt in proto.parse_stream(rx_buf):
                    self._rx_count += 1
                    self._log(
                        f"RX 0x{pkt.command:04X} ctrl=0x{pkt.control:04X} ({pkt.length}B): "
                        f"{pkt.payload.hex(' ').upper()}"
                    )
                    if self.on_packet:
                        self.on_packet(pkt)
            except socket.timeout:
                continue
            except OSError as exc:
                if self._running:
                    self._handle_disconnect(f"Connection lost: {exc}")
                break

    def _handle_disconnect(self, reason: str) -> None:
        was_running = self._running
        self._running = False
        s = self._sock
        self._sock = None
        if s is not None:
            try:
                s.close()
            except OSError:
                pass
        if was_running:
            self._log(reason)
            self._emit_conn(False, reason)

    def disconnect(self) -> None:
        self._handle_disconnect("Disconnected")

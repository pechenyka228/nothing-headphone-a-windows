"""
Nothing Headphone (a) (B186 / B198) Binary Bluetooth RFCOMM Protocol.
Exact Python port of Protocol/NothingProtocol.cs.
Zero external dependencies (Python 3.8+ stdlib only).
"""

import struct
from dataclasses import dataclass
from enum import IntEnum
from typing import List, Optional, Tuple

SPP_SERVICE_UUID = "aeac4a03-dff5-498f-843a-34487cf133eb"
DEFAULT_RFCOMM_PORT = 15  # NT LINK service channel

CONTROL_HEADPHONE_A = 0x0160  # UnknownProtocol control frame (55 60 01)
CONTROL_ALT = 0x0660
ENDPOINT_HEADPHONE_A = 0x06   # deviceType = 6 endpoint byte for empty queries

# Query commands
CMD_GET_PROTOCOL_VERSION = 0xC001
CMD_GET_BATTERY = 0xC007
CMD_GET_DEVICE_MODEL = 0xC01C
CMD_GET_ANC = 0xC01E
CMD_GET_EQ_MODE = 0xC01F
CMD_GET_LHDC_LDAC = 0xC029
CMD_GET_FIRMWARE = 0xC042
CMD_GET_SIMPLE_CUSTOM_EQ = 0xC044
CMD_GET_ADVANCE_EQ_MODE = 0xC04C
CMD_GET_ADVANCE_EQ_VALUE = 0xC04D
CMD_GET_BASS_BOOST = 0xC04E
CMD_GET_SPATIAL_AUDIO = 0xC04F

# Set commands
CMD_SET_ANC = 0xF00F
CMD_SET_EQ_MODE = 0xF010
CMD_SET_LHDC_LDAC = 0xF01C
CMD_SET_SIMPLE_CUSTOM_EQ = 0xF041
CMD_SET_ADVANCE_EQ_MODE = 0xF04F
CMD_SET_ADVANCE_EQ_VALUE = 0xF050
CMD_SET_BASS_BOOST = 0xF051
CMD_SET_SPATIAL_AUDIO = 0xF052

# Notifications
CMD_EVENT_BATTERY = 0xE001
CMD_EVENT_DEVICE_STATUS = 0xE002
CMD_EVENT_ANC_CHANGED = 0xE003

# Headphone (a) B186/B198 Simple 3-band EQ parameters
SIMPLE_FREQ_LOW = 140.0
SIMPLE_Q_LOW = 0.8
SIMPLE_FREQ_MID = 980.0
SIMPLE_Q_MID = 0.7
SIMPLE_FREQ_HIGH = 3500.0
SIMPLE_Q_HIGH = 1.0


class AncMode(IntEnum):
    UNKNOWN = 0
    HIGH = 1
    MID = 2
    LOW = 3
    ADAPTIVE = 4
    OFF = 5
    TRANSPARENCY = 7


class SimpleEqPreset(IntEnum):
    BALANCED = 0
    VOICE = 1
    MORE_TREBLE = 2
    MORE_BASS = 3
    DIRAC = 4
    CUSTOM = 5


class SpatialAudioMode(IntEnum):
    OFF = 0
    FIXED = 1
    CONCERT = 2
    CINEMA = 3


@dataclass
class EqBand:
    filter_type: int  # 0=LowShelf, 1=Peaking, 2=HighShelf
    gain: float       # -6.0 .. +6.0 dB
    frequency: float  # Hz
    q: float          # Quality factor
    min_freq: float
    max_freq: float


@dataclass
class BatteryInfo:
    level: int = -1
    is_charging: bool = False
    device_key: int = 0


@dataclass
class NothingPacket:
    sof: int
    control: int
    command: int
    length: int
    fsn: int
    payload: bytes
    crc: int
    crc_valid: bool

    @property
    def request_cmd(self) -> int:
        """Device responses clear bit 15 (e.g. 0xC007 -> 0x4007)."""
        return self.command | 0x8000


def create_default_8_bands() -> List[EqBand]:
    return [
        EqBand(1, 0.0, 55.0,    1.0, 20.0,    99.0),
        EqBand(1, 0.0, 110.0,   1.0, 100.0,   199.0),
        EqBand(1, 0.0, 220.0,   1.0, 200.0,   399.0),
        EqBand(1, 0.0, 440.0,   1.0, 400.0,   999.0),
        EqBand(1, 0.0, 1320.0,  1.0, 1000.0,  2999.0),
        EqBand(1, 0.0, 3300.0,  1.0, 3000.0,  5999.0),
        EqBand(1, 0.0, 6600.0,  1.0, 6000.0,  11999.0),
        EqBand(1, 0.0, 13200.0, 1.0, 12000.0, 20000.0),
    ]


def compute_crc16(data: bytes) -> int:
    crc = 0xFFFF
    for b in data:
        crc ^= b & 0xFF
        for _ in range(8):
            if crc & 1:
                crc = (crc >> 1) ^ 0xA001
            else:
                crc >>= 1
    return crc & 0xFFFF


def build_packet(control: int, command: int, fsn: int, payload: Optional[bytes] = None) -> bytes:
    pay = payload if payload is not None else b""
    header = struct.pack("<BHHHB", 0x55, control & 0xFFFF, command & 0xFFFF, len(pay), fsn & 0xFF)
    body = header + pay
    crc = compute_crc16(body)
    return body + struct.pack("<H", crc)


def parse_stream(rx_buffer: bytearray) -> List[NothingPacket]:
    results: List[NothingPacket] = []
    while len(rx_buffer) >= 8:
        sof_idx = rx_buffer.find(0x55)
        if sof_idx < 0:
            rx_buffer.clear()
            break
        if sof_idx > 0:
            del rx_buffer[:sof_idx]
        if len(rx_buffer) < 8:
            break

        _, control, command, length, fsn = struct.unpack_from("<BHHHB", rx_buffer, 0)
        if length > 512:
            del rx_buffer[0]
            continue

        has_crc = (control & 0x0040) != 0
        total_len = 8 + length + (2 if has_crc else 0)
        if len(rx_buffer) < total_len:
            break

        raw = bytes(rx_buffer[:total_len])
        rx_crc = 0
        crc_ok = True
        if has_crc:
            rx_crc = struct.unpack_from("<H", raw, 8 + length)[0]
            crc_ok = (rx_crc == compute_crc16(raw[: 8 + length]))

        if not crc_ok:
            del rx_buffer[0]
            continue

        pkt = NothingPacket(
            sof=raw[0],
            control=control,
            command=command,
            length=length,
            fsn=fsn,
            payload=raw[8 : 8 + length],
            crc=rx_crc,
            crc_valid=crc_ok,
        )
        del rx_buffer[:total_len]
        results.append(pkt)
    return results


# ---- Payload Builders ----

def build_get_anc_payload() -> bytes:
    return bytes([0x03])


def build_set_anc_payload(mode: AncMode) -> bytes:
    return bytes([0x01, int(mode) & 0xFF, 0x00])


def build_set_eq_mode_payload(preset: SimpleEqPreset) -> bytes:
    return struct.pack("<H", int(preset))


def build_set_ldac_payload(enable_ldac: bool) -> bytes:
    return struct.pack("<H", 2 if enable_ldac else 0)


def build_set_bass_boost_payload(enable: bool, level: int) -> bytes:
    lvl = max(1, min(5, int(level)))
    return bytes([1 if enable else 0, lvl * 2])


def build_set_spatial_audio_payload(mode: SpatialAudioMode) -> bytes:
    return bytes([int(mode) & 0xFF, 0x00])


def build_set_simple_custom_eq_payload(bass_db: float, mid_db: float, treble_db: float) -> bytes:
    max_pos = max(0.0, bass_db, mid_db, treble_db)
    total_gain = -max_pos
    bands = [
        (1, mid_db,    SIMPLE_FREQ_MID,  SIMPLE_Q_MID),
        (2, treble_db, SIMPLE_FREQ_HIGH, SIMPLE_Q_HIGH),
        (0, bass_db,   SIMPLE_FREQ_LOW,  SIMPLE_Q_LOW),
    ]
    out = bytearray(struct.pack("<Bf", len(bands), float(total_gain)))
    for ftype, gain, freq, q in bands:
        out.extend(struct.pack("<Bfff", ftype, float(gain), float(freq), float(q)))
    return bytes(out)


def build_set_advance_eq_mode_payload(enable: bool) -> bytes:
    return struct.pack("<H", 1 if enable else 0)


def build_get_advance_eq_value_payload(profile_index: int = 0xFF) -> bytes:
    return struct.pack("<H", profile_index & 0xFF)


def build_set_advance_eq_value_payload(profile_index: int, bands: List[EqBand]) -> bytes:
    max_pos = max([0.0] + [b.gain for b in bands])
    total_gain = -max_pos
    out = bytearray(struct.pack("<BBf", profile_index & 0xFF, len(bands), float(total_gain)))
    for b in bands:
        out.extend(struct.pack("<Bfff", b.filter_type & 0xFF, float(b.gain), float(b.frequency), float(b.q)))
    return bytes(out)


# ---- Payload Parsers ----

def parse_battery(payload: bytes) -> BatteryInfo:
    info = BatteryInfo()
    if not payload or len(payload) < 2:
        return info
    if len(payload) == 2:
        lvl = payload[1] & 0x7F
        if lvl <= 100:
            info.device_key = payload[0]
            info.level = lvl
            info.is_charging = (payload[1] & 0x80) != 0
        return info

    count = payload[0]
    best_prio = -1
    prio_map = {6: 10, 5: 8, 2: 6, 3: 5}
    for i in range(count):
        idx = 1 + i * 2
        if idx + 1 >= len(payload):
            break
        key = payload[idx]
        raw = payload[idx + 1]
        lvl = raw & 0x7F
        if lvl > 100:
            continue
        prio = prio_map.get(key, 1)
        if prio > best_prio:
            best_prio = prio
            info.device_key = key
            info.level = lvl
            info.is_charging = (raw & 0x80) != 0
    return info


def parse_anc(payload: bytes) -> AncMode:
    if not payload or len(payload) < 2:
        return AncMode.UNKNOWN
    if len(payload) >= 3:
        for i in range(0, len(payload) - 2, 3):
            if payload[i] == 1:
                try:
                    return AncMode(payload[i + 1])
                except ValueError:
                    pass
    try:
        return AncMode(payload[0])
    except ValueError:
        return AncMode.UNKNOWN


def parse_eq_mode(payload: bytes) -> SimpleEqPreset:
    if not payload:
        return SimpleEqPreset.BALANCED
    try:
        return SimpleEqPreset(payload[0])
    except ValueError:
        return SimpleEqPreset.BALANCED


def parse_ldac_enabled(payload: bytes) -> bool:
    return bool(payload and payload[0] == 2)


def parse_advance_eq_mode(payload: bytes) -> bool:
    return bool(payload and payload[0] == 1)


def parse_bass_boost(payload: bytes) -> Optional[Tuple[bool, int]]:
    if not payload or len(payload) < 2:
        return None
    enabled = payload[0] != 0
    raw = payload[1]
    if 1 <= raw <= 5:
        lvl = raw
    elif 2 <= raw <= 10:
        lvl = raw // 2
    else:
        lvl = max(1, min(5, raw))
    return enabled, lvl


def parse_spatial_audio(payload: bytes) -> SpatialAudioMode:
    if not payload:
        return SpatialAudioMode.OFF
    m = payload[0]
    if m == 2:
        return SpatialAudioMode.CONCERT
    if m == 3:
        return SpatialAudioMode.CINEMA
    if m == 1:
        return SpatialAudioMode.FIXED
    return SpatialAudioMode.OFF


def parse_simple_custom_eq(payload: bytes) -> Optional[Tuple[float, float, float]]:
    if not payload or len(payload) < 5:
        return None
    count = payload[0]
    off = 5
    bass = mid = treble = 0.0
    parsed = False
    for _ in range(count):
        if off + 13 > len(payload):
            break
        ftype, gain, _, _ = struct.unpack_from("<Bfff", payload, off)
        gain = max(-6.0, min(6.0, gain))
        if ftype == 0:
            bass = gain
        elif ftype == 1:
            mid = gain
        elif ftype == 2:
            treble = gain
        parsed = True
        off += 13
    return (bass, mid, treble) if parsed else None


def parse_advance_eq_value(payload: bytes) -> Optional[List[EqBand]]:
    if not payload or len(payload) < 6:
        return None
    count = payload[1]
    if count <= 0 or count > 16:
        return None
    defaults = create_default_8_bands()
    bands: List[EqBand] = []
    off = 6
    for i in range(count):
        if off + 13 > len(payload):
            break
        ftype, gain, freq, q = struct.unpack_from("<Bfff", payload, off)
        min_f = defaults[i].min_freq if i < len(defaults) else 20.0
        max_f = defaults[i].max_freq if i < len(defaults) else 20000.0
        bands.append(
            EqBand(
                filter_type=ftype,
                gain=max(-6.0, min(6.0, gain)),
                frequency=max(20.0, min(20000.0, freq)),
                q=max(0.2, min(10.0, q)),
                min_freq=min_f,
                max_freq=max_f,
            )
        )
        off += 13
    return bands if bands else None


def parse_ascii_string(payload: bytes) -> str:
    if not payload:
        return ""
    return "".join(chr(b) for b in payload if 32 <= b <= 126).strip()

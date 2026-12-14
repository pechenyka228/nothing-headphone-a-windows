using System;
using System.Collections.Generic;
using System.Text;

namespace NothingHeadphoneA.Protocol
{
    public enum AncMode : byte
    {
        Unknown = 0,
        High = 1,
        Mid = 2,
        Low = 3,
        Adaptive = 4,
        Off = 5,
        Transparency = 7
    }

    public enum SimpleEqPreset : byte
    {
        Balanced = 0,
        Voice = 1,
        MoreTreble = 2,
        MoreBass = 3,
        Dirac = 4,
        Custom = 5
    }

    // Verified from libapp.so (0x1C36154..0x1C36204) for B186/B198 (Nothing Headphone (a))
    public enum SpatialAudioMode : byte
    {
        Off = 0,
        Fixed = 1,
        Concert = 2,
        Cinema = 3
    }

    public class EqBand
    {
        public byte FilterType; // 0 = LowShelf, 1 = Peaking, 2 = HighShelf
        public float Gain;      // -6.0 .. +6.0 dB
        public float Frequency; // Hz
        public float Q;         // Quality factor (e.g. 0.4 .. 5.0)
        public float MinFreq;
        public float MaxFreq;

        public EqBand(byte filterType, float gain, float frequency, float q, float minFreq, float maxFreq)
        {
            FilterType = filterType;
            Gain = gain;
            Frequency = frequency;
            Q = q;
            MinFreq = minFreq;
            MaxFreq = maxFreq;
        }

        public EqBand Clone()
        {
            return new EqBand(FilterType, Gain, Frequency, Q, MinFreq, MaxFreq);
        }
    }

    public class BatteryInfo
    {
        public int Level; // 0..100, -1 if unknown
        public bool IsCharging;
        public byte DeviceKey;
        public DateTime UpdatedAt;

        public BatteryInfo()
        {
            Level = -1;
            IsCharging = false;
            DeviceKey = 0;
            UpdatedAt = DateTime.MinValue;
        }
    }

    public class NothingPacket
    {
        public byte Sof;
        public ushort Control;
        public ushort Command;
        public ushort Length;
        public byte Fsn;
        public byte[] Payload;
        public ushort Crc;
        public bool CrcValid;
    }

    public static class NothingProtocol
    {
        // Verified from Nothing X v3.10.6 APK (com.nothing.smartcenter)
        public static readonly Guid SppServiceUuid = new Guid("aeac4a03-dff5-498f-843a-34487cf133eb");

        // ElekidProtocol / Headphone (a) B186/B198 uses deviceType = 6 -> control = 0x0660
        // Legacy Ear models use deviceType = 1 -> control = 0x0160
        public const ushort ControlHeadphoneA = 0x0660;
        public const ushort ControlLegacy = 0x0160;

        // Query commands (ProtocolConstant$Query & TWSDeviceExtKt)
        public const ushort CMD_GET_PROTOCOL_VERSION = 0xC001;
        public const ushort CMD_GET_BATTERY = 0xC007;
        public const ushort CMD_GET_DEVICE_MODEL = 0xC01C;
        public const ushort CMD_GET_ANC = 0xC01E;
        public const ushort CMD_GET_EQ_MODE = 0xC01F;
        public const ushort CMD_GET_LHDC_LDAC = 0xC029;
        public const ushort CMD_GET_FIRMWARE = 0xC042;
        public const ushort CMD_GET_SIMPLE_CUSTOM_EQ = 0xC044;
        public const ushort CMD_GET_ADVANCE_EQ_MODE = 0xC04C;
        public const ushort CMD_GET_ADVANCE_EQ_VALUE = 0xC04D;
        public const ushort CMD_GET_BASS_BOOST = 0xC04E;
        public const ushort CMD_GET_SPATIAL_AUDIO = 0xC04F;

        // Set commands (ProtocolConstant$Set & TWSDeviceExtKt)
        public const ushort CMD_SET_ANC = 0xF00F;
        public const ushort CMD_SET_EQ_MODE = 0xF010;
        public const ushort CMD_SET_LHDC_LDAC = 0xF01C;
        public const ushort CMD_SET_SIMPLE_CUSTOM_EQ = 0xF041;
        public const ushort CMD_SET_ADVANCE_EQ_MODE = 0xF04F;
        public const ushort CMD_SET_ADVANCE_EQ_VALUE = 0xF050;
        public const ushort CMD_SET_BASS_BOOST = 0xF051;
        public const ushort CMD_SET_SPATIAL_AUDIO = 0xF052;

        // Unsolicited notifications (ProtocolConstant$Notification)
        public const ushort CMD_EVENT_BATTERY = 0xE001;
        public const ushort CMD_EVENT_DEVICE_STATUS = 0xE002;
        public const ushort CMD_EVENT_ANC_CHANGED = 0xE003;

        // Headphone (a) B186/B198 Simple 3-Band EQ parameters from ear_white_list.json
        public const float SimpleFreqLow = 140f;
        public const float SimpleQLow = 0.8f;
        public const float SimpleFreqMid = 980f;
        public const float SimpleQMid = 0.7f;
        public const float SimpleFreqHigh = 3500f;
        public const float SimpleQHigh = 1.0f;

        // Official 8-Band Advanced EQ default bands from EQEntity.<clinit>
        public static EqBand[] CreateDefault8Bands()
        {
            return new EqBand[]
            {
                new EqBand(1, 0f, 55f,    1.0f, 20f,    99f),
                new EqBand(1, 0f, 110f,   1.0f, 100f,   199f),
                new EqBand(1, 0f, 220f,   1.0f, 200f,   399f),
                new EqBand(1, 0f, 440f,   1.0f, 400f,   999f),
                new EqBand(1, 0f, 1320f,  1.0f, 1000f,  2999f),
                new EqBand(1, 0f, 3300f,  1.0f, 3000f,  5999f),
                new EqBand(1, 0f, 6600f,  1.0f, 6000f,  11999f),
                new EqBand(1, 0f, 13200f, 1.0f, 12000f, 20000f)
            };
        }

        public static ushort ComputeCrc16(byte[] data, int offset, int length)
        {
            int crc = 0xFFFF;
            for (int i = 0; i < length; i++)
            {
                crc ^= (data[offset + i] & 0xFF);
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((crc & 1) != 0)
                        crc = (crc >> 1) ^ 0xA001;
                    else
                        crc >>= 1;
                }
            }
            return (ushort)(crc & 0xFFFF);
        }

        public static byte[] BuildPacket(ushort control, ushort command, byte fsn, byte[] payload)
        {
            int payLen = payload != null ? payload.Length : 0;
            byte[] buf = new byte[8 + payLen + 2];
            buf[0] = 0x55;
            buf[1] = (byte)(control & 0xFF);
            buf[2] = (byte)((control >> 8) & 0xFF);
            buf[3] = (byte)(command & 0xFF);
            buf[4] = (byte)((command >> 8) & 0xFF);
            buf[5] = (byte)(payLen & 0xFF);
            buf[6] = (byte)((payLen >> 8) & 0xFF);
            buf[7] = fsn;
            if (payLen > 0)
                Buffer.BlockCopy(payload, 0, buf, 8, payLen);
            ushort crc = ComputeCrc16(buf, 0, 8 + payLen);
            buf[8 + payLen] = (byte)(crc & 0xFF);
            buf[9 + payLen] = (byte)((crc >> 8) & 0xFF);
            return buf;
        }

        public static List<NothingPacket> ParseStream(List<byte> rxBuffer)
        {
            List<NothingPacket> results = new List<NothingPacket>();
            while (rxBuffer.Count >= 8)
            {
                int sofIdx = rxBuffer.IndexOf(0x55);
                if (sofIdx < 0)
                {
                    rxBuffer.Clear();
                    break;
                }
                if (sofIdx > 0)
                {
                    rxBuffer.RemoveRange(0, sofIdx);
                }
                if (rxBuffer.Count < 8) break;

                ushort control = (ushort)(rxBuffer[1] | (rxBuffer[2] << 8));
                ushort command = (ushort)(rxBuffer[3] | (rxBuffer[4] << 8));
                ushort length = (ushort)(rxBuffer[5] | (rxBuffer[6] << 8));

                // Sanity check length to prevent desync stalls on stray 0x55 bytes
                if (length > 512)
                {
                    rxBuffer.RemoveAt(0);
                    continue;
                }

                bool hasCrc = (control & 0x0040) != 0;
                int totalLen = 8 + length + (hasCrc ? 2 : 0);
                if (rxBuffer.Count < totalLen) break;

                byte[] raw = rxBuffer.GetRange(0, totalLen).ToArray();
                bool crcOk = true;
                ushort rxCrc = 0;
                if (hasCrc)
                {
                    rxCrc = (ushort)(raw[8 + length] | (raw[9 + length] << 8));
                    ushort calc = ComputeCrc16(raw, 0, 8 + length);
                    crcOk = (rxCrc == calc);
                }

                if (!crcOk)
                {
                    // Could be a false 0x55 sync byte inside garbage; advance by 1
                    rxBuffer.RemoveAt(0);
                    continue;
                }

                NothingPacket pkt = new NothingPacket();
                pkt.Sof = raw[0];
                pkt.Control = control;
                pkt.Command = command;
                pkt.Length = length;
                pkt.Fsn = raw[7];
                pkt.Payload = new byte[length];
                if (length > 0) Buffer.BlockCopy(raw, 8, pkt.Payload, 0, length);
                pkt.Crc = rxCrc;
                pkt.CrcValid = crcOk;

                rxBuffer.RemoveRange(0, totalLen);
                results.Add(pkt);
            }
            return results;
        }

        // ---- Payload Builders ----

        public static byte[] BuildGetAncPayload()
        {
            return new byte[] { 0x03 };
        }

        public static byte[] BuildSetAncPayload(AncMode mode)
        {
            return new byte[] { 0x01, (byte)mode, 0x00 };
        }

        public static byte[] BuildSetEqModePayload(SimpleEqPreset preset)
        {
            // EQModeEntity.obtainDataPacket uses toByteArray(val, 2) -> 2-byte LE
            return new byte[] { (byte)preset, 0x00 };
        }

        public static byte[] BuildSetLdacPayload(bool enableLdac)
        {
            // EarDetailViewModel.setLDACStatus: true -> 2 (LDAC), false -> 0 (AAC), 2-byte LE
            byte val = enableLdac ? (byte)2 : (byte)0;
            return new byte[] { val, 0x00 };
        }

        public static byte[] BuildSetBassBoostPayload(bool enable, int level)
        {
            if (level < 1) level = 1;
            if (level > 5) level = 5;
            return new byte[] { enable ? (byte)1 : (byte)0, (byte)(level * 2) };
        }

        public static byte[] BuildSetSpatialAudioPayload(SpatialAudioMode mode)
        {
            // Verified from Nothing X v3.10.6 (libapp.so 0x1C36154): [mode, headTrack=0]
            // Off = [0, 0], Concert = [2, 0], Cinema/Theatre = [3, 0]
            return new byte[] { (byte)mode, 0x00 };
        }

        public static SpatialAudioMode ParseSpatialAudio(byte[] payload)
        {
            if (payload == null || payload.Length < 1) return SpatialAudioMode.Off;
            byte m = payload[0];
            if (m == 2) return SpatialAudioMode.Concert;
            if (m == 3) return SpatialAudioMode.Cinema;
            if (m == 1) return SpatialAudioMode.Fixed;
            return SpatialAudioMode.Off;
        }

        public static byte[] BuildSetBassBoostRawPayload(bool enable, byte levelByte)
        {
            return new byte[] { enable ? (byte)1 : (byte)0, levelByte };
        }

        public static byte[] BuildSetSimpleCustomEqPayload(float bassDb, float midDb, float trebleDb)
        {
            // SimpleEQEntity.obtainDataPacket: [count(1)] [totalGain(4 LE)] [3 * (type(1) gain(4) freq(4) q(4))] = 44 bytes
            float maxPos = 0f;
            if (bassDb > maxPos) maxPos = bassDb;
            if (midDb > maxPos) maxPos = midDb;
            if (trebleDb > maxPos) maxPos = trebleDb;
            float totalGain = -maxPos;

            EqBand[] bands = new EqBand[]
            {
                new EqBand(1, midDb,    SimpleFreqMid,  SimpleQMid,  200f, 3000f),
                new EqBand(2, trebleDb, SimpleFreqHigh, SimpleQHigh, 2000f, 16000f),
                new EqBand(0, bassDb,   SimpleFreqLow,  SimpleQLow,  40f, 400f)
            };

            byte[] buf = new byte[5 + bands.Length * 13];
            buf[0] = (byte)bands.Length;
            WriteFloatLE(buf, 1, totalGain);
            int off = 5;
            for (int i = 0; i < bands.Length; i++)
            {
                buf[off] = bands[i].FilterType;
                WriteFloatLE(buf, off + 1, bands[i].Gain);
                WriteFloatLE(buf, off + 5, bands[i].Frequency);
                WriteFloatLE(buf, off + 9, bands[i].Q);
                off += 13;
            }
            return buf;
        }

        public static byte[] BuildSetAdvanceEqModePayload(bool enable)
        {
            // AdvanceCustomEQEntity$Mode: OFF=0, ON=1, 2-byte LE
            return new byte[] { enable ? (byte)1 : (byte)0, 0x00 };
        }

        public static byte[] BuildGetAdvanceEqValuePayload(byte profileIndex)
        {
            // TWSDeviceExtKt.advanceCustomEQValue get payload: 2-byte LE (0x00FF default or profile index)
            return new byte[] { profileIndex, 0x00 };
        }

        public static byte[] BuildSetAdvanceEqValuePayload(byte profileIndex, EqBand[] bands)
        {
            // EQEntity.obtainDataPacket: [profileIndex(1)] [count(1)] [totalGain(4 LE)] [count * 13 bytes]
            float maxPos = 0f;
            for (int i = 0; i < bands.Length; i++)
            {
                if (bands[i].Gain > maxPos) maxPos = bands[i].Gain;
            }
            float totalGain = -maxPos;

            byte[] buf = new byte[6 + bands.Length * 13];
            buf[0] = profileIndex;
            buf[1] = (byte)bands.Length;
            WriteFloatLE(buf, 2, totalGain);
            int off = 6;
            for (int i = 0; i < bands.Length; i++)
            {
                buf[off] = bands[i].FilterType;
                WriteFloatLE(buf, off + 1, bands[i].Gain);
                WriteFloatLE(buf, off + 5, bands[i].Frequency);
                WriteFloatLE(buf, off + 9, bands[i].Q);
                off += 13;
            }
            return buf;
        }

        // ---- Payload Parsers ----

        public static BatteryInfo ParseBattery(byte[] payload)
        {
            BatteryInfo info = new BatteryInfo();
            if (payload == null || payload.Length < 2) return info;

            if (payload.Length == 2)
            {
                int lvl = payload[1] & 0x7F;
                if (lvl <= 100)
                {
                    info.DeviceKey = payload[0];
                    info.Level = lvl;
                    info.IsCharging = (payload[1] & 0x80) != 0;
                    info.UpdatedAt = DateTime.Now;
                }
                return info;
            }

            int count = payload[0];
            int bestPriority = -1;
            for (int i = 0; i < count; i++)
            {
                int idx = 1 + i * 2;
                if (idx + 1 >= payload.Length) break;
                byte key = payload[idx];
                byte raw = payload[idx + 1];
                int level = raw & 0x7F;
                bool charging = (raw & 0x80) != 0;
                if (level > 100) continue; // 0x7F = disconnected/unknown

                // Priority: 6 (Stereo/Headphone) > 5 (TWS) > 2 (Left) > 3 (Right) > others
                int prio = 1;
                if (key == 6) prio = 10;
                else if (key == 5) prio = 8;
                else if (key == 2) prio = 6;
                else if (key == 3) prio = 5;

                if (prio > bestPriority)
                {
                    bestPriority = prio;
                    info.Level = level;
                    info.IsCharging = charging;
                    info.DeviceKey = key;
                    info.UpdatedAt = DateTime.Now;
                }
            }
            return info;
        }

        public static AncMode ParseAnc(byte[] payload)
        {
            if (payload == null || payload.Length < 2) return AncMode.Unknown;
            // DeviceNoiseReduction.<init>: triplets of [type, value, none]
            if (payload.Length >= 3)
            {
                for (int i = 0; i + 2 < payload.Length; i += 3)
                {
                    byte type = payload[i];
                    byte val = payload[i + 1];
                    if (type == 1) // NOISE_REDUCTION_MODE
                    {
                        if (Enum.IsDefined(typeof(AncMode), val))
                            return (AncMode)val;
                    }
                }
            }
            // Fallback single-byte
            byte b0 = payload[0];
            if (Enum.IsDefined(typeof(AncMode), b0)) return (AncMode)b0;
            return AncMode.Unknown;
        }

        public static SimpleEqPreset ParseEqMode(byte[] payload)
        {
            if (payload == null || payload.Length < 1) return SimpleEqPreset.Balanced;
            byte val = payload[0];
            if (Enum.IsDefined(typeof(SimpleEqPreset), val))
                return (SimpleEqPreset)val;
            return SimpleEqPreset.Balanced;
        }

        public static bool ParseLdacEnabled(byte[] payload)
        {
            if (payload == null || payload.Length < 1) return false;
            // 0 = AAC/Off, 1 = LHDC, 2 = LDAC
            return payload[0] == 2;
        }

        public static bool ParseAdvanceEqMode(byte[] payload)
        {
            if (payload == null || payload.Length < 1) return false;
            return payload[0] == 1;
        }

        public static bool ParseBassBoost(byte[] payload, out bool enabled, out int level)
        {
            enabled = false;
            level = 3;
            if (payload == null || payload.Length < 2) return false;
            enabled = payload[0] != 0;
            int raw = payload[1];
            if (raw >= 1 && raw <= 5) level = raw;
            else if (raw >= 2 && raw <= 10) level = raw / 2;
            else level = Math.Max(1, Math.Min(5, raw));
            return true;
        }

        public static bool ParseSimpleCustomEq(byte[] payload, out float bass, out float mid, out float treble)
        {
            bass = 0f; mid = 0f; treble = 0f;
            if (payload == null || payload.Length < 5) return false;
            int count = payload[0];
            int off = 5;
            bool parsedAny = false;
            for (int i = 0; i < count && off + 13 <= payload.Length; i++)
            {
                byte ftype = payload[off];
                float gain = ReadFloatLE(payload, off + 1);
                gain = Clamp(gain, -6f, 6f);
                if (ftype == 0) bass = gain;
                else if (ftype == 1) mid = gain;
                else if (ftype == 2) treble = gain;
                parsedAny = true;
                off += 13;
            }
            return parsedAny;
        }

        public static EqBand[] ParseAdvanceEqValue(byte[] payload)
        {
            if (payload == null || payload.Length < 6) return null;
            int count = payload[1];
            if (count <= 0 || count > 16) return null;
            EqBand[] defaults = CreateDefault8Bands();
            EqBand[] list = new EqBand[count];
            int off = 6;
            for (int i = 0; i < count && off + 13 <= payload.Length; i++)
            {
                byte ftype = payload[off];
                float gain = Clamp(ReadFloatLE(payload, off + 1), -6f, 6f);
                float freq = Clamp(ReadFloatLE(payload, off + 5), 20f, 20000f);
                float q = Clamp(ReadFloatLE(payload, off + 9), 0.2f, 10f);
                float minF = i < defaults.Length ? defaults[i].MinFreq : 20f;
                float maxF = i < defaults.Length ? defaults[i].MaxFreq : 20000f;
                list[i] = new EqBand(ftype, gain, freq, q, minF, maxF);
                off += 13;
            }
            return list;
        }

        public static string ParseAsciiString(byte[] payload)
        {
            if (payload == null || payload.Length == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < payload.Length; i++)
            {
                byte b = payload[i];
                if (b >= 32 && b <= 126) sb.Append((char)b);
            }
            return sb.ToString().Trim();
        }

        private static void WriteFloatLE(byte[] buf, int offset, float val)
        {
            byte[] b = BitConverter.GetBytes(val);
            if (!BitConverter.IsLittleEndian) Array.Reverse(b);
            Buffer.BlockCopy(b, 0, buf, offset, 4);
        }

        private static float ReadFloatLE(byte[] buf, int offset)
        {
            if (BitConverter.IsLittleEndian)
                return BitConverter.ToSingle(buf, offset);
            byte[] tmp = new byte[4];
            Buffer.BlockCopy(buf, offset, tmp, 0, 4);
            Array.Reverse(tmp);
            return BitConverter.ToSingle(tmp, 0);
        }

        private static float Clamp(float v, float min, float max)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return 0f;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        public static string HexDump(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            StringBuilder sb = new StringBuilder(data.Length * 3);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.AppendFormat("{0:X2}", data[i]);
            }
            return sb.ToString();
        }
    }
}

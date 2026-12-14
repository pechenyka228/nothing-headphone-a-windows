using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NothingHeadphoneA.Protocol;

namespace NothingHeadphoneA.Bluetooth
{
    public class BtDeviceInfo
    {
        public ulong Address;
        public string Name;
        public bool IsConnected;
        public bool IsRemembered;
        public bool IsAuthenticated;

        public string MacString
        {
            get
            {
                return string.Format("{0:X2}:{1:X2}:{2:X2}:{3:X2}:{4:X2}:{5:X2}",
                    (Address >> 40) & 0xFF,
                    (Address >> 32) & 0xFF,
                    (Address >> 24) & 0xFF,
                    (Address >> 16) & 0xFF,
                    (Address >> 8) & 0xFF,
                    Address & 0xFF);
            }
        }

        public bool LooksLikeNothing
        {
            get
            {
                string n = (Name ?? "").ToLowerInvariant();
                if (n.Contains("nothing") || n.Contains("headphone") || n.Contains("cmf") || n.Contains("ear ("))
                    return true;
                string mac = MacString;
                return mac.StartsWith("2C:BE:EB") || mac.StartsWith("3C:B0:ED") ||
                       mac.StartsWith("2C:BE:EE") || mac.StartsWith("04:5A:3D");
            }
        }

        public override string ToString()
        {
            string status = IsConnected ? "● " : "○ ";
            return status + (string.IsNullOrEmpty(Name) ? MacString : Name) + " [" + MacString + "]";
        }
    }

    public class RfcommNothingClient : IDisposable
    {
        // ---- Win32 Bluetooth Discovery (bthprops.cpl) ----
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEMTIME
        {
            public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            public uint dwSize;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnUnknown;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fIssueInquiry;
            public byte cTimeoutMultiplier;
            public IntPtr hRadio;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BLUETOOTH_DEVICE_INFO
        {
            public uint dwSize;
            public ulong Address;
            public uint ulClassofDevice;
            [MarshalAs(UnmanagedType.Bool)] public bool fConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fAuthenticated;
            public SYSTEMTIME stLastSeen;
            public SYSTEMTIME stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)]
            public string szName;
        }

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern IntPtr BluetoothFindFirstDevice(
            ref BLUETOOTH_DEVICE_SEARCH_PARAMS pbtsp,
            ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("bthprops.cpl", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindNextDevice(
            IntPtr hFind,
            ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("bthprops.cpl", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindDeviceClose(IntPtr hFind);

        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern uint BluetoothGetDeviceInfo(
            IntPtr hRadio,
            ref BLUETOOTH_DEVICE_INFO pbtdi);

        // ---- Winsock2 AF_BTH RFCOMM (ws2_32.dll) ----
        private const int AF_BTH = 32;
        private const int SOCK_STREAM = 1;
        private const int BTHPROTO_RFCOMM = 3;
        private const int SOL_SOCKET = 0xFFFF;
        private const int SO_RCVTIMEO = 0x1006;
        private const int SO_SNDTIMEO = 0x1005;
        private static readonly IntPtr INVALID_SOCKET = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct WSADATA
        {
            public ushort wVersion;
            public ushort wHighVersion;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 400)]
            public byte[] filler;
        }

        // Exact 30-byte packed SOCKADDR_BTH (Pack=1 matches Windows ws2bth.h!)
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct SOCKADDR_BTH
        {
            public ushort addressFamily;
            public ulong btAddr;
            public Guid serviceClassId;
            public uint port;
        }

        [DllImport("ws2_32.dll", SetLastError = true)]
        private static extern int WSAStartup(ushort wVersionRequested, out WSADATA lpWSAData);

        [DllImport("ws2_32.dll", SetLastError = true)]
        private static extern IntPtr socket(int af, int type, int protocol);

        [DllImport("ws2_32.dll", SetLastError = true)]
        private static extern int connect(IntPtr s, ref SOCKADDR_BTH name, int namelen);

        [DllImport("ws2_32.dll", SetLastError = true)]
        private static extern int send(IntPtr s, byte[] buf, int len, int flags);

        [DllImport("ws2_32.dll", SetLastError = true)]
        private static extern int recv(IntPtr s, byte[] buf, int len, int flags);

        [DllImport("ws2_32.dll", SetLastError = true)]
        private static extern int closesocket(IntPtr s);

        [DllImport("ws2_32.dll", SetLastError = true)]
        private static extern int setsockopt(IntPtr s, int level, int optname, ref int optval, int optlen);

        [DllImport("ws2_32.dll")]
        private static extern int WSAGetLastError();

        // ---- Instance state ----
        private static bool _wsaInit;
        private readonly object _txLock = new object();
        private IntPtr _sock = INVALID_SOCKET;
        private Thread _rxThread;
        private volatile bool _running;
        private byte _fsn = 1;
        private ushort _activeControl = NothingProtocol.ControlLegacy; // 0x0160 (UnknownProtocol for B186/B198)
        private bool _useEndpointByte = true; // deviceType = 6 -> [0x06] for empty-payload queries
        private int _receivedCount;

        public bool IsConnected { get { return _running && _sock != INVALID_SOCKET; } }
        public ulong ConnectedAddress { get; private set; }
        public string ConnectedName { get; private set; }
        public ushort ActiveControl { get { return _activeControl; } }

        public event Action<NothingPacket> PacketReceived;
        public event Action<string> LogMessage;
        public event Action<bool, string> ConnectionChanged;

        private static void EnsureWsa()
        {
            if (_wsaInit) return;
            WSADATA data;
            WSAStartup(0x0202, out data);
            _wsaInit = true;
        }

        public static bool IsDeviceOsConnected(ulong btAddress)
        {
            if (btAddress == 0) return false;
            try
            {
                BLUETOOTH_DEVICE_INFO di = new BLUETOOTH_DEVICE_INFO();
                di.dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));
                di.Address = btAddress;
                uint res = BluetoothGetDeviceInfo(IntPtr.Zero, ref di);
                return res == 0 && di.fConnected;
            }
            catch
            {
                return false;
            }
        }

        public static List<BtDeviceInfo> GetPairedDevices()
        {
            List<BtDeviceInfo> list = new List<BtDeviceInfo>();
            try
            {
                BLUETOOTH_DEVICE_SEARCH_PARAMS sp = new BLUETOOTH_DEVICE_SEARCH_PARAMS();
                sp.dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_SEARCH_PARAMS));
                sp.fReturnAuthenticated = true;
                sp.fReturnRemembered = true;
                sp.fReturnConnected = true;
                sp.fReturnUnknown = false;
                sp.fIssueInquiry = false;
                sp.cTimeoutMultiplier = 0;
                sp.hRadio = IntPtr.Zero;

                BLUETOOTH_DEVICE_INFO di = new BLUETOOTH_DEVICE_INFO();
                di.dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));

                IntPtr hFind = BluetoothFindFirstDevice(ref sp, ref di);
                if (hFind != IntPtr.Zero)
                {
                    try
                    {
                        do
                        {
                            BtDeviceInfo item = new BtDeviceInfo();
                            item.Address = di.Address;
                            item.Name = di.szName ?? "";
                            item.IsConnected = di.fConnected;
                            item.IsRemembered = di.fRemembered;
                            item.IsAuthenticated = di.fAuthenticated;
                            list.Add(item);

                            di = new BLUETOOTH_DEVICE_INFO();
                            di.dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));
                        }
                        while (BluetoothFindNextDevice(hFind, ref di));
                    }
                    finally
                    {
                        BluetoothFindDeviceClose(hFind);
                    }
                }
            }
            catch
            {
                // Ignore enumeration errors if BT adapter is disabled
            }

            // Sort Nothing devices first, then connected devices
            list.Sort(delegate(BtDeviceInfo a, BtDeviceInfo b)
            {
                int cmp = b.LooksLikeNothing.CompareTo(a.LooksLikeNothing);
                if (cmp != 0) return cmp;
                cmp = b.IsConnected.CompareTo(a.IsConnected);
                if (cmp != 0) return cmp;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        public bool Connect(ulong btAddress, string deviceName, out string error)
        {
            Disconnect();
            EnsureWsa();
            error = null;

            Log("Подключение к " + deviceName + " (" + FormatMac(btAddress) + ")...");

            // 1. Direct connect to NT LINK RFCOMM channel 15 first (verified from device SDP — avoids 15s SDP hang!)
            string err15;
            IntPtr s = TryConnectRfcomm(btAddress, Guid.Empty, 15, out err15);

            // 2. Fallback to SDP auto-resolve using Nothing SPP UUID (port = 0)
            if (s == INVALID_SOCKET)
            {
                Log("Канал 15 не ответил (" + err15 + "), пробуем SDP UUID...");
                s = TryConnectRfcomm(btAddress, NothingProtocol.SppServiceUuid, 0, out error);
                if (s != INVALID_SOCKET)
                {
                    Log("Подключено через Nothing SPP UUID");
                    error = null;
                }
                else
                {
                    error = err15;
                }
            }

            if (s == INVALID_SOCKET)
            {
                if (string.IsNullOrEmpty(error)) error = "Нет ответа от наушников";
                else if (error.Contains("10051") || error.Contains("10060"))
                    error = "Канал занят (закройте Nothing X на телефоне / переподключите BT)";
                Log("Ошибка подключения: " + error);
                RaiseConnectionChanged(false, error);
                return false;
            }

            int rcvTimeout = 1000;
            int sndTimeout = 3000;
            setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, ref rcvTimeout, 4);
            setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, ref sndTimeout, 4);

            _sock = s;
            ConnectedAddress = btAddress;
            ConnectedName = deviceName;
            _running = true;
            _receivedCount = 0;
            _activeControl = NothingProtocol.ControlLegacy; // UnknownProtocol: 0x0160
            _useEndpointByte = true; // Headphone (a) deviceType = 6

            _rxThread = new Thread(RxLoop);
            _rxThread.IsBackground = true;
            _rxThread.Name = "NothingRFCOMM_Rx";
            _rxThread.Start();

            Log("RFCOMM открыт! Активация протокола (0x0160 + endpoint 0x06 -> 0xC001)...");
            RaiseConnectionChanged(true, "Подключено: " + deviceName);

            // Activate & auto-detect framing (B186/B198 uses 0x0160 + [0x06], fallback to empty payload or 0x0660)
            ThreadPool.QueueUserWorkItem(delegate
            {
                SendCommand(NothingProtocol.CMD_GET_PROTOCOL_VERSION, null);
                Thread.Sleep(600);
                if (_running && _receivedCount == 0)
                {
                    Log("Нет ответа с endpoint 0x06, пробуем пустой payload (0x0160)...");
                    _useEndpointByte = false;
                    SendCommand(NothingProtocol.CMD_GET_PROTOCOL_VERSION, null);
                    Thread.Sleep(600);
                }
                if (_running && _receivedCount == 0)
                {
                    Log("Нет ответа на 0x0160, пробуем control 0x0660...");
                    _activeControl = NothingProtocol.ControlHeadphoneA;
                    SendCommand(NothingProtocol.CMD_GET_PROTOCOL_VERSION, null);
                    Thread.Sleep(500);
                }
                if (_running)
                {
                    QueryAllStates();
                }
            });

            return true;
        }

        private IntPtr TryConnectRfcomm(ulong btAddress, Guid serviceUuid, uint port, out string error)
        {
            error = null;
            IntPtr s = socket(AF_BTH, SOCK_STREAM, BTHPROTO_RFCOMM);
            if (s == INVALID_SOCKET)
            {
                error = "socket() WSAError=" + WSAGetLastError();
                return INVALID_SOCKET;
            }

            SOCKADDR_BTH addr = new SOCKADDR_BTH();
            addr.addressFamily = AF_BTH;
            addr.btAddr = btAddress;
            addr.serviceClassId = serviceUuid;
            addr.port = port;

            int res = connect(s, ref addr, Marshal.SizeOf(typeof(SOCKADDR_BTH)));
            if (res != 0)
            {
                int err = WSAGetLastError();
                closesocket(s);
                error = "connect() WSAError=" + err;
                return INVALID_SOCKET;
            }
            return s;
        }

        public void QueryAllStates()
        {
            if (!IsConnected) return;
            SendCommand(NothingProtocol.CMD_GET_BATTERY, null);
            Thread.Sleep(80);
            SendCommand(NothingProtocol.CMD_GET_ANC, NothingProtocol.BuildGetAncPayload());
            Thread.Sleep(80);
            SendCommand(NothingProtocol.CMD_GET_EQ_MODE, null);
            Thread.Sleep(80);
            SendCommand(NothingProtocol.CMD_GET_SIMPLE_CUSTOM_EQ, null);
            Thread.Sleep(80);
            SendCommand(NothingProtocol.CMD_GET_ADVANCE_EQ_MODE, null);
            Thread.Sleep(80);
            SendCommand(NothingProtocol.CMD_GET_ADVANCE_EQ_VALUE, NothingProtocol.BuildGetAdvanceEqValuePayload(0xFF));
            Thread.Sleep(80);
            SendCommand(NothingProtocol.CMD_GET_BASS_BOOST, null);
            Thread.Sleep(80);
            SendCommand(NothingProtocol.CMD_GET_SPATIAL_AUDIO, null);
            Thread.Sleep(80);
            SendCommand(NothingProtocol.CMD_GET_LHDC_LDAC, null);
            Thread.Sleep(80);
            SendCommand(NothingProtocol.CMD_GET_FIRMWARE, null);
        }

        public bool SendCommand(ushort command, byte[] payload)
        {
            lock (_txLock)
            {
                if (!_running || _sock == INVALID_SOCKET) return false;
                byte fsn = _fsn++;
                if (_fsn == 0) _fsn = 1;
                byte[] actualPayload = payload;
                if (_useEndpointByte && (actualPayload == null || actualPayload.Length == 0))
                {
                    actualPayload = new byte[] { 0x06 }; // UnknownProtocol.getPayloadEndpointType() for B186/B198
                }
                byte[] pkt = NothingProtocol.BuildPacket(_activeControl, command, fsn, actualPayload);
                Log(string.Format("TX 0x{0:X4} ({1}B): {2}", command, pkt.Length, NothingProtocol.HexDump(pkt)));
                int sent = send(_sock, pkt, pkt.Length, 0);
                if (sent <= 0)
                {
                    int err = WSAGetLastError();
                    Log("Ошибка отправки WSAError=" + err);
                    HandleDisconnect("Соединение разорвано (WSA " + err + ")");
                    return false;
                }
                return true;
            }
        }

        private void RxLoop()
        {
            byte[] buf = new byte[1024];
            List<byte> rxAcc = new List<byte>();

            while (_running)
            {
                IntPtr s = _sock;
                if (s == INVALID_SOCKET) break;

                int n = recv(s, buf, buf.Length, 0);
                if (n > 0)
                {
                    for (int i = 0; i < n; i++) rxAcc.Add(buf[i]);
                    List<NothingPacket> pkts = NothingProtocol.ParseStream(rxAcc);
                    for (int i = 0; i < pkts.Count; i++)
                    {
                        NothingPacket p = pkts[i];
                        Interlocked.Increment(ref _receivedCount);
                        // Learn device's preferred control word if valid
                        if ((p.Control & 0x0F00) != 0)
                        {
                            ushort expectedCtrl = (ushort)((p.Control & 0x0F00) | 0x0060);
                            if (expectedCtrl == NothingProtocol.ControlHeadphoneA || expectedCtrl == NothingProtocol.ControlLegacy)
                                _activeControl = expectedCtrl;
                        }
                        Log(string.Format("RX 0x{0:X4} ctrl=0x{1:X4} ({2}B): {3}",
                            p.Command, p.Control, p.Length, NothingProtocol.HexDump(p.Payload)));
                        Action<NothingPacket> handler = PacketReceived;
                        if (handler != null) handler(p);
                    }
                }
                else if (n == 0)
                {
                    HandleDisconnect("Наушники отключились");
                    break;
                }
                else
                {
                    int err = WSAGetLastError();
                    if (err == 10060) // WSAETIMEDOUT - normal poll timeout
                        continue;
                    if (_running)
                        HandleDisconnect("Потеряна связь (WSA " + err + ")");
                    break;
                }
            }
        }

        private void HandleDisconnect(string reason)
        {
            bool wasRunning = _running;
            _running = false;
            IntPtr s = _sock;
            _sock = INVALID_SOCKET;
            if (s != INVALID_SOCKET)
            {
                try { closesocket(s); } catch { }
            }
            if (wasRunning)
            {
                Log(reason);
                RaiseConnectionChanged(false, reason);
            }
        }

        public void Disconnect()
        {
            HandleDisconnect("Отключено");
        }

        public void Dispose()
        {
            Disconnect();
        }

        private void Log(string msg)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + " " + msg;
            try
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "NothingHeadphoneA");
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                string logPath = System.IO.Path.Combine(dir, "debug.log");
                if (System.IO.File.Exists(logPath) && new System.IO.FileInfo(logPath).Length > 200000)
                    System.IO.File.WriteAllText(logPath, "");
                System.IO.File.AppendAllText(logPath, line + Environment.NewLine);
            }
            catch { }
            Action<string> h = LogMessage;
            if (h != null) h(line);
        }

        private void RaiseConnectionChanged(bool connected, string msg)
        {
            Action<bool, string> h = ConnectionChanged;
            if (h != null) h(connected, msg);
        }

        public static string FormatMac(ulong addr)
        {
            return string.Format("{0:X2}:{1:X2}:{2:X2}:{3:X2}:{4:X2}:{5:X2}",
                (addr >> 40) & 0xFF, (addr >> 32) & 0xFF, (addr >> 24) & 0xFF,
                (addr >> 16) & 0xFF, (addr >> 8) & 0xFF, addr & 0xFF);
        }
    }
}

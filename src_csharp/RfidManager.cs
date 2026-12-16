using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace WmsNative
{
    public class RfidManager
    {
        private static RfidManager _instance;
        public static RfidManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = new RfidManager();
                }
                return _instance;
            }
        }

        public event Action<string> OnTagScanned;
        public event Action<bool, string> OnStatusChanged;

        private volatile bool _isRunning;

        private volatile bool _isConnected;
        private bool _isUsb;
        private int _connectedPortNumber;
        private string _activeConnectionName = "";
        private Thread _readThread;

        private volatile bool _isScannerConnected;
        private SerialPort _asciiPort;
        private Thread _asciiReadThread;
        private string _activeScannerName = "";

        public int Power { get; set; }
        public bool Beep { get; set; }
        public string PreferredPort { get; set; }
        public string ScannerPort { get; set; }
        public int RssiFilter { get; set; }

        private Thread _supervisorThread;
        private readonly Dictionary<string, DateTime> _recentEpcs = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new object();
        private readonly object _ioLock = new object();
        private readonly object _connectLock = new object();
        private readonly object _scannerConnectLock = new object();

        private RfidManager()
        {
            Power = 30;
            Beep = true;
            PreferredPort = "AUTO";
            ScannerPort = "AUTO";
            RssiFilter = 0;
        }

        public bool IsConnected
        {
            get { return _isConnected; }
        }

        public string ConnectedPort
        {
            get { return _activeConnectionName; }
        }

        public bool IsScannerConnected
        {
            get { return _isScannerConnected; }
        }

        public string ConnectedScannerPort
        {
            get { return _activeScannerName; }
        }

        private static readonly System.Collections.Concurrent.ConcurrentQueue<string> _logQueue = new System.Collections.Concurrent.ConcurrentQueue<string>();
        private static readonly object _logWriteLock = new object();
        private static int _logWriterActive;
        private const long LogMaxBytes = 1048576;

        private static string LogFilePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rfid_scan.log"); }
        }

        public static void LogToFile(string line)
        {
            _logQueue.Enqueue(string.Format("[{0:HH:mm:ss.fff}] {1}\r\n", DateTime.Now, line));
            if (Interlocked.CompareExchange(ref _logWriterActive, 1, 0) == 0)
            {
                ThreadPool.QueueUserWorkItem((state) => DrainLogQueue());
            }
        }

        public static void FlushLogNow()
        {
            DrainLogQueue();
        }

        private static void DrainLogQueue()
        {
            do
            {
                try
                {
                    lock (_logWriteLock)
                    {
                        var sb = new StringBuilder();
                        string entry;
                        while (_logQueue.TryDequeue(out entry)) sb.Append(entry);
                        if (sb.Length > 0)
                        {
                            string path = LogFilePath;
                            FileInfo fi = new FileInfo(path);
                            if (fi.Exists && fi.Length > LogMaxBytes)
                            {
                                File.Delete(path);
                            }
                            File.AppendAllText(path, sb.ToString());
                        }
                    }
                }
                catch
                {
                }
                Interlocked.Exchange(ref _logWriterActive, 0);
            }
            while (!_logQueue.IsEmpty && Interlocked.CompareExchange(ref _logWriterActive, 1, 0) == 0);
        }

        public static List<string> GetUsbVirtualComPorts()
        {
            var result = new List<string>();
            var activePorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string[] names = SerialPort.GetPortNames();
                for (int i = 0; i < names.Length; i++)
                {
                    activePorts.Add(names[i]);
                }
            }
            catch
            {
            }

            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM"))
                {
                    if (key != null)
                    {
                        string[] valNames = key.GetValueNames();
                        for (int i = 0; i < valNames.Length; i++)
                        {
                            string vn = valNames[i] ?? "";
                            if (vn.StartsWith(@"\Device\Serial", StringComparison.OrdinalIgnoreCase) ||
                                vn.StartsWith(@"\Device\BthModem", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
                            string portName = Convert.ToString(key.GetValue(vn)) ?? "";
                            portName = portName.Trim().ToUpperInvariant();
                            if (!string.IsNullOrEmpty(portName) && activePorts.Contains(portName) && !result.Contains(portName))
                            {
                                result.Add(portName);
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            result.Sort();
            result.Reverse();
            return result;
        }

        public static HashSet<string> GetBluetoothAndSystemComPorts()
        {
            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            excluded.Add("COM1");
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM"))
                {
                    if (key != null)
                    {
                        string[] valNames = key.GetValueNames();
                        for (int i = 0; i < valNames.Length; i++)
                        {
                            string vn = valNames[i] ?? "";
                            if (vn.StartsWith(@"\Device\Serial", StringComparison.OrdinalIgnoreCase) ||
                                vn.StartsWith(@"\Device\BthModem", StringComparison.OrdinalIgnoreCase))
                            {
                                string portName = Convert.ToString(key.GetValue(vn)) ?? "";
                                if (!string.IsNullOrEmpty(portName))
                                {
                                    excluded.Add(portName.Trim().ToUpperInvariant());
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return excluded;
        }

        public void Start()
        {
            if (_isRunning) return;
            _isRunning = true;
            LogToFile(string.Format("[RFID SERVICE]: Khởi động quản lý thiết bị (Bàn đọc: {0}, Máy cầm tay: {1})", PreferredPort ?? "AUTO", ScannerPort ?? "AUTO"));
            _supervisorThread = new Thread(SupervisorLoop)
            {
                IsBackground = true,
                Name = "RfidSupervisorThread"
            };
            _supervisorThread.Start();
        }

        public void Stop()
        {
            _isRunning = false;
            DisconnectReader();
            DisconnectScanner();
            if (_supervisorThread != null && _supervisorThread.IsAlive)
            {
                try { _supervisorThread.Join(500); } catch { }
            }
        }

        public int GetHardwarePower()
        {
            return Power;
        }

        public bool GetHardwareBeep()
        {
            return Beep;
        }

        [HandleProcessCorruptedStateExceptions]
        [SecurityCritical]
        public bool ApplyConfiguration(int powerDbm, bool beep, string preferredPort, int rssiFilter = 0, string scannerPort = null)
        {
            Power = Math.Max(5, Math.Min(30, powerDbm));
            Beep = beep;
            RssiFilter = Math.Max(0, Math.Min(100, rssiFilter));

            string cleanReaderPort = string.IsNullOrEmpty(preferredPort) ? "AUTO" : preferredPort.Trim().ToUpperInvariant();
            string cleanScannerPort = string.IsNullOrEmpty(scannerPort) ? (ScannerPort ?? "AUTO") : scannerPort.Trim().ToUpperInvariant();
            if (cleanScannerPort.StartsWith("SCAN:"))
            {
                cleanScannerPort = cleanScannerPort.Substring(5);
            }

            if (cleanReaderPort.StartsWith("SCAN:"))
            {
                cleanScannerPort = cleanReaderPort.Substring(5);
                cleanReaderPort = "AUTO";
            }

            bool readerPortChanged = !string.Equals(PreferredPort, cleanReaderPort, StringComparison.OrdinalIgnoreCase);
            bool scannerPortChanged = !string.Equals(ScannerPort, cleanScannerPort, StringComparison.OrdinalIgnoreCase);

            PreferredPort = cleanReaderPort;
            ScannerPort = cleanScannerPort;

            if (_isConnected)
            {
                lock (_ioLock)
                {
                    try
                    {
                        UHFNative.UHFSetPower(1, (byte)Power);
                    }
                    catch
                    {
                    }

                    try
                    {
                        UHFNative.UHFSetBeep((byte)(Beep ? 1 : 0));
                    }
                    catch
                    {
                    }
                }
            }

            if (readerPortChanged || !_isConnected || scannerPortChanged || !_isScannerConnected)
            {
                Reconnect(readerPortChanged, scannerPortChanged);
            }

            return true;
        }

        public void Reconnect(bool forceReader = true, bool forceScanner = true)
        {
            new Thread(() =>
            {
                if (forceReader)
                {
                    DisconnectReader();
                }
                if (forceScanner)
                {
                    DisconnectScanner();
                }
                Thread.Sleep(200);
                if (!_isConnected)
                {
                    TryConnectReader();
                }
                if (!_isScannerConnected)
                {
                    TryConnectScanner();
                }
            })
            {
                IsBackground = true,
                Name = "RfidReconnectThread"
            }.Start();
        }

        public void InjectEpc(string epc)
        {
            if (string.IsNullOrEmpty(epc)) return;
            var clean = epc.Trim().ToUpperInvariant();
            if (clean.Length < 4) return;

            var now = DateTime.Now;
            lock (_lock)
            {
                DateTime lastTime;
                if (_recentEpcs.TryGetValue(clean, out lastTime) && (now - lastTime).TotalMilliseconds < 150)
                {
                    return;
                }
                _recentEpcs[clean] = now;
            }

            LogToFile("[RFID READER TAG]: " + clean);
            if (OnTagScanned != null)
            {
                OnTagScanned(clean);
            }
        }

        [HandleProcessCorruptedStateExceptions]
        [SecurityCritical]
        public void NotifyDeviceChanged()
        {
            ThreadPool.QueueUserWorkItem((s) =>
            {
                if (_isConnected && !_isUsb)
                {
                    CheckReaderComPortExists();
                }
                if (_isScannerConnected)
                {
                    CheckScannerComPortExists();
                }
                if (!_isConnected)
                {
                    TryConnectReader();
                }
                if (!_isScannerConnected)
                {
                    TryConnectScanner();
                }
            });
        }

        private void CheckReaderComPortExists()
        {
            if (!_isConnected || _isUsb) return;

            bool portExists = false;
            try
            {
                string[] ports = SerialPort.GetPortNames();
                for (int i = 0; i < ports.Length; i++)
                {
                    if (string.Equals(ports[i], _activeConnectionName, StringComparison.OrdinalIgnoreCase))
                    {
                        portExists = true;
                        break;
                    }
                }
            }
            catch
            {
            }

            if (!portExists)
            {
                DisconnectReader();
            }
        }

        private void CheckScannerComPortExists()
        {
            if (!_isScannerConnected) return;

            bool portExists = false;
            try
            {
                string[] ports = SerialPort.GetPortNames();
                for (int i = 0; i < ports.Length; i++)
                {
                    if (string.Equals(ports[i], _activeScannerName, StringComparison.OrdinalIgnoreCase))
                    {
                        portExists = true;
                        break;
                    }
                }
            }
            catch
            {
            }

            if (_asciiPort == null || !_asciiPort.IsOpen)
            {
                portExists = false;
            }

            if (!portExists)
            {
                DisconnectScanner();
            }
        }

        [HandleProcessCorruptedStateExceptions]
        [SecurityCritical]
        private void DisconnectReader()
        {
            lock (_connectLock)
            {
                string oldConn = "";
                bool wasUsb = false;
                lock (_lock)
                {
                    if (!_isConnected) return;
                    _isConnected = false;
                    wasUsb = _isUsb;
                    oldConn = _activeConnectionName;
                    _activeConnectionName = "";
                }

                if (_readThread != null && _readThread.IsAlive)
                {
                    try { _readThread.Join(150); } catch { }
                }

                var closeThread = new Thread(() =>
                {
                    lock (_ioLock)
                    {
                        try
                        {
                            UHFNative.UHFStopGet();
                        }
                        catch
                        {
                        }

                        try
                        {
                            if (wasUsb)
                            {
                                UHFNative.UsbClose();
                            }
                            else
                            {
                                UHFNative.ClosePort();
                            }
                        }
                        catch
                        {
                        }
                    }
                })
                {
                    IsBackground = true
                };
                closeThread.Start();
                try { closeThread.Join(600); } catch { }

                LogToFile(string.Format("[RFID READER DISCONNECT]: Đã ngắt kết nối bàn đọc {0}", oldConn));

                if (OnStatusChanged != null)
                {
                    OnStatusChanged(false, "Mất kết nối bàn đọc RFID");
                }
            }
        }

        private void DisconnectScanner()
        {
            lock (_scannerConnectLock)
            {
                string oldConn = "";
                lock (_lock)
                {
                    if (!_isScannerConnected) return;
                    _isScannerConnected = false;
                    oldConn = _activeScannerName;
                    _activeScannerName = "";
                }

                CloseAsciiPort();

                LogToFile(string.Format("[RFID SCANNER DISCONNECT]: Đã ngắt kết nối máy cầm tay {0}", oldConn));

                if (OnStatusChanged != null)
                {
                    OnStatusChanged(false, "Mất kết nối máy cầm tay");
                }
            }
        }

        private void SupervisorLoop()
        {
            while (_isRunning)
            {
                if (_isConnected)
                {
                    if (!_isUsb)
                    {
                        CheckReaderComPortExists();
                    }
                }
                else
                {
                    TryConnectReader();
                }

                if (_isScannerConnected)
                {
                    CheckScannerComPortExists();
                }
                else
                {
                    TryConnectScanner();
                }

                Thread.Sleep(2000);
            }
        }

        [HandleProcessCorruptedStateExceptions]
        [SecurityCritical]
        private void TryConnectReader()
        {
            lock (_connectLock)
            {
                if (_isConnected || !_isRunning) return;

                string target = (PreferredPort ?? "AUTO").Trim().ToUpperInvariant();
                if (target == "NONE" || target.StartsWith("SCAN:")) return;

                if (target == "USB" || target == "AUTO")
                {
                    try
                    {
                        int resUsb = -1;
                        lock (_ioLock)
                        {
                            resUsb = UHFNative.UsbOpen();
                            if (resUsb == 0)
                            {
                                byte[] ver = new byte[256];
                                int vr = UHFNative.UHFGetHardwareVersion(ver);
                                if (vr != 0 || ver[0] == 0)
                                {
                                    UHFNative.UsbClose();
                                    resUsb = -1;
                                }
                            }
                        }

                        if (resUsb == 0)
                        {
                            lock (_lock)
                            {
                                _isConnected = true;
                                _isUsb = true;
                                _activeConnectionName = "USB";
                            }
                            LogToFile("[RFID READER]: Kết nối thành công bàn đọc qua cổng USB!");
                            if (OnStatusChanged != null)
                            {
                                OnStatusChanged(true, "Đã kết nối bàn đọc RFID (USB)");
                            }
                            StartReading();
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        LogToFile("[RFID READER USB ERR]: " + ex.Message);
                    }

                    if (target == "USB") return;
                }

                if (target.StartsWith("COM"))
                {
                    if (_isScannerConnected && string.Equals(_activeScannerName, target, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    int pNum;
                    if (int.TryParse(target.Substring(3), out pNum))
                    {
                        try
                        {
                            int res = -1;
                            lock (_ioLock)
                            {
                                res = UHFNative.ComOpen(pNum);
                                if (res == 0)
                                {
                                    byte[] ver = new byte[256];
                                    int vr = UHFNative.UHFGetHardwareVersion(ver);
                                    if (vr != 0 || ver[0] == 0)
                                    {
                                        UHFNative.ClosePort();
                                        res = -1;
                                    }
                                }
                            }

                            if (res == 0)
                            {
                                lock (_lock)
                                {
                                    _isConnected = true;
                                    _isUsb = false;
                                    _connectedPortNumber = pNum;
                                    _activeConnectionName = target;
                                }
                                LogToFile(string.Format("[RFID READER]: Kết nối thành công bàn đọc qua {0}!", target));
                                if (OnStatusChanged != null)
                                {
                                    OnStatusChanged(true, string.Format("Đã kết nối bàn đọc RFID ({0})", target));
                                }
                                StartReading();
                                return;
                            }
                        }
                        catch (Exception ex)
                        {
                            LogToFile(string.Format("[RFID READER {0} ERR]: {1}", target, ex.Message));
                        }
                    }
                    return;
                }

                if (target == "AUTO")
                {
                    try
                    {
                        var excluded = GetBluetoothAndSystemComPorts();
                        var vcpSet = new HashSet<string>(GetUsbVirtualComPorts(), StringComparer.OrdinalIgnoreCase);
                        string[] ports = SerialPort.GetPortNames();
                        Array.Sort(ports);
                        for (int i = ports.Length - 1; i >= 0; i--)
                        {
                            string portName = ports[i];
                            if (excluded.Contains(portName) || vcpSet.Contains(portName))
                            {
                                continue;
                            }
                            if (_isScannerConnected && string.Equals(_activeScannerName, portName, StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            int portNum = 0;
                            if (!int.TryParse(portName.Substring(3), out portNum))
                            {
                                continue;
                            }

                            int resCom = -1;
                            lock (_ioLock)
                            {
                                resCom = UHFNative.ComOpen(portNum);
                                if (resCom == 0)
                                {
                                    byte[] ver = new byte[256];
                                    int vr = UHFNative.UHFGetHardwareVersion(ver);
                                    if (vr != 0 || ver[0] == 0)
                                    {
                                        UHFNative.ClosePort();
                                        resCom = -1;
                                    }
                                }
                            }

                            if (resCom == 0)
                            {
                                lock (_lock)
                                {
                                    _isConnected = true;
                                    _isUsb = false;
                                    _connectedPortNumber = portNum;
                                    _activeConnectionName = portName;
                                }
                                LogToFile(string.Format("[RFID READER]: Kết nối thành công bàn đọc qua {0}!", portName));
                                if (OnStatusChanged != null)
                                {
                                    OnStatusChanged(true, string.Format("Đã kết nối bàn đọc RFID ({0})", portName));
                                }
                                StartReading();
                                return;
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }

        private void TryConnectScanner()
        {
            lock (_scannerConnectLock)
            {
                if (_isScannerConnected || !_isRunning) return;

                string target = (ScannerPort ?? "AUTO").Trim().ToUpperInvariant();
                if (target.StartsWith("SCAN:"))
                {
                    target = target.Substring(5);
                }
                if (target == "NONE")
                {
                    return;
                }

                if (target.StartsWith("COM"))
                {
                    if (_isConnected && !_isUsb && string.Equals(_activeConnectionName, target, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                    ConnectAscii(target);
                    return;
                }

                if (target == "AUTO")
                {
                    var vcpPorts = GetUsbVirtualComPorts();
                    for (int i = 0; i < vcpPorts.Count; i++)
                    {
                        string candidate = vcpPorts[i];
                        if (_isConnected && !_isUsb && string.Equals(_activeConnectionName, candidate, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        ConnectAscii(candidate);
                        if (_isScannerConnected)
                        {
                            return;
                        }
                    }
                }
            }
        }

        private void ConnectAscii(string portName)
        {
            portName = (portName ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(portName)) return;

            CloseAsciiPort();

            SerialPort port = null;
            try
            {
                bool exists = false;
                string[] ports = SerialPort.GetPortNames();
                for (int i = 0; i < ports.Length; i++)
                {
                    if (string.Equals(ports[i], portName, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) return;

                int[] bauds = new[] { 115200, 9600, 57600 };
                Exception lastEx = null;
                for (int b = 0; b < bauds.Length; b++)
                {
                    try
                    {
                        port = new SerialPort(portName, bauds[b], Parity.None, 8, StopBits.One)
                        {
                            DtrEnable = true,
                            RtsEnable = true,
                            ReadTimeout = 35,
                            WriteTimeout = 500,
                            ReadBufferSize = 8192
                        };
                        port.Open();
                        try { port.DiscardInBuffer(); } catch { }
                        lastEx = null;
                        break;
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                        try { if (port != null) port.Dispose(); } catch { }
                        port = null;
                    }
                }

                if (port == null || !port.IsOpen)
                {
                    if (lastEx != null && lastEx.Message.IndexOf("does not exist", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        LogToFile(string.Format("[RFID SCANNER {0} ERR]: {1}", portName, lastEx.Message));
                    }
                    return;
                }
            }
            catch (Exception ex)
            {
                if (ex.Message.IndexOf("does not exist", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    LogToFile(string.Format("[RFID SCANNER {0} ERR]: {1}", portName, ex.Message));
                }
                try { if (port != null) port.Dispose(); } catch { }
                return;
            }

            lock (_lock)
            {
                _asciiPort = port;
                _isScannerConnected = true;
                _activeScannerName = portName;
            }

            LogToFile(string.Format("[RFID SCANNER]: Kết nối thành công máy cầm tay qua {0}!", portName));
            if (OnStatusChanged != null)
            {
                OnStatusChanged(true, string.Format("Đã kết nối máy cầm tay ({0})", portName));
            }

            _asciiReadThread = new Thread(() => AsciiReadLoop(port))
            {
                IsBackground = true,
                Name = "RfidAsciiReadThread"
            };
            _asciiReadThread.Start();
        }

        private void CloseAsciiPort()
        {
            SerialPort port = _asciiPort;
            _asciiPort = null;
            if (port != null)
            {
                try { if (port.IsOpen) port.Close(); } catch { }
                try { port.Dispose(); } catch { }
            }
            if (_asciiReadThread != null && _asciiReadThread.IsAlive && Thread.CurrentThread != _asciiReadThread)
            {
                try { _asciiReadThread.Join(150); } catch { }
            }
            _asciiReadThread = null;
        }

        private void AsciiReadLoop(SerialPort port)
        {
            byte[] readBuf = new byte[1024];
            using (var pending = new MemoryStream())
            {
                DateTime lastRxTime = DateTime.UtcNow;
                while (_isRunning && _isScannerConnected && _asciiPort == port)
                {
                    try
                    {
                        if (!port.IsOpen)
                        {
                            break;
                        }

                        int n = 0;
                        try
                        {
                            n = port.Read(readBuf, 0, readBuf.Length);
                        }
                        catch (TimeoutException)
                        {
                            n = 0;
                        }

                        if (n > 0)
                        {
                            lastRxTime = DateTime.UtcNow;
                            pending.Write(readBuf, 0, n);
                            string hexLog = BitConverter.ToString(readBuf, 0, n).Replace("-", " ");
                            LogToFile(string.Format("[RFID SCANNER RX {0}B]: {1}", n, hexLog));

                            TryFlushCompleteLines(pending);

                            if (pending.Length >= 512)
                            {
                                FlushAllPending(pending);
                            }
                        }
                        else if (pending.Length > 0 && (DateTime.UtcNow - lastRxTime).TotalMilliseconds >= 30)
                        {
                            FlushAllPending(pending);
                        }
                    }
                    catch (Exception ex)
                    {
                        if (_isRunning && _isScannerConnected && _asciiPort == port)
                        {
                            LogToFile("[RFID SCANNER READ ERR]: " + ex.Message);
                        }
                        break;
                    }
                }

                if (pending.Length > 0)
                {
                    FlushAllPending(pending);
                }
            }

            if (_isRunning && _isScannerConnected && _asciiPort == port)
            {
                DisconnectScanner();
            }
        }

        private void TryFlushCompleteLines(MemoryStream pending)
        {
            if (pending.Length == 0) return;
            byte[] buf = pending.ToArray();

            if (buf[0] == 0xBB || buf[0] == 0xE2 || buf[0] == 0xCF || buf[0] == 0xA0)
            {
                return;
            }

            bool allAscii = true;
            int lastCut = -1;
            for (int i = 0; i < buf.Length; i++)
            {
                byte b = buf[i];
                if (b == 0x0D || b == 0x0A || b == 0x00 || b == 0x03)
                {
                    lastCut = i;
                }
                else if (b != 0x09 && b != 0x02 && (b < 0x20 || b > 0x7E))
                {
                    allAscii = false;
                    break;
                }
            }

            if (!allAscii || lastCut < 0) return;

            int flushLen = lastCut + 1;
            var tags = EpcParser.ExtractFromBytes(buf, flushLen);
            for (int i = 0; i < tags.Count; i++)
            {
                InjectEpc(tags[i]);
            }

            pending.SetLength(0);
            int rem = buf.Length - flushLen;
            if (rem > 0)
            {
                pending.Write(buf, flushLen, rem);
            }
        }

        private void FlushAllPending(MemoryStream pending)
        {
            if (pending.Length == 0) return;
            byte[] buf = pending.ToArray();
            pending.SetLength(0);

            var tags = EpcParser.ExtractFromBytes(buf, buf.Length);
            for (int i = 0; i < tags.Count; i++)
            {
                InjectEpc(tags[i]);
            }
        }

        [HandleProcessCorruptedStateExceptions]
        [SecurityCritical]
        private void StartReading()
        {
            lock (_ioLock)
            {
                try
                {
                    UHFNative.UHFSetPower(1, (byte)Power);
                }
                catch
                {
                }

                try
                {
                    UHFNative.UHFSetBeep((byte)(Beep ? 1 : 0));
                }
                catch
                {
                }

                try
                {
                    int invRes = UHFNative.UHFInventory();
                    LogToFile("[RFID READER]: Khởi động UHFInventory kết quả: " + invRes);
                }
                catch (Exception ex)
                {
                    LogToFile("[RFID READER INV ERR]: " + ex.Message);
                }
            }

            _readThread = new Thread(ReadLoop)
            {
                IsBackground = true,
                Name = "RfidReadThread"
            };
            _readThread.Start();
        }

        [HandleProcessCorruptedStateExceptions]
        [SecurityCritical]
        private void ReadLoop()
        {
            byte[] bufData = new byte[1024];
            while (_isRunning && _isConnected)
            {
                int uLen = 0;
                int res = -1;
                try
                {
                    lock (_ioLock)
                    {
                        if (!_isConnected) break;
                        res = UHFNative.UHF_GetReceived_EX(ref uLen, bufData);
                    }
                }
                catch (Exception ex)
                {
                    LogToFile("[RFID READER READ EXCEPTION]: " + ex.Message);
                    DisconnectReader();
                    break;
                }

                if (res == 0)
                {
                    if (uLen > 0)
                    {
                        int uiiLen = bufData[0];
                        if (uiiLen >= 2 && uLen >= uiiLen)
                        {
                            int tagRssi = 0;
                            int tidLen = (uLen > uiiLen + 1) ? bufData[uiiLen + 1] : 0;
                            int rssiIdx = 1 + uiiLen + 1 + tidLen;
                            if (uLen >= rssiIdx + 2)
                            {
                                int raw16 = (bufData[rssiIdx] << 8) | bufData[rssiIdx + 1];
                                int rssiTemp = raw16 - 65535;
                                tagRssi = (int)Math.Round((float)rssiTemp / 10.0f);
                            }
                            else if (uLen > uiiLen + 1)
                            {
                                int raw = (sbyte)bufData[uiiLen + 1];
                                tagRssi = (raw > 0 && raw < 120) ? -raw : raw;
                            }
                            else if (uLen > uiiLen)
                            {
                                int raw = (sbyte)bufData[uLen - 1];
                                tagRssi = (raw > 0 && raw < 120) ? -raw : raw;
                            }

                            if (RssiFilter > 0)
                            {
                                if (tagRssi < 0 && tagRssi < -RssiFilter)
                                {
                                    continue;
                                }
                                else if (tagRssi > 0 && tagRssi <= 100 && tagRssi < RssiFilter)
                                {
                                    continue;
                                }
                            }

                            string hex = BitConverter.ToString(bufData, 0, uLen).Replace("-", "");
                            int epcHexLen = uiiLen * 2 - 4;
                            if (epcHexLen > 0 && hex.Length >= 6 + epcHexLen)
                            {
                                string epc = hex.Substring(6, epcHexLen).Trim().ToUpperInvariant();
                                if (epc.Length >= 4)
                                {
                                    InjectEpc(epc);
                                }
                            }
                        }
                    }
                    else
                    {
                        Thread.Sleep(5);
                    }
                }
                else
                {
                    Thread.Sleep(20);
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace WmsNative
{
    public class PrintJobItem
    {
        public Dictionary<string, string> Record { get; set; }
        public int Copies { get; set; }
        public int SourceIndex { get; set; }
    }

    public static class ZplRfidBuilder
    {
        public static string BuildRfidCommands(RfidEncodeConfig config, string rawPayload)
        {
            return RustPrintCore.BuildRfidZpl(config, rawPayload);
        }
    }

    public static class ZplCommandBuilder
    {
        public static string BuildBatchZpl(LabelTemplate template, List<PrintJobItem> items, int dpi, double verticalOffsetMm, int darkness, int printSpeed)
        {
            if (dpi <= 0) dpi = 203;
            var sb = new StringBuilder();
            if (darkness >= 1 && darkness <= 30)
            {
                sb.Append("~SD");
                sb.Append(darkness.ToString("00", CultureInfo.InvariantCulture));
                sb.Append("\r\n");
            }
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                int copies = item.Copies < 1 ? 1 : item.Copies;
                bool hasRfid = template.Rfid != null && template.Rfid.Enabled;

                if (hasRfid)
                {
                    for (int c = 0; c < copies; c++)
                    {
                        AppendSingleLabelZpl(sb, template, item.Record, item.SourceIndex, 1, dpi, verticalOffsetMm, printSpeed);
                    }
                }
                else
                {
                    AppendSingleLabelZpl(sb, template, item.Record, item.SourceIndex, copies, dpi, verticalOffsetMm, printSpeed);
                }
            }
            return sb.ToString();
        }

        private static void AppendSingleLabelZpl(StringBuilder sb, LabelTemplate template, Dictionary<string, string> record, int recordIndex, int copies, int dpi, double verticalOffsetMm, int printSpeed)
        {
            int widthDots = Math.Max(16, (int)Math.Round(LabelRenderer.MmToPx(template.WidthMm, dpi)));
            int heightDots = Math.Max(16, (int)Math.Round(LabelRenderer.MmToPx(template.HeightMm, dpi)));
            int offsetY = (int)Math.Round(LabelRenderer.MmToPx(verticalOffsetMm, dpi));

            string rfidCmd = "";
            if (template.Rfid != null && template.Rfid.Enabled)
            {
                string rfidPayload = TemplateResolver.Resolve(template.Rfid.PayloadTemplate, record, recordIndex);
                rfidCmd = ZplRfidBuilder.BuildRfidCommands(template.Rfid, rfidPayload);
            }

            using (var bmp = LabelRenderer.RenderToBitmap(template, record, recordIndex, dpi, false))
            {
                string labelZpl = RustPrintCore.BuildZplFromBitmap(widthDots, heightDots, offsetY, copies, bmp, rfidCmd);
                if (printSpeed >= 1 && printSpeed <= 14 && labelZpl.StartsWith("^XA\r\n", StringComparison.Ordinal))
                {
                    labelZpl = "^XA\r\n^PR" + printSpeed.ToString(CultureInfo.InvariantCulture) + "\r\n" + labelZpl.Substring(5);
                }
                sb.Append(labelZpl);
            }
        }
    }

    public static class PrintTransportService
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DOC_INFO_1
        {
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pDocName;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pOutputFile;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pDataType;
        }

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool OpenPrinter(string szPrinter, out IntPtr hPrinter, IntPtr pd);

        [DllImport("winspool.drv", EntryPoint = "ClosePrinter", SetLastError = true)]
        private static extern bool ClosePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int StartDocPrinter(IntPtr hPrinter, int level, ref DOC_INFO_1 di);

        [DllImport("winspool.drv", EntryPoint = "EndDocPrinter", SetLastError = true)]
        private static extern bool EndDocPrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "StartPagePrinter", SetLastError = true)]
        private static extern bool StartPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "EndPagePrinter", SetLastError = true)]
        private static extern bool EndPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "WritePrinter", SetLastError = true)]
        private static extern bool WritePrinter(IntPtr hPrinter, IntPtr pBytes, int dwCount, out int dwWritten);

        public static List<string> GetInstalledPrinters()
        {
            var list = new List<string>();
            try
            {
                foreach (string name in PrinterSettings.InstalledPrinters)
                {
                    if (!string.IsNullOrEmpty(name)) list.Add(name);
                }
            }
            catch
            {
            }
            return list;
        }

        public static string GetDefaultPrinterName()
        {
            try
            {
                var ps = new PrinterSettings();
                return ps.PrinterName ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static readonly int[] CandidatePrintPorts = new int[] { 9100, 9101, 4000, 6101, 9000 };
        private static readonly int[] CandidateAllPorts = new int[] { 9100, 9101, 9000, 9200, 7000, 4000, 6101 };
        private static readonly Dictionary<string, int> DetectedPortCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public static void ParseHostAndOptionalPort(string rawHost, out string host, out int explicitPort)
        {
            host = (rawHost ?? "").Trim();
            explicitPort = 0;
            int colon = host.LastIndexOf(':');
            if (colon > 0 && colon < host.Length - 1)
            {
                int p;
                if (int.TryParse(host.Substring(colon + 1).Trim(), out p) && p >= 1 && p <= 65535)
                {
                    explicitPort = p;
                    host = host.Substring(0, colon).Trim();
                }
            }
        }

        public static List<int> ScanOpenPorts(string host, int[] ports, int timeoutMs)
        {
            var open = new List<int>();
            if (string.IsNullOrEmpty(host) || ports == null || ports.Length == 0) return open;

            var clients = new TcpClient[ports.Length];
            var handles = new IAsyncResult[ports.Length];
            for (int i = 0; i < ports.Length; i++)
            {
                try
                {
                    clients[i] = new TcpClient();
                    handles[i] = clients[i].BeginConnect(host, ports[i], null, null);
                }
                catch
                {
                    clients[i] = null;
                }
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                bool allDone = true;
                for (int i = 0; i < handles.Length; i++)
                {
                    if (handles[i] != null && !handles[i].IsCompleted) { allDone = false; break; }
                }
                if (allDone) break;
                System.Threading.Thread.Sleep(40);
            }

            for (int i = 0; i < ports.Length; i++)
            {
                if (clients[i] != null)
                {
                    try
                    {
                        if (handles[i] != null && handles[i].IsCompleted && clients[i].Connected)
                        {
                            open.Add(ports[i]);
                        }
                    }
                    catch
                    {
                    }
                    try { clients[i].Close(); }
                    catch { }
                }
            }
            return open;
        }

        public static int ResolvePrintPort(string rawHost, out string cleanHost)
        {
            int explicitPort;
            ParseHostAndOptionalPort(rawHost, out cleanHost, out explicitPort);
            if (string.IsNullOrEmpty(cleanHost))
                throw new InvalidOperationException("Vui lòng nhập địa chỉ IP máy in.");
            if (explicitPort > 0) return explicitPort;

            lock (DetectedPortCache)
            {
                int cached;
                if (DetectedPortCache.TryGetValue(cleanHost, out cached) && cached > 0)
                {
                    return cached;
                }
            }

            var open = ScanOpenPorts(cleanHost, CandidatePrintPorts, 1500);
            if (open.Count > 0)
            {
                lock (DetectedPortCache) { DetectedPortCache[cleanHost] = open[0]; }
                return open[0];
            }
            return 9100;
        }

        public static void PrintBatch(LabelTemplate template, List<PrintJobItem> items, PrintTransportSettings settings)
        {
            if (template == null) throw new ArgumentNullException("template");
            if (items == null || items.Count == 0) throw new InvalidOperationException("Chưa chọn dòng dữ liệu nào để in.");
            if (settings == null) settings = new PrintTransportSettings();

            string mode = settings.Mode ?? "WindowsDriver";
            if (string.Equals(mode, "WindowsRawZpl", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty((settings.PrinterName ?? "").Trim()))
                    throw new InvalidOperationException("Vui lòng chọn máy in ZPL trong danh sách máy in Windows.");
                string zpl = ZplCommandBuilder.BuildBatchZpl(template, items, settings.Dpi, settings.VerticalOffsetMm, settings.Darkness, settings.PrintSpeed);
                byte[] bytes = Encoding.ASCII.GetBytes(zpl);
                SendRawToWindowsPrinter(settings.PrinterName.Trim(), bytes, "WMS Label ZPL");
            }
            else if (string.Equals(mode, "TcpZpl", StringComparison.OrdinalIgnoreCase))
            {
                string host;
                int port = ResolvePrintPort(settings.TcpHost, out host);
                string zpl = ZplCommandBuilder.BuildBatchZpl(template, items, settings.Dpi, settings.VerticalOffsetMm, settings.Darkness, settings.PrintSpeed);
                byte[] bytes = Encoding.ASCII.GetBytes(zpl);
                try
                {
                    SendRawToTcp(host, port, bytes);
                }
                catch
                {
                    lock (DetectedPortCache) { DetectedPortCache.Remove(host); }
                    throw;
                }
            }
            else
            {
                if (string.IsNullOrEmpty((settings.PrinterName ?? "").Trim()))
                    throw new InvalidOperationException("Vui lòng chọn máy in Windows.");
                PrintViaWindowsDriver(template, items, settings);
            }
        }

        public static void SendRawToWindowsPrinter(string printerName, byte[] data, string docName)
        {
            IntPtr hPrinter;
            if (!OpenPrinter(printerName, out hPrinter, IntPtr.Zero))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Không thể mở máy in: " + printerName);
            }
            try
            {
                var di = new DOC_INFO_1
                {
                    pDocName = string.IsNullOrEmpty(docName) ? "WMS ZPL" : docName,
                    pOutputFile = null,
                    pDataType = "RAW"
                };
                if (StartDocPrinter(hPrinter, 1, ref di) == 0)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "StartDocPrinter thất bại trên máy in: " + printerName);
                }
                try
                {
                    if (!StartPagePrinter(hPrinter))
                    {
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "StartPagePrinter thất bại trên máy in: " + printerName);
                    }
                    try
                    {
                        IntPtr pUnmanaged = Marshal.AllocHGlobal(data.Length);
                        try
                        {
                            Marshal.Copy(data, 0, pUnmanaged, data.Length);
                            int written;
                            if (!WritePrinter(hPrinter, pUnmanaged, data.Length, out written))
                            {
                                throw new Win32Exception(Marshal.GetLastWin32Error(), "WritePrinter thất bại trên máy in: " + printerName);
                            }
                            if (written != data.Length)
                            {
                                throw new IOException("Chỉ ghi được " + written + "/" + data.Length + " bytes tới máy in " + printerName);
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(pUnmanaged);
                        }
                    }
                    finally
                    {
                        EndPagePrinter(hPrinter);
                    }
                }
                finally
                {
                    EndDocPrinter(hPrinter);
                }
            }
            finally
            {
                ClosePrinter(hPrinter);
            }
        }

        public static void SendRawToTcp(string host, int port, byte[] data)
        {
            using (var client = new TcpClient())
            {
                var ar = client.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("Không thể kết nối tới máy in TCP " + host + ":" + port + " (hết thời gian chờ 5 giây).");
                }
                client.EndConnect(ar);
                using (var stream = client.GetStream())
                {
                    stream.WriteTimeout = 10000;
                    stream.Write(data, 0, data.Length);
                    stream.Flush();
                }
            }
        }

        public static string TestConnection(PrintTransportSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            string mode = settings.Mode ?? "WindowsDriver";

            if (string.Equals(mode, "TcpZpl", StringComparison.OrdinalIgnoreCase))
            {
                string host;
                int explicitPort;
                ParseHostAndOptionalPort(settings.TcpHost, out host, out explicitPort);
                if (string.IsNullOrEmpty(host))
                    throw new InvalidOperationException("Vui lòng nhập địa chỉ IP máy in.");

                var sw = System.Diagnostics.Stopwatch.StartNew();
                var openPorts = explicitPort > 0
                    ? ScanOpenPorts(host, new int[] { explicitPort }, 2500)
                    : ScanOpenPorts(host, CandidateAllPorts, 2500);
                sw.Stop();

                if (openPorts.Count == 0)
                {
                    lock (DetectedPortCache) { DetectedPortCache.Remove(host); }
                    throw new TimeoutException("Không tìm thấy cổng máy in mở nào trên IP " + host + " (đã tự dò 9100/9101/9000/9200/7000/4000/6101).");
                }

                int chosenPort = openPorts[0];
                for (int i = 0; i < CandidatePrintPorts.Length; i++)
                {
                    if (openPorts.Contains(CandidatePrintPorts[i]))
                    {
                        chosenPort = CandidatePrintPorts[i];
                        break;
                    }
                }
                lock (DetectedPortCache) { DetectedPortCache[host] = chosenPort; }
                settings.TcpPort = chosenPort;

                var portStrs = new List<string>();
                for (int i = 0; i < openPorts.Count; i++) portStrs.Add(openPorts[i].ToString(CultureInfo.InvariantCulture));

                string modelInfo = "";
                string hi = QueryTcpCommand(host, chosenPort, "~HI\r\n", 500);
                if (!string.IsNullOrEmpty(hi))
                {
                    string raw = hi.Trim('\x02', '\x03', '\r', '\n', ' ');
                    if (!string.IsNullOrEmpty(raw)) modelInfo = " | " + raw;
                }

                return "Kết nối thành công " + host + " (tự dò cổng in: " + chosenPort + " | cổng mở: " + string.Join(", ", portStrs.ToArray()) + " | " + sw.ElapsedMilliseconds + " ms)" + modelInfo;
            }
            else
            {
                string prn = (settings.PrinterName ?? "").Trim();
                if (string.IsNullOrEmpty(prn))
                    throw new InvalidOperationException("Vui lòng chọn máy in Windows.");

                IntPtr hPrinter;
                if (!OpenPrinter(prn, out hPrinter, IntPtr.Zero))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Không thể mở máy in Windows: " + prn);
                }
                ClosePrinter(hPrinter);
                return "Máy in Windows sẵn sàng: " + prn;
            }
        }

        private static string QueryTcpCommand(string host, int port, string command, int readTimeoutMs)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(2))) return "";
                    client.EndConnect(ar);
                    using (var stream = client.GetStream())
                    {
                        stream.WriteTimeout = 1500;
                        stream.ReadTimeout = readTimeoutMs;
                        byte[] data = Encoding.ASCII.GetBytes(command);
                        stream.Write(data, 0, data.Length);
                        stream.Flush();

                        System.Threading.Thread.Sleep(250);
                        var sb = new StringBuilder();
                        byte[] buf = new byte[4096];
                        int attempts = 0;
                        while (attempts < 4)
                        {
                            attempts++;
                            if (!stream.DataAvailable)
                            {
                                if (sb.Length > 0) break;
                                System.Threading.Thread.Sleep(150);
                                continue;
                            }
                            int n = stream.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            sb.Append(Encoding.ASCII.GetString(buf, 0, n));
                            System.Threading.Thread.Sleep(80);
                        }
                        return sb.ToString();
                    }
                }
            }
            catch
            {
                return "";
            }
        }

        private static void PrintViaWindowsDriver(LabelTemplate template, List<PrintJobItem> items, PrintTransportSettings settings)
        {
            var expanded = new List<PrintJobItem>();
            for (int i = 0; i < items.Count; i++)
            {
                int copies = items[i].Copies < 1 ? 1 : items[i].Copies;
                for (int c = 0; c < copies; c++)
                {
                    expanded.Add(items[i]);
                }
            }
            if (expanded.Count == 0) return;

            int pageIdx = 0;
            using (var doc = new PrintDocument())
            {
                doc.DocumentName = "WMS Label - " + (template.Name ?? "Tem");
                doc.PrinterSettings.PrinterName = settings.PrinterName.Trim();
                if (!doc.PrinterSettings.IsValid)
                {
                    throw new InvalidOperationException("Máy in không hợp lệ hoặc không sẵn sàng: " + settings.PrinterName);
                }

                int wHundredths = Math.Max(50, (int)Math.Round(template.WidthMm / 25.4 * 100.0));
                int hHundredths = Math.Max(50, (int)Math.Round(template.HeightMm / 25.4 * 100.0));
                doc.DefaultPageSettings.PaperSize = new PaperSize("WMSLabel", wHundredths, hHundredths);
                doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
                doc.OriginAtMargins = false;

                int dpi = settings.Dpi > 0 ? settings.Dpi : 203;
                float offsetYHundredths = (float)(settings.VerticalOffsetMm / 25.4 * 100.0);

                doc.PrintPage += delegate(object sender, PrintPageEventArgs e)
                {
                    var cur = expanded[pageIdx];
                    using (var bmp = LabelRenderer.RenderToBitmap(template, cur.Record, cur.SourceIndex, dpi, false))
                    {
                        var dest = new RectangleF(0f, offsetYHundredths, (float)(template.WidthMm / 25.4 * 100.0), (float)(template.HeightMm / 25.4 * 100.0));
                        e.Graphics.DrawImage(bmp, dest);
                    }
                    pageIdx++;
                    e.HasMorePages = pageIdx < expanded.Count;
                };

                doc.Print();
            }
        }
    }
}

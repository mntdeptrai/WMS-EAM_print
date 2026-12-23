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
            string cmd = RustPrintCore.BuildRfidZpl(config, rawPayload);
            if (!string.IsNullOrEmpty(cmd))
            {
                cmd = System.Text.RegularExpressions.Regex.Replace(
                    cmd,
                    @"\^RFW,H\^FD([0-9A-Fa-f]+)\^FS",
                    m =>
                    {
                        string hex = m.Groups[1].Value;
                        int bytes = Math.Max(2, hex.Length / 2);
                        return "^RFW,H,2," + bytes.ToString(CultureInfo.InvariantCulture) + ",1^FD" + hex + "^FS";
                    },
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (cmd.IndexOf("^RS", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    int retry = (config != null && config.RetryCount > 0) ? Math.Min(10, config.RetryCount) : 3;
                    string act = "N";
                    if (config != null && !string.IsNullOrEmpty(config.OnErrorAction))
                    {
                        if (config.OnErrorAction.Equals("Pause", StringComparison.OrdinalIgnoreCase)) act = "P";
                        else if (config.OnErrorAction.Equals("ErrorMode", StringComparison.OrdinalIgnoreCase)) act = "E";
                    }
                    cmd = "^RS8,,," + retry.ToString(CultureInfo.InvariantCulture) + "," + act + "\r\n" + cmd;
                }
            }
            return cmd;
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
                labelZpl = System.Text.RegularExpressions.Regex.Replace(labelZpl, @"\^PW\d+\r?\n?", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (printSpeed >= 1 && printSpeed <= 14 && labelZpl.StartsWith("^XA\r\n", StringComparison.Ordinal))
                {
                    labelZpl = "^XA\r\n^PR" + printSpeed.ToString(CultureInfo.InvariantCulture) + "\r\n" + labelZpl.Substring(5);
                }
                sb.Append(labelZpl);
            }
        }
    }

    public static class PrinterCommandBuilder
    {
        public static byte[] BuildBatchBytes(LabelTemplate template, List<PrintJobItem> items, PrintTransportSettings settings)
        {
            string lang = ((settings != null ? settings.CommandLanguage : null) ?? "ZPL").Trim().ToUpperInvariant();
            int dpi = settings != null && settings.Dpi > 0 ? settings.Dpi : 300;
            double offsetMm = settings != null ? settings.VerticalOffsetMm : 0.0;
            int darkness = settings != null ? settings.Darkness : 15;
            int speed = settings != null ? settings.PrintSpeed : 4;

            if (lang == "PPL")
            {
                return BuildPostekPplBatch(template, items, dpi, offsetMm, darkness, speed);
            }
            if (lang == "EZPL")
            {
                if (template.Rfid != null && template.Rfid.Enabled)
                {
                    string gzpl = ZplCommandBuilder.BuildBatchZpl(template, items, dpi, offsetMm, darkness, speed);
                    return Encoding.ASCII.GetBytes(gzpl);
                }
                return BuildGodexEzplBatch(template, items, dpi, offsetMm, darkness, speed);
            }
            if (lang == "TSPL")
            {
                return BuildTsplBatch(template, items, dpi, offsetMm, darkness, speed);
            }

            string zpl = ZplCommandBuilder.BuildBatchZpl(template, items, dpi, offsetMm, darkness, speed);
            return Encoding.ASCII.GetBytes(zpl);
        }

        private static byte[] BitmapToMonoBytes(Bitmap bmp, bool zeroIsBlack, out int bytesPerRow, out int height)
        {
            int width = bmp.Width;
            height = bmp.Height;
            bytesPerRow = (width + 7) / 8;
            byte[] data = new byte[bytesPerRow * height];
            if (zeroIsBlack)
            {
                for (int i = 0; i < data.Length; i++) data[i] = 0xFF;
            }

            var rect = new Rectangle(0, 0, width, height);
            BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = bd.Stride;
                int absStride = Math.Abs(stride);
                byte[] pixels = new byte[absStride * height];
                Marshal.Copy(bd.Scan0, pixels, 0, pixels.Length);
                for (int y = 0; y < height; y++)
                {
                    int rowOffset = y * absStride;
                    int outRow = y * bytesPerRow;
                    for (int x = 0; x < width; x++)
                    {
                        int p = rowOffset + x * 4;
                        int b = pixels[p];
                        int g = pixels[p + 1];
                        int r = pixels[p + 2];
                        int a = pixels[p + 3];
                        int lum = (r * 30 + g * 59 + b * 11) / 100;
                        bool isBlack = a >= 128 && lum < 170;
                        if (isBlack)
                        {
                            byte mask = (byte)(0x80 >> (x & 7));
                            if (zeroIsBlack)
                            {
                                data[outRow + (x >> 3)] = (byte)(data[outRow + (x >> 3)] & ~mask);
                            }
                            else
                            {
                                data[outRow + (x >> 3)] = (byte)(data[outRow + (x >> 3)] | mask);
                            }
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
            return data;
        }

        private static void WriteAscii(MemoryStream ms, string text)
        {
            byte[] b = Encoding.ASCII.GetBytes(text);
            ms.Write(b, 0, b.Length);
        }

        private static string ResolveRfidPayloadForPrinter(RfidEncodeConfig cfg, Dictionary<string, string> record, int recordIndex, out bool isUser, out bool isAscii, out int byteLen)
        {
            isUser = cfg != null && string.Equals(cfg.MemoryBank, "USER", StringComparison.OrdinalIgnoreCase);
            isAscii = cfg != null && string.Equals(cfg.PayloadEncoding, "ASCII", StringComparison.OrdinalIgnoreCase);
            byteLen = 0;
            if (cfg == null || !cfg.Enabled) return "";

            string raw = (TemplateResolver.Resolve(cfg.PayloadTemplate, record, recordIndex) ?? "").Trim();
            if (string.IsNullOrEmpty(raw))
                throw new InvalidOperationException("Dữ liệu RFID trống. Hãy kiểm tra trường RFID EPC trên dòng được chọn.");

            if (isAscii)
            {
                byteLen = raw.Length;
                return raw;
            }

            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == ' ' || c == '-' || c == ':') continue;
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) throw new InvalidOperationException("Dữ liệu RFID HEX không hợp lệ: " + raw);
                sb.Append(char.ToUpperInvariant(c));
            }
            while (sb.Length % 4 != 0) sb.Append('0');
            if (sb.Length == 0) throw new InvalidOperationException("Dữ liệu RFID HEX trống.");
            byteLen = sb.Length / 2;
            return sb.ToString();
        }

        private static byte[] BuildPostekPplBatch(LabelTemplate template, List<PrintJobItem> items, int dpi, double offsetMm, int darkness, int speed)
        {
            int widthDots = Math.Max(16, (int)Math.Round(LabelRenderer.MmToPx(template.WidthMm, dpi)));
            int heightDots = Math.Max(16, (int)Math.Round(LabelRenderer.MmToPx(template.HeightMm, dpi)));
            int offsetY = Math.Max(0, (int)Math.Round(LabelRenderer.MmToPx(offsetMm, dpi)));
            int gapDots = Math.Max(8, (int)Math.Round(LabelRenderer.MmToPx(2.0, dpi)));
            int hVal = Math.Max(1, Math.Min(20, (int)Math.Round(darkness * 20.0 / 30.0)));
            int sVal = Math.Max(1, Math.Min(8, speed));
            bool hasRfid = template.Rfid != null && template.Rfid.Enabled;

            using (var ms = new MemoryStream())
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    int copies = item.Copies < 1 ? 1 : item.Copies;
                    int loopCount = hasRfid ? copies : 1;
                    int batchW = hasRfid ? 1 : copies;

                    string rfidPayload = "";
                    bool isUser = false, isAscii = false;
                    int byteLen = 0;
                    if (hasRfid)
                    {
                        rfidPayload = ResolveRfidPayloadForPrinter(template.Rfid, item.Record, item.SourceIndex, out isUser, out isAscii, out byteLen);
                    }

                    using (var bmp = LabelRenderer.RenderToBitmap(template, item.Record, item.SourceIndex, dpi, false))
                    {
                        int bpr, h;
                        byte[] mono = BitmapToMonoBytes(bmp, true, out bpr, out h);
                        for (int c = 0; c < loopCount; c++)
                        {
                            WriteAscii(ms, "I8,1,001\r\n");
                            WriteAscii(ms, "N\r\n");
                            WriteAscii(ms, "ZT\r\n");
                            WriteAscii(ms, "q" + widthDots.ToString(CultureInfo.InvariantCulture) + "\r\n");
                            WriteAscii(ms, "Q" + heightDots.ToString(CultureInfo.InvariantCulture) + "," + gapDots.ToString(CultureInfo.InvariantCulture) + "\r\n");
                            WriteAscii(ms, "H" + hVal.ToString(CultureInfo.InvariantCulture) + "\r\n");
                            WriteAscii(ms, "S" + sVal.ToString(CultureInfo.InvariantCulture) + "\r\n");
                            if (hasRfid && !string.IsNullOrEmpty(rfidPayload))
                            {
                                int retry = template.Rfid.RetryCount > 0 ? Math.Min(10, template.Rfid.RetryCount) : 3;
                                int startBlock = template.Rfid.WordOffset > 0 ? template.Rfid.WordOffset : 1;
                                int fmt = isAscii ? 1 : 0;
                                int bank = isUser ? 3 : 1;
                                WriteAscii(ms, "RS0,0,0," + retry.ToString(CultureInfo.InvariantCulture) + ",0\r\n");
                                WriteAscii(ms, "RF1," + fmt.ToString(CultureInfo.InvariantCulture) + "," + startBlock.ToString(CultureInfo.InvariantCulture) + "," + byteLen.ToString(CultureInfo.InvariantCulture) + "," + bank.ToString(CultureInfo.InvariantCulture) + ",\"" + rfidPayload + "\"\r\n");
                            }
                            WriteAscii(ms, "GW0," + offsetY.ToString(CultureInfo.InvariantCulture) + "," + bpr.ToString(CultureInfo.InvariantCulture) + "," + h.ToString(CultureInfo.InvariantCulture));
                            ms.Write(mono, 0, mono.Length);
                            WriteAscii(ms, "\r\nW" + batchW.ToString(CultureInfo.InvariantCulture) + "\r\n");
                        }
                    }
                }
                return ms.ToArray();
            }
        }

        private static byte[] BuildGodexEzplBatch(LabelTemplate template, List<PrintJobItem> items, int dpi, double offsetMm, int darkness, int speed)
        {
            int wMm = Math.Max(15, (int)Math.Round(template.WidthMm));
            int hMm = Math.Max(10, (int)Math.Round(template.HeightMm));
            int offsetY = Math.Max(0, (int)Math.Round(LabelRenderer.MmToPx(offsetMm, dpi)));
            int hVal = Math.Max(1, Math.Min(19, (int)Math.Round(darkness * 19.0 / 30.0)));
            int sVal = Math.Max(2, Math.Min(8, speed));

            using (var ms = new MemoryStream())
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    int copies = item.Copies < 1 ? 1 : item.Copies;
                    using (var bmp = LabelRenderer.RenderToBitmap(template, item.Record, item.SourceIndex, dpi, false))
                    {
                        int bpr, h;
                        byte[] mono = BitmapToMonoBytes(bmp, false, out bpr, out h);
                        WriteAscii(ms, "^Q" + hMm.ToString(CultureInfo.InvariantCulture) + ",3\r\n");
                        WriteAscii(ms, "^W" + wMm.ToString(CultureInfo.InvariantCulture) + "\r\n");
                        WriteAscii(ms, "^H" + hVal.ToString(CultureInfo.InvariantCulture) + "\r\n");
                        WriteAscii(ms, "^S" + sVal.ToString(CultureInfo.InvariantCulture) + "\r\n");
                        WriteAscii(ms, "^P" + copies.ToString(CultureInfo.InvariantCulture) + "\r\n");
                        WriteAscii(ms, "^L\r\n");
                        WriteAscii(ms, "Q0," + offsetY.ToString(CultureInfo.InvariantCulture) + "," + bpr.ToString(CultureInfo.InvariantCulture) + "," + h.ToString(CultureInfo.InvariantCulture) + "\r\n");
                        ms.Write(mono, 0, mono.Length);
                        WriteAscii(ms, "\r\nE\r\n");
                    }
                }
                return ms.ToArray();
            }
        }

        private static byte[] BuildTsplBatch(LabelTemplate template, List<PrintJobItem> items, int dpi, double offsetMm, int darkness, int speed)
        {
            string wMm = template.WidthMm.ToString("0.#", CultureInfo.InvariantCulture);
            string hMm = template.HeightMm.ToString("0.#", CultureInfo.InvariantCulture);
            int offsetY = Math.Max(0, (int)Math.Round(LabelRenderer.MmToPx(offsetMm, dpi)));
            int dVal = Math.Max(1, Math.Min(15, (int)Math.Round(darkness * 15.0 / 30.0)));
            int sVal = Math.Max(1, Math.Min(14, speed));
            bool hasRfid = template.Rfid != null && template.Rfid.Enabled;

            using (var ms = new MemoryStream())
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    int copies = item.Copies < 1 ? 1 : item.Copies;
                    int loopCount = hasRfid ? copies : 1;
                    int batchPrint = hasRfid ? 1 : copies;

                    string rfidPayload = "";
                    bool isUser = false, isAscii = false;
                    int byteLen = 0;
                    if (hasRfid)
                    {
                        rfidPayload = ResolveRfidPayloadForPrinter(template.Rfid, item.Record, item.SourceIndex, out isUser, out isAscii, out byteLen);
                    }

                    using (var bmp = LabelRenderer.RenderToBitmap(template, item.Record, item.SourceIndex, dpi, false))
                    {
                        int bpr, h;
                        byte[] mono = BitmapToMonoBytes(bmp, true, out bpr, out h);
                        for (int c = 0; c < loopCount; c++)
                        {
                            WriteAscii(ms, "SIZE " + wMm + " mm," + hMm + " mm\r\n");
                            WriteAscii(ms, "GAP 2 mm,0 mm\r\n");
                            WriteAscii(ms, "DENSITY " + dVal.ToString(CultureInfo.InvariantCulture) + "\r\n");
                            WriteAscii(ms, "SPEED " + sVal.ToString(CultureInfo.InvariantCulture) + "\r\n");
                            WriteAscii(ms, "DIRECTION 1\r\n");
                            WriteAscii(ms, "CLS\r\n");
                            if (hasRfid && !string.IsNullOrEmpty(rfidPayload))
                            {
                                string fmt = isAscii ? "A" : "H";
                                string bank = isUser ? "USER" : "EPC";
                                int wordOff = Math.Max(0, template.Rfid.WordOffset);
                                WriteAscii(ms, "RFID WRITE,0," + fmt + "," + wordOff.ToString(CultureInfo.InvariantCulture) + "," + byteLen.ToString(CultureInfo.InvariantCulture) + "," + bank + ",\"" + rfidPayload + "\"\r\n");
                            }
                            WriteAscii(ms, "BITMAP 0," + offsetY.ToString(CultureInfo.InvariantCulture) + "," + bpr.ToString(CultureInfo.InvariantCulture) + "," + h.ToString(CultureInfo.InvariantCulture) + ",0,");
                            ms.Write(mono, 0, mono.Length);
                            WriteAscii(ms, "\r\nPRINT " + batchPrint.ToString(CultureInfo.InvariantCulture) + ",1\r\n");
                        }
                    }
                }
                return ms.ToArray();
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

        private static bool TryConnectSinglePort(string host, int port, int timeoutMs)
        {
            using (var client = new TcpClient())
            {
                try
                {
                    var ar = client.BeginConnect(host, port, null, null);
                    if (ar.AsyncWaitHandle.WaitOne(timeoutMs) && client.Connected)
                    {
                        client.EndConnect(ar);
                        return true;
                    }
                }
                catch
                {
                }
            }
            return false;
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

            if (TryConnectSinglePort(cleanHost, 9100, 1800))
            {
                lock (DetectedPortCache) { DetectedPortCache[cleanHost] = 9100; }
                return 9100;
            }

            var fallbackPorts = new int[] { 9101, 4000, 6101, 9000 };
            var open = ScanOpenPorts(cleanHost, fallbackPorts, 1500);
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
                    throw new InvalidOperationException("Vui lòng chọn máy in trong danh sách máy in Windows.");
                byte[] bytes = PrinterCommandBuilder.BuildBatchBytes(template, items, settings);
                SendRawToWindowsPrinter(settings.PrinterName.Trim(), bytes, "WMS Label RAW");
            }
            else if (string.Equals(mode, "TcpZpl", StringComparison.OrdinalIgnoreCase))
            {
                string host;
                int port = ResolvePrintPort(settings.TcpHost, out host);
                byte[] bytes = PrinterCommandBuilder.BuildBatchBytes(template, items, settings);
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
                if (template.Rfid != null && template.Rfid.Enabled)
                {
                    byte[] bytes = PrinterCommandBuilder.BuildBatchBytes(template, items, settings);
                    SendRawToWindowsPrinter(settings.PrinterName.Trim(), bytes, "WMS Label RFID");
                }
                else
                {
                    PrintViaWindowsDriver(template, items, settings);
                }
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
                var openPorts = new List<int>();
                if (explicitPort > 0)
                {
                    if (TryConnectSinglePort(host, explicitPort, 2500)) openPorts.Add(explicitPort);
                }
                else if (TryConnectSinglePort(host, 9100, 2500))
                {
                    openPorts.Add(9100);
                }
                else
                {
                    openPorts = ScanOpenPorts(host, new int[] { 9101, 9000, 9200, 7000, 4000, 6101 }, 2000);
                }
                sw.Stop();

                if (openPorts.Count == 0)
                {
                    lock (DetectedPortCache) { DetectedPortCache.Remove(host); }
                    throw new TimeoutException("Không tìm thấy cổng máy in mở nào trên IP " + host + " (đã thử cổng 9100 và các cổng phụ).");
                }

                int chosenPort = openPorts[0];
                lock (DetectedPortCache) { DetectedPortCache[host] = chosenPort; }
                settings.TcpPort = chosenPort;

                string lang = ((settings.CommandLanguage ?? "ZPL").Trim()).ToUpperInvariant();
                string modelInfo = "";
                if (lang == "ZPL")
                {
                    string hi = QueryTcpCommand(host, chosenPort, "~HI\r\n", 500);
                    if (!string.IsNullOrEmpty(hi))
                    {
                        string raw = hi.Trim('\x02', '\x03', '\r', '\n', ' ');
                        if (!string.IsNullOrEmpty(raw)) modelInfo = " | " + raw;
                    }
                }

                return "Kết nối thành công " + host + ":" + chosenPort + " (" + lang + " | " + sw.ElapsedMilliseconds + " ms)" + modelInfo;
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

        public static string SendCalibration(PrintTransportSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            string lang = ((settings.CommandLanguage ?? "ZPL").Trim()).ToUpperInvariant();
            string cmd;
            if (lang == "PPL") cmd = "^ee\r\n";
            else if (lang == "EZPL") cmd = "~S,SENSOR\r\n";
            else if (lang == "TSPL") cmd = "GAPDETECT\r\n";
            else
            {
                lang = "ZPL";
                cmd = "~JC\r\n";
            }

            byte[] data = Encoding.ASCII.GetBytes(cmd);
            string mode = settings.Mode ?? "WindowsDriver";
            if (string.Equals(mode, "TcpZpl", StringComparison.OrdinalIgnoreCase))
            {
                string host;
                int explicitPort;
                ParseHostAndOptionalPort(settings.TcpHost, out host, out explicitPort);
                if (string.IsNullOrEmpty(host))
                    throw new InvalidOperationException("Vui lòng nhập địa chỉ IP máy in.");
                int port = explicitPort > 0 ? explicitPort : (settings.TcpPort > 0 ? settings.TcpPort : 9100);
                SendRawToTcp(host, port, data);
                return "Đã gửi lệnh Calibration (" + lang + ": " + cmd.Trim() + ") tới " + host + ":" + port;
            }
            else
            {
                string prn = (settings.PrinterName ?? "").Trim();
                if (string.IsNullOrEmpty(prn))
                    throw new InvalidOperationException("Vui lòng chọn máy in Windows.");
                SendRawToWindowsPrinter(prn, data, "WMS Calibration");
                return "Đã gửi lệnh Calibration (" + lang + ": " + cmd.Trim() + ") qua driver tới " + prn;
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

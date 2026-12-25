using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml.Serialization;

namespace WmsNative
{
    public class LabelElement
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public string Text { get; set; }
        public string FontFamily { get; set; }
        public float FontSize { get; set; }
        public bool Bold { get; set; }
        public bool Italic { get; set; }
        public bool Underline { get; set; }
        public bool WrapText { get; set; }
        public string Align { get; set; }
        public bool ShowHri { get; set; }
        public float BorderWidth { get; set; }
        public string ImagePath { get; set; }

        public LabelElement()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            Kind = "Text";
            FontFamily = "Arial";
            FontSize = 9f;
            Align = "Left";
            ShowHri = true;
            BorderWidth = 0.4f;
            Text = "";
            ImagePath = "";
        }

        public LabelElement Clone()
        {
            return new LabelElement
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Kind = Kind,
                X = X,
                Y = Y,
                Width = Width,
                Height = Height,
                Text = Text,
                FontFamily = FontFamily,
                FontSize = FontSize,
                Bold = Bold,
                Italic = Italic,
                Underline = Underline,
                WrapText = WrapText,
                Align = Align,
                ShowHri = ShowHri,
                BorderWidth = BorderWidth,
                ImagePath = ImagePath
            };
        }
    }

    public class RfidEncodeConfig
    {
        public bool Enabled { get; set; }
        public string PayloadTemplate { get; set; }
        public string MemoryBank { get; set; }
        public string PayloadEncoding { get; set; }
        public int WordOffset { get; set; }
        public int ReadWritePositionDots { get; set; }
        public int VoidOnErrorLengthDots { get; set; }
        public int RetryCount { get; set; }
        public string OnErrorAction { get; set; }
        public string AccessPassword { get; set; }
        public bool LockAfterWrite { get; set; }

        public RfidEncodeConfig()
        {
            Enabled = false;
            PayloadTemplate = "{{rfid_epc}}";
            MemoryBank = "EPC";
            PayloadEncoding = "HEX";
            WordOffset = 0;
            ReadWritePositionDots = 0;
            VoidOnErrorLengthDots = 0;
            RetryCount = 3;
            OnErrorAction = "None";
            AccessPassword = "";
            LockAfterWrite = false;
        }
    }

    public class LabelTemplate
    {
        public string Name { get; set; }
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public List<LabelElement> Elements { get; set; }
        public RfidEncodeConfig Rfid { get; set; }

        public LabelTemplate()
        {
            Name = "Mẫu mặc định";
            WidthMm = 50.0;
            HeightMm = 30.0;
            Elements = new List<LabelElement>();
            Rfid = new RfidEncodeConfig();
        }
    }

    public class PrintTransportSettings
    {
        public string Mode { get; set; }
        public string CommandLanguage { get; set; }
        public string PrinterName { get; set; }
        public string TcpHost { get; set; }
        public int TcpPort { get; set; }
        public int Dpi { get; set; }
        public double VerticalOffsetMm { get; set; }
        public int Darkness { get; set; }
        public int PrintSpeed { get; set; }
        public string LastTemplateName { get; set; }

        public PrintTransportSettings()
        {
            Mode = "WindowsDriver";
            CommandLanguage = "ZPL";
            PrinterName = "";
            TcpHost = "192.168.1.100";
            TcpPort = 9100;
            Dpi = 300;
            VerticalOffsetMm = 0.0;
            Darkness = 15;
            PrintSpeed = 4;
            LastTemplateName = "";
        }
    }

    public static class LabelTemplateStore
    {
        private static JavaScriptSerializer Serializer
        {
            get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
        }

        public static string TemplatesDirectory
        {
            get
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "label_templates");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string SettingsFilePath
        {
            get
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "label_print_settings.json");
            }
        }

        public static PrintTransportSettings LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                    var cfg = Serializer.Deserialize<PrintTransportSettings>(json);
                    if (cfg != null)
                    {
                        if (cfg.Dpi <= 0) cfg.Dpi = 203;
                        if (cfg.TcpPort <= 0) cfg.TcpPort = 9100;
                        if (cfg.Darkness < 1 || cfg.Darkness > 30) cfg.Darkness = 15;
                        if (cfg.PrintSpeed < 1 || cfg.PrintSpeed > 14) cfg.PrintSpeed = 4;
                        return cfg;
                    }
                }
            }
            catch
            {
            }
            return new PrintTransportSettings();
        }

        public static void SaveSettings(PrintTransportSettings settings)
        {
            if (settings == null) return;
            try
            {
                string json = Serializer.Serialize(settings);
                File.WriteAllText(SettingsFilePath, json, Encoding.UTF8);
            }
            catch
            {
            }
        }

        public static List<LabelTemplate> LoadAllTemplates()
        {
            var list = new List<LabelTemplate>();
            string dir = TemplatesDirectory;
            string[] files = Directory.GetFiles(dir, "*.json");
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    string json = File.ReadAllText(files[i], Encoding.UTF8);
                    var tpl = Serializer.Deserialize<LabelTemplate>(json);
                    if (tpl != null && !string.IsNullOrEmpty(tpl.Name))
                    {
                        if (tpl.Elements == null) tpl.Elements = new List<LabelElement>();
                        if (tpl.Rfid == null) tpl.Rfid = new RfidEncodeConfig();
                        if (tpl.WidthMm <= 5) tpl.WidthMm = 50;
                        if (tpl.HeightMm <= 5) tpl.HeightMm = 30;
                        list.Add(tpl);
                    }
                }
                catch
                {
                }
            }

            if (list.Count == 0)
            {
                var defaults = CreateBuiltInPresets();
                for (int i = 0; i < defaults.Count; i++)
                {
                    SaveTemplate(defaults[i]);
                    list.Add(defaults[i]);
                }
            }

            list.Sort(delegate(LabelTemplate a, LabelTemplate b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        public static void SaveTemplate(LabelTemplate tpl)
        {
            if (tpl == null) return;
            if (string.IsNullOrEmpty(tpl.Name)) tpl.Name = "Mau_tem";
            string safe = SanitizeFileName(tpl.Name);
            string path = Path.Combine(TemplatesDirectory, safe + ".json");
            string json = Serializer.Serialize(tpl);
            File.WriteAllText(path, json, Encoding.UTF8);
        }

        public static bool DeleteTemplate(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string safe = SanitizeFileName(name);
            string path = Path.Combine(TemplatesDirectory, safe + ".json");
            if (File.Exists(path))
            {
                File.Delete(path);
                return true;
            }
            return false;
        }

        public static void ExportTemplateToFile(LabelTemplate tpl, string filePath)
        {
            if (tpl == null) throw new ArgumentNullException("tpl");
            if (string.IsNullOrEmpty(filePath)) throw new ArgumentNullException("filePath");
            string ext = (Path.GetExtension(filePath) ?? "").ToLowerInvariant();
            if (ext == ".xml")
            {
                var xs = new XmlSerializer(typeof(LabelTemplate));
                using (var sw = new StreamWriter(filePath, false, Encoding.UTF8))
                {
                    xs.Serialize(sw, tpl);
                }
                return;
            }
            string json = Serializer.Serialize(tpl);
            File.WriteAllText(filePath, json, Encoding.UTF8);
        }

        public static LabelTemplate ImportTemplateFromFile(string filePath, int fallbackDpi)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("Không tìm thấy tệp mẫu tem.", filePath);

            string ext = (Path.GetExtension(filePath) ?? "").ToLowerInvariant();
            string raw = File.ReadAllText(filePath, Encoding.UTF8);
            string trimmed = (raw ?? "").TrimStart();
            LabelTemplate tpl;

            if (ext == ".xml" || trimmed.StartsWith("<", StringComparison.Ordinal))
            {
                var xs = new XmlSerializer(typeof(LabelTemplate));
                using (var sr = new StringReader(raw))
                {
                    tpl = xs.Deserialize(sr) as LabelTemplate;
                }
            }
            else if (ext == ".zpl" || ext == ".prn" || trimmed.IndexOf("^XA", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                tpl = ParseZplToTemplate(raw, Path.GetFileNameWithoutExtension(filePath), fallbackDpi > 0 ? fallbackDpi : 203);
            }
            else
            {
                tpl = Serializer.Deserialize<LabelTemplate>(raw);
            }

            if (tpl == null || tpl.Elements == null)
                throw new InvalidOperationException("Tệp không phải là mẫu tem hợp lệ.");

            if (string.IsNullOrEmpty((tpl.Name ?? "").Trim()))
            {
                tpl.Name = Path.GetFileNameWithoutExtension(filePath);
            }
            tpl.Name = tpl.Name.Trim();
            if (tpl.Rfid == null) tpl.Rfid = new RfidEncodeConfig();
            if (tpl.WidthMm < 15.0) tpl.WidthMm = 50.0;
            if (tpl.HeightMm < 10.0) tpl.HeightMm = 30.0;
            for (int i = 0; i < tpl.Elements.Count; i++)
            {
                var el = tpl.Elements[i];
                if (el == null) continue;
                if (string.IsNullOrEmpty(el.Id)) el.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
                if (string.IsNullOrEmpty(el.Kind)) el.Kind = "Text";
                if (string.IsNullOrEmpty(el.FontFamily)) el.FontFamily = "Arial";
                if (el.FontSize <= 0f) el.FontSize = 8.5f;
                if (el.Width < 2.0) el.Width = 10.0;
                if (el.Height < 2.0) el.Height = 5.0;
            }
            return tpl;
        }

        private static LabelTemplate ParseZplToTemplate(string zpl, string name, int dpi)
        {
            var tpl = new LabelTemplate
            {
                Name = string.IsNullOrEmpty(name) ? "Mau_ZPL" : name,
                WidthMm = 50.0,
                HeightMm = 30.0,
                Elements = new List<LabelElement>(),
                Rfid = new RfidEncodeConfig()
            };
            double dotsPerMm = dpi / 25.4;

            var pwM = Regex.Match(zpl, @"\^PW(\d+)", RegexOptions.IgnoreCase);
            if (pwM.Success)
            {
                int dots;
                if (int.TryParse(pwM.Groups[1].Value, out dots) && dots > 30)
                    tpl.WidthMm = Math.Max(15.0, Math.Min(200.0, Math.Round(dots / dotsPerMm, 1)));
            }
            var llM = Regex.Match(zpl, @"\^LL(\d+)", RegexOptions.IgnoreCase);
            if (llM.Success)
            {
                int dots;
                if (int.TryParse(llM.Groups[1].Value, out dots) && dots > 30)
                    tpl.HeightMm = Math.Max(10.0, Math.Min(200.0, Math.Round(dots / dotsPerMm, 1)));
            }

            var rfidM = Regex.Match(zpl, @"\^RFW[^\^]*\^FD([^\^]*)\^FS", RegexOptions.IgnoreCase);
            if (rfidM.Success)
            {
                tpl.Rfid.Enabled = true;
                string payload = rfidM.Groups[1].Value.Trim();
                tpl.Rfid.PayloadTemplate = string.IsNullOrEmpty(payload) ? "{{rfid_epc}}" : payload;
            }

            var fields = Regex.Matches(zpl, @"\^FO(\d+),(\d+)(.*?)\^FS", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            for (int i = 0; i < fields.Count; i++)
            {
                int fx, fy;
                if (!int.TryParse(fields[i].Groups[1].Value, out fx)) fx = 0;
                if (!int.TryParse(fields[i].Groups[2].Value, out fy)) fy = 0;
                string body = fields[i].Groups[3].Value;
                double xMm = Math.Max(0.0, Math.Round(fx / dotsPerMm, 1));
                double yMm = Math.Max(0.0, Math.Round(fy / dotsPerMm, 1));

                var gbM = Regex.Match(body, @"\^GB(\d+),(\d+),(\d+)", RegexOptions.IgnoreCase);
                if (gbM.Success)
                {
                    int gw = int.Parse(gbM.Groups[1].Value);
                    int gh = int.Parse(gbM.Groups[2].Value);
                    int gt = int.Parse(gbM.Groups[3].Value);
                    bool isLine = gh <= Math.Max(4, gt * 2);
                    tpl.Elements.Add(new LabelElement
                    {
                        Kind = isLine ? "Line" : "Rect",
                        X = xMm,
                        Y = yMm,
                        Width = Math.Max(3.0, Math.Round(gw / dotsPerMm, 1)),
                        Height = Math.Max(2.0, Math.Round(gh / dotsPerMm, 1)),
                        BorderWidth = (float)Math.Max(0.2, Math.Round(gt / dotsPerMm, 1))
                    });
                    continue;
                }

                var fdM = Regex.Match(body, @"\^FD(.*)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (!fdM.Success) continue;
                string txt = fdM.Groups[1].Value.Trim();

                if (Regex.IsMatch(body, @"\^B[C3]", RegexOptions.IgnoreCase))
                {
                    double hMm = 10.0;
                    var bhM = Regex.Match(body, @"\^B[C3][NRIB]?,(\d+)", RegexOptions.IgnoreCase);
                    if (bhM.Success)
                    {
                        int bh;
                        if (int.TryParse(bhM.Groups[1].Value, out bh) && bh > 10) hMm = Math.Max(5.0, Math.Round(bh / dotsPerMm, 1));
                    }
                    tpl.Elements.Add(new LabelElement
                    {
                        Kind = "Barcode",
                        X = xMm,
                        Y = yMm,
                        Width = Math.Max(15.0, Math.Min(tpl.WidthMm - xMm, 40.0)),
                        Height = hMm,
                        Text = txt,
                        ShowHri = true
                    });
                }
                else if (Regex.IsMatch(body, @"\^BQ", RegexOptions.IgnoreCase))
                {
                    if (txt.Length > 3 && txt[2] == ',') txt = txt.Substring(3);
                    tpl.Elements.Add(new LabelElement
                    {
                        Kind = "QrCode",
                        X = xMm,
                        Y = yMm,
                        Width = 16.0,
                        Height = 16.0,
                        Text = txt
                    });
                }
                else
                {
                    float fontPt = 8.5f;
                    var faM = Regex.Match(body, @"\^A[0-9A-Z][NRIB]?,(\d+)", RegexOptions.IgnoreCase);
                    if (faM.Success)
                    {
                        int fh;
                        if (int.TryParse(faM.Groups[1].Value, out fh) && fh > 6)
                            fontPt = (float)Math.Max(5.0, Math.Min(48.0, Math.Round(fh * 72.0 / dpi, 1)));
                    }
                    double hMm = Math.Max(4.0, Math.Round(fontPt * 0.5, 1));
                    tpl.Elements.Add(new LabelElement
                    {
                        Kind = "Text",
                        X = xMm,
                        Y = yMm,
                        Width = Math.Max(10.0, tpl.WidthMm - xMm - 1.0),
                        Height = hMm,
                        Text = txt,
                        FontSize = fontPt
                    });
                }
            }
            return tpl;
        }

        private static string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j]) { bad = true; break; }
                }
                sb.Append(bad ? '_' : c);
            }
            string res = sb.ToString().Trim();
            return string.IsNullOrEmpty(res) ? "template" : res;
        }

        public static List<LabelTemplate> CreateBuiltInPresets()
        {
            var list = new List<LabelTemplate>();

            var prod = new LabelTemplate
            {
                Name = "Tem sản phẩm 50x30mm",
                WidthMm = 50.0,
                HeightMm = 30.0,
                Rfid = new RfidEncodeConfig { Enabled = false, PayloadTemplate = "{{rfid_epc}}" },
                Elements = new List<LabelElement>
                {
                    new LabelElement { Kind = "Text", X = 2.0, Y = 1.5, Width = 46.0, Height = 6.5, Text = "{{name}}", FontSize = 8.5f, Bold = true, Align = "Center" },
                    new LabelElement { Kind = "Barcode", X = 3.0, Y = 8.5, Width = 44.0, Height = 12.5, Text = "{{sku}}", FontSize = 7.5f, ShowHri = true, Align = "Center" },
                    new LabelElement { Kind = "Text", X = 2.0, Y = 22.0, Width = 24.0, Height = 5.5, Text = "ĐVT: {{unit}}", FontSize = 7.5f, Bold = false, Align = "Left" },
                    new LabelElement { Kind = "Text", X = 26.0, Y = 22.0, Width = 22.0, Height = 5.5, Text = "{{retail_price}} đ", FontSize = 8.5f, Bold = true, Align = "Right" }
                }
            };
            list.Add(prod);

            var rfid = new LabelTemplate
            {
                Name = "Tem RFID EPC 70x30mm",
                WidthMm = 70.0,
                HeightMm = 30.0,
                Rfid = new RfidEncodeConfig { Enabled = true, PayloadTemplate = "{{rfid_epc}}", MemoryBank = "EPC", PayloadEncoding = "HEX", RetryCount = 3, OnErrorAction = "None" },
                Elements = new List<LabelElement>
                {
                    new LabelElement { Kind = "Text", X = 2.5, Y = 1.5, Width = 47.0, Height = 6.0, Text = "{{name}}", FontSize = 9.0f, Bold = true, Align = "Left" },
                    new LabelElement { Kind = "Text", X = 2.5, Y = 8.0, Width = 47.0, Height = 5.0, Text = "SKU: {{sku}}", FontSize = 8.0f, Bold = false, Align = "Left" },
                    new LabelElement { Kind = "Barcode", X = 2.5, Y = 13.5, Width = 47.0, Height = 10.5, Text = "{{sku}}", FontSize = 7.0f, ShowHri = false, Align = "Left" },
                    new LabelElement { Kind = "Text", X = 2.5, Y = 24.5, Width = 65.0, Height = 4.0, Text = "EPC: {{rfid_epc}}", FontSize = 6.5f, Bold = false, Align = "Left" },
                    new LabelElement { Kind = "QrCode", X = 51.5, Y = 2.0, Width = 16.5, Height = 16.5, Text = "{{rfid_epc}}" },
                    new LabelElement { Kind = "Text", X = 51.5, Y = 19.0, Width = 16.5, Height = 4.5, Text = "RFID UHF", FontSize = 6.5f, Bold = true, Align = "Center" }
                }
            };
            list.Add(rfid);

            var price = new LabelTemplate
            {
                Name = "Tem giá bán 40x25mm",
                WidthMm = 40.0,
                HeightMm = 25.0,
                Rfid = new RfidEncodeConfig { Enabled = false },
                Elements = new List<LabelElement>
                {
                    new LabelElement { Kind = "Text", X = 1.5, Y = 1.5, Width = 37.0, Height = 5.5, Text = "{{name}}", FontSize = 8.0f, Bold = true, Align = "Center" },
                    new LabelElement { Kind = "Text", X = 1.5, Y = 7.5, Width = 37.0, Height = 6.5, Text = "{{retail_price}} VNĐ", FontSize = 10.5f, Bold = true, Align = "Center" },
                    new LabelElement { Kind = "Barcode", X = 2.5, Y = 14.5, Width = 35.0, Height = 9.0, Text = "{{barcode}}", FontSize = 6.5f, ShowHri = true, Align = "Center" }
                }
            };
            list.Add(price);

            return list;
        }
    }

    public static class TemplateResolver
    {
        public static string Resolve(string template, Dictionary<string, string> record, int index)
        {
            return RustPrintCore.ResolveTemplate(template, record, index);
        }
    }

    public static class Code128Encoder
    {
        public static bool[] Encode(string text)
        {
            return RustPrintCore.EncodeCode128(text);
        }
    }

    public static class LabelRenderer
    {
        public static double MmToPx(double mm, double dpi)
        {
            return mm * dpi / 25.4;
        }

        public static double PxToMm(double px, double dpi)
        {
            return px * 25.4 / dpi;
        }

        public static Bitmap RenderToBitmap(LabelTemplate template, Dictionary<string, string> record, int recordIndex, int dpi, bool isPreview)
        {
            int widthPx = Math.Max(16, (int)Math.Round(MmToPx(template.WidthMm, dpi)));
            int heightPx = Math.Max(16, (int)Math.Round(MmToPx(template.HeightMm, dpi)));
            var bmp = new Bitmap(widthPx, heightPx, PixelFormat.Format32bppArgb);
            bmp.SetResolution(dpi, dpi);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                RenderOntoGraphics(g, template, record, recordIndex, dpi, 0f, 0f, isPreview);
            }
            return bmp;
        }

        public static void RenderOntoGraphics(Graphics g, LabelTemplate template, Dictionary<string, string> record, int recordIndex, double dpi, float offsetX, float offsetY, bool isPreview)
        {
            g.SmoothingMode = isPreview ? SmoothingMode.AntiAlias : SmoothingMode.None;
            g.TextRenderingHint = isPreview ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.SingleBitPerPixelGridFit;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;

            if (template == null || template.Elements == null) return;

            for (int i = 0; i < template.Elements.Count; i++)
            {
                var el = template.Elements[i];
                float x = offsetX + (float)MmToPx(el.X, dpi);
                float y = offsetY + (float)MmToPx(el.Y, dpi);
                float w = Math.Max(2f, (float)MmToPx(el.Width, dpi));
                float h = Math.Max(2f, (float)MmToPx(el.Height, dpi));
                var rect = new RectangleF(x, y, w, h);

                string resolved = TemplateResolver.Resolve(el.Text, record, recordIndex);
                if (string.IsNullOrEmpty(resolved) && isPreview && !string.IsNullOrEmpty(el.Text))
                {
                    resolved = el.Text;
                }

                string kind = (el.Kind ?? "Text").Trim();
                if (string.Equals(kind, "Text", StringComparison.OrdinalIgnoreCase))
                {
                    DrawTextElement(g, el, resolved, rect, dpi);
                }
                else if (string.Equals(kind, "Barcode", StringComparison.OrdinalIgnoreCase))
                {
                    DrawBarcodeElement(g, el, resolved, rect, dpi);
                }
                else if (string.Equals(kind, "QrCode", StringComparison.OrdinalIgnoreCase))
                {
                    DrawQrElement(g, resolved, rect);
                }
                else if (string.Equals(kind, "Image", StringComparison.OrdinalIgnoreCase))
                {
                    DrawImageElement(g, el, rect);
                }
                else if (string.Equals(kind, "Rect", StringComparison.OrdinalIgnoreCase))
                {
                    float penW = Math.Max(1f, (float)MmToPx(el.BorderWidth > 0 ? el.BorderWidth : 0.4, dpi));
                    using (var pen = new Pen(Color.Black, penW))
                    {
                        g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                    }
                }
                else if (string.Equals(kind, "Line", StringComparison.OrdinalIgnoreCase))
                {
                    float penW = Math.Max(1f, (float)MmToPx(el.BorderWidth > 0 ? el.BorderWidth : 0.4, dpi));
                    using (var pen = new Pen(Color.Black, penW))
                    {
                        float midY = rect.Y + rect.Height / 2f;
                        g.DrawLine(pen, rect.X, midY, rect.Right, midY);
                    }
                }
            }
        }

        private static Font CreateSafeFont(string family, float sizePx, FontStyle style)
        {
            string fam = string.IsNullOrEmpty(family) ? "Arial" : family;
            float sz = Math.Max(4f, sizePx);
            try { return new Font(fam, sz, style, GraphicsUnit.Pixel); }
            catch
            {
                try { return new Font(fam, sz, FontStyle.Regular, GraphicsUnit.Pixel); }
                catch { return new Font("Arial", sz, style, GraphicsUnit.Pixel); }
            }
        }

        private static void DrawTextElement(Graphics g, LabelElement el, string text, RectangleF rect, double dpi)
        {
            if (string.IsNullOrEmpty(text)) return;
            float fontPt = el.FontSize > 2f ? el.FontSize : 8f;
            float fontPx = (float)(fontPt * dpi / 72.0);
            FontStyle style = FontStyle.Regular;
            if (el.Bold) style |= FontStyle.Bold;
            if (el.Italic) style |= FontStyle.Italic;
            if (el.Underline) style |= FontStyle.Underline;

            using (var font = CreateSafeFont(el.FontFamily, fontPx, style))
            using (var sf = new StringFormat())
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                if (!el.WrapText) sf.FormatFlags |= StringFormatFlags.NoWrap;
                if (string.Equals(el.Align, "Center", StringComparison.OrdinalIgnoreCase))
                    sf.Alignment = StringAlignment.Center;
                else if (string.Equals(el.Align, "Right", StringComparison.OrdinalIgnoreCase))
                    sf.Alignment = StringAlignment.Far;
                else
                    sf.Alignment = StringAlignment.Near;

                g.DrawString(text, font, Brushes.Black, rect, sf);
            }
        }

        private static void DrawBarcodeElement(Graphics g, LabelElement el, string text, RectangleF rect, double dpi)
        {
            if (string.IsNullOrEmpty(text)) return;
            bool[] modules = Code128Encoder.Encode(text);
            if (modules.Length == 0) return;

            float hriHeight = 0f;
            float fontPx = 0f;
            if (el.ShowHri)
            {
                float fontPt = el.FontSize > 2f ? el.FontSize : 7f;
                fontPx = (float)(fontPt * dpi / 72.0);
                hriHeight = Math.Min(rect.Height * 0.35f, fontPx * 1.35f);
            }

            float barsHeight = Math.Max(4f, rect.Height - hriHeight);
            float modW = rect.Width / modules.Length;

            int i = 0;
            while (i < modules.Length)
            {
                if (!modules[i]) { i++; continue; }
                int start = i;
                while (i < modules.Length && modules[i]) i++;
                float bx = rect.X + start * modW;
                float bw = (i - start) * modW;
                g.FillRectangle(Brushes.Black, bx, rect.Y, Math.Max(1f, bw), barsHeight);
            }

            if (el.ShowHri && hriHeight > 2f)
            {
                FontStyle hriStyle = FontStyle.Regular;
                if (el.Bold) hriStyle |= FontStyle.Bold;
                if (el.Italic) hriStyle |= FontStyle.Italic;
                using (var font = CreateSafeFont(el.FontFamily, fontPx, hriStyle))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                {
                    var textRect = new RectangleF(rect.X, rect.Y + barsHeight, rect.Width, hriHeight);
                    g.DrawString(text, font, Brushes.Black, textRect, sf);
                }
            }
        }

        private static void DrawQrElement(Graphics g, string text, RectangleF rect)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                int side = Math.Max(24, (int)Math.Round(Math.Min(rect.Width, rect.Height)));
                using (var qr = QrCodeRenderer.RenderQrBitmap(text, side))
                {
                    if (qr != null)
                    {
                        float x = rect.X + (rect.Width - side) / 2f;
                        float y = rect.Y + (rect.Height - side) / 2f;
                        g.DrawImage(qr, x, y, side, side);
                    }
                }
            }
            catch
            {
            }
        }

        private static void DrawImageElement(Graphics g, LabelElement el, RectangleF rect)
        {
            string path = el.ImagePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                string fallback = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logo.png");
                if (File.Exists(fallback)) path = fallback;
            }
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                using (var pen = new Pen(Color.Gray, 1f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                }
                return;
            }
            try
            {
                using (var img = Image.FromFile(path))
                {
                    float scale = Math.Min(rect.Width / img.Width, rect.Height / img.Height);
                    float dw = img.Width * scale;
                    float dh = img.Height * scale;
                    float dx = rect.X + (rect.Width - dw) / 2f;
                    float dy = rect.Y + (rect.Height - dh) / 2f;
                    g.DrawImage(img, dx, dy, dw, dh);
                }
            }
            catch
            {
            }
        }
    }
}

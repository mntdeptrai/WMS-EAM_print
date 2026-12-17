using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace WmsNative
{
    public class LabelDesignerCanvas : Control
    {
        private LabelTemplate _template;
        private Dictionary<string, string> _previewRecord;
        private int _previewIndex;
        private LabelElement _selected;

        private bool _dragging;
        private int _resizeMode;
        private bool _dragDirty;
        private Point _dragStart;
        private double _origX;
        private double _origY;
        private double _origW;
        private double _origH;
        private double _pxPerMm = 6.0;
        private float _paperLeft;
        private float _paperTop;
        private float _paperW;
        private float _paperH;

        private static readonly Dictionary<string, Bitmap> ImageCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Bitmap> QrCache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
        private static readonly Dictionary<string, bool[]> Code128Cache = new Dictionary<string, bool[]>(StringComparer.Ordinal);
        private static string _cachedRustVersion;

        public event EventHandler SelectedElementChanged;
        public event EventHandler TemplateChanged;

        public LabelDesignerCanvas()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);
            DoubleBuffered = true;
            BackColor = Color.FromArgb(241, 245, 249);
            TabStop = true;
        }

        public LabelTemplate Template
        {
            get { return _template; }
            set
            {
                _template = value;
                _selected = null;
                Invalidate();
                RaiseSelectedChanged();
            }
        }

        public LabelElement SelectedElement
        {
            get { return _selected; }
            set
            {
                if (_selected != value)
                {
                    _selected = value;
                    Invalidate();
                    RaiseSelectedChanged();
                }
            }
        }

        public void SetPreviewRecord(Dictionary<string, string> record, int index)
        {
            _previewRecord = record;
            _previewIndex = index;
            Invalidate();
        }

        public void RefreshCanvas()
        {
            Invalidate();
        }

        private void ComputeLayout()
        {
            if (_template == null) return;
            double vw = Math.Max(120.0, ClientSize.Width);
            double vh = Math.Max(100.0, ClientSize.Height);
            double availW = Math.Max(60.0, vw - 48.0);
            double availH = Math.Max(60.0, vh - 56.0);

            double sx = availW / Math.Max(10.0, _template.WidthMm);
            double sy = availH / Math.Max(10.0, _template.HeightMm);
            _pxPerMm = Math.Min(sx, sy);
            if (_pxPerMm > 14.0) _pxPerMm = 14.0;
            if (_pxPerMm < 1.5) _pxPerMm = 1.5;

            _paperW = (float)(_template.WidthMm * _pxPerMm);
            _paperH = (float)(_template.HeightMm * _pxPerMm);
            _paperLeft = (float)((vw - _paperW) / 2.0);
            _paperTop = (float)(18.0 + (availH - _paperH) / 2.0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            if (_template == null || ClientSize.Width < 20 || ClientSize.Height < 20) return;

            ComputeLayout();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            var paperRect = new RectangleF(_paperLeft, _paperTop, _paperW, _paperH);
            g.FillRectangle(Brushes.White, paperRect);

            using (var gridPen = new Pen(Color.FromArgb(236, 240, 245), 1f))
            {
                for (double mm = 5.0; mm < _template.WidthMm; mm += 5.0)
                {
                    float gx = _paperLeft + (float)(mm * _pxPerMm);
                    g.DrawLine(gridPen, gx, _paperTop, gx, _paperTop + _paperH);
                }
                for (double mm = 5.0; mm < _template.HeightMm; mm += 5.0)
                {
                    float gy = _paperTop + (float)(mm * _pxPerMm);
                    g.DrawLine(gridPen, _paperLeft, gy, _paperLeft + _paperW, gy);
                }
            }

            var clipState = g.Save();
            g.SetClip(paperRect);
            if (_template.Elements != null)
            {
                for (int i = 0; i < _template.Elements.Count; i++)
                {
                    DrawElement(g, _template.Elements[i]);
                }
            }
            g.Restore(clipState);

            using (var borderPen = new Pen(Color.FromArgb(148, 163, 184), 1f))
            {
                g.DrawRectangle(borderPen, _paperLeft, _paperTop, _paperW, _paperH);
            }

            string info = string.Format("GDI+ 60FPS  |  {0:0.#} × {1:0.#} mm  |  Core: {2}", _template.WidthMm, _template.HeightMm, SafeRustVersion());
            if (_template.Rfid != null && _template.Rfid.Enabled)
            {
                info += "  |  RFID: " + _template.Rfid.MemoryBank + " (" + _template.Rfid.PayloadEncoding + ")";
            }
            using (var statusFont = new Font("Segoe UI", 8.5f, FontStyle.Regular))
            using (var statusBrush = new SolidBrush(Color.FromArgb(100, 116, 139)))
            {
                g.DrawString(info, statusFont, statusBrush, _paperLeft, _paperTop + _paperH + 8f);
            }
        }

        private void DrawElement(Graphics g, LabelElement el)
        {
            float x = _paperLeft + (float)(el.X * _pxPerMm);
            float y = _paperTop + (float)(el.Y * _pxPerMm);
            float w = Math.Max(4f, (float)(el.Width * _pxPerMm));
            float h = Math.Max(4f, (float)(el.Height * _pxPerMm));
            var rect = new RectangleF(x, y, w, h);

            string resolved = TemplateResolver.Resolve(el.Text, _previewRecord, _previewIndex);
            if (string.IsNullOrEmpty(resolved) && !string.IsNullOrEmpty(el.Text))
            {
                resolved = el.Text;
            }

            string kind = (el.Kind ?? "Text").Trim();
            if (string.Equals(kind, "Text", StringComparison.OrdinalIgnoreCase))
            {
                DrawText(g, el, resolved, rect);
            }
            else if (string.Equals(kind, "Barcode", StringComparison.OrdinalIgnoreCase))
            {
                DrawBarcode(g, el, resolved, rect);
            }
            else if (string.Equals(kind, "QrCode", StringComparison.OrdinalIgnoreCase))
            {
                DrawQr(g, resolved, rect);
            }
            else if (string.Equals(kind, "Image", StringComparison.OrdinalIgnoreCase))
            {
                DrawImage(g, el, rect);
            }
            else if (string.Equals(kind, "Rect", StringComparison.OrdinalIgnoreCase))
            {
                float penW = Math.Max(1f, (float)((el.BorderWidth > 0 ? el.BorderWidth : 0.4) * _pxPerMm));
                using (var pen = new Pen(Color.Black, penW))
                {
                    g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                }
            }
            else if (string.Equals(kind, "Line", StringComparison.OrdinalIgnoreCase))
            {
                float penW = Math.Max(1f, (float)((el.BorderWidth > 0 ? el.BorderWidth : 0.4) * _pxPerMm));
                using (var pen = new Pen(Color.Black, penW))
                {
                    float midY = rect.Y + rect.Height / 2f;
                    g.DrawLine(pen, rect.X, midY, rect.Right, midY);
                }
            }

            if (el == _selected)
            {
                using (var selPen = new Pen(Theme.Accent, 1.5f) { DashPattern = new float[] { 4f, 2f } })
                {
                    g.DrawRectangle(selPen, x, y, w, h);
                }
                float visR = Math.Min(x + w, _paperLeft + _paperW - 4.5f);
                float visB = Math.Min(y + h, _paperTop + _paperH - 4.5f);
                float midX = x + Math.Max(4f, (visR - x) / 2f);
                float midY = y + Math.Max(4f, (visB - y) / 2f);
                float visL = Math.Max(_paperLeft + 4.5f, x);

                DrawHandle(g, visR, visB);
                DrawHandle(g, midX, visB);
                DrawHandle(g, visR, midY);
                DrawHandle(g, visL, midY);
            }
            else
            {
                using (var guidePen = new Pen(Color.FromArgb(65, 100, 116, 139), 0.8f) { DashPattern = new float[] { 2f, 2f } })
                {
                    g.DrawRectangle(guidePen, x, y, w, h);
                }
            }
        }

        private static void DrawHandle(Graphics g, float cx, float cy)
        {
            var r = new RectangleF(cx - 4.5f, cy - 4.5f, 9f, 9f);
            using (var br = new SolidBrush(Theme.Accent))
            {
                g.FillRectangle(br, r);
            }
            g.DrawRectangle(Pens.White, r.X, r.Y, r.Width, r.Height);
        }

        private static Font CreateSafeFont(string family, float sizePx, FontStyle style)
        {
            string fam = string.IsNullOrEmpty(family) ? "Arial" : family;
            float sz = Math.Max(5f, sizePx);
            try { return new Font(fam, sz, style, GraphicsUnit.Pixel); }
            catch
            {
                try { return new Font(fam, sz, FontStyle.Regular, GraphicsUnit.Pixel); }
                catch { return new Font("Arial", sz, style, GraphicsUnit.Pixel); }
            }
        }

        private void DrawText(Graphics g, LabelElement el, string text, RectangleF rect)
        {
            if (string.IsNullOrEmpty(text)) return;
            float fontPx = (float)((el.FontSize > 2f ? el.FontSize : 8.5f) * (_pxPerMm * 25.4 / 72.0));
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
                if (string.Equals(el.Align, "Center", StringComparison.OrdinalIgnoreCase)) sf.Alignment = StringAlignment.Center;
                else if (string.Equals(el.Align, "Right", StringComparison.OrdinalIgnoreCase)) sf.Alignment = StringAlignment.Far;
                else sf.Alignment = StringAlignment.Near;
                g.DrawString(text, font, Brushes.Black, rect, sf);
            }
        }

        private void DrawBarcode(Graphics g, LabelElement el, string text, RectangleF rect)
        {
            if (string.IsNullOrEmpty(text)) return;
            bool[] modules;
            if (!Code128Cache.TryGetValue(text, out modules))
            {
                modules = Code128Encoder.Encode(text);
                if (Code128Cache.Count > 128) Code128Cache.Clear();
                Code128Cache[text] = modules;
            }
            if (modules == null || modules.Length == 0) return;

            float hriH = 0f;
            float fontPx = 0f;
            if (el.ShowHri)
            {
                fontPx = (float)((el.FontSize > 2f ? el.FontSize : 7f) * (_pxPerMm * 25.4 / 72.0));
                hriH = Math.Min(rect.Height * 0.35f, fontPx * 1.35f);
            }
            float barH = Math.Max(4f, rect.Height - hriH);
            float modW = rect.Width / modules.Length;

            int i = 0;
            while (i < modules.Length)
            {
                if (!modules[i]) { i++; continue; }
                int start = i;
                while (i < modules.Length && modules[i]) i++;
                float bx = rect.X + start * modW;
                float bw = Math.Max(0.8f, (i - start) * modW);
                g.FillRectangle(Brushes.Black, bx, rect.Y, bw, barH);
            }

            if (el.ShowHri && hriH > 2f)
            {
                FontStyle style = FontStyle.Regular;
                if (el.Bold) style |= FontStyle.Bold;
                if (el.Italic) style |= FontStyle.Italic;
                using (var font = CreateSafeFont(el.FontFamily, fontPx, style))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                {
                    g.DrawString(text, font, Brushes.Black, new RectangleF(rect.X, rect.Y + barH, rect.Width, hriH), sf);
                }
            }
        }

        private static void DrawQr(Graphics g, string text, RectangleF rect)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                Bitmap qr;
                if (!QrCache.TryGetValue(text, out qr))
                {
                    qr = QrCodeRenderer.RenderQrBitmap(text, 160);
                    if (qr != null)
                    {
                        if (QrCache.Count > 64)
                        {
                            foreach (var kv in QrCache) kv.Value.Dispose();
                            QrCache.Clear();
                        }
                        QrCache[text] = qr;
                    }
                }
                if (qr != null)
                {
                    float side = Math.Min(rect.Width, rect.Height);
                    float ox = rect.X + (rect.Width - side) / 2f;
                    float oy = rect.Y + (rect.Height - side) / 2f;
                    var prev = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImage(qr, ox, oy, side, side);
                    g.InterpolationMode = prev;
                }
            }
            catch
            {
            }
        }

        private static void DrawImage(Graphics g, LabelElement el, RectangleF rect)
        {
            string path = el.ImagePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                string fallback = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logo.png");
                if (File.Exists(fallback)) path = fallback;
            }
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                using (var p = new Pen(Color.Gray, 1f) { DashPattern = new float[] { 3f, 2f } })
                {
                    g.DrawRectangle(p, rect.X, rect.Y, rect.Width, rect.Height);
                }
                return;
            }
            try
            {
                Bitmap bmp;
                if (!ImageCache.TryGetValue(path, out bmp))
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var raw = Image.FromStream(fs))
                    {
                        bmp = new Bitmap(raw);
                    }
                    if (ImageCache.Count > 32)
                    {
                        foreach (var kv in ImageCache) kv.Value.Dispose();
                        ImageCache.Clear();
                    }
                    ImageCache[path] = bmp;
                }
                float ratio = Math.Min(rect.Width / bmp.Width, rect.Height / bmp.Height);
                float dw = bmp.Width * ratio;
                float dh = bmp.Height * ratio;
                g.DrawImage(bmp, rect.X + (rect.Width - dw) / 2f, rect.Y + (rect.Height - dh) / 2f, dw, dh);
            }
            catch
            {
                g.DrawRectangle(Pens.Gray, rect.X, rect.Y, rect.Width, rect.Height);
            }
        }

        private int HitTestResizeHandle(Point pt, LabelElement el)
        {
            if (el == null) return 0;
            float x = _paperLeft + (float)(el.X * _pxPerMm);
            float y = _paperTop + (float)(el.Y * _pxPerMm);
            float w = Math.Max(4f, (float)(el.Width * _pxPerMm));
            float h = Math.Max(4f, (float)(el.Height * _pxPerMm));
            float visR = Math.Min(x + w, _paperLeft + _paperW - 4.5f);
            float visB = Math.Min(y + h, _paperTop + _paperH - 4.5f);
            float midX = x + Math.Max(4f, (visR - x) / 2f);
            float midY = y + Math.Max(4f, (visB - y) / 2f);
            float visL = Math.Max(_paperLeft + 4.5f, x);

            if (Math.Abs(pt.X - visR) <= 9f && Math.Abs(pt.Y - visB) <= 9f) return 1;
            if (Math.Abs(pt.X - midX) <= 10f && Math.Abs(pt.Y - visB) <= 9f) return 2;
            if (Math.Abs(pt.X - visR) <= 9f && Math.Abs(pt.Y - midY) <= 10f) return 3;
            if (Math.Abs(pt.X - visL) <= 9f && Math.Abs(pt.Y - midY) <= 10f) return 4;
            return 0;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (_template == null) return;
            ComputeLayout();

            if (_selected != null)
            {
                int handleMode = HitTestResizeHandle(e.Location, _selected);
                if (handleMode > 0)
                {
                    _resizeMode = handleMode;
                    _dragging = false;
                    _dragDirty = false;
                    _dragStart = e.Location;
                    _origX = _selected.X;
                    _origY = _selected.Y;
                    _origW = Math.Min(_selected.Width, Math.Max(3.0, _template.WidthMm - _selected.X));
                    _origH = Math.Min(_selected.Height, Math.Max(2.0, _template.HeightMm - _selected.Y));
                    Capture = true;
                    return;
                }
            }

            LabelElement hit = null;
            if (_template.Elements != null)
            {
                for (int i = _template.Elements.Count - 1; i >= 0; i--)
                {
                    var el = _template.Elements[i];
                    var r = new RectangleF(
                        _paperLeft + (float)(el.X * _pxPerMm) - 3f,
                        _paperTop + (float)(el.Y * _pxPerMm) - 3f,
                        Math.Max(4f, (float)(el.Width * _pxPerMm)) + 6f,
                        Math.Max(4f, (float)(el.Height * _pxPerMm)) + 6f);
                    if (r.Contains(e.Location))
                    {
                        hit = el;
                        break;
                    }
                }
            }

            _selected = hit;
            RaiseSelectedChanged();

            if (_selected != null)
            {
                _dragging = true;
                _resizeMode = 0;
                _dragDirty = false;
                _dragStart = e.Location;
                _origX = _selected.X;
                _origY = _selected.Y;
                Capture = true;
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_template == null) return;

            if (_resizeMode > 0 && _selected != null)
            {
                double dxMm = (e.X - _dragStart.X) / _pxPerMm;
                double dyMm = (e.Y - _dragStart.Y) / _pxPerMm;
                double newX = _selected.X;
                double newW = _selected.Width;
                double newH = _selected.Height;
                if (_resizeMode == 4)
                {
                    double rightEdge = _origX + _origW;
                    newX = Math.Max(0.0, Math.Min(rightEdge - 3.0, RoundHalf(_origX + dxMm)));
                    newW = Math.Max(3.0, RoundHalf(rightEdge - newX));
                }
                else
                {
                    if (_resizeMode == 1 || _resizeMode == 3)
                    {
                        newW = Math.Max(3.0, Math.Min(_template.WidthMm - _selected.X, RoundHalf(_origW + dxMm)));
                    }
                    if (_resizeMode == 1 || _resizeMode == 2)
                    {
                        newH = Math.Max(2.0, Math.Min(_template.HeightMm - _selected.Y, RoundHalf(_origH + dyMm)));
                    }
                }
                if (newX == _selected.X && newW == _selected.Width && newH == _selected.Height) return;
                _selected.X = newX;
                _selected.Width = newW;
                _selected.Height = newH;
                _dragDirty = true;
                Invalidate();
                return;
            }

            if (_dragging && _selected != null)
            {
                double dxMm = (e.X - _dragStart.X) / _pxPerMm;
                double dyMm = (e.Y - _dragStart.Y) / _pxPerMm;
                double nx = Math.Max(0.0, Math.Min(Math.Max(0.0, _template.WidthMm - _selected.Width), RoundHalf(_origX + dxMm)));
                double ny = Math.Max(0.0, Math.Min(Math.Max(0.0, _template.HeightMm - _selected.Height), RoundHalf(_origY + dyMm)));
                if (nx == _selected.X && ny == _selected.Y) return;
                _selected.X = nx;
                _selected.Y = ny;
                _dragDirty = true;
                Invalidate();
                return;
            }

            if (_selected != null)
            {
                int handleMode = HitTestResizeHandle(e.Location, _selected);
                if (handleMode == 1) { Cursor = Cursors.SizeNWSE; return; }
                if (handleMode == 2) { Cursor = Cursors.SizeNS; return; }
                if (handleMode == 3 || handleMode == 4) { Cursor = Cursors.SizeWE; return; }
            }
            Cursor = Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging || _resizeMode > 0)
            {
                bool wasDirty = _dragDirty;
                _dragging = false;
                _resizeMode = 0;
                _dragDirty = false;
                Capture = false;
                if (wasDirty && TemplateChanged != null)
                {
                    TemplateChanged(this, EventArgs.Empty);
                }
            }
        }

        private void MoveSelected(double dx, double dy)
        {
            if (_template == null || _selected == null) return;
            double nx = _selected.X;
            double ny = _selected.Y;
            if (dx != 0.0)
            {
                nx = Math.Max(0.0, Math.Min(Math.Max(0.0, _template.WidthMm - _selected.Width), RoundHalf(_selected.X + dx)));
            }
            if (dy != 0.0)
            {
                ny = Math.Max(0.0, Math.Min(Math.Max(0.0, _template.HeightMm - _selected.Height), RoundHalf(_selected.Y + dy)));
            }
            if (nx == _selected.X && ny == _selected.Y) return;
            _selected.X = nx;
            _selected.Y = ny;
            Invalidate();
            if (TemplateChanged != null) TemplateChanged(this, EventArgs.Empty);
        }

        private void DeleteSelected()
        {
            if (_template == null || _selected == null) return;
            _template.Elements.Remove(_selected);
            _selected = null;
            RaiseSelectedChanged();
            Invalidate();
            if (TemplateChanged != null) TemplateChanged(this, EventArgs.Empty);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_template != null && _selected != null)
            {
                Keys keyCode = keyData & Keys.KeyCode;
                bool shift = (keyData & Keys.Shift) != 0;
                double step = shift ? 2.0 : 0.5;
                if (keyCode == Keys.Left) { MoveSelected(-step, 0); return true; }
                if (keyCode == Keys.Right) { MoveSelected(step, 0); return true; }
                if (keyCode == Keys.Up) { MoveSelected(0, -step); return true; }
                if (keyCode == Keys.Down) { MoveSelected(0, step); return true; }
                if (keyCode == Keys.Delete) { DeleteSelected(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static string SafeRustVersion()
        {
            if (_cachedRustVersion != null) return _cachedRustVersion;
            try { _cachedRustVersion = RustPrintCore.GetVersion(); }
            catch { _cachedRustVersion = "sidelax-core"; }
            return _cachedRustVersion;
        }

        private static double RoundHalf(double val)
        {
            return Math.Round(val * 2.0, MidpointRounding.AwayFromZero) / 2.0;
        }

        private void RaiseSelectedChanged()
        {
            if (SelectedElementChanged != null) SelectedElementChanged(this, EventArgs.Empty);
        }
    }
}

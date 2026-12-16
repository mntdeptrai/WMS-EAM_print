using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace WmsNative
{
    public class ChartItem
    {
        public string Label { get; set; }
        public string SubLabel { get; set; }
        public double Value { get; set; }
        public Color Color { get; set; }
        public string Extra { get; set; }

        public ChartItem()
        {
            Label = string.Empty;
            SubLabel = string.Empty;
            Value = 0.0;
            Color = Theme.Accent;
            Extra = string.Empty;
        }

        public ChartItem(string label, double value, Color color, string subLabel = "", string extra = "")
        {
            Label = label ?? string.Empty;
            Value = value;
            Color = color;
            SubLabel = subLabel ?? string.Empty;
            Extra = extra ?? string.Empty;
        }
    }

    public static class ChartPalette
    {
        public static readonly Color Blue = Color.FromArgb(37, 99, 235);
        public static readonly Color Teal = Color.FromArgb(13, 148, 136);
        public static readonly Color Emerald = Color.FromArgb(16, 185, 129);
        public static readonly Color Amber = Color.FromArgb(245, 158, 11);
        public static readonly Color Purple = Color.FromArgb(139, 92, 246);
        public static readonly Color Rose = Color.FromArgb(244, 63, 94);
        public static readonly Color Indigo = Color.FromArgb(99, 102, 241);
        public static readonly Color Cyan = Color.FromArgb(6, 182, 212);
        public static readonly Color Orange = Color.FromArgb(234, 88, 12);
        public static readonly Color Slate = Color.FromArgb(100, 116, 139);

        public static Color Get(int index)
        {
            Color[] colors = new Color[] { Blue, Emerald, Amber, Purple, Teal, Rose, Indigo, Cyan, Orange, Slate };
            return colors[Math.Abs(index) % colors.Length];
        }
    }

    public class DonutChart : Control
    {
        private List<ChartItem> _items = new List<ChartItem>();
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string CenterText { get; set; }
        public string CenterSubText { get; set; }

        public DonutChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Title = "Cơ cấu theo vị trí ô cất";
            Subtitle = "Tỷ lệ phân bổ hàng hóa trong kho";
            CenterText = "0";
            CenterSubText = "TỔNG TỒN";
            BackColor = Theme.Surface;
        }

        public void SetData(List<ChartItem> items, string centerText = null, string centerSub = null)
        {
            _items = items ?? new List<ChartItem>();
            if (centerText != null) CenterText = centerText;
            if (centerSub != null) CenterSubText = centerSub;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);

            var outerRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Gfx.Round(outerRect, 12f))
            {
                using (var bgBrush = new SolidBrush(Theme.Surface)) g.FillPath(bgBrush, path);
                using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
            }

            using (var titleBrush = new SolidBrush(Theme.Ink))
            using (var mutedBrush = new SolidBrush(Theme.Muted))
            {
                g.DrawString(Title, Theme.Heading, titleBrush, new PointF(24f, 16f));
                g.DrawString(Subtitle, Theme.Caption, mutedBrush, new PointF(24f, 44f));
            }

            float topY = 78f;
            float chartAreaWidth = Math.Min(Width * 0.44f, Height - topY - 24f);
            float donutX = 24f + (chartAreaWidth / 2f);
            float donutY = topY + (Height - topY - 24f) / 2f;
            float outerR = chartAreaWidth * 0.44f;
            float innerR = outerR * 0.62f;

            double total = 0.0;
            for (int i = 0; i < _items.Count; i++) total += Math.Max(0.0, _items[i].Value);

            if (total <= 0.0001 || outerR <= 10f)
            {
                float midR = (outerR + innerR) / 2f;
                float thick = Math.Max(4f, outerR - innerR);
                using (var pen = new Pen(Theme.Hairline, thick))
                {
                    g.DrawEllipse(pen, donutX - midR, donutY - midR, midR * 2f, midR * 2f);
                }
                using (var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var mutedBrush = new SolidBrush(Theme.Muted))
                {
                    g.DrawString("Trống", Theme.BodyStrong, mutedBrush, new PointF(donutX, donutY), sfCenter);
                }
            }
            else
            {
                float midR = (outerR + innerR) / 2f;
                float thick = outerR - innerR;
                float startAngle = -90f;

                for (int i = 0; i < _items.Count; i++)
                {
                    var item = _items[i];
                    if (item.Value <= 0) continue;
                    float sweep = (float)(item.Value / total * 360.0);
                    if (sweep < 0.5f) continue;

                    using (var pen = new Pen(item.Color, thick))
                    {
                        pen.StartCap = LineCap.Flat;
                        pen.EndCap = LineCap.Flat;
                        g.DrawArc(pen, donutX - midR, donutY - midR, midR * 2f, midR * 2f, startAngle, sweep);
                    }
                    startAngle += sweep;
                }

                using (var sfNum = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far })
                using (var sfSub = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
                using (var inkBrush = new SolidBrush(Theme.Ink))
                using (var mutedBrush = new SolidBrush(Theme.Muted))
                {
                    g.DrawString(CenterText, Theme.Title, inkBrush, new PointF(donutX, donutY - 2f), sfNum);
                    g.DrawString(CenterSubText, Theme.Caption, mutedBrush, new PointF(donutX, donutY + 8f), sfSub);
                }
            }

            float legendX = Math.Max(donutX + outerR + 28f, Width * 0.44f);
            float legendY = topY + 6f;
            float maxLegendW = Width - legendX - 24f;

            if (maxLegendW > 60f)
            {
                int maxDisplay = Math.Min(_items.Count, 6);
                float itemH = (Height - topY - 24f) / Math.Max(1, maxDisplay);
                if (itemH > 48f) itemH = 48f;
                if (itemH < 38f) itemH = 38f;

                using (var inkBrush = new SolidBrush(Theme.Ink))
                using (var mutedBrush = new SolidBrush(Theme.Muted))
                using (var sfText = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    for (int i = 0; i < maxDisplay; i++)
                    {
                        var item = _items[i];
                        float rowY = legendY + (i * itemH);

                        using (var b = new SolidBrush(item.Color))
                        {
                            g.FillEllipse(b, legendX, rowY + 6f, 9f, 9f);
                        }

                        g.DrawString(item.Label, Theme.BodyStrong, inkBrush, new RectangleF(legendX + 16f, rowY, maxLegendW - 18f, 22f), sfText);

                        double pct = total > 0 ? (item.Value / total * 100.0) : 0.0;
                        string numPart = !string.IsNullOrEmpty(item.Extra) ? item.Extra : item.Value.ToString();
                        string valText = string.Format(CultureInfo.InvariantCulture, "{0}  ·  {1:0.0}%", numPart, pct);
                        g.DrawString(valText, Theme.Small, mutedBrush, new RectangleF(legendX + 16f, rowY + 21f, maxLegendW - 18f, 19f), sfText);
                    }
                }
            }
        }
    }

    public class ScrollPanel : Panel
    {
        public ScrollPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            AutoScroll = true;
        }

        protected override Point ScrollToControl(Control activeControl)
        {
            return this.AutoScrollPosition;
        }
    }

    public class HorizontalBarChart : Control
    {
        private List<ChartItem> _items = new List<ChartItem>();
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string EmptyText { get; set; }
        public int MaxItems { get; set; }
        public bool ShowHeader { get; set; }
        public bool InlineValueLabel { get; set; }
        public Func<ChartItem, string> ValueFormatter { get; set; }

        public HorizontalBarChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Title = "Top sản phẩm tồn kho";
            Subtitle = "Mặt hàng có số lượng tồn nhiều nhất";
            MaxItems = 5;
            ShowHeader = true;
            InlineValueLabel = false;
            BackColor = Theme.Surface;
        }

        public void SetData(List<ChartItem> items)
        {
            _items = items ?? new List<ChartItem>();
            Invalidate();
        }

        public static string FormatCompactVn(double v)
        {
            double abs = Math.Abs(v);
            if (abs >= 1000000000.0) return (v / 1000000000.0).ToString("0.##", CultureInfo.InvariantCulture) + " tỷ";
            if (abs >= 1000000.0) return (v / 1000000.0).ToString("0.#", CultureInfo.InvariantCulture) + " tr";
            if (abs >= 1000.0) return (v / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " k";
            return v.ToString("0", CultureInfo.InvariantCulture);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);

            if (ShowHeader)
            {
                var outerRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                using (var path = Gfx.Round(outerRect, 12f))
                {
                    using (var bgBrush = new SolidBrush(Theme.Surface)) g.FillPath(bgBrush, path);
                    using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
                }

                using (var titleBrush = new SolidBrush(Theme.Ink))
                using (var mutedBrush = new SolidBrush(Theme.Muted))
                {
                    g.DrawString(Title, Theme.Heading, titleBrush, new PointF(24f, 16f));
                    if (!string.IsNullOrEmpty(Subtitle))
                    {
                        g.DrawString(Subtitle, Theme.Caption, mutedBrush, new PointF(24f, 44f));
                    }
                }
            }
            else
            {
                using (var bgBrush = new SolidBrush(BackColor))
                {
                    g.FillRectangle(bgBrush, ClientRectangle);
                }
            }

            float topY = ShowHeader ? (string.IsNullOrEmpty(Subtitle) ? 54f : 78f) : 6f;
            int cap = MaxItems > 0 ? MaxItems : 5;
            int count = Math.Min(_items.Count, cap);
            if (count == 0)
            {
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var mutedBrush = new SolidBrush(Theme.Muted))
                {
                    string et = !string.IsNullOrEmpty(EmptyText) ? EmptyText : "Chưa có số liệu tồn kho";
                    g.DrawString(et, Theme.Body, mutedBrush, new RectangleF(0, topY, Width, Height - topY), sf);
                }
                return;
            }

            double maxVal = 1.0;
            for (int i = 0; i < count; i++) if (_items[i].Value > maxVal) maxVal = _items[i].Value;

            float padX = ShowHeader ? 24f : 6f;
            float availHeight = Height - topY - (ShowHeader ? 16f : 6f);
            float rowHeight = availHeight / count;
            if (rowHeight > 56f) rowHeight = 56f;
            if (rowHeight < 28f) rowHeight = 28f;

            float labelX = padX;
            float valRight = Width - padX;
            bool compact = rowHeight < 42f;
            Font titleFont = compact ? Theme.Small : Theme.Body;
            Font valFont = compact ? Theme.Small : Theme.BodyStrong;
            float barH = compact ? 10f : 12f;

            for (int i = 0; i < count; i++)
            {
                var item = _items[i];
                float cy = topY + (i * rowHeight);

                string title = item.Label;

                string valStr;
                if (ValueFormatter != null)
                {
                    valStr = ValueFormatter(item);
                }
                else
                {
                    valStr = string.Format(CultureInfo.InvariantCulture, "{0}", item.Value);
                    if (!string.IsNullOrEmpty(item.Extra)) valStr = string.Format("{0} • {1}", valStr, item.Extra);
                }

                var valSize = g.MeasureString(valStr, valFont);

                if (InlineValueLabel)
                {
                    float maxTitleW = (Width - padX * 2f);
                    using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    using (var b = new SolidBrush(Theme.Ink))
                    {
                        g.DrawString(title, titleFont, b, new RectangleF(labelX, cy, maxTitleW, compact ? 18f : 22f), sf);
                    }

                    float barY = cy + (compact ? 17f : 22f);
                    float maxBarW = Math.Max(40f, (Width - padX * 2f) - valSize.Width - 12f);
                    float fillW = (float)(item.Value / maxVal * maxBarW);
                    if (fillW < 6f && item.Value > 0) fillW = 6f;
                    if (fillW > maxBarW) fillW = maxBarW;

                    var fillRect = new RectangleF(labelX, barY, fillW, barH);
                    using (var fillPath = Gfx.Round(fillRect, 3f))
                    using (var fillBrush = new SolidBrush(item.Color))
                    {
                        g.FillPath(fillBrush, fillPath);
                    }

                    using (var valBrush = new SolidBrush(Theme.Muted))
                    {
                        g.DrawString(valStr, valFont, valBrush, new PointF(labelX + fillW + 6f, barY - (compact ? 3f : 2f)));
                    }
                }
                else
                {
                    float maxTitleW = (Width - padX * 2f) - valSize.Width - 14f;
                    if (maxTitleW < 50f) maxTitleW = 50f;

                    using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    using (var b = new SolidBrush(Theme.Ink))
                    {
                        g.DrawString(title, titleFont, b, new RectangleF(labelX, cy + 2f, maxTitleW, 24f), sf);
                    }

                    using (var sfRight = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
                    using (var valBrush = new SolidBrush(item.Color))
                    {
                        g.DrawString(valStr, valFont, valBrush, new PointF(valRight, cy + 2f), sfRight);
                    }

                    float barY = cy + (compact ? 20f : 26f);
                    float trackW = Width - (padX * 2f);

                    var trackRect = new RectangleF(labelX, barY, trackW, barH);
                    using (var trackPath = Gfx.Round(trackRect, 4f))
                    using (var trackBrush = new SolidBrush(Color.FromArgb(241, 245, 249)))
                    {
                        g.FillPath(trackBrush, trackPath);
                    }

                    float fillW = (float)(item.Value / maxVal * trackW);
                    if (fillW < 8f && item.Value > 0) fillW = 8f;
                    if (fillW > trackW) fillW = trackW;

                    var fillRect = new RectangleF(labelX, barY, fillW, barH);
                    using (var fillPath = Gfx.Round(fillRect, 4f))
                    using (var fillBrush = new SolidBrush(item.Color))
                    {
                        g.FillPath(fillBrush, fillPath);
                    }
                }
            }
        }
    }

    public class VerticalBarChart : Control
    {
        private List<ChartItem> _items = new List<ChartItem>();
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string EmptyText { get; set; }
        public bool ShowHeader { get; set; }
        public bool ShowBarValues { get; set; }
        public bool UseVnUnits { get; set; }

        public VerticalBarChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Title = "Mật độ tồn theo dãy kệ / khu vực";
            Subtitle = "Số lượng hàng hóa được phân bổ trong từng khu vực";
            EmptyText = "Chưa có số liệu phân bổ";
            ShowHeader = true;
            ShowBarValues = true;
            UseVnUnits = false;
            BackColor = Theme.Surface;
        }

        public void SetData(List<ChartItem> items)
        {
            _items = items ?? new List<ChartItem>();
            Invalidate();
        }

        private string FormatVal(double v)
        {
            if (UseVnUnits)
            {
                if (Math.Abs(v) < 0.001) return "0";
                return HorizontalBarChart.FormatCompactVn(v);
            }
            if (v >= 1000000000) return (v / 1000000000.0).ToString("0.#") + "B";
            if (v >= 1000000) return (v / 1000000.0).ToString("0.#") + "M";
            if (v >= 10000) return (v / 1000.0).ToString("0.#") + "k";
            return v.ToString("0");
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);

            if (ShowHeader)
            {
                var outerRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                using (var path = Gfx.Round(outerRect, 12f))
                {
                    using (var bgBrush = new SolidBrush(Theme.Surface)) g.FillPath(bgBrush, path);
                    using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
                }

                using (var titleBrush = new SolidBrush(Theme.Ink))
                using (var mutedBrush = new SolidBrush(Theme.Muted))
                {
                    g.DrawString(Title, Theme.Heading, titleBrush, new PointF(24f, 16f));
                    if (!string.IsNullOrEmpty(Subtitle))
                    {
                        g.DrawString(Subtitle, Theme.Caption, mutedBrush, new PointF(24f, 44f));
                    }
                }
            }
            else
            {
                using (var bgBrush = new SolidBrush(BackColor))
                {
                    g.FillRectangle(bgBrush, ClientRectangle);
                }
            }

            float topY = ShowHeader ? 92f : 20f;
            float bottomY = Height - 38f;
            float leftX = UseVnUnits ? 64f : 58f;
            float rightX = Width - (ShowHeader ? 24f : 12f);
            float chartH = bottomY - topY;

            if (_items.Count == 0 || chartH <= 20f)
            {
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var mutedBrush = new SolidBrush(Theme.Muted))
                {
                    string et = !string.IsNullOrEmpty(EmptyText) ? EmptyText : "Chưa có số liệu phân bổ";
                    g.DrawString(et, Theme.Body, mutedBrush, new RectangleF(0, topY, Width, Height - topY), sf);
                }
                return;
            }

            double maxVal = 1.0;
            for (int i = 0; i < _items.Count; i++) if (_items[i].Value > maxVal) maxVal = _items[i].Value;
            int gridSteps = UseVnUnits ? 5 : 4;
            double step = Math.Ceiling(maxVal / gridSteps);
            if (UseVnUnits && maxVal >= 1000000.0)
            {
                double trStep = Math.Ceiling((maxVal / 1000000.0) / gridSteps);
                if (trStep < 1.0) trStep = 1.0;
                step = trStep * 1000000.0;
            }
            else if (UseVnUnits && maxVal >= 10000.0)
            {
                double kStep = Math.Ceiling((maxVal / 1000.0) / gridSteps);
                if (kStep < 1.0) kStep = 1.0;
                step = kStep * 1000.0;
            }
            if (step < 1.0) step = 1.0;
            double ceilingVal = step * gridSteps;

            using (var gridPen = new Pen(Color.FromArgb(238, 242, 246), 1f) { DashStyle = DashStyle.Solid })
            using (var textBrush = new SolidBrush(Theme.Muted))
            using (var sfY = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                for (int s = 0; s <= gridSteps; s++)
                {
                    float y = bottomY - (chartH * (s / (float)gridSteps));
                    g.DrawLine(gridPen, leftX, y, rightX, y);
                    double valAtY = step * s;
                    g.DrawString(FormatVal(valAtY), Theme.Small, textBrush, new RectangleF(2f, y - 9f, leftX - 10f, 18f), sfY);
                }
            }

            float availW = rightX - leftX;
            int count = Math.Min(_items.Count, 31);
            float slotW = availW / count;
            float barW = Math.Min(32f, slotW * 0.48f);
            if (barW < 8f) barW = Math.Max(4f, slotW * 0.65f);

            using (var inkBrush = new SolidBrush(Theme.Ink))
            using (var mutedBrush = new SolidBrush(Theme.Muted))
            using (var sfVal = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far })
            using (var sfLbl = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                for (int i = 0; i < count; i++)
                {
                    var item = _items[i];
                    float cx = leftX + (i * slotW) + (slotW / 2f);
                    float barH = (float)(item.Value / ceilingVal * chartH);
                    if (barH < 4f && item.Value > 0) barH = 4f;

                    float bx = cx - (barW / 2f);
                    float by = bottomY - barH;

                    var bRect = new RectangleF(bx, by, barW, barH);
                    using (var bPath = Gfx.Round(bRect, 3f))
                    using (var bBrush = new SolidBrush(item.Color))
                    {
                        g.FillPath(bBrush, bPath);
                    }

                    if (ShowBarValues && item.Value > 0 && count <= 16)
                    {
                        g.DrawString(!string.IsNullOrEmpty(item.Extra) ? item.Extra : FormatVal(item.Value), Theme.Small, inkBrush, new PointF(cx, by - 4f), sfVal);
                    }

                    g.DrawString(item.Label, Theme.Small, mutedBrush, new RectangleF(cx - (slotW / 2f) + 1f, bottomY + 6f, Math.Max(18f, slotW - 2f), 24f), sfLbl);
                }
            }
        }
    }

    public class SummaryTile : Control
    {
        public string Title { get; set; }
        public string Value { get; set; }
        public string SubText { get; set; }
        public Color AccentColor { get; set; }
        public string IconName { get; set; }

        public SummaryTile(string title, string value, string subText, Color accentColor, string iconName = null)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Title = title;
            Value = value;
            SubText = subText;
            AccentColor = accentColor;
            IconName = iconName;
            Height = 96;
            BackColor = Theme.Surface;
        }

        public void UpdateData(string value, string subText = null)
        {
            Value = value;
            if (subText != null) SubText = subText;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);

            var outerRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Gfx.Round(outerRect, 10f))
            {
                using (var bgBrush = new SolidBrush(Theme.Surface)) g.FillPath(bgBrush, path);
                using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
            }

            using (var leftPen = new Pen(AccentColor, 4f))
            {
                g.DrawLine(leftPen, 4f, 14f, 4f, Height - 14f);
            }

            using (var mutedBrush = new SolidBrush(Theme.Muted))
            {
                g.DrawString(Title.ToUpperInvariant(), Theme.Caption, mutedBrush, new PointF(22f, 14f));
            }
            var valFont = (Value != null && Value.Length > 10) ? Theme.Figure : ((Value != null && Value.Length > 6) ? Theme.Title : Theme.Total);
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Theme.Ink))
            {
                g.DrawString(Value, valFont, b, new RectangleF(20f, 38f, Width - 26f, 46f), sf);
            }
        }
    }

    public class StockHealthCard : Control
    {
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Pill1Label { get; set; }
        public string Pill2Label { get; set; }
        public string Pill3Label { get; set; }
        public string ListTitle { get; set; }
        public string EmptyListText { get; set; }
        public string BadgeText { get; set; }
        private int _safeCount;
        private int _lowCount;
        private int _outCount;
        private List<string> _outItems = new List<string>();
        private int _scrollOffset;
        private int _visibleRows = 3;
        private bool _draggingScroll;
        private RectangleF _scrollTrackRect;

        public StockHealthCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Title = "Tình trạng danh mục & Cảnh báo";
            Subtitle = "Tình trạng còn hàng và hết hàng của các nhóm hàng";
            BackColor = Theme.Surface;
        }

        public void SetData(int inStockCount, int outCount, List<string> outItems)
        {
            SetData(inStockCount, 0, outCount, outItems);
        }

        public void SetData(int safeCount, int lowCount, int outCount, List<string> outItems)
        {
            _safeCount = safeCount;
            _lowCount = lowCount;
            _outCount = outCount;
            _outItems = outItems ?? new List<string>();
            _scrollOffset = 0;
            Invalidate();
        }

        private void ClampScrollOffset()
        {
            int maxOff = Math.Max(0, _outItems.Count - Math.Max(1, _visibleRows));
            if (_scrollOffset < 0) _scrollOffset = 0;
            if (_scrollOffset > maxOff) _scrollOffset = maxOff;
        }

        private void ScrollToY(float mouseY)
        {
            int maxOff = Math.Max(0, _outItems.Count - Math.Max(1, _visibleRows));
            if (maxOff <= 0 || _scrollTrackRect.Height <= 4f) return;
            float ratio = (mouseY - _scrollTrackRect.Y) / _scrollTrackRect.Height;
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            int next = (int)Math.Round(ratio * maxOff);
            if (next != _scrollOffset)
            {
                _scrollOffset = next;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_outItems.Count > _visibleRows)
            {
                int step = e.Delta > 0 ? -1 : 1;
                int prev = _scrollOffset;
                _scrollOffset += step;
                ClampScrollOffset();
                if (_scrollOffset != prev)
                {
                    Invalidate();
                    var handled = e as HandledMouseEventArgs;
                    if (handled != null) handled.Handled = true;
                    return;
                }
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (_outItems.Count > _visibleRows && _scrollTrackRect.Width > 0f && e.X >= _scrollTrackRect.X - 6f && e.X <= _scrollTrackRect.Right + 6f && e.Y >= _scrollTrackRect.Y && e.Y <= _scrollTrackRect.Bottom)
            {
                _draggingScroll = true;
                ScrollToY(e.Y);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingScroll)
            {
                ScrollToY(e.Y);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _draggingScroll = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);

            var outerRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Gfx.Round(outerRect, 12f))
            {
                using (var bgBrush = new SolidBrush(Theme.Surface)) g.FillPath(bgBrush, path);
                using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
            }

            using (var titleBrush = new SolidBrush(Theme.Ink))
            using (var mutedBrush = new SolidBrush(Theme.Muted))
            {
                g.DrawString(Title, Theme.Heading, titleBrush, new PointF(24f, 16f));
                g.DrawString(Subtitle, Theme.Caption, mutedBrush, new PointF(24f, 44f));
            }

            float topY = 78f;
            float padX = 24f;
            float totalW = Width - (padX * 2f);

            string p1 = !string.IsNullOrEmpty(Pill1Label) ? Pill1Label : "Còn hàng";
            string p2 = Pill2Label ?? "";
            string p3 = !string.IsNullOrEmpty(Pill3Label) ? Pill3Label : "Hết hàng";
            bool showThreePills = !string.IsNullOrEmpty(p2);

            if (showThreePills)
            {
                float pillW = (totalW - 16f) / 3f;
                DrawPill(g, new RectangleF(padX, topY, pillW, 62f), p1, _safeCount.ToString(), Theme.Success, Theme.SuccessSoft);
                DrawPill(g, new RectangleF(padX + pillW + 8f, topY, pillW, 62f), p2, _lowCount.ToString(), Theme.Warn, Theme.WarnSoft);
                DrawPill(g, new RectangleF(padX + (pillW * 2f) + 16f, topY, pillW, 62f), p3, _outCount.ToString(), Theme.Danger, Theme.DangerSoft);
            }
            else
            {
                float pillW = (totalW - 10f) / 2f;
                DrawPill(g, new RectangleF(padX, topY, pillW, 62f), p1, _safeCount.ToString(), Theme.Success, Theme.SuccessSoft);
                DrawPill(g, new RectangleF(padX + pillW + 10f, topY, pillW, 62f), p3, _outCount.ToString(), Theme.Danger, Theme.DangerSoft);
            }

            float barY = topY + 74f;
            float barH = 9f;
            int total = showThreePills ? (_safeCount + _lowCount + _outCount) : (_safeCount + _outCount);

            var trackRect = new RectangleF(padX, barY, totalW, barH);
            using (var trackPath = Gfx.Round(trackRect, 4f))
            using (var trackBrush = new SolidBrush(Color.FromArgb(241, 245, 249)))
            {
                g.FillPath(trackBrush, trackPath);
                if (total > 0)
                {
                    var clipState = g.Save();
                    g.SetClip(trackPath, CombineMode.Intersect);
                    float curX = padX;
                    float safeW = (float)_safeCount / total * totalW;
                    float lowW = showThreePills ? ((float)_lowCount / total * totalW) : 0f;
                    float outW = totalW - safeW - lowW;

                    if (safeW > 0)
                    {
                        using (var b = new SolidBrush(Theme.Success)) g.FillRectangle(b, curX, barY, safeW, barH);
                        curX += safeW;
                    }
                    if (lowW > 0)
                    {
                        using (var b = new SolidBrush(Theme.Warn)) g.FillRectangle(b, curX, barY, lowW, barH);
                        curX += lowW;
                    }
                    if (outW > 0)
                    {
                        using (var b = new SolidBrush(Theme.Danger)) g.FillRectangle(b, curX, barY, outW, barH);
                    }
                    g.Restore(clipState);
                }
            }

            float listY = barY + 20f;
            string lt = !string.IsNullOrEmpty(ListTitle) ? ListTitle : "CẦN NHẬP BỔ SUNG NGAY";
            string headerText = _outItems.Count > 0 ? string.Format("{0} ({1})", lt, _outItems.Count) : lt;
            using (var mutedBrush = new SolidBrush(Theme.Muted))
            {
                g.DrawString(headerText, Theme.Caption, mutedBrush, new PointF(padX, listY));
            }

            _scrollTrackRect = RectangleF.Empty;

            if (_outItems.Count == 0)
            {
                string et = !string.IsNullOrEmpty(EmptyListText) ? EmptyListText : "Tất cả các sản phẩm trong danh mục đều đang còn hàng.";
                using (var successBrush = new SolidBrush(Theme.Success))
                {
                    g.DrawString(et, Theme.Small, successBrush, new RectangleF(padX, listY + 26f, totalW, 44f));
                }
            }
            else
            {
                float listStartY = listY + 24f;
                float rowH = 28f;
                float availH = Math.Max(rowH, Height - listStartY - 12f);
                _visibleRows = Math.Max(1, (int)Math.Floor(availH / rowH));
                ClampScrollOffset();

                bool hasScroll = _outItems.Count > _visibleRows;
                int showCount = Math.Min(_outItems.Count - _scrollOffset, _visibleRows);

                float rightMargin = hasScroll ? (padX + 14f) : padX;
                string bt = !string.IsNullOrEmpty(BadgeText) ? BadgeText : "HẾT HÀNG";
                var badgeSize = g.MeasureString(bt, Theme.Caption);
                float itemLeft = padX + 16f;
                float maxItW = (Width - rightMargin) - badgeSize.Width - 14f - itemLeft;
                if (maxItW < 50f) maxItW = 50f;

                using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                using (var sfBadge = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
                using (var inkBrush = new SolidBrush(Theme.Ink))
                using (var dangerBrush = new SolidBrush(Theme.Danger))
                {
                    for (int i = 0; i < showCount; i++)
                    {
                        float itY = listStartY + (i * rowH);
                        g.FillEllipse(dangerBrush, padX, itY + 7f, 6f, 6f);
                        string itText = _outItems[_scrollOffset + i];
                        g.DrawString(itText, Theme.BodyStrong, inkBrush, new RectangleF(itemLeft, itY, maxItW, 24f), sf);
                        g.DrawString(bt, Theme.Caption, dangerBrush, new PointF(Width - rightMargin, itY + 2f), sfBadge);
                    }
                }

                if (hasScroll)
                {
                    float trackX = Width - padX - 4f;
                    float trackH = Math.Max(24f, showCount * rowH - 6f);
                    _scrollTrackRect = new RectangleF(trackX, listStartY + 2f, 6f, trackH);
                    using (var trackPath = Gfx.Round(_scrollTrackRect, 3f))
                    using (var trackBrush = new SolidBrush(Color.FromArgb(226, 232, 240)))
                    {
                        g.FillPath(trackBrush, trackPath);
                    }
                    float thumbH = Math.Max(22f, trackH * ((float)_visibleRows / _outItems.Count));
                    int maxOff = Math.Max(1, _outItems.Count - _visibleRows);
                    float thumbY = _scrollTrackRect.Y + ((trackH - thumbH) * ((float)_scrollOffset / maxOff));
                    var thumbRect = new RectangleF(trackX, thumbY, 6f, thumbH);
                    using (var thumbPath = Gfx.Round(thumbRect, 3f))
                    using (var thumbBrush = new SolidBrush(Color.FromArgb(148, 163, 184)))
                    {
                        g.FillPath(thumbBrush, thumbPath);
                    }
                }
            }
        }

        private static void DrawPill(Graphics g, RectangleF rect, string label, string val, Color fg, Color bg)
        {
            using (var path = Gfx.Round(rect, 8f))
            using (var b = new SolidBrush(bg))
            using (var p = new Pen(Color.FromArgb(50, fg), 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }
            using (var fgBrush = new SolidBrush(fg))
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(val, Theme.Heading, fgBrush, new PointF(rect.X + 10f, rect.Y + 8f));
                g.DrawString(label, Theme.Caption, fgBrush, new RectangleF(rect.X + 8f, rect.Y + 36f, rect.Width - 14f, 20f), sf);
            }
        }
    }

    public class TodaySalesOverviewCard : Control
    {
        private string _grossRevenueText = "0";
        private string _grossSubText = "0 đơn bán";
        private string _returnAmountText = "0";
        private string _returnSubText = "0 đơn trả";
        private string _netPrimaryText = "0.00%";
        private string _netSubText = "So với cùng kỳ tháng trước";
        private bool _isPositiveComparison = true;

        public TodaySalesOverviewCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 116;
            BackColor = Theme.Surface;
        }

        public void SetData(double todayGross, int todayOrderCount, double todayReturn, int todayReturnCount, double comparePct, string compareLabel)
        {
            var vi = CultureInfo.GetCultureInfo("vi-VN");
            _grossRevenueText = string.Format(vi, "{0:N0}", todayGross);
            _grossSubText = todayOrderCount > 0 ? string.Format("{0} đơn hôm nay", todayOrderCount) : "";
            _returnAmountText = string.Format(vi, "{0:N0}", todayReturn);
            _returnSubText = todayReturnCount > 0 ? string.Format("{0} phiếu trả", todayReturnCount) : "";

            double todayNet = todayGross - todayReturn;
            _isPositiveComparison = comparePct >= 0.0;
            string pctStr = string.Format(CultureInfo.InvariantCulture, "{0}{1:0.##}%", comparePct > 0 ? "+" : "", comparePct);
            if (Math.Abs(todayNet) > 0.01)
            {
                _netPrimaryText = string.Format(vi, "{0:N0} ({1})", todayNet, pctStr);
            }
            else
            {
                _netPrimaryText = pctStr;
            }
            _netSubText = !string.IsNullOrEmpty(compareLabel) ? compareLabel : "So với cùng kỳ tháng trước";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);

            var outerRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Gfx.Round(outerRect, 12f))
            {
                using (var bgBrush = new SolidBrush(Theme.Surface)) g.FillPath(bgBrush, path);
                using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
            }

            using (var titleBrush = new SolidBrush(Theme.Ink))
            {
                g.DrawString("Kết quả bán hàng hôm nay", Theme.Heading, titleBrush, new PointF(22f, 14f));
            }

            float topY = 48f;
            float colW = (Width - 44f) / 3f;
            if (colW < 80f) return;

            DrawMetricCol(
                g,
                22f,
                topY,
                colW,
                Color.FromArgb(0, 102, 255),
                "$",
                "Doanh thu",
                _grossRevenueText,
                _grossSubText,
                false,
                true);

            using (var divPen = new Pen(Theme.Hairline, 1f))
            {
                float d1X = 22f + colW;
                float d2X = 22f + colW * 2f;
                g.DrawLine(divPen, d1X, topY + 4f, d1X, Height - 16f);
                g.DrawLine(divPen, d2X, topY + 4f, d2X, Height - 16f);
            }

            DrawMetricCol(
                g,
                22f + colW + 18f,
                topY,
                colW - 18f,
                Color.FromArgb(249, 115, 22),
                "↩",
                "Trả hàng",
                _returnAmountText,
                _returnSubText,
                false,
                true);

            Color arrowColor = _isPositiveComparison ? Theme.Success : Theme.Danger;
            string arrowGlyph = _isPositiveComparison ? "↑" : "↓";
            DrawMetricCol(
                g,
                22f + colW * 2f + 18f,
                topY,
                colW - 18f,
                arrowColor,
                arrowGlyph,
                "Doanh thu thuần",
                _netPrimaryText,
                _netSubText,
                true,
                _isPositiveComparison);
        }

        private static void DrawMetricCol(Graphics g, float x, float y, float w, Color iconColor, string glyph, string label, string value, string subText, bool isArrowCol, bool isPositive)
        {
            float iconSize = 28f;
            float iconY = y + 10f;

            if (isArrowCol)
            {
                using (var arrowFont = new Font("Segoe UI", 15f, FontStyle.Bold))
                using (var arrowBrush = new SolidBrush(iconColor))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(glyph, arrowFont, arrowBrush, new RectangleF(x, iconY - 2f, iconSize, iconSize), sf);
                }
            }
            else
            {
                using (var circleBrush = new SolidBrush(iconColor))
                using (var glyphFont = new Font("Segoe UI", 11f, FontStyle.Bold))
                using (var whiteBrush = new SolidBrush(Color.White))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillEllipse(circleBrush, x, iconY, iconSize, iconSize);
                    g.DrawString(glyph, glyphFont, whiteBrush, new RectangleF(x, iconY, iconSize, iconSize), sf);
                }
            }

            float textX = x + iconSize + 10f;
            float maxTextW = Math.Max(40f, w - iconSize - 14f);

            using (var mutedBrush = new SolidBrush(Theme.Muted))
            using (var inkBrush = new SolidBrush(Theme.Ink))
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                string topLabel = (!isArrowCol && !string.IsNullOrEmpty(subText)) ? (label + " · " + subText) : label;
                g.DrawString(topLabel, Theme.Small, mutedBrush, new RectangleF(textX, y, maxTextW, 18f), sf);
                g.DrawString(value, Theme.Heading, inkBrush, new RectangleF(textX, y + 18f, maxTextW, 28f), sf);
                if (isArrowCol && !string.IsNullOrEmpty(subText))
                {
                    g.DrawString(subText, Theme.Small, mutedBrush, new RectangleF(textX, y + 43f, maxTextW, 18f), sf);
                }
            }
        }
    }

    public class SalesBluePillBadge : Control
    {
        public SalesBluePillBadge(string text = "0")
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = text;
            Height = 30;
            Width = 128;
            BackColor = Theme.Surface;
        }

        public void SetAmountText(string text)
        {
            Text = text ?? "0";
            using (var g = CreateGraphics())
            {
                var sz = g.MeasureString(Text, Theme.BodyStrong);
                Width = Math.Max(76, (int)Math.Ceiling(sz.Width) + 26);
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            using (var clearBrush = new SolidBrush(BackColor))
            {
                g.FillRectangle(clearBrush, ClientRectangle);
            }
            var rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            using (var path = Gfx.Round(rect, 8f))
            using (var bgBrush = new SolidBrush(Color.FromArgb(224, 242, 254)))
            using (var fgBrush = new SolidBrush(Color.FromArgb(0, 102, 255)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.FillPath(bgBrush, path);
                g.DrawString(Text, Theme.BodyStrong, fgBrush, rect, sf);
            }
        }
    }

    public class SalesTrendSubTabsBar : Control
    {
        private readonly string[] _keys = new string[] { "day", "hour", "weekday" };
        private readonly string[] _labels = new string[] { "Theo ngày", "Theo giờ", "Theo thứ" };
        private string _activeKey = "day";
        private int _hoverIdx = -1;
        public event Action<string> TabSelected;

        public string ActiveKey
        {
            get { return _activeKey; }
            set
            {
                _activeKey = string.IsNullOrEmpty(value) ? "day" : value;
                Invalidate();
            }
        }

        public SalesTrendSubTabsBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 36;
            BackColor = Theme.Surface;
            Cursor = Cursors.Hand;
        }

        private RectangleF GetTabRect(int idx)
        {
            float tabW = 92f;
            float gap = 12f;
            return new RectangleF(idx * (tabW + gap), 0f, tabW, Height);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int found = -1;
            for (int i = 0; i < _keys.Length; i++)
            {
                if (GetTabRect(i).Contains(e.Location))
                {
                    found = i;
                    break;
                }
            }
            if (found != _hoverIdx)
            {
                _hoverIdx = found;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIdx != -1)
            {
                _hoverIdx = -1;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            for (int i = 0; i < _keys.Length; i++)
            {
                if (GetTabRect(i).Contains(e.Location))
                {
                    if (_activeKey != _keys[i])
                    {
                        _activeKey = _keys[i];
                        Invalidate();
                        var handler = TabSelected;
                        if (handler != null) handler(_activeKey);
                    }
                    break;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            using (var bg = new SolidBrush(BackColor))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
            using (var linePen = new Pen(Color.FromArgb(241, 245, 249), 1f))
            {
                g.DrawLine(linePen, 0, Height - 1, Width, Height - 1);
            }

            for (int i = 0; i < _keys.Length; i++)
            {
                var r = GetTabRect(i);
                bool active = string.Equals(_activeKey, _keys[i], StringComparison.OrdinalIgnoreCase);
                Color fg = active ? Color.FromArgb(0, 102, 255) : (_hoverIdx == i ? Theme.Ink : Theme.Muted);
                Font f = active ? Theme.BodyStrong : Theme.Body;
                using (var b = new SolidBrush(fg))
                using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(_labels[i], f, b, new RectangleF(r.X + 2f, 0f, r.Width, Height - 4f), sf);
                }
                if (active)
                {
                    using (var activePen = new Pen(Color.FromArgb(0, 102, 255), 2.5f))
                    {
                        g.DrawLine(activePen, r.X + 2f, Height - 2f, r.X + 68f, Height - 2f);
                    }
                }
            }
        }
    }

    public class RecentActivityEntry
    {
        public string ActorName { get; set; }
        public string ActionVerb { get; set; }
        public string ValueSuffix { get; set; }
        public string RelativeTime { get; set; }
        public string Kind { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public class RecentActivityFeedCard : Control
    {
        private List<RecentActivityEntry> _entries = new List<RecentActivityEntry>();
        public string Title { get; set; }

        public RecentActivityFeedCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Title = "Hoạt động gần đây";
            BackColor = Theme.Surface;
        }

        public void SetData(List<RecentActivityEntry> entries)
        {
            _entries = entries ?? new List<RecentActivityEntry>();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);

            var outerRect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Gfx.Round(outerRect, 12f))
            {
                using (var bgBrush = new SolidBrush(Theme.Surface)) g.FillPath(bgBrush, path);
                using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
            }

            using (var titleBrush = new SolidBrush(Theme.Ink))
            {
                g.DrawString(Title, Theme.Heading, titleBrush, new PointF(20f, 16f));
            }

            float topY = 54f;
            if (_entries.Count == 0)
            {
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var mutedBrush = new SolidBrush(Theme.Muted))
                {
                    g.DrawString("Chưa có hoạt động giao dịch gần đây", Theme.Body, mutedBrush, new RectangleF(0, topY, Width, Height - topY), sf);
                }
                return;
            }

            float availH = Height - topY - 12f;
            float rowH = 54f;
            int maxRows = Math.Max(1, Math.Min(_entries.Count, (int)(availH / rowH)));

            for (int i = 0; i < maxRows; i++)
            {
                var item = _entries[i];
                float ry = topY + (i * rowH);
                float iconX = 20f;
                float iconY = ry + 2f;
                float iconD = 26f;

                Color badgeBg = item.Kind == "inbound" ? Color.FromArgb(224, 242, 254) : (item.Kind == "return" ? Color.FromArgb(255, 237, 213) : Color.FromArgb(220, 252, 231));
                Color badgeFg = item.Kind == "inbound" ? Color.FromArgb(2, 132, 199) : (item.Kind == "return" ? Color.FromArgb(234, 88, 12) : Color.FromArgb(22, 163, 74));
                using (var circleBg = new SolidBrush(badgeBg))
                {
                    g.FillEllipse(circleBg, iconX, iconY, iconD, iconD);
                }

                string glyph = item.Kind == "inbound" ? "↓" : (item.Kind == "return" ? "↩" : "$");
                using (var gBrush = new SolidBrush(badgeFg))
                using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(glyph, Theme.BodyStrong, gBrush, new RectangleF(iconX, iconY, iconD, iconD), sfC);
                }

                if (i < maxRows - 1)
                {
                    using (var linePen = new Pen(Color.FromArgb(226, 232, 240), 1f))
                    {
                        float cx = iconX + (iconD / 2f);
                        g.DrawLine(linePen, cx, iconY + iconD + 2f, cx, ry + rowH - 2f);
                    }
                }

                float tx = iconX + iconD + 12f;
                float maxTw = Math.Max(60f, Width - tx - 16f);
                string line1 = string.Format("{0} vừa {1} {2}", item.ActorName, item.ActionVerb, item.ValueSuffix).Trim();

                using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                using (var accentBrush = new SolidBrush(Color.FromArgb(0, 102, 255)))
                using (var inkBrush = new SolidBrush(Theme.Ink))
                using (var mutedBrush = new SolidBrush(Theme.Muted))
                {
                    string highlightPart = string.Format("{0} vừa {1}", item.ActorName, item.ActionVerb);
                    var hlSize = g.MeasureString(highlightPart, Theme.BodyStrong);
                    if (hlSize.Width + 20f < maxTw)
                    {
                        g.DrawString(highlightPart, Theme.BodyStrong, accentBrush, new PointF(tx, ry));
                        g.DrawString(item.ValueSuffix, Theme.BodyStrong, inkBrush, new RectangleF(tx + hlSize.Width - 2f, ry, maxTw - hlSize.Width + 2f, 22f), sf);
                    }
                    else
                    {
                        g.DrawString(line1, Theme.BodyStrong, accentBrush, new RectangleF(tx, ry, maxTw, 22f), sf);
                    }
                    g.DrawString(item.RelativeTime ?? "", Theme.Small, mutedBrush, new RectangleF(tx, ry + 22f, maxTw, 18f), sf);
                }
            }
        }
    }
}

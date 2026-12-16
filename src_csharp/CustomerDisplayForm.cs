using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace WmsNative
{
    public enum CustomerDisplayStage
    {
        Idle,
        Cart,
        CheckoutPayment,
        Paid
    }

    public sealed class CustomerDisplayLine
    {
        public string Sku;
        public string Name;
        public int Quantity;
        public decimal UnitPrice;
        public decimal LineTotal;
    }

    public sealed class CustomerDisplayState
    {
        public CustomerDisplayStage Stage;
        public string CustomerName;
        public string CouponCode;
        public int TotalItems;
        public decimal SubtotalAmount;
        public decimal DiscountAmount;
        public decimal VatPercent;
        public decimal VatAmount;
        public decimal PayableAmount;
        public string OrderCode;
        public string SellerName;
        public List<CustomerDisplayLine> Lines = new List<CustomerDisplayLine>();
    }

    public sealed class CustomerDisplayForm : Form
    {
        private readonly Image _brandLogo;
        private Bitmap _cachedIdleBadge;
        private int _cachedIdleBadgePx;

        private Bitmap _cachedQr;
        private string _cachedQrKey = "";

        private CustomerDisplayState _state = new CustomerDisplayState { Stage = CustomerDisplayStage.Idle };
        private int _scrollOffset;
        private int _lastComputedVisibleRows = 8;

        private readonly System.Windows.Forms.Timer _paidResetTimer;

        private int _fontScaleKey = -1;
        private Font _fBadge;
        private Font _fCardTitle;
        private Font _fTableHeader;
        private Font _fRowTitle;
        private Font _fRowSub;
        private Font _fRowMoney;
        private Font _fBody;
        private Font _fBodyStrong;
        private Font _fHero;
        private Font _fHeroSub;
        private Font _fTotalBig;
        private Font _fSmall;

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        public CustomerDisplayStage CurrentStage
        {
            get { return _state != null ? _state.Stage : CustomerDisplayStage.Idle; }
        }

        public CustomerDisplayForm(Image brandLogo)
        {
            _brandLogo = brandLogo;
            Text = "Màn hình thanh toán khách hàng";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Ground;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _paidResetTimer = new System.Windows.Forms.Timer { Interval = 8000 };
            _paidResetTimer.Tick += (s, e) =>
            {
                _paidResetTimer.Stop();
                if (IsDisposed) return;
                UpdateState(new CustomerDisplayState
                {
                    Stage = CustomerDisplayStage.Idle,
                    SellerName = _state != null ? _state.SellerName : ""
                });
            };
        }

        public static Screen ResolveTargetScreen(Form staffForm, string preferredDevice)
        {
            Screen[] all = Screen.AllScreens;
            if (all == null || all.Length < 2) return null;

            Screen staffScreen = staffForm != null ? Screen.FromControl(staffForm) : Screen.PrimaryScreen;
            string pref = (preferredDevice ?? "").Trim();
            if (!string.IsNullOrEmpty(pref) && !string.Equals(pref, "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (string.Equals(all[i].DeviceName, pref, StringComparison.OrdinalIgnoreCase))
                    {
                        if (staffScreen == null || !string.Equals(all[i].DeviceName, staffScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
                        {
                            return all[i];
                        }
                        break;
                    }
                }
            }

            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i].Primary && (staffScreen == null || !string.Equals(all[i].DeviceName, staffScreen.DeviceName, StringComparison.OrdinalIgnoreCase)))
                {
                    return all[i];
                }
            }

            for (int i = 0; i < all.Length; i++)
            {
                if (staffScreen == null || !string.Equals(all[i].DeviceName, staffScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }

            return null;
        }

        public bool ShowOnScreen(Screen target)
        {
            if (target == null || IsDisposed)
            {
                HideDisplay();
                return false;
            }
            Rectangle b = target.Bounds;
            if (!Visible)
            {
                WindowState = FormWindowState.Normal;
                Bounds = b;
                Show();
            }
            if (Bounds != b)
            {
                WindowState = FormWindowState.Normal;
                SetBounds(b.X, b.Y, b.Width, b.Height);
            }
            Invalidate();
            return true;
        }

        public void HideDisplay()
        {
            _paidResetTimer.Stop();
            if (!IsDisposed && Visible)
            {
                Hide();
            }
        }

        public void UpdateState(CustomerDisplayState next)
        {
            if (IsDisposed) return;
            if (next == null)
            {
                next = new CustomerDisplayState { Stage = CustomerDisplayStage.Idle };
            }
            if (next.Lines == null)
            {
                next.Lines = new List<CustomerDisplayLine>();
            }

            int prevLines = _state != null && _state.Lines != null ? _state.Lines.Count : 0;
            bool stageChanged = _state == null || _state.Stage != next.Stage;
            _state = next;

            if (next.Stage == CustomerDisplayStage.Paid)
            {
                _paidResetTimer.Stop();
                _paidResetTimer.Start();
            }
            else
            {
                _paidResetTimer.Stop();
            }

            if (stageChanged || next.Lines.Count != prevLines)
            {
                _scrollOffset = Math.Max(0, next.Lines.Count - Math.Max(1, _lastComputedVisibleRows));
            }
            else
            {
                int maxScroll = Math.Max(0, next.Lines.Count - Math.Max(1, _lastComputedVisibleRows));
                if (_scrollOffset > maxScroll) _scrollOffset = maxScroll;
            }

            if (Visible)
            {
                Invalidate();
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_state == null || _state.Lines == null) return;
            int maxScroll = Math.Max(0, _state.Lines.Count - Math.Max(1, _lastComputedVisibleRows));
            if (maxScroll <= 0) return;
            int step = e.Delta > 0 ? -1 : 1;
            int next = Math.Max(0, Math.Min(maxScroll, _scrollOffset + step));
            if (next != _scrollOffset)
            {
                _scrollOffset = next;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            RenderSnapshot(e.Graphics, ClientSize.Width, ClientSize.Height);
        }

        public void RenderSnapshot(Graphics g, int w, int h)
        {
            if (w <= 0 || h <= 0) return;
            float k = ComputeScale(w, h);
            EnsureFonts(k);

            Gfx.Smooth(g);
            g.Clear(Theme.Ground);

            RectangleF contentRect = new RectangleF(0f, 0f, w, h);
            CustomerDisplayStage stage = _state != null ? _state.Stage : CustomerDisplayStage.Idle;

            if (stage == CustomerDisplayStage.Idle || (stage == CustomerDisplayStage.Cart && (_state.Lines == null || _state.Lines.Count == 0)))
            {
                DrawIdleView(g, contentRect, k);
            }
            else if (stage == CustomerDisplayStage.Paid)
            {
                DrawPaidView(g, contentRect, k);
            }
            else if (stage == CustomerDisplayStage.CheckoutPayment)
            {
                DrawCheckoutPaymentView(g, contentRect, k);
            }
            else
            {
                DrawCartView(g, contentRect, k);
            }
        }

        private static float ComputeScale(int w, int h)
        {
            float sx = w / 1440f;
            float sy = h / 900f;
            float k = Math.Min(sx, sy);
            return Math.Max(0.64f, Math.Min(1.38f, k));
        }

        private void EnsureFonts(float k)
        {
            int key = (int)Math.Round(k * 100f);
            if (key == _fontScaleKey && _fCardTitle != null) return;
            DisposeFonts();
            _fontScaleKey = key;
            _fBadge = new Font("Segoe UI Semibold", 13.5f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            _fCardTitle = new Font("Segoe UI Semibold", 21f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            _fTableHeader = new Font("Segoe UI Semibold", 14f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            _fRowTitle = new Font("Segoe UI Semibold", 16f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            _fRowSub = new Font("Segoe UI", 13f * k, FontStyle.Regular, GraphicsUnit.Pixel);
            _fRowMoney = new Font("Segoe UI Semibold", 16.5f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            _fBody = new Font("Segoe UI", 16f * k, FontStyle.Regular, GraphicsUnit.Pixel);
            _fBodyStrong = new Font("Segoe UI Semibold", 17f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            _fHero = new Font("Segoe UI Semibold", 36f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            _fHeroSub = new Font("Segoe UI", 19f * k, FontStyle.Regular, GraphicsUnit.Pixel);
            _fTotalBig = new Font("Segoe UI Semibold", 40f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            _fSmall = new Font("Segoe UI", 13.5f * k, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        private void DrawIdleView(Graphics g, RectangleF area, float k)
        {
            float cardW = Math.Min(940f * k, area.Width - 88f * k);
            float cardH = Math.Min(380f * k, area.Height - 72f * k);
            RectangleF card = new RectangleF(
                area.X + (area.Width - cardW) / 2f,
                area.Y + (area.Height - cardH) / 2f,
                cardW,
                cardH);

            Gfx.FillRoundedRectSS(g, card, 20f * k, Theme.Surface, Theme.Hairline, 1.5f);

            float badgeSize = 90f * k;
            float curY = card.Y + 52f * k;
            float badgeX = card.X + (card.Width - badgeSize) / 2f;
            if (_brandLogo != null)
            {
                int px = Math.Max(36, (int)Math.Round(badgeSize));
                if (_cachedIdleBadge == null || _cachedIdleBadgePx != px)
                {
                    if (_cachedIdleBadge != null) _cachedIdleBadge.Dispose();
                    _cachedIdleBadge = Gfx.CreateRoundedBadge(_brandLogo, px, 22f * k, 6f * k);
                    _cachedIdleBadgePx = px;
                }
                Gfx.FillRoundedRectSS(g, new RectangleF(badgeX - 1.5f, curY - 1.5f, px + 3f, px + 3f), 22f * k, Theme.Surface, Theme.Hairline, 1.5f);
                if (_cachedIdleBadge != null)
                {
                    g.DrawImageUnscaled(_cachedIdleBadge, (int)Math.Round(badgeX), (int)Math.Round(curY));
                }
            }
            else
            {
                RectangleF iconCircle = new RectangleF(badgeX, curY, badgeSize, badgeSize);
                Gfx.FillRoundedRectSS(g, iconCircle, 22f * k, Theme.AccentSoft, Theme.Hairline, 1f);
                float ico = 44f * k;
                Icons.Draw(g, "bag", new RectangleF(iconCircle.X + (badgeSize - ico) / 2f, iconCircle.Y + (badgeSize - ico) / 2f, ico, ico), Theme.Accent, 2.4f);
            }

            curY += badgeSize + 28f * k;
            Gfx.DrawSmoothText(g, "Kính chào quý khách!", _fHero, new RectangleF(card.X + 32f * k, curY, card.Width - 64f * k, 48f * k), Theme.Ink, StringAlignment.Center, StringAlignment.Center);
            curY += 54f * k;
            Gfx.DrawSmoothText(g, "Mời đặt sản phẩm tại quầy để nhân viên quét mã thanh toán.", _fHeroSub, new RectangleF(card.X + 40f * k, curY, card.Width - 80f * k, 32f * k), Theme.Muted, StringAlignment.Center, StringAlignment.Center);

            float footY = card.Bottom - 62f * k;
            using (var pen = new Pen(Theme.Hairline, 1f))
            {
                g.DrawLine(pen, card.X + 40f * k, footY, card.Right - 40f * k, footY);
            }
            string seller = (_state != null && !string.IsNullOrEmpty(_state.SellerName))
                ? ("Thu ngân trực quầy: " + _state.SellerName)
                : "Hệ thống bán hàng & kiểm soát kho RFID";
            Gfx.DrawSmoothText(g, seller, _fSmall, new RectangleF(card.X + 40f * k, footY + 12f * k, card.Width - 80f * k, 34f * k), Theme.Faint, StringAlignment.Center, StringAlignment.Center);
        }

        private void DrawPaidView(Graphics g, RectangleF area, float k)
        {
            float cardW = Math.Min(860f * k, area.Width - 88f * k);
            float cardH = Math.Min(500f * k, area.Height - 72f * k);
            RectangleF card = new RectangleF(
                area.X + (area.Width - cardW) / 2f,
                area.Y + (area.Height - cardH) / 2f,
                cardW,
                cardH);

            Gfx.FillRoundedRectSS(g, card, 20f * k, Theme.Surface, Theme.Success, 2f);

            float circleSz = 92f * k;
            float curY = card.Y + 42f * k;
            RectangleF okCircle = new RectangleF(card.X + (card.Width - circleSz) / 2f, curY, circleSz, circleSz);
            Gfx.FillRoundedRectSS(g, okCircle, circleSz / 2f, Theme.SuccessSoft, Color.Transparent, 1f);
            float ico = 46f * k;
            Icons.Draw(g, "check", new RectangleF(okCircle.X + (circleSz - ico) / 2f, okCircle.Y + (circleSz - ico) / 2f, ico, ico), Theme.Success, 3f);

            curY += circleSz + 24f * k;
            Gfx.DrawSmoothText(g, "THANH TOÁN THÀNH CÔNG!", _fHero, new RectangleF(card.X + 32f * k, curY, card.Width - 64f * k, 46f * k), Theme.Success, StringAlignment.Center, StringAlignment.Center);
            curY += 50f * k;
            Gfx.DrawSmoothText(g, "Cảm ơn quý khách đã mua hàng và hẹn gặp lại!", _fHeroSub, new RectangleF(card.X + 32f * k, curY, card.Width - 64f * k, 30f * k), Theme.Muted, StringAlignment.Center, StringAlignment.Center);
            curY += 50f * k;

            float boxW = card.Width - 96f * k;
            float boxH = 128f * k;
            RectangleF summaryBox = new RectangleF(card.X + 48f * k, curY, boxW, boxH);
            Gfx.FillRoundedRectSS(g, summaryBox, 14f * k, Theme.SurfaceTint, Theme.Hairline, 1f);

            string orderCode = (_state != null && !string.IsNullOrEmpty(_state.OrderCode)) ? _state.OrderCode : "-";
            decimal paidAmt = _state != null ? _state.PayableAmount : 0m;
            int totalQty = _state != null ? _state.TotalItems : 0;

            float colW = (boxW - 48f * k) / 3f;
            DrawStatCell(g, new RectangleF(summaryBox.X + 16f * k, summaryBox.Y + 18f * k, colW, boxH - 36f * k), "Mã hóa đơn", orderCode, Theme.Ink, k);
            DrawStatCell(g, new RectangleF(summaryBox.X + 24f * k + colW, summaryBox.Y + 18f * k, colW, boxH - 36f * k), "Số lượng", totalQty.ToString(CultureInfo.InvariantCulture) + " sản phẩm", Theme.Ink, k);
            DrawStatCell(g, new RectangleF(summaryBox.X + 32f * k + colW * 2f, summaryBox.Y + 18f * k, colW, boxH - 36f * k), "Đã thanh toán", Ui.Money(paidAmt), Theme.Success, k);
        }

        private void DrawStatCell(Graphics g, RectangleF rect, string label, string value, Color valueColor, float k)
        {
            Gfx.DrawSmoothText(g, label, _fSmall, new RectangleF(rect.X, rect.Y, rect.Width, 24f * k), Theme.Faint, StringAlignment.Center, StringAlignment.Center);
            Gfx.DrawSmoothText(g, value, _fCardTitle, new RectangleF(rect.X, rect.Y + 32f * k, rect.Width, rect.Height - 34f * k), valueColor, StringAlignment.Center, StringAlignment.Center);
        }

        private void DrawCartView(Graphics g, RectangleF area, float k)
        {
            float pad = 28f * k;
            float gap = 22f * k;
            float innerW = Math.Max(200f, area.Width - pad * 2f);
            float innerH = Math.Max(200f, area.Height - pad * 2f);
            float leftW = (innerW - gap) * 0.62f;
            float rightW = innerW - gap - leftW;

            RectangleF leftCard = new RectangleF(area.X + pad, area.Y + pad, leftW, innerH);
            RectangleF rightCard = new RectangleF(leftCard.Right + gap, area.Y + pad, rightW, innerH);

            DrawCartItemsCard(g, leftCard, k, false);
            DrawCartSummaryCard(g, rightCard, k);
        }

        private void DrawCheckoutPaymentView(Graphics g, RectangleF area, float k)
        {
            float pad = 28f * k;
            float gap = 22f * k;
            float innerW = Math.Max(200f, area.Width - pad * 2f);
            float innerH = Math.Max(200f, area.Height - pad * 2f);
            float leftW = (innerW - gap) * 0.46f;
            float rightW = innerW - gap - leftW;

            RectangleF leftCard = new RectangleF(area.X + pad, area.Y + pad, leftW, innerH);
            RectangleF rightCard = new RectangleF(leftCard.Right + gap, area.Y + pad, rightW, innerH);

            DrawCheckoutBillSummaryCard(g, leftCard, k);
            DrawQrPaymentCard(g, rightCard, k);
        }

        private void DrawCartItemsCard(Graphics g, RectangleF card, float k, bool compact)
        {
            Gfx.FillRoundedRectSS(g, card, 16f * k, Theme.Surface, Theme.Hairline, 1.2f);

            float pad = 22f * k;
            float topBarH = 54f * k;
            Gfx.DrawSmoothText(g, compact ? "Chi tiết đơn hàng" : "Sản phẩm đã quét", _fCardTitle, new RectangleF(card.X + pad, card.Y + 12f * k, card.Width - pad * 2f - 140f * k, 36f * k), Theme.Ink, StringAlignment.Near, StringAlignment.Center);

            int totalItems = _state != null ? _state.TotalItems : 0;
            string qtyBadge = totalItems.ToString(CultureInfo.InvariantCulture) + " sản phẩm";
            float pillW = Math.Max(110f * k, g.MeasureString(qtyBadge, _fBadge).Width + 24f * k);
            float pillH = 30f * k;
            RectangleF qtyPill = new RectangleF(card.Right - pad - pillW, card.Y + 15f * k, pillW, pillH);
            Gfx.FillRoundedRectSS(g, qtyPill, pillH / 2f, Theme.AccentSoft, Color.Transparent, 1f);
            Gfx.DrawSmoothText(g, qtyBadge, _fBadge, qtyPill, Theme.Accent, StringAlignment.Center, StringAlignment.Center);

            float tblHeaderY = card.Y + topBarH;
            float tblHeaderH = 38f * k;
            using (var hdrBrush = new SolidBrush(Theme.SurfaceTint))
            {
                g.FillRectangle(hdrBrush, card.X + 2f, tblHeaderY, card.Width - 4f, tblHeaderH);
            }
            using (var pen = new Pen(Theme.Hairline, 1f))
            {
                g.DrawLine(pen, card.X + 1f, tblHeaderY, card.Right - 1f, tblHeaderY);
                g.DrawLine(pen, card.X + 1f, tblHeaderY + tblHeaderH, card.Right - 1f, tblHeaderY + tblHeaderH);
            }

            float innerW = card.Width - pad * 2f;
            float cIdx = 44f * k;
            float cQty = compact ? 58f * k : 74f * k;
            float cPrice = compact ? 110f * k : 138f * k;
            float cTotal = compact ? 124f * k : 156f * k;
            float cName = Math.Max(100f * k, innerW - cIdx - cQty - cPrice - cTotal);

            float xIdx = card.X + pad;
            float xName = xIdx + cIdx;
            float xQty = xName + cName;
            float xPrice = xQty + cQty;
            float xTotal = xPrice + cPrice;

            Gfx.DrawSmoothText(g, "#", _fTableHeader, new RectangleF(xIdx, tblHeaderY, cIdx, tblHeaderH), Theme.Muted, StringAlignment.Near, StringAlignment.Center);
            Gfx.DrawSmoothText(g, "Sản phẩm", _fTableHeader, new RectangleF(xName, tblHeaderY, cName, tblHeaderH), Theme.Muted, StringAlignment.Near, StringAlignment.Center);
            Gfx.DrawSmoothText(g, "SL", _fTableHeader, new RectangleF(xQty, tblHeaderY, cQty, tblHeaderH), Theme.Muted, StringAlignment.Center, StringAlignment.Center);
            Gfx.DrawSmoothText(g, "Đơn giá", _fTableHeader, new RectangleF(xPrice, tblHeaderY, cPrice, tblHeaderH), Theme.Muted, StringAlignment.Far, StringAlignment.Center);
            Gfx.DrawSmoothText(g, "Thành tiền", _fTableHeader, new RectangleF(xTotal, tblHeaderY, cTotal, tblHeaderH), Theme.Muted, StringAlignment.Far, StringAlignment.Center);

            float rowsTop = tblHeaderY + tblHeaderH + 4f * k;
            float footerNoticeH = 28f * k;
            float availH = Math.Max(60f * k, card.Bottom - rowsTop - footerNoticeH - 8f * k);
            float rowH = compact ? 54f * k : 64f * k;
            int visibleRows = Math.Max(1, (int)(availH / rowH));
            _lastComputedVisibleRows = visibleRows;

            List<CustomerDisplayLine> lines = (_state != null && _state.Lines != null) ? _state.Lines : new List<CustomerDisplayLine>();
            int maxOffset = Math.Max(0, lines.Count - visibleRows);
            if (_scrollOffset > maxOffset) _scrollOffset = maxOffset;
            if (_scrollOffset < 0) _scrollOffset = 0;

            int end = Math.Min(lines.Count, _scrollOffset + visibleRows);
            for (int i = _scrollOffset; i < end; i++)
            {
                int slot = i - _scrollOffset;
                float ry = rowsTop + slot * rowH;
                var line = lines[i];
                if (slot % 2 == 1)
                {
                    using (var altBrush = new SolidBrush(Theme.SurfaceTint))
                    {
                        g.FillRectangle(altBrush, card.X + 2f, ry, card.Width - 4f, rowH);
                    }
                }
                using (var rowPen = new Pen(Theme.Hairline, 1f))
                {
                    g.DrawLine(rowPen, card.X + pad, ry + rowH - 1f, card.Right - pad, ry + rowH - 1f);
                }

                Gfx.DrawSmoothText(g, (i + 1).ToString(CultureInfo.InvariantCulture), _fRowSub, new RectangleF(xIdx, ry, cIdx, rowH), Theme.Faint, StringAlignment.Near, StringAlignment.Center);

                string itemName = string.IsNullOrEmpty(line.Name) ? line.Sku : line.Name;
                if (!string.IsNullOrEmpty(line.Sku))
                {
                    Gfx.DrawSmoothText(g, itemName, _fRowTitle, new RectangleF(xName, ry + 7f * k, cName - 8f * k, rowH * 0.50f), Theme.Ink, StringAlignment.Near, StringAlignment.Center);
                    Gfx.DrawSmoothText(g, "SKU: " + line.Sku, _fRowSub, new RectangleF(xName, ry + rowH * 0.50f, cName - 8f * k, rowH * 0.42f), Theme.Faint, StringAlignment.Near, StringAlignment.Center);
                }
                else
                {
                    Gfx.DrawSmoothText(g, itemName, _fRowTitle, new RectangleF(xName, ry, cName - 8f * k, rowH), Theme.Ink, StringAlignment.Near, StringAlignment.Center);
                }

                float qPillW = Math.Min(cQty - 10f * k, 48f * k);
                float qPillH = 30f * k;
                RectangleF qRect = new RectangleF(xQty + (cQty - qPillW) / 2f, ry + (rowH - qPillH) / 2f, qPillW, qPillH);
                Gfx.FillRoundedRectSS(g, qRect, 8f * k, Theme.AccentSoft, Color.Transparent, 1f);
                Gfx.DrawSmoothText(g, line.Quantity.ToString(CultureInfo.InvariantCulture), _fRowTitle, qRect, Theme.Accent, StringAlignment.Center, StringAlignment.Center);

                Gfx.DrawSmoothText(g, Ui.Money(line.UnitPrice), _fRowSub, new RectangleF(xPrice, ry, cPrice, rowH), Theme.Muted, StringAlignment.Far, StringAlignment.Center);
                Gfx.DrawSmoothText(g, Ui.Money(line.LineTotal), _fRowMoney, new RectangleF(xTotal, ry, cTotal, rowH), Theme.Ink, StringAlignment.Far, StringAlignment.Center);
            }

            if (lines.Count > visibleRows)
            {
                string hint = string.Format("Hiển thị dòng {0}–{1} / {2} (cuộn chuột để xem thêm)", _scrollOffset + 1, end, lines.Count);
                Gfx.DrawSmoothText(g, hint, _fSmall, new RectangleF(card.X + pad, card.Bottom - footerNoticeH - 4f * k, card.Width - pad * 2f, footerNoticeH), Theme.Faint, StringAlignment.Center, StringAlignment.Center);
            }
        }

        private void DrawCartSummaryCard(Graphics g, RectangleF card, float k)
        {
            Gfx.FillRoundedRectSS(g, card, 16f * k, Theme.Surface, Theme.Hairline, 1.2f);
            float pad = 26f * k;
            float y = card.Y + 18f * k;
            float innerW = card.Width - pad * 2f;

            Gfx.DrawSmoothText(g, "Tóm tắt thanh toán", _fCardTitle, new RectangleF(card.X + pad, y, innerW, 34f * k), Theme.Ink, StringAlignment.Near, StringAlignment.Center);
            y += 42f * k;
            DrawHairline(g, card.X + pad, y, innerW);
            y += 16f * k;

            string custName = (_state != null && !string.IsNullOrEmpty(_state.CustomerName)) ? _state.CustomerName : "Khách lẻ";
            int totalQty = _state != null ? _state.TotalItems : 0;
            decimal sub = _state != null ? _state.SubtotalAmount : 0m;
            decimal disc = _state != null ? _state.DiscountAmount : 0m;
            decimal vatPct = _state != null ? _state.VatPercent : 0m;
            decimal vatAmt = _state != null ? _state.VatAmount : 0m;
            string coupon = _state != null ? (_state.CouponCode ?? "") : "";
            decimal payable = _state != null ? _state.PayableAmount : 0m;

            y = DrawSummaryLine(g, card.X + pad, y, innerW, k, "Khách hàng", custName, Theme.Ink, true);
            y = DrawSummaryLine(g, card.X + pad, y, innerW, k, "Số lượng", totalQty.ToString(CultureInfo.InvariantCulture) + " sản phẩm", Theme.Ink, false);
            y = DrawSummaryLine(g, card.X + pad, y, innerW, k, "Tạm tính", Ui.Money(sub), Theme.Ink, false);

            if (disc > 0m)
            {
                string discLabel = string.IsNullOrEmpty(coupon) ? "Giảm giá" : ("Giảm giá (" + coupon + ")");
                y = DrawSummaryLine(g, card.X + pad, y, innerW, k, discLabel, "-" + Ui.Money(disc), Theme.Success, true);
            }
            if (vatAmt > 0m || vatPct > 0m)
            {
                string vatLabel = vatPct > 0m
                    ? ("Thuế VAT (" + vatPct.ToString("0.##", CultureInfo.InvariantCulture) + "%)")
                    : "Thuế VAT";
                y = DrawSummaryLine(g, card.X + pad, y, innerW, k, vatLabel, "+" + Ui.Money(vatAmt), Theme.Ink, false);
            }

            float totalBoxH = 136f * k;
            float footNoteH = 40f * k;
            float totalBoxY = Math.Max(y + 18f * k, card.Bottom - pad - footNoteH - totalBoxH);
            RectangleF totalBox = new RectangleF(card.X + pad, totalBoxY, innerW, totalBoxH);
            Gfx.FillRoundedRectSS(g, totalBox, 14f * k, Theme.AccentSoft, Theme.Accent, 1.5f);

            Gfx.DrawSmoothText(g, "TỔNG CẦN THANH TOÁN", _fTableHeader, new RectangleF(totalBox.X + 20f * k, totalBox.Y + 18f * k, totalBox.Width - 40f * k, 24f * k), Theme.Muted, StringAlignment.Near, StringAlignment.Center);
            Gfx.DrawSmoothText(g, Ui.Money(payable), _fTotalBig, new RectangleF(totalBox.X + 20f * k, totalBox.Y + 50f * k, totalBox.Width - 40f * k, 64f * k), Theme.Accent, StringAlignment.Near, StringAlignment.Center);

            Gfx.DrawSmoothText(g, "Vui lòng kiểm tra sản phẩm trước khi quét mã thanh toán.", _fSmall, new RectangleF(card.X + pad, totalBox.Bottom + 12f * k, innerW, 28f * k), Theme.Faint, StringAlignment.Center, StringAlignment.Center);
        }

        private void DrawCheckoutBillSummaryCard(Graphics g, RectangleF card, float k)
        {
            decimal disc = _state != null ? _state.DiscountAmount : 0m;
            decimal vatPct = _state != null ? _state.VatPercent : 0m;
            decimal vatAmt = _state != null ? _state.VatAmount : 0m;
            bool showVat = vatAmt > 0m || vatPct > 0m;
            float bottomSummaryH = (172f + (disc > 0m ? 36f : 0f) + (showVat ? 36f : 0f)) * k;
            RectangleF topRect = new RectangleF(card.X, card.Y, card.Width, Math.Max(140f * k, card.Height - bottomSummaryH - 14f * k));
            DrawCartItemsCard(g, topRect, k, true);

            RectangleF sumCard = new RectangleF(card.X, topRect.Bottom + 14f * k, card.Width, card.Height - topRect.Height - 14f * k);
            Gfx.FillRoundedRectSS(g, sumCard, 16f * k, Theme.Surface, Theme.Hairline, 1.2f);

            float pad = 22f * k;
            float innerW = sumCard.Width - pad * 2f;
            float y = sumCard.Y + 14f * k;

            string custName = (_state != null && !string.IsNullOrEmpty(_state.CustomerName)) ? _state.CustomerName : "Khách lẻ";
            decimal sub = _state != null ? _state.SubtotalAmount : 0m;
            string coupon = _state != null ? (_state.CouponCode ?? "") : "";
            decimal payable = _state != null ? _state.PayableAmount : 0m;

            y = DrawSummaryLine(g, sumCard.X + pad, y, innerW, k, "Khách hàng", custName, Theme.Ink, true, 34f * k);
            y = DrawSummaryLine(g, sumCard.X + pad, y, innerW, k, "Tạm tính", Ui.Money(sub), Theme.Ink, false, 34f * k);
            if (disc > 0m)
            {
                string discLabel = string.IsNullOrEmpty(coupon) ? "Giảm giá" : ("Coupon " + coupon);
                y = DrawSummaryLine(g, sumCard.X + pad, y, innerW, k, discLabel, "-" + Ui.Money(disc), Theme.Success, true, 34f * k);
            }
            if (showVat)
            {
                string vatLabel = vatPct > 0m
                    ? ("Thuế VAT (" + vatPct.ToString("0.##", CultureInfo.InvariantCulture) + "%)")
                    : "Thuế VAT";
                y = DrawSummaryLine(g, sumCard.X + pad, y, innerW, k, vatLabel, "+" + Ui.Money(vatAmt), Theme.Ink, false, 34f * k);
            }
            DrawHairline(g, sumCard.X + pad, y + 4f * k, innerW);
            float totalRowY = y + 10f * k;
            float totalRowH = Math.Max(38f * k, sumCard.Bottom - totalRowY - 10f * k);
            Gfx.DrawSmoothText(g, "TỔNG CỘNG", _fCardTitle, new RectangleF(sumCard.X + pad, totalRowY, innerW * 0.44f, totalRowH), Theme.Ink, StringAlignment.Near, StringAlignment.Center);
            Gfx.DrawSmoothText(g, Ui.Money(payable), _fHero, new RectangleF(sumCard.X + pad + innerW * 0.44f, totalRowY, innerW * 0.56f, totalRowH), Theme.Accent, StringAlignment.Far, StringAlignment.Center);
        }

        private void DrawQrPaymentCard(Graphics g, RectangleF card, float k)
        {
            Gfx.FillRoundedRectSS(g, card, 18f * k, Theme.Surface, Theme.Accent, 2f);

            float pad = 28f * k;
            float innerW = card.Width - pad * 2f;
            decimal payable = _state != null ? _state.PayableAmount : 0m;
            string orderCode = _state != null ? (_state.OrderCode ?? "") : "";
            string orderHint = (orderCode == "(TẠM TÍNH)" || string.IsNullOrEmpty(orderCode))
                ? "Thanh toan don hang"
                : ("TT " + orderCode);

            bool showQr = AppConfig.IsBankQrConfigured && payable > 0m;
            string headerBadgeText = showQr ? "QUÉT MÃ VIETQR ĐỂ THANH TOÁN" : "THANH TOÁN ĐƠN HÀNG";
            float badgeH = 38f * k;
            float badgeW = Math.Min(innerW, Math.Max(260f * k, g.MeasureString(headerBadgeText, _fBadge).Width + 44f * k));
            RectangleF badgeRect = new RectangleF(card.X + (card.Width - badgeW) / 2f, card.Y + 24f * k, badgeW, badgeH);
            Gfx.FillRoundedRectSS(g, badgeRect, badgeH / 2f, Theme.AccentSoft, Color.Transparent, 1f);
            Gfx.DrawSmoothText(g, headerBadgeText, _fBadge, badgeRect, Theme.Accent, StringAlignment.Center, StringAlignment.Center);

            if (!showQr)
            {
                float midY = card.Y + card.Height * 0.36f;
                Gfx.DrawSmoothText(g, "Số tiền cần thanh toán", _fHeroSub, new RectangleF(card.X + pad, midY, innerW, 34f * k), Theme.Muted, StringAlignment.Center, StringAlignment.Center);
                Gfx.DrawSmoothText(g, Ui.Money(payable), _fTotalBig, new RectangleF(card.X + pad, midY + 42f * k, innerW, 64f * k), Theme.Accent, StringAlignment.Center, StringAlignment.Center);
                Gfx.DrawSmoothText(g, "Vui lòng thanh toán trực tiếp tại quầy thu ngân.", _fBody, new RectangleF(card.X + pad, midY + 122f * k, innerW, 34f * k), Theme.Faint, StringAlignment.Center, StringAlignment.Center);
                return;
            }

            float amountBlockH = 56f * k;
            float bankBoxH = 142f * k;
            float afterBadgeY = badgeRect.Bottom + 18f * k;
            float maxQrSpaceH = Math.Max(160f, card.Bottom - pad - bankBoxH - 14f * k - amountBlockH - 12f * k - afterBadgeY);
            int qrTargetPx = Math.Max(160, Math.Min((int)Math.Round(390f * k), Math.Min((int)(card.Width * 0.56f), (int)maxQrSpaceH)));
            int framePad = Math.Max(10, (int)Math.Round(14f * k));
            int qrInnerSide = Math.Max(120, qrTargetPx - framePad * 2);

            Bitmap qrBmp = GetOrCreateVietQrBitmap(AppConfig.BankBin, AppConfig.BankAccountNumber, payable, orderHint, qrInnerSide);

            float frameSize = qrInnerSide + framePad * 2;
            float qrTop = afterBadgeY + Math.Max(0f, (maxQrSpaceH - frameSize) * 0.4f);
            RectangleF qrFrame = new RectangleF(card.X + (card.Width - frameSize) / 2f, qrTop, frameSize, frameSize);
            Gfx.FillRoundedRectSS(g, qrFrame, 16f * k, Color.White, Theme.Hairline, 1.5f);

            if (qrBmp != null)
            {
                var prevInterp = g.InterpolationMode;
                var prevOffset = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(qrBmp, new RectangleF(qrFrame.X + framePad, qrFrame.Y + framePad, qrInnerSide, qrInnerSide));
                g.InterpolationMode = prevInterp;
                g.PixelOffsetMode = prevOffset;
            }

            float amtY = qrFrame.Bottom + 14f * k;
            Gfx.DrawSmoothText(g, Ui.Money(payable), _fTotalBig, new RectangleF(card.X + pad, amtY, innerW, amountBlockH), Theme.Accent, StringAlignment.Center, StringAlignment.Center);

            RectangleF bankBox = new RectangleF(card.X + pad, amtY + amountBlockH + 10f * k, innerW, bankBoxH);
            Gfx.FillRoundedRectSS(g, bankBox, 14f * k, Theme.SurfaceTint, Theme.Hairline, 1f);

            string bankShort = GetBankShortDisplay();
            string bankLine = string.IsNullOrEmpty(bankShort) ? AppConfig.BankAccountNumber : (bankShort + "  ·  " + AppConfig.BankAccountNumber);
            string holderLine = string.IsNullOrEmpty(AppConfig.BankAccountName) ? "CHU TAI KHOAN" : AppConfig.BankAccountName;

            float bPad = 20f * k;
            float bInnerW = bankBox.Width - bPad * 2f;
            float rowStep = (bankBoxH - 20f * k) / 3f;
            float by = bankBox.Y + 10f * k;
            DrawBankDetailRow(g, bankBox.X + bPad, by, bInnerW, rowStep, "Ngân hàng / STK", bankLine, k);
            DrawBankDetailRow(g, bankBox.X + bPad, by + rowStep, bInnerW, rowStep, "Chủ tài khoản", holderLine, k);
            DrawBankDetailRow(g, bankBox.X + bPad, by + rowStep * 2f, bInnerW, rowStep, "Nội dung CK", orderHint, k);
        }

        private void DrawBankDetailRow(Graphics g, float x, float y, float w, float h, string label, string val, float k)
        {
            float lw = Math.Min(190f * k, w * 0.42f);
            Gfx.DrawSmoothText(g, label, _fBody, new RectangleF(x, y, lw, h), Theme.Muted, StringAlignment.Near, StringAlignment.Center);
            Gfx.DrawSmoothText(g, val, _fBodyStrong, new RectangleF(x + lw, y, w - lw, h), Theme.Ink, StringAlignment.Far, StringAlignment.Center);
        }

        private float DrawSummaryLine(Graphics g, float x, float y, float w, float k, string label, string val, Color valColor, bool bold, float customRowH = 0f)
        {
            float rowH = customRowH > 0f ? customRowH : 38f * k;
            Gfx.DrawSmoothText(g, label, _fBody, new RectangleF(x, y, w * 0.46f, rowH), Theme.Muted, StringAlignment.Near, StringAlignment.Center);
            Gfx.DrawSmoothText(g, val, bold ? _fBodyStrong : _fBody, new RectangleF(x + w * 0.46f, y, w * 0.54f, rowH), valColor, StringAlignment.Far, StringAlignment.Center);
            return y + rowH + 3f * k;
        }

        private static void DrawHairline(Graphics g, float x, float y, float w)
        {
            using (var pen = new Pen(Theme.Hairline, 1f))
            {
                g.DrawLine(pen, x, y, x + w, y);
            }
        }

        private static string GetBankShortDisplay()
        {
            if (!string.IsNullOrEmpty(AppConfig.BankShortCode)) return AppConfig.BankShortCode;
            var banks = VietQrBuilder.GetSupportedBanks();
            for (int i = 0; i < banks.Count; i++)
            {
                if (string.Equals(banks[i].Bin, AppConfig.BankBin, StringComparison.Ordinal))
                {
                    return banks[i].ShortCode;
                }
            }
            return AppConfig.BankBin ?? "";
        }

        private Bitmap GetOrCreateVietQrBitmap(string bin, string acc, decimal amount, string purpose, int pixelSize)
        {
            string key = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2:0}|{3}|{4}", bin, acc, Math.Round(amount, 0, MidpointRounding.AwayFromZero), purpose, pixelSize);
            if (_cachedQr != null && string.Equals(_cachedQrKey, key, StringComparison.Ordinal))
            {
                return _cachedQr;
            }
            if (_cachedQr != null)
            {
                _cachedQr.Dispose();
                _cachedQr = null;
            }
            _cachedQr = VietQrBuilder.RenderVietQr(bin, acc, amount, purpose, pixelSize);
            _cachedQrKey = key;
            return _cachedQr;
        }

        private void DisposeFonts()
        {
            Font[] fonts =
            {
                _fBadge, _fCardTitle, _fTableHeader,
                _fRowTitle, _fRowSub, _fRowMoney, _fBody, _fBodyStrong, _fHero, _fHeroSub,
                _fTotalBig, _fSmall
            };
            for (int i = 0; i < fonts.Length; i++)
            {
                if (fonts[i] != null) fonts[i].Dispose();
            }
            _fBadge = null;
            _fCardTitle = null;
            _fTableHeader = null;
            _fRowTitle = null;
            _fRowSub = null;
            _fRowMoney = null;
            _fBody = null;
            _fBodyStrong = null;
            _fHero = null;
            _fHeroSub = null;
            _fTotalBig = null;
            _fSmall = null;
            _fontScaleKey = -1;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _paidResetTimer.Stop();
            _paidResetTimer.Dispose();
            if (_cachedIdleBadge != null)
            {
                _cachedIdleBadge.Dispose();
                _cachedIdleBadge = null;
            }
            if (_cachedQr != null)
            {
                _cachedQr.Dispose();
                _cachedQr = null;
            }
            DisposeFonts();
            base.OnFormClosed(e);
        }
    }
}

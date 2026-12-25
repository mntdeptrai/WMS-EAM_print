using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using OpenFileDialog = System.Windows.Forms.OpenFileDialog;
using SaveFileDialog = System.Windows.Forms.SaveFileDialog;

namespace WmsNative
{
    public partial class MainForm : Form
    {
        private int _tabSwitchSeq;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x02000000;
                return cp;
            }
        }

        private void InitializeComponent()
        {
            Size = new Size(1180, 720);
            MinimumSize = new Size(820, 520);
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            WindowState = FormWindowState.Maximized;
            BackColor = Theme.Ground;
            Font = Theme.Body;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;

            try
            {
                var iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
                if (File.Exists(iconPath))
                {
                    Icon = new Icon(iconPath);
                }
                else
                {
                    Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                }

                var logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logo.png");
                if (File.Exists(logoPath))
                {
                    _brandLogo = Image.FromFile(logoPath);
                }
            }
            catch {}

            sidebar = new BufferedPanel { Dock = DockStyle.Left, Width = 264, BackColor = Theme.Rail, Padding = new Padding(0, 0, 1, 0) };
            sidebar.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.RailHairline, 1f))
                {
                    e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
                }
            };

            var brand = new Panel { Dock = DockStyle.Top, Height = 112, BackColor = Theme.Rail };
            _brandPanel = brand;
            brand.Paint += (s, e) =>
            {
                Gfx.Smooth(e.Graphics);
                float sc = e.Graphics.DpiX / 96f;
                bool compactBrand = brand.Width < (int)Math.Round(225f * sc);
                int badgePx = Math.Max(24, (int)Math.Round((compactBrand ? 40f : 54f) * sc));
                int logoX = (int)Math.Round((compactBrand ? 12f : 18f) * sc);
                int logoY = (int)Math.Round((brand.Height - badgePx) / 2f);
                float logoRadius = (compactBrand ? 10f : 13f) * sc;
                if (_brandLogo != null)
                {
                    if (_brandLogoBadge == null || _brandLogoBadgeSize != badgePx)
                    {
                        if (_brandLogoBadge != null) _brandLogoBadge.Dispose();
                        _brandLogoBadge = Gfx.CreateRoundedBadge(_brandLogo, badgePx, logoRadius, 3f * sc);
                        _brandLogoBadgeSize = badgePx;
                    }
                    if (_brandLogoBadge != null)
                    {
                        e.Graphics.DrawImageUnscaled(_brandLogoBadge, logoX, logoY);
                        using (var path = Gfx.Round(new RectangleF(logoX + 0.5f, logoY + 0.5f, badgePx - 1f, badgePx - 1f), logoRadius))
                        using (var pen = new Pen(Theme.RailHairline, 1f))
                        {
                            e.Graphics.DrawPath(pen, path);
                        }
                    }
                }
                else
                {
                    var logoRect = new RectangleF(logoX, logoY, badgePx, badgePx);
                    Gfx.FillRoundedRectSS(e.Graphics, logoRect, logoRadius, Theme.Accent, Color.Transparent, 1f);
                    float iconSz = (compactBrand ? 24f : 32f) * sc;
                    Icons.Draw(e.Graphics, "box", new RectangleF(logoRect.X + (logoRect.Width - iconSz) / 2f, logoRect.Y + (logoRect.Height - iconSz) / 2f, iconSz, iconSz), Color.White, 2.2f);
                }
                float textX = logoX + badgePx + (compactBrand ? 10f : 12f) * sc;
                float textW = Math.Max(40f, brand.Width - textX - 8f * sc);
                string brandSub = AppLicenseManager.Instance.GetBrandSubtitle();
                TextRenderer.DrawText(e.Graphics, "Kho hàng", compactBrand ? Theme.Heading : Theme.Figure, new Rectangle((int)Math.Round(textX), (int)Math.Round(24f * sc), (int)Math.Round(textW), (int)Math.Round(34f * sc)), Theme.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, brandSub, Theme.Label, new Rectangle((int)Math.Round(textX), (int)Math.Round(58f * sc), (int)Math.Round(textW), (int)Math.Round(24f * sc)), Color.FromArgb(194, 65, 12),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            };

            navPos = new NavItem("Bán hàng", "bag");
            navCatalog = new NavItem("Danh mục sản phẩm", "box");
            navInbound = new NavItem("Nhập kho", "inbound");
            navOutbound = new NavItem("Xuất điều chuyển", "outbound");
            navStocktake = new NavItem("Phiếu kiểm kê", "check");
            navPrint = new NavItem("In tem", "printer");
            navCustomers = new NavItem("Khách hàng", "users");
            navCoupons = new NavItem("Coupon", "coupon");
            navAccounts = new NavItem("Tài khoản", "user");
            navReports = new NavItem("Báo cáo tồn kho", "bars");
            navSalesReports = new NavItem("Báo cáo doanh số", "chart");
            navPos.Click += (s, e) => SwitchTab("pos");
            navCatalog.Click += (s, e) => SwitchTab("catalog");
            navInbound.Click += (s, e) => SwitchTab("inbound");
            navOutbound.Click += (s, e) => SwitchTab("outbound");
            navStocktake.Click += (s, e) => SwitchTab("stocktake");
            navPrint.Click += (s, e) => SwitchTab("print");
            navCustomers.Click += (s, e) => SwitchTab("customers");
            navCoupons.Click += (s, e) => SwitchTab("coupons");
            navAccounts.Click += (s, e) => SwitchTab("accounts");
            navReports.Click += (s, e) => SwitchTab("reports");
            navSalesReports.Click += (s, e) => SwitchTab("sales_reports");

            var navStack = new VStack { Dock = DockStyle.Fill, BackColor = Theme.Rail, Padding = new Padding(12, 4, 12, 8), Gap = 2 };
            navStack.HorizontalScroll.Maximum = 0;
            navStack.HorizontalScroll.Enabled = false;
            navStack.HorizontalScroll.Visible = false;
            navStack.AutoScroll = true;
            navStack.Controls.AddRange(new Control[] { navPos, navCatalog, navInbound, navOutbound, navStocktake, navPrint, navCustomers, navCoupons, navAccounts, navReports, navSalesReports });

            var accountHost = new Panel { Dock = DockStyle.Bottom, Height = 76, BackColor = Theme.Rail, Padding = new Padding(14, 10, 14, 8) };
            accountHost.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.RailHairline, 1f))
                {
                    e.Graphics.DrawLine(pen, 12, 0, accountHost.Width - 12, 0);
                }
            };
            var accountInfo = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Rail };
            lblSidebarAccountName = new Label
            {
                Text = "Chưa đăng nhập",
                Dock = DockStyle.Top,
                Height = 26,
                Font = Theme.BodyStrong,
                ForeColor = Theme.Ink,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.BottomLeft
            };
            lblSidebarAccountRole = new Label
            {
                Text = "Phiên bán hàng",
                Dock = DockStyle.Fill,
                Font = Theme.Caption,
                ForeColor = Theme.Muted,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft
            };
            accountInfo.Controls.Add(lblSidebarAccountRole);
            accountInfo.Controls.Add(lblSidebarAccountName);

            btnLogout = new SoftButton("Đăng xuất", ButtonKind.Secondary, null) { Dock = DockStyle.Fill };
            btnLogout.Click += (s, e) => HandleLogout();
            var btnLogoutWrap = new Panel { Dock = DockStyle.Right, Width = Math.Max(120, btnLogout.MeasureWidth() + 8), BackColor = Theme.Rail, Padding = new Padding(6, 7, 0, 7) };
            _btnLogoutWrap = btnLogoutWrap;
            btnLogoutWrap.Controls.Add(btnLogout);

            accountHost.Controls.Add(accountInfo);
            accountHost.Controls.Add(btnLogoutWrap);

            navConfig = new NavItem("Cấu hình", "sliders");
            navConfig.Click += (s, e) => SwitchTab("config");
            configHost = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Theme.Rail, Padding = new Padding(12, 4, 12, 4), Visible = false };
            navConfig.Dock = DockStyle.Fill;
            configHost.Controls.Add(navConfig);

            sidebar.Controls.Add(navStack);
            sidebar.Controls.Add(accountHost);
            sidebar.Controls.Add(configHost);
            sidebar.Controls.Add(brand);

            contentPanel = new BufferedPanel { Dock = DockStyle.Fill, BackColor = Theme.Ground, Padding = new Padding(36, 30, 36, 28) };

            toast = new Toast();

            Controls.Add(contentPanel);
            Controls.Add(sidebar);

            InitPosView();
            InitReturnView();
            InitCatalogView();
            InitInboundView();
            InitInboundHistoryView();
            InitOutboundView();
            InitOutboundHistoryView();
            InitStocktakeView();
            InitPrintView();
            InitCustomersView();
            InitCouponsView();
            InitAccountsView();
            InitReportsView();
            InitSalesReportsView();
            InitConfigView();
        }

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        protected override void WndProc(ref Message m)
        {
            const int WM_DEVICECHANGE = 0x0219;
            const int WM_GETMINMAXINFO = 0x0024;
            const int WM_SETTINGCHANGE = 0x001A;

            base.WndProc(ref m);

            if (m.Msg == WM_DEVICECHANGE)
            {
                RfidManager.Instance.NotifyDeviceChanged();
            }
            else if (m.Msg == WM_SETTINGCHANGE)
            {
                try
                {
                    if (WindowState == FormWindowState.Maximized)
                    {
                        WindowState = FormWindowState.Normal;
                        WindowState = FormWindowState.Maximized;
                    }
                }
                catch {}
            }
            else if (m.Msg == WM_GETMINMAXINFO)
            {
                try
                {
                    var wa = Screen.FromHandle(m.HWnd).WorkingArea;
                    int bx = GetSystemMetrics(32) + GetSystemMetrics(92);
                    int by = GetSystemMetrics(33) + GetSystemMetrics(92);
                    var mmi = (MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO));
                    mmi.ptMaxPosition.x = wa.X - bx;
                    mmi.ptMaxPosition.y = wa.Y - by;
                    mmi.ptMaxSize.x = wa.Width + 2 * bx;
                    mmi.ptMaxSize.y = wa.Height + 2 * by;
                    mmi.ptMaxTrackSize.x = mmi.ptMaxSize.x;
                    mmi.ptMaxTrackSize.y = mmi.ptMaxSize.y;
                    Marshal.StructureToPtr(mmi, m.LParam, true);
                }
                catch {}
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (_configRfidTimer != null)
            {
                if (Visible && IsActivePage(panelConfig))
                {
                    RefreshConfigHardwareStatus();
                    _configRfidTimer.Start();
                }
                else
                {
                    _configRfidTimer.Stop();
                }
            }
        }

        private void EnsurePageAttached(Panel page)
        {
            if (page == null) return;
            if (!_dpiScaledPages.Contains(page))
            {
                _dpiScaledPages.Add(page);
                float factor = CurrentAutoScaleDimensions.Width / 96f;
                if (factor > 1.01f)
                {
                    page.Scale(new SizeF(factor, factor));
                }
            }
            if (page.Parent != contentPanel)
            {
                contentPanel.Controls.Add(page);
            }
        }

        private void ApplyLicenseTierUi()
        {
            var lic = AppLicenseManager.Instance;
            bool allowPos = lic.HasPosFeature;
            bool allowPrint = lic.HasPrintFeature;
            if (navPos != null) navPos.Visible = allowPos;
            if (navPrint != null) navPrint.Visible = allowPrint;
            Control navHost = navCatalog != null ? navCatalog.Parent : null;
            if (navHost != null) navHost.PerformLayout();
            this.Text = "Kho hàng · " + lic.GetBrandSubtitle();
            if (_brandPanel != null && !_brandPanel.IsDisposed) _brandPanel.Invalidate();
            if (!allowPos && _customerDisplay != null && !_customerDisplay.IsDisposed)
            {
                _customerDisplay.HideDisplay();
            }
            if (!allowPos && (IsActivePage(panelPos) || IsActivePage(panelReturn)))
            {
                SwitchTab("catalog");
            }
            else if (!allowPrint && IsActivePage(panelPrint))
            {
                SwitchTab(lic.GetDefaultTab());
            }
        }

        private void SwitchTab(string tab)
        {
            var lic = AppLicenseManager.Instance;
            if ((tab == "pos" || tab == "return") && !lic.HasPosFeature)
            {
                tab = "catalog";
            }
            if (tab == "print" && !lic.HasPrintFeature)
            {
                tab = lic.GetDefaultTab();
            }
            if ((tab == "accounts" || tab == "reports" || tab == "sales_reports" || tab == "config") && !IsAdmin())
            {
                tab = lic.GetDefaultTab();
            }
            if (tab != "config" && _configRfidTimer != null)
            {
                _configRfidTimer.Stop();
            }

            Panel targetPanel = panelPos;
            NavItem targetNav = navPos;

            if (tab == "return")
            {
                targetPanel = panelReturn;
                targetNav = navPos;
            }
            else if (tab == "catalog")
            {
                targetPanel = panelCatalog;
                targetNav = navCatalog;
            }
            else if (tab == "inbound")
            {
                targetPanel = panelInbound;
                targetNav = navInbound;
            }
            else if (tab == "inbound_history")
            {
                targetPanel = panelInboundHistory;
                targetNav = navInbound;
            }
            else if (tab == "outbound")
            {
                targetPanel = panelOutbound;
                targetNav = navOutbound;
            }
            else if (tab == "outbound_history")
            {
                targetPanel = panelOutboundHistory;
                targetNav = navOutbound;
            }
            else if (tab == "stocktake")
            {
                targetPanel = panelStocktake;
                targetNav = navStocktake;
            }
            else if (tab == "print")
            {
                targetPanel = panelPrint;
                targetNav = navPrint;
            }
            else if (tab == "customers")
            {
                targetPanel = panelCustomers;
                targetNav = navCustomers;
            }
            else if (tab == "coupons")
            {
                targetPanel = panelCoupons;
                targetNav = navCoupons;
            }
            else if (tab == "accounts")
            {
                targetPanel = panelAccounts;
                targetNav = navAccounts;
            }
            else if (tab == "reports")
            {
                targetPanel = panelReports;
                targetNav = navReports;
            }
            else if (tab == "sales_reports")
            {
                targetPanel = panelSalesReports;
                targetNav = navSalesReports;
            }
            else if (tab == "config")
            {
                targetPanel = panelConfig;
                targetNav = navConfig;
            }
            else
            {
                tab = "pos";
            }

            var navs = new[] { navPos, navCatalog, navInbound, navOutbound, navStocktake, navPrint, navCustomers, navCoupons, navAccounts, navReports, navSalesReports, navConfig };
            for (int i = 0; i < navs.Length; i++)
            {
                var n = navs[i];
                if (n == null) continue;
                bool shouldBeActive = (n == targetNav);
                if (n.Active != shouldBeActive) n.Active = shouldBeActive;
            }

            if (_activePagePanel != targetPanel)
            {
                contentPanel.SuspendLayout();
                bool frozen = Ui.BeginFreezeRedraw(contentPanel);
                try
                {
                    if (_activePagePanel != null) _activePagePanel.Visible = false;
                    if (targetPanel != null)
                    {
                        EnsurePageAttached(targetPanel);
                        targetPanel.Visible = true;
                        targetPanel.BringToFront();
                    }
                    _activePagePanel = targetPanel;
                }
                finally
                {
                    contentPanel.ResumeLayout(true);
                    Ui.EndFreezeRedraw(contentPanel, frozen);
                }
            }

            int seq = ++_tabSwitchSeq;
            MethodInvoker loadTab = delegate
            {
                if (IsDisposed || seq != _tabSwitchSeq) return;
                if (tab == "pos")
                {
                    if (_posCart.Count == 0) _posScannedEpcs.Clear();
                    LoadCatalogData();
                    LoadPosCustomers();
                }
                else if (tab == "return")
                {
                    if (_returnCart.Count == 0) _returnScannedEpcs.Clear();
                    LoadCatalogData();
                }
                else if (tab == "catalog")
                {
                    LoadCatalogData();
                }
                else if (tab == "inbound")
                {
                    LoadInboundData();
                }
                else if (tab == "inbound_history")
                {
                    LoadInboundHistoryData();
                }
                else if (tab == "outbound")
                {
                    LoadOutboundData();
                }
                else if (tab == "outbound_history")
                {
                    LoadOutboundHistoryData();
                }
                else if (tab == "stocktake")
                {
                    LoadStocktakeData();
                }
                else if (tab == "print")
                {
                    if (_printPage != null) _printPage.RefreshActiveData();
                }
                else if (tab == "customers")
                {
                    LoadCustomersData();
                }
                else if (tab == "coupons")
                {
                    LoadCouponsData();
                }
                else if (tab == "accounts")
                {
                    LoadAccountsData();
                }
                else if (tab == "reports")
                {
                    if (scrollReports != null) scrollReports.AutoScrollPosition = new Point(0, 0);
                    LoadReportsData();
                }
                else if (tab == "sales_reports")
                {
                    if (scrollSalesReports != null) scrollSalesReports.AutoScrollPosition = new Point(0, 0);
                    LoadSalesReportsData();
                }
                else if (tab == "config")
                {
                    RefreshConfigScreenList();
                    LoadConfigInputsFromSaved();
                    RefreshConfigHardwareListsAsync();
                    RefreshConfigHardwareStatus();
                    RefreshConfigLicenseSummary();
                    if (_configScrollBody != null) _configScrollBody.AutoScrollPosition = new Point(0, 0);
                    SyncConfigPanelLayout();
                    if (_configRfidTimer != null && Visible) _configRfidTimer.Start();
                }
            };
            if (IsHandleCreated) BeginInvoke(loadTab);
            else loadTab();
        }

        private void InitPrintView()
        {
            panelPrint = NewPage();
            _printPage = new LabelPrintPage(delegate(string msg, bool err)
            {
                if (toast != null) toast.Notify(contentPanel, msg, err);
            });
            panelPrint.Controls.Add(_printPage);
        }

        private static Panel NewPage()
        {
            return new BufferedPanel { Dock = DockStyle.Fill, BackColor = Theme.Ground };
        }

        private static Panel Spacer(int width, int height, DockStyle dock)
        {
            return new SpacerPanel { Dock = dock, Width = width, Height = height };
        }

        private static TableLayoutPanel Columns(ColumnStyle left, ColumnStyle right)
        {
            var table = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.Ground,
                Margin = Padding.Empty
            };
            table.ColumnStyles.Add(left);
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18f));
            table.ColumnStyles.Add(right);
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            if (left.SizeType == SizeType.Percent && right.SizeType == SizeType.Percent)
            {
                float leftPct = left.Width;
                float rightPct = right.Width;
                bool stacked = false;
                table.SizeChanged += (s, e) =>
                {
                    if (table.Width <= 0) return;
                    bool wantStacked = table.Width < Ui.Scale(920);
                    if (wantStacked == stacked) return;
                    Control leftCtrl = table.GetControlFromPosition(0, 0);
                    Control rightCtrl = stacked ? table.GetControlFromPosition(0, 2) : table.GetControlFromPosition(2, 0);
                    if (leftCtrl == null || rightCtrl == null) return;
                    stacked = wantStacked;
                    table.SuspendLayout();
                    table.Controls.Clear();
                    table.ColumnStyles.Clear();
                    table.RowStyles.Clear();
                    if (stacked)
                    {
                        table.ColumnCount = 1;
                        table.RowCount = 3;
                        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                        table.RowStyles.Add(new RowStyle(SizeType.Percent, 48f));
                        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 12f));
                        table.RowStyles.Add(new RowStyle(SizeType.Percent, 52f));
                        table.Controls.Add(leftCtrl, 0, 0);
                        table.Controls.Add(rightCtrl, 0, 2);
                    }
                    else
                    {
                        table.ColumnCount = 3;
                        table.RowCount = 1;
                        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, leftPct));
                        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18f));
                        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, rightPct));
                        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                        table.Controls.Add(leftCtrl, 0, 0);
                        table.Controls.Add(rightCtrl, 2, 0);
                    }
                    table.ResumeLayout(true);
                };
            }
            return table;
        }

        private void ApplyResponsiveLayout()
        {
            if (sidebar == null || contentPanel == null || ClientSize.Width <= 0) return;
            float dpiScale = Math.Max(1f, Ui.Scale(100) / 100f);
            int logicalW = (int)Math.Round(ClientSize.Width / dpiScale);
            int tier = logicalW < 1080 ? 0 : (logicalW < 1320 ? 1 : 2);
            if (tier == _lastResponsiveTier) return;
            _lastResponsiveTier = tier;

            int sidebarW = tier == 0 ? Ui.Scale(198) : (tier == 1 ? Ui.Scale(224) : Ui.Scale(264));
            Padding contentPad = tier == 0
                ? new Padding(Ui.Scale(12), Ui.Scale(10), Ui.Scale(12), Ui.Scale(12))
                : (tier == 1
                    ? new Padding(Ui.Scale(20), Ui.Scale(16), Ui.Scale(20), Ui.Scale(16))
                    : new Padding(Ui.Scale(32), Ui.Scale(24), Ui.Scale(32), Ui.Scale(24)));
            float posRightW = tier == 0 ? Ui.Scale(296) : (tier == 1 ? Ui.Scale(340) : Ui.Scale(400));
            float returnRightW = tier == 0 ? Ui.Scale(286) : (tier == 1 ? Ui.Scale(320) : Ui.Scale(380));
            int filterW = tier == 0 ? Ui.Scale(196) : (tier == 1 ? Ui.Scale(224) : Ui.Scale(276));

            SuspendLayout();
            try
            {
                if (sidebar.Width != sidebarW) sidebar.Width = sidebarW;
                if (contentPanel.Padding != contentPad) contentPanel.Padding = contentPad;
                if (_btnLogoutWrap != null && btnLogout != null)
                {
                    int logoutW = tier == 0
                        ? Math.Max(Ui.Scale(88), btnLogout.MeasureWidth() - Ui.Scale(6))
                        : (tier == 1
                            ? Math.Max(Ui.Scale(100), btnLogout.MeasureWidth())
                            : Math.Max(Ui.Scale(116), btnLogout.MeasureWidth() + Ui.Scale(8)));
                    if (_btnLogoutWrap.Width != logoutW) _btnLogoutWrap.Width = logoutW;
                }
                if (_posBody != null && _posBody.ColumnStyles.Count >= 3)
                {
                    _posBody.ColumnStyles[2].Width = posRightW;
                }
                if (_returnBody != null && _returnBody.ColumnStyles.Count >= 3)
                {
                    _returnBody.ColumnStyles[2].Width = returnRightW;
                }
                if (_invFilterPanel != null && _invFilterPanel.Width != filterW)
                {
                    _invFilterPanel.Width = filterW;
                }
                if (_salesFilterPanel != null && _salesFilterPanel.Width != filterW)
                {
                    _salesFilterPanel.Width = filterW;
                }
            }
            finally
            {
                ResumeLayout(true);
            }
        }

        private static void BindResponsiveSearchWidth(Panel searchRow, Control search, Control rightControl)
        {
            Action sync = () =>
            {
                if (searchRow == null || search == null || searchRow.ClientSize.Width <= 0) return;
                int rightReserved = rightControl != null && rightControl.Visible ? rightControl.Width + Ui.Scale(16) : 0;
                int maxW = Ui.Scale(500);
                int avail = searchRow.ClientSize.Width - rightReserved;
                int target = Math.Min(maxW, Math.Max(Ui.Scale(160), avail));
                if (search.Width != target) search.Width = target;
            };
            searchRow.SizeChanged += (s, e) => sync();
            sync();
        }

        private static TableLayoutPanel TwoColRow(Control left, Control right, int height)
        {
            var table = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = height,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.Ground,
                Margin = Padding.Empty
            };
            left.Dock = DockStyle.Fill;
            right.Dock = DockStyle.Fill;
            bool stacked = false;
            Action<bool> apply = (isStacked) =>
            {
                table.SuspendLayout();
                table.Controls.Clear();
                table.ColumnStyles.Clear();
                table.RowStyles.Clear();
                if (isStacked)
                {
                    table.ColumnCount = 1;
                    table.RowCount = 3;
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                    table.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
                    table.RowStyles.Add(new RowStyle(SizeType.Absolute, 14f));
                    table.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
                    table.Controls.Add(left, 0, 0);
                    table.Controls.Add(right, 0, 2);
                    table.Height = height * 2 + 14;
                }
                else
                {
                    table.ColumnCount = 3;
                    table.RowCount = 1;
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 16f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
                    table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                    table.Controls.Add(left, 0, 0);
                    table.Controls.Add(right, 2, 0);
                    table.Height = height;
                }
                table.ResumeLayout(true);
            };
            apply(false);
            table.SizeChanged += (s, e) =>
            {
                if (table.Width <= 0) return;
                bool wantStacked = table.Width < Ui.Scale(680);
                if (wantStacked != stacked)
                {
                    stacked = wantStacked;
                    apply(stacked);
                }
            };
            return table;
        }

        private static TableLayoutPanel FourColRow(Control c1, Control c2, Control c3, Control c4, int height)
        {
            var table = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = height,
                ColumnCount = 7,
                RowCount = 1,
                BackColor = Theme.Ground,
                Margin = Padding.Empty
            };
            c1.Dock = DockStyle.Fill;
            c2.Dock = DockStyle.Fill;
            c3.Dock = DockStyle.Fill;
            c4.Dock = DockStyle.Fill;
            bool compact = false;
            Action<bool> apply = (isCompact) =>
            {
                table.SuspendLayout();
                table.Controls.Clear();
                table.ColumnStyles.Clear();
                table.RowStyles.Clear();
                if (isCompact)
                {
                    table.ColumnCount = 3;
                    table.RowCount = 3;
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
                    table.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
                    table.RowStyles.Add(new RowStyle(SizeType.Absolute, 10f));
                    table.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
                    table.Controls.Add(c1, 0, 0);
                    table.Controls.Add(c2, 2, 0);
                    table.Controls.Add(c3, 0, 2);
                    table.Controls.Add(c4, 2, 2);
                    table.Height = height * 2 + 10;
                }
                else
                {
                    table.ColumnCount = 7;
                    table.RowCount = 1;
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12f));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
                    table.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                    table.Controls.Add(c1, 0, 0);
                    table.Controls.Add(c2, 2, 0);
                    table.Controls.Add(c3, 4, 0);
                    table.Controls.Add(c4, 6, 0);
                    table.Height = height;
                }
                table.ResumeLayout(true);
            };
            apply(false);
            table.SizeChanged += (s, e) =>
            {
                if (table.Width <= 0) return;
                bool wantCompact = table.Width < Ui.Scale(740);
                if (wantCompact != compact)
                {
                    compact = wantCompact;
                    apply(compact);
                }
            };
            return table;
        }

        private static Card GridCard(DataGridView grid)
        {
            var card = new Card { Padding = new Padding(1, 1, 1, 10) };
            card.Controls.Add(grid);
            return card;
        }

        private static void EnsureResponsiveGridColumns(DataGridView grid)
        {
            if (grid == null || grid.AccessibleDescription == "resp_cols") return;
            grid.AccessibleDescription = "resp_cols";
            grid.SizeChanged += (s, e) =>
            {
                int avail = grid.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
                if (avail <= 120 || grid.Columns.Count == 0) return;
                int fixedTotal = 0;
                int fillMinTotal = 0;
                for (int i = 0; i < grid.Columns.Count; i++)
                {
                    var c = grid.Columns[i];
                    if (!c.Visible) continue;
                    if (c.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill)
                    {
                        fillMinTotal += Math.Max(80, c.MinimumWidth);
                    }
                    else if (c.Tag is int)
                    {
                        fixedTotal += (int)c.Tag;
                    }
                }
                if (fixedTotal <= 0) return;
                float scale = 1f;
                int need = fixedTotal + fillMinTotal;
                if (need > avail)
                {
                    int targetFixed = Math.Max(fixedTotal / 2, avail - fillMinTotal);
                    scale = Math.Max(0.62f, Math.Min(1f, (float)targetFixed / fixedTotal));
                }
                for (int i = 0; i < grid.Columns.Count; i++)
                {
                    var c = grid.Columns[i];
                    if (!c.Visible || c.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill || !(c.Tag is int)) continue;
                    int baseW = (int)c.Tag;
                    int targetW = Math.Max(46, (int)Math.Round(baseW * scale));
                    if (c.Width != targetW) c.Width = targetW;
                }
            };
        }

        private static void AddColumn(DataGridView grid, string name, string header, int width, bool fill, bool right)
        {
            var col = new DataGridViewTextBoxColumn { Name = name, HeaderText = header, SortMode = DataGridViewColumnSortMode.NotSortable };
            if (fill)
            {
                col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                col.MinimumWidth = 100;
            }
            else
            {
                col.Width = width;
                col.Tag = width;
            }
            if (right) Ui.AlignRight(col);
            grid.Columns.Add(col);
            EnsureResponsiveGridColumns(grid);
        }

        private static void AddImageColumn(DataGridView grid, string name, string header, int width)
        {
            var col = new DataGridViewImageColumn
            {
                Name = name,
                HeaderText = header,
                Width = width,
                ImageLayout = DataGridViewImageCellLayout.Normal,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            col.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            grid.Columns.Add(col);
        }

        private static Panel KeyValueRow(string key, out Label value)
        {
            var row = new Panel { Height = 28, BackColor = Theme.Surface };
            var k = new Label { Text = key, Dock = DockStyle.Left, AutoSize = false, Width = 148, Font = Theme.Body, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft };
            value = new Label { Dock = DockStyle.Fill, AutoSize = false, Font = Theme.BodyStrong, ForeColor = Theme.Ink, TextAlign = ContentAlignment.MiddleRight };
            row.Controls.Add(value);
            row.Controls.Add(k);
            return row;
        }

        private static Panel Divider()
        {
            return new Panel { Height = 1, BackColor = Theme.Hairline };
        }

        private static Label Caption(string text)
        {
            return new Label { Text = text, AutoSize = false, Height = 24, Font = Theme.Small, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft };
        }

        private static string StatusText(string raw)
        {
            switch ((raw ?? "").ToUpperInvariant())
            {
                case "DRAFT":
                case "PENDING":
                    return "Chờ soạn hàng";
                case "COMPLETED":
                case "DISPATCHED":
                    return "Đã xuất kho";
                default:
                    return raw;
            }
        }

        private void InitPosView()
        {
            panelPos = NewPage();
            var header = new PageHeader("Bán hàng", "Quét thẻ RFID hoặc mã vạch để thêm sản phẩm vào giỏ hàng.");
            btnPosCustomerDisplay = new SoftButton("Màn hình khách", ButtonKind.Secondary, "monitor");
            btnPosCustomerDisplay.Click += (s, e) => ToggleCustomerDisplayFromPos();
            var btnOpenReturn = new SoftButton("Hoàn hàng", ButtonKind.Secondary, "return");
            btnOpenReturn.Click += (s, e) =>
            {
                var confirm = MessageBox.Show(
                    this,
                    "Bạn có chắc chắn muốn chuyển sang màn hình Hoàn hàng?",
                    "Xác nhận hoàn hàng",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (confirm == DialogResult.Yes)
                {
                    SwitchTab("return");
                }
            };
            header.AddAction(btnPosCustomerDisplay);
            header.AddAction(btnOpenReturn);
            UpdateCustomerDisplayButtonText();

            var body = Columns(new ColumnStyle(SizeType.Percent, 100f), new ColumnStyle(SizeType.Absolute, 400f));
            _posBody = body;

            gridPosCart = Ui.CreateGrid("Giỏ hàng đang trống", "Quét thẻ RFID hoặc mã hàng để thêm vào đơn hàng.");
            gridPosCart.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    HandleRemoveCartItem();
                }
            };
            gridPosCart.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) HandleEditCartQuantity();
            };
            var cartMenu = new ContextMenuStrip();
            var miCartQty = cartMenu.Items.Add("Sửa số lượng...");
            miCartQty.Click += (s, e) => HandleEditCartQuantity();
            var miCartDel = cartMenu.Items.Add("Xóa dòng này khỏi đơn hàng");
            miCartDel.Click += (s, e) => HandleRemoveCartItem();
            gridPosCart.ContextMenuStrip = cartMenu;

            AddColumn(gridPosCart, "stt", "STT", 64, false, false);
            AddColumn(gridPosCart, "sku", "Mã SKU", 165, false, false);
            AddColumn(gridPosCart, "name", "Tên sản phẩm", 0, true, false);
            AddColumn(gridPosCart, "qty", "SL", 90, false, true);
            AddColumn(gridPosCart, "price", "Đơn giá", 140, false, true);
            AddColumn(gridPosCart, "total", "Thành tiền", 160, false, true);
            body.Controls.Add(GridCard(gridPosCart), 0, 0);

            var summaryCard = new Card { Padding = new Padding(1) };
            var summaryScroll = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            var stack = new VStack { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(22, 20, 22, 20), Gap = 10 };
            var heading = new Label { Text = "Đơn hàng", AutoSize = false, Height = 30, Font = Theme.Heading, ForeColor = Theme.Ink };

            var custRow = new TableLayoutPanel { Height = 44, ColumnCount = 3, RowCount = 1, BackColor = Theme.Surface, Margin = Padding.Empty, Padding = Padding.Empty };
            custRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            custRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            custRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46f));
            custRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            cmbPosCustomer = new SoftSearchSelect
            {
                Dock = DockStyle.Fill,
                Placeholder = "Khách lẻ · Tìm tên, SĐT",
                EmptyMatchText = "Không tìm thấy khách hàng phù hợp"
            };
            cmbPosCustomer.Items.Add(new ComboBoxItem("", "Khách lẻ"));
            cmbPosCustomer.SelectedIndex = 0;
            cmbPosCustomer.SelectedIndexChanged += (s, e) =>
            {
                if (!_posUpdatingCustomers && _posCart.Count > 0)
                {
                    TriggerPosCouponRefresh();
                }
                if (!_posUpdatingCustomers)
                {
                    RefreshCustomerDisplayCart(false);
                }
            };
            var btnQuickAddCust = new SoftButton("+", ButtonKind.Secondary, null) { Dock = DockStyle.Fill };
            btnQuickAddCust.Click += (s, e) => ShowCustomerDialog(null, (savedId) => LoadPosCustomers(savedId));
            custRow.Controls.Add(cmbPosCustomer, 0, 0);
            custRow.Controls.Add(new Panel { BackColor = Theme.Surface }, 1, 0);
            custRow.Controls.Add(btnQuickAddCust, 2, 0);

            var couponRow = new TableLayoutPanel { Height = 44, ColumnCount = 3, RowCount = 1, BackColor = Theme.Surface, Margin = Padding.Empty, Padding = Padding.Empty };
            couponRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            couponRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            couponRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110f));
            couponRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            txtPosCoupon = new SoftInput(null) { Dock = DockStyle.Fill, Placeholder = "Nhập mã coupon" };
            txtPosCoupon.Box.CharacterCasing = CharacterCasing.Upper;
            txtPosCoupon.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    HandleApplyPosCoupon();
                }
            };
            btnPosApplyCoupon = new SoftButton("Áp dụng", ButtonKind.Secondary, null) { Dock = DockStyle.Fill };
            btnPosApplyCoupon.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_appliedPosCouponCode) &&
                    string.Equals(txtPosCoupon.Text.Trim(), _appliedPosCouponCode, StringComparison.OrdinalIgnoreCase))
                {
                    _posCouponManualOverride = true;
                    ClearPosCoupon(true);
                }
                else
                {
                    HandleApplyPosCoupon();
                }
            };
            couponRow.Controls.Add(txtPosCoupon, 0, 0);
            couponRow.Controls.Add(new Panel { BackColor = Theme.Surface }, 1, 0);
            couponRow.Controls.Add(btnPosApplyCoupon, 2, 0);

            lblPosCouponInfo = new Label { Text = "", AutoSize = false, Height = 38, Font = Theme.Small, ForeColor = Theme.Success, TextAlign = ContentAlignment.TopLeft, Visible = false };

            Label sellerValue;
            var sellerRow = KeyValueRow("Nhân viên bán", out sellerValue);
            lblPosSeller = sellerValue;
            UpdatePosSellerLabel();

            Label itemsValue;
            var itemsRow = KeyValueRow("Số lượng", out itemsValue);
            lblPosTotalItems = itemsValue;
            lblPosTotalItems.Text = "0";

            Label subtotalValue;
            var subtotalRow = KeyValueRow("Tạm tính", out subtotalValue);
            lblPosSubtotalAmount = subtotalValue;
            lblPosSubtotalAmount.Text = Ui.Money(0m);

            Label discountValue;
            var discountRow = KeyValueRow("Giảm giá", out discountValue);
            lblPosDiscountAmount = discountValue;
            lblPosDiscountAmount.Text = Ui.Money(0m);
            lblPosDiscountAmount.ForeColor = Theme.Muted;

            Label vatValue;
            _posVatRow = KeyValueRow("Thuế VAT", out vatValue);
            lblPosVatAmount = vatValue;
            lblPosVatAmount.Text = Ui.Money(0m);
            lblPosVatAmount.ForeColor = Theme.Muted;
            _posVatRow.Visible = AppConfig.VatRate > 0m;

            lblPosTotalAmount = new Label { Text = Ui.Money(0m), AutoSize = false, Height = 48, Font = Theme.Total, ForeColor = Theme.Ink, TextAlign = ContentAlignment.MiddleLeft };
            var btnCheckout = new SoftButton("Thanh toán", ButtonKind.Primary, "check") { Height = 48 };
            btnCheckout.Click += (s, e) => HandlePosCheckout();
            var btnPreviewBill = new SoftButton("Xem trước bill", ButtonKind.Secondary, "receipt") { Height = 42 };
            btnPreviewBill.Click += (s, e) =>
            {
                if (_posCart.Count == 0)
                {
                    Notify("Giỏ hàng đang trống để xem trước hóa đơn.", true);
                    return;
                }
                ShowSalesBillPreviewDialog(BuildDraftBillData(), true);
            };
            var btnRemoveLine = new SoftButton("Xóa dòng đã chọn", ButtonKind.DangerGhost, "trash") { Height = 42 };
            btnRemoveLine.Click += (s, e) => HandleRemoveCartItem();
            var btnClear = new SoftButton("Làm mới giỏ hàng", ButtonKind.Secondary, null) { Height = 42 };
            btnClear.Click += (s, e) =>
            {
                _posCart.Clear();
                _posScannedEpcs.Clear();
                _posCouponManualOverride = false;
                ClearPosCoupon(false);
                UpdatePosDisplay(false);
                RefreshCustomerDisplayCart(true);
            };
            stack.Controls.AddRange(new Control[]
            {
                heading,
                sellerRow,
                new Field("Khách hàng", custRow),
                new Field("Mã giảm giá (Coupon)", couponRow),
                lblPosCouponInfo,
                Divider(),
                itemsRow,
                subtotalRow,
                discountRow,
                _posVatRow,
                Divider(),
                Caption("Tổng thanh toán"),
                lblPosTotalAmount,
                btnCheckout,
                btnPreviewBill,
                btnRemoveLine,
                btnClear
            });
            summaryScroll.Controls.Add(stack);
            summaryCard.Controls.Add(summaryScroll);
            body.Controls.Add(summaryCard, 2, 0);

            panelPos.Controls.Add(body);
            panelPos.Controls.Add(header);
        }

        private static int DrawSalesBill(Graphics g, int width, Dictionary<string, object> bill, bool isDraft, bool measureOnly)
        {
            Gfx.Smooth(g);
            float sc = (g.PageUnit == GraphicsUnit.Pixel && g.DpiX > 96f) ? (g.DpiX / 96f) : 1f;
            float pad = 20f * sc;
            float innerW = Math.Max(200f * sc, width - pad * 2f);
            float y = 20f * sc;

            using (var fTitle = new Font("Segoe UI Semibold", 14f, FontStyle.Bold))
            using (var fSub = new Font("Segoe UI", 9.5f, FontStyle.Regular))
            using (var fBody = new Font("Segoe UI", 10f, FontStyle.Regular))
            using (var fBold = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
            using (var fTotal = new Font("Segoe UI Semibold", 12.5f, FontStyle.Bold))
            using (var brushInk = new SolidBrush(Theme.Ink))
            using (var brushMuted = new SolidBrush(Theme.Muted))
            using (var brushWarn = new SolidBrush(Theme.Warn))
            using (var brushSuccess = new SolidBrush(Theme.Success))
            using (var penLine = new Pen(Theme.Hairline, 1f))
            using (var penDash = new Pen(Theme.InputBorder, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
            using (var sfCenter = new StringFormat { Alignment = StringAlignment.Center })
            using (var sfRight = new StringFormat { Alignment = StringAlignment.Far })
            using (var sfLeft = new StringFormat { Alignment = StringAlignment.Near })
            {
                if (!measureOnly)
                {
                    g.DrawString("HÓA ĐƠN BÁN HÀNG", fTitle, brushInk, new RectangleF(pad, y, innerW, 26f * sc), sfCenter);
                }
                y += 26f * sc;
                string subText = isDraft ? "BẢN XEM TRƯỚC (CHƯA THANH TOÁN)" : "WMS & EAM · PHIẾU THANH TOÁN";
                if (!measureOnly)
                {
                    g.DrawString(subText, fSub, isDraft ? brushWarn : brushMuted, new RectangleF(pad, y, innerW, 20f * sc), sfCenter);
                }
                y += 25f * sc;

                if (!measureOnly) g.DrawLine(penDash, pad, y, pad + innerW, y);
                y += 10f * sc;

                string code = SafeString(bill, "order_code", SafeString(bill, "code", "-"));
                string timeText = FormatStocktakeTime(SafeString(bill, "created_at", DateTime.Now.ToString("s")));
                string seller = SafeString(bill, "salesperson_name");
                string cust = SafeString(bill, "customer_name", "Khách lẻ");
                string coupon = SafeString(bill, "coupon_code");

                string[] metaLabels = new[] { "Mã hóa đơn:", "Thời gian:", "Nhân viên:", "Khách hàng:" };
                string[] metaVals = new[] { code, timeText, string.IsNullOrEmpty(seller) ? "-" : seller, string.IsNullOrEmpty(cust) ? "Khách lẻ" : cust };
                float metaLW = 108f * sc;
                for (int i = 0; i < metaLabels.Length; i++)
                {
                    if (!measureOnly)
                    {
                        g.DrawString(metaLabels[i], fSub, brushMuted, new RectangleF(pad, y, metaLW, 20f * sc), sfLeft);
                        g.DrawString(metaVals[i], fBold, brushInk, new RectangleF(pad + metaLW, y, innerW - metaLW, 20f * sc), sfRight);
                    }
                    y += 21f * sc;
                }
                if (!string.IsNullOrEmpty(coupon))
                {
                    if (!measureOnly)
                    {
                        g.DrawString("Coupon:", fSub, brushMuted, new RectangleF(pad, y, metaLW, 20f * sc), sfLeft);
                        g.DrawString(coupon, fBold, brushSuccess, new RectangleF(pad + metaLW, y, innerW - metaLW, 20f * sc), sfRight);
                    }
                    y += 21f * sc;
                }

                y += 6f * sc;
                if (!measureOnly) g.DrawLine(penLine, pad, y, pad + innerW, y);
                y += 8f * sc;

                float colQtyW = 40f * sc;
                float colPriceW = 84f * sc;
                float colAmtW = 92f * sc;
                float colNameW = Math.Max(80f * sc, innerW - colQtyW - colPriceW - colAmtW);
                float xName = pad;
                float xQty = xName + colNameW;
                float xPrice = xQty + colQtyW;
                float xAmt = xPrice + colPriceW;

                if (!measureOnly)
                {
                    g.DrawString("Sản phẩm", fBold, brushMuted, new RectangleF(xName, y, colNameW, 20f * sc), sfLeft);
                    g.DrawString("SL", fBold, brushMuted, new RectangleF(xQty, y, colQtyW, 20f * sc), sfRight);
                    g.DrawString("Đ.giá", fBold, brushMuted, new RectangleF(xPrice, y, colPriceW, 20f * sc), sfRight);
                    g.DrawString("T.tiền", fBold, brushMuted, new RectangleF(xAmt, y, colAmtW, 20f * sc), sfRight);
                }
                y += 22f * sc;
                if (!measureOnly) g.DrawLine(penLine, pad, y, pad + innerW, y);
                y += 8f * sc;

                var items = ExtractBillItems(bill);
                decimal computedSub = 0m;
                int computedQty = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    string name = SafeString(it, "name", SafeString(it, "sku", "Sản phẩm"));
                    string sku = SafeString(it, "sku");
                    string label = (!string.IsNullOrEmpty(sku) && name.IndexOf(sku, StringComparison.OrdinalIgnoreCase) < 0)
                        ? (name + " (" + sku + ")")
                        : name;
                    int q = SafeInt(it, "quantity", SafeInt(it, "qty", 1));
                    decimal p = it.ContainsKey("unit_price") ? SafeDecimal(it, "unit_price") : SafeDecimal(it, "price");
                    decimal lineTotal = q * p;
                    computedSub += lineTotal;
                    computedQty += q;

                    SizeF measured = g.MeasureString(label, fBody, (int)colNameW);
                    float rowH = Math.Max(22f * sc, measured.Height + 5f * sc);
                    if (!measureOnly)
                    {
                        g.DrawString(label, fBody, brushInk, new RectangleF(xName, y, colNameW, rowH), sfLeft);
                        g.DrawString(q.ToString(CultureInfo.InvariantCulture), fBody, brushInk, new RectangleF(xQty, y, colQtyW, 22f * sc), sfRight);
                        g.DrawString(p.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")), fBody, brushInk, new RectangleF(xPrice, y, colPriceW, 22f * sc), sfRight);
                        g.DrawString(lineTotal.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")), fBold, brushInk, new RectangleF(xAmt, y, colAmtW, 22f * sc), sfRight);
                    }
                    y += rowH + 4f * sc;
                }

                y += 4f * sc;
                if (!measureOnly) g.DrawLine(penDash, pad, y, pad + innerW, y);
                y += 10f * sc;

                decimal subTotal = bill.ContainsKey("subtotal_amount") && SafeDecimal(bill, "subtotal_amount") > 0m ? SafeDecimal(bill, "subtotal_amount") : computedSub;
                decimal discountAmt = SafeDecimal(bill, "discount_amount");
                decimal vatPct = bill.ContainsKey("vat_percent") ? SafeDecimal(bill, "vat_percent") : 0m;
                decimal vatAmt = bill.ContainsKey("vat_amount") ? SafeDecimal(bill, "vat_amount") : 0m;
                decimal afterDisc = Math.Max(0m, subTotal - discountAmt);
                if (vatAmt <= 0m && vatPct > 0m && afterDisc > 0m)
                {
                    vatAmt = Math.Round(afterDisc * vatPct / 100m, 0, MidpointRounding.AwayFromZero);
                }
                decimal finalTotal = bill.ContainsKey("total_amount") ? SafeDecimal(bill, "total_amount") : (afterDisc + vatAmt);
                if (vatAmt <= 0m && finalTotal > afterDisc && afterDisc > 0m)
                {
                    vatAmt = finalTotal - afterDisc;
                }
                int totalItems = SafeInt(bill, "total_items", computedQty);
                if (totalItems <= 0) totalItems = computedQty;

                if (!measureOnly)
                {
                    g.DrawString("Tổng số lượng:", fBody, brushMuted, new RectangleF(pad, y, innerW / 2f, 22f * sc), sfLeft);
                    g.DrawString(totalItems.ToString(CultureInfo.InvariantCulture) + " sản phẩm", fBold, brushInk, new RectangleF(pad + innerW / 2f, y, innerW / 2f, 22f * sc), sfRight);
                }
                y += 22f * sc;

                if (!measureOnly)
                {
                    g.DrawString("Tạm tính:", fBody, brushMuted, new RectangleF(pad, y, innerW / 2f, 22f * sc), sfLeft);
                    g.DrawString(Ui.Money(subTotal), fBody, brushInk, new RectangleF(pad + innerW / 2f, y, innerW / 2f, 22f * sc), sfRight);
                }
                y += 22f * sc;

                if (discountAmt > 0m)
                {
                    if (!measureOnly)
                    {
                        g.DrawString("Giảm giá:", fBody, brushMuted, new RectangleF(pad, y, innerW / 2f, 22f * sc), sfLeft);
                        g.DrawString("-" + Ui.Money(discountAmt), fBold, brushSuccess, new RectangleF(pad + innerW / 2f, y, innerW / 2f, 22f * sc), sfRight);
                    }
                    y += 22f * sc;
                }

                if (!measureOnly)
                {
                    string vatLabel = vatPct > 0m
                        ? ("Thuế VAT (" + vatPct.ToString("0.##", CultureInfo.InvariantCulture) + "%):")
                        : "Thuế VAT (0%):";
                    string vatValText = vatAmt > 0m ? ("+" + Ui.Money(vatAmt)) : Ui.Money(0m);
                    g.DrawString(vatLabel, fBody, brushMuted, new RectangleF(pad, y, innerW / 2f, 22f * sc), sfLeft);
                    g.DrawString(vatValText, fBody, brushInk, new RectangleF(pad + innerW / 2f, y, innerW / 2f, 22f * sc), sfRight);
                }
                y += 22f * sc;

                y += 6f * sc;
                if (!measureOnly)
                {
                    g.DrawString("TỔNG THANH TOÁN:", fTotal, brushInk, new RectangleF(pad, y, innerW * 0.56f, 28f * sc), sfLeft);
                    g.DrawString(Ui.Money(finalTotal), fTotal, brushInk, new RectangleF(pad + innerW * 0.44f, y, innerW * 0.56f, 28f * sc), sfRight);
                }
                y += 34f * sc;

                if (!measureOnly) g.DrawLine(penDash, pad, y, pad + innerW, y);
                y += 12f * sc;
                if (!measureOnly)
                {
                    g.DrawString("Cảm ơn quý khách và hẹn gặp lại!", fSub, brushMuted, new RectangleF(pad, y, innerW, 20f * sc), sfCenter);
                }
                y += 26f * sc;
            }
            return (int)Math.Ceiling(y);
        }

        private void ShowSalesBillPreviewDialog(Dictionary<string, object> bill, bool isDraft, bool confirmCheckout = false)
        {
            if (bill == null) return;
            string titleCode = SafeString(bill, "order_code", SafeString(bill, "code", ""));
            decimal payableAmount = SafeDecimal(bill, "total_amount");
            bool showQrCard = confirmCheckout && payableAmount > 0m;
            string dialogTitle = confirmCheckout
                ? "Xem trước hóa đơn & Thanh toán"
                : (isDraft ? "Xem trước hóa đơn bán hàng (Tạm tính)" : ("Hóa đơn bán hàng · " + titleCode));
            int dialogW = confirmCheckout ? 620 : 510;
            int dialogH = showQrCard ? 760 : 680;
            var form = Ui.CreateDialog(
                dialogTitle,
                dialogW,
                dialogH);

            int paperWidth = 440;
            int paperHeight = 440;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                paperHeight = Math.Max(340, DrawSalesBill(g, paperWidth, bill, isDraft, true));
            }

            var scroll = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                AutoScroll = true,
                Padding = new Padding(24, 16, 24, 16)
            };

            int paperLeft = Math.Max(24, (dialogW - 24 - paperWidth) / 2);
            var paper = new Panel
            {
                Width = paperWidth,
                Height = paperHeight,
                Location = new Point(paperLeft, 14),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            paper.Paint += (s, e) => DrawSalesBill(e.Graphics, paper.Width, bill, isDraft, false);
            scroll.Controls.Add(paper);

            bool confirmedPayment = false;
            Bitmap qrBitmap = null;

            if (showQrCard)
            {
                int cardTop = paper.Bottom + 14;
                if (AppConfig.IsBankQrConfigured)
                {
                    string orderHint = (titleCode == "(TẠM TÍNH)" || string.IsNullOrEmpty(titleCode))
                        ? "Thanh toan don hang"
                        : ("TT " + titleCode);
                    qrBitmap = VietQrBuilder.RenderVietQr(
                        AppConfig.BankBin,
                        AppConfig.BankAccountNumber,
                        payableAmount,
                        orderHint,
                        126);

                    var qrCard = new Panel
                    {
                        Width = paperWidth,
                        Height = 186,
                        Location = new Point(paperLeft, cardTop),
                        BackColor = Theme.Surface,
                        BorderStyle = BorderStyle.FixedSingle
                    };

                    var picQr = new PictureBox
                    {
                        Width = 126,
                        Height = 126,
                        Location = new Point(14, 14),
                        SizeMode = PictureBoxSizeMode.Zoom,
                        BackColor = Color.White,
                        Image = qrBitmap
                    };

                    string holderBankLine = !string.IsNullOrEmpty(AppConfig.BankAccountName)
                        ? (AppConfig.BankAccountName + (string.IsNullOrEmpty(AppConfig.BankShortCode) ? "" : (" - " + AppConfig.BankShortCode)))
                        : AppConfig.BankShortCode;

                    var lblStore = new Label
                    {
                        Text = "Chuyển khoản nhanh VietQR",
                        Location = new Point(152, 14),
                        Size = new Size(paperWidth - 166, 22),
                        Font = Theme.Small,
                        ForeColor = Theme.Muted,
                        UseMnemonic = false
                    };
                    var lblHolder = new Label
                    {
                        Text = holderBankLine,
                        Location = new Point(152, 38),
                        Size = new Size(paperWidth - 166, 24),
                        Font = Theme.BodyStrong,
                        ForeColor = Theme.Ink,
                        UseMnemonic = false
                    };
                    var lblAccNum = new Label
                    {
                        Text = "STK: " + AppConfig.BankAccountNumber,
                        Location = new Point(152, 64),
                        Size = new Size(paperWidth - 166, 24),
                        Font = Theme.BodyStrong,
                        ForeColor = Theme.Ink,
                        UseMnemonic = false
                    };
                    var lblQrAmount = new Label
                    {
                        Text = Ui.Money(payableAmount),
                        Location = new Point(152, 92),
                        Size = new Size(paperWidth - 166, 32),
                        Font = new Font("Segoe UI Semibold", 13.5f, FontStyle.Bold),
                        ForeColor = Theme.Accent
                    };

                    var dividerLine = new Panel
                    {
                        Location = new Point(14, 146),
                        Size = new Size(paperWidth - 28, 1),
                        BackColor = Theme.Hairline
                    };
                    var lblReceivedAsk = new Label
                    {
                        Text = "Đã nhận tiền?",
                        Location = new Point(14, 154),
                        Size = new Size(160, 26),
                        Font = Theme.Body,
                        ForeColor = Theme.Muted,
                        TextAlign = ContentAlignment.MiddleLeft
                    };
                    var btnReceivedFull = new SoftButton("Nhận đủ tiền", ButtonKind.Primary, "check")
                    {
                        Location = new Point(paperWidth - 166, 150),
                        Size = new Size(152, 32)
                    };
                    btnReceivedFull.Click += (s, e) =>
                    {
                        confirmedPayment = true;
                        form.Close();
                    };

                    qrCard.Controls.Add(picQr);
                    qrCard.Controls.Add(lblStore);
                    qrCard.Controls.Add(lblHolder);
                    qrCard.Controls.Add(lblAccNum);
                    qrCard.Controls.Add(lblQrAmount);
                    qrCard.Controls.Add(dividerLine);
                    qrCard.Controls.Add(lblReceivedAsk);
                    qrCard.Controls.Add(btnReceivedFull);
                    scroll.Controls.Add(qrCard);
                }
                else
                {
                    var hintCard = new Panel
                    {
                        Width = paperWidth,
                        Height = 56,
                        Location = new Point(paperLeft, cardTop),
                        BackColor = Theme.Surface,
                        BorderStyle = BorderStyle.FixedSingle,
                        Padding = new Padding(14, 8, 14, 8)
                    };
                    var lblHint = new Label
                    {
                        Dock = DockStyle.Fill,
                        Text = "Chưa cấu hình tài khoản ngân hàng VietQR (Admin vào Cấu hình → Thanh toán VietQR để bật mã QR).",
                        Font = Theme.Small,
                        ForeColor = Theme.Muted,
                        TextAlign = ContentAlignment.MiddleLeft
                    };
                    hintCard.Controls.Add(lblHint);
                    scroll.Controls.Add(hintCard);
                }
            }

            form.FormClosed += (s, e) =>
            {
                if (qrBitmap != null)
                {
                    qrBitmap.Dispose();
                    qrBitmap = null;
                }
            };

            var btnClose = new SoftButton(confirmCheckout ? "Quay lại" : "Đóng", ButtonKind.Secondary, null);
            btnClose.Click += (s, e) => form.Close();
            var btnPrint = new SoftButton(confirmCheckout ? "In tạm tính" : "In hóa đơn", confirmCheckout ? ButtonKind.Secondary : ButtonKind.Primary, "receipt");
            var btnConfirmPay = new SoftButton("Xác nhận thanh toán", ButtonKind.Primary, "check");
            btnConfirmPay.Click += (s, e) =>
            {
                confirmedPayment = true;
                form.Close();
            };

            Label error;
            var footer = confirmCheckout
                ? DialogFooter(out error, btnConfirmPay, btnPrint, btnClose)
                : DialogFooter(out error, btnPrint, btnClose);

            btnPrint.Click += (s, e) =>
            {
                try
                {
                    using (var pd = new PrintDocument())
                    {
                        pd.DocumentName = "HoaDon-" + titleCode;
                        pd.PrintPage += (ps, pe) =>
                        {
                            int printW = Math.Max(280, Math.Min(420, pe.MarginBounds.Width));
                            pe.Graphics.TranslateTransform(pe.MarginBounds.Left, pe.MarginBounds.Top);
                            DrawSalesBill(pe.Graphics, printW, bill, isDraft, false);
                            pe.HasMorePages = false;
                        };
                        using (var dlg = new PrintDialog { Document = pd, UseEXDialog = true })
                        {
                            if (dlg.ShowDialog(form) == DialogResult.OK)
                            {
                                pd.Print();
                                Notify("Đã gửi lệnh in hóa đơn " + titleCode);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    error.Text = "Không thể in hóa đơn: " + ex.Message;
                }
            };

            form.Controls.Add(scroll);
            form.Controls.Add(footer);
            if (confirmCheckout)
            {
                _customerDisplayCheckoutActive = true;
                ShowCustomerCheckoutPayment(bill);
            }
            try
            {
                form.ShowDialog(this);
            }
            finally
            {
                if (confirmCheckout)
                {
                    _customerDisplayCheckoutActive = false;
                }
            }

            if (confirmCheckout && confirmedPayment)
            {
                ExecutePosCheckout();
            }
            else if (confirmCheckout)
            {
                RefreshCustomerDisplayCart(false);
            }
        }

        private void InitReturnView()
        {
            panelReturn = NewPage();
            var header = new PageHeader("Hoàn hàng", "Quét thẻ RFID hoặc mã hàng khách trả lại để hoàn kho và cập nhật doanh số.");
            var btnReturnHistory = new SoftButton("Lịch sử hoàn", ButtonKind.Secondary, "receipt");
            btnReturnHistory.Click += (s, e) => ShowSalesReturnsHistoryDialog();
            var btnBackPos = new SoftButton("Quay lại bán hàng", ButtonKind.Secondary, "bag");
            btnBackPos.Click += (s, e) => SwitchTab("pos");
            header.AddAction(btnReturnHistory);
            header.AddAction(btnBackPos);

            var body = Columns(new ColumnStyle(SizeType.Percent, 100f), new ColumnStyle(SizeType.Absolute, 380f));
            _returnBody = body;

            gridReturnCart = Ui.CreateGrid("Danh sách hoàn hàng đang trống", "Quét thẻ RFID hoặc mã hàng khách trả lại để thêm vào phiếu hoàn hàng.");
            gridReturnCart.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    HandleRemoveReturnItem();
                }
            };
            gridReturnCart.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) HandleEditReturnQuantity();
            };
            var returnMenu = new ContextMenuStrip();
            var miRetQty = returnMenu.Items.Add("Sửa số lượng hoàn...");
            miRetQty.Click += (s, e) => HandleEditReturnQuantity();
            var miRetDel = returnMenu.Items.Add("Xóa dòng này khỏi phiếu hoàn");
            miRetDel.Click += (s, e) => HandleRemoveReturnItem();
            gridReturnCart.ContextMenuStrip = returnMenu;

            AddColumn(gridReturnCart, "stt", "STT", 64, false, false);
            AddColumn(gridReturnCart, "sku", "Mã SKU", 165, false, false);
            AddColumn(gridReturnCart, "name", "Tên sản phẩm", 0, true, false);
            AddColumn(gridReturnCart, "qty", "SL hoàn", 95, false, true);
            AddColumn(gridReturnCart, "price", "Đơn giá", 140, false, true);
            AddColumn(gridReturnCart, "total", "Tiền hoàn trả", 160, false, true);
            body.Controls.Add(GridCard(gridReturnCart), 0, 0);

            var summaryCard = new Card { Padding = new Padding(1) };
            var summaryScroll = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            var stack = new VStack { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(22, 20, 22, 20), Gap = 12 };
            var heading = new Label { Text = "Phiếu hoàn hàng", AutoSize = false, Height = 30, Font = Theme.Heading, ForeColor = Theme.Ink };
            Label itemsValue;
            var itemsRow = KeyValueRow("Số lượng hoàn", out itemsValue);
            lblReturnTotalItems = itemsValue;
            lblReturnTotalItems.Text = "0";
            lblReturnTotalAmount = new Label { Text = "0 đ", AutoSize = false, Height = 48, Font = Theme.Total, ForeColor = Theme.Ink, TextAlign = ContentAlignment.MiddleLeft };
            var btnConfirmReturn = new SoftButton("Xác nhận hoàn hàng", ButtonKind.Primary, "return") { Height = 50 };
            btnConfirmReturn.Click += (s, e) => HandlePosReturn();
            var btnRemoveLine = new SoftButton("Xóa dòng đã chọn", ButtonKind.DangerGhost, "trash") { Height = 42 };
            btnRemoveLine.Click += (s, e) => HandleRemoveReturnItem();
            var btnClear = new SoftButton("Làm mới danh sách", ButtonKind.Secondary, null) { Height = 42 };
            btnClear.Click += (s, e) =>
            {
                _returnCart.Clear();
                _returnScannedEpcs.Clear();
                UpdateReturnDisplay();
            };
            stack.Controls.AddRange(new Control[] { heading, itemsRow, Divider(), Caption("Tổng tiền hoàn trả"), lblReturnTotalAmount, btnConfirmReturn, btnRemoveLine, btnClear });
            summaryScroll.Controls.Add(stack);
            summaryCard.Controls.Add(summaryScroll);
            body.Controls.Add(summaryCard, 2, 0);

            panelReturn.Controls.Add(body);
            panelReturn.Controls.Add(header);
        }

        private bool ShowReturnConfirmDialog(int totalQty, decimal totalAmount, out string reason)
        {
            reason = "";
            string chosenReason = "";
            bool confirmed = false;

            var form = Ui.CreateDialog("Xác nhận hoàn hàng", 560, 500);

            var summaryBox = new Panel
            {
                Height = 76,
                BackColor = Theme.WarnSoft,
                Padding = new Padding(16, 12, 16, 12)
            };
            summaryBox.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(253, 186, 116), 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, summaryBox.Width - 1, summaryBox.Height - 1);
                }
            };
            var lblWarnTitle = new Label
            {
                Text = "Xác nhận nhập hoàn " + totalQty + " sản phẩm về kho",
                Dock = DockStyle.Top,
                Height = 26,
                Font = Theme.BodyStrong,
                ForeColor = Theme.Warn,
                BackColor = Theme.WarnSoft
            };
            var lblWarnAmount = new Label
            {
                Text = "Tổng tiền hoàn trả cho khách: " + Ui.Money(totalAmount),
                Dock = DockStyle.Fill,
                Font = Theme.Body,
                ForeColor = Theme.Ink,
                BackColor = Theme.WarnSoft
            };
            summaryBox.Controls.Add(lblWarnAmount);
            summaryBox.Controls.Add(lblWarnTitle);

            var preset = new SoftSelect();
            string[] presets = new[]
            {
                "Khách đổi size / mẫu",
                "Sản phẩm lỗi / hỏng",
                "Không đúng mô tả",
                "Khách đổi ý",
                "Khách trả hàng (khác)"
            };
            for (int i = 0; i < presets.Length; i++)
            {
                preset.Items.Add(new ComboBoxItem(presets[i], presets[i]));
            }
            preset.SelectedIndex = 0;

            var txtReason = new SoftInput(null) { Placeholder = "Nhập lý do hoàn hàng bắt buộc..." };
            txtReason.Text = presets[0];

            bool syncingReason = false;
            preset.SelectedIndexChanged += (s, e) =>
            {
                if (syncingReason || preset.SelectedItem == null) return;
                syncingReason = true;
                if (preset.SelectedItem.Value == "Khách trả hàng (khác)")
                {
                    txtReason.Text = "";
                    txtReason.Box.Focus();
                }
                else
                {
                    txtReason.Text = preset.SelectedItem.Value;
                }
                syncingReason = false;
            };
            txtReason.Box.TextChanged += (s, e) =>
            {
                if (syncingReason) return;
                string cur = txtReason.Text.Trim();
                int found = presets.Length - 1;
                for (int i = 0; i < presets.Length - 1; i++)
                {
                    if (string.Equals(cur, presets[i], StringComparison.OrdinalIgnoreCase))
                    {
                        found = i;
                        break;
                    }
                }
                if (preset.SelectedIndex != found)
                {
                    syncingReason = true;
                    preset.SelectedIndex = found;
                    syncingReason = false;
                }
            };

            var scroll = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            var stack = new VStack { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(28, 24, 28, 16), Gap = 14 };
            stack.Controls.Add(new DialogHeader("Xác nhận hoàn hàng", "Hành động này sẽ hoàn sản phẩm về tồn kho và khấu trừ doanh số bán hàng."));
            stack.Controls.Add(summaryBox);
            stack.Controls.Add(new Field("Chọn nhanh lý do hoàn", preset));
            stack.Controls.Add(new Field("Lý do hoàn hàng *", txtReason));
            scroll.Controls.Add(stack);

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnConfirm = new SoftButton("Xác nhận hoàn hàng", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnConfirm, btnCancel);

            Action submitAction = () =>
            {
                string val = txtReason.Text.Trim();
                if (string.IsNullOrEmpty(val))
                {
                    error.Text = "Vui lòng nhập lý do hoàn hàng trước khi xác nhận.";
                    txtReason.Box.Focus();
                    return;
                }
                chosenReason = val;
                confirmed = true;
                form.Close();
            };

            btnConfirm.Click += (s, e) => submitAction();
            txtReason.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    submitAction();
                }
            };

            form.Controls.Add(scroll);
            form.Controls.Add(footer);
            form.AcceptButton = null;
            form.ShowDialog(this);
            reason = chosenReason;
            return confirmed;
        }

        private void ShowSalesReturnsHistoryDialog()
        {
            var form = Ui.CreateDialog("Lịch sử hoàn hàng", 980, 600);

            var header = new DialogHeader("Lịch sử hoàn hàng", "Theo dõi các phiếu hoàn hàng, lý do hoàn trả, nhân viên thực hiện và giá trị hoàn trả.");
            header.Dock = DockStyle.Top;
            header.Height = 104;
            header.Padding = new Padding(28, 22, 28, 12);

            var gridReturns = Ui.CreateGrid("Chưa có phiếu hoàn hàng nào", "Các giao dịch xác nhận hoàn hàng sẽ được ghi lại tại đây.");
            AddColumn(gridReturns, "stt", "STT", 62, false, false);
            AddColumn(gridReturns, "code", "Mã hoàn hàng", 170, false, false);
            AddColumn(gridReturns, "created_at", "Thời gian", 155, false, false);
            AddColumn(gridReturns, "salesperson", "Nhân viên", 155, false, false);
            AddColumn(gridReturns, "reason", "Lý do hoàn hàng", 0, true, false);
            AddColumn(gridReturns, "qty", "SL", 72, false, true);
            AddColumn(gridReturns, "amount", "Tiền hoàn", 145, false, true);

            var lblDetail = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 34,
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                BackColor = Theme.Surface,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Chọn một dòng để xem sản phẩm hoàn trả."
            };

            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            gridReturns.SelectionChanged += (s, e) =>
            {
                if (gridReturns.SelectedRows.Count == 0) return;
                var ret = gridReturns.SelectedRows[0].Tag as Dictionary<string, object>;
                if (ret == null) return;
                string rawItems = SafeString(ret, "items_json", "[]");
                var parts = new List<string>();
                try
                {
                    var arr = serializer.DeserializeObject(rawItems) as object[];
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++)
                        {
                            var it = arr[i] as Dictionary<string, object>;
                            if (it == null) continue;
                            string sku = SafeString(it, "sku");
                            string pName = SafeString(it, "name", sku);
                            int q = SafeInt(it, "quantity", 1);
                            parts.Add(pName + (string.IsNullOrEmpty(sku) ? "" : (" (" + sku + ")")) + " x" + q);
                        }
                    }
                }
                catch
                {
                }
                lblDetail.Text = parts.Count > 0 ? ("Sản phẩm hoàn: " + string.Join("; ", parts.ToArray())) : "Không có chi tiết sản phẩm.";
            };

            var center = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 0, 28, 8), BackColor = Theme.Surface };
            center.Controls.Add(GridCard(gridReturns));
            center.Controls.Add(lblDetail);

            var btnClose = new SoftButton("Đóng", ButtonKind.Secondary, null);
            btnClose.Click += (s, e) => form.Close();
            Label error;
            var footer = DialogFooter(out error, btnClose);

            SafeThread.Run((state) =>
            {
                var list = ApiClient.Instance.GetSalesReturns();
                if (form.IsDisposed) return;
                try
                {
                    form.BeginInvoke(new Action(() =>
                    {
                        if (form.IsDisposed) return;
                        gridReturns.Rows.Clear();
                        for (int i = 0; i < list.Count; i++)
                        {
                            var r = list[i];
                            string sp = SafeString(r, "salesperson_name");
                            int idx = gridReturns.Rows.Add(
                                i + 1,
                                SafeString(r, "code"),
                                FormatStocktakeTime(SafeString(r, "created_at")),
                                string.IsNullOrEmpty(sp) ? "-" : sp,
                                SafeString(r, "reason"),
                                SafeInt(r, "total_items", 0),
                                Ui.Money(SafeDecimal(r, "total_amount")));
                            gridReturns.Rows[idx].Tag = r;
                        }
                    }));
                }
                catch
                {
                }
            });

            form.Controls.Add(center);
            form.Controls.Add(header);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private void InitCatalogView()
        {
            panelCatalog = NewPage();
            var header = new PageHeader("Danh mục sản phẩm", "Quản lý mã SKU, tên sản phẩm, đơn vị tính và giá bán.");
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "refresh");
            btnRefresh.Click += (s, e) =>
            {
                LoadCatalogData();
                Notify("Đã làm mới danh mục sản phẩm");
            };
            var btnImport = new SoftButton("Nhập Excel", ButtonKind.Secondary, "excel");
            btnImport.Click += (s, e) => HandleImportExcel();
            var btnEdit = new SoftButton("Sửa", ButtonKind.Secondary, "sliders");
            btnEdit.Click += (s, e) => HandleEditSelectedProduct();
            var btnDelete = new SoftButton("Xóa", ButtonKind.DangerGhost, "trash");
            btnDelete.Click += (s, e) => HandleDeleteSelectedProduct();
            var btnAdd = new SoftButton("Thêm sản phẩm", ButtonKind.Primary, "plus");
            btnAdd.Click += (s, e) => ShowAddProductDialog();
            header.AddAction(btnRefresh);
            header.AddAction(btnImport);
            header.AddAction(btnEdit);
            header.AddAction(btnDelete);
            header.AddAction(btnAdd);

            var searchRow = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = Theme.Ground, Padding = new Padding(0, 0, 0, 18) };
            var search = new SoftInput("search") { Dock = DockStyle.Left, Width = 500, Placeholder = "Tìm theo mã SKU hoặc tên sản phẩm" };
            txtCatalogSearch = search.Box;
            txtCatalogSearch.TextChanged += Ui.Debounced(FilterCatalogData);

            var btnTemplate = new SoftButton("Tải mẫu Excel", ButtonKind.Ghost, "excel") { Dock = DockStyle.Right };
            btnTemplate.Width = Math.Max(164, btnTemplate.MeasureWidth());
            btnTemplate.Click += (s, e) => HandleDownloadTemplate();

            searchRow.Controls.Add(search);
            searchRow.Controls.Add(btnTemplate);
            BindResponsiveSearchWidth(searchRow, search, btnTemplate);

            gridCatalog = Ui.CreateGrid("Chưa có sản phẩm nào", "Chọn \"Thêm sản phẩm\" để tạo mã SKU đầu tiên trong danh mục.");
            gridCatalog.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) HandleEditSelectedProduct();
            };
            gridCatalog.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    HandleDeleteSelectedProduct();
                }
            };
            var catalogMenu = new ContextMenuStrip();
            var miEdit = catalogMenu.Items.Add("Sửa sản phẩm...");
            miEdit.Click += (s, e) => HandleEditSelectedProduct();
            var miDel = catalogMenu.Items.Add("Xóa sản phẩm");
            miDel.Click += (s, e) => HandleDeleteSelectedProduct();
            gridCatalog.ContextMenuStrip = catalogMenu;

            AddColumn(gridCatalog, "stt", "STT", 58, false, false);
            AddImageColumn(gridCatalog, "image", "Ảnh", 56);
            AddColumn(gridCatalog, "sku", "Mã SKU", 160, false, false);
            AddColumn(gridCatalog, "name", "Tên sản phẩm", 0, true, false);
            AddColumn(gridCatalog, "unit", "Đơn vị tính", 120, false, false);
            AddColumn(gridCatalog, "retail_price", "Giá bán", 145, false, true);

            panelCatalog.Controls.Add(GridCard(gridCatalog));
            panelCatalog.Controls.Add(searchRow);
            panelCatalog.Controls.Add(header);
        }

        private static Panel DialogFooter(out Label errorLabel, params SoftButton[] buttons)
        {
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 84, BackColor = Theme.Surface, Padding = new Padding(28, 18, 28, 20) };
            footer.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Hairline, 1f)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            errorLabel = new Label { Dock = DockStyle.Fill, AutoSize = false, Font = Theme.Small, ForeColor = Theme.Danger, TextAlign = ContentAlignment.MiddleLeft };
            footer.Controls.Add(errorLabel);
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].Dock = DockStyle.Right;
                buttons[i].Width = buttons[i].MeasureWidth();
                footer.Controls.Add(buttons[i]);
                if (i < buttons.Length - 1) footer.Controls.Add(Spacer(10, 10, DockStyle.Right));
            }
            return footer;
        }

        private Control BuildProductImageRow(string initialImageUrl, out SoftInput txtImageUrl)
        {
            var previewBox = new PictureBox
            {
                Width = 44,
                Height = 44,
                SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = Theme.SurfaceTint,
                Margin = Padding.Empty,
                Image = ProductImageCache.LoadPreviewImage(initialImageUrl)
            };
            var input = new SoftInput(null) { Placeholder = "Link ảnh https://... hoặc bấm Chọn ảnh..." };
            input.Text = initialImageUrl ?? "";
            txtImageUrl = input;

            Action refreshPreview = () =>
            {
                string val = input.Text.Trim();
                previewBox.Image = ProductImageCache.GetOrFetchThumbnail(val, (thumb) =>
                {
                    SafeInvoke(() =>
                    {
                        if (!previewBox.IsDisposed) previewBox.Image = thumb;
                    });
                });
            };
            input.Box.TextChanged += (s, e) => refreshPreview();

            var btnPick = new SoftButton("Chọn ảnh...", ButtonKind.Secondary, "plus") { Dock = DockStyle.Fill };
            btnPick.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Title = "Chọn ảnh sản phẩm";
                    ofd.Filter = "Tệp hình ảnh (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp|Tất cả (*.*)|*.*";
                    if (ofd.ShowDialog(this) != DialogResult.OK) return;
                    string stored = ProductImageCache.ImportLocalFile(ofd.FileName);
                    input.Text = stored;
                    refreshPreview();
                }
            };

            var row = new TableLayoutPanel
            {
                Height = 44,
                ColumnCount = 5,
                RowCount = 1,
                BackColor = Theme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44f));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 10f));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128f));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            input.Dock = DockStyle.Fill;
            row.Controls.Add(previewBox, 0, 0);
            row.Controls.Add(new Panel { BackColor = Theme.Surface }, 1, 0);
            row.Controls.Add(input, 2, 0);
            row.Controls.Add(new Panel { BackColor = Theme.Surface }, 3, 0);
            row.Controls.Add(btnPick, 4, 0);
            return row;
        }

        private void ShowAddProductDialog()
        {
            var form = Ui.CreateDialog("Thêm sản phẩm mới", 560, 585);

            var sku = new SoftInput(null) { Placeholder = "Ví dụ: AO-POLO-01" };
            var name = new SoftInput(null) { Placeholder = "Tên hiển thị trên hóa đơn và tem nhãn" };
            var retail = new SoftInput(null) { Placeholder = "0" };
            var unit = new SoftInput(null) { Placeholder = "Cái, Bộ, Chiếc, Hộp..." };
            unit.Text = "Cái";
            SoftInput imageInput;
            var imageRow = BuildProductImageRow("", out imageInput);

            var stack = new VStack { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(28, 26, 28, 0), Gap = 14 };
            stack.Controls.Add(new DialogHeader("Thêm sản phẩm mới", "Thông tin được lưu vào cơ sở dữ liệu kho dùng chung với máy PDA."));
            stack.Controls.Add(new Field("Mã SKU", sku));
            stack.Controls.Add(new Field("Tên sản phẩm", name));
            stack.Controls.Add(new PairRow(new Field("Giá bán VNĐ", retail), new Field("Đơn vị tính", unit)));
            stack.Controls.Add(new Field("Ảnh sản phẩm (Tùy chọn)", imageRow));

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton("Lưu sản phẩm", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnSave, btnCancel);

            btnSave.Click += (s, e) =>
            {
                var skuText = sku.Text.Trim();
                var nameText = name.Text.Trim();
                if (skuText.Length == 0 || nameText.Length == 0)
                {
                    error.Text = "Vui lòng nhập Mã SKU và Tên sản phẩm.";
                    return;
                }
                var unitText = unit.Text.Trim();
                if (unitText.Length == 0) unitText = "Cái";
                if (ApiClient.Instance.CreateItem(skuText, skuText, nameText, ParseMoney(retail.Text), unitText, imageInput.Text.Trim()))
                {
                    form.Close();
                    Notify("Đã lưu sản phẩm " + skuText);
                    LoadCatalogData();
                }
                else
                {
                    error.Text = "Không thể lưu. Kiểm tra kết nối máy chủ.";
                }
            };

            form.Controls.Add(stack);
            form.Controls.Add(footer);
            form.AcceptButton = null;
            form.ShowDialog(this);
        }

        private void ShowEditProductDialog(Dictionary<string, object> it)
        {
            var id = SafeString(it, "id");
            var skuText = SafeString(it, "sku");
            var nameText = SafeString(it, "name");
            var imageText = SafeString(it, "image_url");
            string unitText = SafeString(it, "unit", "Cái");
            if (string.IsNullOrEmpty(unitText)) unitText = "Cái";
            decimal retailPrice = it.ContainsKey("selling_price") ? SafeDecimal(it, "selling_price") : SafeDecimal(it, "retail_price");

            var form = Ui.CreateDialog("Sửa sản phẩm", 560, 585);

            var sku = new SoftInput(null) { Placeholder = "Ví dụ: AO-POLO-01" };
            sku.Text = skuText;
            var name = new SoftInput(null) { Placeholder = "Tên hiển thị trên hóa đơn và tem nhãn" };
            name.Text = nameText;
            var retail = new SoftInput(null) { Placeholder = "0" };
            retail.Text = retailPrice > 0 ? retailPrice.ToString("0", CultureInfo.InvariantCulture) : "";
            var unit = new SoftInput(null) { Placeholder = "Cái, Bộ, Chiếc, Hộp..." };
            unit.Text = unitText;
            SoftInput imageInput;
            var imageRow = BuildProductImageRow(imageText, out imageInput);

            var stack = new VStack { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(28, 26, 28, 0), Gap = 14 };
            stack.Controls.Add(new DialogHeader("Sửa thông tin sản phẩm", "Cập nhật mã SKU, tên sản phẩm, đơn vị tính và giá bán."));
            stack.Controls.Add(new Field("Mã SKU", sku));
            stack.Controls.Add(new Field("Tên sản phẩm", name));
            stack.Controls.Add(new PairRow(new Field("Giá bán VNĐ", retail), new Field("Đơn vị tính", unit)));
            stack.Controls.Add(new Field("Ảnh sản phẩm (Tùy chọn)", imageRow));

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton("Lưu thay đổi", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnSave, btnCancel);

            btnSave.Click += (s, e) =>
            {
                var newSku = sku.Text.Trim();
                var newName = name.Text.Trim();
                if (newSku.Length == 0 || newName.Length == 0)
                {
                    error.Text = "Vui lòng nhập Mã SKU và Tên sản phẩm.";
                    return;
                }
                var newUnit = unit.Text.Trim();
                if (newUnit.Length == 0) newUnit = "Cái";
                if (ApiClient.Instance.UpdateItem(id, newSku, newSku, newName, ParseMoney(retail.Text), newUnit, imageInput.Text.Trim()))
                {
                    form.Close();
                    Notify("Đã cập nhật sản phẩm " + newSku);
                    LoadCatalogData();
                }
                else
                {
                    error.Text = "Không thể cập nhật. Kiểm tra kết nối máy chủ.";
                }
            };

            form.Controls.Add(stack);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private void ShowImportPreviewDialog(string filePath, List<Dictionary<string, object>> items)
        {
            var form = Ui.CreateDialog("Nhập sản phẩm từ file", 880, 640);

            var previewGrid = Ui.CreateGrid("Không có dòng nào", "");
            AddColumn(previewGrid, "stt", "STT", 62, false, false);
            AddColumn(previewGrid, "sku", "Mã SKU", 165, false, false);
            AddColumn(previewGrid, "name", "Tên sản phẩm", 0, true, false);
            AddColumn(previewGrid, "unit", "Đơn vị tính", 125, false, false);
            AddColumn(previewGrid, "retail_price", "Giá bán", 150, false, true);

            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var sku = SafeString(it, "sku");
                var name = SafeString(it, "name");
                var unit = SafeString(it, "unit", "Cái");
                decimal retail = SafeDecimal(it, "retail_price");
                previewGrid.Rows.Add(i + 1, sku, name, unit, Ui.Money(retail));
            }

            var header = new DialogHeader("Nhập dữ liệu sản phẩm", "Tìm thấy " + items.Count + " sản phẩm trong tệp '" + Path.GetFileName(filePath) + "'. Kiểm tra lại trước khi lưu vào CSDL.");
            header.Dock = DockStyle.Top;
            header.Height = 104;
            header.Padding = new Padding(28, 22, 28, 12);

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnConfirm = new SoftButton("Xác nhận nhập " + items.Count + " sản phẩm", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnConfirm, btnCancel);

            btnConfirm.Click += (s, e) =>
            {
                btnConfirm.Enabled = false;
                SafeThread.Run((state) =>
                {
                    int savedCount;
                    string errMsg;
                    bool ok = ApiClient.Instance.BatchCreateItems(items, out savedCount, out errMsg);
                    if (form.IsDisposed || !form.IsHandleCreated) return;
                    form.BeginInvoke(new Action(() =>
                    {
                        if (ok)
                        {
                            form.Close();
                            if (txtCatalogSearch != null && !string.IsNullOrEmpty(txtCatalogSearch.Text))
                            {
                                txtCatalogSearch.Text = "";
                            }
                            Notify("Đã nhập thành công " + savedCount + "/" + items.Count + " sản phẩm từ file.");
                            LoadCatalogData();
                            if (_printPage != null) _printPage.RefreshActiveData();
                        }
                        else
                        {
                            btnConfirm.Enabled = true;
                            error.Text = string.IsNullOrEmpty(errMsg) ? "Không thể lưu sản phẩm. Kiểm tra kết nối máy chủ." : errMsg;
                        }
                    }));
                });
            };

            var center = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 0, 28, 0), BackColor = Theme.Surface };
            center.Controls.Add(GridCard(previewGrid));

            form.Controls.Add(center);
            form.Controls.Add(header);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private Dictionary<string, object> ShowKiotVietBankPicker(Form owner, List<Dictionary<string, object>> accounts)
        {
            if (accounts == null || accounts.Count == 0) return null;
            var picker = Ui.CreateDialog("Chọn tài khoản ngân hàng KiotViet", 740, 440);
            var header = new DialogHeader("Tài khoản ngân hàng từ KiotViet", "Tìm thấy " + accounts.Count + " tài khoản trên gian hàng KiotViet. Chọn tài khoản muốn dùng cho VietQR.");
            header.Dock = DockStyle.Top;
            header.Height = 96;
            header.Padding = new Padding(28, 20, 28, 10);

            var grid = Ui.CreateGrid("Không có tài khoản nào", "");
            AddColumn(grid, "stt", "STT", 64, false, false);
            AddColumn(grid, "bank", "Ngân hàng", 116, false, false);
            AddColumn(grid, "accNo", "Số tài khoản", 136, false, false);
            AddColumn(grid, "accName", "Chủ tài khoản", 0, true, false);
            AddColumn(grid, "qr", "VietQR", 120, false, false);

            for (int i = 0; i < accounts.Count; i++)
            {
                var row = accounts[i];
                string shortCode = SafeString(row, "shortCode");
                string bankName = SafeString(row, "bankName");
                string bin = SafeString(row, "bin");
                string bankCell = !string.IsNullOrEmpty(shortCode) ? shortCode : (!string.IsNullOrEmpty(bankName) ? bankName : "-");
                string accNo = SafeString(row, "accountNumber");
                string accName = SafeString(row, "accountName");
                bool isQrNoti = row.ContainsKey("isRegisterQrNoti") && row["isRegisterQrNoti"] is bool && (bool)row["isRegisterQrNoti"];
                string qrCell = string.IsNullOrEmpty(bin) ? "Thiếu BIN" : (isQrNoti ? "QR Noti" : "Hỗ trợ QR");
                grid.Rows.Add(i + 1, bankCell, accNo, accName, qrCell);
            }
            if (grid.Rows.Count > 0)
            {
                grid.Rows[0].Selected = true;
            }

            Dictionary<string, object> picked = null;
            var btnPick = new SoftButton("Chọn tài khoản này", ButtonKind.Primary, "check");
            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            Label errLabel;
            var footer = DialogFooter(out errLabel, btnPick, btnCancel);

            Action confirmSelection = () =>
            {
                if (grid.SelectedRows.Count == 0)
                {
                    errLabel.Text = "Vui lòng chọn một tài khoản ngân hàng.";
                    return;
                }
                int idx = grid.SelectedRows[0].Index;
                if (idx >= 0 && idx < accounts.Count)
                {
                    picked = accounts[idx];
                    picker.Close();
                }
            };

            btnPick.Click += (s, e) => confirmSelection();
            btnCancel.Click += (s, e) => picker.Close();
            grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) confirmSelection();
            };
            grid.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    confirmSelection();
                }
            };

            var center = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 0, 28, 0), BackColor = Theme.Surface };
            center.Controls.Add(GridCard(grid));

            picker.Controls.Add(center);
            picker.Controls.Add(header);
            picker.Controls.Add(footer);
            picker.ShowDialog(owner != null ? (IWin32Window)owner : this);
            return picked;
        }

        private static Panel CreateConfigCard(string title, string subtitle, out VStack innerStack)
        {
            var card = new Card
            {
                Dock = DockStyle.None,
                AutoSize = false,
                BackColor = Theme.Surface,
                Padding = new Padding(1),
                Margin = Padding.Empty
            };
            var stack = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Surface,
                Padding = new Padding(24, 20, 24, 22),
                Gap = 12
            };
            var lblTitle = new Label
            {
                Text = title,
                Font = Theme.Heading,
                ForeColor = Theme.Ink,
                AutoSize = false,
                Height = 28,
                UseMnemonic = false
            };
            stack.Controls.Add(lblTitle);
            if (!string.IsNullOrEmpty(subtitle))
            {
                var lblSub = new Label
                {
                    Text = subtitle,
                    Font = Theme.Small,
                    ForeColor = Theme.Muted,
                    AutoSize = false,
                    Height = 22,
                    UseMnemonic = false
                };
                stack.Controls.Add(lblSub);
            }
            stack.SizeChanged += (s, e) =>
            {
                int targetH = stack.Height + card.Padding.Vertical;
                if (card.Height != targetH)
                {
                    card.Height = targetH;
                }
            };
            card.Controls.Add(stack);
            innerStack = stack;
            return card;
        }

        private static TableLayoutPanel BuildSecretInputRow(SoftInput input, out SoftButton toggleButton)
        {
            input.Box.UseSystemPasswordChar = true;
            input.Dock = DockStyle.Fill;
            var btn = new SoftButton("Hiện", ButtonKind.Secondary, null) { Dock = DockStyle.Fill };
            btn.Click += (s, e) =>
            {
                bool nextMasked = !input.Box.UseSystemPasswordChar;
                input.Box.UseSystemPasswordChar = nextMasked;
                btn.Text = nextMasked ? "Hiện" : "Ẩn";
            };
            var row = new BufferedTableLayoutPanel
            {
                Height = 44,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 6f));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76f));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            row.Controls.Add(input, 0, 0);
            row.Controls.Add(new Panel { BackColor = Theme.Surface, Margin = Padding.Empty }, 1, 0);
            row.Controls.Add(btn, 2, 0);
            toggleButton = btn;
            return row;
        }

        private Panel BuildConfigSubTabBar()
        {
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Theme.Ground,
                Margin = Padding.Empty,
                Padding = new Padding(0, 0, 0, 8)
            };

            var btnRfid = new SoftButton("Thiết bị RFID", ButtonKind.Primary, "tag") { Margin = new Padding(0, 0, 10, 6) };
            btnRfid.Width = Math.Max(154, btnRfid.MeasureWidth());
            btnRfid.Click += (s, e) => SelectConfigSubTab(0);

            var btnChannel = new SoftButton("Tích hợp bán hàng", ButtonKind.Secondary, "refresh") { Margin = new Padding(0, 0, 10, 6) };
            btnChannel.Width = Math.Max(182, btnChannel.MeasureWidth());
            btnChannel.Click += (s, e) => SelectConfigSubTab(1);

            var btnQr = new SoftButton("VietQR & Màn hình phụ", ButtonKind.Secondary, "receipt") { Margin = new Padding(0, 0, 10, 6) };
            btnQr.Width = Math.Max(210, btnQr.MeasureWidth());
            btnQr.Click += (s, e) => SelectConfigSubTab(2);

            var btnServer = new SoftButton("Máy chủ dữ liệu", ButtonKind.Secondary, "settings") { Margin = new Padding(0, 0, 0, 6) };
            btnServer.Width = Math.Max(166, btnServer.MeasureWidth());
            btnServer.Click += (s, e) => SelectConfigSubTab(3);

            _configSubTabButtons = new[] { btnRfid, btnChannel, btnQr, btnServer };

            bar.Controls.Add(btnRfid);
            bar.Controls.Add(btnChannel);
            bar.Controls.Add(btnQr);
            bar.Controls.Add(btnServer);
            return bar;
        }

        private void InitConfigView()
        {
            panelConfig = NewPage();

            var header = new PageHeader("Cấu hình hệ thống", "") { Height = 60 };
            _btnConfigUndo = new SoftButton("Hoàn tác", ButtonKind.Secondary, "return");
            _btnConfigUndo.Click += (s, e) =>
            {
                RefreshConfigHardwareLists();
                RefreshConfigScreenList();
                LoadConfigInputsFromSaved();
                RefreshConfigHardwareStatus();
                RefreshConfigLicenseSummary();
                SyncConfigPanelLayout();
                Notify("Đã hoàn tác về cấu hình đang lưu.");
            };
            _btnConfigSave = new SoftButton("Lưu cấu hình", ButtonKind.Primary, "check");
            _btnConfigSave.Click += (s, e) => HandleSaveConfig();
            header.AddAction(_btnConfigUndo);
            header.AddAction(_btnConfigSave);

            var subTabBar = BuildConfigSubTabBar();
            _configScrollBody = new ScrollPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 0, 12, 16)
            };

            BuildConfigRfidTab();
            BuildConfigChannelTab();
            BuildConfigQrTab();
            BuildConfigServerTab();

            _configSubPanels = new[] { _panelConfigRfid, _panelConfigChannel, _panelConfigQr, _panelConfigServer };
            _configScrollBody.Controls.Add(_panelConfigServer);
            _configScrollBody.Controls.Add(_panelConfigQr);
            _configScrollBody.Controls.Add(_panelConfigChannel);
            _configScrollBody.Controls.Add(_panelConfigRfid);

            panelConfig.Controls.Add(_configScrollBody);
            panelConfig.Controls.Add(subTabBar);
            panelConfig.Controls.Add(header);

            _configRfidTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _configRfidTimer.Tick += (s, e) =>
            {
                if (IsDisposed || !Visible || !IsActivePage(panelConfig)) return;
                RefreshConfigHardwareStatus();
            };

            LoadConfigInputsFromSaved();
            SelectConfigSubTab(0);
        }

        private void BuildConfigRfidTab()
        {
            _panelConfigRfid = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 2, 0, 20),
                Gap = 16,
                Visible = true
            };

            _cmbCfgReaderPort = new SoftSelect();
            _cmbCfgScannerPort = new SoftSelect();

            _sliderCfgPower = new SoftSlider
            {
                Minimum = 5,
                Maximum = 30,
                Value = 30,
                Suffix = "dBm"
            };
            _sliderCfgRssi = new SoftSlider
            {
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Suffix = "dBm"
            };
            _sliderCfgRssi.ValueFormatter = (val) => val <= 0 ? "Không lọc" : (val.ToString(CultureInfo.InvariantCulture) + " dBm");

            _cmbCfgReaderBeep = new SoftSelect();
            _cmbCfgReaderBeep.Items.Add(new ComboBoxItem("1", "Bật âm báo khi quét"));
            _cmbCfgReaderBeep.Items.Add(new ComboBoxItem("0", "Tắt âm báo"));
            _cmbCfgReaderBeep.SelectedIndex = 0;

            _lblCfgReaderStatus = new Label
            {
                Text = "Trạng thái bàn đọc: Chưa kết nối",
                Font = Theme.Small,
                ForeColor = Theme.Faint,
                AutoSize = false,
                Height = 36,
                UseMnemonic = false
            };
            _lblCfgScannerStatus = new Label
            {
                Text = "Trạng thái máy cầm tay: Chưa kết nối",
                Font = Theme.Small,
                ForeColor = Theme.Faint,
                AutoSize = false,
                Height = 36,
                UseMnemonic = false
            };

            VStack rfidStack;
            var rfidCard = CreateConfigCard(
                "Cổng kết nối & Tham số RF",
                null,
                out rfidStack);
            rfidStack.Controls.Add(new PairRow(new Field("Cổng bàn đọc RFID", _cmbCfgReaderPort), new Field("Cổng máy cầm tay (Virtual COM)", _cmbCfgScannerPort)));
            rfidStack.Controls.Add(new PairRow(new Field("Công suất phát (Bàn đọc)", _sliderCfgPower), new Field("Bộ lọc RSSI (Bàn đọc)", _sliderCfgRssi)));
            rfidStack.Controls.Add(new Field("Âm báo quét thẻ (Bàn đọc)", _cmbCfgReaderBeep));
            rfidStack.Controls.Add(new PairRow(_lblCfgReaderStatus, _lblCfgScannerStatus));

            _lblCfgLicenseSummary = new Label
            {
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                UseMnemonic = false
            };
            _btnCfgVerifyLicense = new SoftButton("Xác thực online", ButtonKind.Secondary, "refresh");
            _btnCfgVerifyLicense.Click += (s, e) => HandleVerifyAppLicenseOnline();
            _btnCfgManageLicense = new SoftButton("Đổi key / Hủy kích hoạt", ButtonKind.Secondary, "sliders");
            _btnCfgManageLicense.Click += (s, e) => HandleManageAppLicense();

            var licenseRow = new TableLayoutPanel
            {
                Height = 46,
                ColumnCount = 5,
                RowCount = 1,
                BackColor = Theme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            int verifyBtnW = Math.Max(156, _btnCfgVerifyLicense.MeasureWidth());
            int manageBtnW = Math.Max(192, _btnCfgManageLicense.MeasureWidth());
            licenseRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            licenseRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            licenseRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, verifyBtnW));
            licenseRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            licenseRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, manageBtnW));
            licenseRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            licenseRow.Controls.Add(_lblCfgLicenseSummary, 0, 0);
            licenseRow.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty }, 1, 0);
            _btnCfgVerifyLicense.Dock = DockStyle.Fill;
            _btnCfgVerifyLicense.Margin = Padding.Empty;
            licenseRow.Controls.Add(_btnCfgVerifyLicense, 2, 0);
            licenseRow.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty }, 3, 0);
            _btnCfgManageLicense.Dock = DockStyle.Fill;
            _btnCfgManageLicense.Margin = Padding.Empty;
            licenseRow.Controls.Add(_btnCfgManageLicense, 4, 0);

            VStack licenseStack;
            var licenseCard = CreateConfigCard(
                "Bản quyền ứng dụng",
                null,
                out licenseStack);
            licenseStack.Controls.Add(licenseRow);

            _panelConfigRfid.Controls.Add(rfidCard);
            _panelConfigRfid.Controls.Add(licenseCard);
        }

        private void BuildConfigChannelTab()
        {
            _panelConfigChannel = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 2, 0, 20),
                Gap = 16,
                Visible = false
            };

            _cmbChannelMode = new SoftSelect();
            _cmbChannelMode.Items.Add(new ComboBoxItem("NONE", "Độc lập nội bộ (Không kết nối kênh ngoài)"));
            _cmbChannelMode.Items.Add(new ComboBoxItem("KIOTVIET", "KiotViet"));
            _cmbChannelMode.Items.Add(new ComboBoxItem("NHANH", "Nhanh.vn"));
            _cmbChannelMode.Items.Add(new ComboBoxItem("HARAVAN", "Haravan"));
            _cmbChannelMode.Items.Add(new ComboBoxItem("SAPO", "Sapo (POS / Web)"));
            _cmbChannelMode.SelectedIndexChanged += (s, e) =>
            {
                if (_configLoadingInputs) return;
                _hasCustomChannelStatus = false;
                UpdateChannelUiState();
                UpdateQrPullButtonState();
            };

            VStack modeStack;
            var modeCard = CreateConfigCard(
                "Chế độ kênh bán hàng",
                null,
                out modeStack);
            modeStack.Controls.Add(new Field("Nền tảng kích hoạt", _cmbChannelMode));

            _panelChannelNoneInfo = new VStack
            {
                Dock = DockStyle.None,
                AutoSize = true,
                BackColor = Theme.Surface,
                Padding = Padding.Empty,
                Gap = 8,
                Visible = true
            };
            _panelChannelNoneInfo.Controls.Add(new Label
            {
                Text = "Hệ thống đang chạy độc lập nội bộ trên mạng LAN. Toàn bộ thông tin kết nối đã lưu của các kênh bán hàng vẫn được giữ nguyên để bật lại bất cứ lúc nào.",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = false,
                Height = 40,
                UseMnemonic = false
            });

            _txtKvRetailer = new SoftInput(null) { Placeholder = "Nhập tên gian hàng KiotViet" };
            _txtKvClientId = new SoftInput(null) { Placeholder = "Nhập Client ID từ KiotViet" };
            _txtKvSecret = new SoftInput(null) { Placeholder = "Nhập mã bảo mật KiotViet" };
            _cmbKvBranch = new SoftSelect();

            SoftButton dummyToggle;
            var kvClientIdRow = BuildSecretInputRow(_txtKvClientId, out dummyToggle);
            var kvSecretRow = BuildSecretInputRow(_txtKvSecret, out dummyToggle);

            _txtKvRetailer.Box.TextChanged += (s, e) => { if (!_configLoadingInputs) UpdateQrPullButtonState(); };
            _txtKvClientId.Box.TextChanged += (s, e) => { if (!_configLoadingInputs) UpdateQrPullButtonState(); };
            _txtKvSecret.Box.TextChanged += (s, e) => { if (!_configLoadingInputs) UpdateQrPullButtonState(); };

            _panelChannelKiotViet = new VStack
            {
                Dock = DockStyle.None,
                AutoSize = true,
                BackColor = Theme.Surface,
                Padding = Padding.Empty,
                Gap = 12,
                Visible = false
            };
            _panelChannelKiotViet.Controls.Add(new PairRow(new Field("Tên gian hàng KiotViet", _txtKvRetailer), new Field("Client ID", kvClientIdRow)));
            _panelChannelKiotViet.Controls.Add(new PairRow(new Field("Mã bảo mật", kvSecretRow), new Field("Chi nhánh KiotViet", _cmbKvBranch)));

            _txtNhAppId = new SoftInput(null) { Placeholder = "Nhập App ID Nhanh.vn" };
            _txtNhBusinessId = new SoftInput(null) { Placeholder = "Nhập Business ID cửa hàng Nhanh.vn" };
            _txtNhAccessToken = new SoftInput(null) { Placeholder = "Dán mã kết nối (Access Token)" };
            _cmbNhDepot = new SoftSelect();

            var nhAppIdRow = BuildSecretInputRow(_txtNhAppId, out dummyToggle);
            var nhBizIdRow = BuildSecretInputRow(_txtNhBusinessId, out dummyToggle);
            var nhTokenRow = BuildSecretInputRow(_txtNhAccessToken, out dummyToggle);

            _panelChannelNhanh = new VStack
            {
                Dock = DockStyle.None,
                AutoSize = true,
                BackColor = Theme.Surface,
                Padding = Padding.Empty,
                Gap = 12,
                Visible = false
            };
            _panelChannelNhanh.Controls.Add(new PairRow(new Field("Nhanh.vn App ID", nhAppIdRow), new Field("Business ID", nhBizIdRow)));
            _panelChannelNhanh.Controls.Add(new PairRow(new Field("Mã kết nối (Access Token)", nhTokenRow), new Field("Kho / Chi nhánh Nhanh.vn", _cmbNhDepot)));

            _txtHrvDomain = new SoftInput(null) { Placeholder = "Ví dụ: myshop.myharavan.com" };
            _txtHrvAccessToken = new SoftInput(null) { Placeholder = "Dán mã kết nối Haravan (Access Token)" };
            _cmbHrvLocation = new SoftSelect();

            var hrvTokenRow = BuildSecretInputRow(_txtHrvAccessToken, out dummyToggle);

            _panelChannelHaravan = new VStack
            {
                Dock = DockStyle.None,
                AutoSize = true,
                BackColor = Theme.Surface,
                Padding = Padding.Empty,
                Gap = 12,
                Visible = false
            };
            _panelChannelHaravan.Controls.Add(new PairRow(new Field("Tên miền cửa hàng Haravan", _txtHrvDomain), new Field("Mã kết nối (Access Token)", hrvTokenRow)));
            _panelChannelHaravan.Controls.Add(new Field("Kho / Địa điểm Haravan", _cmbHrvLocation));

            _txtSapoDomain = new SoftInput(null) { Placeholder = "VD: myshop.mysapogo.com hoặc myshop.mysapo.net" };
            _txtSapoAccessToken = new SoftInput(null) { Placeholder = "Dán Access Token hoặc API_Key:API_Secret" };
            _cmbSapoLocation = new SoftSelect();

            var sapoTokenRow = BuildSecretInputRow(_txtSapoAccessToken, out dummyToggle);

            _panelChannelSapo = new VStack
            {
                Dock = DockStyle.None,
                AutoSize = true,
                BackColor = Theme.Surface,
                Padding = Padding.Empty,
                Gap = 12,
                Visible = false
            };
            _panelChannelSapo.Controls.Add(new PairRow(new Field("Tên miền cửa hàng Sapo", _txtSapoDomain), new Field("Access Token / API_Key:Secret", sapoTokenRow)));
            _panelChannelSapo.Controls.Add(new Field("Chi nhánh / Kho Sapo", _cmbSapoLocation));

            _btnChannelTest = new SoftButton("Kiểm tra kết nối", ButtonKind.Secondary, "refresh");
            _btnChannelSyncNow = new SoftButton("Đồng bộ ngay", ButtonKind.Primary, "refresh");
            _btnChannelClear = new SoftButton("Xóa kết nối", ButtonKind.DangerGhost, "trash");

            _btnChannelTest.Click += (s, e) => HandleTestSelectedChannel();
            _btnChannelSyncNow.Click += (s, e) => HandleSyncSelectedChannelNow();
            _btnChannelClear.Click += (s, e) => HandleClearSelectedChannel();

            int wTest = Math.Max(184, _btnChannelTest.MeasureWidth() + 8);
            int wSync = Math.Max(168, _btnChannelSyncNow.MeasureWidth() + 8);
            int wClear = Math.Max(150, _btnChannelClear.MeasureWidth() + 8);
            _configActionRow = new BufferedTableLayoutPanel
            {
                Height = 44,
                ColumnCount = 6,
                RowCount = 1,
                BackColor = Theme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _configActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, wTest));
            _configActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 10f));
            _configActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, wSync));
            _configActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 10f));
            _configActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, wClear));
            _configActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _configActionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _btnChannelTest.Dock = DockStyle.Fill;
            _btnChannelSyncNow.Dock = DockStyle.Fill;
            _btnChannelClear.Dock = DockStyle.Fill;
            _configActionRow.Controls.Add(_btnChannelTest, 0, 0);
            _configActionRow.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty }, 1, 0);
            _configActionRow.Controls.Add(_btnChannelSyncNow, 2, 0);
            _configActionRow.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty }, 3, 0);
            _configActionRow.Controls.Add(_btnChannelClear, 4, 0);
            _configActionRow.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty }, 5, 0);

            _lblChannelStatus = new Label
            {
                Text = "",
                Font = Theme.Small,
                ForeColor = Theme.Faint,
                AutoSize = false,
                Height = 40,
                UseMnemonic = false,
                Visible = false
            };

            _lblTombstoneCount = new Label
            {
                Text = "",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };
            _btnResetTombstones = new SoftButton("Nạp lại đơn đã bỏ qua", ButtonKind.Secondary, "refresh");
            _btnResetTombstones.Click += (s, e) => HandleResetExternalTombstones();

            VStack detailStack;
            var detailCard = CreateConfigCard(
                "Cấu hình kết nối & Thao tác đồng bộ",
                null,
                out detailStack);

            _channelFieldsHost = new VStack
            {
                Dock = DockStyle.None,
                AutoSize = true,
                BackColor = Theme.Surface,
                Padding = Padding.Empty,
                Gap = 0
            };

            _channelFieldsHost.Controls.Add(_panelChannelNoneInfo);
            _channelFieldsHost.Controls.Add(_panelChannelKiotViet);
            _channelFieldsHost.Controls.Add(_panelChannelNhanh);
            _channelFieldsHost.Controls.Add(_panelChannelHaravan);
            _channelFieldsHost.Controls.Add(_panelChannelSapo);

            detailStack.Controls.Add(_channelFieldsHost);
            detailStack.Controls.Add(_configActionRow);
            detailStack.Controls.Add(_lblChannelStatus);

            _txtCfgVatPercent = new SoftInput(null) { Placeholder = "VD: 8 hoặc 10 (nhập 0 nếu không tính VAT)" };
            _txtCfgVatPercent.Box.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar) && e.KeyChar != '.' && e.KeyChar != ',')
                {
                    e.Handled = true;
                }
            };
            VStack vatStack;
            var vatCard = CreateConfigCard(
                "Thuế VAT & Hóa đơn",
                "Nhập % thuế VAT để tự động cộng thêm vào tổng bill và hiển thị khi in hóa đơn bán hàng.",
                out vatStack);
            vatStack.Controls.Add(new Field("Thuế suất VAT (%)", _txtCfgVatPercent));

            _panelConfigChannel.Controls.Add(modeCard);
            _panelConfigChannel.Controls.Add(detailCard);
            _panelConfigChannel.Controls.Add(vatCard);
        }

        private void BuildConfigQrTab()
        {
            _panelConfigQr = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 2, 0, 20),
                Gap = 16,
                Visible = false
            };

            _cmbCfgBankBin = new SoftSelect();
            _cmbCfgBankBin.Items.Add(new ComboBoxItem("", "Không sử dụng mã QR chuyển khoản"));
            var supportedBanks = VietQrBuilder.GetSupportedBanks();
            for (int i = 0; i < supportedBanks.Count; i++)
            {
                var b = supportedBanks[i];
                _cmbCfgBankBin.Items.Add(new ComboBoxItem(b.Bin, b.DisplayName));
            }
            _cmbCfgBankBin.SelectedIndex = 0;

            _txtCfgBankAccNo = new SoftInput(null) { Placeholder = "Nhập số tài khoản ngân hàng" };
            _txtCfgBankAccName = new SoftInput(null) { Placeholder = "NGUYEN VAN A" };
            _btnPullKvBank = new SoftButton("Lấy từ KiotViet", ButtonKind.Secondary, "refresh");
            _btnPullKvBank.Click += (s, e) => HandlePullBankFromKiotViet();

            _lblQrKvStatus = new Label
            {
                Text = "",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = false,
                Height = 36,
                UseMnemonic = false,
                Visible = false
            };

            _picConfigQrSample = new PictureBox
            {
                Width = 96,
                Height = 96,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = Padding.Empty
            };
            _lblQrPreviewInfo = new Label
            {
                Dock = DockStyle.Fill,
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };

            _cmbCfgBankBin.SelectedIndexChanged += (s, e) => { if (!_configLoadingInputs) RefreshQrConfigPreview(); };
            _txtCfgBankAccNo.Box.TextChanged += (s, e) => { if (!_configLoadingInputs) RefreshQrConfigPreview(); };
            _txtCfgBankAccName.Box.TextChanged += (s, e) => { if (!_configLoadingInputs) RefreshQrConfigPreview(); };

            var qrPreviewRow = new TableLayoutPanel
            {
                Height = 98,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            qrPreviewRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96f));
            qrPreviewRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 14f));
            qrPreviewRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            qrPreviewRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            qrPreviewRow.Controls.Add(_picConfigQrSample, 0, 0);
            qrPreviewRow.Controls.Add(new Panel { BackColor = Theme.Surface, Margin = Padding.Empty }, 1, 0);
            qrPreviewRow.Controls.Add(_lblQrPreviewInfo, 2, 0);

            VStack qrStack;
            var qrCard = CreateConfigCard(
                "Tài khoản nhận chuyển khoản VietQR",
                null,
                out qrStack);
            qrStack.Controls.Add(new PairRow(new Field("Ngân hàng thụ hưởng", _cmbCfgBankBin), new Field("Số tài khoản ngân hàng", _txtCfgBankAccNo)));
            qrStack.Controls.Add(new PairRow(new Field("Tên chủ tài khoản", _txtCfgBankAccName), new Field("Đồng bộ từ KiotViet", _btnPullKvBank)));
            qrStack.Controls.Add(_lblQrKvStatus);
            qrStack.Controls.Add(qrPreviewRow);

            _cmbCfgCustDispEnabled = new SoftSelect();
            _cmbCfgCustDispEnabled.Items.Add(new ComboBoxItem("ON", "Tự động bật trên màn phụ (Khuyên dùng)"));
            _cmbCfgCustDispEnabled.Items.Add(new ComboBoxItem("OFF", "Tắt màn hình khách hàng"));
            _cmbCfgCustDispEnabled.SelectedIndex = 0;

            _cmbCfgCustDispScreen = new SoftSelect();

            VStack displayStack;
            var displayCard = CreateConfigCard(
                "Màn hình thanh toán khách hàng (2 màn hình)",
                null,
                out displayStack);
            displayStack.Controls.Add(new PairRow(new Field("Màn hình khách hàng (2 màn hình)", _cmbCfgCustDispEnabled), new Field("Chọn màn hình hiển thị", _cmbCfgCustDispScreen)));

            _panelConfigQr.Controls.Add(qrCard);
            _panelConfigQr.Controls.Add(displayCard);
        }

        private void BuildConfigServerTab()
        {
            _panelConfigServer = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 2, 0, 20),
                Gap = 16,
                Visible = false
            };

            _txtCfgApiUrl = new SoftInput(null) { Placeholder = "http://192.168.x.x:3000" };

            var btnRunWizard = new SoftButton("Chạy trình cài đặt từng bước (Setup Wizard)", ButtonKind.Secondary, "sliders");
            btnRunWizard.Click += (s, e) =>
            {
                if (ShowSetupWizardDialog(this))
                {
                    LoadConfigInputsFromSaved();
                    RefreshConfigHardwareStatus();
                    Notify("Đã áp dụng cấu hình hệ thống từ trình cài đặt.");
                }
            };

            VStack serverStack;
            var serverCard = CreateConfigCard(
                "Kết nối máy chủ dữ liệu (Online / Offline)",
                null,
                out serverStack);
            serverStack.Controls.Add(new Field("Máy chủ dữ liệu (API Base URL)", _txtCfgApiUrl));
            serverStack.Controls.Add(btnRunWizard);

            _panelConfigServer.Controls.Add(serverCard);
        }

        private void SelectConfigSubTab(int tabIndex)
        {
            if (_configSubPanels == null || _configSubTabButtons == null) return;
            for (int i = 0; i < _configSubTabButtons.Length; i++)
            {
                if (_configSubTabButtons[i] != null)
                {
                    _configSubTabButtons[i].Kind = (i == tabIndex) ? ButtonKind.Primary : ButtonKind.Secondary;
                }
            }
            bool frozen = Ui.BeginFreezeRedraw(_configScrollBody);
            try
            {
                if (_configScrollBody != null) _configScrollBody.SuspendLayout();
                for (int i = 0; i < _configSubPanels.Length; i++)
                {
                    if (i != tabIndex && _configSubPanels[i] != null)
                    {
                        _configSubPanels[i].Visible = false;
                    }
                }
                if (tabIndex >= 0 && tabIndex < _configSubPanels.Length && _configSubPanels[tabIndex] != null)
                {
                    _configSubPanels[tabIndex].Visible = true;
                }
                if (_configScrollBody != null)
                {
                    _configScrollBody.ResumeLayout(false);
                    _configScrollBody.AutoScrollPosition = new Point(0, 0);
                }
                SyncConfigPanelLayout();
            }
            finally
            {
                Ui.EndFreezeRedraw(_configScrollBody, frozen);
            }
        }

        private static void LayoutNestedVStacks(VStack stack)
        {
            if (stack == null || !VStack.IsChildAssignedVisible(stack)) return;
            stack.PerformLayout();
        }

        private void SyncConfigPanelLayout()
        {
            if (_configSubPanels == null) return;
            for (int pass = 0; pass < 2; pass++)
            {
                int bodyW = (_configScrollBody != null && _configScrollBody.ClientSize.Width > 40)
                    ? (_configScrollBody.ClientSize.Width - _configScrollBody.Padding.Horizontal)
                    : 0;
                for (int i = 0; i < _configSubPanels.Length; i++)
                {
                    var tabPanel = _configSubPanels[i];
                    if (tabPanel == null || !VStack.IsChildAssignedVisible(tabPanel)) continue;
                    if (bodyW > 40 && tabPanel.Width != bodyW) tabPanel.Width = bodyW;
                    int cardW = Math.Max(10, tabPanel.ClientSize.Width - tabPanel.Padding.Horizontal);
                    for (int c = 0; c < tabPanel.Controls.Count; c++)
                    {
                        var card = tabPanel.Controls[c] as Card;
                        if (card == null) continue;
                        if (cardW > 40 && card.Width != cardW) card.Width = cardW;
                        int innerTargetW = Math.Max(10, card.ClientSize.Width - card.Padding.Horizontal);
                        for (int k = 0; k < card.Controls.Count; k++)
                        {
                            var inner = card.Controls[k] as VStack;
                            if (inner == null) continue;
                            if (innerTargetW > 40 && inner.Width != innerTargetW) inner.Width = innerTargetW;
                            LayoutNestedVStacks(inner);
                            int targetCardH = inner.Height + card.Padding.Vertical;
                            if (card.Height != targetCardH) card.Height = targetCardH;
                        }
                    }
                    tabPanel.PerformLayout();
                }
                int afterW = (_configScrollBody != null && _configScrollBody.ClientSize.Width > 40)
                    ? (_configScrollBody.ClientSize.Width - _configScrollBody.Padding.Horizontal)
                    : 0;
                if (afterW == bodyW) break;
            }
        }

        private Panel BuildInboundSubTabs(bool isHistory)
        {
            var bar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 54,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 0, 0, 10)
            };
            var btnCreate = new SoftButton("Tạo phiếu nhập", isHistory ? ButtonKind.Secondary : ButtonKind.Primary, "plus")
            {
                Dock = DockStyle.Left
            };
            btnCreate.Width = Math.Max(184, btnCreate.MeasureWidth());
            btnCreate.Click += (s, e) => SwitchTab("inbound");
            var btnDetail = new SoftButton("Chi tiết phiếu nhập", isHistory ? ButtonKind.Primary : ButtonKind.Secondary, "receipt")
            {
                Dock = DockStyle.Left
            };
            btnDetail.Width = Math.Max(206, btnDetail.MeasureWidth());
            btnDetail.Click += (s, e) => SwitchTab("inbound_history");
            bar.Controls.Add(btnDetail);
            bar.Controls.Add(Spacer(10, 10, DockStyle.Left));
            bar.Controls.Add(btnCreate);
            return bar;
        }

        private void InitInboundView()
        {
            panelInbound = NewPage();
            var header = new PageHeader("Nhập kho", "Tạo phiếu nhập gồm một hoặc nhiều sản phẩm, sau đó quét thẻ RFID cho từng dòng.");
            var btnImportPo = new SoftButton("Import đơn PO", ButtonKind.Primary, "upload");
            btnImportPo.Click += (s, e) => ShowImportInboundPoDialog();
            header.AddAction(btnImportPo);
            var btnViewPo = new SoftButton("Danh sách PO", ButtonKind.Secondary, "list");
            btnViewPo.Click += (s, e) => ShowInboundPoListDialog();
            header.AddAction(btnViewPo);
            var btnInboundHistory = new SoftButton("Chi tiết phiếu nhập", ButtonKind.Secondary, "receipt");
            btnInboundHistory.Click += (s, e) => SwitchTab("inbound_history");
            header.AddAction(btnInboundHistory);

            var body = Columns(new ColumnStyle(SizeType.Percent, 48f), new ColumnStyle(SizeType.Percent, 52f));

            txtInboundReceiptCode = new SoftInput(null) { Placeholder = "Ví dụ: PN-20261110-001" };
            txtInboundReceiptCode.Text = GenerateInboundReceiptCode();
            txtInboundReceiptCode.Box.CharacterCasing = CharacterCasing.Upper;
            txtInboundNotes = new SoftInput(null) { Placeholder = "Ghi chú lô hàng (tùy chọn)" };

            var supplierRow = new TableLayoutPanel
            {
                Height = 44,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            supplierRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            supplierRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 6f));
            supplierRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44f));
            supplierRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            cmbInboundSupplier = new SoftSelect { Placeholder = "Không chọn nhà cung cấp", Dock = DockStyle.Fill };
            var btnAddSupplier = new SoftButton("+", ButtonKind.Secondary, null) { Dock = DockStyle.Fill };
            btnAddSupplier.Click += (s, e) => ShowAddSupplierDialog();
            supplierRow.Controls.Add(cmbInboundSupplier, 0, 0);
            supplierRow.Controls.Add(new Panel { BackColor = Color.Transparent }, 1, 0);
            supplierRow.Controls.Add(btnAddSupplier, 2, 0);

            var binRow = new TableLayoutPanel
            {
                Height = 44,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            binRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            binRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 6f));
            binRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44f));
            binRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            cmbInboundBin = new SoftSelect { Placeholder = "Chưa có ô cất nào", Dock = DockStyle.Fill };
            var btnAddBin = new SoftButton("+", ButtonKind.Secondary, null) { Dock = DockStyle.Fill };
            btnAddBin.Click += (s, e) => ShowAddBinDialog();
            binRow.Controls.Add(cmbInboundBin, 0, 0);
            binRow.Controls.Add(new Panel { BackColor = Color.Transparent }, 1, 0);
            binRow.Controls.Add(btnAddBin, 2, 0);

            cmbInboundItem = new SoftSelect { Placeholder = "Chưa có sản phẩm trong danh mục" };
            cmbInboundItem.SelectedIndexChanged += (s, e) => HandleInboundSelectionComboChanged();
            cmbInboundBin.SelectedIndexChanged += (s, e) => HandleInboundSelectionComboChanged();

            btnInboundAddLine = new SoftButton("Thêm dòng sản phẩm", ButtonKind.Secondary, "plus") { Height = 42 };
            btnInboundAddLine.Click += (s, e) => HandleAddInboundLineClick();
            btnInboundRemoveLine = new SoftButton("Xóa dòng đang chọn", ButtonKind.DangerGhost, "trash") { Height = 42 };
            btnInboundRemoveLine.Click += (s, e) => HandleRemoveInboundLine();

            var topStack = new VStack { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = Padding.Empty, Gap = 8 };
            topStack.Controls.Add(new PairRow(new Field("Mã phiếu nhập", txtInboundReceiptCode), new Field("Ghi chú", txtInboundNotes)));
            topStack.Controls.Add(new PairRow(new Field("Nhà cung cấp", supplierRow), new Field("Vị trí ô cất", binRow)));
            topStack.Controls.Add(new Field("Sản phẩm nhập kho", cmbInboundItem));
            topStack.Controls.Add(new PairRow(btnInboundAddLine, btnInboundRemoveLine) { Height = 42 });

            gridInboundLines = Ui.CreateGrid("Chưa có dòng sản phẩm nào", "Chọn sản phẩm rồi bấm \"Thêm dòng sản phẩm\" hoặc quét thẻ RFID trực tiếp.");
            AddColumn(gridInboundLines, "stt", "STT", 62, false, false);
            AddColumn(gridInboundLines, "sku", "Mã SKU", 140, false, false);
            AddColumn(gridInboundLines, "name", "Sản phẩm", 0, true, false);
            AddColumn(gridInboundLines, "bin", "Ô cất", 100, false, false);
            AddColumn(gridInboundLines, "qty", "Số lượng", 96, false, true);
            gridInboundLines.SelectionChanged += (s, e) =>
            {
                if (_inboundUpdatingGrid || gridInboundLines.SelectedRows.Count == 0) return;
                int idx = gridInboundLines.SelectedRows[0].Index;
                if (idx >= 0 && idx < _inboundDraftLines.Count)
                {
                    _inboundActiveLineIndex = idx;
                    SyncInboundCombosToActiveLine();
                    RefreshInboundActiveLineView();
                }
            };
            gridInboundLines.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    HandleRemoveInboundLine();
                }
            };
            var draftMenu = new ContextMenuStrip();
            var miDelDraft = draftMenu.Items.Add("Xóa dòng sản phẩm này");
            miDelDraft.Click += (s, e) => HandleRemoveInboundLine();
            gridInboundLines.ContextMenuStrip = draftMenu;

            var gridHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(0, 10, 0, 10) };
            gridHost.Controls.Add(GridCard(gridInboundLines));

            var submitHost = new Panel { Dock = DockStyle.Bottom, BackColor = Theme.Surface, Height = 56, Padding = new Padding(0, 6, 0, 0) };
            var btnSubmit = new SoftButton("Nhập kho", ButtonKind.Primary, "check") { Dock = DockStyle.Fill };
            btnSubmit.Click += (s, e) => HandleSubmitInbound();
            submitHost.Controls.Add(btnSubmit);

            var innerForm = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(22, 18, 22, 18) };
            innerForm.Controls.Add(gridHost);
            innerForm.Controls.Add(submitHost);
            innerForm.Controls.Add(topStack);

            var formCard = new Card();
            formCard.Controls.Add(innerForm);
            body.Controls.Add(formCard, 0, 0);

            var epcCard = new Card { Padding = new Padding(22) };
            lblInboundCount = new Label { Text = "Thẻ RFID dòng đang chọn · 0", Dock = DockStyle.Top, AutoSize = false, Height = 32, Font = Theme.Heading, ForeColor = Theme.Ink };
            lblInboundLineHint = new Label { Text = "", Visible = false, Dock = DockStyle.Top, AutoSize = false, Height = 30, Font = Theme.Small, ForeColor = Theme.Accent, TextAlign = ContentAlignment.TopLeft };

            listInboundEpcs = new EpcView("Chưa quét thẻ nào", "Bấm cò súng trên đầu đọc hoặc máy quét để thêm thẻ vào dòng sản phẩm đang chọn.") { Dock = DockStyle.Fill };

            var bottomRow = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Theme.Surface, Padding = new Padding(0, 12, 0, 0) };
            var btnClearLine = new SoftButton("Xóa thẻ dòng này", ButtonKind.DangerGhost, "trash") { Dock = DockStyle.Left };
            btnClearLine.Width = Math.Max(188, btnClearLine.MeasureWidth());
            btnClearLine.Click += (s, e) => HandleClearActiveInboundLineEpcs();
            var btnResetDraft = new SoftButton("Làm mới phiếu", ButtonKind.Secondary, "refresh") { Dock = DockStyle.Right };
            btnResetDraft.Width = Math.Max(168, btnResetDraft.MeasureWidth());
            btnResetDraft.Click += (s, e) => ResetInboundDraft(true);
            bottomRow.Controls.Add(btnClearLine);
            bottomRow.Controls.Add(btnResetDraft);

            epcCard.Controls.Add(listInboundEpcs);
            epcCard.Controls.Add(bottomRow);
            epcCard.Controls.Add(Spacer(10, 4, DockStyle.Top));
            epcCard.Controls.Add(lblInboundLineHint);
            epcCard.Controls.Add(lblInboundCount);
            body.Controls.Add(epcCard, 2, 0);

            panelInbound.Controls.Add(body);
            panelInbound.Controls.Add(BuildInboundSubTabs(false));
            panelInbound.Controls.Add(header);
        }

        private void InitInboundHistoryView()
        {
            panelInboundHistory = NewPage();
            var header = new PageHeader("Chi tiết phiếu nhập hàng", "Tra cứu chi tiết phiếu nhập, danh sách sản phẩm, thẻ RFID và xem trước bản in phiếu nhập.");
            var btnPreview = new SoftButton("Xem & In phiếu", ButtonKind.Secondary, "receipt");
            btnPreview.Click += (s, e) => HandlePreviewSelectedInboundReceipt();
            var btnDelete = new SoftButton("Xóa phiếu", ButtonKind.DangerGhost, "trash");
            btnDelete.Click += (s, e) => DeleteSelectedInboundReceipt();
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "refresh");
            btnRefresh.Click += (s, e) => LoadInboundHistoryData();
            var btnBack = new SoftButton("Tạo phiếu nhập", ButtonKind.Primary, "plus");
            btnBack.Click += (s, e) => SwitchTab("inbound");
            header.AddAction(btnPreview);
            header.AddAction(btnDelete);
            header.AddAction(btnRefresh);
            header.AddAction(btnBack);

            statInboundHistory = new StatStrip();
            statInboundHistory.SetItems(
                new StatItem("Tổng phiếu", "0", Theme.Ink),
                new StatItem("Tổng dòng SP", "0", Theme.Accent),
                new StatItem("Tổng thẻ RFID", "0", Theme.Success));

            var body = Columns(new ColumnStyle(SizeType.Percent, 50f), new ColumnStyle(SizeType.Percent, 50f));

            var searchBox = new SoftInput("search") { Dock = DockStyle.Top, Placeholder = "Tìm mã phiếu, nhà cung cấp, SKU, ghi chú..." };
            txtInboundHistorySearch = searchBox.Box;
            txtInboundHistorySearch.TextChanged += Ui.Debounced(FilterInboundHistoryData);

            gridInboundReceipts = Ui.CreateGrid("Chưa có phiếu nhập nào", "Lưu phiếu nhập ở màn hình Nhập kho để chi tiết xuất hiện tại đây.");
            AddColumn(gridInboundReceipts, "id", "ID", 10, false, false);
            AddColumn(gridInboundReceipts, "code", "Mã phiếu nhập", 175, false, false);
            AddColumn(gridInboundReceipts, "created_at", "Thời gian", 145, false, false);
            AddColumn(gridInboundReceipts, "supplier", "Nhà cung cấp", 0, true, false);
            AddColumn(gridInboundReceipts, "total_items", "Số lượng", 96, false, true);
            AddColumn(gridInboundReceipts, "notes", "Ghi chú", 135, false, false);
            gridInboundReceipts.Columns[0].Visible = false;
            gridInboundReceipts.SelectionChanged += (s, e) =>
            {
                if (_inboundReceiptsPopulating || gridInboundReceipts.SelectedRows.Count == 0) return;
                var cell0 = gridInboundReceipts.SelectedRows[0].Cells[0].Value;
                SelectInboundReceiptById(cell0 != null ? cell0.ToString() : null);
            };
            gridInboundReceipts.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) HandlePreviewSelectedInboundReceipt();
            };
            gridInboundReceipts.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    DeleteSelectedInboundReceipt();
                }
            };
            var historyMenu = new ContextMenuStrip();
            var miPreview = historyMenu.Items.Add("Xem & In phiếu nhập...");
            miPreview.Click += (s, e) => HandlePreviewSelectedInboundReceipt();
            var miDel = historyMenu.Items.Add("Xóa phiếu nhập");
            miDel.Click += (s, e) => DeleteSelectedInboundReceipt();
            gridInboundReceipts.ContextMenuStrip = historyMenu;

            var leftHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Ground, Padding = Padding.Empty };
            leftHost.Controls.Add(GridCard(gridInboundReceipts));
            leftHost.Controls.Add(Spacer(10, 12, DockStyle.Top));
            leftHost.Controls.Add(searchBox);
            body.Controls.Add(leftHost, 0, 0);

            var rightCard = new Card { Padding = new Padding(22) };
            lblInboundReceiptTitle = new Label { Text = "Chọn một phiếu nhập để xem chi tiết", Dock = DockStyle.Top, AutoSize = false, Height = 32, Font = Theme.Heading, ForeColor = Theme.Ink };
            lblInboundReceiptMeta = new Label { Text = "", Dock = DockStyle.Top, AutoSize = false, Height = 38, Font = Theme.Body, ForeColor = Theme.Muted, TextAlign = ContentAlignment.TopLeft };

            gridInboundReceiptItems = Ui.CreateGrid("Chưa có dòng sản phẩm", "Các sản phẩm thuộc phiếu nhập đã chọn sẽ hiển thị tại đây.");
            AddColumn(gridInboundReceiptItems, "stt", "STT", 62, false, false);
            AddColumn(gridInboundReceiptItems, "sku", "Mã SKU", 135, false, false);
            AddColumn(gridInboundReceiptItems, "name", "Sản phẩm", 0, true, false);
            AddColumn(gridInboundReceiptItems, "bin", "Ô cất", 100, false, false);
            AddColumn(gridInboundReceiptItems, "qty", "Số lượng", 96, false, true);
            gridInboundReceiptItems.SelectionChanged += (s, e) =>
            {
                if (gridInboundReceiptItems.SelectedRows.Count == 0) return;
                ShowInboundReceiptLineEpcs(gridInboundReceiptItems.SelectedRows[0].Tag as Dictionary<string, object>);
            };

            var itemsPanel = new Panel { Dock = DockStyle.Top, Height = 236, BackColor = Theme.Surface };
            itemsPanel.Controls.Add(GridCard(gridInboundReceiptItems));

            listInboundReceiptEpcs = new EpcView("Chọn dòng sản phẩm để xem thẻ", "Thẻ RFID của dòng sản phẩm đang chọn sẽ hiển thị tại đây.") { Dock = DockStyle.Fill };

            rightCard.Controls.Add(listInboundReceiptEpcs);
            rightCard.Controls.Add(Spacer(10, 12, DockStyle.Top));
            rightCard.Controls.Add(itemsPanel);
            rightCard.Controls.Add(Spacer(10, 10, DockStyle.Top));
            rightCard.Controls.Add(lblInboundReceiptMeta);
            rightCard.Controls.Add(lblInboundReceiptTitle);
            body.Controls.Add(rightCard, 2, 0);

            panelInboundHistory.Controls.Add(body);
            panelInboundHistory.Controls.Add(statInboundHistory);
            panelInboundHistory.Controls.Add(BuildInboundSubTabs(true));
            panelInboundHistory.Controls.Add(header);
        }

        private static int DrawInboundReceipt(Graphics g, int width, Dictionary<string, object> receipt, bool measureOnly)
        {
            Gfx.Smooth(g);
            int pad = 26;
            int innerW = Math.Max(320, width - pad * 2);
            float y = 24f;

            using (var fTitle = new Font("Segoe UI Semibold", 15.5f, FontStyle.Bold))
            using (var fSub = new Font("Segoe UI", 9.5f, FontStyle.Regular))
            using (var fBody = new Font("Segoe UI", 10f, FontStyle.Regular))
            using (var fBold = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
            using (var brushInk = new SolidBrush(Theme.Ink))
            using (var brushMuted = new SolidBrush(Theme.Muted))
            using (var penLine = new Pen(Theme.Hairline, 1f))
            using (var sfCenter = new StringFormat { Alignment = StringAlignment.Center })
            using (var sfRight = new StringFormat { Alignment = StringAlignment.Far })
            using (var sfLeft = new StringFormat { Alignment = StringAlignment.Near })
            {
                if (!measureOnly) g.DrawString("PHIẾU NHẬP KHO", fTitle, brushInk, new RectangleF(pad, y, innerW, 30f), sfCenter);
                y += 30f;
                if (!measureOnly) g.DrawString("WMS & EAM · CHI TIẾT PHIẾU NHẬP HÀNG", fSub, brushMuted, new RectangleF(pad, y, innerW, 20f), sfCenter);
                y += 28f;

                string code = SafeString(receipt, "code", "-");
                string timeText = FormatStocktakeTime(SafeString(receipt, "created_at"));
                string sup = SafeString(receipt, "supplier_name");
                string notes = SafeString(receipt, "notes");

                string[] mLabels = new[] { "Mã phiếu nhập:", "Thời gian nhập:", "Nhà cung cấp:", "Ghi chú:" };
                string[] mVals = new[] { code, timeText, string.IsNullOrEmpty(sup) ? "-" : sup, string.IsNullOrEmpty(notes) ? "-" : notes };
                for (int i = 0; i < mLabels.Length; i++)
                {
                    if (!measureOnly)
                    {
                        g.DrawString(mLabels[i], fSub, brushMuted, new RectangleF(pad, y, 132f, 21f), sfLeft);
                        g.DrawString(mVals[i], fBold, brushInk, new RectangleF(pad + 132f, y, innerW - 132f, 21f), sfLeft);
                    }
                    y += 22f;
                }

                y += 8f;
                if (!measureOnly) g.DrawLine(penLine, pad, y, pad + innerW, y);
                y += 8f;

                float colSttW = 44f;
                float colSkuW = 108f;
                float colBinW = 90f;
                float colQtyW = 68f;
                float colNameW = Math.Max(110f, innerW - colSttW - colSkuW - colBinW - colQtyW);

                float xStt = pad;
                float xSku = xStt + colSttW;
                float xName = xSku + colSkuW;
                float xBin = xName + colNameW;
                float xQty = xBin + colBinW;

                if (!measureOnly)
                {
                    g.DrawString("STT", fBold, brushMuted, new RectangleF(xStt, y, colSttW, 22f), sfLeft);
                    g.DrawString("Mã SKU", fBold, brushMuted, new RectangleF(xSku, y, colSkuW, 22f), sfLeft);
                    g.DrawString("Tên sản phẩm", fBold, brushMuted, new RectangleF(xName, y, colNameW, 22f), sfLeft);
                    g.DrawString("Ô cất", fBold, brushMuted, new RectangleF(xBin, y, colBinW, 22f), sfLeft);
                    g.DrawString("Số lượng", fBold, brushMuted, new RectangleF(xQty, y, colQtyW, 22f), sfRight);
                }
                y += 24f;
                if (!measureOnly) g.DrawLine(penLine, pad, y, pad + innerW, y);
                y += 8f;

                var lines = ExtractInboundReceiptLines(receipt);
                int totalTags = SafeInt(receipt, "total_items", 0);
                int sumQty = 0;
                for (int i = 0; i < lines.Count; i++)
                {
                    var ln = lines[i];
                    string sku = SafeString(ln, "sku");
                    string name = SafeString(ln, "name");
                    string binCode = SafeString(ln, "bin_code");
                    int qty = SafeInt(ln, "quantity", 0);
                    sumQty += qty;
                    SizeF mName = g.MeasureString(name, fBody, (int)colNameW);
                    float rowH = Math.Max(24f, mName.Height + 6f);
                    if (!measureOnly)
                    {
                        g.DrawString((i + 1).ToString(CultureInfo.InvariantCulture), fBody, brushMuted, new RectangleF(xStt, y, colSttW, rowH), sfLeft);
                        g.DrawString(sku, fBody, brushInk, new RectangleF(xSku, y, colSkuW, rowH), sfLeft);
                        g.DrawString(name, fBody, brushInk, new RectangleF(xName, y, colNameW, rowH), sfLeft);
                        g.DrawString(string.IsNullOrEmpty(binCode) ? "-" : binCode, fBody, brushInk, new RectangleF(xBin, y, colBinW, rowH), sfLeft);
                        g.DrawString(qty.ToString(CultureInfo.InvariantCulture), fBold, brushInk, new RectangleF(xQty, y, colQtyW, rowH), sfRight);
                    }
                    y += rowH + 3f;
                }
                if (totalTags <= 0) totalTags = sumQty;

                y += 6f;
                if (!measureOnly) g.DrawLine(penLine, pad, y, pad + innerW, y);
                y += 10f;
                if (!measureOnly)
                {
                    g.DrawString("Tổng cộng: " + lines.Count + " dòng sản phẩm · " + totalTags + " thẻ RFID", fBold, brushInk, new RectangleF(pad, y, innerW, 24f), sfRight);
                }
                y += 38f;
                if (!measureOnly)
                {
                    g.DrawString("Người lập phiếu", fBold, brushMuted, new RectangleF(pad, y, innerW / 2f, 22f), sfCenter);
                    g.DrawString("Thủ kho xác nhận", fBold, brushMuted, new RectangleF(pad + innerW / 2f, y, innerW / 2f, 22f), sfCenter);
                }
                y += 58f;
            }
            return (int)Math.Ceiling(y);
        }

        private void ShowInboundReceiptPreviewDialog(Dictionary<string, object> receipt)
        {
            if (receipt == null) return;
            string code = SafeString(receipt, "code", "");
            var form = Ui.CreateDialog("Xem & In phiếu nhập · " + code, 720, 680);

            int paperWidth = 620;
            int paperHeight = 440;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                paperHeight = Math.Max(340, DrawInboundReceipt(g, paperWidth, receipt, true));
            }

            var scroll = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                AutoScroll = true,
                Padding = new Padding(24, 18, 24, 18)
            };
            var paper = new Panel
            {
                Width = paperWidth,
                Height = paperHeight,
                Location = new Point(34, 18),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            paper.Paint += (s, e) => DrawInboundReceipt(e.Graphics, paper.Width, receipt, false);
            scroll.Controls.Add(paper);

            var btnClose = new SoftButton("Đóng", ButtonKind.Secondary, null);
            btnClose.Click += (s, e) => form.Close();
            var btnPrint = new SoftButton("In phiếu nhập", ButtonKind.Primary, "receipt");
            Label error;
            var footer = DialogFooter(out error, btnPrint, btnClose);

            btnPrint.Click += (s, e) =>
            {
                try
                {
                    using (var pd = new PrintDocument())
                    {
                        pd.DocumentName = "PhieuNhap-" + code;
                        pd.PrintPage += (ps, pe) =>
                        {
                            int printW = Math.Max(420, Math.Min(680, pe.MarginBounds.Width));
                            pe.Graphics.TranslateTransform(pe.MarginBounds.Left, pe.MarginBounds.Top);
                            DrawInboundReceipt(pe.Graphics, printW, receipt, false);
                            pe.HasMorePages = false;
                        };
                        using (var dlg = new PrintDialog { Document = pd, UseEXDialog = true })
                        {
                            if (dlg.ShowDialog(form) == DialogResult.OK)
                            {
                                pd.Print();
                                Notify("Đã gửi lệnh in phiếu nhập " + code);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    error.Text = "Không thể in phiếu nhập: " + ex.Message;
                }
            };

            form.Controls.Add(scroll);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private void ShowInboundReceiptLineEpcs(Dictionary<string, object> line)
        {
            listInboundReceiptEpcs.Clear();
            if (line == null) return;
            string epcsJson = SafeString(line, "epcs_json", "[]");
            var epcs = new List<string>();
            try
            {
                var arr = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(epcsJson) as object[];
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        string val = Convert.ToString(arr[i] ?? "").Trim();
                        if (!string.IsNullOrEmpty(val)) epcs.Add(val);
                    }
                }
            }
            catch
            {
            }
            listInboundReceiptEpcs.SetItems(epcs);
        }

        private void ShowAddSupplierDialog()
        {
            var form = Ui.CreateDialog("Thêm nhà cung cấp mới", 520, 460);

            var code = new SoftInput(null) { Placeholder = "Ví dụ: NCC-01" };
            var name = new SoftInput(null) { Placeholder = "Tên công ty hoặc xưởng gia công" };
            var phone = new SoftInput(null) { Placeholder = "Số điện thoại / hotline liên hệ" };

            var stack = new VStack { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(28, 26, 28, 0), Gap = 16 };
            stack.Controls.Add(new DialogHeader("Thêm nhà cung cấp", "Thông tin nhà cung cấp phục vụ theo dõi nguồn gốc hàng nhập kho."));
            stack.Controls.Add(new Field("Mã nhà cung cấp", code));
            stack.Controls.Add(new Field("Tên nhà cung cấp", name));
            stack.Controls.Add(new Field("Số điện thoại liên hệ", phone));

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton("Lưu nhà cung cấp", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnSave, btnCancel);

            btnSave.Click += (s, e) =>
            {
                var codeText = code.Text.Trim();
                var nameText = name.Text.Trim();
                if (codeText.Length == 0 || nameText.Length == 0)
                {
                    error.Text = "Vui lòng nhập Mã và Tên nhà cung cấp.";
                    return;
                }
                if (ApiClient.Instance.CreateSupplier(codeText, nameText, phone.Text.Trim(), ""))
                {
                    form.Close();
                    Notify("Đã thêm nhà cung cấp " + nameText);
                    LoadInboundData(codeText);
                }
                else
                {
                    error.Text = "Không thể lưu nhà cung cấp. Kiểm tra kết nối máy chủ.";
                }
            };

            form.Controls.Add(stack);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private void ShowAddBinDialog()
        {
            var form = Ui.CreateDialog("Thêm vị trí ô cất mới", 520, 400);

            var code = new SoftInput(null) { Placeholder = "Ví dụ: A-01-01" };
            var name = new SoftInput(null) { Placeholder = "Mô tả vị trí (tùy chọn)" };

            var stack = new VStack { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(28, 26, 28, 0), Gap = 16 };
            stack.Controls.Add(new DialogHeader("Thêm vị trí ô cất", "Tạo mã vị trí kệ / ô chứa để lưu trữ hàng hóa nhập kho."));
            stack.Controls.Add(new Field("Mã vị trí ô cất", code));
            stack.Controls.Add(new Field("Tên / Mô tả vị trí", name));

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton("Lưu vị trí", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnSave, btnCancel);

            btnSave.Click += (s, e) =>
            {
                var codeText = code.Text.Trim();
                var nameText = name.Text.Trim();
                if (codeText.Length == 0)
                {
                    error.Text = "Vui lòng nhập Mã vị trí ô cất.";
                    return;
                }
                if (string.IsNullOrEmpty(nameText)) nameText = codeText;
                if (ApiClient.Instance.CreateBin(_defaultWarehouseId ?? "", codeText, nameText))
                {
                    form.Close();
                    Notify("Đã thêm vị trí ô cất " + codeText);
                    LoadInboundData(null, codeText);
                }
                else
                {
                    error.Text = "Không thể lưu vị trí ô cất. Mã có thể đã tồn tại.";
                }
            };

            form.Controls.Add(stack);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private void InitCustomersView()
        {
            panelCustomers = NewPage();
            var header = new PageHeader("Khách hàng", "Quản lý danh sách khách hàng, số điện thoại và thông tin liên hệ.");
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "refresh");
            btnRefresh.Click += (s, e) =>
            {
                LoadCustomersData();
                Notify("Đã làm mới danh sách khách hàng");
            };
            var btnEdit = new SoftButton("Sửa", ButtonKind.Secondary, "sliders");
            btnEdit.Click += (s, e) => HandleEditSelectedCustomer();
            var btnDelete = new SoftButton("Xóa", ButtonKind.DangerGhost, "trash");
            btnDelete.Click += (s, e) => HandleDeleteSelectedCustomer();
            var btnAdd = new SoftButton("Thêm khách hàng", ButtonKind.Primary, "plus");
            btnAdd.Click += (s, e) => ShowCustomerDialog(null);
            header.AddAction(btnRefresh);
            header.AddAction(btnEdit);
            header.AddAction(btnDelete);
            header.AddAction(btnAdd);

            statCustomers = new StatStrip();
            statCustomers.SetItems(
                new StatItem("Tổng khách hàng", "0", Theme.Ink),
                new StatItem("Có số điện thoại", "0", Theme.Accent));

            var searchRow = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = Theme.Ground, Padding = new Padding(0, 0, 0, 18) };
            var search = new SoftInput("search") { Dock = DockStyle.Left, Width = 500, Placeholder = "Tìm theo mã KH, tên khách hàng hoặc SĐT" };
            txtCustomersSearch = search.Box;
            txtCustomersSearch.TextChanged += Ui.Debounced(FilterCustomersData);
            searchRow.Controls.Add(search);
            BindResponsiveSearchWidth(searchRow, search, null);

            gridCustomers = Ui.CreateGrid("Chưa có khách hàng nào", "Chọn \"Thêm khách hàng\" để tạo hồ sơ khách hàng mới.");
            gridCustomers.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) HandleEditSelectedCustomer();
            };
            gridCustomers.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    HandleDeleteSelectedCustomer();
                }
            };
            var custMenu = new ContextMenuStrip();
            var miEdit = custMenu.Items.Add("Sửa khách hàng...");
            miEdit.Click += (s, e) => HandleEditSelectedCustomer();
            var miDel = custMenu.Items.Add("Xóa khách hàng");
            miDel.Click += (s, e) => HandleDeleteSelectedCustomer();
            gridCustomers.ContextMenuStrip = custMenu;

            AddColumn(gridCustomers, "stt", "STT", 62, false, false);
            AddColumn(gridCustomers, "code", "Mã KH", 145, false, false);
            AddColumn(gridCustomers, "name", "Tên khách hàng", 0, true, false);
            AddColumn(gridCustomers, "phone", "Số điện thoại", 155, false, false);
            AddColumn(gridCustomers, "address", "Địa chỉ", 220, false, false);
            AddColumn(gridCustomers, "notes", "Ghi chú", 165, false, false);

            panelCustomers.Controls.Add(GridCard(gridCustomers));
            panelCustomers.Controls.Add(searchRow);
            panelCustomers.Controls.Add(statCustomers);
            panelCustomers.Controls.Add(header);
        }

        private void ShowCustomerDialog(Dictionary<string, object> existing, Action<string> onSavedId = null)
        {
            bool isEdit = existing != null;
            string id = isEdit ? SafeString(existing, "id") : "";
            var form = Ui.CreateDialog(isEdit ? "Sửa khách hàng" : "Thêm khách hàng mới", 560, 590);

            var txtCode = new SoftInput(null) { Placeholder = "Ví dụ: KH001" };
            txtCode.Box.CharacterCasing = CharacterCasing.Upper;
            txtCode.Text = isEdit ? SafeString(existing, "code") : ("KH-" + DateTime.Now.ToString("yyMMdd-HHmmss"));

            var txtName = new SoftInput(null) { Placeholder = "Họ và tên khách hàng hoặc đơn vị" };
            if (isEdit) txtName.Text = SafeString(existing, "name");

            var txtPhone = new SoftInput(null) { Placeholder = "Số điện thoại liên hệ" };
            if (isEdit) txtPhone.Text = SafeString(existing, "phone");

            var txtAddress = new SoftInput(null) { Placeholder = "Địa chỉ giao nhận / hóa đơn" };
            if (isEdit) txtAddress.Text = SafeString(existing, "address");

            var txtNotes = new SoftInput(null) { Placeholder = "Ghi chú thêm (tùy chọn)" };
            if (isEdit) txtNotes.Text = SafeString(existing, "notes");

            var scroll = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            var stack = new VStack { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(28, 24, 28, 16), Gap = 14 };
            stack.Controls.Add(new DialogHeader(
                isEdit ? "Sửa thông tin khách hàng" : "Thêm khách hàng mới",
                "Lưu thông tin khách hàng / đối tác để chọn nhanh khi bán hàng POS và xuất điều chuyển."));
            stack.Controls.Add(new PairRow(new Field("Mã KH *", txtCode), new Field("Số điện thoại", txtPhone)));
            stack.Controls.Add(new Field("Tên khách hàng *", txtName));
            stack.Controls.Add(new Field("Địa chỉ", txtAddress));
            stack.Controls.Add(new Field("Ghi chú", txtNotes));
            scroll.Controls.Add(stack);

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton(isEdit ? "Lưu thay đổi" : "Lưu khách hàng", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnSave, btnCancel);

            btnSave.Click += (s, e) =>
            {
                string codeText = txtCode.Text.Trim().ToUpperInvariant();
                string nameText = txtName.Text.Trim();
                if (codeText.Length == 0 || nameText.Length == 0)
                {
                    error.Text = "Vui lòng nhập Mã KH và Tên khách hàng.";
                    return;
                }
                string phoneText = txtPhone.Text.Trim();
                string addrText = txtAddress.Text.Trim();
                string notesText = txtNotes.Text.Trim();

                string err;
                string savedId = id;
                bool ok = isEdit
                    ? ApiClient.Instance.UpdateCustomer(id, codeText, nameText, phoneText, addrText, notesText, out err)
                    : ApiClient.Instance.CreateCustomer(codeText, nameText, phoneText, addrText, notesText, out savedId, out err);

                if (ok)
                {
                    form.Close();
                    Notify((isEdit ? "Đã cập nhật khách hàng " : "Đã thêm khách hàng ") + nameText);
                    LoadCustomersData();
                    if (onSavedId != null)
                    {
                        onSavedId(savedId);
                    }
                    else
                    {
                        LoadPosCustomers();
                    }
                }
                else
                {
                    error.Text = string.IsNullOrEmpty(err) ? "Không thể lưu khách hàng. Kiểm tra kết nối máy chủ." : err;
                }
            };

            form.Controls.Add(scroll);
            form.Controls.Add(footer);
            form.AcceptButton = null;
            form.ShowDialog(this);
        }

        private void InitCouponsView()
        {
            panelCoupons = NewPage();
            var header = new PageHeader("Quản lý Coupon", "Tạo mã giảm giá theo đơn hàng, sản phẩm, phiếu nhập hàng hoặc khách hàng chỉ định.");
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "refresh");
            btnRefresh.Click += (s, e) =>
            {
                LoadCouponsData();
                Notify("Đã làm mới danh sách coupon");
            };
            var btnEdit = new SoftButton("Sửa", ButtonKind.Secondary, "sliders");
            btnEdit.Click += (s, e) => HandleEditSelectedCoupon();
            var btnDelete = new SoftButton("Xóa", ButtonKind.DangerGhost, "trash");
            btnDelete.Click += (s, e) => HandleDeleteSelectedCoupon();
            var btnAdd = new SoftButton("Thêm coupon", ButtonKind.Primary, "plus");
            btnAdd.Click += (s, e) => ShowCouponDialog(null);
            header.AddAction(btnRefresh);
            header.AddAction(btnEdit);
            header.AddAction(btnDelete);
            header.AddAction(btnAdd);

            statCoupons = new StatStrip();
            statCoupons.SetItems(
                new StatItem("Tổng mã", "0", Theme.Ink),
                new StatItem("Đang hoạt động", "0", Theme.Success),
                new StatItem("Hết hạn / Hết lượt", "0", Theme.Muted));

            var searchRow = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = Theme.Ground, Padding = new Padding(0, 0, 0, 18) };
            var search = new SoftInput("search") { Dock = DockStyle.Left, Width = 500, Placeholder = "Tìm theo mã coupon, sản phẩm, phiếu nhập, khách hàng..." };
            txtCouponsSearch = search.Box;
            txtCouponsSearch.TextChanged += Ui.Debounced(FilterCouponsData);
            searchRow.Controls.Add(search);
            BindResponsiveSearchWidth(searchRow, search, null);

            gridCoupons = Ui.CreateGrid("Chưa có mã coupon nào", "Chọn \"Thêm coupon\" để tạo chương trình giảm giá mới.");
            gridCoupons.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) HandleEditSelectedCoupon();
            };
            gridCoupons.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    HandleDeleteSelectedCoupon();
                }
            };
            var couponMenu = new ContextMenuStrip();
            var miEdit = couponMenu.Items.Add("Sửa coupon...");
            miEdit.Click += (s, e) => HandleEditSelectedCoupon();
            var miDel = couponMenu.Items.Add("Xóa coupon");
            miDel.Click += (s, e) => HandleDeleteSelectedCoupon();
            gridCoupons.ContextMenuStrip = couponMenu;

            AddColumn(gridCoupons, "stt", "STT", 62, false, false);
            AddColumn(gridCoupons, "code", "Mã coupon", 145, false, false);
            AddColumn(gridCoupons, "discount", "Mức giảm", 175, false, false);
            AddColumn(gridCoupons, "min_order", "Đơn tối thiểu", 135, false, true);
            AddColumn(gridCoupons, "scope", "Phạm vi áp dụng", 0, true, false);
            AddColumn(gridCoupons, "usage", "Lượt dùng", 110, false, true);
            AddColumn(gridCoupons, "expiry", "Hạn sử dụng", 130, false, false);
            AddColumn(gridCoupons, "status", "Trạng thái", 125, false, false);
            AddColumn(gridCoupons, "raw_status", "Raw", 10, false, false);
            gridCoupons.Columns["raw_status"].Visible = false;

            gridCoupons.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= gridCoupons.Rows.Count || e.ColumnIndex != 7) return;
                var rawVal = gridCoupons.Rows[e.RowIndex].Cells["raw_status"].Value;
                string st = rawVal != null ? rawVal.ToString() : "";
                Color fg = st == "ACTIVE" ? Theme.Success : (st == "PAUSED" ? Theme.Muted : Theme.Danger);
                e.CellStyle.Font = Theme.BodyStrong;
                e.CellStyle.ForeColor = fg;
                e.CellStyle.SelectionForeColor = fg;
            };

            panelCoupons.Controls.Add(GridCard(gridCoupons));
            panelCoupons.Controls.Add(searchRow);
            panelCoupons.Controls.Add(statCoupons);
            panelCoupons.Controls.Add(header);
        }

        private void ShowCouponDialog(Dictionary<string, object> existing)
        {
            bool isEdit = existing != null;
            string id = isEdit ? SafeString(existing, "id") : "";
            var form = Ui.CreateDialog(isEdit ? "Sửa mã coupon" : "Tạo mã coupon mới", 660, 740);

            var txtCode = new SoftInput(null) { Placeholder = "Ví dụ: SALE10, TET2026" };
            txtCode.Box.CharacterCasing = CharacterCasing.Upper;
            if (isEdit) txtCode.Text = SafeString(existing, "code");

            var cmbType = new SoftSelect();
            cmbType.Items.Add(new ComboBoxItem("PERCENT", "Theo phần trăm (%)"));
            cmbType.Items.Add(new ComboBoxItem("FIXED", "Số tiền cố định (VNĐ)"));
            string initType = isEdit ? SafeString(existing, "discount_type", "PERCENT").ToUpperInvariant() : "PERCENT";
            cmbType.SelectedIndex = initType == "FIXED" ? 1 : 0;

            var txtValue = new SoftInput(null) { Placeholder = initType == "PERCENT" ? "10" : "50000" };
            if (isEdit)
            {
                decimal v = SafeDecimal(existing, "discount_value");
                txtValue.Text = initType == "PERCENT"
                    ? v.ToString("0.##", CultureInfo.InvariantCulture)
                    : v.ToString("0", CultureInfo.InvariantCulture);
            }

            var txtMaxDiscount = new SoftInput(null) { Placeholder = "0 = Không giới hạn" };
            if (isEdit)
            {
                decimal mx = SafeDecimal(existing, "max_discount_amount");
                if (mx > 0m) txtMaxDiscount.Text = mx.ToString("0", CultureInfo.InvariantCulture);
            }

            var txtMinOrder = new SoftInput(null) { Placeholder = "0 = Không yêu cầu" };
            if (isEdit)
            {
                decimal mo = SafeDecimal(existing, "min_order_amount");
                if (mo > 0m) txtMinOrder.Text = mo.ToString("0", CultureInfo.InvariantCulture);
            }

            var txtUsageLimit = new SoftInput(null) { Placeholder = "0 = Không giới hạn" };
            txtUsageLimit.Box.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
            };
            if (isEdit)
            {
                int ul = SafeInt(existing, "usage_limit", 0);
                if (ul > 0) txtUsageLimit.Text = ul.ToString(CultureInfo.InvariantCulture);
            }

            var expiryHost = new Panel { Height = 44, BackColor = Theme.Surface };
            var chkHasExpiry = new CheckBox
            {
                Text = "Có hạn",
                Dock = DockStyle.Left,
                Width = 96,
                Font = Theme.Body,
                ForeColor = Theme.Ink,
                BackColor = Theme.Surface
            };
            var dtpWrap = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(4, 8, 0, 0) };
            var dtpExpiry = new DateTimePicker
            {
                Dock = DockStyle.Fill,
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "dd/MM/yyyy",
                Font = Theme.Body,
                Value = DateTime.Today.AddDays(30)
            };
            dtpWrap.Controls.Add(dtpExpiry);
            expiryHost.Controls.Add(dtpWrap);
            expiryHost.Controls.Add(chkHasExpiry);

            string initExpStr = isEdit ? SafeString(existing, "expires_at").Trim() : "";
            DateTime initExpDate;
            if (!string.IsNullOrEmpty(initExpStr) &&
                (DateTime.TryParseExact(initExpStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out initExpDate) ||
                 DateTime.TryParse(initExpStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out initExpDate)))
            {
                chkHasExpiry.Checked = true;
                if (initExpDate >= dtpExpiry.MinDate && initExpDate <= dtpExpiry.MaxDate) dtpExpiry.Value = initExpDate;
                dtpExpiry.Enabled = true;
            }
            else
            {
                chkHasExpiry.Checked = false;
                dtpExpiry.Enabled = false;
            }
            chkHasExpiry.CheckedChanged += (s, e) => { dtpExpiry.Enabled = chkHasExpiry.Checked; };

            var chkActive = new CheckBox
            {
                Text = "Đang kích hoạt sử dụng",
                Checked = !isEdit || SafeInt(existing, "is_active", 1) != 0,
                Height = 44,
                Font = Theme.Body,
                ForeColor = Theme.Ink,
                BackColor = Theme.Surface
            };

            var cmbScope = new SoftSelect();
            cmbScope.Items.Add(new ComboBoxItem("ALL", "Toàn bộ đơn hàng"));
            cmbScope.Items.Add(new ComboBoxItem("ITEMS", "Theo sản phẩm chỉ định"));
            cmbScope.Items.Add(new ComboBoxItem("RECEIPTS", "Theo phiếu nhập hàng"));
            string initScope = isEdit ? SafeString(existing, "apply_scope", "ALL").ToUpperInvariant() : "ALL";
            cmbScope.SelectedIndex = initScope == "ITEMS" ? 1 : (initScope == "RECEIPTS" ? 2 : 0);

            var selectedItemSkus = new HashSet<string>(
                (isEdit && initScope == "ITEMS") ? ParseJsonStringArray(existing, "target_skus") : new List<string>(),
                StringComparer.OrdinalIgnoreCase);
            var selectedReceiptSkus = new HashSet<string>(
                (isEdit && initScope == "RECEIPTS") ? ParseJsonStringArray(existing, "target_skus") : new List<string>(),
                StringComparer.OrdinalIgnoreCase);

            var receiptCodeById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _inboundReceipts.Count; i++)
            {
                string rid = SafeString(_inboundReceipts[i], "id");
                string rcode = SafeString(_inboundReceipts[i], "code");
                if (!string.IsNullOrEmpty(rid) && !string.IsNullOrEmpty(rcode)) receiptCodeById[rid] = rcode;
            }
            var selectedReceiptCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (isEdit)
            {
                var rawReceipts = ParseJsonStringArray(existing, "target_receipts");
                for (int i = 0; i < rawReceipts.Count; i++)
                {
                    string rc = rawReceipts[i];
                    if (receiptCodeById.ContainsKey(rc)) rc = receiptCodeById[rc];
                    selectedReceiptCodes.Add(rc);
                }
            }

            var pnlTargets = new Panel { Height = 236, BackColor = Theme.Surface, Visible = initScope != "ALL" };
            var lblTargetsTitle = new Label
            {
                Text = "Chọn mục áp dụng (*)",
                Dock = DockStyle.Top,
                Height = 26,
                Font = Theme.Label,
                ForeColor = Color.FromArgb(40, 48, 64),
                BackColor = Theme.Surface
            };
            var chkTargets = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Body,
                BackColor = Theme.Surface,
                IntegralHeight = false
            };
            var lblTargetsEmpty = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = Theme.Body,
                ForeColor = Theme.Muted,
                BackColor = Theme.SurfaceTint,
                Visible = false
            };
            pnlTargets.Controls.Add(chkTargets);
            pnlTargets.Controls.Add(lblTargetsEmpty);
            pnlTargets.Controls.Add(lblTargetsTitle);

            var cmbReceiptItemMode = new SoftSelect();
            cmbReceiptItemMode.Items.Add(new ComboBoxItem("ALL", "Tất cả sản phẩm trong phiếu nhập"));
            cmbReceiptItemMode.Items.Add(new ComboBoxItem("SELECTED", "Chỉ chọn một số sản phẩm trong phiếu"));
            string initReceiptItemMode = (initScope == "RECEIPTS" && selectedReceiptSkus.Count > 0) ? "SELECTED" : "ALL";
            cmbReceiptItemMode.SelectedIndex = initReceiptItemMode == "SELECTED" ? 1 : 0;
            var fldReceiptItemMode = new Field("Sản phẩm trong phiếu nhập", cmbReceiptItemMode)
            {
                Visible = initScope == "RECEIPTS"
            };

            var pnlReceiptItemTargets = new Panel
            {
                Height = 216,
                BackColor = Theme.Surface,
                Visible = initScope == "RECEIPTS" && initReceiptItemMode == "SELECTED"
            };
            var lblReceiptItemsTitle = new Label
            {
                Text = "Chọn sản phẩm trong phiếu nhập đã chọn (*)",
                Dock = DockStyle.Top,
                Height = 26,
                Font = Theme.Label,
                ForeColor = Color.FromArgb(40, 48, 64),
                BackColor = Theme.Surface
            };
            var chkReceiptItems = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Body,
                BackColor = Theme.Surface,
                IntegralHeight = false
            };
            var lblReceiptItemsEmpty = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = Theme.Body,
                ForeColor = Theme.Muted,
                BackColor = Theme.SurfaceTint,
                Visible = false
            };
            pnlReceiptItemTargets.Controls.Add(chkReceiptItems);
            pnlReceiptItemTargets.Controls.Add(lblReceiptItemsEmpty);
            pnlReceiptItemTargets.Controls.Add(lblReceiptItemsTitle);

            var customerIdByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _customerItems.Count; i++)
            {
                string cid = SafeString(_customerItems[i], "id");
                string ccode = SafeString(_customerItems[i], "code");
                if (!string.IsNullOrEmpty(cid))
                {
                    customerIdByKey[cid] = cid;
                    if (!string.IsNullOrEmpty(ccode)) customerIdByKey[ccode] = cid;
                }
            }
            var selectedCustomerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (isEdit)
            {
                var rawCustomers = ParseJsonStringArray(existing, "target_customers");
                for (int i = 0; i < rawCustomers.Count; i++)
                {
                    string rc = rawCustomers[i];
                    if (customerIdByKey.ContainsKey(rc)) rc = customerIdByKey[rc];
                    selectedCustomerIds.Add(rc);
                }
            }

            var cmbCustomerScope = new SoftSelect();
            cmbCustomerScope.Items.Add(new ComboBoxItem("ALL", "Tất cả khách hàng (kể cả khách lẻ)"));
            cmbCustomerScope.Items.Add(new ComboBoxItem("CUSTOMERS", "Theo khách hàng chỉ định"));
            string initCustomerScope = selectedCustomerIds.Count > 0 ? "CUSTOMERS" : "ALL";
            cmbCustomerScope.SelectedIndex = initCustomerScope == "CUSTOMERS" ? 1 : 0;

            var pnlCustomerTargets = new Panel { Height = 216, BackColor = Theme.Surface, Visible = initCustomerScope == "CUSTOMERS" };
            var lblCustomerTargetsTitle = new Label
            {
                Text = "Chọn khách hàng áp dụng coupon (*)",
                Dock = DockStyle.Top,
                Height = 26,
                Font = Theme.Label,
                ForeColor = Color.FromArgb(40, 48, 64),
                BackColor = Theme.Surface
            };
            var chkCustomerTargets = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Body,
                BackColor = Theme.Surface,
                IntegralHeight = false
            };
            var lblCustomerTargetsEmpty = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = Theme.Body,
                ForeColor = Theme.Muted,
                BackColor = Theme.SurfaceTint,
                Visible = false
            };
            pnlCustomerTargets.Controls.Add(chkCustomerTargets);
            pnlCustomerTargets.Controls.Add(lblCustomerTargetsEmpty);
            pnlCustomerTargets.Controls.Add(lblCustomerTargetsTitle);

            var fldValue = new Field(initType == "PERCENT" ? "Giá trị giảm (%) *" : "Số tiền giảm (VNĐ) *", txtValue);
            var fldMaxDiscount = new Field("Giảm tối đa khi giảm % (VNĐ)", txtMaxDiscount);

            var scroll = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            var stack = new VStack { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(28, 22, 28, 18), Gap = 14 };
            stack.Controls.Add(new DialogHeader(
                isEdit ? "Sửa mã coupon" : "Tạo mã coupon mới",
                "Thiết lập mức giảm giá, phạm vi sản phẩm / phiếu nhập hàng và khách hàng áp dụng."));
            stack.Controls.Add(new PairRow(new Field("Mã coupon *", txtCode), new Field("Loại giảm giá", cmbType)));
            stack.Controls.Add(new PairRow(fldValue, fldMaxDiscount));
            stack.Controls.Add(new PairRow(new Field("Đơn tối thiểu (VNĐ)", txtMinOrder), new Field("Giới hạn lượt dùng", txtUsageLimit)));
            stack.Controls.Add(new PairRow(new Field("Hạn sử dụng", expiryHost), new Field("Trạng thái", chkActive)));
            stack.Controls.Add(new Field("Phạm vi áp dụng", cmbScope));
            stack.Controls.Add(pnlTargets);
            stack.Controls.Add(fldReceiptItemMode);
            stack.Controls.Add(pnlReceiptItemTargets);
            stack.Controls.Add(new Field("Khách hàng áp dụng", cmbCustomerScope));
            stack.Controls.Add(pnlCustomerTargets);
            scroll.Controls.Add(stack);

            bool updatingReceiptItems = false;
            Action refreshReceiptItemChecklist = () =>
            {
                string sc = cmbScope.SelectedItem != null ? cmbScope.SelectedItem.Value : "ALL";
                if (sc != "RECEIPTS")
                {
                    fldReceiptItemMode.Visible = false;
                    pnlReceiptItemTargets.Visible = false;
                    stack.PerformLayout();
                    return;
                }
                fldReceiptItemMode.Visible = true;
                string rmode = cmbReceiptItemMode.SelectedItem != null ? cmbReceiptItemMode.SelectedItem.Value : "ALL";
                if (rmode != "SELECTED")
                {
                    pnlReceiptItemTargets.Visible = false;
                    stack.PerformLayout();
                    return;
                }

                pnlReceiptItemTargets.Visible = true;
                updatingReceiptItems = true;
                try
                {
                    chkReceiptItems.Items.Clear();
                    if (selectedReceiptCodes.Count == 0)
                    {
                        lblReceiptItemsEmpty.Text = "Hãy tích chọn ít nhất một phiếu nhập ở trên để lọc sản phẩm.";
                        lblReceiptItemsEmpty.Visible = true;
                        chkReceiptItems.Visible = false;
                        stack.PerformLayout();
                        return;
                    }

                    var matchedReceiptKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var skuQty = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    var skuNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    var skuReceipts = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    var orderedSkus = new List<string>();

                    for (int i = 0; i < _inboundReceipts.Count; i++)
                    {
                        var rec = _inboundReceipts[i];
                        string rid = SafeString(rec, "id");
                        string rcode = SafeString(rec, "code");
                        bool inSel = (!string.IsNullOrEmpty(rcode) && selectedReceiptCodes.Contains(rcode)) ||
                            (!string.IsNullOrEmpty(rid) && selectedReceiptCodes.Contains(rid));
                        if (!inSel) continue;
                        if (!string.IsNullOrEmpty(rcode)) matchedReceiptKeys.Add(rcode);
                        if (!string.IsNullOrEmpty(rid)) matchedReceiptKeys.Add(rid);

                        var lines = ExtractInboundReceiptLines(rec);
                        for (int j = 0; j < lines.Count; j++)
                        {
                            string sku = SafeString(lines[j], "sku").Trim();
                            string name = SafeString(lines[j], "name").Trim();
                            int qty = SafeInt(lines[j], "quantity", 0);
                            if (string.IsNullOrEmpty(sku)) continue;
                            if (!skuQty.ContainsKey(sku))
                            {
                                orderedSkus.Add(sku);
                                skuQty[sku] = 0;
                                skuNames[sku] = name;
                                skuReceipts[sku] = new List<string>();
                            }
                            else if (string.IsNullOrEmpty(skuNames[sku]) && !string.IsNullOrEmpty(name))
                            {
                                skuNames[sku] = name;
                            }
                            skuQty[sku] += qty;
                            if (!string.IsNullOrEmpty(rcode) && !skuReceipts[sku].Contains(rcode))
                            {
                                skuReceipts[sku].Add(rcode);
                            }
                        }
                    }

                    for (int i = 0; i < orderedSkus.Count; i++)
                    {
                        string sku = orderedSkus[i];
                        string name = skuNames[sku];
                        int qty = skuQty[sku];
                        string recListText = string.Join(", ", skuReceipts[sku].ToArray());
                        string label = sku + (name.Length > 0 ? (" · " + name) : "") + " (" + qty + " thẻ · " + recListText + ")";
                        int idx = chkReceiptItems.Items.Add(new ComboBoxItem(sku, label));
                        if (selectedReceiptSkus.Contains(sku)) chkReceiptItems.SetItemChecked(idx, true);
                    }

                    bool hasMissingReceipt = false;
                    foreach (string selRc in selectedReceiptCodes)
                    {
                        if (!matchedReceiptKeys.Contains(selRc))
                        {
                            hasMissingReceipt = true;
                            break;
                        }
                    }
                    if (hasMissingReceipt)
                    {
                        foreach (string oldSku in selectedReceiptSkus)
                        {
                            if (!skuQty.ContainsKey(oldSku))
                            {
                                int idx = chkReceiptItems.Items.Add(new ComboBoxItem(oldSku, oldSku + " (Phiếu nhập đã xóa khỏi lịch sử)"));
                                chkReceiptItems.SetItemChecked(idx, true);
                            }
                        }
                    }

                    bool empty = chkReceiptItems.Items.Count == 0;
                    lblReceiptItemsEmpty.Text = "Các phiếu nhập đã chọn chưa có dòng sản phẩm nào.";
                    lblReceiptItemsEmpty.Visible = empty;
                    chkReceiptItems.Visible = !empty;
                    stack.PerformLayout();
                }
                finally
                {
                    updatingReceiptItems = false;
                }
            };

            bool updatingTargets = false;
            Action refreshTargetChecklist = () =>
            {
                string sc = cmbScope.SelectedItem != null ? cmbScope.SelectedItem.Value : "ALL";
                updatingTargets = true;
                try
                {
                    chkTargets.Items.Clear();
                    if (sc == "ITEMS")
                    {
                        pnlTargets.Visible = true;
                        lblTargetsTitle.Text = "Chọn sản phẩm áp dụng coupon (*)";
                        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < _catalogItems.Count; i++)
                        {
                            string sku = SafeString(_catalogItems[i], "sku");
                            string name = SafeString(_catalogItems[i], "name");
                            if (string.IsNullOrEmpty(sku) || !seen.Add(sku)) continue;
                            int idx = chkTargets.Items.Add(new ComboBoxItem(sku, sku + " · " + name));
                            if (selectedItemSkus.Contains(sku)) chkTargets.SetItemChecked(idx, true);
                        }
                        foreach (string oldSku in selectedItemSkus)
                        {
                            if (!seen.Contains(oldSku))
                            {
                                int idx = chkTargets.Items.Add(new ComboBoxItem(oldSku, oldSku + " (Không còn trong danh mục)"));
                                chkTargets.SetItemChecked(idx, true);
                            }
                        }
                        bool empty = chkTargets.Items.Count == 0;
                        lblTargetsEmpty.Text = "Chưa có sản phẩm nào trong danh mục.";
                        lblTargetsEmpty.Visible = empty;
                        chkTargets.Visible = !empty;
                    }
                    else if (sc == "RECEIPTS")
                    {
                        pnlTargets.Visible = true;
                        lblTargetsTitle.Text = "Chọn phiếu nhập hàng áp dụng coupon (*)";
                        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < _inboundReceipts.Count; i++)
                        {
                            string rcode = SafeString(_inboundReceipts[i], "code");
                            string sup = SafeString(_inboundReceipts[i], "supplier_name");
                            int total = SafeInt(_inboundReceipts[i], "total_items", 0);
                            if (string.IsNullOrEmpty(rcode) || !seen.Add(rcode)) continue;
                            string label = rcode + (sup.Length > 0 ? (" · " + sup) : "") + " (" + total + " thẻ)";
                            int idx = chkTargets.Items.Add(new ComboBoxItem(rcode, label));
                            if (selectedReceiptCodes.Contains(rcode)) chkTargets.SetItemChecked(idx, true);
                        }
                        foreach (string oldRec in selectedReceiptCodes)
                        {
                            if (!seen.Contains(oldRec))
                            {
                                int idx = chkTargets.Items.Add(new ComboBoxItem(oldRec, oldRec + " (Phiếu nhập đã lưu)"));
                                chkTargets.SetItemChecked(idx, true);
                            }
                        }
                        bool empty = chkTargets.Items.Count == 0;
                        lblTargetsEmpty.Text = "Chưa có phiếu nhập hàng nào. Hãy lập phiếu nhập ở mục Nhập kho.";
                        lblTargetsEmpty.Visible = empty;
                        chkTargets.Visible = !empty;
                    }
                    else
                    {
                        pnlTargets.Visible = false;
                    }
                    stack.PerformLayout();
                }
                finally
                {
                    updatingTargets = false;
                }
                refreshReceiptItemChecklist();
            };

            bool updatingCustomerTargets = false;
            Action refreshCustomerChecklist = () =>
            {
                string csc = cmbCustomerScope.SelectedItem != null ? cmbCustomerScope.SelectedItem.Value : "ALL";
                updatingCustomerTargets = true;
                try
                {
                    chkCustomerTargets.Items.Clear();
                    if (csc == "CUSTOMERS")
                    {
                        pnlCustomerTargets.Visible = true;
                        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        var matchedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < _customerItems.Count; i++)
                        {
                            var c = _customerItems[i];
                            string cid = SafeString(c, "id");
                            string ccode = SafeString(c, "code");
                            string cname = SafeString(c, "name");
                            string cphone = SafeString(c, "phone");
                            string key = !string.IsNullOrEmpty(cid) ? cid : ccode;
                            if (string.IsNullOrEmpty(key) || !seen.Add(key)) continue;
                            string label = (ccode.Length > 0 ? (ccode + " · ") : "") + cname + (cphone.Length > 0 ? (" (" + cphone + ")") : "");
                            int idx = chkCustomerTargets.Items.Add(new ComboBoxItem(key, label));
                            bool isSelected = selectedCustomerIds.Contains(cid) || (!string.IsNullOrEmpty(ccode) && selectedCustomerIds.Contains(ccode));
                            if (isSelected)
                            {
                                chkCustomerTargets.SetItemChecked(idx, true);
                                if (!string.IsNullOrEmpty(cid)) matchedKeys.Add(cid);
                                if (!string.IsNullOrEmpty(ccode)) matchedKeys.Add(ccode);
                            }
                        }
                        foreach (string oldCid in selectedCustomerIds)
                        {
                            if (!matchedKeys.Contains(oldCid))
                            {
                                int idx = chkCustomerTargets.Items.Add(new ComboBoxItem(oldCid, oldCid + " (Không còn trong danh mục)"));
                                chkCustomerTargets.SetItemChecked(idx, true);
                            }
                        }
                        bool empty = chkCustomerTargets.Items.Count == 0;
                        lblCustomerTargetsEmpty.Text = "Chưa có khách hàng nào. Hãy thêm khách hàng ở mục Khách hàng.";
                        lblCustomerTargetsEmpty.Visible = empty;
                        chkCustomerTargets.Visible = !empty;
                    }
                    else
                    {
                        pnlCustomerTargets.Visible = false;
                    }
                    stack.PerformLayout();
                }
                finally
                {
                    updatingCustomerTargets = false;
                }
            };

            Action refreshTypeState = () =>
            {
                bool isPercent = cmbType.SelectedItem == null || cmbType.SelectedItem.Value == "PERCENT";
                var lblField = fldValue.Controls[0] as Label;
                if (lblField != null) lblField.Text = isPercent ? "Giá trị giảm (%) *" : "Số tiền giảm (VNĐ) *";
                txtValue.Placeholder = isPercent ? "10" : "50000";
                txtMaxDiscount.Enabled = isPercent;
            };

            cmbType.SelectedIndexChanged += (s, e) => refreshTypeState();
            cmbScope.SelectedIndexChanged += (s, e) =>
            {
                refreshTargetChecklist();
                if (pnlTargets.Visible) scroll.ScrollControlIntoView(pnlTargets);
            };
            cmbReceiptItemMode.SelectedIndexChanged += (s, e) =>
            {
                refreshReceiptItemChecklist();
                if (pnlReceiptItemTargets.Visible) scroll.ScrollControlIntoView(pnlReceiptItemTargets);
            };
            cmbCustomerScope.SelectedIndexChanged += (s, e) =>
            {
                refreshCustomerChecklist();
                if (pnlCustomerTargets.Visible) scroll.ScrollControlIntoView(pnlCustomerTargets);
            };
            chkTargets.ItemCheck += (s, e) =>
            {
                if (updatingTargets) return;
                var cbItem = chkTargets.Items[e.Index] as ComboBoxItem;
                if (cbItem == null) return;
                string sc = cmbScope.SelectedItem != null ? cmbScope.SelectedItem.Value : "ALL";
                bool check = e.NewValue == CheckState.Checked;
                if (sc == "ITEMS")
                {
                    if (check) selectedItemSkus.Add(cbItem.Value);
                    else selectedItemSkus.Remove(cbItem.Value);
                }
                else if (sc == "RECEIPTS")
                {
                    if (check) selectedReceiptCodes.Add(cbItem.Value);
                    else selectedReceiptCodes.Remove(cbItem.Value);
                    refreshReceiptItemChecklist();
                }
            };
            chkReceiptItems.ItemCheck += (s, e) =>
            {
                if (updatingReceiptItems) return;
                var cbItem = chkReceiptItems.Items[e.Index] as ComboBoxItem;
                if (cbItem == null) return;
                bool check = e.NewValue == CheckState.Checked;
                if (check) selectedReceiptSkus.Add(cbItem.Value);
                else selectedReceiptSkus.Remove(cbItem.Value);
            };
            chkCustomerTargets.ItemCheck += (s, e) =>
            {
                if (updatingCustomerTargets) return;
                var cbItem = chkCustomerTargets.Items[e.Index] as ComboBoxItem;
                if (cbItem == null) return;
                bool check = e.NewValue == CheckState.Checked;
                if (check) selectedCustomerIds.Add(cbItem.Value);
                else selectedCustomerIds.Remove(cbItem.Value);
            };

            refreshTypeState();
            refreshTargetChecklist();
            refreshCustomerChecklist();

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton(isEdit ? "Lưu thay đổi" : "Tạo coupon", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnSave, btnCancel);

            btnSave.Click += (s, e) =>
            {
                string codeText = txtCode.Text.Trim().ToUpperInvariant();
                if (codeText.Length == 0)
                {
                    error.Text = "Vui lòng nhập mã coupon.";
                    return;
                }
                string dtype = cmbType.SelectedItem != null ? cmbType.SelectedItem.Value : "PERCENT";
                decimal discVal;
                if (dtype == "PERCENT")
                {
                    string rawVal = txtValue.Text.Trim().Replace(',', '.');
                    if (!decimal.TryParse(rawVal, NumberStyles.Any, CultureInfo.InvariantCulture, out discVal) || discVal <= 0m || discVal > 100m)
                    {
                        error.Text = "Giá trị giảm theo % phải lớn hơn 0 và không vượt quá 100.";
                        return;
                    }
                }
                else
                {
                    discVal = ParseMoney(txtValue.Text);
                    if (discVal <= 0m)
                    {
                        error.Text = "Số tiền giảm phải lớn hơn 0.";
                        return;
                    }
                }

                decimal minOrder = ParseMoney(txtMinOrder.Text);
                decimal maxDisc = dtype == "PERCENT" ? ParseMoney(txtMaxDiscount.Text) : 0m;
                int usageLimit = 0;
                string rawLimit = txtUsageLimit.Text.Trim();
                if (rawLimit.Length > 0 && (!int.TryParse(rawLimit, NumberStyles.None, CultureInfo.InvariantCulture, out usageLimit) || usageLimit < 0))
                {
                    error.Text = "Giới hạn lượt dùng phải là số nguyên không âm.";
                    return;
                }
                string expiresAt = chkHasExpiry.Checked ? dtpExpiry.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
                string scope = cmbScope.SelectedItem != null ? cmbScope.SelectedItem.Value : "ALL";
                string customerScope = cmbCustomerScope.SelectedItem != null ? cmbCustomerScope.SelectedItem.Value : "ALL";

                if (scope == "ITEMS" && selectedItemSkus.Count == 0)
                {
                    error.Text = "Vui lòng chọn ít nhất một sản phẩm áp dụng coupon.";
                    return;
                }
                if (scope == "RECEIPTS" && selectedReceiptCodes.Count == 0)
                {
                    error.Text = "Vui lòng chọn ít nhất một phiếu nhập hàng áp dụng coupon.";
                    return;
                }
                string receiptItemScope = "ALL";
                var savedReceiptSkus = new List<string>();
                if (scope == "RECEIPTS")
                {
                    receiptItemScope = cmbReceiptItemMode.SelectedItem != null ? cmbReceiptItemMode.SelectedItem.Value : "ALL";
                    if (receiptItemScope == "SELECTED")
                    {
                        for (int ri = 0; ri < chkReceiptItems.CheckedItems.Count; ri++)
                        {
                            var cb = chkReceiptItems.CheckedItems[ri] as ComboBoxItem;
                            if (cb != null && !string.IsNullOrEmpty(cb.Value) && !savedReceiptSkus.Contains(cb.Value))
                            {
                                savedReceiptSkus.Add(cb.Value);
                            }
                        }
                        if (savedReceiptSkus.Count == 0)
                        {
                            error.Text = "Vui lòng chọn ít nhất một sản phẩm trong phiếu nhập áp dụng coupon.";
                            return;
                        }
                    }
                }
                if (customerScope == "CUSTOMERS" && selectedCustomerIds.Count == 0)
                {
                    error.Text = "Vui lòng chọn ít nhất một khách hàng áp dụng coupon.";
                    return;
                }

                var payload = new Dictionary<string, object>
                {
                    { "code", codeText },
                    { "discount_type", dtype },
                    { "discount_value", discVal },
                    { "min_order_amount", minOrder },
                    { "max_discount_amount", maxDisc },
                    { "expires_at", expiresAt },
                    { "usage_limit", usageLimit },
                    { "is_active", chkActive.Checked ? 1 : 0 },
                    { "apply_scope", scope },
                    { "receipt_item_scope", scope == "RECEIPTS" ? receiptItemScope : "" },
                    { "target_skus", scope == "ITEMS" ? new List<string>(selectedItemSkus) : (scope == "RECEIPTS" ? savedReceiptSkus : new List<string>()) },
                    { "target_receipts", scope == "RECEIPTS" ? new List<string>(selectedReceiptCodes) : new List<string>() },
                    { "customer_scope", customerScope },
                    { "target_customers", customerScope == "CUSTOMERS" ? new List<string>(selectedCustomerIds) : new List<string>() }
                };

                string err;
                string savedId;
                bool ok = isEdit
                    ? ApiClient.Instance.UpdateCoupon(id, payload, out err)
                    : ApiClient.Instance.CreateCoupon(payload, out savedId, out err);

                if (ok)
                {
                    form.Close();
                    Notify((isEdit ? "Đã cập nhật coupon " : "Đã tạo coupon ") + codeText);
                    LoadCouponsData();
                }
                else
                {
                    error.Text = string.IsNullOrEmpty(err) ? "Không thể lưu coupon. Kiểm tra kết nối máy chủ." : err;
                }
            };

            form.Controls.Add(scroll);
            form.Controls.Add(footer);
            form.AcceptButton = null;
            form.ShowDialog(this);
        }

        private Panel BuildOutboundSubTabs(bool isHistory)
        {
            var bar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 54,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 0, 0, 10)
            };
            var btnCreate = new SoftButton("Xuất điều chuyển", isHistory ? ButtonKind.Secondary : ButtonKind.Primary, "outbound")
            {
                Dock = DockStyle.Left
            };
            btnCreate.Width = Math.Max(194, btnCreate.MeasureWidth());
            btnCreate.Click += (s, e) => SwitchTab("outbound");
            var btnDetail = new SoftButton("Chi tiết phiếu xuất", isHistory ? ButtonKind.Primary : ButtonKind.Secondary, "receipt")
            {
                Dock = DockStyle.Left
            };
            btnDetail.Width = Math.Max(206, btnDetail.MeasureWidth());
            btnDetail.Click += (s, e) => SwitchTab("outbound_history");
            bar.Controls.Add(btnDetail);
            bar.Controls.Add(Spacer(10, 10, DockStyle.Left));
            bar.Controls.Add(btnCreate);
            return bar;
        }

        private void InitOutboundView()
        {
            panelOutbound = NewPage();
            var header = new PageHeader("Xuất điều chuyển", "Chọn hoặc tạo phiếu xuất điều chuyển, quét thẻ RFID của hàng đã soạn rồi xác nhận.");
            var btnOutboundHistory = new SoftButton("Chi tiết phiếu xuất", ButtonKind.Secondary, "receipt");
            btnOutboundHistory.Click += (s, e) => SwitchTab("outbound_history");
            var btnDeleteGdn = new SoftButton("Xóa phiếu", ButtonKind.DangerGhost, "trash");
            btnDeleteGdn.Click += (s, e) => HandleDeleteSelectedGdn();
            var btnCreateGdn = new SoftButton("Tạo phiếu điều chuyển", ButtonKind.Primary, "plus");
            btnCreateGdn.Click += (s, e) => ShowCreateGdnDialog();
            header.AddAction(btnOutboundHistory);
            header.AddAction(btnDeleteGdn);
            header.AddAction(btnCreateGdn);

            var body = Columns(new ColumnStyle(SizeType.Percent, 50f), new ColumnStyle(SizeType.Percent, 50f));

            gridOutbound = Ui.CreateGrid("Chưa có phiếu xuất điều chuyển", "Tạo phiếu mới ở nút trên hoặc từ máy chủ để bắt đầu soạn hàng.");
            gridOutbound.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    HandleDeleteSelectedGdn();
                }
            };
            var gdnMenu = new ContextMenuStrip();
            var miDelGdn = gdnMenu.Items.Add("Xóa phiếu xuất điều chuyển này");
            miDelGdn.Click += (s, e) => HandleDeleteSelectedGdn();
            gridOutbound.ContextMenuStrip = gdnMenu;

            AddColumn(gridOutbound, "id", "ID", 10, false, false);
            AddColumn(gridOutbound, "code", "Mã phiếu xuất", 134, false, false);
            AddColumn(gridOutbound, "mode", "Hình thức", 148, false, false);
            AddColumn(gridOutbound, "customer", "Đơn vị nhận / Nơi điều chuyển", 0, true, false);
            AddColumn(gridOutbound, "reason", "Lý do điều chuyển", 140, false, false);
            AddColumn(gridOutbound, "status", "Trạng thái", 124, false, false);
            gridOutbound.Columns["id"].Visible = false;
            gridOutbound.Columns["customer"].MinimumWidth = 120;
            gridOutbound.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Value == null) return;
                string colName = gridOutbound.Columns[e.ColumnIndex].Name;
                if (colName == "status")
                {
                    e.CellStyle.ForeColor = e.Value.ToString() == "Đã xuất kho" ? Theme.Success : Theme.Warn;
                }
                else if (colName == "mode")
                {
                    bool isVer = e.Value.ToString() == "Theo danh sách";
                    e.CellStyle.ForeColor = isVer ? Theme.Accent : Theme.Muted;
                    e.CellStyle.Font = Theme.BodyStrong;
                }
            };
            gridOutbound.SelectionChanged += (s, e) =>
            {
                if (_outboundPopulating) return;
                if (gridOutbound.SelectedRows.Count > 0)
                {
                    var cellId = gridOutbound.SelectedRows[0].Cells["id"].Value;
                    _selectedGdnId = cellId != null ? cellId.ToString() : null;
                    SelectGdnById(_selectedGdnId);
                }
            };
            body.Controls.Add(GridCard(gridOutbound), 0, 0);

            var rightCard = new Card { Padding = new Padding(24) };
            lblOutboundStatus = new Label { Text = "Chọn một phiếu điều chuyển để kiểm hàng", Dock = DockStyle.Top, AutoSize = false, Height = 32, Font = Theme.Heading, ForeColor = Theme.Ink, UseMnemonic = false };
            lblOutboundTarget = new Label { Text = "Chưa chọn phiếu điều chuyển", Dock = DockStyle.Top, AutoSize = false, Height = 42, Font = Theme.BodyStrong, ForeColor = Theme.Accent, TextAlign = ContentAlignment.TopLeft, UseMnemonic = false };
            lblOutboundProgress = new Label { Text = "Quét thẻ RFID của hàng đã soạn để kiểm tra hoặc đối chiếu.", Dock = DockStyle.Top, AutoSize = false, Height = 44, Font = Theme.Body, ForeColor = Theme.Muted, TextAlign = ContentAlignment.TopLeft, UseMnemonic = false };

            gridOutboundScan = Ui.CreateGrid("Chưa có sản phẩm nào", "Quét thẻ RFID để hiển thị danh sách sản phẩm và số lượng đã quét.");
            ConfigureOutboundScanColumns("COUNT");

            gridOutboundScan.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= gridOutboundScan.Rows.Count || e.ColumnIndex < 0) return;
                var qtyCol = gridOutboundScan.Columns["scanned_qty"];
                if (qtyCol != null && e.ColumnIndex == qtyCol.Index)
                {
                    e.CellStyle.Font = Theme.BodyStrong;
                }
                var rawCol = gridOutboundScan.Columns["raw_result"];
                var matchCol = gridOutboundScan.Columns["match"];
                if (rawCol == null || matchCol == null) return;
                var res = gridOutboundScan.Rows[e.RowIndex].Cells[rawCol.Index].Value;
                string matchType = res != null ? res.ToString() : "";
                bool isMatchCol = (e.ColumnIndex == matchCol.Index);
                if (matchType == "WRONG")
                {
                    if (isMatchCol)
                    {
                        e.CellStyle.ForeColor = Theme.Danger;
                        e.CellStyle.Font = Theme.BodyStrong;
                    }
                    e.CellStyle.BackColor = Theme.DangerSoft;
                }
                else if (matchType == "MATCH")
                {
                    if (isMatchCol)
                    {
                        e.CellStyle.ForeColor = Theme.Success;
                        e.CellStyle.Font = Theme.BodyStrong;
                    }
                }
                else if (matchType == "EXCESS" || matchType == "UNKNOWN" || matchType == "SHORT")
                {
                    if (isMatchCol)
                    {
                        e.CellStyle.ForeColor = Theme.Warn;
                        e.CellStyle.Font = Theme.BodyStrong;
                    }
                }
                else if (matchType == "PENDING")
                {
                    if (isMatchCol)
                    {
                        e.CellStyle.ForeColor = Theme.Muted;
                    }
                }
            };
            gridOutboundScan.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) ShowOutboundGroupDetailDialog();
            };

            var scanMenu = new ContextMenuStrip();
            var miEditQty = scanMenu.Items.Add("Chỉnh số lượng xuất (thẻ thùng)...");
            miEditQty.Click += (s, e) => EditSelectedOutboundGroupQty();
            var miDelLastScan = scanMenu.Items.Add("Xóa 1 thẻ vừa quét của dòng này");
            miDelLastScan.Click += (s, e) => RemoveLastOutboundEpcOfSelectedGroup();
            var miDelScan = scanMenu.Items.Add("Xóa toàn bộ thẻ của dòng sản phẩm này");
            miDelScan.Click += (s, e) => RemoveSelectedOutboundGroupRow();
            var miViewEpcs = scanMenu.Items.Add("Xem / xóa từng thẻ đã quét...");
            miViewEpcs.Click += (s, e) => ShowOutboundGroupDetailDialog();
            scanMenu.Opening += (s, e) =>
            {
                bool canEdit = _currentGdn != null && !SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase);
                bool hasRow = canEdit && gridOutboundScan.SelectedRows.Count > 0;
                int countInRow = GetSelectedOutboundGroupScannedCount();
                if (!hasRow || countInRow <= 0)
                {
                    e.Cancel = true;
                    return;
                }
                miDelLastScan.Enabled = countInRow > 0;
                miDelScan.Enabled = countInRow > 0;
                miViewEpcs.Enabled = countInRow > 0;
            };
            gridOutboundScan.ContextMenuStrip = scanMenu;

            gridOutboundScan.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    RemoveSelectedOutboundGroupRow();
                }
            };

            panelOutboundBottomRow = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Theme.Surface, Padding = new Padding(0, 14, 0, 0) };
            var btnClearScan = new SoftButton("Làm mới lượt quét", ButtonKind.Ghost, "refresh") { Dock = DockStyle.Left };
            btnClearScan.Width = Math.Max(195, btnClearScan.MeasureWidth());
            btnClearScan.Click += (s, e) => ClearOutboundScans();
            var btnConfirm = new SoftButton("Xác nhận xuất điều chuyển", ButtonKind.Primary, "check") { Dock = DockStyle.Fill };
            btnConfirm.Click += (s, e) => HandleConfirmDispatch();
            panelOutboundBottomRow.Controls.Add(btnConfirm);
            panelOutboundBottomRow.Controls.Add(Spacer(10, 10, DockStyle.Left));
            panelOutboundBottomRow.Controls.Add(btnClearScan);

            rightCard.Controls.Add(GridCard(gridOutboundScan));
            rightCard.Controls.Add(panelOutboundBottomRow);
            rightCard.Controls.Add(Spacer(10, 10, DockStyle.Top));
            rightCard.Controls.Add(lblOutboundProgress);
            rightCard.Controls.Add(lblOutboundTarget);
            rightCard.Controls.Add(lblOutboundStatus);
            body.Controls.Add(rightCard, 2, 0);

            panelOutbound.Controls.Add(body);
            panelOutbound.Controls.Add(BuildOutboundSubTabs(false));
            panelOutbound.Controls.Add(header);
        }

        private void InitOutboundHistoryView()
        {
            panelOutboundHistory = NewPage();
            var header = new PageHeader("Chi tiết phiếu xuất điều chuyển", "Tra cứu chi tiết phiếu xuất, danh sách sản phẩm, thẻ RFID đã xuất và xuất báo cáo Excel (.xlsx).");
            var btnDelete = new SoftButton("Xóa phiếu", ButtonKind.DangerGhost, "trash");
            btnDelete.Click += (s, e) => DeleteSelectedOutboundHistory();
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "refresh");
            btnRefresh.Click += (s, e) => LoadOutboundHistoryData();
            var btnScan = new SoftButton("Quét xuất kho", ButtonKind.Secondary, "outbound");
            btnScan.Click += (s, e) => SwitchTab("outbound");
            var btnExport = new SoftButton("Xuất Excel", ButtonKind.Primary, "excel");
            btnExport.Click += (s, e) => HandleExportSelectedOutboundExcel();
            header.AddAction(btnDelete);
            header.AddAction(btnRefresh);
            header.AddAction(btnScan);
            header.AddAction(btnExport);

            statOutboundHistory = new StatStrip();
            statOutboundHistory.SetItems(
                new StatItem("Tổng phiếu", "0", Theme.Ink),
                new StatItem("Đã xuất kho", "0", Theme.Success),
                new StatItem("Tổng SL đã xuất", "0", Theme.Accent));

            var body = Columns(new ColumnStyle(SizeType.Percent, 50f), new ColumnStyle(SizeType.Percent, 50f));

            var searchBox = new SoftInput("search") { Dock = DockStyle.Top, Placeholder = "Tìm mã phiếu, đơn vị nhận, lý do, SKU..." };
            txtOutboundHistorySearch = searchBox.Box;
            txtOutboundHistorySearch.TextChanged += Ui.Debounced(FilterOutboundHistoryData);

            gridOutboundHistory = Ui.CreateGrid("Chưa có phiếu xuất nào", "Tạo hoặc xác nhận phiếu xuất ở màn hình Xuất điều chuyển để chi tiết hiển thị tại đây.");
            AddColumn(gridOutboundHistory, "id", "ID", 10, false, false);
            AddColumn(gridOutboundHistory, "code", "Mã phiếu xuất", 192, false, false);
            AddColumn(gridOutboundHistory, "created_at", "Thời gian", 168, false, false);
            AddColumn(gridOutboundHistory, "customer", "Đơn vị nhận", 0, true, false);
            AddColumn(gridOutboundHistory, "qty", "SL", 74, false, true);
            AddColumn(gridOutboundHistory, "status", "Trạng thái", 148, false, false);
            gridOutboundHistory.Columns["id"].Visible = false;
            gridOutboundHistory.Columns["customer"].MinimumWidth = 100;
            gridOutboundHistory.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Value == null) return;
                string colName = gridOutboundHistory.Columns[e.ColumnIndex].Name;
                if (colName == "status")
                {
                    e.CellStyle.ForeColor = e.Value.ToString() == "Đã xuất kho" ? Theme.Success : Theme.Warn;
                    e.CellStyle.Font = Theme.BodyStrong;
                }
            };
            gridOutboundHistory.SelectionChanged += (s, e) =>
            {
                if (_outboundHistoryPopulating || gridOutboundHistory.SelectedRows.Count == 0) return;
                var cell0 = gridOutboundHistory.SelectedRows[0].Cells[0].Value;
                SelectOutboundHistoryById(cell0 != null ? cell0.ToString() : null);
            };
            gridOutboundHistory.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) HandleExportSelectedOutboundExcel();
            };
            gridOutboundHistory.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    DeleteSelectedOutboundHistory();
                }
            };
            var historyMenu = new ContextMenuStrip();
            var miExport = historyMenu.Items.Add("Xuất Excel phiếu này (.xlsx)...");
            miExport.Click += (s, e) => HandleExportSelectedOutboundExcel();
            var miDel = historyMenu.Items.Add("Xóa phiếu xuất");
            miDel.Click += (s, e) => DeleteSelectedOutboundHistory();
            gridOutboundHistory.ContextMenuStrip = historyMenu;

            var leftHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Ground, Padding = Padding.Empty };
            leftHost.Controls.Add(GridCard(gridOutboundHistory));
            leftHost.Controls.Add(Spacer(10, 12, DockStyle.Top));
            leftHost.Controls.Add(searchBox);
            body.Controls.Add(leftHost, 0, 0);

            var rightCard = new Card { Padding = new Padding(22) };
            lblOutboundHistoryTitle = new Label { Text = "Chọn một phiếu xuất để xem chi tiết", Dock = DockStyle.Top, AutoSize = false, Height = 32, Font = Theme.Heading, ForeColor = Theme.Ink, UseMnemonic = false };
            lblOutboundHistoryMeta = new Label { Text = "", Dock = DockStyle.Top, AutoSize = false, Height = 44, Font = Theme.Body, ForeColor = Theme.Muted, TextAlign = ContentAlignment.TopLeft, UseMnemonic = false };

            gridOutboundHistoryItems = Ui.CreateGrid("Chưa có dòng sản phẩm", "Các sản phẩm thuộc phiếu xuất đã chọn sẽ hiển thị tại đây.");
            AddColumn(gridOutboundHistoryItems, "stt", "STT", 62, false, false);
            AddColumn(gridOutboundHistoryItems, "sku", "Mã SKU", 146, false, false);
            AddColumn(gridOutboundHistoryItems, "name", "Sản phẩm", 0, true, false);
            AddColumn(gridOutboundHistoryItems, "unit", "ĐVT", 76, false, false);
            AddColumn(gridOutboundHistoryItems, "req_qty", "SL cần", 84, false, true);
            AddColumn(gridOutboundHistoryItems, "picked_qty", "Đã xuất", 94, false, true);
            gridOutboundHistoryItems.Columns["name"].MinimumWidth = 115;
            gridOutboundHistoryItems.SelectionChanged += (s, e) =>
            {
                if (gridOutboundHistoryItems.SelectedRows.Count == 0) return;
                ShowOutboundHistoryLineEpcs(gridOutboundHistoryItems.SelectedRows[0].Tag as Dictionary<string, object>);
            };

            var itemsPanel = new Panel { Dock = DockStyle.Top, Height = 236, BackColor = Theme.Surface };
            itemsPanel.Controls.Add(GridCard(gridOutboundHistoryItems));

            listOutboundHistoryEpcs = new EpcView("Chưa có mã thẻ RFID lưu kèm", "Chọn dòng sản phẩm để xem thẻ đã xuất. Các phiếu chờ xuất hoặc phiếu cũ trước khi cập nhật chưa lưu danh sách EPC.") { Dock = DockStyle.Fill };

            rightCard.Controls.Add(listOutboundHistoryEpcs);
            rightCard.Controls.Add(Spacer(10, 12, DockStyle.Top));
            rightCard.Controls.Add(itemsPanel);
            rightCard.Controls.Add(Spacer(10, 10, DockStyle.Top));
            rightCard.Controls.Add(lblOutboundHistoryMeta);
            rightCard.Controls.Add(lblOutboundHistoryTitle);
            body.Controls.Add(rightCard, 2, 0);

            panelOutboundHistory.Controls.Add(body);
            panelOutboundHistory.Controls.Add(statOutboundHistory);
            panelOutboundHistory.Controls.Add(BuildOutboundSubTabs(true));
            panelOutboundHistory.Controls.Add(header);
        }

        private void ShowOutboundHistoryLineEpcs(Dictionary<string, object> line)
        {
            listOutboundHistoryEpcs.Clear();
            var epcs = ExtractOutboundLineEpcs(line);
            if (epcs.Count > 0)
            {
                listOutboundHistoryEpcs.SetItems(epcs);
            }
        }

        private void ConfigureOutboundScanColumns(string mode)
        {
            bool isVerify = string.Equals(mode, "VERIFY", StringComparison.OrdinalIgnoreCase);
            gridOutboundScan.Tag = isVerify ? "VERIFY" : "COUNT";
            gridOutboundScan.Rows.Clear();
            gridOutboundScan.Columns.Clear();
            AddColumn(gridOutboundScan, "stt", "STT", 62, false, false);
            AddColumn(gridOutboundScan, "sku", "Mã SKU", 152, false, false);
            AddColumn(gridOutboundScan, "name", "Sản phẩm", 0, true, false);
            gridOutboundScan.Columns["name"].MinimumWidth = 135;
            AddColumn(gridOutboundScan, "scanned_qty", "Số lượng", 114, false, true);
            AddColumn(gridOutboundScan, "match", "Trạng thái", 164, false, false);
            AddColumn(gridOutboundScan, "raw_result", "Raw", 10, false, false);
            AddColumn(gridOutboundScan, "group_key", "GroupKey", 10, false, false);
            gridOutboundScan.Columns["raw_result"].Visible = false;
            gridOutboundScan.Columns["group_key"].Visible = false;
        }

        private void ShowOutboundGroupDetailDialog()
        {
            if (_currentGdn == null || SafeString(_currentGdn, "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase)) return;
            string rowLabel;
            string groupKey = GetSelectedOutboundGroupKey(out rowLabel);
            if (string.IsNullOrEmpty(groupKey)) return;

            var epcs = new List<string>();
            for (int i = _outboundScannedItems.Count - 1; i >= 0; i--)
            {
                if (string.Equals(SafeString(_outboundScannedItems[i], "group_key"), groupKey, StringComparison.OrdinalIgnoreCase))
                {
                    epcs.Add(SafeString(_outboundScannedItems[i], "epc"));
                }
            }
            if (epcs.Count == 0) return;

            var form = Ui.CreateDialog("Chi tiết thẻ RFID · " + rowLabel, 640, 480);
            var header = new DialogHeader(rowLabel, "Đã quét " + epcs.Count + " thẻ RFID. Chọn thẻ và bấm Xóa thẻ nếu quét dư hoặc nhầm.")
            {
                Dock = DockStyle.Top,
                Height = 96,
                Padding = new Padding(24, 18, 24, 10)
            };

            var epcGrid = Ui.CreateGrid("Không có thẻ nào", "");
            AddColumn(epcGrid, "stt", "STT", 62, false, false);
            AddColumn(epcGrid, "epc", "Mã thẻ RFID (EPC)", 0, true, false);
            epcGrid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 1) e.CellStyle.Font = Theme.Mono;
            };

            var btnRemove = new SoftButton("Xóa thẻ đã chọn", ButtonKind.DangerGhost, "trash");
            var btnClose = new SoftButton("Đóng", ButtonKind.Primary, null);
            btnClose.Click += (s, e) => form.Close();
            Label msg;
            var footer = DialogFooter(out msg, btnClose, btnRemove);

            Action fillEpcGrid = () =>
            {
                epcGrid.Rows.Clear();
                for (int i = 0; i < epcs.Count; i++)
                {
                    epcGrid.Rows.Add(i + 1, epcs[i]);
                }
                msg.Text = "Hiện còn " + epcs.Count + " thẻ RFID đã quét cho dòng này.";
                msg.ForeColor = Theme.Muted;
            };
            fillEpcGrid();

            Action removeSelected = () =>
            {
                if (epcGrid.SelectedRows.Count == 0) return;
                int idx = epcGrid.SelectedRows[0].Index;
                if (idx < 0 || idx >= epcs.Count) return;
                string epc = epcs[idx];
                epcs.RemoveAt(idx);
                _scannedOutboundSet.Remove(epc);
                _outboundScannedItems.RemoveAll(en => SafeString(en, "epc").Equals(epc, StringComparison.OrdinalIgnoreCase));
                fillEpcGrid();
                RebuildOutboundGroupedView(groupKey);
                UpdateOutboundProgress();
                if (epcs.Count == 0) form.Close();
            };
            btnRemove.Click += (s, e) => removeSelected();
            epcGrid.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    removeSelected();
                }
            };

            var center = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 0, 24, 0), BackColor = Theme.Surface };
            center.Controls.Add(GridCard(epcGrid));
            form.Controls.Add(center);
            form.Controls.Add(header);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private void ShowCreateGdnDialog()
        {
            var waInit = Screen.FromControl(this).WorkingArea;
            ContextMenuStrip targetMenu = null;
            var form = Ui.CreateDialog("Tạo phiếu xuất điều chuyển mới", Math.Min(580, waInit.Width - 40), Math.Min(700, waInit.Height - 40));
            try
            {

            var deliveryModeSelect = new SoftSelect();
            deliveryModeSelect.Items.Add(new ComboBoxItem("COUNT", "Xuất tự do"));
            deliveryModeSelect.Items.Add(new ComboBoxItem("VERIFY", "Theo danh sách"));
            deliveryModeSelect.SelectedIndex = 0;

            var customerSelect = new SoftSelect { Placeholder = "Nơi nhận khác..." };
            var custNameById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _customerItems.Count; i++)
            {
                var c = _customerItems[i];
                string cid = SafeString(c, "id");
                string ccode = SafeString(c, "code");
                string cname = SafeString(c, "name");
                string cphone = SafeString(c, "phone");
                if (string.IsNullOrEmpty(cid) || string.IsNullOrEmpty(cname)) continue;
                custNameById[cid] = cname;
                string label = (ccode.Length > 0 ? (ccode + " · ") : "") + cname + (cphone.Length > 0 ? (" (" + cphone + ")") : "");
                customerSelect.Items.Add(new ComboBoxItem(cid, label));
            }
            customerSelect.Items.Add(new ComboBoxItem("", "Nơi nhận khác..."));
            customerSelect.SelectedIndex = 0;

            var customer = new SoftInput(null) { Placeholder = "Tên kho, chi nhánh, bộ phận hoặc đối tác nhận hàng" };
            string selectedCustomerId = "";
            bool hasInitialCustomer = customerSelect.SelectedItem != null && !string.IsNullOrEmpty(customerSelect.SelectedItem.Value);
            if (hasInitialCustomer)
            {
                selectedCustomerId = customerSelect.SelectedItem.Value;
                customer.Text = custNameById.ContainsKey(selectedCustomerId) ? custNameById[selectedCustomerId] : customerSelect.SelectedItem.Text;
            }
            var customerField = new Field("Đơn vị nhận / Nơi điều chuyển *", customer) { Visible = !hasInitialCustomer };

            var code = new SoftInput(null) { Placeholder = "Tự động tạo mã nếu để trống" };
            code.Text = "PX-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");

            var reasonPreset = new SoftSelect();
            string[] reasonPresets = new[]
            {
                "Xuất điều chuyển",
                "Xuất chuyển kho nội bộ",
                "Xuất cho chi nhánh / đại lý",
                "Xuất trả nhà cung cấp",
                "Xuất bảo hành / sửa chữa",
                "Xuất mẫu / trưng bày",
                "Xuất hủy / hỏng",
                "Lý do khác..."
            };
            for (int i = 0; i < reasonPresets.Length; i++)
            {
                reasonPreset.Items.Add(new ComboBoxItem(reasonPresets[i], reasonPresets[i]));
            }
            reasonPreset.SelectedIndex = 0;

            var reason = new SoftInput(null) { Placeholder = "Nhập lý do xuất điều chuyển..." };
            reason.Text = reasonPresets[0];
            var reasonField = new Field("Lý do điều chuyển *", reason) { Visible = false };

            var pnlVerifyItems = new Panel { Height = 296, BackColor = Theme.Surface, Visible = false };
            var lblVerifyTitle = new Label
            {
                Text = "Danh sách sản phẩm & số lượng cần đối chiếu *",
                Dock = DockStyle.Top,
                Height = 24,
                Font = Theme.Label,
                ForeColor = Color.FromArgb(40, 48, 64),
                BackColor = Theme.Surface
            };
            var lblVerifyHint = new Label
            {
                Text = "Gõ mã SKU hoặc tên để tìm nhanh sản phẩm, nhập SL và bấm + Thêm (nhấn đúp hoặc Delete để xóa dòng).",
                Dock = DockStyle.Top,
                Height = 22,
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                BackColor = Theme.Surface
            };

            var itemPicker = new SoftSearchSelect { Dock = DockStyle.Fill, Placeholder = "Tìm mã SKU hoặc tên sản phẩm..." };
            itemPicker.Items.Add(new ComboBoxItem("", "-- Chọn sản phẩm --"));
            var itemById = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            var sortedCatalog = new List<Dictionary<string, object>>(_catalogItems);
            sortedCatalog.Sort((a, b) => string.Compare(SafeString(a, "sku"), SafeString(b, "sku"), StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < sortedCatalog.Count; i++)
            {
                var it = sortedCatalog[i];
                string id = SafeString(it, "id");
                string sku = SafeString(it, "sku");
                string name = SafeString(it, "name");
                if (string.IsNullOrEmpty(id) || itemById.ContainsKey(id)) continue;
                itemById[id] = it;
                itemPicker.Items.Add(new ComboBoxItem(id, (string.IsNullOrEmpty(sku) ? "" : (sku + " · ")) + name));
            }
            itemPicker.SelectedIndex = 0;

            var txtTargetQty = new SoftInput(null) { Dock = DockStyle.Fill, Placeholder = "SL" };
            txtTargetQty.Text = "1";
            txtTargetQty.Box.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
            };
            var btnAddTarget = new SoftButton("+ Thêm", ButtonKind.Secondary, "plus") { Dock = DockStyle.Fill };

            var pickerRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 52,
                ColumnCount = 5,
                RowCount = 1,
                BackColor = Theme.Surface,
                Padding = new Padding(0, 4, 0, 4),
                Margin = Padding.Empty
            };
            pickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            pickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            pickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84f));
            pickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            pickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Math.Max(104, btnAddTarget.MeasureWidth())));
            pickerRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            pickerRow.Controls.Add(itemPicker, 0, 0);
            pickerRow.Controls.Add(txtTargetQty, 2, 0);
            pickerRow.Controls.Add(btnAddTarget, 4, 0);

            var gridTargetItems = Ui.CreateGrid("Chưa chọn sản phẩm nào", "Chọn sản phẩm và nhập số lượng ở trên rồi bấm + Thêm.");
            gridTargetItems.ColumnHeadersHeight = 40;
            gridTargetItems.RowTemplate.Height = 40;
            AddColumn(gridTargetItems, "stt", "STT", 48, false, false);
            AddColumn(gridTargetItems, "sku", "Mã SKU", 136, false, false);
            AddColumn(gridTargetItems, "name", "Sản phẩm", 0, true, false);
            AddColumn(gridTargetItems, "qty", "SL cần xuất", 104, false, true);
            AddColumn(gridTargetItems, "item_id", "ItemId", 10, false, false);
            gridTargetItems.Columns["item_id"].Visible = false;

            var gridTargetHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(1) };
            gridTargetHost.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Hairline, 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, gridTargetHost.Width - 1, gridTargetHost.Height - 1);
                }
            };
            gridTargetHost.Controls.Add(gridTargetItems);

            pnlVerifyItems.Controls.Add(gridTargetHost);
            pnlVerifyItems.Controls.Add(pickerRow);
            pnlVerifyItems.Controls.Add(lblVerifyHint);
            pnlVerifyItems.Controls.Add(lblVerifyTitle);

            var scroll = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            var stack = new VStack { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(28, 22, 28, 16), Gap = 12 };
            stack.Controls.Add(new DialogHeader("Tạo phiếu xuất điều chuyển", "Chọn hình thức xuất, đơn vị nhận và lý do điều chuyển."));
            stack.Controls.Add(new Field("Hình thức xuất *", deliveryModeSelect));
            stack.Controls.Add(new Field("Chọn đối tác / khách có sẵn", customerSelect));
            stack.Controls.Add(customerField);
            customerSelect.SelectedIndexChanged += (s, e) =>
            {
                var sel = customerSelect.SelectedItem;
                if (sel != null && !string.IsNullOrEmpty(sel.Value))
                {
                    selectedCustomerId = sel.Value;
                    customer.Text = custNameById.ContainsKey(sel.Value) ? custNameById[sel.Value] : sel.Text;
                    customerField.Visible = false;
                    stack.PerformLayout();
                }
                else
                {
                    selectedCustomerId = "";
                    customer.Text = "";
                    customerField.Visible = true;
                    stack.PerformLayout();
                    customer.Box.Focus();
                }
            };
            stack.Controls.Add(new Field("Mã phiếu xuất", code));
            stack.Controls.Add(new Field("Chọn nhanh lý do điều chuyển", reasonPreset));
            stack.Controls.Add(reasonField);
            reasonPreset.SelectedIndexChanged += (s, e) =>
            {
                if (reasonPreset.SelectedItem == null) return;
                bool isOther = reasonPreset.SelectedItem.Value == "Lý do khác...";
                reasonField.Visible = isOther;
                if (isOther)
                {
                    reason.Text = "";
                    stack.PerformLayout();
                    reason.Box.Focus();
                }
                else
                {
                    reason.Text = reasonPreset.SelectedItem.Value;
                    stack.PerformLayout();
                }
            };
            stack.Controls.Add(pnlVerifyItems);
            scroll.Controls.Add(stack);

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton("Lưu phiếu điều chuyển", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnSave, btnCancel);

            var verifyTargetLines = new List<Dictionary<string, object>>();
            Action rebuildTargetGrid = () =>
            {
                gridTargetItems.Rows.Clear();
                for (int i = 0; i < verifyTargetLines.Count; i++)
                {
                    var ln = verifyTargetLines[i];
                    gridTargetItems.Rows.Add(
                        i + 1,
                        SafeString(ln, "sku"),
                        SafeString(ln, "name"),
                        SafeInt(ln, "quantity", 1).ToString(CultureInfo.InvariantCulture),
                        SafeString(ln, "item_id"));
                }
            };

            Action addOrMergeTarget = () =>
            {
                var sel = itemPicker.SelectedItem;
                if (sel == null || string.IsNullOrEmpty(sel.Value) || !itemById.ContainsKey(sel.Value))
                {
                    error.Text = "Vui lòng chọn sản phẩm cần đối chiếu.";
                    itemPicker.Box.Focus();
                    return;
                }
                int qtyVal;
                if (!int.TryParse(txtTargetQty.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out qtyVal) || qtyVal <= 0)
                {
                    error.Text = "Số lượng cần xuất phải là số nguyên dương lớn hơn 0.";
                    txtTargetQty.Box.Focus();
                    return;
                }
                error.Text = "";
                string id = sel.Value;
                var cat = itemById[id];
                var existing = verifyTargetLines.Find(x => SafeString(x, "item_id") == id);
                if (existing != null)
                {
                    existing["quantity"] = SafeInt(existing, "quantity", 0) + qtyVal;
                }
                else
                {
                    verifyTargetLines.Add(new Dictionary<string, object>
                    {
                        { "item_id", id },
                        { "sku", SafeString(cat, "sku") },
                        { "name", SafeString(cat, "name") },
                        { "quantity", qtyVal }
                    });
                }
                rebuildTargetGrid();
                txtTargetQty.Text = "1";
                itemPicker.ClearToDefault(false);
            };

            Action removeSelectedTarget = () =>
            {
                if (gridTargetItems.SelectedRows.Count == 0) return;
                int idx = gridTargetItems.SelectedRows[0].Index;
                if (idx >= 0 && idx < verifyTargetLines.Count)
                {
                    verifyTargetLines.RemoveAt(idx);
                    rebuildTargetGrid();
                }
            };

            btnAddTarget.Click += (s, e) => addOrMergeTarget();
            txtTargetQty.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    addOrMergeTarget();
                }
            };
            gridTargetItems.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    removeSelectedTarget();
                }
            };
            gridTargetItems.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) removeSelectedTarget();
            };
            targetMenu = new ContextMenuStrip();
            var miDelTarget = targetMenu.Items.Add("Xóa dòng sản phẩm này");
            miDelTarget.Click += (s, e) => removeSelectedTarget();
            gridTargetItems.ContextMenuStrip = targetMenu;

            Action applyModeLayout = () =>
            {
                bool isVerify = deliveryModeSelect.SelectedItem != null && deliveryModeSelect.SelectedItem.Value == "VERIFY";
                pnlVerifyItems.Visible = isVerify;
                error.Text = "";
                stack.PerformLayout();
                var wa = Screen.FromControl(this).WorkingArea;
                int targetW = Math.Min(isVerify ? 720 : 580, wa.Width - 40);
                int targetH = Math.Min(isVerify ? 835 : 700, wa.Height - 40);
                if (form.ClientSize.Width != targetW || form.ClientSize.Height != targetH)
                {
                    form.ClientSize = new Size(targetW, targetH);
                    if (form.IsHandleCreated)
                    {
                        form.Location = new Point(
                            wa.Left + Math.Max(0, (wa.Width - form.Width) / 2),
                            wa.Top + Math.Max(0, (wa.Height - form.Height) / 2));
                    }
                }
                if (isVerify) scroll.ScrollControlIntoView(pnlVerifyItems);
            };
            deliveryModeSelect.SelectedIndexChanged += (s, e) => applyModeLayout();

            Action submitAction = () =>
            {
                var custText = customer.Text.Trim();
                if (string.IsNullOrEmpty(custText))
                {
                    error.Text = "Vui lòng chọn hoặc nhập đơn vị nhận / nơi điều chuyển.";
                    customer.Box.Focus();
                    return;
                }
                var codeText = code.Text.Trim();
                if (string.IsNullOrEmpty(codeText))
                {
                    codeText = "PX-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                }
                string reasonText = reason.Text.Trim();
                if (string.IsNullOrEmpty(reasonText))
                {
                    error.Text = "Vui lòng chọn hoặc nhập lý do xuất điều chuyển.";
                    reason.Box.Focus();
                    return;
                }

                string mode = (deliveryModeSelect.SelectedItem != null && deliveryModeSelect.SelectedItem.Value == "VERIFY")
                    ? "VERIFY"
                    : "COUNT";
                var payloadItems = new List<Dictionary<string, object>>();
                if (mode == "VERIFY")
                {
                    if (verifyTargetLines.Count == 0)
                    {
                        error.Text = "Vui lòng thêm ít nhất 1 sản phẩm và số lượng cần xuất.";
                        itemPicker.Box.Focus();
                        return;
                    }
                    for (int i = 0; i < verifyTargetLines.Count; i++)
                    {
                        payloadItems.Add(new Dictionary<string, object>
                        {
                            { "item_id", SafeString(verifyTargetLines[i], "item_id") },
                            { "quantity", SafeInt(verifyTargetLines[i], "quantity", 1) }
                        });
                    }
                }

                string apiErr;
                if (ApiClient.Instance.CreateGdn(codeText, selectedCustomerId, custText, reasonText, mode, payloadItems, out apiErr))
                {
                    form.Close();
                    _selectedGdnId = null;
                    Notify("Đã tạo phiếu xuất điều chuyển " + codeText);
                    LoadOutboundData();
                }
                else
                {
                    error.Text = string.IsNullOrEmpty(apiErr)
                        ? "Không thể tạo phiếu điều chuyển. Kiểm tra kết nối máy chủ."
                        : apiErr;
                }
            };

            btnSave.Click += (s, e) => submitAction();
            reason.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    submitAction();
                }
            };

            form.Controls.Add(scroll);
            form.Controls.Add(footer);
            form.AcceptButton = null;
            form.ShowDialog(this);
            }
            finally
            {
                if (targetMenu != null) targetMenu.Dispose();
                form.Dispose();
            }
        }

        private void InitStocktakeView()
        {
            panelStocktake = NewPage();
            var header = new PageHeader("Phiếu kiểm kê", "Xem phiếu và thống kê kết quả kiểm kê từ máy cầm tay PDA.");
            var btnDelete = new SoftButton("Xóa phiếu", ButtonKind.DangerGhost, "trash");
            btnDelete.Click += (s, e) => HandleDeleteSelectedStocktake();
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "sliders");
            btnRefresh.Click += (s, e) => LoadStocktakeData();
            header.AddAction(btnDelete);
            header.AddAction(btnRefresh);

            statStocktake = new StatStrip();
            SetStocktakeStats(0, 0, 0, 0, 0, 0);

            var body = Columns(new ColumnStyle(SizeType.Percent, 50f), new ColumnStyle(SizeType.Percent, 50f));

            gridStocktake = Ui.CreateGrid("Chưa có phiếu kiểm kê", "Phiếu kiểm kê được lưu từ máy cầm tay PDA sẽ hiển thị tại đây.");
            gridStocktake.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    HandleDeleteSelectedStocktake();
                }
            };
            var stMenu = new ContextMenuStrip();
            var miDelSt = stMenu.Items.Add("Xóa phiếu kiểm kê này");
            miDelSt.Click += (s, e) => HandleDeleteSelectedStocktake();
            gridStocktake.ContextMenuStrip = stMenu;

            AddColumn(gridStocktake, "id", "ID", 10, false, false);
            AddColumn(gridStocktake, "code", "Mã phiếu", 190, false, false);
            AddColumn(gridStocktake, "time", "Thời gian", 155, false, false);
            AddColumn(gridStocktake, "bin", "Ô kệ", 95, false, false);
            AddColumn(gridStocktake, "total", "Quét / Tồn", 110, false, true);
            AddColumn(gridStocktake, "status", "Kết quả", 0, true, false);
            AddColumn(gridStocktake, "raw_tone", "Tone", 10, false, false);
            gridStocktake.Columns[0].Visible = false;
            gridStocktake.Columns[6].Visible = false;
            gridStocktake.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= gridStocktake.Rows.Count || e.ColumnIndex != 5) return;
                var toneVal = gridStocktake.Rows[e.RowIndex].Cells[6].Value;
                string tone = toneVal != null ? toneVal.ToString() : "";
                Color fg = tone == "OK" ? Theme.Success : (tone == "WARN" ? Theme.Warn : Theme.Danger);
                e.CellStyle.Font = Theme.BodyStrong;
                e.CellStyle.ForeColor = fg;
                e.CellStyle.SelectionForeColor = fg;
            };
            gridStocktake.SelectionChanged += (s, e) =>
            {
                if (_stocktakePopulating || gridStocktake.SelectedRows.Count == 0) return;
                var cell0 = gridStocktake.SelectedRows[0].Cells[0].Value;
                SelectStocktakeById(cell0 != null ? cell0.ToString() : null);
            };
            body.Controls.Add(GridCard(gridStocktake), 0, 0);

            var rightCard = new Card { Padding = new Padding(24) };
            lblStocktakeTitle = new Label { Text = "Chọn một phiếu kiểm kê để xem chi tiết", Dock = DockStyle.Top, AutoSize = false, Height = 32, Font = Theme.Heading, ForeColor = Theme.Ink };
            lblStocktakeMeta = new Label { Text = "", Dock = DockStyle.Top, AutoSize = false, Height = 28, Font = Theme.Body, ForeColor = Theme.Muted };
            lblStocktakeSummary = new Label { Text = "", Dock = DockStyle.Top, AutoSize = false, Height = 42, Font = Theme.BodyStrong, ForeColor = Theme.Accent, TextAlign = ContentAlignment.TopLeft };

            gridStocktakeItems = Ui.CreateGrid("Chưa có sản phẩm nào", "Danh sách sản phẩm và số lượng thẻ đã quét trong phiếu kiểm kê sẽ hiển thị tại đây.");
            AddColumn(gridStocktakeItems, "stt", "STT", 62, false, false);
            AddColumn(gridStocktakeItems, "name", "Sản phẩm", 0, true, false);
            AddColumn(gridStocktakeItems, "expected", "Tồn kho", 95, false, true);
            AddColumn(gridStocktakeItems, "qty", "Đã quét", 95, false, true);
            AddColumn(gridStocktakeItems, "result", "Kết quả", 145, false, false);
            AddColumn(gridStocktakeItems, "actions", "Thao tác", 132, false, false);
            AddColumn(gridStocktakeItems, "raw_status", "Raw", 10, false, false);
            gridStocktakeItems.Columns[6].Visible = false;
            gridStocktakeItems.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= gridStocktakeItems.Rows.Count) return;
                var raw = gridStocktakeItems.Rows[e.RowIndex].Cells[6].Value;
                string status = raw != null ? raw.ToString() : "";
                if (e.ColumnIndex == 2 || e.ColumnIndex == 3)
                {
                    e.CellStyle.Font = Theme.BodyStrong;
                }
                else if (e.ColumnIndex == 4)
                {
                    Color fg = status == "MATCH" ? Theme.Success : (status == "MISPLACED" ? Theme.Warn : Theme.Danger);
                    e.CellStyle.Font = Theme.BodyStrong;
                    e.CellStyle.ForeColor = fg;
                    e.CellStyle.SelectionForeColor = fg;
                }
                if (status == "UNKNOWN" || status == "MISSING") e.CellStyle.BackColor = Theme.DangerSoft;
            };
            gridStocktakeItems.CellPainting += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 5)
                {
                    e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
                    Gfx.Smooth(e.Graphics);

                    int btnW = 112;
                    int btnH = 30;
                    int top = e.CellBounds.Top + (e.CellBounds.Height - btnH) / 2;
                    int left = e.CellBounds.Left + (e.CellBounds.Width - btnW) / 2;
                    var rBtn = new RectangleF(left, top, btnW, btnH);

                    using (var path = Gfx.Round(rBtn, 4f))
                    using (var bg = new SolidBrush(Theme.AccentSoft))
                    using (var border = new Pen(Color.FromArgb(199, 210, 254)))
                    using (var text = new SolidBrush(Theme.Accent))
                    {
                        e.Graphics.FillPath(bg, path);
                        e.Graphics.DrawPath(border, path);
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        {
                            e.Graphics.DrawString("Xem chi tiết", Theme.Label, text, rBtn, sf);
                        }
                    }

                    e.Handled = true;
                }
            };
            gridStocktakeItems.CellMouseClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 5)
                {
                    var row = gridStocktakeItems.Rows[e.RowIndex];
                    var groupData = row.Tag as Dictionary<string, object>;
                    if (groupData != null)
                    {
                        row.Selected = true;
                        ShowStocktakeGroupDetailDialog(groupData);
                    }
                }
            };
            gridStocktakeItems.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0)
                {
                    var row = gridStocktakeItems.Rows[e.RowIndex];
                    var groupData = row.Tag as Dictionary<string, object>;
                    if (groupData != null)
                    {
                        ShowStocktakeGroupDetailDialog(groupData);
                    }
                }
            };
            gridStocktakeItems.CellMouseMove += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 5)
                {
                    gridStocktakeItems.Cursor = Cursors.Hand;
                }
                else
                {
                    gridStocktakeItems.Cursor = Cursors.Default;
                }
            };
            gridStocktakeItems.MouseLeave += (s, e) =>
            {
                gridStocktakeItems.Cursor = Cursors.Default;
            };

            rightCard.Controls.Add(GridCard(gridStocktakeItems));
            rightCard.Controls.Add(Spacer(10, 10, DockStyle.Top));
            rightCard.Controls.Add(lblStocktakeSummary);
            rightCard.Controls.Add(lblStocktakeMeta);
            rightCard.Controls.Add(lblStocktakeTitle);
            body.Controls.Add(rightCard, 2, 0);

            panelStocktake.Controls.Add(body);
            panelStocktake.Controls.Add(statStocktake);
            panelStocktake.Controls.Add(header);
        }

        private void ShowStocktakeDetail(Dictionary<string, object> detail)
        {
            gridStocktakeItems.Rows.Clear();
            if (detail == null)
            {
                lblStocktakeTitle.Text = "Chọn một phiếu kiểm kê để xem chi tiết";
                lblStocktakeMeta.Text = "";
                lblStocktakeSummary.Text = "";
                return;
            }

            var bin = SafeString(detail, "bin_code");
            var sheetCode = SafeString(detail, "code");
            var sheetMeta = FormatStocktakeTime(SafeString(detail, "created_at")) + " · " + (bin.Length == 0 ? "Tất cả ô kệ" : "Ô " + bin);
            int sheetScanned = SafeInt(detail, "total_scanned");
            int sheetMatched = SafeInt(detail, "matched");
            int sheetMissing = SafeInt(detail, "missing");
            int sheetExpected = SafeInt(detail, "expected_stock", sheetMatched + sheetMissing);
            int sheetMisplaced = SafeInt(detail, "misplaced");
            int sheetUnknown = SafeInt(detail, "unknown");

            lblStocktakeTitle.Text = "Phiếu " + sheetCode;
            lblStocktakeMeta.Text = sheetMeta;
            lblStocktakeSummary.Text = "Tồn kho " + sheetExpected + " · Đã quét " + sheetScanned + " · Khớp " + sheetMatched +
                " · Thiếu " + sheetMissing + " · Lệch ô kệ " + sheetMisplaced + " · Chưa đăng ký " + sheetUnknown;

            var items = detail.ContainsKey("items") ? detail["items"] as object[] : null;
            if (items == null) return;

            var groupOrder = new List<string>();
            var groupedTags = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i] as Dictionary<string, object>;
                if (it == null) continue;
                var sku = SafeString(it, "sku");
                var name = SafeString(it, "name");
                var display = name.Length == 0 ? "Chưa gán thông tin" : (sku.Length == 0 ? name : sku + " · " + name);
                if (!groupedTags.ContainsKey(display))
                {
                    groupedTags[display] = new List<Dictionary<string, object>>();
                    groupOrder.Add(display);
                }
                groupedTags[display].Add(it);
            }

            groupOrder.Sort((a, b) =>
            {
                bool aUnknown = string.Equals(a, "Chưa gán thông tin", StringComparison.OrdinalIgnoreCase);
                bool bUnknown = string.Equals(b, "Chưa gán thông tin", StringComparison.OrdinalIgnoreCase);
                if (aUnknown != bUnknown) return aUnknown ? 1 : -1;
                return string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase);
            });

            for (int i = 0; i < groupOrder.Count; i++)
            {
                string display = groupOrder[i];
                var tagList = groupedTags[display];
                int matched = 0;
                int missing = 0;
                int misplaced = 0;
                int unknown = 0;
                for (int j = 0; j < tagList.Count; j++)
                {
                    string st = SafeString(tagList[j], "status", "UNKNOWN");
                    if (st == "MATCH") matched++;
                    else if (st == "MISSING") missing++;
                    else if (st == "MISPLACED") misplaced++;
                    else unknown++;
                }

                int expectedStock = matched + missing;
                int scannedCount = matched + misplaced + unknown;
                string expectedText = unknown == tagList.Count ? "-" : expectedStock.ToString();
                string rawStatus;
                string resultText;
                if (unknown == tagList.Count)
                {
                    rawStatus = "UNKNOWN";
                    resultText = "Chưa đăng ký";
                }
                else if (missing == 0 && misplaced == 0 && unknown == 0)
                {
                    rawStatus = "MATCH";
                    resultText = "Đủ (" + matched + "/" + expectedStock + ")";
                }
                else if (missing > 0 && misplaced == 0)
                {
                    rawStatus = "MISSING";
                    resultText = "Thiếu " + missing + " (" + matched + "/" + expectedStock + ")";
                }
                else
                {
                    rawStatus = missing > 0 ? "MISSING" : "MISPLACED";
                    resultText = "Thiếu " + missing + " · Lệch " + misplaced;
                }

                int rowIdx = gridStocktakeItems.Rows.Add(i + 1, display, expectedText, scannedCount, resultText, "", rawStatus);
                gridStocktakeItems.Rows[rowIdx].Tag = new Dictionary<string, object>
                {
                    { "sheet_code", sheetCode },
                    { "sheet_meta", sheetMeta },
                    { "product", display },
                    { "expected", expectedText },
                    { "scanned", scannedCount },
                    { "tags", tagList }
                };
            }
        }

        private void ShowStocktakeGroupDetailDialog(Dictionary<string, object> groupData)
        {
            if (groupData == null) return;
            string sheetCode = SafeString(groupData, "sheet_code");
            string sheetMeta = SafeString(groupData, "sheet_meta");
            string product = SafeString(groupData, "product");
            string expectedText = SafeString(groupData, "expected", "-");
            int scannedCount = SafeInt(groupData, "scanned");
            var tags = groupData.ContainsKey("tags") ? groupData["tags"] as List<Dictionary<string, object>> : null;
            if (tags == null) return;

            var form = Ui.CreateDialog("Chi tiết thẻ RFID · " + product, 820, 580);
            var header = new DialogHeader(
                product,
                "Phiếu " + sheetCode + " (" + sheetMeta + ") · Tồn kho: " + expectedText + " · Đã quét: " + scannedCount)
            {
                Dock = DockStyle.Top,
                Height = 104,
                Padding = new Padding(28, 22, 28, 12)
            };

            var detailGrid = Ui.CreateGrid("Không có thẻ nào", "Chưa có dữ liệu thẻ RFID.");
            AddColumn(detailGrid, "stt", "STT", 62, false, false);
            AddColumn(detailGrid, "epc", "Mã thẻ RFID", 0, true, false);
            AddColumn(detailGrid, "bin", "Ô ghi nhận", 145, false, false);
            AddColumn(detailGrid, "result", "Kết quả", 175, false, false);
            AddColumn(detailGrid, "raw_status", "Raw", 10, false, false);
            detailGrid.Columns[4].Visible = false;
            detailGrid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= detailGrid.Rows.Count) return;
                var raw = detailGrid.Rows[e.RowIndex].Cells[4].Value;
                string status = raw != null ? raw.ToString() : "";
                if (e.ColumnIndex == 1)
                {
                    e.CellStyle.Font = Theme.Mono;
                }
                else if (e.ColumnIndex == 3)
                {
                    Color fg = status == "MATCH" ? Theme.Success : (status == "MISPLACED" ? Theme.Warn : Theme.Danger);
                    e.CellStyle.Font = Theme.BodyStrong;
                    e.CellStyle.ForeColor = fg;
                    e.CellStyle.SelectionForeColor = fg;
                }
                if (status == "UNKNOWN" || status == "MISSING") e.CellStyle.BackColor = Theme.DangerSoft;
            };

            for (int i = 0; i < tags.Count; i++)
            {
                var it = tags[i];
                var recordedBin = SafeString(it, "recorded_bin");
                var status = SafeString(it, "status", "UNKNOWN");
                detailGrid.Rows.Add(i + 1, SafeString(it, "epc"), recordedBin.Length == 0 ? "-" : recordedBin, StocktakeResultText(status), status);
            }

            var btnClose = new SoftButton("Đóng", ButtonKind.Primary, null);
            btnClose.Click += (s, e) => form.Close();
            Label msg;
            var footer = DialogFooter(out msg, btnClose);

            var center = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 0, 28, 0), BackColor = Theme.Surface };
            center.Controls.Add(GridCard(detailGrid));

            form.Controls.Add(center);
            form.Controls.Add(header);
            form.Controls.Add(footer);
            form.ShowDialog(this);
        }

        private static bool ShowAuthDialog(out Dictionary<string, object> account)
        {
            account = null;
            while (true)
            {
                bool reloadAuth = false;
                bool hasAny = ApiClient.Instance.HasAnyAccount();
                bool accepted = false;
                Dictionary<string, object> resultAcc = null;

                string title = !hasAny
                    ? "Thiết lập tài khoản Quản trị đầu tiên"
                    : "Đăng nhập hệ thống";
                var form = Ui.CreateDialog(title, 560, !hasAny ? 620 : 470);
                form.StartPosition = FormStartPosition.CenterScreen;
                form.ShowInTaskbar = true;
                try
                {
                    var iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
                    if (File.Exists(iconPath))
                    {
                        form.Icon = new Icon(iconPath);
                        form.ShowIcon = true;
                    }
                }
                catch
                {
                }

                var txtUsername = new SoftInput(null) { Placeholder = "Ví dụ: admin, nhanvien01..." };
                var txtFullName = new SoftInput(null) { Placeholder = "Họ và tên hiển thị trên hóa đơn..." };
                var txtPassword = new SoftInput(null) { Placeholder = !hasAny ? "Tối thiểu 4 ký tự" : "Nhập mật khẩu" };
                txtPassword.Box.UseSystemPasswordChar = true;
                var txtConfirm = new SoftInput(null) { Placeholder = "Nhập lại mật khẩu" };
                txtConfirm.Box.UseSystemPasswordChar = true;

                var btnSetup = new SoftButton("Cài đặt hệ thống (Online / Offline)", ButtonKind.Secondary, "sliders");
                btnSetup.Click += (s, e) =>
                {
                    if (ShowSetupWizardDialog(form))
                    {
                        reloadAuth = true;
                        form.Close();
                    }
                };

                var scroll = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
                var stack = new VStack { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(28, 22, 28, 16), Gap = 14 };
                if (!hasAny)
                {
                    stack.Controls.Add(new DialogHeader(
                        "Thiết lập Quản trị viên đầu tiên",
                        "Chưa có tài khoản nào trong hệ thống. Tạo tài khoản Admin để bắt đầu theo dõi doanh số."));
                    stack.Controls.Add(btnSetup);
                    stack.Controls.Add(new Field("Tên đăng nhập *", txtUsername));
                    stack.Controls.Add(new Field("Họ và tên *", txtFullName));
                    stack.Controls.Add(new Field("Mật khẩu *", txtPassword));
                    stack.Controls.Add(new Field("Xác nhận mật khẩu *", txtConfirm));
                }
                else
                {
                    stack.Controls.Add(new DialogHeader(
                        "Đăng nhập hệ thống",
                        "Đăng nhập tài khoản nhân viên để tự động ghi nhận doanh thu và hóa đơn."));
                    stack.Controls.Add(btnSetup);
                    stack.Controls.Add(new Field("Tên đăng nhập *", txtUsername));
                    stack.Controls.Add(new Field("Mật khẩu *", txtPassword));
                }
                scroll.Controls.Add(stack);

            var btnCancel = new SoftButton("Thoát", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSubmit = new SoftButton(!hasAny ? "Tạo & Bắt đầu" : "Đăng nhập", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnSubmit, btnCancel);

            Action submitAction = () =>
            {
                string u = txtUsername.Text.Trim();
                string p = txtPassword.Text;
                if (!hasAny)
                {
                    string fn = txtFullName.Text.Trim();
                    string cf = txtConfirm.Text;
                    if (u.Length < 3 || u.IndexOf(' ') >= 0)
                    {
                        error.Text = "Tên đăng nhập từ 3 ký tự trở lên và không có khoảng trắng.";
                        txtUsername.Box.Focus();
                        return;
                    }
                    if (string.IsNullOrEmpty(fn))
                    {
                        error.Text = "Vui lòng nhập họ và tên quản trị viên.";
                        txtFullName.Box.Focus();
                        return;
                    }
                    if (p.Length < 4)
                    {
                        error.Text = "Mật khẩu phải từ 4 ký tự trở lên.";
                        txtPassword.Box.Focus();
                        return;
                    }
                    if (!string.Equals(p, cf, StringComparison.Ordinal))
                    {
                        error.Text = "Mật khẩu xác nhận không khớp.";
                        txtConfirm.Box.Focus();
                        return;
                    }
                    string err;
                    if (ApiClient.Instance.SetupInitialAdmin(u, fn, p, out resultAcc, out err))
                    {
                        accepted = true;
                        form.Close();
                    }
                    else
                    {
                        error.Text = string.IsNullOrEmpty(err) ? "Không thể khởi tạo tài khoản Admin." : err;
                    }
                }
                else
                {
                    if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(p))
                    {
                        error.Text = "Vui lòng nhập tên đăng nhập và mật khẩu.";
                        if (string.IsNullOrEmpty(u)) txtUsername.Box.Focus();
                        else txtPassword.Box.Focus();
                        return;
                    }
                    string err;
                    if (ApiClient.Instance.LoginAccount(u, p, out resultAcc, out err))
                    {
                        accepted = true;
                        form.Close();
                    }
                    else
                    {
                        error.Text = string.IsNullOrEmpty(err) ? "Đăng nhập thất bại. Kiểm tra thông tin." : err;
                        txtPassword.Box.SelectAll();
                        txtPassword.Box.Focus();
                    }
                }
            };

            btnSubmit.Click += (s, e) => submitAction();
            txtUsername.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    if (!hasAny) txtFullName.Box.Focus();
                    else txtPassword.Box.Focus();
                }
            };
            txtFullName.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    txtPassword.Box.Focus();
                }
            };
            txtPassword.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    if (!hasAny) txtConfirm.Box.Focus();
                    else submitAction();
                }
            };
            txtConfirm.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    submitAction();
                }
            };

            form.Shown += (s, e) => txtUsername.Box.Focus();
            form.Controls.Add(scroll);
            form.Controls.Add(footer);
            form.AcceptButton = null;
            form.ShowDialog();

            if (reloadAuth) continue;

            account = accepted ? resultAcc : null;
            return accepted && account != null;
            }
        }

        private void InitAccountsView()
        {
            panelAccounts = NewPage();
            var header = new PageHeader("Quản lý Tài khoản & Doanh số", "Phân quyền Quản trị / Nhân viên bán hàng và thống kê doanh thu theo từng tài khoản.");
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "refresh");
            btnRefresh.Click += (s, e) =>
            {
                LoadAccountsData();
                Notify("Đã làm mới danh sách tài khoản");
            };
            var btnEdit = new SoftButton("Sửa", ButtonKind.Secondary, "sliders");
            btnEdit.Click += (s, e) => HandleEditSelectedAccount();
            var btnDelete = new SoftButton("Xóa", ButtonKind.DangerGhost, "trash");
            btnDelete.Click += (s, e) => HandleDeleteSelectedAccount();
            var btnAdd = new SoftButton("Thêm tài khoản", ButtonKind.Primary, "plus");
            btnAdd.Click += (s, e) => ShowAccountDialog(null);
            header.AddAction(btnRefresh);
            header.AddAction(btnEdit);
            header.AddAction(btnDelete);
            header.AddAction(btnAdd);

            statAccounts = new StatStrip();
            statAccounts.SetItems(
                new StatItem("Tổng tài khoản", "0", Theme.Ink),
                new StatItem("Đang hoạt động", "0", Theme.Success),
                new StatItem("Tổng doanh thu", Ui.Money(0m), Theme.Accent));

            var searchRow = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = Theme.Ground, Padding = new Padding(0, 0, 0, 18) };
            var search = new SoftInput("search") { Dock = DockStyle.Left, Width = 500, Placeholder = "Tìm theo tên đăng nhập hoặc họ tên..." };
            txtAccountsSearch = search.Box;
            txtAccountsSearch.TextChanged += Ui.Debounced(FilterAccountsData);
            searchRow.Controls.Add(search);
            BindResponsiveSearchWidth(searchRow, search, null);

            gridAccounts = Ui.CreateGrid("Chưa có tài khoản nào", "Chọn \"Thêm tài khoản\" để tạo tài khoản nhân viên bán hàng hoặc quản trị.");
            gridAccounts.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) HandleEditSelectedAccount();
            };
            gridAccounts.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    HandleDeleteSelectedAccount();
                }
            };
            var accMenu = new ContextMenuStrip();
            var miEdit = accMenu.Items.Add("Sửa tài khoản...");
            miEdit.Click += (s, e) => HandleEditSelectedAccount();
            var miDel = accMenu.Items.Add("Xóa tài khoản");
            miDel.Click += (s, e) => HandleDeleteSelectedAccount();
            gridAccounts.ContextMenuStrip = accMenu;

            AddColumn(gridAccounts, "stt", "STT", 62, false, false);
            AddColumn(gridAccounts, "username", "Tên đăng nhập", 155, false, false);
            AddColumn(gridAccounts, "full_name", "Họ và tên", 0, true, false);
            AddColumn(gridAccounts, "role", "Vai trò", 150, false, false);
            AddColumn(gridAccounts, "status", "Trạng thái", 130, false, false);
            AddColumn(gridAccounts, "orders", "Số đơn", 95, false, true);
            AddColumn(gridAccounts, "items", "SL bán", 95, false, true);
            AddColumn(gridAccounts, "revenue", "Doanh thu VNĐ", 170, false, true);
            AddColumn(gridAccounts, "raw_active", "RawActive", 10, false, false);
            gridAccounts.Columns["raw_active"].Visible = false;

            gridAccounts.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= gridAccounts.Rows.Count) return;
                if (e.ColumnIndex == 3 && e.Value != null)
                {
                    bool isAdm = string.Equals(e.Value.ToString(), "Quản trị (Admin)", StringComparison.OrdinalIgnoreCase);
                    Color fg = isAdm ? Theme.Accent : Theme.Ink;
                    e.CellStyle.Font = Theme.BodyStrong;
                    e.CellStyle.ForeColor = fg;
                    e.CellStyle.SelectionForeColor = fg;
                }
                else if (e.ColumnIndex == 4)
                {
                    var raw = gridAccounts.Rows[e.RowIndex].Cells["raw_active"].Value;
                    bool act = raw == null || raw.ToString() == "1";
                    Color fg = act ? Theme.Success : Theme.Danger;
                    e.CellStyle.Font = Theme.BodyStrong;
                    e.CellStyle.ForeColor = fg;
                    e.CellStyle.SelectionForeColor = fg;
                }
                else if (e.ColumnIndex == 7)
                {
                    e.CellStyle.Font = Theme.BodyStrong;
                    e.CellStyle.ForeColor = Theme.Ink;
                }
            };

            panelAccounts.Controls.Add(GridCard(gridAccounts));
            panelAccounts.Controls.Add(searchRow);
            panelAccounts.Controls.Add(statAccounts);
            panelAccounts.Controls.Add(header);
        }

        private void ShowAccountDialog(Dictionary<string, object> existing)
        {
            bool isEdit = existing != null;
            string id = isEdit ? SafeString(existing, "id") : "";
            var form = Ui.CreateDialog(isEdit ? "Sửa tài khoản" : "Thêm tài khoản mới", 580, 570);

            var txtUsername = new SoftInput(null) { Placeholder = "Ví dụ: nhanvien01" };
            if (isEdit)
            {
                txtUsername.Text = SafeString(existing, "username");
                txtUsername.Box.ReadOnly = true;
                txtUsername.Enabled = false;
            }

            var txtFullName = new SoftInput(null) { Placeholder = "Họ và tên nhân viên..." };
            if (isEdit) txtFullName.Text = SafeString(existing, "full_name");

            var cmbRole = new SoftSelect();
            cmbRole.Items.Add(new ComboBoxItem("STAFF", "Nhân viên bán hàng (Staff)"));
            cmbRole.Items.Add(new ComboBoxItem("ADMIN", "Quản trị viên (Admin)"));
            string initRole = isEdit ? SafeString(existing, "role", "STAFF").ToUpperInvariant() : "STAFF";
            cmbRole.SelectedIndex = initRole == "ADMIN" ? 1 : 0;

            var chkActive = new CheckBox
            {
                Text = "Đang kích hoạt (cho phép đăng nhập)",
                Checked = !isEdit || SafeInt(existing, "is_active", 1) == 1,
                Height = 44,
                Font = Theme.Body,
                ForeColor = Theme.Ink,
                BackColor = Theme.Surface
            };

            var txtPassword = new SoftInput(null)
            {
                Placeholder = isEdit ? "Để trống nếu giữ nguyên mật khẩu cũ" : "Tối thiểu 4 ký tự"
            };
            txtPassword.Box.UseSystemPasswordChar = true;

            var scroll = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            var stack = new VStack { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(28, 22, 28, 16), Gap = 14 };
            stack.Controls.Add(new DialogHeader(
                isEdit ? "Cập nhật tài khoản" : "Tạo tài khoản nhân viên mới",
                isEdit ? "Cập nhật họ tên, phân quyền, trạng thái hoạt động hoặc đặt lại mật khẩu." : "Nhân viên sử dụng tài khoản này để đăng nhập và ghi nhận doanh số bán hàng."));
            stack.Controls.Add(new Field("Tên đăng nhập *", txtUsername));
            stack.Controls.Add(new Field("Họ và tên *", txtFullName));
            stack.Controls.Add(new PairRow(new Field("Vai trò", cmbRole), new Field("Trạng thái", chkActive)));
            stack.Controls.Add(new Field(isEdit ? "Mật khẩu mới (tùy chọn)" : "Mật khẩu *", txtPassword));
            scroll.Controls.Add(stack);

            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);
            btnCancel.Click += (s, e) => form.Close();
            var btnSave = new SoftButton(isEdit ? "Lưu thay đổi" : "Tạo tài khoản", ButtonKind.Primary, "check");
            Label error;
            var footer = DialogFooter(out error, btnSave, btnCancel);

            Action saveAction = () =>
            {
                string u = txtUsername.Text.Trim();
                string fn = txtFullName.Text.Trim();
                string r = cmbRole.SelectedItem != null ? cmbRole.SelectedItem.Value : "STAFF";
                int act = chkActive.Checked ? 1 : 0;
                string pwd = txtPassword.Text;

                if (!isEdit && (u.Length < 3 || u.IndexOf(' ') >= 0))
                {
                    error.Text = "Tên đăng nhập phải từ 3 ký tự trở lên và không chứa khoảng trắng.";
                    txtUsername.Box.Focus();
                    return;
                }
                if (string.IsNullOrEmpty(fn))
                {
                    error.Text = "Vui lòng nhập họ và tên.";
                    txtFullName.Box.Focus();
                    return;
                }
                if (!isEdit && pwd.Length < 4)
                {
                    error.Text = "Mật khẩu phải từ 4 ký tự trở lên.";
                    txtPassword.Box.Focus();
                    return;
                }
                if (isEdit && !string.IsNullOrEmpty(pwd) && pwd.Length < 4)
                {
                    error.Text = "Mật khẩu mới phải từ 4 ký tự trở lên.";
                    txtPassword.Box.Focus();
                    return;
                }
                bool isSelf = isEdit && string.Equals(id, SafeString(_currentAccount, "id"), StringComparison.OrdinalIgnoreCase);
                if (isSelf && act == 0)
                {
                    error.Text = "Không thể tự tạm khóa tài khoản đang đăng nhập.";
                    return;
                }

                string err;
                string savedId;
                bool ok = isEdit
                    ? ApiClient.Instance.UpdateAccount(id, fn, r, act, pwd, out err)
                    : ApiClient.Instance.CreateAccount(u, fn, r, pwd, act, out savedId, out err);

                if (ok)
                {
                    if (isSelf && _currentAccount != null)
                    {
                        _currentAccount["full_name"] = fn;
                        _currentAccount["role"] = r;
                        _currentAccount["is_active"] = act;
                        SetCurrentAccount(_currentAccount);
                        bool onAdminTab = (navAccounts != null && navAccounts.Active)
                            || (navReports != null && navReports.Active)
                            || (navSalesReports != null && navSalesReports.Active)
                            || (navConfig != null && navConfig.Active);
                        if (!IsAdmin() && onAdminTab)
                        {
                            form.Close();
                            SwitchTab("pos");
                            Notify("Đã cập nhật tài khoản " + u);
                            return;
                        }
                    }
                    form.Close();
                    Notify((isEdit ? "Đã cập nhật tài khoản " : "Đã tạo tài khoản ") + u);
                    LoadAccountsData();
                    if (IsAdmin() && navSalesReports != null && navSalesReports.Active) LoadSalesReportsData();
                }
                else
                {
                    error.Text = string.IsNullOrEmpty(err) ? "Không thể lưu tài khoản. Kiểm tra kết nối máy chủ." : err;
                }
            };

            btnSave.Click += (s, e) => saveAction();
            txtPassword.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    saveAction();
                }
            };

            form.Controls.Add(scroll);
            form.Controls.Add(footer);
            form.AcceptButton = null;
            form.ShowDialog(this);
        }

        private void InitReportsView()
        {
            panelReports = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                Padding = Padding.Empty
            };

            var header = new PageHeader("Báo cáo tồn kho", "Hệ thống trực quan hóa dữ liệu lưu kho, mật độ ô chứa và cảnh báo danh mục.");
            var btnExportMisa = new SoftButton("Xuất Excel", ButtonKind.Secondary, "excel");
            btnExportMisa.Click += (s, e) => HandleExportInventoryReportMisa();
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "sliders");
            btnRefresh.Click += (s, e) => LoadReportsData();
            header.AddAction(btnExportMisa);
            header.AddAction(btnRefresh);

            var body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                Padding = Padding.Empty
            };

            var sidebarFilterPanel = new Panel
            {
                Dock = DockStyle.Left,
                Width = 276,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 0, 16, 0)
            };
            _invFilterPanel = sidebarFilterPanel;

            var filterCard = new Card
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 16, 14, 16),
                AutoScroll = true
            };

            var filterStack = new VStack
            {
                Dock = DockStyle.Top,
                Gap = 6,
                Padding = Padding.Empty,
                AutoSize = true
            };

            var lblFilterTitle = new Label
            {
                Text = "BỘ LỌC TÌM KIẾM",
                Font = Theme.BodyStrong,
                ForeColor = Theme.Ink,
                Height = 26
            };

            var lblModeHeader = new Label
            {
                Text = "CHẾ ĐỘ XEM",
                Font = Theme.Caption,
                ForeColor = Theme.Muted,
                Height = 22
            };

            btnInvModeChart = new SoftButton("Biểu đồ", ButtonKind.Primary, null) { Height = 38 };
            btnInvModeChart.Click += (s, e) => SetInvViewMode("chart");
            btnInvModeTable = new SoftButton("Báo cáo", ButtonKind.Secondary, null) { Height = 38 };
            btnInvModeTable.Click += (s, e) => SetInvViewMode("table");
            var rowMode = new PairRow(btnInvModeChart, btnInvModeTable) { Height = 38 };

            var spacerMode = new Panel { Height = 14, BackColor = Color.Transparent };

            var lblStatusHeader = new Label
            {
                Text = "TRẠNG THÁI TỒN KHO",
                Font = Theme.Caption,
                ForeColor = Theme.Muted,
                Height = 22
            };

            btnInvStatusAll = new SoftButton("Tất cả sản phẩm", ButtonKind.Primary, null) { Height = 38 };
            btnInvStatusAll.Click += (s, e) => SetInvStatusFilter("all");

            btnInvStatusInStock = new SoftButton("Còn hàng", ButtonKind.Secondary, null) { Height = 38 };
            btnInvStatusInStock.Click += (s, e) => SetInvStatusFilter("instock");

            btnInvStatusOutStock = new SoftButton("Hết hàng", ButtonKind.Secondary, null) { Height = 38 };
            btnInvStatusOutStock.Click += (s, e) => SetInvStatusFilter("out");

            filterStack.Controls.AddRange(new Control[]
            {
                lblFilterTitle,
                lblModeHeader,
                rowMode,
                spacerMode,
                lblStatusHeader,
                btnInvStatusAll,
                btnInvStatusInStock,
                btnInvStatusOutStock
            });

            filterCard.Controls.Add(filterStack);
            sidebarFilterPanel.Controls.Add(filterCard);

            var rightPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                Padding = Padding.Empty
            };

            tileTotalStock = new SummaryTile("Tồn Kho Sổ Sách", "0", "", ChartPalette.Blue, null);
            tileTotalValue = new SummaryTile("Tồn Kho Thực Tế", "0", "", ChartPalette.Emerald, null);
            tileActiveSkus = new SummaryTile("Mã SKU Có Hàng", "0 / 0", "", ChartPalette.Purple, null);
            tileOccupiedBins = new SummaryTile("Ô Cất Đang Chứa Hàng", "0 ô", "", ChartPalette.Amber, null);

            var tilesRow = FourColRow(tileTotalStock, tileTotalValue, tileActiveSkus, tileOccupiedBins, 96);

            scrollReports = new ScrollPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 0, 10, 20)
            };

            btnTrend7D = new SoftButton("7 ngày", ButtonKind.Primary, null) { Height = 32 };
            btnTrend7D.Width = Math.Max(78, btnTrend7D.MeasureWidth());
            btnTrend30D = new SoftButton("30 ngày", ButtonKind.Secondary, null) { Height = 32 };
            btnTrend30D.Width = Math.Max(84, btnTrend30D.MeasureWidth());
            btnTrendMonth = new SoftButton("Theo tháng", ButtonKind.Secondary, null) { Height = 32 };
            btnTrendMonth.Width = Math.Max(104, btnTrendMonth.MeasureWidth());

            btnTrend7D.Click += (s, e) => { SetTrendMode("7d"); };
            btnTrend30D.Click += (s, e) => { SetTrendMode("30d"); };
            btnTrendMonth.Click += (s, e) => { SetTrendMode("6m"); };

            chartRackDensity = new VerticalBarChart
            {
                Dock = DockStyle.Fill,
                ShowHeader = false,
                ShowBarValues = true,
                EmptyText = "Chưa có dữ liệu biến động tồn kho"
            };

            var cardTrend = new Panel
            {
                Dock = DockStyle.Top,
                Height = 350,
                BackColor = Theme.Surface,
                Padding = new Padding(24, 18, 24, 14)
            };
            var trendHeader = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Theme.Surface };
            var trendTitleStack = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
            var lblTrendSub = new Label { Text = "Tổng số lượng hàng tồn kho qua các mốc thời gian", Font = Theme.Caption, ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 20, AutoSize = false };
            var lblTrendTitle = new Label { Text = "Biến động tổng tồn kho theo thời gian", Font = Theme.Heading, ForeColor = Theme.Ink, Dock = DockStyle.Top, Height = 26, AutoSize = false };
            trendTitleStack.Controls.Add(lblTrendSub);
            trendTitleStack.Controls.Add(lblTrendTitle);

            var trendButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.Surface,
                Margin = Padding.Empty,
                Padding = new Padding(8, 6, 0, 0)
            };
            trendButtons.Controls.Add(btnTrend7D);
            trendButtons.Controls.Add(btnTrend30D);
            trendButtons.Controls.Add(btnTrendMonth);

            trendHeader.Controls.Add(trendTitleStack);
            trendHeader.Controls.Add(trendButtons);

            cardTrend.Controls.Add(chartRackDensity);
            cardTrend.Controls.Add(trendHeader);

            chartTopProducts = new HorizontalBarChart
            {
                Dock = DockStyle.Fill,
                Title = "Top sản phẩm có lượng tồn cao nhất",
                Subtitle = "Đối chiếu tồn sổ sách và tồn thực tế của các mặt hàng dẫn đầu",
                EmptyText = "Chưa có số liệu tồn kho"
            };

            cardStockHealth = new StockHealthCard
            {
                Dock = DockStyle.Fill,
                Title = "Tình trạng danh mục & Cảnh báo",
                Subtitle = "Tình trạng còn hàng và hết hàng của các nhóm hàng",
                Pill1Label = "Còn hàng",
                Pill3Label = "Hết hàng",
                EmptyListText = "Tất cả các sản phẩm trong danh mục đều đang còn hàng."
            };

            var chartsSubRow = TwoColRow(chartTopProducts, cardStockHealth, 330);

            panelInvChartView = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Ground,
                Padding = Padding.Empty
            };

            panelInvChartView.Controls.Add(chartsSubRow);
            panelInvChartView.Controls.Add(Spacer(10, 14, DockStyle.Top));
            panelInvChartView.Controls.Add(cardTrend);

            gridReportsBalances = Ui.CreateGrid("Chưa có tồn kho", "Nhập kho hàng hóa để số liệu tồn kho xuất hiện tại đây.");
            AddColumn(gridReportsBalances, "stt", "STT", 62, false, false);
            AddColumn(gridReportsBalances, "sku", "Mã SKU", 165, false, false);
            AddColumn(gridReportsBalances, "name", "Tên sản phẩm", 0, true, false);
            AddColumn(gridReportsBalances, "bin", "Vị trí ô cất", 155, false, false);
            AddColumn(gridReportsBalances, "book_qty", "Tồn sổ sách", 135, false, true);
            AddColumn(gridReportsBalances, "actual_qty", "Tồn thực tế", 135, false, true);
            AddColumn(gridReportsBalances, "diff", "Chênh lệch", 145, false, true);

            gridReportsBalances.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.Value == null) return;
                string v = e.Value.ToString();
                if (e.ColumnIndex == 3 && string.Equals(v, "Hết hàng", StringComparison.OrdinalIgnoreCase))
                {
                    e.CellStyle.ForeColor = Theme.Danger;
                    e.CellStyle.Font = Theme.BodyStrong;
                    return;
                }
                if (e.ColumnIndex == 4 && v == "0")
                {
                    e.CellStyle.ForeColor = Theme.Danger;
                    e.CellStyle.Font = Theme.BodyStrong;
                    return;
                }
                if (e.ColumnIndex == 5 || e.ColumnIndex == 6)
                {
                    if (v.Contains("Thiếu") || v.StartsWith("-") || (e.ColumnIndex == 5 && v == "0"))
                    {
                        e.CellStyle.ForeColor = Theme.Danger;
                        e.CellStyle.Font = Theme.BodyStrong;
                    }
                    else if (v.Contains("Khớp"))
                    {
                        e.CellStyle.ForeColor = Theme.Success;
                        e.CellStyle.Font = Theme.BodyStrong;
                    }
                }
            };

            tableInvContainer = new Panel { Dock = DockStyle.Top, Height = 560, BackColor = Theme.Ground, Padding = Padding.Empty, Visible = false };
            var tableCard = GridCard(gridReportsBalances);
            tableCard.Dock = DockStyle.Fill;
            tableInvContainer.Controls.Add(tableCard);

            tableInvHeader = new Label
            {
                Text = "BẢNG SỐ LIỆU TỒN KHO CHI TIẾT TỪNG Ô",
                Font = Theme.Heading,
                ForeColor = Theme.Ink,
                Dock = DockStyle.Top,
                Height = 42,
                Padding = new Padding(2, 8, 0, 4),
                Visible = false
            };

            scrollReports.Controls.Add(tableInvContainer);
            scrollReports.Controls.Add(Spacer(10, 10, DockStyle.Top));
            scrollReports.Controls.Add(tableInvHeader);
            scrollReports.Controls.Add(panelInvChartView);

            rightPanel.Controls.Add(scrollReports);
            rightPanel.Controls.Add(Spacer(10, 14, DockStyle.Top));
            rightPanel.Controls.Add(tilesRow);

            body.Controls.Add(rightPanel);
            body.Controls.Add(sidebarFilterPanel);

            panelReports.Controls.Add(body);
            panelReports.Controls.Add(header);
        }

        private void InitSalesReportsView()
        {
            panelSalesReports = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                Padding = Padding.Empty
            };

            var sidebarFilterPanel = new Panel
            {
                Dock = DockStyle.Left,
                Width = 276,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 0, 16, 0)
            };
            _salesFilterPanel = sidebarFilterPanel;

            var filterCard = new Card
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 16, 14, 16),
                AutoScroll = true
            };

            var filterStack = new VStack
            {
                Dock = DockStyle.Top,
                Gap = 6,
                Padding = Padding.Empty,
                AutoSize = true
            };

            var lblFilterTitle = new Label
            {
                Text = "BỘ LỌC TÌM KIẾM",
                Font = Theme.BodyStrong,
                ForeColor = Theme.Ink,
                Height = 26
            };

            var lblModeHeader = new Label
            {
                Text = "CHẾ ĐỘ XEM",
                Font = Theme.Caption,
                ForeColor = Theme.Muted,
                Height = 22
            };

            btnModeChart = new SoftButton("Biểu đồ", ButtonKind.Primary, null) { Height = 38 };
            btnModeChart.Click += (s, e) => SetSalesViewMode("chart");
            btnModeTable = new SoftButton("Báo cáo", ButtonKind.Secondary, null) { Height = 38 };
            btnModeTable.Click += (s, e) => SetSalesViewMode("table");
            var rowMode = new PairRow(btnModeChart, btnModeTable) { Height = 38 };

            var spacerMode = new Panel { Height = 8, BackColor = Color.Transparent };

            var lblAccountHeader = new Label
            {
                Text = "NHÂN VIÊN BÁN HÀNG",
                Font = Theme.Caption,
                ForeColor = Theme.Muted,
                Height = 22
            };

            cmbSalesAccountFilter = new SoftSelect { Height = 40, Placeholder = "Tất cả nhân viên" };
            cmbSalesAccountFilter.Items.Add(new ComboBoxItem("ALL", "Tất cả nhân viên"));
            cmbSalesAccountFilter.SelectedIndex = 0;
            cmbSalesAccountFilter.SelectedIndexChanged += (s, e) =>
            {
                if (!_salesAccountPopulating) ApplySalesFilter();
            };

            var spacerAccount = new Panel { Height = 8, BackColor = Color.Transparent };

            var lblTimeHeader = new Label
            {
                Text = "KHOẢNG THỜI GIAN",
                Font = Theme.Caption,
                ForeColor = Theme.Muted,
                Height = 22
            };

            btnFilterAll = new SoftButton("Toàn thời gian", ButtonKind.Primary, null) { Height = 38 };
            btnFilterAll.Click += (s, e) => SetSalesFilter("all");

            btnFilterDay = new SoftButton("Hôm nay", ButtonKind.Secondary, null) { Height = 38 };
            btnFilterDay.Click += (s, e) => SetSalesFilter("day");

            btnFilterYesterday = new SoftButton("Hôm qua", ButtonKind.Secondary, null) { Height = 38 };
            btnFilterYesterday.Click += (s, e) => SetSalesFilter("yesterday");

            btnFilter7Days = new SoftButton("7 ngày qua", ButtonKind.Secondary, null) { Height = 38 };
            btnFilter7Days.Click += (s, e) => SetSalesFilter("7days");

            btnFilterMonth = new SoftButton("Tháng này", ButtonKind.Secondary, null) { Height = 38 };
            btnFilterMonth.Click += (s, e) => SetSalesFilter("month");

            btnFilterYear = new SoftButton("Năm nay", ButtonKind.Secondary, null) { Height = 38 };
            btnFilterYear.Click += (s, e) => SetSalesFilter("year");

            var spacerTime = new Panel { Height = 8, BackColor = Color.Transparent };

            var lblCustomHeader = new Label
            {
                Text = "TÙY CHỌN NGÀY",
                Font = Theme.Caption,
                ForeColor = Theme.Muted,
                Height = 22
            };

            var lblFrom = new Label { Text = "Từ ngày:", Font = Theme.Caption, ForeColor = Theme.Muted, Height = 20 };
            dtpSalesFrom = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Height = 32, Font = Theme.Body, Value = DateTime.Today.AddDays(-7) };
            var lblTo = new Label { Text = "Đến ngày:", Font = Theme.Caption, ForeColor = Theme.Muted, Height = 20 };
            dtpSalesTo = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", Height = 32, Font = Theme.Body, Value = DateTime.Today };

            btnApplyRange = new SoftButton("Áp dụng lọc", ButtonKind.Secondary, "sliders") { Height = 38 };
            btnApplyRange.Click += (s, e) => SetSalesFilter("custom");

            btnToggleFilterMore = new SoftButton("Hiển thị thêm ▾", ButtonKind.Ghost, null) { Height = 38 };
            _moreSalesFilterControls = new Control[] {
                btnFilterYesterday,
                btnFilterYear,
                spacerTime,
                lblCustomHeader,
                lblFrom,
                dtpSalesFrom,
                lblTo,
                dtpSalesTo,
                btnApplyRange
            };
            for (int i = 0; i < _moreSalesFilterControls.Length; i++)
            {
                _moreSalesFilterControls[i].Visible = false;
            }

            btnToggleFilterMore.Click += (s, e) =>
            {
                bool willShow = !VStack.IsChildAssignedVisible(_moreSalesFilterControls[0]);
                for (int i = 0; i < _moreSalesFilterControls.Length; i++)
                {
                    _moreSalesFilterControls[i].Visible = willShow;
                }
                btnToggleFilterMore.Text = willShow ? "Rút gọn ▴" : "Hiển thị thêm ▾";
                filterStack.PerformLayout();
            };

            filterStack.Controls.AddRange(new Control[] {
                lblFilterTitle,
                Divider(),
                lblModeHeader,
                rowMode,
                spacerMode,
                lblAccountHeader,
                cmbSalesAccountFilter,
                spacerAccount,
                lblTimeHeader,
                btnFilterAll,
                btnFilterDay,
                btnFilter7Days,
                btnFilterMonth,
                btnToggleFilterMore,
                btnFilterYesterday,
                btnFilterYear,
                spacerTime,
                lblCustomHeader,
                lblFrom,
                dtpSalesFrom,
                lblTo,
                dtpSalesTo,
                btnApplyRange
            });

            filterCard.Controls.Add(filterStack);
            sidebarFilterPanel.Controls.Add(filterCard);

            var body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                Padding = Padding.Empty
            };

            var header = new PageHeader("Báo cáo doanh số", "Thống kê doanh số tổng và doanh thu chi tiết của từng nhân viên bán hàng.");
            var btnPreviewBill = new SoftButton("Xem & In Bill", ButtonKind.Secondary, "receipt");
            btnPreviewBill.Click += (s, e) => HandlePreviewSelectedSalesOrder();
            var btnRefresh = new SoftButton("Làm mới", ButtonKind.Secondary, "sliders");
            btnRefresh.Click += (s, e) => LoadSalesReportsData(true);
            header.AddAction(btnPreviewBill);
            header.AddAction(btnRefresh);

            var rightPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                Padding = Padding.Empty
            };

            tileSalesRevenue = new SummaryTile("Doanh Thu Thuần", "0 đ", "", ChartPalette.Emerald, null);
            tileSalesOrders = new SummaryTile("Số Lượng Đơn", "0 đơn", "", ChartPalette.Blue, null);
            tileSalesItems = new SummaryTile("Số Lượng Hàng Bán Ra", "0", "", ChartPalette.Amber, null);
            tileSalesAov = new SummaryTile("Doanh Thu TB / Đơn", "0 đ", "", ChartPalette.Purple, null);

            var tilesRow = FourColRow(tileSalesRevenue, tileSalesOrders, tileSalesItems, tileSalesAov, 96);

            scrollSalesReports = new ScrollPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 0, 10, 20)
            };

            cardTodaySalesOverview = new TodaySalesOverviewCard
            {
                Dock = DockStyle.Top,
                Height = 116
            };

            panelChartView = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Ground,
                Padding = Padding.Empty
            };

            var revenueOverviewCard = new Card
            {
                Dock = DockStyle.Top,
                Height = 368,
                Padding = new Padding(22, 14, 22, 14)
            };

            var revHeaderPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Theme.Surface,
                Padding = Padding.Empty
            };

            var lblRevTitle = new Label
            {
                Text = "Doanh thu thuần",
                Font = Theme.Heading,
                ForeColor = Theme.Ink,
                AutoSize = true,
                Location = new Point(0, 5)
            };

            badgeSalesNetTotal = new SalesBluePillBadge("0")
            {
                Location = new Point(162, 4)
            };

            cmbSalesChartPeriod = new SoftSelect
            {
                Dock = DockStyle.Right,
                Width = 160,
                Height = 34,
                Placeholder = "Chu kỳ"
            };
            cmbSalesChartPeriod.Items.Add(new ComboBoxItem("all", "Toàn thời gian"));
            cmbSalesChartPeriod.Items.Add(new ComboBoxItem("day", "Hôm nay"));
            cmbSalesChartPeriod.Items.Add(new ComboBoxItem("yesterday", "Hôm qua"));
            cmbSalesChartPeriod.Items.Add(new ComboBoxItem("7days", "7 ngày qua"));
            cmbSalesChartPeriod.Items.Add(new ComboBoxItem("month", "Tháng này"));
            cmbSalesChartPeriod.Items.Add(new ComboBoxItem("year", "Năm nay"));
            cmbSalesChartPeriod.SelectedIndex = 0;
            cmbSalesChartPeriod.SelectedIndexChanged += (s, e) =>
            {
                if (_salesPeriodSyncing || cmbSalesChartPeriod.SelectedItem == null) return;
                SetSalesFilter(cmbSalesChartPeriod.SelectedItem.Value);
            };

            revHeaderPanel.Controls.Add(cmbSalesChartPeriod);
            revHeaderPanel.Controls.Add(badgeSalesNetTotal);
            revHeaderPanel.Controls.Add(lblRevTitle);

            tabsSalesTrendGroup = new SalesTrendSubTabsBar
            {
                Dock = DockStyle.Top,
                Height = 36,
                ActiveKey = _salesTrendGroupMode
            };
            tabsSalesTrendGroup.TabSelected += (modeKey) =>
            {
                _salesTrendGroupMode = modeKey;
                ApplySalesFilter();
            };

            chartSalesTrend = new VerticalBarChart
            {
                Dock = DockStyle.Fill,
                ShowHeader = false,
                UseVnUnits = true,
                ShowBarValues = false,
                EmptyText = "Chưa có dữ liệu doanh thu trong kỳ"
            };

            revenueOverviewCard.Controls.Add(chartSalesTrend);
            revenueOverviewCard.Controls.Add(tabsSalesTrendGroup);
            revenueOverviewCard.Controls.Add(revHeaderPanel);

            var topProductsCard = new Card
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(20, 14, 20, 14)
            };

            var topProdHeaderPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Theme.Surface,
                Padding = Padding.Empty
            };

            var lblTopProdTitle = new Label
            {
                Text = "Top 10 hàng bán chạy",
                Font = Theme.Heading,
                ForeColor = Theme.Ink,
                AutoSize = true,
                Location = new Point(0, 6)
            };

            cmbSalesTopProductMetric = new SoftSelect
            {
                Dock = DockStyle.Right,
                Width = 224,
                Height = 34,
                Placeholder = "Chỉ tiêu"
            };
            cmbSalesTopProductMetric.Items.Add(new ComboBoxItem("revenue", "Theo doanh thu thuần"));
            cmbSalesTopProductMetric.Items.Add(new ComboBoxItem("qty", "Theo số lượng"));
            cmbSalesTopProductMetric.SelectedIndex = 0;
            cmbSalesTopProductMetric.SelectedIndexChanged += (s, e) =>
            {
                if (cmbSalesTopProductMetric.SelectedItem == null) return;
                _salesTopProductMetric = cmbSalesTopProductMetric.SelectedItem.Value;
                ApplySalesFilter();
            };

            topProdHeaderPanel.Controls.Add(cmbSalesTopProductMetric);
            topProdHeaderPanel.Controls.Add(lblTopProdTitle);

            chartSalesTopProducts = new HorizontalBarChart
            {
                Dock = DockStyle.Fill,
                ShowHeader = false,
                MaxItems = 10,
                InlineValueLabel = true,
                EmptyText = "Chưa có sản phẩm bán ra trong kỳ",
                ValueFormatter = (item) =>
                {
                    if (_salesTopProductMetric == "qty")
                    {
                        return string.Format(CultureInfo.InvariantCulture, "{0:0} SP", item.Value);
                    }
                    return HorizontalBarChart.FormatCompactVn(item.Value);
                }
            };

            topProductsCard.Controls.Add(chartSalesTopProducts);
            topProductsCard.Controls.Add(topProdHeaderPanel);

            var topCustomersCard = new Card
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(20, 14, 20, 14)
            };

            var topCustHeaderPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Theme.Surface,
                Padding = Padding.Empty
            };

            var lblTopCustTitle = new Label
            {
                Text = "Top 10 khách mua nhiều nhất",
                Font = Theme.Heading,
                ForeColor = Theme.Ink,
                AutoSize = true,
                Location = new Point(0, 6)
            };
            topCustHeaderPanel.Controls.Add(lblTopCustTitle);

            chartSalesTopCustomers = new HorizontalBarChart
            {
                Dock = DockStyle.Fill,
                ShowHeader = false,
                MaxItems = 10,
                InlineValueLabel = true,
                EmptyText = "Chưa có dữ liệu khách mua hàng trong kỳ",
                ValueFormatter = (item) => HorizontalBarChart.FormatCompactVn(item.Value)
            };

            topCustomersCard.Controls.Add(chartSalesTopCustomers);
            topCustomersCard.Controls.Add(topCustHeaderPanel);

            var chartsRowTop10 = TwoColRow(topProductsCard, topCustomersCard, 376);

            chartSalesByAccount = new HorizontalBarChart
            {
                Dock = DockStyle.Fill,
                Title = "Doanh thu theo nhân viên",
                Subtitle = "",
                EmptyText = "Chưa có số liệu doanh thu theo nhân viên",
                ValueFormatter = (item) =>
                {
                    string money = string.Format(CultureInfo.GetCultureInfo("vi-VN"), "{0:N0} đ", item.Value);
                    return string.IsNullOrEmpty(item.Extra) ? money : (money + " · " + item.Extra);
                }
            };

            cardSalesRecentActivity = new RecentActivityFeedCard
            {
                Dock = DockStyle.Fill,
                Title = "Hoạt động gần đây"
            };

            var chartsRowStaffAndActivity = TwoColRow(chartSalesByAccount, cardSalesRecentActivity, 330);

            panelChartView.Controls.Add(chartsRowStaffAndActivity);
            panelChartView.Controls.Add(Spacer(10, 14, DockStyle.Top));
            panelChartView.Controls.Add(chartsRowTop10);
            panelChartView.Controls.Add(Spacer(10, 14, DockStyle.Top));
            panelChartView.Controls.Add(revenueOverviewCard);

            gridSalesByAccount = Ui.CreateGrid("Chưa có dữ liệu nhân viên", "Tạo tài khoản nhân viên hoặc thực hiện thanh toán để thống kê xuất hiện.");
            gridSalesByAccount.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0 || cmbSalesAccountFilter == null) return;
                string clickedAccId = gridSalesByAccount.Rows[e.RowIndex].Tag as string;
                if (string.IsNullOrEmpty(clickedAccId)) return;
                string curVal = cmbSalesAccountFilter.SelectedItem != null ? cmbSalesAccountFilter.SelectedItem.Value : "ALL";
                if (string.Equals(curVal, clickedAccId, StringComparison.OrdinalIgnoreCase))
                {
                    cmbSalesAccountFilter.SelectedIndex = 0;
                    return;
                }
                for (int idx = 0; idx < cmbSalesAccountFilter.Items.Count; idx++)
                {
                    if (string.Equals(cmbSalesAccountFilter.Items[idx].Value, clickedAccId, StringComparison.OrdinalIgnoreCase))
                    {
                        cmbSalesAccountFilter.SelectedIndex = idx;
                        break;
                    }
                }
            };
            gridSalesByAccount.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= gridSalesByAccount.Rows.Count) return;
                if (e.ColumnIndex == 7)
                {
                    e.CellStyle.Font = Theme.BodyStrong;
                    e.CellStyle.ForeColor = Theme.Accent;
                    e.CellStyle.SelectionForeColor = Theme.Accent;
                }
                else if (e.ColumnIndex == 8)
                {
                    e.CellStyle.Font = Theme.BodyStrong;
                }
            };

            AddColumn(gridSalesByAccount, "stt", "STT", 62, false, false);
            AddColumn(gridSalesByAccount, "staff_name", "Nhân viên", 0, true, false);
            AddColumn(gridSalesByAccount, "username", "Tài khoản", 145, false, false);
            AddColumn(gridSalesByAccount, "role", "Vai trò", 145, false, false);
            AddColumn(gridSalesByAccount, "orders", "Số đơn", 95, false, true);
            AddColumn(gridSalesByAccount, "items", "SL bán", 95, false, true);
            AddColumn(gridSalesByAccount, "discount", "Giảm giá", 135, false, true);
            AddColumn(gridSalesByAccount, "revenue", "Doanh thu VNĐ", 175, false, true);
            AddColumn(gridSalesByAccount, "share", "Tỷ trọng", 105, false, true);

            staffSalesContainer = new Panel { Dock = DockStyle.Top, Height = 220, BackColor = Theme.Ground, Padding = Padding.Empty };
            var staffCard = GridCard(gridSalesByAccount);
            staffCard.Dock = DockStyle.Fill;
            staffSalesContainer.Controls.Add(staffCard);

            staffSalesHeader = new Label
            {
                Text = "THỐNG KÊ DOANH SỐ TỪNG NHÂN VIÊN",
                Font = Theme.Heading,
                ForeColor = Theme.Ink,
                Dock = DockStyle.Top,
                Height = 42,
                Padding = new Padding(2, 8, 0, 4)
            };

            panelBottomChartView = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Ground,
                Padding = Padding.Empty
            };
            panelBottomChartView.Controls.Add(tilesRow);
            panelBottomChartView.Controls.Add(Spacer(10, 14, DockStyle.Top));

            gridSalesOrders = Ui.CreateGrid("Chưa có đơn hàng nào", "Thực hiện thanh toán tại màn hình Bán hàng để số liệu xuất hiện tại đây.");
            gridSalesOrders.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) HandlePreviewSelectedSalesOrder();
            };
            var salesMenu = new ContextMenuStrip();
            var miPreviewSalesBill = salesMenu.Items.Add("Xem & In hóa đơn (Bill)...");
            miPreviewSalesBill.Click += (s, e) => HandlePreviewSelectedSalesOrder();
            gridSalesOrders.ContextMenuStrip = salesMenu;

            AddColumn(gridSalesOrders, "stt", "STT", 62, false, false);
            AddColumn(gridSalesOrders, "code", "Mã đơn hàng", 170, false, false);
            AddColumn(gridSalesOrders, "customer", "Khách hàng", 165, false, false);
            AddColumn(gridSalesOrders, "salesperson", "Người bán", 150, false, false);
            AddColumn(gridSalesOrders, "created_at", "Thời gian tạo", 155, false, false);
            AddColumn(gridSalesOrders, "items", "SL", 80, false, true);
            AddColumn(gridSalesOrders, "coupon", "Coupon / Giảm giá", 175, false, false);
            AddColumn(gridSalesOrders, "method", "Phương thức", 0, false, false);
            AddColumn(gridSalesOrders, "total", "Tổng tiền VNĐ", 0, true, true);
            if (gridSalesOrders.Columns["method"] != null) gridSalesOrders.Columns["method"].Visible = false;

            tableContainer = new Panel { Dock = DockStyle.Top, Height = 520, BackColor = Theme.Ground, Padding = Padding.Empty, Visible = false };
            var tableCard = GridCard(gridSalesOrders);
            tableCard.Dock = DockStyle.Fill;
            tableContainer.Controls.Add(tableCard);

            tableHeader = new Label
            {
                Text = "DANH SÁCH ĐƠN HÀNG CHI TIẾT",
                Font = Theme.Heading,
                ForeColor = Theme.Ink,
                Dock = DockStyle.Top,
                Height = 42,
                Padding = new Padding(2, 6, 0, 4),
                Visible = false
            };

            scrollSalesReports.Controls.Add(tableContainer);
            scrollSalesReports.Controls.Add(tableHeader);
            scrollSalesReports.Controls.Add(staffSalesContainer);
            scrollSalesReports.Controls.Add(staffSalesHeader);
            scrollSalesReports.Controls.Add(panelBottomChartView);
            scrollSalesReports.Controls.Add(Spacer(10, 12, DockStyle.Top));
            scrollSalesReports.Controls.Add(panelChartView);
            scrollSalesReports.Controls.Add(Spacer(10, 14, DockStyle.Top));
            scrollSalesReports.Controls.Add(cardTodaySalesOverview);

            rightPanel.Controls.Add(scrollSalesReports);

            body.Controls.Add(rightPanel);
            body.Controls.Add(sidebarFilterPanel);

            panelSalesReports.Controls.Add(body);
            panelSalesReports.Controls.Add(header);
        }
    }
}

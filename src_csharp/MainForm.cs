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

namespace WmsNative
{
    public static class ProductImageCache
    {
        private static readonly object _lock = new object();
        private static readonly Dictionary<string, Image> _thumbCache = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _inFlight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static Image _placeholder;

        public static string CacheDirectory
        {
            get
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "product_images");
            }
        }

        public static Image Placeholder
        {
            get
            {
                if (_placeholder == null)
                {
                    lock (_lock)
                    {
                        if (_placeholder == null)
                        {
                            _placeholder = CreatePlaceholder(Ui.Scale(36));
                        }
                    }
                }
                return _placeholder;
            }
        }

        private static Image CreatePlaceholder(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                Gfx.Smooth(g);
                var rect = new RectangleF(0.5f, 0.5f, size - 1f, size - 1f);
                using (var path = Gfx.Round(rect, 6f))
                using (var bg = new SolidBrush(Theme.SurfaceTint))
                using (var pen = new Pen(Theme.Hairline, 1f))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(pen, path);
                }
                Icons.Draw(g, "tag", new RectangleF((size - 16f) / 2f, (size - 16f) / 2f, 16f, 16f), Theme.Faint, 1.5f);
            }
            return bmp;
        }

        private static Image RenderRoundedThumbnail(Image raw, int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                Gfx.Smooth(g);
                var rect = new RectangleF(0.5f, 0.5f, size - 1f, size - 1f);
                using (var path = Gfx.Round(rect, 6f))
                {
                    using (var bg = new SolidBrush(Color.White))
                    {
                        g.FillPath(bg, path);
                    }
                    Gfx.DrawRoundedImage(g, raw, rect, 6f, true);
                    using (var pen = new Pen(Theme.Hairline, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
            return bmp;
        }

        private static Image DecodeBytesToThumbnail(byte[] bytes, int size)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                using (var ms = new MemoryStream(bytes))
                using (var img = Image.FromStream(ms))
                {
                    return RenderRoundedThumbnail(img, size);
                }
            }
            catch
            {
                return null;
            }
        }

        private static string ComputeDiskCachePath(string url)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(url));
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return Path.Combine(CacheDirectory, sb.ToString() + ".img");
            }
        }

        public static string ImportLocalFile(string sourcePath)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return "";
            try
            {
                Directory.CreateDirectory(CacheDirectory);
                string ext = Path.GetExtension(sourcePath);
                if (string.IsNullOrEmpty(ext)) ext = ".png";
                string fileName = Guid.NewGuid().ToString("N") + ext.ToLowerInvariant();
                string destPath = Path.Combine(CacheDirectory, fileName);
                File.Copy(sourcePath, destPath, true);
                return Path.Combine("product_images", fileName);
            }
            catch
            {
                return sourcePath;
            }
        }

        public static Image LoadPreviewImage(string rawLocation)
        {
            string key = (rawLocation ?? "").Trim();
            if (string.IsNullOrEmpty(key)) return Placeholder;
            Image cached;
            lock (_lock)
            {
                if (_thumbCache.TryGetValue(key, out cached)) return cached;
            }
            if (!key.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && !key.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                string fullPath = Path.IsPathRooted(key) ? key : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, key);
                if (File.Exists(fullPath))
                {
                    try
                    {
                        var thumb = DecodeBytesToThumbnail(File.ReadAllBytes(fullPath), Ui.Scale(36));
                        if (thumb != null)
                        {
                            lock (_lock) { _thumbCache[key] = thumb; }
                            return thumb;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            else
            {
                string diskPath = ComputeDiskCachePath(key);
                if (File.Exists(diskPath))
                {
                    try
                    {
                        var thumb = DecodeBytesToThumbnail(File.ReadAllBytes(diskPath), Ui.Scale(36));
                        if (thumb != null)
                        {
                            lock (_lock) { _thumbCache[key] = thumb; }
                            return thumb;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            return Placeholder;
        }

        public static Image GetOrFetchThumbnail(string rawLocation, Action<Image> onLoaded)
        {
            string key = (rawLocation ?? "").Trim();
            if (string.IsNullOrEmpty(key)) return Placeholder;

            Image existing;
            lock (_lock)
            {
                if (_thumbCache.TryGetValue(key, out existing)) return existing;
                if (_inFlight.Contains(key)) return Placeholder;
                _inFlight.Add(key);
            }

            SafeThread.Run((state) =>
            {
                try
                {
                    Image local = LoadPreviewImage(key);
                    if (local != Placeholder)
                    {
                        if (onLoaded != null) onLoaded(local);
                        return;
                    }
                    if (!key.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                        && !key.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)(48 | 192 | 768 | 3072);
                    var req = (HttpWebRequest)WebRequest.Create(key);
                    req.Method = "GET";
                    req.Timeout = 12000;
                    req.ReadWriteTimeout = 12000;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var stream = resp.GetResponseStream())
                    using (var ms = new MemoryStream())
                    {
                        byte[] buf = new byte[8192];
                        int read;
                        while ((read = stream.Read(buf, 0, buf.Length)) > 0)
                        {
                            ms.Write(buf, 0, read);
                        }
                        byte[] data = ms.ToArray();
                        var thumb = DecodeBytesToThumbnail(data, Ui.Scale(36));
                        if (thumb != null)
                        {
                            try
                            {
                                Directory.CreateDirectory(CacheDirectory);
                                File.WriteAllBytes(ComputeDiskCachePath(key), data);
                            }
                            catch
                            {
                            }
                            lock (_lock)
                            {
                                _thumbCache[key] = thumb;
                            }
                            if (onLoaded != null) onLoaded(thumb);
                        }
                    }
                }
                catch
                {
                }
                finally
                {
                    lock (_lock)
                    {
                        _inFlight.Remove(key);
                    }
                }
            });

            return Placeholder;
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct NativePoint
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MINMAXINFO
    {
        public NativePoint ptReserved;
        public NativePoint ptMaxSize;
        public NativePoint ptMaxPosition;
        public NativePoint ptMinTrackSize;
        public NativePoint ptMaxTrackSize;
    }

    public partial class MainForm : Form
    {
        private Panel sidebar;
        private Panel contentPanel;
        private NavItem navPos;
        private NavItem navCatalog;
        private NavItem navInbound;
        private NavItem navOutbound;
        private NavItem navStocktake;
        private NavItem navPrint;
        private NavItem navCustomers;
        private NavItem navCoupons;
        private NavItem navAccounts;
        private NavItem navReports;
        private NavItem navConfig;
        private Toast toast;
        private System.Windows.Forms.Timer statusTimer;
        private System.Windows.Forms.Timer _configRfidTimer;
        private System.Windows.Forms.Timer _inboundRenderTimer;
        private System.Windows.Forms.Timer _outboundRenderTimer;
        private string _pendingOutboundGroupKey;
        private DateTime _lastInboundRejectNotify = DateTime.MinValue;
        private DateTime _lastOutboundAlertNotify = DateTime.MinValue;
        private Action<string> _syncWarningHandler;
        private bool _pinging;
        private bool _posCheckoutBusy;
        private bool _posReturnBusy;

        private Dictionary<string, object> _currentAccount = null;
        private Label lblSidebarAccountName;
        private Label lblSidebarAccountRole;
        private SoftButton btnLogout;
        private Panel _btnLogoutWrap;
        private TableLayoutPanel _posBody;
        private TableLayoutPanel _returnBody;
        private Panel _invFilterPanel;
        private Panel _salesFilterPanel;
        private int _lastResponsiveTier = -1;
        private readonly HashSet<Control> _dpiScaledPages = new HashSet<Control>();

        private Panel panelPos;
        private Panel panelReturn;
        private Panel panelCatalog;
        private Panel panelInbound;
        private Panel panelInboundHistory;
        private Panel panelOutbound;
        private Panel panelOutboundHistory;
        private Panel panelPrint;
        private LabelPrintPage _printPage;
        private Panel panelStocktake;
        private Panel panelCustomers;
        private Panel panelCoupons;
        private Panel panelAccounts;
        private Panel panelReports;
        private Panel panelSalesReports;
        private Panel panelConfig;
        private ScrollPanel _configScrollBody;
        private SoftButton[] _configSubTabButtons;
        private VStack[] _configSubPanels;
        private VStack _panelConfigRfid;
        private VStack _panelConfigChannel;
        private VStack _panelConfigQr;
        private VStack _panelConfigServer;
        private SoftButton _btnConfigSave;
        private SoftButton _btnConfigUndo;
        private SoftSelect _cmbCfgReaderPort;
        private SoftSelect _cmbCfgScannerPort;
        private SoftSlider _sliderCfgPower;
        private SoftSlider _sliderCfgRssi;
        private SoftSelect _cmbCfgReaderBeep;
        private Label _lblCfgReaderStatus;
        private Label _lblCfgScannerStatus;
        private Label _lblCfgLicenseSummary;
        private SoftButton _btnCfgVerifyLicense;
        private SoftButton _btnCfgManageLicense;
        private System.Windows.Forms.Timer _licenseCheckTimer;
        private bool _licenseDialogOpen = false;
        private Panel _activePagePanel;
        private int _hardwareScanSeq = 0;
        private SoftSelect _cmbChannelMode;
        private VStack _channelFieldsHost;
        private VStack _panelChannelNoneInfo;
        private VStack _panelChannelKiotViet;
        private VStack _panelChannelNhanh;
        private VStack _panelChannelHaravan;
        private VStack _panelChannelSapo;
        private SoftInput _txtKvRetailer;
        private SoftInput _txtKvClientId;
        private SoftInput _txtKvSecret;
        private SoftInput _txtCfgVatPercent;
        private SoftSelect _cmbKvBranch;
        private SoftInput _txtNhAppId;
        private SoftInput _txtNhBusinessId;
        private SoftInput _txtNhAccessToken;
        private SoftSelect _cmbNhDepot;
        private SoftInput _txtHrvDomain;
        private SoftInput _txtHrvAccessToken;
        private SoftSelect _cmbHrvLocation;
        private SoftInput _txtSapoDomain;
        private SoftInput _txtSapoAccessToken;
        private SoftSelect _cmbSapoLocation;
        private TableLayoutPanel _configActionRow;
        private SoftButton _btnChannelTest;
        private SoftButton _btnChannelSyncNow;
        private SoftButton _btnChannelClear;
        private SoftButton _btnResetTombstones;
        private Label _lblChannelStatus;
        private Label _lblTombstoneCount;
        private SoftSelect _cmbCfgBankBin;
        private SoftInput _txtCfgBankAccNo;
        private SoftInput _txtCfgBankAccName;
        private SoftButton _btnPullKvBank;
        private Label _lblQrKvStatus;
        private PictureBox _picConfigQrSample;
        private Label _lblQrPreviewInfo;
        private SoftSelect _cmbCfgCustDispEnabled;
        private SoftSelect _cmbCfgCustDispScreen;
        private SoftInput _txtCfgApiUrl;
        private bool _configLoadingInputs;
        private bool _hasCustomChannelStatus;
        private bool _hasCustomQrKvStatus;

        private StringBuilder _keyboardWedgeBuffer = new StringBuilder();
        private DateTime _lastKeyTime = DateTime.MinValue;
        private System.Windows.Forms.Timer _wedgeFlushTimer;

        private DataGridView gridPosCart;
        private Label lblPosTotalAmount;
        private Label lblPosTotalItems;
        private Label lblPosSubtotalAmount;
        private Label lblPosDiscountAmount;
        private Label lblPosVatAmount;
        private Control _posVatRow;
        private Label lblPosSeller;
        private SoftSearchSelect cmbPosCustomer;
        private bool _posUpdatingCustomers;
        private SoftInput txtPosCoupon;
        private SoftButton btnPosApplyCoupon;
        private Label lblPosCouponInfo;
        private string _appliedPosCouponCode = "";
        private bool _posCouponManualOverride = false;
        private bool _posCouponAutoApplied = false;
        private decimal _posSubtotal = 0m;
        private decimal _posDiscount = 0m;
        private int _couponValidationSeq = 0;
        private List<Dictionary<string, object>> _posCart = new List<Dictionary<string, object>>();
        private readonly HashSet<string> _posScannedEpcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private DataGridView gridReturnCart;
        private Label lblReturnTotalAmount;
        private Label lblReturnTotalItems;
        private List<Dictionary<string, object>> _returnCart = new List<Dictionary<string, object>>();
        private readonly HashSet<string> _returnScannedEpcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private List<Dictionary<string, object>> _assetItems = new List<Dictionary<string, object>>();
        private List<Dictionary<string, object>> _posSalesOrders = new List<Dictionary<string, object>>();
        private DateTime _lastReturnRejectNotify = DateTime.MinValue;
        private int _catalogLoadSeq = 0;
        private bool _inboundSubmitBusy = false;
        private readonly Dictionary<string, DateTime> _recentlyCommittedInboundEpcs = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private DataGridView gridCatalog;
        private TextBox txtCatalogSearch;
        private List<Dictionary<string, object>> _catalogItems = new List<Dictionary<string, object>>();

        private DataGridView gridCustomers;
        private StatStrip statCustomers;
        private TextBox txtCustomersSearch;
        private List<Dictionary<string, object>> _customerItems = new List<Dictionary<string, object>>();

        private DataGridView gridCoupons;
        private StatStrip statCoupons;
        private TextBox txtCouponsSearch;
        private List<Dictionary<string, object>> _couponItems = new List<Dictionary<string, object>>();

        private DataGridView gridAccounts;
        private StatStrip statAccounts;
        private TextBox txtAccountsSearch;
        private List<Dictionary<string, object>> _accountItems = new List<Dictionary<string, object>>();

        private class InboundDraftLine
        {
            public string ItemId;
            public string Sku;
            public string ItemLabel;
            public string BinId;
            public string BinCode;
            public string WarehouseId;
            public readonly List<string> Epcs = new List<string>();
            public readonly Dictionary<string, int> EpcQuantities = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> BulkEpcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public int GetEpcQty(string epc)
            {
                return (epc != null && EpcQuantities.ContainsKey(epc)) ? EpcQuantities[epc] : 1;
            }

            public bool IsBulkEpc(string epc)
            {
                return (epc != null && BulkEpcs.Contains(epc)) || GetEpcQty(epc) > 1;
            }

            public int GetTotalQuantity()
            {
                int total = 0;
                for (int i = 0; i < Epcs.Count; i++)
                {
                    total += GetEpcQty(Epcs[i]);
                }
                return total;
            }
        }

        private string _defaultWarehouseId;
        private SoftSelect cmbInboundSupplier;
        private SoftSelect cmbInboundBin;
        private SoftSelect cmbInboundItem;
        private SoftInput txtInboundReceiptCode;
        private SoftInput txtInboundNotes;
        private DataGridView gridInboundLines;
        private SoftButton btnInboundAddLine;
        private SoftButton btnInboundRemoveLine;
        private Label lblInboundLineHint;
        private EpcView listInboundEpcs;
        private Label lblInboundCount;
        private readonly List<InboundDraftLine> _inboundDraftLines = new List<InboundDraftLine>();
        private readonly HashSet<string> _inboundDraftEpcSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _inboundActiveLineIndex = -1;
        private bool _inboundUpdatingGrid = false;
        private bool _inboundUpdatingCombos = false;
        private List<Dictionary<string, object>> _inboundSuppliers = new List<Dictionary<string, object>>();
        private List<Dictionary<string, object>> _inboundItems = new List<Dictionary<string, object>>();
        private List<Dictionary<string, object>> _inboundBins = new List<Dictionary<string, object>>();
        private List<Dictionary<string, object>> _inboundReceipts = new List<Dictionary<string, object>>();
        private StatStrip statInboundHistory;
        private TextBox txtInboundHistorySearch;
        private DataGridView gridInboundReceipts;
        private DataGridView gridInboundReceiptItems;
        private EpcView listInboundReceiptEpcs;
        private Label lblInboundReceiptTitle;
        private Label lblInboundReceiptMeta;
        private string _selectedInboundReceiptId = null;
        private bool _inboundReceiptsPopulating = false;

        private sealed class OutboundGroupRow
        {
            public string GroupKey;
            public string ItemId;
            public string Sku;
            public string Name;
            public int ExpectedQty;
            public int ScannedQty;
            public bool IsExpected;
            public bool IsUnknown;
            public readonly List<string> Epcs = new List<string>();
        }

        private DataGridView gridOutbound;
        private DataGridView gridOutboundScan;
        private Label lblOutboundStatus;
        private Label lblOutboundTarget;
        private Label lblOutboundProgress;
        private Panel panelOutboundBottomRow;
        private DateTime _lastOutboundRejectNotify = DateTime.MinValue;
        private string _selectedGdnId = null;
        private bool _outboundPopulating = false;
        private StatStrip statOutboundHistory;
        private TextBox txtOutboundHistorySearch;
        private DataGridView gridOutboundHistory;
        private DataGridView gridOutboundHistoryItems;
        private EpcView listOutboundHistoryEpcs;
        private Label lblOutboundHistoryTitle;
        private Label lblOutboundHistoryMeta;
        private string _selectedOutboundHistoryId = null;
        private bool _outboundHistoryPopulating = false;
        private DataGridView gridStocktake;
        private StatStrip statStocktake;
        private DataGridView gridStocktakeItems;
        private Label lblStocktakeTitle;
        private Label lblStocktakeMeta;
        private Label lblStocktakeSummary;
        private string _selectedStocktakeId = null;
        private bool _stocktakePopulating = false;
        private Dictionary<string, object> _currentGdn = null;
        private List<Dictionary<string, object>> _gdnList = new List<Dictionary<string, object>>();
        private List<Dictionary<string, object>> _expectedOutboundItems = new List<Dictionary<string, object>>();
        private HashSet<string> _scannedOutboundSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Dictionary<string, object>> _outboundScannedItems = new List<Dictionary<string, object>>();

        private DataGridView gridReportsBalances;
        private SummaryTile tileTotalStock;
        private SummaryTile tileTotalValue;
        private SummaryTile tileActiveSkus;
        private SummaryTile tileOccupiedBins;
        private HorizontalBarChart chartTopProducts;
        private VerticalBarChart chartRackDensity;
        private string _trendMode = "7d";
        private SoftButton btnTrend7D;
        private SoftButton btnTrend30D;
        private SoftButton btnTrendMonth;
        private StockHealthCard cardStockHealth;
        private Panel panelInvChartView;
        private Panel tableInvContainer;
        private Label tableInvHeader;
        private ScrollPanel scrollReports;
        private ScrollPanel scrollSalesReports;
        private string _invViewMode = "chart";
        private string _invFilterRack = "all";
        private string _invFilterStatus = "all";
        private SoftButton btnInvModeChart;
        private SoftButton btnInvModeTable;
        private SoftButton btnInvStatusAll;
        private SoftButton btnInvStatusInStock;
        private SoftButton btnInvStatusOutStock;
        private List<Dictionary<string, object>> _allBalances = new List<Dictionary<string, object>>();
        private List<Dictionary<string, object>> _allItems = new List<Dictionary<string, object>>();

        private NavItem navSalesReports;
        private Panel configHost;
        private SummaryTile tileSalesRevenue;
        private SummaryTile tileSalesOrders;
        private SummaryTile tileSalesItems;
        private SummaryTile tileSalesAov;
        private VerticalBarChart chartSalesTrend;
        private HorizontalBarChart chartSalesTopProducts;
        private HorizontalBarChart chartSalesByAccount;
        private SoftSelect cmbSalesAccountFilter;
        private bool _salesAccountPopulating;
        private DataGridView gridSalesByAccount;
        private Panel staffSalesContainer;
        private Label staffSalesHeader;
        private DataGridView gridSalesOrders;
        private Panel tableContainer;
        private Label tableHeader;
        private Panel panelChartView;
        private Panel panelBottomChartView;
        private string _salesFilterMode = "all";
        private string _salesViewMode = "chart";
        private DateTimePicker dtpSalesFrom;
        private DateTimePicker dtpSalesTo;
        private SoftButton btnModeChart;
        private SoftButton btnModeTable;
        private SoftButton btnFilterDay;
        private SoftButton btnFilterYesterday;
        private SoftButton btnFilter7Days;
        private SoftButton btnFilterMonth;
        private SoftButton btnFilterYear;
        private SoftButton btnFilterAll;
        private SoftButton btnApplyRange;
        private SoftButton btnToggleFilterMore;
        private Control[] _moreSalesFilterControls;
        private List<Dictionary<string, object>> _allSalesOrders = new List<Dictionary<string, object>>();
        private List<Dictionary<string, object>> _allSalesReturns = new List<Dictionary<string, object>>();
        private List<Dictionary<string, object>> _salesRecentReceipts = new List<Dictionary<string, object>>();
        private List<Dictionary<string, object>> _salesAccountsCache = new List<Dictionary<string, object>>();
        private TodaySalesOverviewCard cardTodaySalesOverview;
        private SalesBluePillBadge badgeSalesNetTotal;
        private SalesTrendSubTabsBar tabsSalesTrendGroup;
        private SoftSelect cmbSalesChartPeriod;
        private SoftSelect cmbSalesTopProductMetric;
        private HorizontalBarChart chartSalesTopCustomers;
        private RecentActivityFeedCard cardSalesRecentActivity;
        private string _salesTrendGroupMode = "day";
        private string _salesTopProductMetric = "revenue";
        private bool _salesPeriodSyncing = false;

        private Image _brandLogo = null;
        private Bitmap _brandLogoBadge = null;
        private int _brandLogoBadgeSize = 0;

        private CustomerDisplayForm _customerDisplay = null;
        private SoftButton btnPosCustomerDisplay = null;
        private bool _customerDisplayCheckoutActive = false;
        private string _customerDisplayScreenDevice = "";


        private Panel _brandPanel;

        public MainForm(Dictionary<string, object> initialAccount = null)
        {
            AppConfig.Load();
            InitializeComponent();
            SetCurrentAccount(initialAccount);
            ApplyLicenseTierUi();
            SetupHardwareListening();
            SwitchTab(AppLicenseManager.Instance.GetDefaultTab());
            StartStatusMonitor();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            WindowState = FormWindowState.Maximized;
            ApplyResponsiveLayout();
            LoadPosCustomers();
            LoadInboundData();
            LoadOutboundData();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            ApplyResponsiveLayout();
            SyncCustomerDisplay();
            AppUpdater.CheckInBackground(this);
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (Visible && AppConfig.CustomerDisplayActive && string.Equals(AppConfig.CustomerDisplayDevice, "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                Screen currentScreen = Screen.FromControl(this);
                if (currentScreen != null && string.Equals(currentScreen.DeviceName, _customerDisplayScreenDevice, StringComparison.OrdinalIgnoreCase))
                {
                    SyncCustomerDisplay();
                }
            }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            SafeInvoke(() =>
            {
                _lastResponsiveTier = -1;
                ApplyResponsiveLayout();
                SyncCustomerDisplay();
            });
        }

        private void SafeInvoke(Action action)
        {
            if (this.IsDisposed) return;
            Action wrapped = () =>
            {
                try
                {
                    if (!this.IsDisposed) action();
                }
                catch
                {
                }
            };

            try
            {
                if (this.InvokeRequired)
                {
                    if (this.IsHandleCreated)
                    {
                        this.BeginInvoke(wrapped);
                    }
                }
                else
                {
                    wrapped();
                }
            }
            catch
            {
            }
        }

        private void OnSyncWarningRaised(string msg)
        {
            SafeInvoke(() =>
            {
                if (!IsDisposed && Visible && !string.IsNullOrEmpty(msg))
                {
                    Notify(msg, true);
                }
            });
        }

        private void StartStatusMonitor()
        {
            LocalDatabase.ExternalDataChanged += OnExternalDataChanged;
            _syncWarningHandler = OnSyncWarningRaised;
            SalesChannelManager.Instance.SyncWarningRaised += _syncWarningHandler;
            statusTimer = new System.Windows.Forms.Timer { Interval = 4000 };
            statusTimer.Tick += (s, e) => PollServer();
            statusTimer.Start();
            PollServer();

            _licenseCheckTimer = new System.Windows.Forms.Timer { Interval = 21600000 };
            _licenseCheckTimer.Tick += (s, e) => CheckAppLicensePeriodic();
            _licenseCheckTimer.Start();
        }

        private bool IsActivePage(Panel panel)
        {
            return panel != null && _activePagePanel == panel;
        }

        private void OnExternalDataChanged()
        {
            SafeInvoke(() =>
            {
                if (!Visible || _currentAccount == null) return;
                LoadCatalogData();
                if (navPos.Active) LoadPosCustomers();
                if (IsActivePage(panelInboundHistory)) LoadInboundHistoryData();
                else if (navInbound.Active) LoadInboundData();
                else if (IsActivePage(panelOutboundHistory)) LoadOutboundHistoryData();
                else if (navOutbound.Active) LoadOutboundData();
                else if (navStocktake.Active) LoadStocktakeData();
                else if (navCustomers.Active) LoadCustomersData();
                else if (navCoupons.Active) LoadCouponsData();
                else if (IsAdmin() && navAccounts.Active) LoadAccountsData();
                else if (IsAdmin() && navReports.Active) LoadReportsData();
                else if (IsAdmin() && navSalesReports.Active) LoadSalesReportsData();
                else if (IsAdmin() && navConfig != null && navConfig.Active) RefreshConfigTombstoneLabel();
            });
        }

        private void PollServer()
        {
            if (_pinging) return;
            _pinging = true;
            SafeThread.Run((state) =>
            {
                try
                {
                    SalesChannelManager.Instance.PollBackgroundSync(false, ApiClient.Instance.IsLocalEndpoint());
                    ApiClient.Instance.Ping();
                }
                catch (Exception ex)
                {
                    RfidManager.LogToFile("[POLL SERVER EX]: " + ex.Message);
                }
                finally
                {
                    _pinging = false;
                }
            });
        }

        private void Notify(string message, bool error = false)
        {
            toast.Notify(this, message, error);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Visible && WindowState == FormWindowState.Normal)
            {
                WindowState = FormWindowState.Maximized;
            }
            ApplyResponsiveLayout();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            LocalDatabase.ExternalDataChanged -= OnExternalDataChanged;
            if (_syncWarningHandler != null)
            {
                SalesChannelManager.Instance.SyncWarningRaised -= _syncWarningHandler;
                _syncWarningHandler = null;
            }
            if (_configRfidTimer != null)
            {
                _configRfidTimer.Stop();
                _configRfidTimer.Dispose();
                _configRfidTimer = null;
            }
            if (_licenseCheckTimer != null)
            {
                _licenseCheckTimer.Stop();
                _licenseCheckTimer.Dispose();
                _licenseCheckTimer = null;
            }
            if (_picConfigQrSample != null && _picConfigQrSample.Image != null)
            {
                _picConfigQrSample.Image.Dispose();
                _picConfigQrSample.Image = null;
            }
            if (statusTimer != null) statusTimer.Stop();
            if (_inboundRenderTimer != null) _inboundRenderTimer.Stop();
            if (_outboundRenderTimer != null) _outboundRenderTimer.Stop();
            RfidManager.Instance.Stop();
            if (_customerDisplay != null)
            {
                if (!_customerDisplay.IsDisposed)
                {
                    _customerDisplay.Close();
                    _customerDisplay.Dispose();
                }
                _customerDisplay = null;
            }
            if (_brandLogoBadge != null)
            {
                _brandLogoBadge.Dispose();
                _brandLogoBadge = null;
            }
            if (_brandLogo != null)
            {
                _brandLogo.Dispose();
                _brandLogo = null;
            }
            base.OnFormClosing(e);
        }
    }
}

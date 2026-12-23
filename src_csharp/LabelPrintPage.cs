using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WmsNative
{
    public class LabelPrintPage : BufferedPanel
    {
        private readonly Action<string, bool> _notify;
        private List<LabelTemplate> _templates;
        private LabelTemplate _currentTemplate;
        private PrintTransportSettings _settings;
        private PrintTableData _tableData;
        private List<PrintDataRow> _filteredRows;
        private List<InboundReceiptOption> _receiptOptions;
        private string _sourceMode = "DB";
        private string _loadedFilePath = "";
        private int _activeScreen = 0;
        private int _dbLoadSeq = 0;
        private bool _updatingUi;

        private SoftButton _btnNavPrint;
        private SoftButton _btnNavDesign;
        private SoftButton _btnNavPrinter;
        private BufferedPanel _bodyHost;
        private Panel _screenPrint;
        private Panel _screenDesign;
        private Panel _screenPrinter;

        private SoftButton _btnModeDb;
        private SoftButton _btnModeFile;
        private SoftButton _btnModeNew;
        private Panel _dbBar;
        private Panel _fileBar;
        private Panel _newTagBar;
        private ComboBox _cbNewPresetItem;
        private TextBox _txtNewSku;
        private TextBox _txtNewName;
        private TextBox _txtNewPrice;
        private TextBox _txtNewUnit;
        private TextBox _txtNewEpcPrefix;
        private NumericUpDown _numNewCount;
        private List<Dictionary<string, object>> _newCatalogCache;
        private long _epcBatchSeed;
        private ComboBox _cbDbSource;
        private ComboBox _cbInboundReceipt;
        private Label _lblFileName;
        private TextBox _txtSearch;
        private Label _lblSelectionStats;
        private DataGridView _grid;
        private ComboBox _cbQuickTemplate;
        private LabelDesignerCanvas _previewCanvas;
        private Label _lblPrinterSummary;
        private SoftButton _btnPrintBatch;

        private ComboBox _cbDesignTemplate;
        private NumericUpDown _numPaperW;
        private NumericUpDown _numPaperH;
        private LabelDesignerCanvas _designCanvas;
        private Panel _elEditorHost;
        private Label _lblNoSelection;
        private Label _lblElKind;
        private TextBox _txtElText;
        private ComboBox _cbInsertField;
        private NumericUpDown _numElX;
        private NumericUpDown _numElY;
        private NumericUpDown _numElW;
        private NumericUpDown _numElH;
        private ComboBox _cbElFontFamily;
        private NumericUpDown _numElFont;
        private CheckBox _chkElBold;
        private CheckBox _chkElItalic;
        private CheckBox _chkElUnderline;
        private CheckBox _chkElWrap;
        private ComboBox _cbElAlign;
        private CheckBox _chkElHri;
        private Button _btnBrowseImg;

        private ComboBox _cbPrintMode;
        private ComboBox _cbPrinterLang;
        private Panel _rowWinPrinter;
        private ComboBox _cbWinPrinter;
        private Panel _rowTcpPrinter;
        private TextBox _txtTcpHost;
        private ComboBox _cbDpi;
        private NumericUpDown _numOffsetY;
        private NumericUpDown _numDarkness;
        private NumericUpDown _numPrintSpeed;
        private Label _lblConnStatus;

        private CheckBox _chkRfidEnabled;
        private TextBox _txtRfidPayload;
        private ComboBox _cbRfidBank;
        private ComboBox _cbRfidEncoding;
        private NumericUpDown _numRfidOffset;
        private NumericUpDown _numRfidRetry;
        private ComboBox _cbRfidError;
        private TextBox _txtRfidPwd;
        private CheckBox _chkRfidLock;

        public LabelPrintPage(Action<string, bool> notifyCallback)
        {
            _notify = notifyCallback;
            _templates = new List<LabelTemplate>();
            _filteredRows = new List<PrintDataRow>();
            _receiptOptions = new List<InboundReceiptOption>();
            _tableData = new PrintTableData();

            Dock = DockStyle.Fill;
            BackColor = Theme.Ground;

            BuildUi();
            LoadInitialState();
        }

        public void RefreshActiveData()
        {
            if (_sourceMode == "DB")
            {
                LoadDbSourceData();
            }
        }

        private void BuildUi()
        {
            var root = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                ColumnCount = 1,
                RowCount = 2
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 60f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var headerBar = new BufferedPanel { Dock = DockStyle.Fill, BackColor = Theme.Ground, Padding = new Padding(0, 0, 0, 10) };
            var lblTitle = new Label
            {
                Text = "In tem & Mã vạch",
                UseMnemonic = false,
                Font = Theme.Title,
                ForeColor = Theme.Ink,
                AutoSize = true,
                Location = new Point(0, 10)
            };

            var navBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.Ground,
                Padding = new Padding(0, 6, 0, 0)
            };
            _btnNavPrint = new SoftButton("1. Dữ liệu & In", ButtonKind.Primary, "printer") { Width = 160, Height = 38 };
            _btnNavDesign = new SoftButton("2. Thiết kế mẫu tem", ButtonKind.Secondary, "tag") { Width = 192, Height = 38, Margin = new Padding(8, 0, 0, 0) };
            _btnNavPrinter = new SoftButton("3. Máy in & RFID", ButtonKind.Secondary, "sliders") { Width = 176, Height = 38, Margin = new Padding(8, 0, 0, 0) };

            _btnNavPrint.Click += delegate { SwitchScreen(0); };
            _btnNavDesign.Click += delegate { SwitchScreen(1); };
            _btnNavPrinter.Click += delegate { SwitchScreen(2); };

            navBar.Controls.Add(_btnNavPrint);
            navBar.Controls.Add(_btnNavDesign);
            navBar.Controls.Add(_btnNavPrinter);

            headerBar.Controls.Add(navBar);
            headerBar.Controls.Add(lblTitle);

            _bodyHost = new BufferedPanel { Dock = DockStyle.Fill, BackColor = Theme.Ground };
            _screenPrint = BuildPrintScreen();
            _screenDesign = BuildDesignScreen();
            _screenPrinter = BuildPrinterScreen();

            _screenDesign.Visible = false;
            _screenPrinter.Visible = false;

            _bodyHost.Controls.Add(_screenPrinter);
            _bodyHost.Controls.Add(_screenDesign);
            _bodyHost.Controls.Add(_screenPrint);

            root.Controls.Add(headerBar, 0, 0);
            root.Controls.Add(_bodyHost, 0, 1);
            Controls.Add(root);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private void SwitchScreen(int index)
        {
            if (_activeScreen == index && ((index == 0 && _screenPrint.Visible) || (index == 1 && _screenDesign.Visible) || (index == 2 && _screenPrinter.Visible)))
            {
                return;
            }
            _activeScreen = index;

            _btnNavPrint.Kind = index == 0 ? ButtonKind.Primary : ButtonKind.Secondary;
            _btnNavDesign.Kind = index == 1 ? ButtonKind.Primary : ButtonKind.Secondary;
            _btnNavPrinter.Kind = index == 2 ? ButtonKind.Primary : ButtonKind.Secondary;

            bool frozen = Ui.BeginFreezeRedraw(_bodyHost);
            _bodyHost.SuspendLayout();
            try
            {
                _screenPrint.Visible = index == 0;
                _screenDesign.Visible = index == 1;
                _screenPrinter.Visible = index == 2;

                if (index == 0)
                {
                    _screenPrint.BringToFront();
                    UpdatePrinterSummary();
                    _previewCanvas.RefreshCanvas();
                }
                else if (index == 1)
                {
                    _screenDesign.BringToFront();
                    _designCanvas.RefreshCanvas();
                }
                else
                {
                    _screenPrinter.BringToFront();
                }
            }
            finally
            {
                _bodyHost.ResumeLayout(true);
                Ui.EndFreezeRedraw(_bodyHost, frozen);
            }
        }

        private Panel BuildPrintScreen()
        {
            var page = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                ColumnCount = 2,
                RowCount = 1
            };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65f));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35f));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var leftCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 14), Margin = new Padding(0, 0, 12, 0) };
            var leftLayout = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Surface,
                ColumnCount = 1,
                RowCount = 4
            };
            leftLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var modeRow = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
            var modeFlow = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(0, 5, 0, 5) };
            _btnModeDb = new SoftButton("In theo DB", ButtonKind.Primary, null) { Width = 112, Height = 34, Margin = new Padding(0, 0, 6, 0) };
            _btnModeFile = new SoftButton("In theo File", ButtonKind.Secondary, null) { Width = 114, Height = 34, Margin = new Padding(0, 0, 6, 0) };
            _btnModeNew = new SoftButton("In tem mới", ButtonKind.Secondary, "plus") { Width = 136, Height = 34, Margin = new Padding(0) };
            _btnModeDb.Click += delegate { SetSourceMode("DB"); };
            _btnModeFile.Click += delegate { SetSourceMode("FILE"); };
            _btnModeNew.Click += delegate { SetSourceMode("NEW"); };
            modeFlow.Controls.Add(_btnModeDb);
            modeFlow.Controls.Add(_btnModeFile);
            modeFlow.Controls.Add(_btnModeNew);

            _lblSelectionStats = new Label
            {
                Text = "Đã chọn: 0 dòng (0 tem)",
                Font = Theme.BodyStrong,
                ForeColor = Theme.Accent,
                Dock = DockStyle.Right,
                Width = 220,
                TextAlign = ContentAlignment.MiddleRight
            };
            modeRow.Controls.Add(_lblSelectionStats);
            modeRow.Controls.Add(modeFlow);

            var sourceHost = new Panel { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Surface, Padding = new Padding(0, 4, 0, 6) };

            _dbBar = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Theme.Surface };
            var lblDb = new Label { Text = "Nguồn DB:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, 7), AutoSize = true };
            _cbDbSource = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(74, 3), Width = 250 };
            _cbDbSource.Items.AddRange(new object[] { "Danh mục sản phẩm", "Tài sản / RFID EPC", "Phiếu nhập kho" });
            _cbDbSource.SelectedIndex = 0;
            _cbDbSource.SelectedIndexChanged += delegate { OnDbSourceChanged(); };

            var btnReloadDb = MakeToolBtn("Tải lại", 72);
            btnReloadDb.Location = new Point(332, 3);
            btnReloadDb.Click += delegate { LoadDbSourceData(); };

            _cbInboundReceipt = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(74, 36), Width = 330, Visible = false };
            _cbInboundReceipt.SelectedIndexChanged += delegate { OnInboundReceiptChanged(); };

            _dbBar.Controls.AddRange(new Control[] { lblDb, _cbDbSource, btnReloadDb, _cbInboundReceipt });

            _fileBar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Theme.Surface, Visible = false };
            var btnPickFile = new SoftButton("Chọn file CSV / Excel", ButtonKind.Secondary, "excel") { Location = new Point(0, 4), Width = 196, Height = 32 };
            btnPickFile.Click += delegate { BrowseDataFile(); };
            _lblFileName = new Label { Text = "Chưa chọn tệp dữ liệu", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(208, 12), AutoSize = true };
            _fileBar.Controls.Add(btnPickFile);
            _fileBar.Controls.Add(_lblFileName);

            _newTagBar = new Panel { Dock = DockStyle.Top, Height = 118, BackColor = Theme.Surface, Visible = false };
            var lblPickProd = new Label { Text = "Chọn SP:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, 8), AutoSize = true };
            _cbNewPresetItem = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(64, 4), Width = 236 };
            _cbNewPresetItem.SelectedIndexChanged += delegate { OnNewTagPresetItemChanged(); };

            var lblPrefix = new Label { Text = "Tiền tố EPC:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(312, 8), AutoSize = true };
            _txtNewEpcPrefix = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Location = new Point(392, 4), Width = 88, Text = "E280", MaxLength = 12 };

            var lblQtyNew = new Label { Text = "SL tem:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(492, 8), AutoSize = true };
            _numNewCount = new NumericUpDown { Minimum = 1, Maximum = 500, Value = 5, Width = 68, Location = new Point(544, 4), Font = Theme.Body };

            var lblNSku = new Label { Text = "SKU:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, 46), AutoSize = true };
            _txtNewSku = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Location = new Point(64, 42), Width = 136 };

            var lblNName = new Label { Text = "Tên SP:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(212, 46), AutoSize = true };
            _txtNewName = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Location = new Point(264, 42), Width = 216 };

            var lblNPrice = new Label { Text = "Giá:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(492, 46), AutoSize = true };
            _txtNewPrice = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Location = new Point(526, 42), Width = 86, Text = "0" };

            var lblNUnit = new Label { Text = "ĐVT:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, 84), AutoSize = true };
            _txtNewUnit = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Location = new Point(64, 80), Width = 88, Text = "Cái" };

            var btnGenNew = new SoftButton("Sinh danh sách tem", ButtonKind.Primary, "plus") { Location = new Point(164, 77), Width = 190, Height = 32 };
            btnGenNew.Click += delegate { GenerateNewTagRows(); };

            var btnClearNew = new SoftButton("Xóa DS", ButtonKind.Secondary, null) { Location = new Point(364, 77), Width = 84, Height = 32 };
            btnClearNew.Click += delegate { ClearNewTagRows(); };

            _newTagBar.Controls.AddRange(new Control[]
            {
                lblPickProd, _cbNewPresetItem, lblPrefix, _txtNewEpcPrefix, lblQtyNew, _numNewCount,
                lblNSku, _txtNewSku, lblNName, _txtNewName, lblNPrice, _txtNewPrice,
                lblNUnit, _txtNewUnit, btnGenNew, btnClearNew
            });

            sourceHost.Controls.Add(_newTagBar);
            sourceHost.Controls.Add(_fileBar);
            sourceHost.Controls.Add(_dbBar);

            var filterRow = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(0, 4, 0, 4) };
            var lblFind = new Label { Text = "Tìm:", Dock = DockStyle.Left, Width = 36, Font = Theme.Caption, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft };
            _txtSearch = new TextBox { Dock = DockStyle.Fill, Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle };
            _txtSearch.TextChanged += delegate { ApplySearchFilter(); };

            var selBtns = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 178, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Theme.Surface };
            var btnNone = MakeToolBtn("Bỏ chọn", 74);
            var btnAll = MakeToolBtn("Chọn tất cả", 88);
            btnAll.Click += delegate { SetAllRowsSelected(true); };
            btnNone.Click += delegate { SetAllRowsSelected(false); };
            selBtns.Controls.Add(btnNone);
            selBtns.Controls.Add(btnAll);

            filterRow.Controls.Add(_txtSearch);
            filterRow.Controls.Add(lblFind);
            filterRow.Controls.Add(selBtns);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Theme.Surface,
                BorderStyle = BorderStyle.FixedSingle,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                EnableHeadersVisualStyles = false,
                GridColor = Theme.Hairline
            };
            _grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Ground;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Ink;
            _grid.ColumnHeadersDefaultCellStyle.Font = Theme.Caption;
            _grid.DefaultCellStyle.Font = Theme.Body;
            _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(255, 243, 232);
            _grid.DefaultCellStyle.SelectionForeColor = Theme.Ink;
            _grid.RowTemplate.Height = 30;
            _grid.CurrentCellDirtyStateChanged += delegate
            {
                if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell)
                    _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellValueChanged += OnGridCellValueChanged;
            _grid.SelectionChanged += delegate { UpdatePreviewFromSelectedGridRow(); };

            leftLayout.Controls.Add(modeRow, 0, 0);
            leftLayout.Controls.Add(sourceHost, 0, 1);
            leftLayout.Controls.Add(filterRow, 0, 2);
            leftLayout.Controls.Add(_grid, 0, 3);
            leftCard.Controls.Add(leftLayout);

            var rightCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 14), Margin = new Padding(0) };
            var rightLayout = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Surface,
                ColumnCount = 1,
                RowCount = 4
            };
            rightLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58f));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96f));

            var tplPickRow = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
            var lblTpl = new Label { Text = "Mẫu tem:", Font = Theme.Caption, ForeColor = Theme.Muted, Dock = DockStyle.Left, Width = 64, TextAlign = ContentAlignment.MiddleLeft };
            _cbQuickTemplate = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Dock = DockStyle.Fill };
            _cbQuickTemplate.SelectedIndexChanged += delegate { OnTemplateSelected(_cbQuickTemplate); };
            var btnGoDesign = MakeToolBtn("Sửa mẫu", 74);
            btnGoDesign.Dock = DockStyle.Right;
            btnGoDesign.Click += delegate { SwitchScreen(1); };
            tplPickRow.Controls.Add(_cbQuickTemplate);
            tplPickRow.Controls.Add(lblTpl);
            tplPickRow.Controls.Add(btnGoDesign);

            _previewCanvas = new LabelDesignerCanvas { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 6) };

            var summaryBox = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Ground, Padding = new Padding(10, 6, 10, 6), Margin = new Padding(0, 4, 0, 8) };
            _lblPrinterSummary = new Label
            {
                Text = "Máy in: chưa cấu hình",
                Font = Theme.Caption,
                ForeColor = Theme.Ink,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var btnGoPrinter = MakeToolBtn("Cấu hình", 76);
            btnGoPrinter.Dock = DockStyle.Right;
            btnGoPrinter.Click += delegate { SwitchScreen(2); };
            summaryBox.Controls.Add(_lblPrinterSummary);
            summaryBox.Controls.Add(btnGoPrinter);

            var printActions = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Surface,
                ColumnCount = 2,
                RowCount = 2
            };
            printActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            printActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            printActions.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));
            printActions.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            _btnPrintBatch = new SoftButton("In hàng loạt", ButtonKind.Primary, "printer") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
            var btnTestPrint = new SoftButton("In thử 1 tem", ButtonKind.Secondary, null) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0) };
            var btnPreviewZpl = new SoftButton("Xem mã ZPL", ButtonKind.Secondary, null) { Dock = DockStyle.Fill, Margin = new Padding(6, 0, 0, 0) };

            _btnPrintBatch.Click += delegate { ExecutePrint(false); };
            btnTestPrint.Click += delegate { ExecutePrint(true); };
            btnPreviewZpl.Click += delegate { ShowZplPreviewDialog(); };

            printActions.Controls.Add(_btnPrintBatch, 0, 0);
            printActions.SetColumnSpan(_btnPrintBatch, 2);
            printActions.Controls.Add(btnTestPrint, 0, 1);
            printActions.Controls.Add(btnPreviewZpl, 1, 1);

            rightLayout.Controls.Add(tplPickRow, 0, 0);
            rightLayout.Controls.Add(_previewCanvas, 0, 1);
            rightLayout.Controls.Add(summaryBox, 0, 2);
            rightLayout.Controls.Add(printActions, 0, 3);
            rightCard.Controls.Add(rightLayout);

            page.Controls.Add(leftCard, 0, 0);
            page.Controls.Add(rightCard, 1, 0);
            return page;
        }

        private Panel BuildDesignScreen()
        {
            var page = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                ColumnCount = 2,
                RowCount = 1
            };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70f));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30f));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var canvasCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 14), Margin = new Padding(0, 0, 12, 0) };
            var canvasLayout = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Surface,
                ColumnCount = 1,
                RowCount = 3
            };
            canvasLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            canvasLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            canvasLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
            canvasLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var tplRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = Theme.Surface, Padding = new Padding(0, 0, 0, 4) };
            var lblTpl = new Label { Text = "Mẫu tem:", Font = Theme.Caption, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 7, 6, 0) };
            _cbDesignTemplate = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Width = 200, Margin = new Padding(0, 3, 8, 0) };
            _cbDesignTemplate.SelectedIndexChanged += delegate { OnTemplateSelected(_cbDesignTemplate); };

            var btnSave = MakeToolBtn("Lưu mẫu", 74);
            var btnSaveAs = MakeToolBtn("Lưu thành mới", 102);
            var btnImportTpl = MakeToolBtn("Nhập mẫu", 82);
            var btnExportTpl = MakeToolBtn("Xuất mẫu", 82);
            var btnDel = MakeToolBtn("Xóa mẫu", 72);
            btnSave.Click += delegate { SaveCurrentTemplate(false); };
            btnSaveAs.Click += delegate { SaveCurrentTemplate(true); };
            btnImportTpl.Click += delegate { ImportTemplateDialog(); };
            btnExportTpl.Click += delegate { ExportCurrentTemplateDialog(); };
            btnDel.Click += delegate { DeleteCurrentTemplate(); };

            var lblW = new Label { Text = "Rộng (mm):", Font = Theme.Caption, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(12, 7, 4, 0) };
            _numPaperW = new NumericUpDown { Minimum = 15, Maximum = 200, DecimalPlaces = 1, Increment = 1, Value = 50, Width = 62, Font = Theme.Caption, Margin = new Padding(0, 4, 8, 0) };
            var lblH = new Label { Text = "Cao (mm):", Font = Theme.Caption, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 7, 4, 0) };
            _numPaperH = new NumericUpDown { Minimum = 10, Maximum = 200, DecimalPlaces = 1, Increment = 1, Value = 30, Width = 62, Font = Theme.Caption, Margin = new Padding(0, 4, 0, 0) };
            _numPaperW.ValueChanged += delegate { OnPaperSizeChanged(); };
            _numPaperH.ValueChanged += delegate { OnPaperSizeChanged(); };

            tplRow.Controls.AddRange(new Control[] { lblTpl, _cbDesignTemplate, btnSave, btnSaveAs, btnImportTpl, btnExportTpl, btnDel, lblW, _numPaperW, lblH, _numPaperH });

            var addRow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(0, 2, 0, 2) };
            var btnAddText = MakeToolBtn("+ Chữ", 72);
            var btnAddBar = MakeToolBtn("+ Mã vạch", 92);
            var btnAddQr = MakeToolBtn("+ QR Code", 88);
            var btnAddImg = MakeToolBtn("+ Logo / Ảnh", 100);
            var btnAddRect = MakeToolBtn("+ Khung", 76);
            var btnAddLine = MakeToolBtn("+ Đường kẻ", 92);
            var btnDelEl = MakeToolBtn("Xóa đối tượng", 106);
            btnDelEl.ForeColor = Color.FromArgb(185, 28, 28);

            btnAddText.Click += delegate { AddElement("Text"); };
            btnAddBar.Click += delegate { AddElement("Barcode"); };
            btnAddQr.Click += delegate { AddElement("QrCode"); };
            btnAddImg.Click += delegate { AddElement("Image"); };
            btnAddRect.Click += delegate { AddElement("Rect"); };
            btnAddLine.Click += delegate { AddElement("Line"); };
            btnDelEl.Click += delegate { DeleteSelectedElement(); };

            addRow.Controls.AddRange(new Control[] { btnAddText, btnAddBar, btnAddQr, btnAddImg, btnAddRect, btnAddLine, btnDelEl });

            _designCanvas = new LabelDesignerCanvas { Dock = DockStyle.Fill };
            _designCanvas.SelectedElementChanged += delegate { LoadSelectedElementToInspector(); };
            _designCanvas.TemplateChanged += delegate { LoadSelectedElementToInspector(); if (_activeScreen == 0) _previewCanvas.RefreshCanvas(); };

            canvasLayout.Controls.Add(tplRow, 0, 0);
            canvasLayout.Controls.Add(addRow, 0, 1);
            canvasLayout.Controls.Add(_designCanvas, 0, 2);
            canvasCard.Controls.Add(canvasLayout);

            var propCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 14), Margin = new Padding(0) };
            var propTitle = new Label { Text = "Thuộc tính đối tượng", Font = Theme.Heading, ForeColor = Theme.Ink, Dock = DockStyle.Top, Height = 32 };
            var propScroll = new BufferedPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };

            _lblNoSelection = new Label
            {
                Text = "Nhấp vào một đối tượng trên tem để chỉnh sửa nội dung, vị trí, cỡ chữ hoặc chèn biến {{cột}} từ DB / File.",
                Font = Theme.Body,
                ForeColor = Theme.Muted,
                Dock = DockStyle.Top,
                Height = 80,
                Padding = new Padding(0, 12, 0, 0)
            };

            _elEditorHost = new BufferedPanel { Dock = DockStyle.Top, Height = 530, BackColor = Theme.Surface, Visible = false };
            int y = 6;

            _lblElKind = new Label { Text = "Đối tượng: Text", Font = Theme.BodyStrong, ForeColor = Theme.Accent, Location = new Point(0, y), AutoSize = true };
            y += 28;

            var lblTxt = new Label { Text = "Nội dung / Biến {{cột}}:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, y), AutoSize = true };
            y += 20;
            _txtElText = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Location = new Point(0, y), Width = 280, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _txtElText.TextChanged += delegate { ApplyInspectorToElement(); };
            y += 30;

            _cbInsertField = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(0, y), Width = 200, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var btnInsert = MakeToolBtn("Chèn biến", 76);
            btnInsert.Location = new Point(206, y - 1);
            btnInsert.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnInsert.Click += delegate { InsertSelectedFieldToken(); };
            y += 36;

            var lblPos = new Label { Text = "Vị trí & Kích thước (mm):", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, y), AutoSize = true };
            y += 20;
            _numElX = MakeMmNum(0, 200);
            _numElY = MakeMmNum(0, 200);
            _numElW = MakeMmNum(2, 200);
            _numElH = MakeMmNum(2, 200);

            var posGrid = new TableLayoutPanel { Location = new Point(0, y), Width = 280, Height = 60, ColumnCount = 4, RowCount = 2, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            posGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28f));
            posGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            posGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34f));
            posGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            posGrid.Controls.Add(new Label { Text = "X:", Font = Theme.Caption, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 0);
            posGrid.Controls.Add(_numElX, 1, 0);
            posGrid.Controls.Add(new Label { Text = "Y:", Font = Theme.Caption, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 2, 0);
            posGrid.Controls.Add(_numElY, 3, 0);
            posGrid.Controls.Add(new Label { Text = "R:", Font = Theme.Caption, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 1);
            posGrid.Controls.Add(_numElW, 1, 1);
            posGrid.Controls.Add(new Label { Text = "C:", Font = Theme.Caption, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 2, 1);
            posGrid.Controls.Add(_numElH, 3, 1);
            y += 68;

            var lblFontFam = new Label { Text = "Font chữ:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, y), AutoSize = true };
            y += 20;
            _cbElFontFamily = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(0, y), Width = 280, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            PopulateFontFamilyDropdown();
            y += 32;

            var lblFont = new Label { Text = "Cỡ chữ (pt):", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, y + 3), AutoSize = true };
            _numElFont = new NumericUpDown { Minimum = 4, Maximum = 72, DecimalPlaces = 1, Increment = 0.5M, Value = 8.5M, Width = 70, Location = new Point(82, y), Font = Theme.Body };
            var lblAlign = new Label { Text = "Căn lề:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(160, y + 3), AutoSize = true };
            _cbElAlign = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(208, y), Width = 72, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _cbElAlign.Items.AddRange(new object[] { "Left", "Center", "Right" });
            y += 34;

            _chkElBold = new CheckBox { Text = "In đậm", Font = Theme.Body, Location = new Point(0, y), AutoSize = true };
            _chkElItalic = new CheckBox { Text = "In nghiêng", Font = Theme.Body, Location = new Point(84, y), AutoSize = true };
            _chkElUnderline = new CheckBox { Text = "Gạch chân", Font = Theme.Body, Location = new Point(182, y), AutoSize = true };
            y += 28;

            _chkElWrap = new CheckBox { Text = "Tự xuống dòng khi chữ dài", Font = Theme.Body, Location = new Point(0, y), AutoSize = true };
            y += 30;

            _chkElHri = new CheckBox { Text = "Hiện chữ dưới mã vạch", Font = Theme.Body, Location = new Point(0, y), AutoSize = true };
            y += 32;

            _btnBrowseImg = MakeToolBtn("Chọn tệp ảnh / Logo...", 170);
            _btnBrowseImg.Location = new Point(0, y);
            _btnBrowseImg.Click += delegate { BrowseElementImage(); };

            _numElX.ValueChanged += delegate { ApplyInspectorToElement(); };
            _numElY.ValueChanged += delegate { ApplyInspectorToElement(); };
            _numElW.ValueChanged += delegate { ApplyInspectorToElement(); };
            _numElH.ValueChanged += delegate { ApplyInspectorToElement(); };
            _cbElFontFamily.SelectedIndexChanged += delegate { ApplyInspectorToElement(); };
            _numElFont.ValueChanged += delegate { ApplyInspectorToElement(); };
            _chkElBold.CheckedChanged += delegate { ApplyInspectorToElement(); };
            _chkElItalic.CheckedChanged += delegate { ApplyInspectorToElement(); };
            _chkElUnderline.CheckedChanged += delegate { ApplyInspectorToElement(); };
            _chkElWrap.CheckedChanged += delegate { ApplyInspectorToElement(); };
            _cbElAlign.SelectedIndexChanged += delegate { ApplyInspectorToElement(); };
            _chkElHri.CheckedChanged += delegate { ApplyInspectorToElement(); };

            _elEditorHost.Controls.AddRange(new Control[] { _lblElKind, lblTxt, _txtElText, _cbInsertField, btnInsert, lblPos, posGrid, lblFontFam, _cbElFontFamily, lblFont, _numElFont, lblAlign, _cbElAlign, _chkElBold, _chkElItalic, _chkElUnderline, _chkElWrap, _chkElHri, _btnBrowseImg });
            _elEditorHost.SizeChanged += delegate
            {
                int w = Math.Max(200, _elEditorHost.ClientSize.Width - 6);
                _txtElText.Width = w;
                btnInsert.Left = w - btnInsert.Width;
                _cbInsertField.Width = Math.Max(80, btnInsert.Left - 8);
                posGrid.Width = w;
                _cbElFontFamily.Width = w;
                _cbElAlign.Width = Math.Max(66, w - _cbElAlign.Left);
            };

            propScroll.Controls.Add(_elEditorHost);
            propScroll.Controls.Add(_lblNoSelection);
            propCard.Controls.Add(propScroll);
            propCard.Controls.Add(propTitle);

            page.Controls.Add(canvasCard, 0, 0);
            page.Controls.Add(propCard, 1, 0);
            return page;
        }

        private Panel BuildPrinterScreen()
        {
            var page = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Ground,
                ColumnCount = 2,
                RowCount = 1
            };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var prnCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 18), Margin = new Padding(0, 0, 12, 0) };
            var prnScroll = new BufferedPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };
            var prnInner = new BufferedPanel { Dock = DockStyle.Top, Height = 520, BackColor = Theme.Surface };
            int y = 0;

            var lblPrnTitle = new Label { Text = "Kết nối máy in", UseMnemonic = false, Font = Theme.Heading, ForeColor = Theme.Ink, Location = new Point(0, y), AutoSize = true };
            y += 38;

            var lblMode = new Label { Text = "Chế độ máy in:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, y), AutoSize = true };
            y += 20;
            _cbPrintMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(0, y), Width = 380, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _cbPrintMode.Items.AddRange(new object[] { "Windows Driver", "In RAW USB", "In Mạng TCP" });
            _cbPrintMode.SelectedIndexChanged += delegate { OnPrintModeChanged(); };
            y += 36;

            var lblLang = new Label { Text = "Dòng máy in / Ngôn ngữ lệnh:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, y), AutoSize = true };
            y += 20;
            _cbPrinterLang = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(0, y), Width = 380, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _cbPrinterLang.Items.AddRange(new object[]
            {
                "Zebra / ZPL (ZT411, ZD, RFID)",
                "POSTEK / PPL (T300s, GX3r, ZR)",
                "Godex / EZPL (GX420i Pro, G500)",
                "TSC / Xprinter / TSPL"
            });
            _cbPrinterLang.SelectedIndex = 0;
            _cbPrinterLang.SelectedIndexChanged += delegate { SavePrinterSettings(); };
            y += 36;

            _rowWinPrinter = new Panel { Location = new Point(0, y), Width = 380, Height = 56, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var lblWinP = new Label { Text = "Máy in Windows:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, 0), AutoSize = true };
            _cbWinPrinter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(0, 20), Width = 290, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _cbWinPrinter.SelectedIndexChanged += delegate { SavePrinterSettings(); };
            var btnRefPrn = MakeToolBtn("Làm mới", 80);
            btnRefPrn.Location = new Point(298, 19);
            btnRefPrn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRefPrn.Click += delegate { PopulateInstalledPrinters(); };
            _rowWinPrinter.Controls.AddRange(new Control[] { lblWinP, _cbWinPrinter, btnRefPrn });

            _rowTcpPrinter = new Panel { Location = new Point(0, y), Width = 380, Height = 56, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Visible = false };
            var lblTcp = new Label { Text = "Địa chỉ IP máy in:", UseMnemonic = false, Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, 0), AutoSize = true };
            _txtTcpHost = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Location = new Point(0, 20), Width = 380, Text = "192.168.1.100", Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _txtTcpHost.TextChanged += delegate { SavePrinterSettings(); };
            _rowTcpPrinter.Controls.AddRange(new Control[] { lblTcp, _txtTcpHost });
            y += 62;

            var lblDpi = new Label { Text = "Độ phân giải:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, y + 4), AutoSize = true };
            _cbDpi = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(124, y), Width = 86 };
            _cbDpi.Items.AddRange(new object[] { "203", "300", "600" });
            _cbDpi.SelectedIndex = 0;
            _cbDpi.SelectedIndexChanged += delegate { SavePrinterSettings(); };

            var lblOffY = new Label { Text = "Lệch dọc:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(228, y + 4), AutoSize = true };
            _numOffsetY = new NumericUpDown { Minimum = -20, Maximum = 20, DecimalPlaces = 1, Increment = 0.5M, Value = 0, Width = 76, Location = new Point(326, y), Font = Theme.Body };
            _numOffsetY.ValueChanged += delegate { SavePrinterSettings(); };
            y += 38;

            var lblDark = new Label { Text = "Độ đậm mực:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, y + 4), AutoSize = true };
            _numDarkness = new NumericUpDown { Minimum = 1, Maximum = 30, DecimalPlaces = 0, Increment = 1, Value = 15, Width = 86, Location = new Point(124, y), Font = Theme.Body };
            _numDarkness.ValueChanged += delegate { SavePrinterSettings(); };

            var lblSpeed = new Label { Text = "Tốc độ in:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(228, y + 4), AutoSize = true };
            _numPrintSpeed = new NumericUpDown { Minimum = 1, Maximum = 14, DecimalPlaces = 0, Increment = 1, Value = 4, Width = 76, Location = new Point(326, y), Font = Theme.Body };
            _numPrintSpeed.ValueChanged += delegate { SavePrinterSettings(); };
            y += 46;

            var btnRow = new FlowLayoutPanel { Location = new Point(0, y), Width = 420, Height = 44, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = Theme.Surface, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var btnTestConn = new SoftButton("Kết nối", ButtonKind.Primary, null) { Width = 140, Height = 36, Margin = new Padding(0, 0, 8, 8) };
            btnTestConn.Click += delegate { RunTestConnection(); };
            var btnCalib = new SoftButton("Calibration", ButtonKind.Secondary, null) { Width = 140, Height = 36, Margin = new Padding(0, 0, 8, 8) };
            btnCalib.Click += delegate { RunCalibration(); };
            btnRow.Controls.Add(btnTestConn);
            btnRow.Controls.Add(btnCalib);
            y += 50;

            _lblConnStatus = new Label
            {
                Text = "Nhấn 'Kết nối' để kết nối máy in trước khi in.",
                Font = Theme.Body,
                ForeColor = Theme.Muted,
                Location = new Point(0, y),
                Width = 420,
                Height = 48,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            prnInner.Controls.AddRange(new Control[] { lblPrnTitle, lblMode, _cbPrintMode, lblLang, _cbPrinterLang, _rowWinPrinter, _rowTcpPrinter, lblDpi, _cbDpi, lblOffY, _numOffsetY, lblDark, _numDarkness, lblSpeed, _numPrintSpeed, btnRow, _lblConnStatus });
            prnInner.SizeChanged += delegate
            {
                int w = Math.Max(260, prnInner.ClientSize.Width - 6);
                _cbPrintMode.Width = w;
                _cbPrinterLang.Width = w;
                _rowWinPrinter.Width = w;
                _rowTcpPrinter.Width = w;
                btnRow.Width = w;
                _lblConnStatus.Width = w;
            };
            prnScroll.Controls.Add(prnInner);
            prnCard.Controls.Add(prnScroll);

            var rfidCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 18), Margin = new Padding(0) };
            var rfidScroll = new BufferedPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };
            var rfidInner = new BufferedPanel { Dock = DockStyle.Top, Height = 420, BackColor = Theme.Surface };
            int ry = 0;

            var lblRfidTitle = new Label { Text = "Ghi chip RFID", Font = Theme.Heading, ForeColor = Theme.Ink, Location = new Point(0, ry), AutoSize = true };
            ry += 38;

            _chkRfidEnabled = new CheckBox { Text = "Bật ghi chip RFID tự động khi in ZPL", Font = Theme.BodyStrong, ForeColor = Theme.Ink, Location = new Point(0, ry), AutoSize = true };
            _chkRfidEnabled.CheckedChanged += delegate { ApplyRfidUiToTemplate(); };
            ry += 34;

            var lblRfidData = new Label { Text = "Trường dữ liệu RFID:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, ry), AutoSize = true };
            ry += 20;
            _txtRfidPayload = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Location = new Point(0, ry), Width = 380, Text = "{{rfid_epc}}", Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _txtRfidPayload.TextChanged += delegate { ApplyRfidUiToTemplate(); };
            ry += 36;

            var lblBank = new Label { Text = "Memory Bank:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, ry + 4), AutoSize = true };
            _cbRfidBank = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(98, ry), Width = 96 };
            _cbRfidBank.Items.AddRange(new object[] { "EPC", "USER" });
            _cbRfidBank.SelectedIndex = 0;

            var lblEnc = new Label { Text = "Định dạng:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(214, ry + 4), AutoSize = true };
            _cbRfidEncoding = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(288, ry), Width = 96 };
            _cbRfidEncoding.Items.AddRange(new object[] { "HEX", "ASCII" });
            _cbRfidEncoding.SelectedIndex = 0;
            ry += 36;

            var lblOff = new Label { Text = "Word Offset:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, ry + 4), AutoSize = true };
            _numRfidOffset = new NumericUpDown { Minimum = 0, Maximum = 64, Value = 0, Width = 80, Location = new Point(98, ry), Font = Theme.Body };
            var lblRet = new Label { Text = "Thử lại:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(200, ry + 4), AutoSize = true };
            _numRfidRetry = new NumericUpDown { Minimum = 1, Maximum = 10, Value = 3, Width = 80, Location = new Point(296, ry), Font = Theme.Body };
            ry += 36;

            var lblErr = new Label { Text = "Hành động khi lỗi:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, ry + 4), AutoSize = true };
            _cbRfidError = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Theme.Body, Location = new Point(120, ry), Width = 200 };
            _cbRfidError.Items.AddRange(new object[] { "None", "Pause", "ErrorMode" });
            _cbRfidError.SelectedIndex = 0;
            ry += 36;

            var lblPwd = new Label { Text = "Access Password:", Font = Theme.Caption, ForeColor = Theme.Muted, Location = new Point(0, ry), AutoSize = true };
            ry += 20;
            _txtRfidPwd = new TextBox { Font = Theme.Body, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Location = new Point(0, ry), Width = 380, MaxLength = 8, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            ry += 34;

            _chkRfidLock = new CheckBox { Text = "Khóa chip sau khi ghi", Font = Theme.Body, Location = new Point(0, ry), AutoSize = true };

            _cbRfidBank.SelectedIndexChanged += delegate { ApplyRfidUiToTemplate(); };
            _cbRfidEncoding.SelectedIndexChanged += delegate { ApplyRfidUiToTemplate(); };
            _numRfidOffset.ValueChanged += delegate { ApplyRfidUiToTemplate(); };
            _numRfidRetry.ValueChanged += delegate { ApplyRfidUiToTemplate(); };
            _cbRfidError.SelectedIndexChanged += delegate { ApplyRfidUiToTemplate(); };
            _txtRfidPwd.TextChanged += delegate { ApplyRfidUiToTemplate(); };
            _chkRfidLock.CheckedChanged += delegate { ApplyRfidUiToTemplate(); };

            rfidInner.Controls.AddRange(new Control[]
            {
                lblRfidTitle, _chkRfidEnabled, lblRfidData, _txtRfidPayload,
                lblBank, _cbRfidBank, lblEnc, _cbRfidEncoding,
                lblOff, _numRfidOffset, lblRet, _numRfidRetry,
                lblErr, _cbRfidError, lblPwd, _txtRfidPwd, _chkRfidLock
            });
            rfidInner.SizeChanged += delegate
            {
                int w = Math.Max(260, rfidInner.ClientSize.Width - 6);
                _txtRfidPayload.Width = w;
                _txtRfidPwd.Width = w;
            };
            rfidScroll.Controls.Add(rfidInner);
            rfidCard.Controls.Add(rfidScroll);

            page.Controls.Add(prnCard, 0, 0);
            page.Controls.Add(rfidCard, 1, 0);
            return page;
        }

        private void LoadInitialState()
        {
            _updatingUi = true;
            try
            {
                _settings = LabelTemplateStore.LoadSettings();
                PopulateInstalledPrinters();

                if (string.Equals(_settings.Mode, "WindowsRawZpl", StringComparison.OrdinalIgnoreCase)) _cbPrintMode.SelectedIndex = 1;
                else if (string.Equals(_settings.Mode, "TcpZpl", StringComparison.OrdinalIgnoreCase)) _cbPrintMode.SelectedIndex = 2;
                else _cbPrintMode.SelectedIndex = 0;

                string savedLang = (_settings.CommandLanguage ?? "ZPL").Trim().ToUpperInvariant();
                if (savedLang == "PPL") _cbPrinterLang.SelectedIndex = 1;
                else if (savedLang == "EZPL") _cbPrinterLang.SelectedIndex = 2;
                else if (savedLang == "TSPL") _cbPrinterLang.SelectedIndex = 3;
                else _cbPrinterLang.SelectedIndex = 0;

                _txtTcpHost.Text = string.IsNullOrEmpty(_settings.TcpHost) ? "192.168.1.100" : _settings.TcpHost;
                _cbDpi.SelectedItem = _settings.Dpi.ToString(CultureInfo.InvariantCulture);
                if (_cbDpi.SelectedIndex < 0) _cbDpi.SelectedIndex = 0;
                _numOffsetY.Value = (decimal)Math.Max(-20.0, Math.Min(20.0, _settings.VerticalOffsetMm));
                _numDarkness.Value = Math.Max(1, Math.Min(30, _settings.Darkness));
                _numPrintSpeed.Value = Math.Max(1, Math.Min(14, _settings.PrintSpeed));

                _templates = LabelTemplateStore.LoadAllTemplates();
                RefreshTemplateDropdowns(_settings.LastTemplateName);
            }
            finally
            {
                _updatingUi = false;
            }
            OnPrintModeChanged();
            SetSourceMode("DB");
            UpdatePrinterSummary();
        }

        private void PopulateInstalledPrinters()
        {
            string prev = _cbWinPrinter.SelectedItem as string;
            if (string.IsNullOrEmpty(prev) && _settings != null) prev = _settings.PrinterName;
            if (string.IsNullOrEmpty(prev)) prev = PrintTransportService.GetDefaultPrinterName();

            _cbWinPrinter.Items.Clear();
            var list = PrintTransportService.GetInstalledPrinters();
            for (int i = 0; i < list.Count; i++) _cbWinPrinter.Items.Add(list[i]);

            int idx = -1;
            if (!string.IsNullOrEmpty(prev))
            {
                for (int i = 0; i < _cbWinPrinter.Items.Count; i++)
                {
                    if (string.Equals(_cbWinPrinter.Items[i].ToString(), prev, StringComparison.OrdinalIgnoreCase))
                    {
                        idx = i;
                        break;
                    }
                }
            }
            if (idx >= 0) _cbWinPrinter.SelectedIndex = idx;
            else if (_cbWinPrinter.Items.Count > 0) _cbWinPrinter.SelectedIndex = 0;
        }

        private void SetSourceMode(string mode)
        {
            if (mode == "FILE") _sourceMode = "FILE";
            else if (mode == "NEW") _sourceMode = "NEW";
            else _sourceMode = "DB";

            bool isDb = _sourceMode == "DB";
            bool isFile = _sourceMode == "FILE";
            bool isNew = _sourceMode == "NEW";

            _btnModeDb.Kind = isDb ? ButtonKind.Primary : ButtonKind.Secondary;
            _btnModeFile.Kind = isFile ? ButtonKind.Primary : ButtonKind.Secondary;
            _btnModeNew.Kind = isNew ? ButtonKind.Primary : ButtonKind.Secondary;

            _dbBar.Visible = isDb;
            _fileBar.Visible = isFile;
            _newTagBar.Visible = isNew;

            if (isDb)
            {
                LoadDbSourceData();
            }
            else if (isFile)
            {
                if (!string.IsNullOrEmpty(_loadedFilePath) && File.Exists(_loadedFilePath))
                {
                    LoadFileSourceData(_loadedFilePath);
                }
                else
                {
                    _tableData = new PrintTableData();
                    _filteredRows = new List<PrintDataRow>();
                    BindGrid();
                    PopulateFieldDropdown();
                }
            }
            else
            {
                LoadNewTagPresetItems();
                if (_tableData == null || _tableData.SourceTitle != "In tem mới")
                {
                    _tableData = new PrintTableData
                    {
                        SourceTitle = "In tem mới",
                        Columns = new List<string> { "sku", "name", "retail_price", "unit", "rfid_epc" }
                    };
                    _filteredRows = new List<PrintDataRow>();
                    BindGrid();
                    PopulateFieldDropdown();
                }
            }
        }

        private void LoadNewTagPresetItems()
        {
            try
            {
                _newCatalogCache = ApiClient.Instance.GetItems();
                _updatingUi = true;
                try
                {
                    _cbNewPresetItem.Items.Clear();
                    _cbNewPresetItem.Items.Add("-- Nhập thủ công --");
                    for (int i = 0; i < _newCatalogCache.Count; i++)
                    {
                        var it = _newCatalogCache[i];
                        string sku = it.ContainsKey("sku") && it["sku"] != null ? it["sku"].ToString() : "";
                        string name = it.ContainsKey("name") && it["name"] != null ? it["name"].ToString() : "";
                        _cbNewPresetItem.Items.Add(sku + " - " + name);
                    }
                    if (_cbNewPresetItem.Items.Count > 0) _cbNewPresetItem.SelectedIndex = 0;
                }
                finally
                {
                    _updatingUi = false;
                }
            }
            catch
            {
            }
        }

        private void OnNewTagPresetItemChanged()
        {
            if (_updatingUi || _newCatalogCache == null) return;
            int idx = _cbNewPresetItem.SelectedIndex - 1;
            if (idx < 0 || idx >= _newCatalogCache.Count) return;
            var it = _newCatalogCache[idx];
            _txtNewSku.Text = it.ContainsKey("sku") && it["sku"] != null ? it["sku"].ToString() : "";
            _txtNewName.Text = it.ContainsKey("name") && it["name"] != null ? it["name"].ToString() : "";
            _txtNewUnit.Text = it.ContainsKey("unit") && it["unit"] != null && !string.IsNullOrEmpty(it["unit"].ToString()) ? it["unit"].ToString() : "Cái";
            decimal price = 0m;
            if (it.ContainsKey("retail_price") && it["retail_price"] != null)
            {
                decimal.TryParse(Convert.ToString(it["retail_price"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out price);
            }
            _txtNewPrice.Text = Math.Round(price, 0).ToString("#,##0", CultureInfo.InvariantCulture);
        }

        private void GenerateNewTagRows()
        {
            string sku = (_txtNewSku.Text ?? "").Trim();
            string name = (_txtNewName.Text ?? "").Trim();
            string price = (_txtNewPrice.Text ?? "").Trim();
            string unit = (_txtNewUnit.Text ?? "").Trim();
            if (string.IsNullOrEmpty(unit)) unit = "Cái";
            if (string.IsNullOrEmpty(sku) && string.IsNullOrEmpty(name))
            {
                Notify("Vui lòng nhập ít nhất Mã SKU hoặc Tên sản phẩm.", true);
                return;
            }
            if (string.IsNullOrEmpty(sku)) sku = "SKU-NEW";
            if (string.IsNullOrEmpty(name)) name = sku;

            int count = (int)_numNewCount.Value;
            string prefix = NormalizeHexPrefix(_txtNewEpcPrefix.Text);
            if (_tableData == null || _tableData.SourceTitle != "In tem mới")
            {
                _tableData = new PrintTableData
                {
                    SourceTitle = "In tem mới",
                    Columns = new List<string> { "sku", "name", "retail_price", "unit", "rfid_epc" }
                };
            }

            long ts = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
            if (ts <= _epcBatchSeed) ts = _epcBatchSeed + 1;
            _epcBatchSeed = ts;

            for (int i = 0; i < count; i++)
            {
                string epc = BuildAutoEpc24(prefix, ts, i + 1);
                var row = new PrintDataRow { Selected = true, Copies = 1 };
                row.Values["sku"] = sku;
                row.Values["barcode"] = sku;
                row.Values["name"] = name;
                row.Values["retail_price"] = string.IsNullOrEmpty(price) ? "0" : price;
                row.Values["unit"] = unit;
                row.Values["rfid_epc"] = epc;
                _tableData.Rows.Add(row);
            }

            PopulateFieldDropdown();
            ApplySearchFilter();
            Notify("Đã sinh " + count + " tem mới với mã EPC 24-HEX duy nhất.", false);
        }

        private void ClearNewTagRows()
        {
            _tableData = new PrintTableData
            {
                SourceTitle = "In tem mới",
                Columns = new List<string> { "sku", "name", "retail_price", "unit", "rfid_epc" }
            };
            ApplySearchFilter();
        }

        private static string NormalizeHexPrefix(string raw)
        {
            var sb = new System.Text.StringBuilder();
            string s = (raw ?? "").Trim().ToUpperInvariant();
            for (int i = 0; i < s.Length && sb.Length < 12; i++)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F')) sb.Append(c);
            }
            return sb.Length >= 2 ? sb.ToString() : "E280";
        }

        private static string BuildAutoEpc24(string prefix, long epochMs, int seq)
        {
            string seqPart = RustPrintCore.FormatCounter(4, 0, false, false, seq);
            if (seqPart.Length > 4) seqPart = seqPart.Substring(seqPart.Length - 4);
            string timeHex = (epochMs & 0xFFFFFFFFFFFFL).ToString("X12", CultureInfo.InvariantCulture);
            int bodyBudget = Math.Max(0, 24 - seqPart.Length);
            string body = prefix + timeHex;
            if (body.Length > bodyBudget)
            {
                int takeTime = Math.Max(0, bodyBudget - prefix.Length);
                string trimmedTime = takeTime > 0 ? timeHex.Substring(timeHex.Length - takeTime) : "";
                body = prefix + trimmedTime;
                if (body.Length > bodyBudget) body = body.Substring(0, bodyBudget);
            }
            if (body.Length < bodyBudget)
            {
                body = body.PadRight(bodyBudget, '0');
            }
            return body + seqPart;
        }

        private void OnDbSourceChanged()
        {
            if (_updatingUi) return;
            bool isReceipt = _cbDbSource.SelectedIndex == 2;
            _cbInboundReceipt.Visible = isReceipt;
            _dbBar.Height = isReceipt ? 68 : 34;
            LoadDbSourceData();
        }

        private void OnInboundReceiptChanged()
        {
            if (_updatingUi || _cbDbSource.SelectedIndex != 2) return;
            var opt = _cbInboundReceipt.SelectedItem as InboundReceiptOption;
            _tableData = LabelDataLoader.BuildRowsFromInboundReceipt(opt);
            PopulateFieldDropdown();
            ApplySearchFilter();
        }

        private void LoadDbSourceData()
        {
            int idx = _cbDbSource.SelectedIndex;
            int seq = System.Threading.Interlocked.Increment(ref _dbLoadSeq);
            if (idx == 2)
            {
                _cbInboundReceipt.Visible = true;
                _dbBar.Height = 68;
            }
            else
            {
                _cbInboundReceipt.Visible = false;
                _dbBar.Height = 34;
            }

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    PrintTableData data;
                    List<InboundReceiptOption> receipts = null;
                    if (idx == 0)
                    {
                        data = LabelDataLoader.LoadFromItems();
                    }
                    else if (idx == 1)
                    {
                        data = LabelDataLoader.LoadFromAssets();
                    }
                    else
                    {
                        receipts = LabelDataLoader.LoadInboundReceiptOptions();
                        var opt = receipts.Count > 0 ? receipts[0] : null;
                        data = LabelDataLoader.BuildRowsFromInboundReceipt(opt);
                    }

                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || seq != _dbLoadSeq) return;
                        if (idx == 2 && receipts != null)
                        {
                            _updatingUi = true;
                            try
                            {
                                _receiptOptions = receipts;
                                _cbInboundReceipt.Items.Clear();
                                for (int i = 0; i < _receiptOptions.Count; i++) _cbInboundReceipt.Items.Add(_receiptOptions[i]);
                                if (_cbInboundReceipt.Items.Count > 0) _cbInboundReceipt.SelectedIndex = 0;
                            }
                            finally
                            {
                                _updatingUi = false;
                            }
                        }
                        _tableData = data;
                        PopulateFieldDropdown();
                        ApplySearchFilter();
                    });
                }
                catch (Exception ex)
                {
                    string err = ex.Message;
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || seq != _dbLoadSeq) return;
                        Notify("Lỗi tải dữ liệu DB: " + err, true);
                    });
                }
            });
        }

        private void BrowseDataFile()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Chọn tệp dữ liệu in tem (CSV / Excel)";
                dlg.Filter = "Excel & CSV (*.xlsx;*.csv)|*.xlsx;*.csv|Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    LoadFileSourceData(dlg.FileName);
                }
            }
        }

        private void LoadFileSourceData(string filePath)
        {
            try
            {
                _tableData = LabelDataLoader.LoadFromFile(filePath);
                _loadedFilePath = filePath;
                _lblFileName.Text = Path.GetFileName(filePath) + " (" + _tableData.Rows.Count + " dòng, " + _tableData.Columns.Count + " cột)";
                PopulateFieldDropdown();
                ApplySearchFilter();
                Notify("Đã nạp " + _tableData.Rows.Count + " dòng từ " + Path.GetFileName(filePath), false);
            }
            catch (Exception ex)
            {
                Notify("Không đọc được tệp: " + ex.Message, true);
            }
        }

        private void ApplySearchFilter()
        {
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
            _filteredRows = new List<PrintDataRow>();
            if (_tableData != null && _tableData.Rows != null)
            {
                for (int i = 0; i < _tableData.Rows.Count; i++)
                {
                    var r = _tableData.Rows[i];
                    if (string.IsNullOrEmpty(q))
                    {
                        _filteredRows.Add(r);
                        continue;
                    }
                    bool matched = false;
                    foreach (var kv in r.Values)
                    {
                        if (!string.IsNullOrEmpty(kv.Value) && kv.Value.ToLowerInvariant().IndexOf(q) >= 0)
                        {
                            matched = true;
                            break;
                        }
                    }
                    if (matched) _filteredRows.Add(r);
                }
            }
            BindGrid();
        }

        private void BindGrid()
        {
            _updatingUi = true;
            try
            {
                _grid.SuspendLayout();
                _grid.Rows.Clear();
                _grid.Columns.Clear();

                _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "__sel", HeaderText = "In", Width = 38, ReadOnly = false });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "__qty", HeaderText = "SL", Width = 46, ReadOnly = false });

                if (_tableData != null && _tableData.Columns != null)
                {
                    for (int c = 0; c < _tableData.Columns.Count; c++)
                    {
                        _grid.Columns.Add(new DataGridViewTextBoxColumn
                        {
                            Name = "col_" + c,
                            HeaderText = _tableData.Columns[c],
                            ReadOnly = true
                        });
                    }
                }

                for (int i = 0; i < _filteredRows.Count; i++)
                {
                    var r = _filteredRows[i];
                    object[] cells = new object[_grid.Columns.Count];
                    cells[0] = r.Selected;
                    cells[1] = r.Copies.ToString(CultureInfo.InvariantCulture);
                    for (int c = 0; c < _tableData.Columns.Count; c++)
                    {
                        string val;
                        r.Values.TryGetValue(_tableData.Columns[c], out val);
                        cells[c + 2] = val ?? "";
                    }
                    int rowIdx = _grid.Rows.Add(cells);
                    _grid.Rows[rowIdx].Tag = r;
                }
                _grid.ResumeLayout();
            }
            finally
            {
                _updatingUi = false;
            }
            UpdateSelectionStats();
            UpdatePreviewFromSelectedGridRow();
        }

        private void OnGridCellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_updatingUi || e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count) return;
            var row = _grid.Rows[e.RowIndex].Tag as PrintDataRow;
            if (row == null) return;

            if (e.ColumnIndex == 0)
            {
                object v = _grid.Rows[e.RowIndex].Cells[0].Value;
                row.Selected = v is bool && (bool)v;
                UpdateSelectionStats();
            }
            else if (e.ColumnIndex == 1)
            {
                string txt = Convert.ToString(_grid.Rows[e.RowIndex].Cells[1].Value) ?? "1";
                int qty;
                if (!int.TryParse(txt.Trim(), out qty) || qty < 1) qty = 1;
                if (qty > 9999) qty = 9999;
                row.Copies = qty;
                _updatingUi = true;
                _grid.Rows[e.RowIndex].Cells[1].Value = qty.ToString(CultureInfo.InvariantCulture);
                _updatingUi = false;
                UpdateSelectionStats();
            }
        }

        private void SetAllRowsSelected(bool selected)
        {
            _updatingUi = true;
            try
            {
                for (int i = 0; i < _grid.Rows.Count; i++)
                {
                    var row = _grid.Rows[i].Tag as PrintDataRow;
                    if (row != null) row.Selected = selected;
                    _grid.Rows[i].Cells[0].Value = selected;
                }
            }
            finally
            {
                _updatingUi = false;
            }
            UpdateSelectionStats();
        }

        private void UpdateSelectionStats()
        {
            int rowsCount = 0;
            int totalLabels = 0;
            if (_tableData != null && _tableData.Rows != null)
            {
                for (int i = 0; i < _tableData.Rows.Count; i++)
                {
                    if (_tableData.Rows[i].Selected)
                    {
                        rowsCount++;
                        totalLabels += Math.Max(1, _tableData.Rows[i].Copies);
                    }
                }
            }
            _lblSelectionStats.Text = "Đã chọn: " + rowsCount + " dòng (" + totalLabels + " tem)";
            _btnPrintBatch.Text = totalLabels > 0 ? ("In hàng loạt (" + totalLabels + " tem)") : "In hàng loạt";
            _btnPrintBatch.Invalidate();
        }

        private void UpdatePreviewFromSelectedGridRow()
        {
            Dictionary<string, string> rec = null;
            int idx = 0;
            if (_grid.CurrentRow != null && _grid.CurrentRow.Tag is PrintDataRow)
            {
                rec = ((PrintDataRow)_grid.CurrentRow.Tag).Values;
                idx = _grid.CurrentRow.Index;
            }
            else if (_filteredRows.Count > 0)
            {
                rec = _filteredRows[0].Values;
                idx = 0;
            }
            _previewCanvas.SetPreviewRecord(rec, idx);
            _designCanvas.SetPreviewRecord(rec, idx);
        }

        private void PopulateFieldDropdown()
        {
            _cbInsertField.Items.Clear();
            if (_tableData != null && _tableData.Columns != null)
            {
                for (int i = 0; i < _tableData.Columns.Count; i++)
                {
                    _cbInsertField.Items.Add("{{" + _tableData.Columns[i] + "}}");
                }
            }
            _cbInsertField.Items.Add("{{date}}");
            _cbInsertField.Items.Add("{{time}}");
            _cbInsertField.Items.Add("{{index}}");
            if (_cbInsertField.Items.Count > 0) _cbInsertField.SelectedIndex = 0;
        }

        private void RefreshTemplateDropdowns(string selectName)
        {
            _updatingUi = true;
            try
            {
                _cbQuickTemplate.Items.Clear();
                _cbDesignTemplate.Items.Clear();
                int selectIdx = 0;
                for (int i = 0; i < _templates.Count; i++)
                {
                    _cbQuickTemplate.Items.Add(_templates[i].Name);
                    _cbDesignTemplate.Items.Add(_templates[i].Name);
                    if (!string.IsNullOrEmpty(selectName) && string.Equals(_templates[i].Name, selectName, StringComparison.OrdinalIgnoreCase))
                    {
                        selectIdx = i;
                    }
                }
                if (_templates.Count > 0)
                {
                    _cbQuickTemplate.SelectedIndex = selectIdx;
                    _cbDesignTemplate.SelectedIndex = selectIdx;
                    ApplyTemplateToEditor(_templates[selectIdx]);
                }
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void OnTemplateSelected(ComboBox source)
        {
            if (_updatingUi || source.SelectedIndex < 0 || source.SelectedIndex >= _templates.Count) return;
            int idx = source.SelectedIndex;
            _updatingUi = true;
            try
            {
                if (_cbQuickTemplate.SelectedIndex != idx) _cbQuickTemplate.SelectedIndex = idx;
                if (_cbDesignTemplate.SelectedIndex != idx) _cbDesignTemplate.SelectedIndex = idx;
            }
            finally
            {
                _updatingUi = false;
            }
            ApplyTemplateToEditor(_templates[idx]);
            SavePrinterSettings();
            UpdatePrinterSummary();
        }

        private void ApplyTemplateToEditor(LabelTemplate tpl)
        {
            _currentTemplate = tpl;
            if (_currentTemplate.Rfid == null) _currentTemplate.Rfid = new RfidEncodeConfig();
            _updatingUi = true;
            try
            {
                _numPaperW.Value = (decimal)Math.Max(15.0, Math.Min(200.0, _currentTemplate.WidthMm));
                _numPaperH.Value = (decimal)Math.Max(10.0, Math.Min(200.0, _currentTemplate.HeightMm));

                _chkRfidEnabled.Checked = _currentTemplate.Rfid.Enabled;
                _txtRfidPayload.Text = _currentTemplate.Rfid.PayloadTemplate ?? "{{rfid_epc}}";
                _cbRfidBank.SelectedItem = string.Equals(_currentTemplate.Rfid.MemoryBank, "USER", StringComparison.OrdinalIgnoreCase) ? "USER" : "EPC";
                _cbRfidEncoding.SelectedItem = string.Equals(_currentTemplate.Rfid.PayloadEncoding, "ASCII", StringComparison.OrdinalIgnoreCase) ? "ASCII" : "HEX";
                _numRfidOffset.Value = Math.Max(0, Math.Min(64, _currentTemplate.Rfid.WordOffset));
                _numRfidRetry.Value = Math.Max(1, Math.Min(10, _currentTemplate.Rfid.RetryCount > 0 ? _currentTemplate.Rfid.RetryCount : 3));
                _cbRfidError.SelectedItem = _currentTemplate.Rfid.OnErrorAction ?? "None";
                if (_cbRfidError.SelectedIndex < 0) _cbRfidError.SelectedIndex = 0;
                _txtRfidPwd.Text = _currentTemplate.Rfid.AccessPassword ?? "";
                _chkRfidLock.Checked = _currentTemplate.Rfid.LockAfterWrite;
            }
            finally
            {
                _updatingUi = false;
            }
            _previewCanvas.Template = _currentTemplate;
            _designCanvas.Template = _currentTemplate;
            LoadSelectedElementToInspector();
        }

        private void OnPaperSizeChanged()
        {
            if (_updatingUi || _currentTemplate == null) return;
            _currentTemplate.WidthMm = (double)_numPaperW.Value;
            _currentTemplate.HeightMm = (double)_numPaperH.Value;
            if (_currentTemplate.Elements != null)
            {
                for (int i = 0; i < _currentTemplate.Elements.Count; i++)
                {
                    var el = _currentTemplate.Elements[i];
                    if (el.Width > _currentTemplate.WidthMm) el.Width = Math.Max(3.0, _currentTemplate.WidthMm);
                    if (el.X + el.Width > _currentTemplate.WidthMm) el.X = Math.Max(0.0, _currentTemplate.WidthMm - el.Width);
                    if (el.Height > _currentTemplate.HeightMm) el.Height = Math.Max(2.0, _currentTemplate.HeightMm);
                    if (el.Y + el.Height > _currentTemplate.HeightMm) el.Y = Math.Max(0.0, _currentTemplate.HeightMm - el.Height);
                }
            }
            LoadSelectedElementToInspector();
            _designCanvas.RefreshCanvas();
            if (_activeScreen == 0) _previewCanvas.RefreshCanvas();
        }

        private void AddElement(string kind)
        {
            if (_currentTemplate == null) return;
            var el = new LabelElement { Kind = kind, X = 2.0, Y = 2.0 };
            if (kind == "Text")
            {
                el.Width = Math.Min(40.0, _currentTemplate.WidthMm - 4.0);
                el.Height = 6.0;
                el.Text = _cbInsertField.SelectedItem != null ? _cbInsertField.SelectedItem.ToString() : "Văn bản mới";
                el.FontSize = 8.5f;
            }
            else if (kind == "Barcode")
            {
                el.Width = Math.Min(40.0, _currentTemplate.WidthMm - 4.0);
                el.Height = 11.0;
                el.Text = "{{sku}}";
                el.FontSize = 7.0f;
                el.ShowHri = true;
            }
            else if (kind == "QrCode")
            {
                el.Width = 14.0;
                el.Height = 14.0;
                el.Text = "{{sku}}";
            }
            else if (kind == "Image")
            {
                el.Width = 12.0;
                el.Height = 12.0;
            }
            else if (kind == "Rect")
            {
                el.Width = Math.Min(30.0, _currentTemplate.WidthMm - 4.0);
                el.Height = 12.0;
            }
            else if (kind == "Line")
            {
                el.Width = Math.Min(40.0, _currentTemplate.WidthMm - 4.0);
                el.Height = 2.0;
            }

            _currentTemplate.Elements.Add(el);
            _designCanvas.SelectedElement = el;
            _designCanvas.RefreshCanvas();
            if (_activeScreen == 0) _previewCanvas.RefreshCanvas();
        }

        private void DeleteSelectedElement()
        {
            if (_currentTemplate == null || _designCanvas.SelectedElement == null) return;
            _currentTemplate.Elements.Remove(_designCanvas.SelectedElement);
            _designCanvas.SelectedElement = null;
            _designCanvas.RefreshCanvas();
            if (_activeScreen == 0) _previewCanvas.RefreshCanvas();
        }

        private void PopulateFontFamilyDropdown()
        {
            _cbElFontFamily.Items.Clear();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] priority = new string[] { "Arial", "Segoe UI", "Tahoma", "Times New Roman", "Calibri", "Consolas", "Courier New", "Verdana" };
            for (int i = 0; i < priority.Length; i++)
            {
                if (seen.Add(priority[i])) _cbElFontFamily.Items.Add(priority[i]);
            }
            try
            {
                using (var ifc = new System.Drawing.Text.InstalledFontCollection())
                {
                    for (int i = 0; i < ifc.Families.Length; i++)
                    {
                        string name = ifc.Families[i].Name;
                        if (!string.IsNullOrEmpty(name) && seen.Add(name))
                        {
                            _cbElFontFamily.Items.Add(name);
                        }
                    }
                }
            }
            catch
            {
            }
            if (_cbElFontFamily.Items.Count > 0) _cbElFontFamily.SelectedIndex = 0;
        }

        private void LoadSelectedElementToInspector()
        {
            var el = _designCanvas.SelectedElement;
            _elEditorHost.Visible = el != null;
            _lblNoSelection.Visible = el == null;
            if (el == null) return;

            _updatingUi = true;
            try
            {
                _lblElKind.Text = "Đối tượng: " + el.Kind;
                _txtElText.Text = el.Text ?? "";
                _numElX.Value = (decimal)Math.Max(0.0, Math.Min(200.0, el.X));
                _numElY.Value = (decimal)Math.Max(0.0, Math.Min(200.0, el.Y));
                _numElW.Value = (decimal)Math.Max(2.0, Math.Min(200.0, el.Width));
                _numElH.Value = (decimal)Math.Max(2.0, Math.Min(200.0, el.Height));
                string fam = string.IsNullOrEmpty(el.FontFamily) ? "Arial" : el.FontFamily;
                int famIdx = _cbElFontFamily.FindStringExact(fam);
                if (famIdx < 0)
                {
                    famIdx = _cbElFontFamily.Items.Add(fam);
                }
                _cbElFontFamily.SelectedIndex = famIdx;
                _numElFont.Value = (decimal)Math.Max(4.0f, Math.Min(72.0f, el.FontSize > 0 ? el.FontSize : 8.5f));
                _chkElBold.Checked = el.Bold;
                _chkElItalic.Checked = el.Italic;
                _chkElUnderline.Checked = el.Underline;
                _chkElWrap.Checked = el.WrapText;
                _cbElAlign.SelectedItem = string.IsNullOrEmpty(el.Align) ? "Left" : el.Align;
                if (_cbElAlign.SelectedIndex < 0) _cbElAlign.SelectedIndex = 0;
                _chkElHri.Checked = el.ShowHri;

                bool isText = string.Equals(el.Kind, "Text", StringComparison.OrdinalIgnoreCase);
                bool isBar = string.Equals(el.Kind, "Barcode", StringComparison.OrdinalIgnoreCase);
                bool isImg = string.Equals(el.Kind, "Image", StringComparison.OrdinalIgnoreCase);

                _cbElFontFamily.Enabled = isText || isBar;
                _numElFont.Enabled = isText || isBar;
                _chkElBold.Enabled = isText || isBar;
                _chkElItalic.Enabled = isText || isBar;
                _chkElUnderline.Enabled = isText;
                _chkElWrap.Enabled = isText;
                _cbElAlign.Enabled = isText;
                _chkElHri.Visible = isBar;
                _btnBrowseImg.Visible = isImg;
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void ApplyInspectorToElement()
        {
            if (_updatingUi || _designCanvas.SelectedElement == null) return;
            var el = _designCanvas.SelectedElement;
            el.Text = _txtElText.Text ?? "";
            el.X = (double)_numElX.Value;
            el.Y = (double)_numElY.Value;
            el.Width = (double)_numElW.Value;
            el.Height = (double)_numElH.Value;
            el.FontFamily = _cbElFontFamily.SelectedItem != null ? _cbElFontFamily.SelectedItem.ToString() : "Arial";
            el.FontSize = (float)_numElFont.Value;
            el.Bold = _chkElBold.Checked;
            el.Italic = _chkElItalic.Checked;
            el.Underline = _chkElUnderline.Checked;
            el.WrapText = _chkElWrap.Checked;
            el.Align = _cbElAlign.SelectedItem != null ? _cbElAlign.SelectedItem.ToString() : "Left";
            el.ShowHri = _chkElHri.Checked;
            _designCanvas.RefreshCanvas();
            if (_activeScreen == 0) _previewCanvas.RefreshCanvas();
        }

        private void InsertSelectedFieldToken()
        {
            if (_designCanvas.SelectedElement == null || _cbInsertField.SelectedItem == null) return;
            string tok = _cbInsertField.SelectedItem.ToString();
            int pos = _txtElText.SelectionStart;
            string cur = _txtElText.Text ?? "";
            _txtElText.Text = cur.Insert(pos, tok);
            _txtElText.SelectionStart = pos + tok.Length;
            _txtElText.Focus();
        }

        private void BrowseElementImage()
        {
            if (_designCanvas.SelectedElement == null) return;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Chọn hình ảnh / Logo";
                dlg.Filter = "Ảnh (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    _designCanvas.SelectedElement.ImagePath = dlg.FileName;
                    _designCanvas.RefreshCanvas();
                    _previewCanvas.RefreshCanvas();
                }
            }
        }

        private void OnPrintModeChanged()
        {
            if (_updatingUi) return;
            bool isTcp = _cbPrintMode.SelectedIndex == 2;
            _rowWinPrinter.Visible = !isTcp;
            _rowTcpPrinter.Visible = isTcp;
            _cbPrinterLang.Enabled = true;
            SavePrinterSettings();
            UpdatePrinterSummary();
        }

        private void ApplyRfidUiToTemplate()
        {
            if (_updatingUi || _currentTemplate == null) return;
            if (_currentTemplate.Rfid == null) _currentTemplate.Rfid = new RfidEncodeConfig();
            _currentTemplate.Rfid.Enabled = _chkRfidEnabled.Checked;
            _currentTemplate.Rfid.PayloadTemplate = _txtRfidPayload.Text ?? "{{rfid_epc}}";
            _currentTemplate.Rfid.MemoryBank = _cbRfidBank.SelectedItem != null ? _cbRfidBank.SelectedItem.ToString() : "EPC";
            _currentTemplate.Rfid.PayloadEncoding = _cbRfidEncoding.SelectedItem != null ? _cbRfidEncoding.SelectedItem.ToString() : "HEX";
            _currentTemplate.Rfid.WordOffset = (int)_numRfidOffset.Value;
            _currentTemplate.Rfid.RetryCount = (int)_numRfidRetry.Value;
            _currentTemplate.Rfid.OnErrorAction = _cbRfidError.SelectedItem != null ? _cbRfidError.SelectedItem.ToString() : "None";
            _currentTemplate.Rfid.AccessPassword = (_txtRfidPwd.Text ?? "").Trim();
            _currentTemplate.Rfid.LockAfterWrite = _chkRfidLock.Checked;
            _designCanvas.RefreshCanvas();
            if (_activeScreen == 0) _previewCanvas.RefreshCanvas();
            UpdatePrinterSummary();
        }

        private void UpdatePrinterSummary()
        {
            var cfg = BuildCurrentSettings();
            string langTag = cfg.Mode == "WindowsDriver" ? "Driver" : (cfg.CommandLanguage ?? "ZPL");
            string target = cfg.Mode == "TcpZpl"
                ? ("Mạng TCP (" + langTag + "): " + cfg.TcpHost)
                : ((cfg.Mode == "WindowsRawZpl" ? "RAW USB (" + langTag + "): " : "Windows: ") + (string.IsNullOrEmpty(cfg.PrinterName) ? "chưa chọn" : cfg.PrinterName));
            string rfidText = (_currentTemplate != null && _currentTemplate.Rfid != null && _currentTemplate.Rfid.Enabled)
                ? ("RFID: Bật - " + _currentTemplate.Rfid.MemoryBank)
                : "RFID: Tắt";
            _lblPrinterSummary.Text = target + "\r\n" + cfg.Dpi + " DPI  |  Mực: " + cfg.Darkness + "  |  Tốc độ: " + cfg.PrintSpeed + " ips  |  " + rfidText;
        }

        private PrintTransportSettings BuildCurrentSettings()
        {
            string mode = "WindowsDriver";
            if (_cbPrintMode.SelectedIndex == 1) mode = "WindowsRawZpl";
            else if (_cbPrintMode.SelectedIndex == 2) mode = "TcpZpl";

            string lang = "ZPL";
            if (_cbPrinterLang != null)
            {
                if (_cbPrinterLang.SelectedIndex == 1) lang = "PPL";
                else if (_cbPrinterLang.SelectedIndex == 2) lang = "EZPL";
                else if (_cbPrinterLang.SelectedIndex == 3) lang = "TSPL";
            }

            int dpi = 203;
            if (_cbDpi.SelectedItem != null) int.TryParse(_cbDpi.SelectedItem.ToString(), out dpi);

            return new PrintTransportSettings
            {
                Mode = mode,
                CommandLanguage = lang,
                PrinterName = _cbWinPrinter.SelectedItem != null ? _cbWinPrinter.SelectedItem.ToString() : "",
                TcpHost = (_txtTcpHost.Text ?? "").Trim(),
                TcpPort = 0,
                Dpi = dpi > 0 ? dpi : 300,
                VerticalOffsetMm = (double)_numOffsetY.Value,
                Darkness = (int)_numDarkness.Value,
                PrintSpeed = (int)_numPrintSpeed.Value,
                LastTemplateName = _currentTemplate != null ? _currentTemplate.Name : ""
            };
        }

        private void SavePrinterSettings()
        {
            if (_updatingUi) return;
            _settings = BuildCurrentSettings();
            LabelTemplateStore.SaveSettings(_settings);
            UpdatePrinterSummary();
        }

        private void RunTestConnection()
        {
            var cfg = BuildCurrentSettings();
            LabelTemplateStore.SaveSettings(cfg);
            _lblConnStatus.ForeColor = Theme.Muted;
            _lblConnStatus.Text = "Đang kết nối...";
            Application.DoEvents();
            try
            {
                Cursor = Cursors.WaitCursor;
                string msg = PrintTransportService.TestConnection(cfg);
                _lblConnStatus.ForeColor = Color.FromArgb(21, 128, 61);
                _lblConnStatus.Text = msg;
                Notify(msg, false);
            }
            catch (Exception ex)
            {
                _lblConnStatus.ForeColor = Color.FromArgb(185, 28, 28);
                _lblConnStatus.Text = ex.Message;
                Notify("Kết nối thất bại: " + ex.Message, true);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void RunCalibration()
        {
            var cfg = BuildCurrentSettings();
            LabelTemplateStore.SaveSettings(cfg);
            _lblConnStatus.ForeColor = Theme.Muted;
            _lblConnStatus.Text = "Đang gửi lệnh Calibration...";
            Application.DoEvents();
            try
            {
                Cursor = Cursors.WaitCursor;
                string msg = PrintTransportService.SendCalibration(cfg);
                _lblConnStatus.ForeColor = Color.FromArgb(21, 128, 61);
                _lblConnStatus.Text = msg;
                Notify(msg, false);
            }
            catch (Exception ex)
            {
                _lblConnStatus.ForeColor = Color.FromArgb(185, 28, 28);
                _lblConnStatus.Text = ex.Message;
                Notify("Gửi Calibration thất bại: " + ex.Message, true);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void SaveCurrentTemplate(bool saveAs)
        {
            if (_currentTemplate == null) return;
            if (saveAs)
            {
                string newName = PromptText("Lưu mẫu tem mới", "Nhập tên mẫu tem:", _currentTemplate.Name + " (bản sao)");
                if (string.IsNullOrEmpty(newName)) return;
                _currentTemplate.Name = newName.Trim();
            }
            LabelTemplateStore.SaveTemplate(_currentTemplate);
            _templates = LabelTemplateStore.LoadAllTemplates();
            RefreshTemplateDropdowns(_currentTemplate.Name);
            SavePrinterSettings();
            Notify("Đã lưu mẫu tem: " + _currentTemplate.Name, false);
        }

        private void DeleteCurrentTemplate()
        {
            if (_currentTemplate == null) return;
            if (_templates.Count <= 1)
            {
                Notify("Cần giữ lại ít nhất 1 mẫu tem.", true);
                return;
            }
            var confirm = MessageBox.Show("Xóa mẫu tem '" + _currentTemplate.Name + "'?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            LabelTemplateStore.DeleteTemplate(_currentTemplate.Name);
            _templates = LabelTemplateStore.LoadAllTemplates();
            RefreshTemplateDropdowns("");
            Notify("Đã xóa mẫu tem.", false);
        }

        private void ExportCurrentTemplateDialog()
        {
            if (_currentTemplate == null) return;
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "Xuất mẫu tem";
                dlg.Filter = "Mẫu tem WMS (*.wmslabel)|*.wmslabel|Mẫu tem XML (*.xml)|*.xml|Mẫu tem JSON (*.json)|*.json|Mã lệnh ZPL (*.zpl)|*.zpl|Ảnh mẫu PNG (*.png)|*.png";
                dlg.FileName = _currentTemplate.Name ?? "mau_tem";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string ext = (Path.GetExtension(dlg.FileName) ?? "").ToLowerInvariant();
                    if (ext == ".zpl" || ext == ".prn")
                    {
                        var cfg = BuildCurrentSettings();
                        var items = CollectJobItems(true);
                        string zpl = ZplCommandBuilder.BuildBatchZpl(_currentTemplate, items, cfg.Dpi, cfg.VerticalOffsetMm, cfg.Darkness, cfg.PrintSpeed);
                        File.WriteAllText(dlg.FileName, zpl, System.Text.Encoding.ASCII);
                    }
                    else if (ext == ".png")
                    {
                        var cfg = BuildCurrentSettings();
                        var items = CollectJobItems(true);
                        var rec = items.Count > 0 ? items[0].Record : new Dictionary<string, string>();
                        int idx = items.Count > 0 ? items[0].SourceIndex : 0;
                        using (var bmp = LabelRenderer.RenderToBitmap(_currentTemplate, rec, idx, cfg.Dpi > 0 ? cfg.Dpi : 300, true))
                        {
                            bmp.Save(dlg.FileName, System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    else
                    {
                        LabelTemplateStore.ExportTemplateToFile(_currentTemplate, dlg.FileName);
                    }
                    Notify("Đã xuất mẫu tem: " + Path.GetFileName(dlg.FileName), false);
                }
                catch (Exception ex)
                {
                    Notify("Lỗi xuất mẫu tem: " + ex.Message, true);
                }
            }
        }

        private void ImportTemplateDialog()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Nhập mẫu tem";
                dlg.Filter = "Tất cả mẫu hỗ trợ (*.wmslabel;*.xml;*.json;*.zpl;*.prn)|*.wmslabel;*.xml;*.json;*.zpl;*.prn|Mẫu tem WMS (*.wmslabel)|*.wmslabel|Mẫu tem XML (*.xml)|*.xml|Mẫu tem JSON (*.json)|*.json|Mã lệnh ZPL (*.zpl;*.prn)|*.zpl;*.prn";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var cfg = BuildCurrentSettings();
                    var imported = LabelTemplateStore.ImportTemplateFromFile(dlg.FileName, cfg.Dpi);
                    bool exists = false;
                    for (int i = 0; i < _templates.Count; i++)
                    {
                        if (string.Equals(_templates[i].Name, imported.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (exists)
                    {
                        var ans = MessageBox.Show(
                            "Mẫu tem '" + imported.Name + "' đã tồn tại.\r\nChọn Yes để ghi đè, No để lưu thành bản mới.",
                            "Trùng tên mẫu tem",
                            MessageBoxButtons.YesNoCancel,
                            MessageBoxIcon.Question);
                        if (ans == DialogResult.Cancel) return;
                        if (ans == DialogResult.No)
                        {
                            imported.Name = imported.Name + " (import)";
                        }
                    }
                    LabelTemplateStore.SaveTemplate(imported);
                    _templates = LabelTemplateStore.LoadAllTemplates();
                    RefreshTemplateDropdowns(imported.Name);
                    SavePrinterSettings();
                    Notify("Đã nhập mẫu tem: " + imported.Name, false);
                }
                catch (Exception ex)
                {
                    Notify("Lỗi nhập mẫu tem: " + ex.Message, true);
                }
            }
        }

        private List<PrintJobItem> CollectJobItems(bool singleTest)
        {
            var list = new List<PrintJobItem>();
            if (singleTest)
            {
                if (_grid.CurrentRow != null && _grid.CurrentRow.Tag is PrintDataRow)
                {
                    var r = (PrintDataRow)_grid.CurrentRow.Tag;
                    list.Add(new PrintJobItem { Record = r.Values, Copies = 1, SourceIndex = _grid.CurrentRow.Index });
                }
                else if (_filteredRows.Count > 0)
                {
                    list.Add(new PrintJobItem { Record = _filteredRows[0].Values, Copies = 1, SourceIndex = 0 });
                }
                else
                {
                    list.Add(new PrintJobItem { Record = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), Copies = 1, SourceIndex = 0 });
                }
                return list;
            }

            if (_tableData != null && _tableData.Rows != null)
            {
                for (int i = 0; i < _tableData.Rows.Count; i++)
                {
                    var r = _tableData.Rows[i];
                    if (r.Selected)
                    {
                        list.Add(new PrintJobItem { Record = r.Values, Copies = Math.Max(1, r.Copies), SourceIndex = i });
                    }
                }
            }
            return list;
        }

        private void ExecutePrint(bool singleTest)
        {
            if (_currentTemplate == null) return;
            var items = CollectJobItems(singleTest);
            if (items.Count == 0)
            {
                Notify("Vui lòng tích chọn ít nhất 1 dòng dữ liệu cần in.", true);
                return;
            }

            var cfg = BuildCurrentSettings();
            LabelTemplateStore.SaveSettings(cfg);

            try
            {
                Cursor = Cursors.WaitCursor;
                PrintTransportService.PrintBatch(_currentTemplate, items, cfg);
                int total = 0;
                for (int i = 0; i < items.Count; i++) total += items[i].Copies;
                Notify("Đã gửi lệnh in thành công " + total + " tem (" + cfg.Mode + ").", false);
            }
            catch (Exception ex)
            {
                Notify("Lỗi in tem: " + ex.Message, true);
                MessageBox.Show(ex.Message, "Lỗi in tem", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void ShowZplPreviewDialog()
        {
            if (_currentTemplate == null) return;
            var items = CollectJobItems(true);
            var cfg = BuildCurrentSettings();
            try
            {
                string zpl = ZplCommandBuilder.BuildBatchZpl(_currentTemplate, items, cfg.Dpi, cfg.VerticalOffsetMm, cfg.Darkness, cfg.PrintSpeed);
                using (var f = new Form())
                {
                    f.Text = "Xem mã ZPL";
                    f.Size = new Size(760, 520);
                    f.StartPosition = FormStartPosition.CenterParent;
                    var tb = new TextBox
                    {
                        Dock = DockStyle.Fill,
                        Multiline = true,
                        ReadOnly = true,
                        ScrollBars = ScrollBars.Both,
                        WordWrap = false,
                        Font = new Font("Consolas", 9.5f),
                        Text = zpl
                    };
                    var bottom = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(10, 6, 10, 6) };
                    var btnCopy = new Button { Text = "Copy ZPL", Width = 100, Dock = DockStyle.Right };
                    btnCopy.Click += delegate { Clipboard.SetText(zpl); Notify("Đã copy mã ZPL vào clipboard.", false); };
                    bottom.Controls.Add(btnCopy);
                    f.Controls.Add(tb);
                    f.Controls.Add(bottom);
                    f.ShowDialog(FindForm());
                }
            }
            catch (Exception ex)
            {
                Notify("Không tạo được ZPL: " + ex.Message, true);
            }
        }

        private static Button MakeToolBtn(string text, int width)
        {
            var b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Ground,
                ForeColor = Theme.Ink,
                Font = Theme.Caption,
                Width = width,
                Height = 28,
                Margin = new Padding(0, 2, 6, 2)
            };
            b.FlatAppearance.BorderColor = Theme.Hairline;
            return b;
        }

        private static NumericUpDown MakeMmNum(decimal min, decimal max)
        {
            return new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                DecimalPlaces = 1,
                Increment = 0.5M,
                Font = Theme.Body,
                Dock = DockStyle.Fill
            };
        }

        private static string PromptText(string title, string labelText, string defaultValue)
        {
            using (var f = new Form())
            {
                f.Text = title;
                f.Size = new Size(380, 160);
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false;
                f.MinimizeBox = false;

                var lbl = new Label { Text = labelText, Left = 16, Top = 16, Width = 330 };
                var tb = new TextBox { Text = defaultValue ?? "", Left = 16, Top = 40, Width = 330 };
                var btnOk = new Button { Text = "Lưu", DialogResult = DialogResult.OK, Left = 190, Top = 78, Width = 75 };
                var btnCancel = new Button { Text = "Hủy", DialogResult = DialogResult.Cancel, Left = 271, Top = 78, Width = 75 };
                f.Controls.AddRange(new Control[] { lbl, tb, btnOk, btnCancel });
                f.AcceptButton = btnOk;
                f.CancelButton = btnCancel;
                return f.ShowDialog() == DialogResult.OK ? tb.Text.Trim() : "";
            }
        }

        private void Notify(string message, bool isError)
        {
            if (_notify != null) _notify(message, isError);
        }
    }
}

using System;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Windows.Forms;

namespace WmsNative
{
    public partial class MainForm
    {
        public static bool ShowSetupWizardDialog(IWin32Window parent = null)
        {
            bool wizardCompleted = false;
            int currentStep = 1;

            var form = Ui.CreateDialog("Cài đặt hệ thống", 620, 520);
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

            var headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BackColor = Theme.Surface,
                Padding = new Padding(28, 14, 28, 6)
            };
            var lblStepTitle = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Font = Theme.Heading,
                ForeColor = Theme.Ink,
                Text = "Chế độ kết nối dữ liệu"
            };
            var lblStepDesc = new Label
            {
                Dock = DockStyle.Top,
                Height = 20,
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                Text = "Chọn phương thức vận hành hệ thống phù hợp với cơ sở của bạn."
            };
            headerPanel.Controls.Add(lblStepDesc);
            headerPanel.Controls.Add(lblStepTitle);

            var panelBody = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Surface,
                Padding = new Padding(28, 12, 28, 12),
                AutoScroll = true
            };

            bool isInitiallyOnline = !ApiClient.Instance.IsLocalEndpoint();
            string initialUrl = ApiClient.Instance.BaseUrl;

            var panelStep1 = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Surface,
                Gap = 12,
                Visible = true
            };

            var rbOffline = new RadioButton
            {
                Text = "Sử dụng Offline",
                Font = Theme.BodyStrong,
                ForeColor = Theme.Ink,
                AutoSize = true,
                Checked = !isInitiallyOnline
            };

            var rbOnline = new RadioButton
            {
                Text = "Sử dụng Online",
                Font = Theme.BodyStrong,
                ForeColor = Theme.Ink,
                AutoSize = true,
                Checked = isInitiallyOnline
            };

            var panelOnlineBox = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Ground,
                Padding = new Padding(16, 12, 16, 14),
                Gap = 8,
                Visible = isInitiallyOnline
            };

            var txtServer = new SoftInput(null)
            {
                Placeholder = "http://103.xxx.xxx.xxx:3000 hoặc https://api.khohang.com",
                Text = isInitiallyOnline ? initialUrl : ""
            };
            var btnTest = new SoftButton("Kiểm tra kết nối", ButtonKind.Secondary, "refresh");
            var lblTestResult = new Label
            {
                Font = Theme.Small,
                ForeColor = Theme.Faint,
                AutoSize = false,
                Height = 32,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Bấm Kiểm tra kết nối để xác thực máy chủ."
            };

            btnTest.Click += (s, e) =>
            {
                string target = txtServer.Text.Trim();
                if (string.IsNullOrEmpty(target))
                {
                    lblTestResult.ForeColor = Theme.Danger;
                    lblTestResult.Text = "Vui lòng nhập địa chỉ máy chủ trước.";
                    return;
                }
                lblTestResult.ForeColor = Theme.Warn;
                lblTestResult.Text = "Đang kiểm tra kết nối tới máy chủ...";
                lblTestResult.Refresh();
                string testMsg;
                bool ok = ApiClient.TestServerConnection(target, out testMsg);
                if (ok)
                {
                    lblTestResult.ForeColor = Theme.Success;
                    lblTestResult.Text = "✓ " + testMsg;
                }
                else
                {
                    lblTestResult.ForeColor = Theme.Danger;
                    lblTestResult.Text = "✗ " + testMsg;
                }
            };

            var testRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 38,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Ground,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            testRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170f));
            testRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            testRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            btnTest.Dock = DockStyle.Fill;
            lblTestResult.Dock = DockStyle.Fill;
            testRow.Controls.Add(btnTest, 0, 0);
            testRow.Controls.Add(lblTestResult, 1, 0);

            panelOnlineBox.Controls.Add(new Field("Địa chỉ máy chủ Server (IP hoặc Domain) *", txtServer));
            panelOnlineBox.Controls.Add(testRow);

            rbOffline.CheckedChanged += (s, e) =>
            {
                panelOnlineBox.Visible = rbOnline.Checked;
            };
            rbOnline.CheckedChanged += (s, e) =>
            {
                panelOnlineBox.Visible = rbOnline.Checked;
            };

            panelStep1.Controls.Add(rbOffline);
            panelStep1.Controls.Add(rbOnline);
            panelStep1.Controls.Add(panelOnlineBox);

            var panelStep2 = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Surface,
                Gap = 12,
                Visible = false
            };

            var cmbReader = new SoftSelect();
            cmbReader.Items.Add(new ComboBoxItem("AUTO", "Tự động nhận diện (AUTO)"));
            var cmbScanner = new SoftSelect();
            cmbScanner.Items.Add(new ComboBoxItem("AUTO", "Tự động nhận diện (AUTO)"));

            try
            {
                string[] ports = SerialPort.GetPortNames();
                for (int i = 0; i < ports.Length; i++)
                {
                    string p = ports[i];
                    cmbReader.Items.Add(new ComboBoxItem(p, p));
                    cmbScanner.Items.Add(new ComboBoxItem(p, p));
                }
            }
            catch
            {
            }

            string prefReader = RfidManager.Instance.PreferredPort ?? "AUTO";
            int readerIdx = 0;
            for (int i = 0; i < cmbReader.Items.Count; i++)
            {
                var item = cmbReader.Items[i] as ComboBoxItem;
                if (item != null && string.Equals(item.Value, prefReader, StringComparison.OrdinalIgnoreCase))
                {
                    readerIdx = i;
                    break;
                }
            }
            cmbReader.SelectedIndex = readerIdx;

            string prefScanner = RfidManager.Instance.ScannerPort ?? "AUTO";
            int scannerIdx = 0;
            for (int i = 0; i < cmbScanner.Items.Count; i++)
            {
                var item = cmbScanner.Items[i] as ComboBoxItem;
                if (item != null && string.Equals(item.Value, prefScanner, StringComparison.OrdinalIgnoreCase))
                {
                    scannerIdx = i;
                    break;
                }
            }
            cmbScanner.SelectedIndex = scannerIdx;

            var sliderPower = new SoftSlider
            {
                Minimum = 5,
                Maximum = 30,
                Value = RfidManager.Instance.Power >= 5 && RfidManager.Instance.Power <= 30 ? RfidManager.Instance.Power : 30,
                Suffix = "dBm"
            };

            var cmbBeep = new SoftSelect();
            cmbBeep.Items.Add(new ComboBoxItem("1", "Bật âm báo khi quét thẻ"));
            cmbBeep.Items.Add(new ComboBoxItem("0", "Tắt âm báo"));
            cmbBeep.SelectedIndex = RfidManager.Instance.Beep ? 0 : 1;

            panelStep2.Controls.Add(new PairRow(new Field("Cổng bàn đọc RFID", cmbReader), new Field("Cổng máy quét mã vạch", cmbScanner)));
            panelStep2.Controls.Add(new PairRow(new Field("Công suất phát bàn đọc RFID", sliderPower), new Field("Âm báo khi quét", cmbBeep)));

            var panelStep3 = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Surface,
                Gap = 12,
                Visible = false
            };

            var summaryCard = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Ground,
                Padding = new Padding(20, 16, 20, 16),
                Gap = 10
            };
            var lblSumMode = new Label { Font = Theme.BodyStrong, ForeColor = Theme.Ink, AutoSize = true };
            var lblSumUrl = new Label { Font = Theme.Body, ForeColor = Theme.Muted, AutoSize = true };
            var lblSumReader = new Label { Font = Theme.Body, ForeColor = Theme.Ink, AutoSize = true };
            var lblSumPower = new Label { Font = Theme.Body, ForeColor = Theme.Ink, AutoSize = true };
            var lblSumScanner = new Label { Font = Theme.Body, ForeColor = Theme.Ink, AutoSize = true };

            summaryCard.Controls.Add(lblSumMode);
            summaryCard.Controls.Add(lblSumUrl);
            summaryCard.Controls.Add(new Label { Height = 1, BackColor = Theme.Hairline, Dock = DockStyle.Top });
            summaryCard.Controls.Add(lblSumReader);
            summaryCard.Controls.Add(lblSumPower);
            summaryCard.Controls.Add(lblSumScanner);

            var lblStep3Help = new Label
            {
                Text = "Nhấn 'Hoàn tất Cài đặt' để hệ thống áp dụng toàn bộ cấu hình đã chọn. Thông báo kết quả sẽ xuất hiện và tự động đóng trình cài đặt.",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = false,
                Height = 36,
                Dock = DockStyle.Top
            };

            panelStep3.Controls.Add(summaryCard);
            panelStep3.Controls.Add(lblStep3Help);

            panelBody.Controls.Add(panelStep3);
            panelBody.Controls.Add(panelStep2);
            panelBody.Controls.Add(panelStep1);

            var panelFooter = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 60,
                BackColor = Theme.Surface,
                Padding = new Padding(20, 10, 20, 10)
            };
            var lblError = new Label
            {
                Dock = DockStyle.Left,
                Width = 260,
                Font = Theme.Small,
                ForeColor = Theme.Danger,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var btnNext = new SoftButton("Tiếp tục →", ButtonKind.Primary, null);
            var btnBack = new SoftButton("← Quay lại", ButtonKind.Secondary, null) { Visible = false };
            var btnCancel = new SoftButton("Hủy", ButtonKind.Secondary, null);

            btnCancel.Click += (s, e) => form.Close();

            Action updateStepView = () =>
            {
                lblError.Text = "";
                if (currentStep == 1)
                {
                    lblStepTitle.Text = "Chế độ kết nối dữ liệu";
                    lblStepDesc.Text = "Chọn phương thức vận hành hệ thống phù hợp với cơ sở của bạn.";
                    panelStep1.Visible = true;
                    panelStep2.Visible = false;
                    panelStep3.Visible = false;
                    btnBack.Visible = false;
                    btnNext.Text = "Tiếp tục →";
                }
                else if (currentStep == 2)
                {
                    lblStepTitle.Text = "Cấu hình thiết bị phần cứng";
                    lblStepDesc.Text = "Thiết lập cổng kết nối đầu đọc RFID và máy quét mã vạch.";
                    panelStep1.Visible = false;
                    panelStep2.Visible = true;
                    panelStep3.Visible = false;
                    btnBack.Visible = true;
                    btnNext.Text = "Tiếp tục →";
                }
                else if (currentStep == 3)
                {
                    lblStepTitle.Text = "Xác nhận & Hoàn tất cài đặt";
                    lblStepDesc.Text = "Kiểm tra lại toàn bộ thông số trước khi áp dụng vào hệ thống.";
                    panelStep1.Visible = false;
                    panelStep2.Visible = false;
                    panelStep3.Visible = true;
                    btnBack.Visible = true;
                    btnNext.Text = "✓ Hoàn tất Cài đặt";

                    bool online = rbOnline.Checked;
                    string targetUrl = txtServer.Text.Trim().TrimEnd('/');
                    if (online && !string.IsNullOrEmpty(targetUrl))
                    {
                        if (!targetUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                            !targetUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        {
                            targetUrl = "http://" + targetUrl;
                        }
                        if (!targetUrl.ToLowerInvariant().EndsWith("/api/v1")) targetUrl += "/api/v1";
                    }

                    lblSumMode.Text = "Chế độ: " + (online ? "Sử dụng Online" : "Sử dụng Offline");
                    lblSumUrl.Text = "Máy chủ API: " + (online ? targetUrl : ApiClient.GetDefaultLanBaseUrl());
                    lblSumReader.Text = "Cổng Bàn đọc RFID: " + (cmbReader.SelectedItem != null ? ((ComboBoxItem)cmbReader.SelectedItem).Text : "AUTO");
                    lblSumPower.Text = "Công suất phát RF: " + sliderPower.Value + " dBm";
                    lblSumScanner.Text = "Cổng Máy quét mã vạch: " + (cmbScanner.SelectedItem != null ? ((ComboBoxItem)cmbScanner.SelectedItem).Text : "AUTO");
                }
            };

            btnBack.Click += (s, e) =>
            {
                if (currentStep > 1)
                {
                    currentStep--;
                    updateStepView();
                }
            };

            btnNext.Click += (s, e) =>
            {
                if (currentStep == 1)
                {
                    if (rbOnline.Checked)
                    {
                        string target = txtServer.Text.Trim();
                        if (string.IsNullOrEmpty(target))
                        {
                            lblError.Text = "Vui lòng nhập địa chỉ máy chủ Online.";
                            txtServer.Box.Focus();
                            return;
                        }
                        string checkErr;
                        if (!ApiClient.TestServerConnection(target, out checkErr))
                        {
                            var dr = MessageBox.Show(form,
                                "Chưa thể kết nối tới máy chủ Online:\n" + checkErr + "\n\nBạn có muốn giữ địa chỉ này và tiếp tục cấu hình không?",
                                "Cảnh báo kết nối", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                            if (dr != DialogResult.Yes) return;
                        }
                    }
                    currentStep = 2;
                    updateStepView();
                }
                else if (currentStep == 2)
                {
                    currentStep = 3;
                    updateStepView();
                }
                else if (currentStep == 3)
                {
                    bool isOnlineChosen = rbOnline.Checked;
                    if (isOnlineChosen)
                    {
                        string cleanUrl = txtServer.Text.Trim().TrimEnd('/');
                        if (!cleanUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                            !cleanUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        {
                            cleanUrl = "http://" + cleanUrl;
                        }
                        if (!cleanUrl.ToLowerInvariant().EndsWith("/api/v1")) cleanUrl += "/api/v1";
                        ApiClient.Instance.BaseUrl = cleanUrl;
                    }
                    else
                    {
                        ApiClient.Instance.BaseUrl = ApiClient.GetDefaultLanBaseUrl();
                        LocalDatabase.EnsureInitialized();
                        LocalDatabase.StartEmbeddedServer(3000);
                    }

                    if (cmbReader.SelectedItem != null)
                    {
                        RfidManager.Instance.PreferredPort = ((ComboBoxItem)cmbReader.SelectedItem).Value;
                    }
                    if (cmbScanner.SelectedItem != null)
                    {
                        RfidManager.Instance.ScannerPort = ((ComboBoxItem)cmbScanner.SelectedItem).Value;
                    }
                    RfidManager.Instance.Power = sliderPower.Value;
                    RfidManager.Instance.Beep = cmbBeep.SelectedIndex == 0;

                    AppConfig.Save();

                    MessageBox.Show(form,
                        "Cài đặt hệ thống thành công!\n\n" +
                        "• Chế độ vận hành: " + (isOnlineChosen ? "Online (Máy chủ VPS / Cloud)" : "Offline (Cục bộ nội bộ)") + "\n" +
                        "• Địa chỉ API: " + ApiClient.Instance.BaseUrl + "\n\n" +
                        "Bấm OK để tắt các bước cài đặt và bắt đầu sử dụng.",
                        "Thông báo cài đặt",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    wizardCompleted = true;
                    form.Close();
                }
            };

            var btnRow = new TableLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 320,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.4f));
            btnRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            btnCancel.Dock = DockStyle.Fill;
            btnBack.Dock = DockStyle.Fill;
            btnNext.Dock = DockStyle.Fill;
            btnRow.Controls.Add(btnCancel, 0, 0);
            btnRow.Controls.Add(btnBack, 1, 0);
            btnRow.Controls.Add(btnNext, 2, 0);

            panelFooter.Controls.Add(btnRow);
            panelFooter.Controls.Add(lblError);

            form.Controls.Add(panelBody);
            form.Controls.Add(panelFooter);
            form.Controls.Add(headerPanel);

            updateStepView();

            if (parent != null) form.ShowDialog(parent);
            else form.ShowDialog();

            return wizardCompleted;
        }
    }
}

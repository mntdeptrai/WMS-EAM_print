using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace WmsNative
{
    public static class LicenseActivationDialog
    {
        public static Control CreateEmbeddedPanel(string reason, Action onActivated, Action onExit)
        {
            bool activated = false;
            bool busy = false;
            bool closing = false;
            bool waitStarted = false;
            string lastAutoTriedKey = "";

            var root = new BufferedPanel
            {
                BackColor = Theme.Surface,
                AutoSize = false
            };

            string machineId = MachineFingerprint.GetMachineId();
            var txtMachineId = new SoftInput(null) { Text = machineId };
            txtMachineId.Box.ReadOnly = true;
            var btnCopyId = new SoftButton("Sao chép", ButtonKind.Secondary, null);
            btnCopyId.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(machineId);
                    btnCopyId.Text = "Đã chép";
                }
                catch
                {
                }
            };

            var machineRow = new BufferedTableLayoutPanel
            {
                Height = Ui.Scale(44),
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            int copyW = Math.Max(Ui.Scale(104), btnCopyId.MeasureWidth());
            machineRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            machineRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            machineRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, copyW));
            machineRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            txtMachineId.Dock = DockStyle.Fill;
            txtMachineId.Margin = Padding.Empty;
            btnCopyId.Dock = DockStyle.Fill;
            btnCopyId.Margin = Padding.Empty;
            machineRow.Controls.Add(txtMachineId, 0, 0);
            machineRow.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty }, 1, 0);
            machineRow.Controls.Add(btnCopyId, 2, 0);

            var txtLicenseKey = new SoftInput(null) { Placeholder = "Nhập key nếu có" };
            string defaultServerUrl = string.IsNullOrWhiteSpace(AppConfig.CurrentLicenseServerUrl)
                ? "https://nhatminh.tech"
                : AppConfig.CurrentLicenseServerUrl;

            var stack = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Surface,
                Padding = new Padding(28, 22, 28, 16),
                Gap = 14
            };
            stack.Controls.Add(new DialogHeader(
                "Kích hoạt bản quyền",
                "Kích hoạt trực tuyến bằng mã thiết bị hoặc nhập License Key để sử dụng phần mềm."));

            Label warnLbl = null;
            if (!string.IsNullOrWhiteSpace(reason))
            {
                var warnPanel = new Panel
                {
                    BackColor = Theme.WarnSoft,
                    Padding = new Padding(12, 10, 12, 10),
                    AutoSize = true
                };
                warnLbl = new Label
                {
                    Text = reason.Trim(),
                    Font = Theme.Small,
                    ForeColor = Theme.Warn,
                    AutoSize = true,
                    MaximumSize = new Size(Ui.Scale(460), 0),
                    UseMnemonic = false
                };
                warnPanel.Controls.Add(warnLbl);
                stack.Controls.Add(warnPanel);
            }

            var lblError = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(Ui.Scale(460), 0),
                Font = Theme.Small,
                ForeColor = Theme.Accent,
                UseMnemonic = false,
                Margin = new Padding(0, 2, 0, 0)
            };

            stack.Controls.Add(new Field("Mã thiết bị", machineRow));
            stack.Controls.Add(new Field("License Key (tùy chọn)", txtLicenseKey));
            stack.Controls.Add(lblError);

            var footer = new BufferedPanel
            {
                Dock = DockStyle.Bottom,
                Height = Ui.Scale(74),
                BackColor = Theme.Surface,
                Padding = new Padding(28, 15, 28, 15)
            };
            footer.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Hairline, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
                }
            };
            var btnCancel = new SoftButton("Thoát", ButtonKind.Secondary, null) { Dock = DockStyle.Right };
            btnCancel.Width = Math.Max(Ui.Scale(92), btnCancel.MeasureWidth());
            var btnActivate = new SoftButton("Kích hoạt online", ButtonKind.Primary, "check") { Dock = DockStyle.Right };
            btnActivate.Width = Math.Max(Ui.Scale(164), btnActivate.MeasureWidth());
            var btnSpacer = new Panel { Dock = DockStyle.Right, Width = 10, BackColor = Color.Transparent };

            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnSpacer);
            footer.Controls.Add(btnActivate);

            btnCancel.Click += (s, e) =>
            {
                closing = true;
                if (onExit != null) onExit();
            };

            var keyDebounceTimer = new System.Windows.Forms.Timer { Interval = 650 };

            Action doActivate = () =>
            {
                if (busy || closing || activated) return;
                string keyVal = txtLicenseKey.Text.Trim();
                string urlVal = defaultServerUrl;

                busy = true;
                btnActivate.Enabled = false;
                btnCancel.Enabled = false;
                txtLicenseKey.Enabled = false;
                lblError.ForeColor = Theme.Accent;
                lblError.Text = "Đang kiểm tra bản quyền trực tuyến...";

                ThreadPool.QueueUserWorkItem((state) =>
                {
                    string msg;
                    bool ok = string.IsNullOrEmpty(keyVal)
                        ? AppLicenseManager.Instance.ActivateByMachineOnline(urlVal, out msg)
                        : AppLicenseManager.Instance.ActivateOnline(urlVal, keyVal, out msg);
                    try
                    {
                        if (!closing && !root.IsDisposed && root.IsHandleCreated)
                        {
                            root.BeginInvoke((Action)(() =>
                            {
                                busy = false;
                                if (closing || root.IsDisposed) return;
                                if (ok)
                                {
                                    keyDebounceTimer.Stop();
                                    activated = true;
                                    if (onActivated != null) onActivated();
                                }
                                else
                                {
                                    btnActivate.Enabled = true;
                                    btnCancel.Enabled = true;
                                    txtLicenseKey.Enabled = true;
                                    lblError.ForeColor = Theme.Danger;
                                    lblError.Text = msg;
                                    txtLicenseKey.Box.Focus();
                                }
                            }));
                        }
                    }
                    catch
                    {
                    }
                });
            };

            keyDebounceTimer.Tick += (s, e) =>
            {
                keyDebounceTimer.Stop();
                string keyVal = txtLicenseKey.Text.Trim();
                if (keyVal.Length >= 12 && !string.Equals(keyVal, lastAutoTriedKey, StringComparison.OrdinalIgnoreCase))
                {
                    lastAutoTriedKey = keyVal;
                    doActivate();
                }
            };

            txtLicenseKey.Box.TextChanged += (s, e) =>
            {
                keyDebounceTimer.Stop();
                string keyVal = txtLicenseKey.Text.Trim();
                if (string.IsNullOrEmpty(keyVal))
                {
                    lastAutoTriedKey = "";
                    return;
                }
                if (keyVal.Length >= 12 && !string.Equals(keyVal, lastAutoTriedKey, StringComparison.OrdinalIgnoreCase))
                {
                    keyDebounceTimer.Start();
                }
            };

            btnActivate.Click += (s, e) => doActivate();
            txtLicenseKey.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    keyDebounceTimer.Stop();
                    doActivate();
                }
            };

            var waitThread = new Thread(() =>
            {
                while (!closing && !activated)
                {
                    bool isPending;
                    string msg;
                    bool ok = AppLicenseManager.Instance.WaitForMachineActivationOnline(defaultServerUrl, 25000, out isPending, out msg);
                    if (closing || activated) break;
                    if (ok)
                    {
                        try
                        {
                            if (!closing && !root.IsDisposed && root.IsHandleCreated)
                            {
                                root.BeginInvoke((Action)(() =>
                                {
                                    if (closing || root.IsDisposed) return;
                                    keyDebounceTimer.Stop();
                                    activated = true;
                                    if (onActivated != null) onActivated();
                                }));
                            }
                        }
                        catch
                        {
                        }
                        break;
                    }
                    if (!isPending)
                    {
                        for (int i = 0; i < 50 && !closing && !activated; i++)
                        {
                            Thread.Sleep(100);
                        }
                    }
                }
            })
            { IsBackground = true };

            Action syncHeight = () =>
            {
                int maxTextW = Math.Max(200, stack.ClientSize.Width - stack.Padding.Horizontal);
                if (warnLbl != null) warnLbl.MaximumSize = new Size(Math.Max(180, maxTextW - 24), 0);
                lblError.MaximumSize = new Size(maxTextW, 0);
                int targetH = stack.Height + footer.Height;
                if (targetH > 0 && root.Height != targetH)
                {
                    root.Height = targetH;
                }
            };

            stack.SizeChanged += (s, e) => syncHeight();

            Action startWait = () =>
            {
                if (waitStarted || closing || root.IsDisposed || !root.Visible || !root.IsHandleCreated) return;
                waitStarted = true;
                lblError.ForeColor = Theme.Accent;
                lblError.Text = "Đang chờ cấp quyền...";
                waitThread.Start();
                root.BeginInvoke((Action)(() =>
                {
                    if (!root.IsDisposed && txtLicenseKey != null && txtLicenseKey.Box != null)
                    {
                        txtLicenseKey.Box.Focus();
                    }
                }));
            };

            root.HandleCreated += (s, e) => startWait();
            root.VisibleChanged += (s, e) => startWait();
            root.Disposed += (s, e) =>
            {
                closing = true;
                keyDebounceTimer.Stop();
                keyDebounceTimer.Dispose();
            };

            root.Controls.Add(stack);
            root.Controls.Add(footer);
            syncHeight();
            return root;
        }

        public static bool ShowActivation(string reason, IWin32Window owner = null)
        {
            bool activated = false;
            var form = Ui.CreateDialog("Kích hoạt bản quyền", 520, 355);
            form.StartPosition = FormStartPosition.CenterScreen;
            form.ShowInTaskbar = true;
            try
            {
                string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
                if (File.Exists(iconPath))
                {
                    form.Icon = new Icon(iconPath);
                    form.ShowIcon = true;
                }
            }
            catch
            {
            }

            string machineId = MachineFingerprint.GetMachineId();
            var txtMachineId = new SoftInput(null) { Text = machineId };
            txtMachineId.Box.ReadOnly = true;
            var btnCopyId = new SoftButton("Sao chép", ButtonKind.Secondary, null);
            btnCopyId.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(machineId);
                    btnCopyId.Text = "Đã chép";
                }
                catch
                {
                }
            };

            var machineRow = new TableLayoutPanel
            {
                Height = 40,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            int copyW = Math.Max(104, btnCopyId.MeasureWidth());
            machineRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            machineRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8f));
            machineRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, copyW));
            machineRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            txtMachineId.Dock = DockStyle.Fill;
            txtMachineId.Margin = Padding.Empty;
            btnCopyId.Dock = DockStyle.Fill;
            btnCopyId.Margin = Padding.Empty;
            machineRow.Controls.Add(txtMachineId, 0, 0);
            machineRow.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty }, 1, 0);
            machineRow.Controls.Add(btnCopyId, 2, 0);

            var txtLicenseKey = new SoftInput(null) { Placeholder = "Nhập key nếu có" };
            string defaultServerUrl = string.IsNullOrWhiteSpace(AppConfig.CurrentLicenseServerUrl)
                ? "https://nhatminh.tech"
                : AppConfig.CurrentLicenseServerUrl;

            var scroll = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            var stack = new VStack
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                BackColor = Theme.Surface,
                Padding = new Padding(28, 22, 28, 16),
                Gap = 14
            };
            stack.Controls.Add(new DialogHeader("Kích hoạt bản quyền", null));

            if (!string.IsNullOrEmpty((reason ?? "").Trim()))
            {
                var warnPanel = new Panel
                {
                    BackColor = Theme.WarnSoft,
                    Padding = new Padding(12, 10, 12, 10),
                    AutoSize = true,
                    MinimumSize = new Size(480, 0),
                    MaximumSize = new Size(500, 0)
                };
                var warnLbl = new Label
                {
                    Text = reason.Trim(),
                    Font = Theme.Small,
                    ForeColor = Theme.Warn,
                    AutoSize = true,
                    MaximumSize = new Size(476, 0),
                    UseMnemonic = false
                };
                warnPanel.Controls.Add(warnLbl);
                stack.Controls.Add(warnPanel);
            }

            var lblError = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(460, 0),
                Font = Theme.Small,
                ForeColor = Theme.Accent,
                UseMnemonic = false,
                Margin = new Padding(0, 2, 0, 0)
            };

            stack.Controls.Add(new Field("Mã thiết bị", machineRow));
            stack.Controls.Add(new Field("License Key (tùy chọn)", txtLicenseKey));
            stack.Controls.Add(lblError);
            scroll.Controls.Add(stack);

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 74,
                BackColor = Theme.Surface,
                Padding = new Padding(28, 16, 28, 16)
            };
            footer.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Hairline, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
                }
            };
            var btnCancel = new SoftButton("Thoát", ButtonKind.Secondary, null) { Dock = DockStyle.Right };
            btnCancel.Width = Math.Max(92, btnCancel.MeasureWidth());
            var btnActivate = new SoftButton("Kích hoạt online", ButtonKind.Primary, "check") { Dock = DockStyle.Right };
            btnActivate.Width = Math.Max(164, btnActivate.MeasureWidth());
            var btnSpacer = new Panel { Dock = DockStyle.Right, Width = 10, BackColor = Color.Transparent };

            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnSpacer);
            footer.Controls.Add(btnActivate);

            btnCancel.Click += (s, e) => form.Close();

            bool busy = false;
            bool formClosing = false;
            string lastAutoTriedKey = "";

            var keyDebounceTimer = new System.Windows.Forms.Timer { Interval = 650 };

            Action doActivate = () =>
            {
                if (busy || formClosing || activated) return;
                string keyVal = txtLicenseKey.Text.Trim();
                string urlVal = defaultServerUrl;

                busy = true;
                btnActivate.Enabled = false;
                btnCancel.Enabled = false;
                txtLicenseKey.Enabled = false;
                lblError.ForeColor = Theme.Accent;
                lblError.Text = "Đang kiểm tra bản quyền trực tuyến...";

                ThreadPool.QueueUserWorkItem((state) =>
                {
                    string msg;
                    bool ok = string.IsNullOrEmpty(keyVal)
                        ? AppLicenseManager.Instance.ActivateByMachineOnline(urlVal, out msg)
                        : AppLicenseManager.Instance.ActivateOnline(urlVal, keyVal, out msg);
                    try
                    {
                        if (!form.IsDisposed && form.IsHandleCreated)
                        {
                            form.BeginInvoke((Action)(() =>
                            {
                                busy = false;
                                if (formClosing || form.IsDisposed) return;
                                if (ok)
                                {
                                    keyDebounceTimer.Stop();
                                    activated = true;
                                    form.DialogResult = DialogResult.OK;
                                    form.Close();
                                }
                                else
                                {
                                    btnActivate.Enabled = true;
                                    btnCancel.Enabled = true;
                                    txtLicenseKey.Enabled = true;
                                    lblError.ForeColor = Theme.Danger;
                                    lblError.Text = msg;
                                    txtLicenseKey.Box.Focus();
                                }
                            }));
                        }
                    }
                    catch
                    {
                    }
                });
            };

            keyDebounceTimer.Tick += (s, e) =>
            {
                keyDebounceTimer.Stop();
                string keyVal = txtLicenseKey.Text.Trim();
                if (keyVal.Length >= 12 && !string.Equals(keyVal, lastAutoTriedKey, StringComparison.OrdinalIgnoreCase))
                {
                    lastAutoTriedKey = keyVal;
                    doActivate();
                }
            };

            txtLicenseKey.Box.TextChanged += (s, e) =>
            {
                keyDebounceTimer.Stop();
                string keyVal = txtLicenseKey.Text.Trim();
                if (string.IsNullOrEmpty(keyVal))
                {
                    lastAutoTriedKey = "";
                    return;
                }
                if (keyVal.Length >= 12 && !string.Equals(keyVal, lastAutoTriedKey, StringComparison.OrdinalIgnoreCase))
                {
                    keyDebounceTimer.Start();
                }
            };

            btnActivate.Click += (s, e) => doActivate();
            txtLicenseKey.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    keyDebounceTimer.Stop();
                    doActivate();
                }
            };

            var waitThread = new Thread(() =>
            {
                while (!formClosing && !activated)
                {
                    bool isPending;
                    string msg;
                    bool ok = AppLicenseManager.Instance.WaitForMachineActivationOnline(defaultServerUrl, 25000, out isPending, out msg);
                    if (formClosing || activated) break;
                    if (ok)
                    {
                        try
                        {
                            if (!form.IsDisposed && form.IsHandleCreated)
                            {
                                form.BeginInvoke((Action)(() =>
                                {
                                    if (formClosing || form.IsDisposed) return;
                                    keyDebounceTimer.Stop();
                                    activated = true;
                                    form.DialogResult = DialogResult.OK;
                                    form.Close();
                                }));
                            }
                        }
                        catch
                        {
                        }
                        break;
                    }
                    if (!isPending)
                    {
                        for (int i = 0; i < 50 && !formClosing && !activated; i++)
                        {
                            Thread.Sleep(100);
                        }
                    }
                }
            })
            { IsBackground = true };

            form.Controls.Add(scroll);
            form.Controls.Add(footer);
            form.Shown += (s, e) =>
            {
                lblError.ForeColor = Theme.Accent;
                lblError.Text = "Đang chờ cấp quyền...";
                waitThread.Start();
                txtLicenseKey.Box.Focus();
            };
            form.FormClosed += (s, e) =>
            {
                formClosing = true;
                keyDebounceTimer.Stop();
                keyDebounceTimer.Dispose();
            };

            if (owner != null) form.ShowDialog(owner);
            else form.ShowDialog();

            form.Dispose();
            return activated;
        }
    }
}

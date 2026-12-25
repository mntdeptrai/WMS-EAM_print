using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WmsSetup
{
    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    internal class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    internal interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, out IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    public static class Program
    {
        public const string AppName = "WMS & EAM - Quản lý kho hàng";
        public const string AppExe = "WmsDesktop.exe";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WmsDesktop";

        public static string DefaultInstallDir
        {
            get
            {
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(localApp, "Programs", "WmsDesktop");
            }
        }

        [STAThread]
        public static void Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (args[0].Equals("--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    Uninstall();
                    return;
                }
                if (args[0].Equals("--silent-update", StringComparison.OrdinalIgnoreCase))
                {
                    string targetDir = null;
                    for (int i = 1; i < args.Length; i++)
                    {
                        if (args[i].Equals("--dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        {
                            targetDir = args[i + 1].Trim().Trim('"');
                            break;
                        }
                    }
                    RunSilentUpdate(targetDir);
                    return;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupWizardForm());
        }

        public static void RunSilentUpdate(string explicitDir)
        {
            try
            {
                string installDir = explicitDir;
                if (string.IsNullOrEmpty(installDir))
                {
                    try
                    {
                        using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                        {
                            if (key != null)
                            {
                                object loc = key.GetValue("InstallLocation");
                                if (loc != null) installDir = loc.ToString().Trim();
                            }
                        }
                    }
                    catch
                    {
                    }
                }
                if (string.IsNullOrEmpty(installDir))
                {
                    installDir = DefaultInstallDir;
                }

                Thread.Sleep(800);
                StopRunningApp();
                Thread.Sleep(500);

                if (!Directory.Exists(installDir))
                {
                    Directory.CreateDirectory(installDir);
                }

                var asm = Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream("app_payload.zip"))
                {
                    if (s == null) return;
                    using (var za = new ZipArchive(s, ZipArchiveMode.Read))
                    {
                        for (int i = 0; i < za.Entries.Count; i++)
                        {
                            var entry = za.Entries[i];
                            if (string.IsNullOrEmpty(entry.Name)) continue;
                            string outPath = Path.Combine(installDir, entry.FullName);
                            string dir = Path.GetDirectoryName(outPath);
                            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                            {
                                Directory.CreateDirectory(dir);
                            }
                            for (int retry = 0; retry < 5; retry++)
                            {
                                try
                                {
                                    entry.ExtractToFile(outPath, true);
                                    break;
                                }
                                catch
                                {
                                    if (retry == 4) throw;
                                    Thread.Sleep(400);
                                }
                            }
                        }
                    }
                }

                try
                {
                    string myLocation = asm.Location;
                    if (!string.IsNullOrEmpty(myLocation) && File.Exists(myLocation))
                    {
                        string uninstallExe = Path.Combine(installDir, "Uninstall.exe");
                        if (!string.Equals(Path.GetFullPath(myLocation), Path.GetFullPath(uninstallExe), StringComparison.OrdinalIgnoreCase))
                        {
                            File.Copy(myLocation, uninstallExe, true);
                        }
                    }
                }
                catch
                {
                }

                string targetExe = Path.Combine(installDir, AppExe);
                if (File.Exists(targetExe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = targetExe,
                        WorkingDirectory = installDir
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Lỗi tự động cập nhật: " + ex.Message,
                    "Cập nhật thất bại",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        public static void StopRunningApp()
        {
            string[] names = new[] { "WmsDesktop", "WmsDesktop_new" };
            for (int n = 0; n < names.Length; n++)
            {
                try
                {
                    var processes = Process.GetProcessesByName(names[n]);
                    for (int i = 0; i < processes.Length; i++)
                    {
                        try
                        {
                            processes[i].Kill();
                            processes[i].WaitForExit(3000);
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private static void RunHiddenCmd(string fileName, string arguments)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                }))
                {
                    if (p != null) p.WaitForExit(10000);
                }
            }
            catch
            {
            }
        }

        public static void ConfigureLocalServerPermissions()
        {
            RunHiddenCmd("netsh", "http delete urlacl url=http://+:3000/");
            RunHiddenCmd("netsh", "http add urlacl url=http://+:3000/ sddl=D:(A;;GX;;;WD)");
            RunHiddenCmd("netsh", "advfirewall firewall delete rule name=\"WMS Local Server 3000\"");
            RunHiddenCmd("netsh", "advfirewall firewall add rule name=\"WMS Local Server 3000\" dir=in action=allow protocol=TCP localport=3000");
        }

        public static void Uninstall()
        {
            try
            {
                StopRunningApp();

                string currentDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');

                string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnkDesktop = Path.Combine(desktopPath, AppName + ".lnk");
                if (File.Exists(lnkDesktop))
                {
                    try { File.Delete(lnkDesktop); } catch { }
                }

                string startMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string lnkStart = Path.Combine(startMenu, AppName + ".lnk");
                if (File.Exists(lnkStart))
                {
                    try { File.Delete(lnkStart); } catch { }
                }

                try
                {
                    Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
                }
                catch
                {
                }

                string script = string.Format("/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{0}\"", currentDir);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = script,
                    CreateNoWindow = true,
                    UseShellExecute = false
                });

                MessageBox.Show(
                    "Đã gỡ cài đặt " + AppName + " thành công.",
                    "Gỡ cài đặt hoàn tất",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Lỗi khi gỡ cài đặt: " + ex.Message,
                    "Thông báo",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        public static void CreateShortcut(string lnkPath, string targetPath, string workDir, string iconPath)
        {
            try
            {
                var link = (IShellLinkW)new ShellLink();
                link.SetPath(targetPath);
                link.SetWorkingDirectory(workDir);
                link.SetDescription(AppName);
                if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
                {
                    link.SetIconLocation(iconPath, 0);
                }
                var file = (System.Runtime.InteropServices.ComTypes.IPersistFile)link;
                file.Save(lnkPath, false);
            }
            catch
            {
            }
        }

        public static bool TestServer(string url, out string message)
        {
            message = "";
            string clean = (url ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(clean))
            {
                message = "Chưa nhập địa chỉ máy chủ.";
                return false;
            }
            if (!clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                clean = "http://" + clean;
            }
            if (!clean.ToLowerInvariant().EndsWith("/api/v1"))
            {
                clean += "/api/v1";
            }
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(clean + "/health");
                req.Method = "GET";
                req.Timeout = 3000;
                req.ReadWriteTimeout = 3000;
                req.KeepAlive = false;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode == HttpStatusCode.OK)
                    {
                        message = "Kết nối máy chủ thành công (HTTP 200 OK)!";
                        return true;
                    }
                    message = "Máy chủ phản hồi mã: " + (int)resp.StatusCode;
                    return false;
                }
            }
            catch (Exception ex)
            {
                message = "Không thể kết nối máy chủ: " + ex.Message;
                return false;
            }
        }
    }

    public class SetupWizardForm : Form
    {
        private int _currentStep = 1;
        private Label _lblStepBadge;
        private Label _lblStepTitle;
        private Label _lblStepDesc;

        private Panel _panelStep1;
        private Panel _panelStep2;
        private Panel _panelStep3;

        private TextBox _txtInstallDir;
        private RadioButton _rbOffline;
        private RadioButton _rbOnline;
        private Panel _panelOnline;
        private TextBox _txtServerIp;
        private Label _lblServerTestResult;
        private Button _btnTestConnection;

        private Label _lblSumDir;
        private Label _lblSumMode;
        private Label _lblSumServer;
        private CheckBox _chkLaunchApp;
        private CheckBox _chkDesktopShortcut;

        private Button _btnCancel;
        private Button _btnBack;
        private Button _btnNext;
        private Label _lblStatus;

        public SetupWizardForm()
        {
            Text = "Cài đặt WMS & EAM - Quản lý kho hàng";
            Width = 640;
            Height = 530;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            Font = new Font("Segoe UI", 10f, FontStyle.Regular);
            BackColor = Color.FromArgb(246, 244, 238);

            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream("app_payload.zip"))
                {
                    if (s != null)
                    {
                        using (var za = new ZipArchive(s, ZipArchiveMode.Read, true))
                        {
                            var icoEntry = za.GetEntry("app.ico");
                            if (icoEntry != null)
                            {
                                using (var ms = new MemoryStream())
                                {
                                    using (var es = icoEntry.Open()) es.CopyTo(ms);
                                    ms.Seek(0, SeekOrigin.Begin);
                                    Icon = new Icon(ms);
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            BuildUi();
            UpdateStepView();
        }

        private void BuildUi()
        {
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BackColor = Color.White,
                Padding = new Padding(28, 14, 28, 6)
            };
            _lblStepBadge = new Label
            {
                Dock = DockStyle.Top,
                Height = 0,
                Visible = false
            };
            _lblStepTitle = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Font = new Font("Segoe UI Semibold", 13f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Text = "Chào mừng & Chọn thư mục cài đặt"
            };
            _lblStepDesc = new Label
            {
                Dock = DockStyle.Top,
                Height = 22,
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = Color.FromArgb(68, 77, 94),
                Text = "Trình cài đặt sẽ sao chép tệp ứng dụng vào máy tính của bạn."
            };
            header.Controls.Add(_lblStepDesc);
            header.Controls.Add(_lblStepTitle);

            var body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(28, 16, 28, 16)
            };

            BuildStep1();
            BuildStep2();
            BuildStep3();

            body.Controls.Add(_panelStep3);
            body.Controls.Add(_panelStep2);
            body.Controls.Add(_panelStep1);

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                BackColor = Color.FromArgb(246, 244, 238),
                Padding = new Padding(20, 12, 20, 12)
            };

            _lblStatus = new Label
            {
                Dock = DockStyle.Left,
                Width = 280,
                Font = new Font("Segoe UI", 9f),
                ForeColor = Color.FromArgb(185, 28, 28),
                TextAlign = ContentAlignment.MiddleLeft
            };

            var btnRow = new TableLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 310,
                ColumnCount = 3,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.4f));

            _btnCancel = new Button
            {
                Text = "Hủy",
                Dock = DockStyle.Fill,
                Height = 36,
                FlatStyle = FlatStyle.System
            };
            _btnCancel.Click += (s, e) => Close();

            _btnBack = new Button
            {
                Text = "← Quay lại",
                Dock = DockStyle.Fill,
                Height = 36,
                FlatStyle = FlatStyle.System,
                Visible = false
            };
            _btnBack.Click += (s, e) =>
            {
                if (_currentStep > 1)
                {
                    _currentStep--;
                    UpdateStepView();
                }
            };

            _btnNext = new Button
            {
                Text = "Tiếp tục →",
                Dock = DockStyle.Fill,
                Height = 36,
                FlatStyle = FlatStyle.System
            };
            _btnNext.Click += OnNextClicked;

            btnRow.Controls.Add(_btnCancel, 0, 0);
            btnRow.Controls.Add(_btnBack, 1, 0);
            btnRow.Controls.Add(_btnNext, 2, 0);

            footer.Controls.Add(btnRow);
            footer.Controls.Add(_lblStatus);

            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(header);
        }

        private void BuildStep1()
        {
            _panelStep1 = new Panel { Dock = DockStyle.Fill, Visible = true };

            var lblWelcome = new Label
            {
                Text = "Chào mừng bạn đến với chương trình Cài đặt " + Program.AppName + ".\n\nỨng dụng sẽ được cài đặt vào thư mục dưới đây. Bạn có thể nhấn 'Duyệt...' để thay đổi vị trí nếu cần.",
                Font = new Font("Segoe UI", 10f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Height = 70,
                Dock = DockStyle.Top
            };

            var lblDir = new Label
            {
                Text = "Thư mục cài đặt ứng dụng:",
                Font = new Font("Segoe UI Semibold", 10f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Height = 24,
                Dock = DockStyle.Top
            };

            var dirRow = new Panel { Dock = DockStyle.Top, Height = 36 };
            _txtInstallDir = new TextBox
            {
                Text = Program.DefaultInstallDir,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 10.5f)
            };
            var btnBrowse = new Button
            {
                Text = "Duyệt...",
                Dock = DockStyle.Right,
                Width = 84,
                FlatStyle = FlatStyle.System
            };
            btnBrowse.Click += (s, e) =>
            {
                using (var fbd = new FolderBrowserDialog())
                {
                    fbd.SelectedPath = _txtInstallDir.Text;
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtInstallDir.Text = fbd.SelectedPath;
                    }
                }
            };
            dirRow.Controls.Add(_txtInstallDir);
            dirRow.Controls.Add(btnBrowse);

            _chkDesktopShortcut = new CheckBox
            {
                Text = "Tạo biểu tượng lối tắt trên Màn hình chính (Desktop)",
                Checked = true,
                Font = new Font("Segoe UI", 10f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Height = 32,
                Dock = DockStyle.Top
            };

            _panelStep1.Controls.Add(_chkDesktopShortcut);
            _panelStep1.Controls.Add(new Panel { Height = 12, Dock = DockStyle.Top });
            _panelStep1.Controls.Add(dirRow);
            _panelStep1.Controls.Add(lblDir);
            _panelStep1.Controls.Add(lblWelcome);
        }

        private void BuildStep2()
        {
            _panelStep2 = new Panel { Dock = DockStyle.Fill, Visible = false };

            _rbOffline = new RadioButton
            {
                Text = "Sử dụng Offline",
                Font = new Font("Segoe UI Semibold", 10.5f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Height = 32,
                Dock = DockStyle.Top,
                Checked = true
            };

            _rbOnline = new RadioButton
            {
                Text = "Sử dụng Online",
                Font = new Font("Segoe UI Semibold", 10.5f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Height = 32,
                Dock = DockStyle.Top,
                Checked = false
            };

            _panelOnline = new Panel
            {
                Dock = DockStyle.Top,
                Height = 110,
                BackColor = Color.FromArgb(246, 244, 238),
                Padding = new Padding(16, 12, 16, 12),
                Visible = false
            };

            var lblServerPrompt = new Label
            {
                Text = "Địa chỉ máy chủ Server (IP hoặc Domain) *",
                Font = new Font("Segoe UI Semibold", 9.5f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Height = 22,
                Dock = DockStyle.Top
            };

            var inputRow = new Panel { Dock = DockStyle.Top, Height = 34 };
            _txtServerIp = new TextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 10.5f)
            };
            _btnTestConnection = new Button
            {
                Text = "Kiểm tra kết nối",
                Dock = DockStyle.Right,
                Width = 130,
                FlatStyle = FlatStyle.System
            };
            inputRow.Controls.Add(_txtServerIp);
            inputRow.Controls.Add(_btnTestConnection);

            _lblServerTestResult = new Label
            {
                Text = "Bấm 'Kiểm tra kết nối' để kiểm tra địa chỉ máy chủ.",
                Font = new Font("Segoe UI", 9f),
                ForeColor = Color.FromArgb(98, 107, 124),
                Height = 24,
                Dock = DockStyle.Top,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _btnTestConnection.Click += (s, e) =>
            {
                string target = _txtServerIp.Text.Trim();
                if (string.IsNullOrEmpty(target))
                {
                    _lblServerTestResult.ForeColor = Color.FromArgb(185, 28, 28);
                    _lblServerTestResult.Text = "Vui lòng nhập địa chỉ máy chủ trước.";
                    return;
                }
                _lblServerTestResult.ForeColor = Color.FromArgb(166, 73, 7);
                _lblServerTestResult.Text = "Đang kiểm tra kết nối tới máy chủ...";
                _lblServerTestResult.Refresh();
                string testMsg;
                bool ok = Program.TestServer(target, out testMsg);
                if (ok)
                {
                    _lblServerTestResult.ForeColor = Color.FromArgb(21, 128, 61);
                    _lblServerTestResult.Text = "✓ " + testMsg;
                }
                else
                {
                    _lblServerTestResult.ForeColor = Color.FromArgb(185, 28, 28);
                    _lblServerTestResult.Text = "✗ " + testMsg;
                }
            };

            _panelOnline.Controls.Add(_lblServerTestResult);
            _panelOnline.Controls.Add(inputRow);
            _panelOnline.Controls.Add(lblServerPrompt);

            _rbOffline.CheckedChanged += (s, e) => { _panelOnline.Visible = _rbOnline.Checked; };
            _rbOnline.CheckedChanged += (s, e) => { _panelOnline.Visible = _rbOnline.Checked; };

            _panelStep2.Controls.Add(_panelOnline);
            _panelStep2.Controls.Add(_rbOnline);
            _panelStep2.Controls.Add(new Panel { Height = 10, Dock = DockStyle.Top });
            _panelStep2.Controls.Add(_rbOffline);
        }

        private void BuildStep3()
        {
            _panelStep3 = new Panel { Dock = DockStyle.Fill, Visible = false };

            var summaryBox = new Panel
            {
                Dock = DockStyle.Top,
                Height = 160,
                BackColor = Color.FromArgb(246, 244, 238),
                Padding = new Padding(20, 16, 20, 16)
            };

            _lblSumDir = new Label
            {
                Text = "Thư mục cài đặt: ",
                Font = new Font("Segoe UI", 10f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Height = 28,
                Dock = DockStyle.Top
            };
            _lblSumMode = new Label
            {
                Text = "Chế độ kết nối: ",
                Font = new Font("Segoe UI Semibold", 10f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Height = 28,
                Dock = DockStyle.Top
            };
            _lblSumServer = new Label
            {
                Text = "Máy chủ API: ",
                Font = new Font("Segoe UI", 10f),
                ForeColor = Color.FromArgb(68, 77, 94),
                Height = 28,
                Dock = DockStyle.Top
            };

            _chkLaunchApp = new CheckBox
            {
                Text = "Khởi chạy ứng dụng ngay sau khi cài đặt hoàn tất",
                Checked = true,
                Font = new Font("Segoe UI", 10f),
                ForeColor = Color.FromArgb(22, 27, 38),
                Height = 32,
                Dock = DockStyle.Top
            };

            summaryBox.Controls.Add(_lblSumServer);
            summaryBox.Controls.Add(_lblSumMode);
            summaryBox.Controls.Add(_lblSumDir);

            var lblPrompt = new Label
            {
                Text = "Bấm 'Cài đặt' để bắt đầu sao chép tệp và hoàn tất thiết lập hệ thống.",
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = Color.FromArgb(68, 77, 94),
                Height = 30,
                Dock = DockStyle.Top
            };

            _panelStep3.Controls.Add(_chkLaunchApp);
            _panelStep3.Controls.Add(new Panel { Height = 10, Dock = DockStyle.Top });
            _panelStep3.Controls.Add(lblPrompt);
            _panelStep3.Controls.Add(summaryBox);
        }

        private void UpdateStepView()
        {
            _lblStatus.Text = "";
            if (_currentStep == 1)
            {
                _lblStepBadge.Text = "BƯỚC 1 TRÊN 3";
                _lblStepTitle.Text = "Chào mừng & Chọn thư mục cài đặt";
                _lblStepDesc.Text = "Chọn vị trí lưu trữ thư mục ứng dụng trên máy tính của bạn.";
                _panelStep1.Visible = true;
                _panelStep2.Visible = false;
                _panelStep3.Visible = false;
                _btnBack.Visible = false;
                _btnNext.Text = "Tiếp tục →";
            }
            else if (_currentStep == 2)
            {
                _lblStepBadge.Text = "BƯỚC 2 TRÊN 3";
                _lblStepTitle.Text = "Chế độ hoạt động của phần mềm";
                _lblStepDesc.Text = "Tích chọn sử dụng Offline hoặc Online và cấu hình địa chỉ máy chủ.";
                _panelStep1.Visible = false;
                _panelStep2.Visible = true;
                _panelStep3.Visible = false;
                _btnBack.Visible = true;
                _btnNext.Text = "Tiếp tục →";
            }
            else if (_currentStep == 3)
            {
                _lblStepBadge.Text = "BƯỚC 3 TRÊN 3";
                _lblStepTitle.Text = "Xác nhận & Bắt đầu Cài đặt";
                _lblStepDesc.Text = "Kiểm tra lại toàn bộ thông số đã chọn trước khi tiến hành cài đặt.";
                _panelStep1.Visible = false;
                _panelStep2.Visible = false;
                _panelStep3.Visible = true;
                _btnBack.Visible = true;
                _btnNext.Text = "✓ Cài đặt";

                bool online = _rbOnline.Checked;
                string server = _txtServerIp.Text.Trim();
                _lblSumDir.Text = "Thư mục cài đặt: " + _txtInstallDir.Text.Trim();
                _lblSumMode.Text = "Chế độ vận hành: " + (online ? "Sử dụng Online" : "Sử dụng Offline");
                _lblSumServer.Text = "Máy chủ API: " + (online ? server : "http://127.0.0.1:3000/api/v1 (Cục bộ)");
            }
        }

        private void OnNextClicked(object sender, EventArgs e)
        {
            if (_currentStep == 1)
            {
                string targetDir = _txtInstallDir.Text.Trim();
                if (string.IsNullOrEmpty(targetDir))
                {
                    _lblStatus.Text = "Vui lòng chọn thư mục cài đặt.";
                    return;
                }
                _currentStep = 2;
                UpdateStepView();
            }
            else if (_currentStep == 2)
            {
                if (_rbOnline.Checked)
                {
                    string server = _txtServerIp.Text.Trim();
                    if (string.IsNullOrEmpty(server))
                    {
                        _lblStatus.Text = "Vui lòng nhập địa chỉ máy chủ Online.";
                        _txtServerIp.Focus();
                        return;
                    }
                    string checkMsg;
                    if (!Program.TestServer(server, out checkMsg))
                    {
                        var dr = MessageBox.Show(this,
                            "Chưa thể kết nối tới máy chủ Online:\n" + checkMsg + "\n\nBạn có muốn giữ địa chỉ này và tiếp tục cài đặt không?",
                            "Cảnh báo kết nối máy chủ",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning);
                        if (dr != DialogResult.Yes) return;
                    }
                }
                _currentStep = 3;
                UpdateStepView();
            }
            else if (_currentStep == 3)
            {
                ExecuteInstall();
            }
        }

        private void ExecuteInstall()
        {
            try
            {
                _btnNext.Enabled = false;
                _btnBack.Enabled = false;
                _btnCancel.Enabled = false;
                _lblStatus.ForeColor = Color.FromArgb(37, 99, 235);
                _lblStatus.Text = "Đang sao chép tệp ứng dụng...";
                _lblStatus.Refresh();

                Program.StopRunningApp();

                string installDir = _txtInstallDir.Text.Trim();
                if (!Directory.Exists(installDir))
                {
                    Directory.CreateDirectory(installDir);
                }

                var asm = Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream("app_payload.zip"))
                {
                    if (s == null)
                    {
                        MessageBox.Show(this, "Không tìm thấy gói dữ liệu cài đặt.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        _btnNext.Enabled = true;
                        _btnBack.Enabled = true;
                        _btnCancel.Enabled = true;
                        return;
                    }

                    using (var za = new ZipArchive(s, ZipArchiveMode.Read))
                    {
                        for (int i = 0; i < za.Entries.Count; i++)
                        {
                            var entry = za.Entries[i];
                            if (string.IsNullOrEmpty(entry.Name)) continue;

                            string outPath = Path.Combine(installDir, entry.FullName);
                            string dir = Path.GetDirectoryName(outPath);
                            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                            {
                                Directory.CreateDirectory(dir);
                            }
                            entry.ExtractToFile(outPath, true);
                        }
                    }
                }

                bool isOnline = _rbOnline.Checked;
                string configPath = Path.Combine(installDir, "config.json");
                string serverUrl = _txtServerIp.Text.Trim().TrimEnd('/');
                if (!string.IsNullOrEmpty(serverUrl))
                {
                    if (!serverUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                        !serverUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        serverUrl = "http://" + serverUrl;
                    }
                    if (!serverUrl.ToLowerInvariant().EndsWith("/api/v1")) serverUrl += "/api/v1";
                }

                string targetApiUrl = isOnline ? serverUrl : "http://127.0.0.1:3000/api/v1";
                if (File.Exists(configPath))
                {
                    string json = File.ReadAllText(configPath, Encoding.UTF8);
                    string updatedJson = Regex.Replace(json, "\"ApiUrl\"\\s*:\\s*\"[^\"]*\"", "\"ApiUrl\": \"" + targetApiUrl.Replace("\\", "\\\\") + "\"");
                    File.WriteAllText(configPath, updatedJson, Encoding.UTF8);
                }
                else
                {
                    string defaultJson = "{\n  \"ApiUrl\": \"" + targetApiUrl.Replace("\\", "\\\\") + "\",\n  \"ReaderPower\": 30,\n  \"ReaderBeep\": false,\n  \"ReaderPort\": \"AUTO\",\n  \"ScannerPort\": \"AUTO\",\n  \"ReaderRssiFilter\": 0\n}";
                    File.WriteAllText(configPath, defaultJson, Encoding.UTF8);
                }

                string localDbPath = Path.Combine(installDir, "wms.db");
                if (isOnline && File.Exists(localDbPath))
                {
                    try { File.Delete(localDbPath); } catch { }
                }

                if (!isOnline)
                {
                    _lblStatus.Text = "Đang cấu hình quyền mạng & tường lửa cổng 3000...";
                    _lblStatus.Refresh();
                    Program.ConfigureLocalServerPermissions();
                }

                string targetExe = Path.Combine(installDir, Program.AppExe);
                string iconPath = Path.Combine(installDir, "app.ico");

                if (_chkDesktopShortcut.Checked)
                {
                    string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    string lnkDesktop = Path.Combine(desktopPath, Program.AppName + ".lnk");
                    Program.CreateShortcut(lnkDesktop, targetExe, installDir, iconPath);
                }

                string startMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string lnkStart = Path.Combine(startMenu, Program.AppName + ".lnk");
                Program.CreateShortcut(lnkStart, targetExe, installDir, iconPath);

                try
                {
                    string myLocation = Assembly.GetExecutingAssembly().Location;
                    if (!string.IsNullOrEmpty(myLocation) && File.Exists(myLocation))
                    {
                        string uninstallExe = Path.Combine(installDir, "Uninstall.exe");
                        File.Copy(myLocation, uninstallExe, true);

                        using (var key = Registry.CurrentUser.CreateSubKey(Program.UninstallKey))
                        {
                            if (key != null)
                            {
                                key.SetValue("DisplayName", Program.AppName);
                                key.SetValue("DisplayVersion", "1.0.0");
                                key.SetValue("Publisher", "WMS Solutions");
                                key.SetValue("InstallLocation", installDir);
                                key.SetValue("DisplayIcon", iconPath);
                                key.SetValue("UninstallString", "\"" + uninstallExe + "\" --uninstall");
                                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                            }
                        }
                    }
                }
                catch
                {
                }

                MessageBox.Show(this,
                    "Cài đặt phần mềm thành công!\n\n" +
                    "• Chế độ vận hành: " + (isOnline ? "Online (Máy chủ VPS / Cloud)" : "Offline (Cục bộ nội bộ)") + "\n" +
                    "• Máy chủ API: " + (isOnline ? serverUrl : "http://127.0.0.1:3000/api/v1") + "\n" +
                    "• Thư mục cài đặt: " + installDir + "\n\n" +
                    "Bấm OK để tắt các bước cài đặt và bắt đầu sử dụng.",
                    "Cài đặt hoàn tất",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                if (_chkLaunchApp.Checked && File.Exists(targetExe))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = targetExe,
                            WorkingDirectory = installDir
                        });
                    }
                    catch
                    {
                    }
                }

                Close();
            }
            catch (Exception ex)
            {
                _btnNext.Enabled = true;
                _btnBack.Enabled = true;
                _btnCancel.Enabled = true;
                _lblStatus.ForeColor = Color.FromArgb(185, 28, 28);
                _lblStatus.Text = "Lỗi cài đặt: " + ex.Message;
                MessageBox.Show(this, "Lỗi cài đặt: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}

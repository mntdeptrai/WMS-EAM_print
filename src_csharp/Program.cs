using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: SuppressIldasm]

namespace WmsNative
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
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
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

    public static class SafeThread
    {
        public static bool Run(WaitCallback work, object state = null)
        {
            if (work == null) return false;
            return ThreadPool.QueueUserWorkItem((s) => ExecuteWaitCallback(work, s), state);
        }

        public static bool Run(Action work)
        {
            if (work == null) return false;
            return ThreadPool.QueueUserWorkItem((s) => ExecuteAction(work));
        }

        [HandleProcessCorruptedStateExceptions]
        [SecurityCritical]
        private static void ExecuteWaitCallback(WaitCallback work, object state)
        {
            try
            {
                work(state);
            }
            catch (Exception ex)
            {
                RfidManager.LogToFile("[BG THREAD EX]: " + ex.ToString());
            }
        }

        [HandleProcessCorruptedStateExceptions]
        [SecurityCritical]
        private static void ExecuteAction(Action work)
        {
            try
            {
                work();
            }
            catch (Exception ex)
            {
                RfidManager.LogToFile("[BG THREAD EX]: " + ex.ToString());
            }
        }
    }

    public static class Program
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SetDllDirectory(string lpPathName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        private static void EnableHighDpi()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return;
            }
            catch
            {
            }
            try
            {
                if (SetProcessDpiAwareness(2) == 0) return;
            }
            catch
            {
            }
            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }
        }

        [STAThread]
        public static void Main()
        {
            EnableHighDpi();
            KillExistingInstances();
            EnsureNativeLibraries();
            EnsureDesktopShortcut();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                RfidManager.LogToFile("[UI THREAD EX]: " + (e.Exception != null ? e.Exception.ToString() : "unknown"));
                RfidManager.FlushLogNow();
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                RfidManager.LogToFile("[DOMAIN FATAL]: " + (e.ExceptionObject != null ? e.ExceptionObject.ToString() : "unknown"));
                RfidManager.FlushLogNow();
            };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
            }
            catch
            {
            }
            AppConfig.Load();
            string licReason;
            if (!AppLicenseManager.Instance.ValidateOnStartup(out licReason))
            {
                if (!LicenseActivationDialog.ShowActivation(licReason, null)) return;
            }
            if (ApiClient.Instance.IsLocalEndpoint())
            {
                LocalDatabase.EnsureInitialized();
                LocalDatabase.StartEmbeddedServer(3000);
            }
            try
            {
                Dictionary<string, object> loggedAccount;
                if (!MainForm.AuthenticateStartup(out loggedAccount)) return;
                Application.Run(new MainForm(loggedAccount));
            }
            catch (Exception ex)
            {
                RfidManager.LogToFile("[MAIN FATAL]: " + ex.ToString());
                RfidManager.FlushLogNow();
            }
        }

        private static void KillExistingInstances()
        {
            try
            {
                int currentPid = Process.GetCurrentProcess().Id;
                string currentName = Process.GetCurrentProcess().ProcessName;
                var targetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "WmsDesktop", "WmsDesktop_new" };
                if (!string.IsNullOrEmpty(currentName)) targetNames.Add(currentName);
                bool killedAny = false;
                foreach (string procName in targetNames)
                {
                    var existing = Process.GetProcessesByName(procName);
                    for (int i = 0; i < existing.Length; i++)
                    {
                        if (existing[i].Id != currentPid)
                        {
                            try
                            {
                                existing[i].Kill();
                                existing[i].WaitForExit(1000);
                                killedAny = true;
                            }
                            catch
                            {
                            }
                        }
                    }
                }
                if (killedAny)
                {
                    Thread.Sleep(250);
                }
            }
            catch
            {
            }
        }

        private static void EnsureNativeLibraries()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string targetDir = baseDir;

            bool canWriteBase = true;
            try
            {
                string testFile = Path.Combine(baseDir, ".write_test_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(testFile, "1");
                File.Delete(testFile);
            }
            catch
            {
                canWriteBase = false;
            }

            if (!canWriteBase)
            {
                targetDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WmsDesktop");
                if (!Directory.Exists(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }
            }

            string dllDir = File.Exists(Path.Combine(baseDir, "UHFAPI.dll")) ? baseDir : targetDir;
            SetDllDirectory(dllDir);

            ExtractResource("usb.dll", Path.Combine(targetDir, "usb.dll"), false);
            ExtractResource("UHFAPI.dll", Path.Combine(targetDir, "UHFAPI.dll"), false);
            ExtractResource("WmsDesktop.exe.config", Path.Combine(targetDir, "WmsDesktop.exe.config"), false);
            ExtractResource("app.ico", Path.Combine(targetDir, "app.ico"), false);
            ExtractResource("logo.png", Path.Combine(targetDir, "logo.png"), false);

            try
            {
                string usbPath = File.Exists(Path.Combine(baseDir, "usb.dll")) ? Path.Combine(baseDir, "usb.dll") : Path.Combine(targetDir, "usb.dll");
                string uhfPath = File.Exists(Path.Combine(baseDir, "UHFAPI.dll")) ? Path.Combine(baseDir, "UHFAPI.dll") : Path.Combine(targetDir, "UHFAPI.dll");
                string printCorePath = File.Exists(Path.Combine(baseDir, "print_core.dll")) ? Path.Combine(baseDir, "print_core.dll") : Path.Combine(targetDir, "print_core.dll");
                if (LoadLibrary(usbPath) == IntPtr.Zero)
                {
                    RfidManager.LogToFile("[NATIVE DLL ERR]: Không nạp được usb.dll (" + usbPath + "), Win32=" + Marshal.GetLastWin32Error());
                }
                if (LoadLibrary(uhfPath) == IntPtr.Zero)
                {
                    RfidManager.LogToFile("[NATIVE DLL ERR]: Không nạp được UHFAPI.dll (" + uhfPath + "), Win32=" + Marshal.GetLastWin32Error());
                }
                if (LoadLibrary(printCorePath) == IntPtr.Zero)
                {
                    RfidManager.LogToFile("[NATIVE DLL ERR]: Không nạp được print_core.dll (" + printCorePath + "), Win32=" + Marshal.GetLastWin32Error());
                }
            }
            catch (Exception ex)
            {
                RfidManager.LogToFile("[NATIVE DLL EX]: " + ex.Message);
            }
        }

        private static void EnsureDesktopShortcut()
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return;

                string workDir = Path.GetDirectoryName(exePath);
                string icoPath = Path.Combine(workDir, "app.ico");
                string iconFile = File.Exists(icoPath) ? icoPath : exePath;

                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(desktopDir) || !Directory.Exists(desktopDir)) return;

                string lnkPath = Path.Combine(desktopDir, "WMS & EAM - Quản lý kho hàng.lnk");
                IShellLinkW link = (IShellLinkW)new ShellLink();
                link.SetPath(exePath);
                link.SetWorkingDirectory(workDir);
                link.SetIconLocation(iconFile, 0);
                link.SetDescription("Hệ thống Quản lý Kho hàng RFID (WMS & EAM)");
                ((IPersistFile)link).Save(lnkPath, false);
            }
            catch
            {
            }
        }

        private static void ExtractResource(string name, string destPath, bool alwaysSync)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var src = asm.GetManifestResourceStream(name))
                {
                    if (src == null) return;
                    if (!alwaysSync && File.Exists(destPath) && new FileInfo(destPath).Length > 0) return;
                    using (var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                    {
                        src.CopyTo(dst);
                    }
                }
            }
            catch
            {
            }
        }
    }
}


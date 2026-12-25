using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace WmsNative
{
    public static class AppUpdater
    {
        private const string LatestReleaseApiUrl = "https://api.github.com/repos/mntdeptrai/WMS-EAM_print/releases/latest";
        private const string WindowsAssetName = "WMS-EAM-Windows-Setup.exe";
        private static int _started;

        public static void CheckInBackground(Form hostForm)
        {
            if (hostForm == null) return;
            if (Interlocked.Exchange(ref _started, 1) != 0) return;

            var worker = new Thread(() =>
            {
                try
                {
                    Thread.Sleep(3000);
                    RunCheckAndDownload(hostForm);
                }
                catch
                {
                }
            })
            { IsBackground = true };
            worker.Start();
        }

        private static Version GetCurrentVersion()
        {
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
            catch
            {
            }
            return new Version(1, 0, 0);
        }

        private static Version ParseTagVersion(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            string clean = tag.Trim().TrimStart('v', 'V');
            int dash = clean.IndexOf('-');
            if (dash > 0) clean = clean.Substring(0, dash);
            string[] parts = clean.Split('.');
            if (parts.Length < 2) return null;
            int maj, min, pat = 0;
            if (!int.TryParse(parts[0], out maj) || !int.TryParse(parts[1], out min)) return null;
            if (parts.Length >= 3) int.TryParse(parts[2], out pat);
            return new Version(maj, min, pat);
        }

        private static void RunCheckAndDownload(Form hostForm)
        {
            ApiClient.EnsureTls12();
            var req = (HttpWebRequest)WebRequest.Create(LatestReleaseApiUrl);
            req.Method = "GET";
            req.Accept = "application/vnd.github+json";
            req.UserAgent = "WMS-EAM-Updater";
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;

            string json;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var reader = new StreamReader(resp.GetResponseStream()))
            {
                json = reader.ReadToEnd();
            }

            var ser = new JavaScriptSerializer { MaxJsonLength = 4194304 };
            var release = ser.Deserialize<Dictionary<string, object>>(json);
            if (release == null || !release.ContainsKey("tag_name")) return;

            string tagName = Convert.ToString(release["tag_name"]) ?? "";
            Version remoteVer = ParseTagVersion(tagName);
            Version localVer = GetCurrentVersion();
            if (remoteVer == null || remoteVer <= localVer) return;

            string downloadUrl = null;
            if (release.ContainsKey("assets") && release["assets"] is ArrayList)
            {
                var assets = (ArrayList)release["assets"];
                for (int i = 0; i < assets.Count; i++)
                {
                    var asset = assets[i] as Dictionary<string, object>;
                    if (asset == null) continue;
                    string name = Convert.ToString(asset.ContainsKey("name") ? asset["name"] : "") ?? "";
                    if (string.Equals(name, WindowsAssetName, StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = Convert.ToString(asset.ContainsKey("browser_download_url") ? asset["browser_download_url"] : "");
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(downloadUrl) || !downloadUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string safeTag = tagName.Trim().Replace("/", "_").Replace("\\", "_").Replace(" ", "_");
            string tempInstaller = Path.Combine(Path.GetTempPath(), "WMS-EAM-Update-" + safeTag + ".exe");
            string tempPart = tempInstaller + ".part";

            using (var wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "WMS-EAM-Updater");
                wc.DownloadFile(downloadUrl, tempPart);
            }

            var fi = new FileInfo(tempPart);
            if (!fi.Exists || fi.Length < 100 * 1024)
            {
                try { File.Delete(tempPart); } catch { }
                return;
            }

            byte[] magic = new byte[2];
            using (var fs = File.OpenRead(tempPart))
            {
                if (fs.Read(magic, 0, 2) != 2 || magic[0] != (byte)'M' || magic[1] != (byte)'Z')
                {
                    try { File.Delete(tempPart); } catch { }
                    return;
                }
            }

            if (File.Exists(tempInstaller))
            {
                try { File.Delete(tempInstaller); } catch { }
            }
            File.Move(tempPart, tempInstaller);

            if (hostForm.IsDisposed || !hostForm.IsHandleCreated) return;
            hostForm.BeginInvoke(new Action(() =>
            {
                if (hostForm.IsDisposed) return;
                var dr = MessageBox.Show(
                    hostForm,
                    "Đã tải xong bản cập nhật mới " + tagName + " (hiện tại v" + localVer.Major + "." + localVer.Minor + "." + localVer.Build + ").\r\n\r\nBạn có muốn tự động cập nhật và khởi động lại ứng dụng ngay không?",
                    "Cập nhật phiên bản mới",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (dr != DialogResult.Yes) return;

                string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
                Process.Start(new ProcessStartInfo
                {
                    FileName = tempInstaller,
                    Arguments = "--silent-update --dir \"" + baseDir + "\"",
                    UseShellExecute = true
                });
                Application.Exit();
            }));
        }
    }
}

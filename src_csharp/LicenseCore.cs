using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace WmsNative
{
    public class AppLicenseCertificate
    {
        public string licenseKey { get; set; }
        public string customerName { get; set; }
        public string productCode { get; set; }
        public string machineId { get; set; }
        public string expiresAt { get; set; }
        public string issuedAtUtc { get; set; }
        public string offlineUntilUtc { get; set; }
        public int offlineGraceDays { get; set; }
        public string signature { get; set; }
        public string serverUrl { get; set; }
        public string lastVerifiedUtc { get; set; }
        public string lastSeenUtc { get; set; }
    }

    public static class MachineFingerprint
    {
        private static string _cachedMachineId;

        public static string GetMachineId()
        {
            if (!string.IsNullOrEmpty(_cachedMachineId))
            {
                return _cachedMachineId;
            }
            string guid = ReadMachineGuid();
            string raw = string.Format(
                CultureInfo.InvariantCulture,
                "{0}|{1}|{2}",
                guid,
                (Environment.MachineName ?? "").Trim().ToUpperInvariant(),
                Environment.ProcessorCount);
            using (var sha = new SHA256Managed())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                var sb = new StringBuilder("PC-");
                for (int i = 0; i < 8; i++)
                {
                    if (i > 0 && i % 2 == 0) sb.Append('-');
                    sb.Append(hash[i].ToString("X2", CultureInfo.InvariantCulture));
                }
                _cachedMachineId = sb.ToString();
                return _cachedMachineId;
            }
        }

        private static string ReadMachineGuid()
        {
            string val = ReadMachineGuidFromView(RegistryView.Registry64);
            if (!string.IsNullOrEmpty(val)) return val;
            val = ReadMachineGuidFromView(RegistryView.Registry32);
            if (!string.IsNullOrEmpty(val)) return val;
            return (Environment.MachineName ?? "UNKNOWN").Trim().ToUpperInvariant();
        }

        private static string ReadMachineGuidFromView(RegistryView view)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var subKey = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                {
                    if (subKey == null) return "";
                    object v = subKey.GetValue("MachineGuid");
                    return v != null ? v.ToString().Trim().ToUpperInvariant() : "";
                }
            }
            catch
            {
                return "";
            }
        }
    }

    public sealed class AppLicenseManager
    {
        public const string ProductCode = "WMS_DESKTOP";
        public const string AppVersion = "2.0.0";
        private const string PublicKeyXml = "<RSAKeyValue><Modulus>qNRbLb4OsE//8Dd2Cc7UB5QryBZbsdy4pXyiwLobTfZeIB2f/lD6GaZIGxvklafBfse86xJQ6vbquVuMkKZ3PyMb818m0G24W8UuIvCZOLLXcYez/cjI/o7aDMnXYa3RRR7DIXHA425bT9a1BiDWaKIOtbxK7xBpQEcVu4g+ChixUiZXDA9hRfZdqlHRk/LNHFBwbDzF0dOvtzlj2kpKClSJJ9WifRyMzrB2zvHqnwlUB86JTMvGimcrOj80x9aL0DHJfuR6Q2kCjvwnlYblwUOTGtpmapvQo7Z+05GpomyfvcheY8neZb7eS7iUBBG+H3yqKsaFJCoudPGx0goWHw==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        private static readonly byte[] StorageEntropy = Encoding.UTF8.GetBytes("WmsNative.AppLicense.v2");

        private static AppLicenseManager _instance;
        private static readonly object _sync = new object();

        public static AppLicenseManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_sync)
                    {
                        if (_instance == null)
                        {
                            _instance = new AppLicenseManager();
                        }
                    }
                }
                return _instance;
            }
        }

        private readonly object _stateLock = new object();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 4194304 };
        private AppLicenseCertificate _currentCert;
        private bool _isOfflineGraceMode;

        private AppLicenseManager()
        {
            LoadLocalCertificate();
        }

        public AppLicenseCertificate CurrentCertificate
        {
            get
            {
                lock (_stateLock)
                {
                    return _currentCert;
                }
            }
        }

        public bool IsActivated
        {
            get
            {
                lock (_stateLock)
                {
                    return _currentCert != null && VerifyCertificateSignature(_currentCert);
                }
            }
        }

        public bool IsOfflineGraceMode
        {
            get
            {
                lock (_stateLock)
                {
                    return _isOfflineGraceMode;
                }
            }
        }

        private static string GetLicenseFilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WMS");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return Path.Combine(dir, "app_license.dat");
        }

        private void LoadLocalCertificate()
        {
            lock (_stateLock)
            {
                _currentCert = null;
                try
                {
                    string path = GetLicenseFilePath();
                    if (!File.Exists(path)) return;
                    byte[] encrypted = File.ReadAllBytes(path);
                    byte[] raw = ProtectedData.Unprotect(encrypted, StorageEntropy, DataProtectionScope.LocalMachine);
                    string json = Encoding.UTF8.GetString(raw);
                    var cert = _json.Deserialize<AppLicenseCertificate>(json);
                    if (cert != null && !string.IsNullOrEmpty(cert.licenseKey))
                    {
                        _currentCert = cert;
                    }
                }
                catch
                {
                    _currentCert = null;
                }
            }
        }

        private void SaveLocalCertificate(AppLicenseCertificate cert)
        {
            lock (_stateLock)
            {
                _currentCert = cert;
                if (cert == null)
                {
                    DeleteLocalCertificateFile();
                    return;
                }
                string json = _json.Serialize(cert);
                byte[] raw = Encoding.UTF8.GetBytes(json);
                byte[] encrypted = ProtectedData.Protect(raw, StorageEntropy, DataProtectionScope.LocalMachine);
                File.WriteAllBytes(GetLicenseFilePath(), encrypted);
            }
        }

        private static void DeleteLocalCertificateFile()
        {
            try
            {
                string path = GetLicenseFilePath();
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        public void ClearLocalLicense()
        {
            lock (_stateLock)
            {
                _currentCert = null;
                _isOfflineGraceMode = false;
                DeleteLocalCertificateFile();
            }
        }

        private static string B64Utf8(string s)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? ""));
        }

        public static string BuildCanonicalPayload(AppLicenseCertificate cert)
        {
            return string.Join("|", new[]
            {
                "WMS_APP_LIC_V2",
                B64Utf8(cert.licenseKey),
                B64Utf8(cert.customerName),
                B64Utf8(cert.productCode),
                B64Utf8(cert.machineId),
                B64Utf8(cert.expiresAt),
                B64Utf8(cert.issuedAtUtc),
                B64Utf8(cert.offlineUntilUtc),
                cert.offlineGraceDays.ToString(CultureInfo.InvariantCulture)
            });
        }

        public static bool VerifyCertificateSignature(AppLicenseCertificate cert)
        {
            if (cert == null || string.IsNullOrEmpty(cert.signature)) return false;
            try
            {
                string payload = BuildCanonicalPayload(cert);
                byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
                byte[] sigBytes = Convert.FromBase64String(cert.signature.Trim());
                var csp = new CspParameters { ProviderType = 24 };
                using (var rsa = new RSACryptoServiceProvider(csp))
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.FromXmlString(PublicKeyXml);
                    using (var sha = new SHA256Managed())
                    {
                        return rsa.VerifyData(payloadBytes, sha, sigBytes);
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool TryParseUtc(string s, out DateTime dt)
        {
            return DateTime.TryParseExact(
                (s ?? "").Trim(),
                new[] { "yyyy-MM-ddTHH:mm:ssZ", "yyyy-MM-ddTHH:mm:ss.fffZ" },
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out dt);
        }

        private static bool TryParseDate(string s, out DateTime dt)
        {
            return DateTime.TryParseExact(
                (s ?? "").Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out dt);
        }

        public string GetMaskedKey()
        {
            var cert = CurrentCertificate;
            if (cert == null || string.IsNullOrEmpty(cert.licenseKey)) return "-";
            string k = cert.licenseKey.Trim();
            if (k.Length <= 8) return k;
            return k.Substring(0, 4) + "-****-****-" + k.Substring(k.Length - 4);
        }

        public string GetStatusSummary()
        {
            var cert = CurrentCertificate;
            if (cert == null)
            {
                return "Chưa kích hoạt bản quyền ứng dụng.";
            }
            string modeText = _isOfflineGraceMode ? "Offline tạm thời (cần kết nối Internet)" : "Đã xác thực online";
            return string.Format(
                CultureInfo.InvariantCulture,
                "Khách hàng: {0}  ·  Key: {1}\r\nMã máy: {2}  ·  Hạn dùng: {3}  ·  {4}",
                string.IsNullOrEmpty(cert.customerName) ? "-" : cert.customerName,
                GetMaskedKey(),
                MachineFingerprint.GetMachineId(),
                string.IsNullOrEmpty(cert.expiresAt) ? "-" : cert.expiresAt,
                modeText);
        }

        private static string NormalizeServerUrl(string url)
        {
            string u = (url ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(u))
            {
                u = (AppConfig.CurrentLicenseServerUrl ?? "https://nhatminh.tech").Trim().TrimEnd('/');
            }
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                u = "https://" + u;
            }
            return u;
        }

        private bool PostJson(string fullUrl, Dictionary<string, object> payload, int timeoutMs, out Dictionary<string, object> result, out string networkError)
        {
            result = null;
            networkError = "";
            try
            {
                string bodyJson = _json.Serialize(payload);
                byte[] bytes = Encoding.UTF8.GetBytes(bodyJson);
                var req = (HttpWebRequest)WebRequest.Create(fullUrl);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Accept = "application/json";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.KeepAlive = false;
                req.ContentLength = bytes.Length;
                using (var s = req.GetRequestStream())
                {
                    s.Write(bytes, 0, bytes.Length);
                }
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string raw = reader.ReadToEnd();
                    result = _json.Deserialize<Dictionary<string, object>>(raw);
                    return true;
                }
            }
            catch (WebException we)
            {
                if (we.Response != null)
                {
                    try
                    {
                        using (var reader = new StreamReader(we.Response.GetResponseStream(), Encoding.UTF8))
                        {
                            string raw = reader.ReadToEnd();
                            result = _json.Deserialize<Dictionary<string, object>>(raw);
                            if (result != null) return true;
                        }
                    }
                    catch
                    {
                    }
                }
                networkError = "Không thể kết nối máy chủ bản quyền: " + we.Message;
                return false;
            }
            catch (Exception ex)
            {
                networkError = "Lỗi kết nối máy chủ bản quyền: " + ex.Message;
                return false;
            }
        }

        private static string DictStr(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return "";
            return dict[key].ToString();
        }

        private static int DictInt(Dictionary<string, object> dict, string key, int fallback)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return fallback;
            int val;
            return int.TryParse(dict[key].ToString(), out val) ? val : fallback;
        }

        private static bool DictBool(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return false;
            if (dict[key] is bool) return (bool)dict[key];
            bool b;
            return bool.TryParse(dict[key].ToString(), out b) && b;
        }

        private AppLicenseCertificate ParseCertificateFromResponse(Dictionary<string, object> resp, string serverUrl)
        {
            if (resp == null || !resp.ContainsKey("certificate")) return null;
            var certDict = resp["certificate"] as Dictionary<string, object>;
            if (certDict == null) return null;
            string nowUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            return new AppLicenseCertificate
            {
                licenseKey = DictStr(certDict, "licenseKey").Trim().ToUpperInvariant(),
                customerName = DictStr(certDict, "customerName"),
                productCode = DictStr(certDict, "productCode"),
                machineId = DictStr(certDict, "machineId").Trim().ToUpperInvariant(),
                expiresAt = DictStr(certDict, "expiresAt"),
                issuedAtUtc = DictStr(certDict, "issuedAtUtc"),
                offlineUntilUtc = DictStr(certDict, "offlineUntilUtc"),
                offlineGraceDays = DictInt(certDict, "offlineGraceDays", 7),
                signature = DictStr(certDict, "signature"),
                serverUrl = serverUrl,
                lastVerifiedUtc = nowUtc,
                lastSeenUtc = nowUtc
            };
        }

        public bool ActivateOnline(string serverUrl, string licenseKey, out string message)
        {
            string normUrl = NormalizeServerUrl(serverUrl);
            string normKey = (licenseKey ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(normKey))
            {
                message = "Vui lòng nhập License Key.";
                return false;
            }

            string machineId = MachineFingerprint.GetMachineId();
            var payload = new Dictionary<string, object>
            {
                { "licenseKey", normKey },
                { "machineId", machineId },
                { "machineName", (Environment.MachineName ?? "").Trim() },
                { "osInfo", Environment.OSVersion.VersionString },
                { "appVersion", AppVersion },
                { "productCode", ProductCode }
            };

            Dictionary<string, object> resp;
            string netErr;
            if (!PostJson(normUrl + "/api/v1/license/activate", payload, 7000, out resp, out netErr))
            {
                message = netErr;
                return false;
            }

            if (!DictBool(resp, "valid"))
            {
                string serverMsg = DictStr(resp, "message");
                if (string.IsNullOrEmpty(serverMsg)) serverMsg = DictStr(resp, "detail");
                message = string.IsNullOrEmpty(serverMsg) ? "Kích hoạt bản quyền thất bại." : serverMsg;
                return false;
            }

            var cert = ParseCertificateFromResponse(resp, normUrl);
            if (cert == null ||
                !string.Equals(cert.machineId, machineId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(cert.productCode, ProductCode, StringComparison.OrdinalIgnoreCase) ||
                !VerifyCertificateSignature(cert))
            {
                message = "Chứng chỉ bản quyền từ máy chủ không hợp lệ hoặc sai chữ ký số.";
                return false;
            }

            AppConfig.CurrentLicenseServerUrl = normUrl;
            AppConfig.Save();
            SaveLocalCertificate(cert);
            lock (_stateLock)
            {
                _isOfflineGraceMode = false;
            }
            message = "Kích hoạt bản quyền thành công.";
            return true;
        }

        public bool ActivateByMachineOnline(string serverUrl, out string message)
        {
            string normUrl = NormalizeServerUrl(serverUrl);
            string machineId = MachineFingerprint.GetMachineId();
            var payload = new Dictionary<string, object>
            {
                { "machineId", machineId },
                { "machineName", (Environment.MachineName ?? "").Trim() },
                { "osInfo", Environment.OSVersion.VersionString },
                { "appVersion", AppVersion },
                { "productCode", ProductCode }
            };

            Dictionary<string, object> resp;
            string netErr;
            if (!PostJson(normUrl + "/api/v1/license/activate-by-machine", payload, 7000, out resp, out netErr))
            {
                message = netErr;
                return false;
            }

            if (!DictBool(resp, "valid"))
            {
                string serverMsg = DictStr(resp, "message");
                if (string.IsNullOrEmpty(serverMsg)) serverMsg = DictStr(resp, "detail");
                message = string.IsNullOrEmpty(serverMsg) ? "Mã thiết bị chưa được cấp bản quyền." : serverMsg;
                return false;
            }

            var cert = ParseCertificateFromResponse(resp, normUrl);
            if (cert == null ||
                !string.Equals(cert.machineId, machineId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(cert.productCode, ProductCode, StringComparison.OrdinalIgnoreCase) ||
                !VerifyCertificateSignature(cert))
            {
                message = "Chứng chỉ bản quyền từ máy chủ không hợp lệ hoặc sai chữ ký số.";
                return false;
            }

            AppConfig.CurrentLicenseServerUrl = normUrl;
            AppConfig.Save();
            SaveLocalCertificate(cert);
            lock (_stateLock)
            {
                _isOfflineGraceMode = false;
            }
            message = "Kích hoạt bản quyền thành công.";
            return true;
        }

        public bool WaitForMachineActivationOnline(string serverUrl, int timeoutMs, out bool isPending, out string message)
        {
            isPending = false;
            string normUrl = NormalizeServerUrl(serverUrl);
            string machineId = MachineFingerprint.GetMachineId();
            var payload = new Dictionary<string, object>
            {
                { "machineId", machineId },
                { "machineName", (Environment.MachineName ?? "").Trim() },
                { "osInfo", Environment.OSVersion.VersionString },
                { "appVersion", AppVersion },
                { "productCode", ProductCode },
                { "timeoutMs", timeoutMs }
            };

            Dictionary<string, object> resp;
            string netErr;
            if (!PostJson(normUrl + "/api/v1/license/wait-activation", payload, timeoutMs + 5000, out resp, out netErr))
            {
                message = netErr;
                return false;
            }

            if (!DictBool(resp, "valid"))
            {
                isPending = DictBool(resp, "pending");
                string serverMsg = DictStr(resp, "message");
                if (string.IsNullOrEmpty(serverMsg)) serverMsg = DictStr(resp, "detail");
                message = string.IsNullOrEmpty(serverMsg) ? "Đang chờ cấp quyền..." : serverMsg;
                return false;
            }

            var cert = ParseCertificateFromResponse(resp, normUrl);
            if (cert == null ||
                !string.Equals(cert.machineId, machineId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(cert.productCode, ProductCode, StringComparison.OrdinalIgnoreCase) ||
                !VerifyCertificateSignature(cert))
            {
                message = "Chứng chỉ bản quyền từ máy chủ không hợp lệ.";
                return false;
            }

            AppConfig.CurrentLicenseServerUrl = normUrl;
            AppConfig.Save();
            SaveLocalCertificate(cert);
            lock (_stateLock)
            {
                _isOfflineGraceMode = false;
            }
            message = "Kích hoạt bản quyền thành công.";
            return true;
        }

        public bool ReverifyOnline(out string message, out bool revokedByServer)
        {
            revokedByServer = false;
            var cert = CurrentCertificate;
            if (cert == null)
            {
                message = "Ứng dụng chưa được kích hoạt bản quyền.";
                return false;
            }

            string serverUrl = NormalizeServerUrl(!string.IsNullOrEmpty(cert.serverUrl) ? cert.serverUrl : AppConfig.CurrentLicenseServerUrl);
            string machineId = MachineFingerprint.GetMachineId();
            var payload = new Dictionary<string, object>
            {
                { "licenseKey", cert.licenseKey },
                { "machineId", machineId },
                { "appVersion", AppVersion },
                { "productCode", ProductCode }
            };

            Dictionary<string, object> resp;
            string netErr;
            if (!PostJson(serverUrl + "/api/v1/license/verify", payload, 5000, out resp, out netErr))
            {
                message = netErr;
                return false;
            }

            if (!DictBool(resp, "valid"))
            {
                revokedByServer = true;
                string serverMsg = DictStr(resp, "message");
                if (string.IsNullOrEmpty(serverMsg)) serverMsg = DictStr(resp, "detail");
                ClearLocalLicense();
                message = string.IsNullOrEmpty(serverMsg) ? "Bản quyền đã bị thu hồi hoặc hết hạn." : serverMsg;
                return false;
            }

            var refreshed = ParseCertificateFromResponse(resp, serverUrl);
            if (refreshed == null ||
                !string.Equals(refreshed.machineId, machineId, StringComparison.OrdinalIgnoreCase) ||
                !VerifyCertificateSignature(refreshed))
            {
                message = "Chữ ký xác thực từ máy chủ không hợp lệ.";
                return false;
            }

            SaveLocalCertificate(refreshed);
            lock (_stateLock)
            {
                _isOfflineGraceMode = false;
            }
            message = "Đã xác thực bản quyền trực tuyến thành công.";
            return true;
        }

        public bool ValidateOnStartup(out string reason)
        {
            LoadLocalCertificate();
            var cert = CurrentCertificate;
            if (cert == null)
            {
                string autoMsg;
                if (ActivateByMachineOnline(AppConfig.CurrentLicenseServerUrl, out autoMsg))
                {
                    reason = "";
                    return true;
                }
                reason = "Ứng dụng chưa được kích hoạt bản quyền.";
                return false;
            }

            string machineId = MachineFingerprint.GetMachineId();
            if (!string.Equals(cert.productCode, ProductCode, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(cert.machineId, machineId, StringComparison.OrdinalIgnoreCase) ||
                !VerifyCertificateSignature(cert))
            {
                ClearLocalLicense();
                reason = "Dữ liệu bản quyền trên máy không hợp lệ hoặc không khớp thiết bị.";
                return false;
            }

            string verifyMsg;
            bool revoked;
            if (ReverifyOnline(out verifyMsg, out revoked))
            {
                reason = "";
                return true;
            }

            if (revoked)
            {
                reason = verifyMsg;
                return false;
            }

            DateTime nowUtc = DateTime.UtcNow;
            DateTime lastSeen;
            if (TryParseUtc(cert.lastSeenUtc, out lastSeen) && nowUtc < lastSeen.AddHours(-2))
            {
                reason = "Đồng hồ hệ thống bị chỉnh lùi. Vui lòng đồng bộ giờ và kết nối Internet để xác thực bản quyền.";
                return false;
            }

            DateTime expDate;
            if (!TryParseDate(cert.expiresAt, out expDate) || nowUtc.Date > expDate.Date)
            {
                reason = "Bản quyền ứng dụng đã hết hạn (" + cert.expiresAt + ").";
                return false;
            }

            DateTime offlineUntil;
            if (!TryParseUtc(cert.offlineUntilUtc, out offlineUntil) || nowUtc > offlineUntil)
            {
                reason = "Đã hết thời gian chạy offline (" + cert.offlineGraceDays + " ngày). Vui lòng kết nối Internet để xác thực lại bản quyền.";
                return false;
            }

            cert.lastSeenUtc = nowUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            SaveLocalCertificate(cert);
            lock (_stateLock)
            {
                _isOfflineGraceMode = true;
            }
            reason = "";
            return true;
        }

        public bool DeactivateOnline(out string message)
        {
            var cert = CurrentCertificate;
            if (cert == null)
            {
                ClearLocalLicense();
                message = "Đã xóa bản quyền cục bộ.";
                return true;
            }

            string serverUrl = NormalizeServerUrl(!string.IsNullOrEmpty(cert.serverUrl) ? cert.serverUrl : AppConfig.CurrentLicenseServerUrl);
            var payload = new Dictionary<string, object>
            {
                { "licenseKey", cert.licenseKey },
                { "machineId", MachineFingerprint.GetMachineId() }
            };

            Dictionary<string, object> resp;
            string netErr;
            bool sent = PostJson(serverUrl + "/api/v1/license/deactivate", payload, 5000, out resp, out netErr);
            ClearLocalLicense();
            if (!sent)
            {
                message = "Đã xóa bản quyền trên máy này (không kết nối được server để giải phóng slot tự động).";
                return true;
            }
            message = "Đã hủy kích hoạt bản quyền trên máy này và giải phóng slot.";
            return true;
        }
    }
}

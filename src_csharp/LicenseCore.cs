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
        private const string TrustedLicenseHost = "nhatminh.tech";
        private const string DefaultTrustedServerUrl = "https://nhatminh.tech";
        private const string ExpectedKeyFingerprintHex = "117D6978BE090AEBD695F149664EA778B846C30373A0C7A50F2FE088539FF9CE";
        private static readonly string[] ObfuscatedModulusChunks = new[]
        {
            "557E38F52F40B7B34A92ECE640C82BB3F9F15B5E5A4F6BD480EEE9C043AD22D2C36A1E674F3EDD85F34AE0AB8DB33895733D0F8333CEBDFA2F0B30AC09F078FB",
            "9E71D0C777DEAA042EE7B572F95F87C6FAEBD4BB3C76BFD26B8807096E1782351814009900EE04324E8D6DC52FC6897C6FB4C694ABB107A5C5353E5BD128C59C",
            "CC78C50F1DC1E639C3BFF14118158DF9F10A63A4BDBBE63F0AA5F2E3A37CA5AE4943A4AD9393BB901B320DFE184C80DDD97DFD61EDD511062219D19F2D1159CF",
            "EDDB6A6635F40455F72CE7F71CC0DA35EE89C95227546C7CC664F593A85F0D0842378B669267B9B92B9C70483D62CE2A52465982A75BB3662B865AD10B9C591B"
        };
        private static readonly byte[] RsaExponent = new byte[] { 0x01, 0x00, 0x01 };
        private static readonly byte[] StorageEntropy = Encoding.UTF8.GetBytes("WmsNative.AppLicense.v2");
        private static readonly byte[] EnvelopeMagic = new byte[] { (byte)'W', (byte)'M', (byte)'L', (byte)'2' };
        private const string ShadowRegistryPath = @"SOFTWARE\WMSNative";
        private const string ShadowRegistryValue = "SyncState";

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
                    return IsCertificateLocallyValid(_currentCert);
                }
            }
        }

        public const int FlagWms = 1;
        public const int FlagPos = 2;
        public const int FlagPrint = 4;

        public static int GetFlagsForProductCode(string productCode)
        {
            string norm = (productCode ?? "").Trim().ToUpperInvariant();
            if (norm == "WMS" || norm == "WMS_ONLY") return FlagWms;
            if (norm == "WMS_POS" || norm == "WMS_NOPRINT") return FlagWms | FlagPos;
            if (norm == "WMS_PRINT") return FlagWms | FlagPrint;
            if (norm == "WMS_DESKTOP" || norm == "WMS_FULL") return FlagWms | FlagPos | FlagPrint;
            return 0;
        }

        public static bool IsSupportedProductCode(string productCode)
        {
            return GetFlagsForProductCode(productCode) != 0;
        }

        public string ActiveProductCode
        {
            get
            {
                var cert = CurrentCertificate;
                string code = cert != null ? (cert.productCode ?? "").Trim().ToUpperInvariant() : "";
                return IsSupportedProductCode(code) ? code : ProductCode;
            }
        }

        public int ActiveFeatureFlags
        {
            get
            {
                var cert = CurrentCertificate;
                if (cert == null) return 0;
                int certFlags = GetFlagsForProductCode(cert.productCode);
                int nativeFlags = RustPrintCore.GetLicenseFlags();
                return nativeFlags != 0 ? (certFlags & nativeFlags) : certFlags;
            }
        }

        public bool HasPosFeature
        {
            get { return (ActiveFeatureFlags & FlagPos) != 0; }
        }

        public bool HasPrintFeature
        {
            get { return (ActiveFeatureFlags & FlagPrint) != 0; }
        }

        public string GetBrandSubtitle()
        {
            string code = ActiveProductCode;
            if (code == "WMS" || code == "WMS_ONLY") return "WMS";
            if (code == "WMS_POS" || code == "WMS_NOPRINT") return "WMS & POS";
            if (code == "WMS_PRINT") return "WMS & PRINT";
            return "WMS & EAM";
        }

        public string GetPackageDisplayName()
        {
            string code = ActiveProductCode;
            if (code == "WMS" || code == "WMS_ONLY") return "Gói Kho (WMS)";
            if (code == "WMS_POS" || code == "WMS_NOPRINT") return "Gói Kho + Bán hàng (WMS & POS)";
            if (code == "WMS_PRINT") return "Gói Kho + In tem RFID (WMS & Print)";
            return "Gói Full (WMS & EAM)";
        }

        public string GetDefaultTab()
        {
            return HasPosFeature ? "pos" : "catalog";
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

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static byte[] HexToBytes(string hex)
        {
            if (string.IsNullOrEmpty(hex) || (hex.Length & 1) != 0) return null;
            int len = hex.Length / 2;
            byte[] res = new byte[len];
            for (int i = 0; i < len; i++)
            {
                res[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }
            return res;
        }

        private static byte[] ResolvePublicKeyModulus()
        {
            try
            {
                string combined = string.Concat(ObfuscatedModulusChunks);
                byte[] enc = HexToBytes(combined);
                if (enc == null || enc.Length != 256) return null;
                byte[] mod = new byte[enc.Length];
                for (int i = 0; i < enc.Length; i++)
                {
                    byte mask = (byte)(((i * 73 + 0xA7) ^ 0x5A) & 0xFF);
                    mod[i] = (byte)(enc[i] ^ mask);
                }
                byte[] expectedFp = HexToBytes(ExpectedKeyFingerprintHex);
                using (var sha = new SHA256Managed())
                {
                    byte[] actualFp = sha.ComputeHash(mod);
                    if (!FixedTimeEquals(actualFp, expectedFp)) return null;
                }
                return mod;
            }
            catch
            {
                return null;
            }
        }

        private static byte[] BuildMachineBoundEntropy()
        {
            string mid = MachineFingerprint.GetMachineId();
            byte[] material = Encoding.UTF8.GetBytes("WmsNative.LicBound.v3|" + mid + "|" + ProductCode);
            using (var sha = new SHA256Managed())
            {
                return sha.ComputeHash(material);
            }
        }

        private static byte[] ComputeEnvelopeMac(byte[] payload)
        {
            byte[] key = BuildMachineBoundEntropy();
            using (var hmac = new HMACSHA256(key))
            {
                return hmac.ComputeHash(payload);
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

        private static DateTime? ReadShadowLastSeenUtc()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(ShadowRegistryPath))
                {
                    if (key == null) return null;
                    byte[] blob = key.GetValue(ShadowRegistryValue) as byte[];
                    if (blob == null || blob.Length < 16) return null;
                    byte[] plain = ProtectedData.Unprotect(blob, BuildMachineBoundEntropy(), DataProtectionScope.CurrentUser);
                    if (plain.Length < 36) return null;
                    byte[] mac = new byte[32];
                    byte[] data = new byte[plain.Length - 32];
                    Buffer.BlockCopy(plain, 0, mac, 0, 32);
                    Buffer.BlockCopy(plain, 32, data, 0, data.Length);
                    if (!FixedTimeEquals(mac, ComputeEnvelopeMac(data))) return null;
                    DateTime dt;
                    if (TryParseUtc(Encoding.UTF8.GetString(data), out dt)) return dt;
                }
            }
            catch
            {
            }
            return null;
        }

        private static void WriteShadowLastSeenUtc(DateTime utc)
        {
            try
            {
                DateTime? existing = ReadShadowLastSeenUtc();
                if (existing.HasValue && existing.Value > utc) utc = existing.Value;
                byte[] data = Encoding.UTF8.GetBytes(utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
                byte[] mac = ComputeEnvelopeMac(data);
                byte[] plain = new byte[32 + data.Length];
                Buffer.BlockCopy(mac, 0, plain, 0, 32);
                Buffer.BlockCopy(data, 0, plain, 32, data.Length);
                byte[] blob = ProtectedData.Protect(plain, BuildMachineBoundEntropy(), DataProtectionScope.CurrentUser);
                using (var key = Registry.CurrentUser.CreateSubKey(ShadowRegistryPath))
                {
                    if (key != null) key.SetValue(ShadowRegistryValue, blob, RegistryValueKind.Binary);
                }
            }
            catch
            {
            }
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
                    string json = null;
                    bool migrated = false;
                    try
                    {
                        byte[] rawV2 = ProtectedData.Unprotect(encrypted, BuildMachineBoundEntropy(), DataProtectionScope.LocalMachine);
                        if (rawV2.Length > 36 &&
                            rawV2[0] == EnvelopeMagic[0] &&
                            rawV2[1] == EnvelopeMagic[1] &&
                            rawV2[2] == EnvelopeMagic[2] &&
                            rawV2[3] == EnvelopeMagic[3])
                        {
                            byte[] mac = new byte[32];
                            byte[] body = new byte[rawV2.Length - 36];
                            Buffer.BlockCopy(rawV2, 4, mac, 0, 32);
                            Buffer.BlockCopy(rawV2, 36, body, 0, body.Length);
                            if (FixedTimeEquals(mac, ComputeEnvelopeMac(body)))
                            {
                                json = Encoding.UTF8.GetString(body);
                            }
                        }
                    }
                    catch
                    {
                    }
                    if (json == null)
                    {
                        byte[] rawLegacy = ProtectedData.Unprotect(encrypted, StorageEntropy, DataProtectionScope.LocalMachine);
                        json = Encoding.UTF8.GetString(rawLegacy);
                        migrated = true;
                    }
                    var cert = _json.Deserialize<AppLicenseCertificate>(json);
                    if (cert != null && !string.IsNullOrEmpty(cert.licenseKey))
                    {
                        _currentCert = cert;
                        if (migrated && VerifyCertificateSignature(cert))
                        {
                            SaveLocalCertificate(cert);
                        }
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
                cert.serverUrl = NormalizeServerUrl(cert.serverUrl);
                string json = _json.Serialize(cert);
                byte[] body = Encoding.UTF8.GetBytes(json);
                byte[] mac = ComputeEnvelopeMac(body);
                byte[] envelope = new byte[4 + 32 + body.Length];
                Buffer.BlockCopy(EnvelopeMagic, 0, envelope, 0, 4);
                Buffer.BlockCopy(mac, 0, envelope, 4, 32);
                Buffer.BlockCopy(body, 0, envelope, 36, body.Length);
                byte[] encrypted = ProtectedData.Protect(envelope, BuildMachineBoundEntropy(), DataProtectionScope.LocalMachine);
                File.WriteAllBytes(GetLicenseFilePath(), encrypted);
                DateTime seenDt;
                if (TryParseUtc(cert.lastSeenUtc, out seenDt))
                {
                    WriteShadowLastSeenUtc(seenDt);
                }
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
                RustPrintCore.ClearLicense();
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

        private static long ToUnixSeconds(DateTime utc)
        {
            return (long)(utc.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        public static bool VerifyCertificateSignature(AppLicenseCertificate cert)
        {
            if (cert == null || string.IsNullOrEmpty(cert.signature)) return false;
            try
            {
                byte[] modulus = ResolvePublicKeyModulus();
                if (modulus == null) return false;
                string payload = BuildCanonicalPayload(cert);
                byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
                byte[] sigBytes = Convert.FromBase64String(cert.signature.Trim());
                var csp = new CspParameters { ProviderType = 24 };
                bool managedOk;
                using (var rsa = new RSACryptoServiceProvider(csp))
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = RsaExponent });
                    using (var sha = new SHA256Managed())
                    {
                        managedOk = rsa.VerifyData(payloadBytes, sha, sigBytes);
                    }
                }
                if (!managedOk) return false;
                var ser = new JavaScriptSerializer();
                string certJson = ser.Serialize(cert);
                return RustPrintCore.VerifyLicenseV2(certJson, cert.machineId ?? "", cert.productCode ?? "", 0);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsCertificateLocallyValid(AppLicenseCertificate cert)
        {
            if (cert == null) return false;
            string machineId = MachineFingerprint.GetMachineId();
            if (!IsSupportedProductCode(cert.productCode)) return false;
            if (!string.Equals(cert.machineId, machineId, StringComparison.OrdinalIgnoreCase)) return false;
            if (!VerifyCertificateSignature(cert)) return false;
            DateTime nowUtc = DateTime.UtcNow;
            DateTime expDate;
            if (!TryParseDate(cert.expiresAt, out expDate) || nowUtc.Date > expDate.Date) return false;
            DateTime offlineUntil;
            if (!TryParseUtc(cert.offlineUntilUtc, out offlineUntil) || nowUtc > offlineUntil) return false;
            DateTime lastSeen;
            if (TryParseUtc(cert.lastSeenUtc, out lastSeen) && nowUtc < lastSeen.AddHours(-2)) return false;
            DateTime? shadow = ReadShadowLastSeenUtc();
            if (shadow.HasValue && nowUtc < shadow.Value.AddHours(-2)) return false;
            var ser = new JavaScriptSerializer();
            return RustPrintCore.VerifyLicenseV2(ser.Serialize(cert), machineId, cert.productCode ?? ProductCode, ToUnixSeconds(nowUtc))
                && RustPrintCore.IsLicenseActive();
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
                "Gói: {0}  ·  Khách hàng: {1}  ·  Key: {2}\r\nMã máy: {3}  ·  Hạn dùng: {4}  ·  {5}",
                GetPackageDisplayName(),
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
                u = (AppConfig.CurrentLicenseServerUrl ?? DefaultTrustedServerUrl).Trim().TrimEnd('/');
            }
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                u = "https://" + u;
            }
            Uri parsed;
            if (!Uri.TryCreate(u, UriKind.Absolute, out parsed))
            {
                return DefaultTrustedServerUrl;
            }
            string host = (parsed.Host ?? "").Trim().ToLowerInvariant();
            bool trusted = host == TrustedLicenseHost || host.EndsWith("." + TrustedLicenseHost, StringComparison.Ordinal);
            if (!trusted || !string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return DefaultTrustedServerUrl;
            }
            return parsed.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        }

        private bool PostJson(string fullUrl, Dictionary<string, object> payload, int timeoutMs, out Dictionary<string, object> result, out string networkError)
        {
            result = null;
            networkError = "";
            try
            {
                ApiClient.EnsureTls12();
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
                !IsSupportedProductCode(cert.productCode) ||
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
                !IsSupportedProductCode(cert.productCode) ||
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
                !IsSupportedProductCode(cert.productCode) ||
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
                !IsSupportedProductCode(refreshed.productCode) ||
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
            if (!IsSupportedProductCode(cert.productCode) ||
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
            DateTime? shadowLastSeen = ReadShadowLastSeenUtc();
            if ((TryParseUtc(cert.lastSeenUtc, out lastSeen) && nowUtc < lastSeen.AddHours(-2)) ||
                (shadowLastSeen.HasValue && nowUtc < shadowLastSeen.Value.AddHours(-2)))
            {
                RustPrintCore.ClearLicense();
                reason = "Đồng hồ hệ thống bị chỉnh lùi. Vui lòng đồng bộ giờ và kết nối Internet để xác thực bản quyền.";
                return false;
            }

            DateTime expDate;
            if (!TryParseDate(cert.expiresAt, out expDate) || nowUtc.Date > expDate.Date)
            {
                RustPrintCore.ClearLicense();
                reason = "Bản quyền ứng dụng đã hết hạn (" + cert.expiresAt + ").";
                return false;
            }

            DateTime offlineUntil;
            if (!TryParseUtc(cert.offlineUntilUtc, out offlineUntil) || nowUtc > offlineUntil)
            {
                RustPrintCore.ClearLicense();
                reason = "Đã hết thời gian chạy offline (" + cert.offlineGraceDays + " ngày). Vui lòng kết nối Internet để xác thực lại bản quyền.";
                return false;
            }

            if (!RustPrintCore.VerifyLicenseV2(_json.Serialize(cert), machineId, cert.productCode ?? ProductCode, ToUnixSeconds(nowUtc)))
            {
                RustPrintCore.ClearLicense();
                reason = "Bản quyền không hợp lệ ở lõi bảo mật native.";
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

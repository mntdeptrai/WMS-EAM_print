using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace WmsNative
{
    public class AppConfig
    {
        private static readonly byte[] ConfigEntropy = Encoding.UTF8.GetBytes("WmsNative.KiotViet.Config.v1");
        private static readonly object _fileLock = new object();

        public string ApiUrl { get; set; }
        public int ReaderPower { get; set; }
        public bool ReaderBeep { get; set; }
        public string ReaderPort { get; set; }
        public string ScannerPort { get; set; }
        public int ReaderRssiFilter { get; set; }
        public string ActiveSalesChannel { get; set; }
        public bool ChannelAutoPullOrders { get; set; }
        public string[] DeletedExternalOrders { get; set; }
        public bool KiotVietEnabled { get; set; }
        public string KiotVietRetailer { get; set; }
        public string KiotVietClientId { get; set; }
        public string KiotVietClientSecret { get; set; }
        public long KiotVietBranchId { get; set; }
        public string KiotVietBranchName { get; set; }
        public bool KiotVietAutoPushInvoice { get; set; }
        public string NhanhAppId { get; set; }
        public string NhanhBusinessId { get; set; }
        public string NhanhAccessToken { get; set; }
        public long NhanhDepotId { get; set; }
        public string NhanhDepotName { get; set; }
        public string HaravanShopDomain { get; set; }
        public string HaravanAccessToken { get; set; }
        public long HaravanLocationId { get; set; }
        public string HaravanLocationName { get; set; }
        public string SapoShopDomain { get; set; }
        public string SapoAccessToken { get; set; }
        public long SapoLocationId { get; set; }
        public string SapoLocationName { get; set; }
        public string QrBankBin { get; set; }
        public string QrBankShortCode { get; set; }
        public string QrBankAccountNumber { get; set; }
        public string QrBankAccountName { get; set; }
        public bool CustomerDisplayEnabled { get; set; }
        public string CustomerDisplayScreen { get; set; }
        public decimal VatPercent { get; set; }
        public string LicenseServerUrl { get; set; }

        public static string BankBin { get; set; }
        public static string BankShortCode { get; set; }
        public static string BankAccountNumber { get; set; }
        public static string BankAccountName { get; set; }
        public static string CurrentLicenseServerUrl { get; set; }
        private static bool _customerDisplayActive = true;
        private static string _customerDisplayDevice = "AUTO";
        private static decimal _vatRate = 0m;

        static AppConfig()
        {
            CurrentLicenseServerUrl = "https://nhatminh.tech";
        }

        public static decimal VatRate
        {
            get { return _vatRate; }
            set { _vatRate = value < 0m ? 0m : (value > 100m ? 100m : value); }
        }

        public static decimal CalcVatAmount(decimal amountAfterDiscount)
        {
            if (_vatRate <= 0m || amountAfterDiscount <= 0m) return 0m;
            return Math.Round(amountAfterDiscount * _vatRate / 100m, 0, MidpointRounding.AwayFromZero);
        }

        public static bool CustomerDisplayActive
        {
            get { return _customerDisplayActive; }
            set { _customerDisplayActive = value; }
        }

        public static string CustomerDisplayDevice
        {
            get { return _customerDisplayDevice; }
            set { _customerDisplayDevice = string.IsNullOrEmpty((value ?? "").Trim()) ? "AUTO" : value.Trim(); }
        }

        public static bool IsBankQrConfigured
        {
            get
            {
                return !string.IsNullOrEmpty((BankBin ?? "").Trim())
                    && !string.IsNullOrEmpty((BankAccountNumber ?? "").Trim());
            }
        }

        public static string ProtectSecret(string plain)
        {
            string trimmed = (plain ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed)) return "";
            try
            {
                byte[] raw = Encoding.UTF8.GetBytes(trimmed);
                byte[] cipher = ProtectedData.Protect(raw, ConfigEntropy, DataProtectionScope.LocalMachine);
                return "ENC:" + Convert.ToBase64String(cipher);
            }
            catch
            {
                return "";
            }
        }

        public static string UnprotectSecret(string stored)
        {
            string trimmed = (stored ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed)) return "";
            if (!trimmed.StartsWith("ENC:", StringComparison.Ordinal))
            {
                return trimmed;
            }
            try
            {
                byte[] cipher = Convert.FromBase64String(trimmed.Substring(4));
                byte[] raw = ProtectedData.Unprotect(cipher, ConfigEntropy, DataProtectionScope.LocalMachine);
                return Encoding.UTF8.GetString(raw);
            }
            catch
            {
                return "";
            }
        }

        private static string ConfigPath
        {
            get
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
            }
        }

        public static void Load()
        {
            lock (_fileLock)
            {
                var mgr = SalesChannelManager.Instance;
                var kvClient = KiotVietClient.Instance;
                var nhClient = NhanhClient.Instance;
                var hrvClient = HaravanClient.Instance;
                var sapoClient = SapoClient.Instance;

                try
                {
                    string path = ConfigPath;
                    if (!File.Exists(path)) return;
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    var ser = new JavaScriptSerializer { MaxJsonLength = 33554432 };
                    var cfg = ser.Deserialize<AppConfig>(json);
                    if (cfg == null) return;

                    if (!string.IsNullOrEmpty(cfg.ApiUrl))
                    {
                        string trimmedUrl = cfg.ApiUrl.Trim();
                        string lowerUrl = trimmedUrl.ToLowerInvariant();
                        if (lowerUrl.StartsWith("http://127.0.0.1") || lowerUrl.StartsWith("http://localhost"))
                        {
                            ApiClient.Instance.BaseUrl = ApiClient.GetDefaultLanBaseUrl();
                        }
                        else
                        {
                            ApiClient.Instance.BaseUrl = trimmedUrl;
                        }
                    }

                    if (cfg.ReaderPower >= 5 && cfg.ReaderPower <= 30)
                    {
                        RfidManager.Instance.Power = cfg.ReaderPower;
                    }
                    RfidManager.Instance.Beep = cfg.ReaderBeep;

                    if (!string.IsNullOrEmpty(cfg.ReaderPort) && cfg.ReaderPort.StartsWith("SCAN:", StringComparison.OrdinalIgnoreCase))
                    {
                        RfidManager.Instance.PreferredPort = "AUTO";
                        RfidManager.Instance.ScannerPort = "AUTO";
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(cfg.ReaderPort))
                        {
                            RfidManager.Instance.PreferredPort = cfg.ReaderPort;
                        }
                        if (!string.IsNullOrEmpty(cfg.ScannerPort))
                        {
                            RfidManager.Instance.ScannerPort = cfg.ScannerPort;
                        }
                    }

                    RfidManager.Instance.RssiFilter = Math.Max(0, Math.Min(100, cfg.ReaderRssiFilter < 0 ? 0 : cfg.ReaderRssiFilter));

                    string kvRetailer = UnprotectSecret(cfg.KiotVietRetailer);
                    string kvClientId = UnprotectSecret(cfg.KiotVietClientId);
                    string kvSecret = UnprotectSecret(cfg.KiotVietClientSecret);
                    bool kvLegacyEnabled = cfg.KiotVietEnabled || (!json.Contains("\"KiotVietEnabled\"") && !string.IsNullOrEmpty(kvRetailer) && !string.IsNullOrEmpty(kvClientId) && !string.IsNullOrEmpty(kvSecret));

                    SalesChannelKind activeKind;
                    if (json.Contains("\"ActiveSalesChannel\""))
                    {
                        activeKind = SalesChannelManager.CodeToKind(cfg.ActiveSalesChannel);
                    }
                    else
                    {
                        activeKind = kvLegacyEnabled ? SalesChannelKind.KiotViet : SalesChannelKind.None;
                    }

                    bool autoPullOrders = json.Contains("\"ChannelAutoPullOrders\"") ? cfg.ChannelAutoPullOrders : true;

                    kvClient.ApplyConfig(
                        activeKind == SalesChannelKind.KiotViet,
                        kvRetailer,
                        kvClientId,
                        kvSecret,
                        cfg.KiotVietBranchId,
                        cfg.KiotVietBranchName,
                        activeKind == SalesChannelKind.KiotViet);

                    nhClient.ApplyConfig(
                        activeKind == SalesChannelKind.NhanhVn,
                        UnprotectSecret(cfg.NhanhAppId),
                        UnprotectSecret(cfg.NhanhBusinessId),
                        UnprotectSecret(cfg.NhanhAccessToken),
                        cfg.NhanhDepotId,
                        cfg.NhanhDepotName);

                    hrvClient.ApplyConfig(
                        activeKind == SalesChannelKind.Haravan,
                        (cfg.HaravanShopDomain ?? "").Trim(),
                        UnprotectSecret(cfg.HaravanAccessToken),
                        cfg.HaravanLocationId,
                        cfg.HaravanLocationName);

                    sapoClient.ApplyConfig(
                        activeKind == SalesChannelKind.Sapo,
                        (cfg.SapoShopDomain ?? "").Trim(),
                        UnprotectSecret(cfg.SapoAccessToken),
                        cfg.SapoLocationId,
                        cfg.SapoLocationName);

                    mgr.ActiveKind = activeKind;
                    mgr.AutoPullOrders = autoPullOrders;
                    mgr.SetDeletedExternalOrderCodes(cfg.DeletedExternalOrders);

                    BankBin = (cfg.QrBankBin ?? "").Trim();
                    BankShortCode = (cfg.QrBankShortCode ?? "").Trim();
                    BankAccountNumber = UnprotectSecret(cfg.QrBankAccountNumber);
                    BankAccountName = (cfg.QrBankAccountName ?? "").Trim();
                    CustomerDisplayActive = json.Contains("\"CustomerDisplayEnabled\"") ? cfg.CustomerDisplayEnabled : true;
                    CustomerDisplayDevice = string.IsNullOrEmpty((cfg.CustomerDisplayScreen ?? "").Trim()) ? "AUTO" : cfg.CustomerDisplayScreen.Trim();
                    VatRate = json.Contains("\"VatPercent\"") ? cfg.VatPercent : 0m;
                    if (!string.IsNullOrEmpty((cfg.LicenseServerUrl ?? "").Trim()))
                    {
                        string savedUrl = cfg.LicenseServerUrl.Trim().TrimEnd('/');
                        if (savedUrl.IndexOf("127.0.0.1:8090", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            savedUrl.IndexOf("localhost:8090", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            CurrentLicenseServerUrl = "https://nhatminh.tech";
                        }
                        else
                        {
                            CurrentLicenseServerUrl = savedUrl;
                        }
                    }
                }
                catch
                {
                }
            }
        }

        public static void Save()
        {
            lock (_fileLock)
            {
                try
                {
                    var mgr = SalesChannelManager.Instance;
                    var kvClient = KiotVietClient.Instance;
                    var nhClient = NhanhClient.Instance;
                    var hrvClient = HaravanClient.Instance;
                    var sapoClient = SapoClient.Instance;
                    bool kvActive = mgr.ActiveKind == SalesChannelKind.KiotViet;

                    var cfg = new AppConfig
                    {
                        ApiUrl = ApiClient.Instance.BaseUrl,
                        ReaderPower = RfidManager.Instance.Power,
                        ReaderBeep = RfidManager.Instance.Beep,
                        ReaderPort = RfidManager.Instance.PreferredPort,
                        ScannerPort = RfidManager.Instance.ScannerPort,
                        ReaderRssiFilter = RfidManager.Instance.RssiFilter,
                        ActiveSalesChannel = SalesChannelManager.KindToCode(mgr.ActiveKind),
                        ChannelAutoPullOrders = mgr.AutoPullOrders,
                        DeletedExternalOrders = mgr.GetDeletedExternalOrderCodes(),
                        KiotVietEnabled = kvActive,
                        KiotVietRetailer = ProtectSecret(kvClient.Retailer),
                        KiotVietClientId = ProtectSecret(kvClient.ClientId),
                        KiotVietClientSecret = ProtectSecret(kvClient.ClientSecret),
                        KiotVietBranchId = kvClient.BranchId,
                        KiotVietBranchName = kvClient.BranchName ?? "",
                        KiotVietAutoPushInvoice = kvActive,
                        NhanhAppId = ProtectSecret(nhClient.AppId),
                        NhanhBusinessId = ProtectSecret(nhClient.BusinessId),
                        NhanhAccessToken = ProtectSecret(nhClient.AccessToken),
                        NhanhDepotId = nhClient.DepotId,
                        NhanhDepotName = nhClient.DepotName ?? "",
                        HaravanShopDomain = (hrvClient.ShopDomain ?? "").Trim(),
                        HaravanAccessToken = ProtectSecret(hrvClient.AccessToken),
                        HaravanLocationId = hrvClient.LocationId,
                        HaravanLocationName = hrvClient.LocationName ?? "",
                        SapoShopDomain = (sapoClient.ShopDomain ?? "").Trim(),
                        SapoAccessToken = ProtectSecret(sapoClient.AccessToken),
                        SapoLocationId = sapoClient.LocationId,
                        SapoLocationName = sapoClient.LocationName ?? "",
                        QrBankBin = (BankBin ?? "").Trim(),
                        QrBankShortCode = (BankShortCode ?? "").Trim(),
                        QrBankAccountNumber = ProtectSecret(BankAccountNumber),
                        QrBankAccountName = (BankAccountName ?? "").Trim(),
                        CustomerDisplayEnabled = CustomerDisplayActive,
                        CustomerDisplayScreen = CustomerDisplayDevice,
                        VatPercent = VatRate,
                        LicenseServerUrl = (CurrentLicenseServerUrl ?? "https://nhatminh.tech").Trim().TrimEnd('/')
                    };
                    var ser = new JavaScriptSerializer { MaxJsonLength = 33554432 };
                    string json = ser.Serialize(cfg);
                    File.WriteAllText(ConfigPath, json, Encoding.UTF8);
                }
                catch
                {
                }
            }
        }
    }
}

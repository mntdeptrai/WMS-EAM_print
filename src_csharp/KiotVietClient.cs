using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace WmsNative
{
    public class KiotVietClient : ISalesChannelClient
    {
        private static KiotVietClient _instance;
        private static readonly object _lock = new object();

        public static KiotVietClient Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                        {
                            _instance = new KiotVietClient(true);
                            SalesChannelManager.Instance.RegisterClient(_instance);
                        }
                    }
                }
                return _instance;
            }
        }

        private readonly bool _isSingleton;
        private bool _localEnabled;
        private string _authBaseUrl = "https://id.kiotviet.vn";
        private string _apiBaseUrl = "https://public.kiotapi.com";
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer { MaxJsonLength = 33554432 };
        private readonly object _tokenLock = new object();
        private string _cachedToken = "";
        private string _cachedCredKey = "";
        private DateTime _tokenExpiresUtc = DateTime.MinValue;
        private volatile bool _backgroundSyncing = false;
        private DateTime _lastAutoSyncUtc = DateTime.MinValue;
        private readonly Dictionary<string, long> _staffNameToKvUserId = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public KiotVietClient() : this(false)
        {
        }

        private KiotVietClient(bool isSingleton)
        {
            _isSingleton = isSingleton;
        }

        public SalesChannelKind Kind { get { return SalesChannelKind.KiotViet; } }
        public string DisplayName { get { return "KiotViet"; } }
        public string SelectedBranchName { get { return BranchName ?? ""; } }

        public string AuthBaseUrl
        {
            get { return _authBaseUrl; }
            set
            {
                string v = (value ?? "").Trim().TrimEnd('/');
                _authBaseUrl = string.IsNullOrEmpty(v) ? "https://id.kiotviet.vn" : v;
            }
        }

        public string ApiBaseUrl
        {
            get { return _apiBaseUrl; }
            set
            {
                string v = (value ?? "").Trim().TrimEnd('/');
                _apiBaseUrl = string.IsNullOrEmpty(v) ? "https://public.kiotapi.com" : v;
            }
        }

        public bool Enabled
        {
            get
            {
                return _isSingleton
                    ? (SalesChannelManager.Instance.ActiveKind == SalesChannelKind.KiotViet)
                    : _localEnabled;
            }
            set
            {
                if (_isSingleton)
                {
                    if (value)
                    {
                        SalesChannelManager.Instance.ActiveKind = SalesChannelKind.KiotViet;
                    }
                    else if (SalesChannelManager.Instance.ActiveKind == SalesChannelKind.KiotViet)
                    {
                        SalesChannelManager.Instance.ActiveKind = SalesChannelKind.None;
                    }
                }
                else
                {
                    _localEnabled = value;
                }
            }
        }

        public string Retailer { get; set; }
        public string ClientId { get; set; }
        public string ClientSecret { get; set; }
        public long BranchId { get; set; }
        public string BranchName { get; set; }
        public bool AutoPushInvoice
        {
            get { return Enabled; }
            set { }
        }

        public bool IsConfigured
        {
            get
            {
                return Enabled
                    && !string.IsNullOrEmpty((Retailer ?? "").Trim())
                    && !string.IsNullOrEmpty((ClientId ?? "").Trim())
                    && !string.IsNullOrEmpty((ClientSecret ?? "").Trim());
            }
        }

        public void ApplyConfig(bool enabled, string retailer, string clientId, string clientSecret, long branchId, string branchName, bool autoPushInvoice)
        {
            Enabled = enabled;
            Retailer = (retailer ?? "").Trim();
            ClientId = (clientId ?? "").Trim();
            ClientSecret = (clientSecret ?? "").Trim();
            BranchId = branchId;
            BranchName = (branchName ?? "").Trim();
        }

        public void ClearConfig()
        {
            lock (_tokenLock)
            {
                _cachedToken = "";
                _cachedCredKey = "";
                _tokenExpiresUtc = DateTime.MinValue;
            }
            _lastAutoSyncUtc = DateTime.MinValue;
            Enabled = false;
            Retailer = "";
            ClientId = "";
            ClientSecret = "";
            BranchId = 0;
            BranchName = "";
        }

        public void TriggerBackgroundSync(bool forceImmediate)
        {
            if (!IsConfigured || _backgroundSyncing) return;
            if (!forceImmediate && (DateTime.UtcNow - _lastAutoSyncUtc).TotalSeconds < 60) return;

            _backgroundSyncing = true;
            System.Threading.ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    ChannelSyncSummary summary;
                    string err;
                    SyncTwoWay(out summary, out err);
                    _lastAutoSyncUtc = DateTime.UtcNow;
                }
                catch
                {
                    _lastAutoSyncUtc = DateTime.UtcNow;
                }
                finally
                {
                    _backgroundSyncing = false;
                }
            });
        }

        private static void EnsureTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)(48 | 192 | 768 | 3072);
            }
            catch
            {
                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls | SecurityProtocolType.Ssl3;
                }
                catch
                {
                }
            }
        }

        public bool GetAccessToken(bool forceRefresh, out string token, out string error)
        {
            token = "";
            error = "";
            string retailer = (Retailer ?? "").Trim();
            string clientId = (ClientId ?? "").Trim();
            string clientSecret = (ClientSecret ?? "").Trim();
            if (string.IsNullOrEmpty(retailer) || string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                error = "Vui lòng nhập đầy đủ Tên gian hàng, Client ID và Mã bảo mật KiotViet.";
                return false;
            }

            string credKey = _authBaseUrl + "|" + retailer + "|" + clientId + "|" + clientSecret;
            lock (_tokenLock)
            {
                if (!forceRefresh
                    && !string.IsNullOrEmpty(_cachedToken)
                    && string.Equals(_cachedCredKey, credKey, StringComparison.Ordinal)
                    && DateTime.UtcNow < _tokenExpiresUtc)
                {
                    token = _cachedToken;
                    return true;
                }

                EnsureTls12();
                try
                {
                    string formBody = "scopes=PublicApi.Access&grant_type=client_credentials&client_id="
                        + Uri.EscapeDataString(clientId)
                        + "&client_secret=" + Uri.EscapeDataString(clientSecret);
                    byte[] payload = Encoding.UTF8.GetBytes(formBody);

                    var req = (HttpWebRequest)WebRequest.Create(_authBaseUrl + "/connect/token");
                    req.Method = "POST";
                    req.ContentType = "application/x-www-form-urlencoded";
                    req.Accept = "application/json";
                    req.Timeout = 15000;
                    req.ReadWriteTimeout = 15000;
                    req.ContentLength = payload.Length;
                    using (var stream = req.GetRequestStream())
                    {
                        stream.Write(payload, 0, payload.Length);
                    }

                    string raw;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        raw = reader.ReadToEnd();
                    }

                    var parsed = _serializer.DeserializeObject(raw) as Dictionary<string, object>;
                    string accessToken = GetStr(parsed, "access_token");
                    if (string.IsNullOrEmpty(accessToken))
                    {
                        error = "KiotViet không trả về access_token.";
                        return false;
                    }

                    int expiresIn = GetInt(parsed, "expires_in", 3600);
                    _cachedToken = accessToken;
                    _cachedCredKey = credKey;
                    _tokenExpiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 120));
                    token = accessToken;
                    return true;
                }
                catch (WebException wex)
                {
                    error = ExtractWebError(wex, "Không thể xác thực KiotViet.");
                    return false;
                }
                catch (Exception ex)
                {
                    error = "Lỗi kết nối KiotViet: " + ex.Message;
                    return false;
                }
            }
        }

        private bool ApiGet(string pathAndQuery, out Dictionary<string, object> result, out string error)
        {
            result = null;
            string token;
            if (!GetAccessToken(false, out token, out error)) return false;

            EnsureTls12();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(_apiBaseUrl + pathAndQuery);
                req.Method = "GET";
                req.Accept = "application/json";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 20000;
                req.Headers.Add("Retailer", (Retailer ?? "").Trim());
                req.Headers.Add("Authorization", "Bearer " + token);

                string raw;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    raw = reader.ReadToEnd();
                }

                result = _serializer.DeserializeObject(raw) as Dictionary<string, object>;
                if (result == null)
                {
                    error = "Phản hồi JSON từ KiotViet không hợp lệ.";
                    return false;
                }
                return true;
            }
            catch (WebException wex)
            {
                error = ExtractWebError(wex, "Lỗi gọi API KiotViet.");
                return false;
            }
            catch (Exception ex)
            {
                error = "Lỗi gọi API KiotViet: " + ex.Message;
                return false;
            }
        }

        private bool ApiPost(string path, object bodyObj, out Dictionary<string, object> result, out string error)
        {
            return ApiSendJson("POST", path, bodyObj, out result, out error);
        }

        private bool ApiPut(string path, object bodyObj, out Dictionary<string, object> result, out string error)
        {
            return ApiSendJson("PUT", path, bodyObj, out result, out error);
        }

        private bool ApiSendJson(string method, string path, object bodyObj, out Dictionary<string, object> result, out string error)
        {
            result = null;
            string token;
            if (!GetAccessToken(false, out token, out error)) return false;

            EnsureTls12();
            try
            {
                string json = _serializer.Serialize(bodyObj);
                byte[] bytes = Encoding.UTF8.GetBytes(json);

                var req = (HttpWebRequest)WebRequest.Create(_apiBaseUrl + path);
                req.Method = method;
                req.ContentType = "application/json; charset=utf-8";
                req.Accept = "application/json";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 20000;
                req.Headers.Add("Retailer", (Retailer ?? "").Trim());
                req.Headers.Add("Authorization", "Bearer " + token);
                req.ContentLength = bytes.Length;

                using (var stream = req.GetRequestStream())
                {
                    stream.Write(bytes, 0, bytes.Length);
                }

                string raw;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    raw = reader.ReadToEnd();
                }

                result = _serializer.DeserializeObject(raw) as Dictionary<string, object>;
                return true;
            }
            catch (WebException wex)
            {
                error = ExtractWebError(wex, "Lỗi gửi dữ liệu lên KiotViet.");
                return false;
            }
            catch (Exception ex)
            {
                error = "Lỗi gửi dữ liệu lên KiotViet: " + ex.Message;
                return false;
            }
        }

        public bool TestConnection(out List<ChannelBranchOption> branches, out string error)
        {
            branches = new List<ChannelBranchOption>();
            List<Dictionary<string, object>> rawBranches;
            if (!TestConnection(out rawBranches, out error)) return false;
            for (int i = 0; i < rawBranches.Count; i++)
            {
                long bid = GetLong(rawBranches[i], "id");
                string bname = GetStr(rawBranches[i], "branchName");
                if (bid > 0 && !string.IsNullOrEmpty(bname))
                {
                    branches.Add(new ChannelBranchOption { Id = bid, Name = bname });
                }
            }
            return true;
        }

        public bool TestConnection(out List<Dictionary<string, object>> branches, out string error)
        {
            branches = new List<Dictionary<string, object>>();
            string token;
            if (!GetAccessToken(true, out token, out error)) return false;

            Dictionary<string, object> res;
            if (!ApiGet("/branches", out res, out error)) return false;

            var rows = ExtractDataArray(res);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                long bid = GetLong(r, "id");
                string bname = GetStr(r, "branchName");
                if (bid > 0 && !string.IsNullOrEmpty(bname))
                {
                    branches.Add(new Dictionary<string, object>
                    {
                        { "id", bid },
                        { "branchName", bname },
                        { "address", GetStr(r, "address") },
                        { "contactNumber", GetStr(r, "contactNumber") }
                    });
                }
            }
            return true;
        }

        public bool GetBankAccounts(long preferredBranchId, out List<Dictionary<string, object>> accounts, out string error)
        {
            accounts = new List<Dictionary<string, object>>();
            error = "";

            var rawRows = new List<Dictionary<string, object>>();
            Dictionary<string, object> qrRes;
            string qrErr = "";
            bool qrOk = ApiGet("/qr-payment/accounts", out qrRes, out qrErr);
            if (qrOk)
            {
                rawRows = ExtractDataArray(qrRes);
            }

            if (!qrOk || rawRows.Count == 0)
            {
                Dictionary<string, object> baRes;
                string baErr = "";
                bool baOk = ApiGet("/BankAccounts?pageSize=100", out baRes, out baErr);
                if (baOk)
                {
                    var baRows = ExtractDataArray(baRes);
                    if (baRows.Count > 0)
                    {
                        rawRows = baRows;
                    }
                    qrOk = true;
                }
                else if (!qrOk)
                {
                    error = !string.IsNullOrEmpty(qrErr) ? qrErr : baErr;
                    return false;
                }
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var ranked = new List<Dictionary<string, object>>();
            for (int i = 0; i < rawRows.Count; i++)
            {
                var r = rawRows[i];
                string bankCode = GetStr(r, "bankCode").Trim();
                string bankName = GetStr(r, "bankName").Trim();
                string accountNumber = GetStr(r, "accountNumber").Trim();
                string accountName = GetStr(r, "accountName").Trim();
                if (string.IsNullOrEmpty(accountNumber)) continue;

                string dedupKey = (bankCode + "|" + accountNumber).ToUpperInvariant();
                if (!seen.Add(dedupKey)) continue;

                long bankAccountId = GetLong(r, "bankAccountId");
                if (bankAccountId <= 0) bankAccountId = GetLong(r, "id");
                string accountType = GetStr(r, "accountType").Trim();
                bool isQrNoti = GetBool(r, "isRegisterQrNoti", false);
                bool allBranches = GetBool(r, "appliedToAllBranches", false);
                int branchScore = 1;
                if (preferredBranchId > 0 && ContainsBranchId(r, preferredBranchId)) branchScore = 3;
                else if (allBranches) branchScore = 2;
                else if (HasBranchIds(r)) branchScore = 0;

                BankOption matched = VietQrBuilder.FindBankOption(bankCode, bankName);
                string bin = matched != null ? matched.Bin : "";
                string shortCode = matched != null ? matched.ShortCode : bankCode;
                string bankDisplay = matched != null ? matched.DisplayName : (!string.IsNullOrEmpty(bankName) ? bankName : bankCode);
                string accNameAscii = VietQrBuilder.NormalizeAscii(accountName).Trim().ToUpperInvariant();
                string normalizedAccName = string.IsNullOrEmpty(accNameAscii) ? accountName : accNameAscii;
                string label = (string.IsNullOrEmpty(shortCode) ? "Ngân hàng" : shortCode)
                    + " · " + accountNumber
                    + (string.IsNullOrEmpty(normalizedAccName) ? "" : (" · " + normalizedAccName))
                    + (isQrNoti ? " · QR Noti" : "")
                    + (matched == null ? " (chưa có mã BIN)" : "");

                ranked.Add(new Dictionary<string, object>
                {
                    { "bankAccountId", bankAccountId },
                    { "bankCode", bankCode },
                    { "bankName", bankName },
                    { "bin", bin },
                    { "shortCode", shortCode },
                    { "bankDisplay", bankDisplay },
                    { "accountNumber", accountNumber },
                    { "accountName", normalizedAccName },
                    { "accountType", accountType },
                    { "isRegisterQrNoti", isQrNoti },
                    { "branchScore", branchScore },
                    { "binMatched", matched != null ? 1 : 0 },
                    { "label", label }
                });
            }

            ranked.Sort((a, b) =>
            {
                int cmp = GetInt(b, "binMatched", 0).CompareTo(GetInt(a, "binMatched", 0));
                if (cmp != 0) return cmp;
                cmp = GetInt(b, "branchScore", 0).CompareTo(GetInt(a, "branchScore", 0));
                if (cmp != 0) return cmp;
                cmp = (GetBool(b, "isRegisterQrNoti", false) ? 1 : 0).CompareTo(GetBool(a, "isRegisterQrNoti", false) ? 1 : 0);
                if (cmp != 0) return cmp;
                return GetLong(a, "bankAccountId").CompareTo(GetLong(b, "bankAccountId"));
            });

            accounts = ranked;
            return true;
        }

        public bool TryAutoSyncBankAccountFromKiotViet(out bool updated, out string summary)
        {
            updated = false;
            summary = "";
            if (!_isSingleton || !IsConfigured || AppConfig.IsBankQrConfigured) return false;

            List<Dictionary<string, object>> accounts;
            string bankErr;
            if (!GetBankAccounts(BranchId, out accounts, out bankErr)) return false;
            if (accounts == null || accounts.Count == 0) return false;

            for (int i = 0; i < accounts.Count; i++)
            {
                var acc = accounts[i];
                string bin = GetStr(acc, "bin").Trim();
                string accNo = GetStr(acc, "accountNumber").Trim();
                if (string.IsNullOrEmpty(bin) || string.IsNullOrEmpty(accNo)) continue;

                string shortCode = GetStr(acc, "shortCode").Trim();
                string accName = VietQrBuilder.NormalizeAscii(GetStr(acc, "accountName")).Trim().ToUpperInvariant();
                AppConfig.BankBin = bin;
                AppConfig.BankShortCode = shortCode;
                AppConfig.BankAccountNumber = accNo;
                AppConfig.BankAccountName = accName;
                AppConfig.Save();
                updated = true;
                summary = (string.IsNullOrEmpty(shortCode) ? bin : shortCode) + " · " + accNo;
                return true;
            }
            return false;
        }

        private bool EnsureBranchResolved(out string error)
        {
            error = "";
            if (BranchId > 0) return true;
            List<Dictionary<string, object>> branches;
            if (!TestConnection(out branches, out error)) return false;
            if (branches.Count > 0)
            {
                BranchId = GetLong(branches[0], "id");
                BranchName = GetStr(branches[0], "branchName");
            }
            if (BranchId <= 0)
            {
                error = "Chưa xác định được Chi nhánh KiotViet.";
                return false;
            }
            return true;
        }

        private bool GetDefaultCategoryId(out long categoryId, out string error)
        {
            categoryId = 0;
            Dictionary<string, object> res;
            if (!ApiGet("/categories?pageSize=1", out res, out error)) return false;
            var rows = ExtractDataArray(res);
            if (rows.Count > 0)
            {
                categoryId = GetLong(rows[0], "categoryId");
                if (categoryId <= 0) categoryId = GetLong(rows[0], "id");
            }
            if (categoryId <= 0)
            {
                error = "Gian hàng KiotViet chưa có nhóm hàng hóa để đồng bộ sản phẩm.";
                return false;
            }
            return true;
        }

        private static long ExtractEntityId(Dictionary<string, object> res)
        {
            if (res == null) return 0;
            long id = GetLong(res, "id");
            if (id > 0) return id;
            if (res.ContainsKey("data") && res["data"] is Dictionary<string, object>)
            {
                return GetLong((Dictionary<string, object>)res["data"], "id");
            }
            return 0;
        }

        public bool SyncMasterData(out int syncedItems, out int syncedCustomers, out int syncedSuppliers, out string error)
        {
            int pushedItems, pushedCustomers;
            return SyncTwoWay(out pushedItems, out pushedCustomers, out syncedItems, out syncedCustomers, out syncedSuppliers, out error);
        }

        public bool SyncTwoWay(out int pushedItems, out int pushedCustomers, out int pulledItems, out int pulledCustomers, out int pulledSuppliers, out string error)
        {
            ChannelSyncSummary summary;
            bool ok = SyncTwoWay(out summary, out error);
            pushedItems = summary != null ? summary.PushedItems : 0;
            pushedCustomers = summary != null ? summary.PushedCustomers : 0;
            pulledItems = summary != null ? summary.PulledItems : 0;
            pulledCustomers = summary != null ? summary.PulledCustomers : 0;
            pulledSuppliers = summary != null ? summary.PulledSuppliers : 0;
            return ok;
        }

        public bool SyncTwoWay(out ChannelSyncSummary summary, out string error)
        {
            summary = new ChannelSyncSummary();
            error = "";

            if (ApiClient.Instance.IsLocalEndpoint())
            {
                LocalDatabase.EnsureInitialized();
            }
            if (!EnsureBranchResolved(out error)) return false;

            var remoteProducts = new List<Dictionary<string, object>>();
            var remoteSkuSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int offset = 0;
            while (true)
            {
                Dictionary<string, object> res;
                if (!ApiGet("/products?includeInventory=true&pageSize=100&currentItem=" + offset, out res, out error))
                {
                    return false;
                }
                var rows = ExtractDataArray(res);
                if (rows.Count == 0) break;

                for (int i = 0; i < rows.Count; i++)
                {
                    remoteProducts.Add(rows[i]);
                    string sku = GetStr(rows[i], "code").Trim();
                    if (!string.IsNullOrEmpty(sku)) remoteSkuSet.Add(sku);
                }

                int total = GetInt(res, "total", 0);
                offset += rows.Count;
                if (total > 0 && offset >= total) break;
                if (rows.Count < 100) break;
            }

            var localItems = ApiClient.Instance.GetItemsForSync();
            var missingItems = new List<Dictionary<string, object>>();
            for (int i = 0; i < localItems.Count; i++)
            {
                string sku = GetStr(localItems[i], "sku").Trim();
                string name = GetStr(localItems[i], "name").Trim();
                if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name)) continue;
                if (!remoteSkuSet.Contains(sku))
                {
                    missingItems.Add(localItems[i]);
                }
            }

            if (missingItems.Count > 0)
            {
                long defaultCategoryId;
                if (!GetDefaultCategoryId(out defaultCategoryId, out error)) return false;

                for (int i = 0; i < missingItems.Count; i++)
                {
                    var it = missingItems[i];
                    string sku = GetStr(it, "sku").Trim();
                    string barcode = GetStr(it, "barcode").Trim();
                    string name = GetStr(it, "name").Trim();
                    string unit = GetStr(it, "unit").Trim();
                    if (string.IsNullOrEmpty(unit)) unit = "Cái";
                    double retailPrice = GetDouble(it, "retail_price");
                    double costPrice = GetDouble(it, "cost_price");
                    string imageUrl = GetStr(it, "image_url").Trim();

                    var payload = new Dictionary<string, object>
                    {
                        { "code", sku },
                        { "name", name },
                        { "categoryId", defaultCategoryId },
                        { "basePrice", retailPrice },
                        { "cost", costPrice },
                        { "unit", unit },
                        { "allowsSale", true }
                    };
                    if (!string.IsNullOrEmpty(barcode) && !string.Equals(barcode, sku, StringComparison.OrdinalIgnoreCase))
                    {
                        payload["barCode"] = barcode;
                    }
                    if (IsHttpUrl(imageUrl))
                    {
                        payload["images"] = new object[] { imageUrl };
                    }

                    Dictionary<string, object> postRes;
                    string postErr;
                    if (ApiPost("/products", payload, out postRes, out postErr))
                    {
                        summary.PushedItems++;
                        remoteSkuSet.Add(sku);
                    }
                }
            }

            var remoteCustomers = new List<Dictionary<string, object>>();
            var remoteCustCodeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            offset = 0;
            while (true)
            {
                Dictionary<string, object> res;
                if (!ApiGet("/customers?pageSize=100&currentItem=" + offset, out res, out error))
                {
                    return false;
                }
                var rows = ExtractDataArray(res);
                if (rows.Count == 0) break;

                for (int i = 0; i < rows.Count; i++)
                {
                    remoteCustomers.Add(rows[i]);
                    string code = GetStr(rows[i], "code").Trim();
                    if (!string.IsNullOrEmpty(code)) remoteCustCodeSet.Add(code);
                }

                int total = GetInt(res, "total", 0);
                offset += rows.Count;
                if (total > 0 && offset >= total) break;
                if (rows.Count < 100) break;
            }

            var localCustomers = ApiClient.Instance.GetCustomersForSync();
            for (int i = 0; i < localCustomers.Count; i++)
            {
                var c = localCustomers[i];
                string code = GetStr(c, "code").Trim();
                string name = GetStr(c, "name").Trim();
                if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) continue;
                if (remoteCustCodeSet.Contains(code)) continue;

                var payload = new Dictionary<string, object>
                {
                    { "code", code },
                    { "name", name },
                    { "branchId", BranchId }
                };
                string phone = GetStr(c, "phone").Trim();
                string address = GetStr(c, "address").Trim();
                string notes = GetStr(c, "notes").Trim();
                if (!string.IsNullOrEmpty(phone)) payload["contactNumber"] = phone;
                if (!string.IsNullOrEmpty(address)) payload["address"] = address;
                if (!string.IsNullOrEmpty(notes)) payload["comments"] = notes;

                Dictionary<string, object> postRes;
                string postErr;
                if (ApiPost("/customers", payload, out postRes, out postErr))
                {
                    summary.PushedCustomers++;
                    remoteCustCodeSet.Add(code);
                }
            }

            var pulledItemsPayload = new List<Dictionary<string, object>>();
            for (int i = 0; i < remoteProducts.Count; i++)
            {
                var p = remoteProducts[i];
                string sku = GetStr(p, "code").Trim();
                string name = GetStr(p, "fullName").Trim();
                if (string.IsNullOrEmpty(name)) name = GetStr(p, "name").Trim();
                if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name)) continue;

                string barcode = GetStr(p, "barCode").Trim();
                string unit = GetStr(p, "unit").Trim();
                if (string.IsNullOrEmpty(unit)) unit = "Cái";
                double retailPrice = GetDouble(p, "basePrice");
                double costPrice = ExtractProductCost(p, BranchId);
                int onHand = ExtractProductOnHand(p, BranchId);
                string imageUrl = ExtractFirstImageUrl(p);

                pulledItemsPayload.Add(new Dictionary<string, object>
                {
                    { "sku", sku },
                    { "barcode", barcode },
                    { "name", name },
                    { "unit", unit },
                    { "retail_price", retailPrice },
                    { "cost_price", costPrice },
                    { "channel_stock", onHand },
                    { "image_url", imageUrl }
                });
            }
            if (pulledItemsPayload.Count > 0)
            {
                ApiClient.Instance.SyncItemsBatchFromChannel(pulledItemsPayload);
                summary.PulledItems = pulledItemsPayload.Count;
            }

            var pulledCustPayload = new List<Dictionary<string, object>>();
            for (int i = 0; i < remoteCustomers.Count; i++)
            {
                var c = remoteCustomers[i];
                string code = GetStr(c, "code").Trim();
                string name = GetStr(c, "name").Trim();
                if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) continue;

                pulledCustPayload.Add(new Dictionary<string, object>
                {
                    { "code", code },
                    { "name", name },
                    { "phone", GetStr(c, "contactNumber").Trim() },
                    { "address", BuildAddress(c) },
                    { "notes", GetStr(c, "comments").Trim() }
                });
            }
            if (pulledCustPayload.Count > 0)
            {
                ApiClient.Instance.SyncCustomersBatchFromChannel(pulledCustPayload);
                summary.PulledCustomers = pulledCustPayload.Count;
            }

            var pulledSupPayload = new List<Dictionary<string, object>>();
            offset = 0;
            while (true)
            {
                Dictionary<string, object> res;
                if (!ApiGet("/suppliers?pageSize=100&currentItem=" + offset, out res, out error))
                {
                    return false;
                }
                var rows = ExtractDataArray(res);
                if (rows.Count == 0) break;

                for (int i = 0; i < rows.Count; i++)
                {
                    var s = rows[i];
                    string code = GetStr(s, "code").Trim();
                    string name = GetStr(s, "name").Trim();
                    if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) continue;

                    pulledSupPayload.Add(new Dictionary<string, object>
                    {
                        { "code", code },
                        { "name", name },
                        { "phone", GetStr(s, "contactNumber").Trim() },
                        { "address", BuildAddress(s) }
                    });
                }

                int total = GetInt(res, "total", 0);
                offset += rows.Count;
                if (total > 0 && offset >= total) break;
                if (rows.Count < 100) break;
            }
            if (pulledSupPayload.Count > 0)
            {
                ApiClient.Instance.SyncSuppliersBatchFromChannel(pulledSupPayload);
                summary.PulledSuppliers = pulledSupPayload.Count;
            }

            try
            {
                bool bankUpdated;
                string bankSummary;
                TryAutoSyncBankAccountFromKiotViet(out bankUpdated, out bankSummary);
            }
            catch
            {
            }

            bool ordersOk = true;
            string ordersError = "";
            if (SalesChannelManager.Instance.AutoPullOrders)
            {
                ordersOk = PullOpenOrders(summary, out ordersError);
            }

            try
            {
                int pulledStaff;
                string staffErr;
                if (PullStaffAccounts(out pulledStaff, out staffErr))
                {
                    summary.PulledStaff = pulledStaff;
                }
            }
            catch
            {
            }

            try
            {
                int pulledCoupons;
                string couponErr;
                if (PullCouponsFromKiotViet(out pulledCoupons, out couponErr))
                {
                    summary.PulledCoupons = pulledCoupons;
                }
            }
            catch
            {
            }

            try
            {
                int pulledInv, pulledRet;
                string repErr;
                if (PullSalesReports(out pulledInv, out pulledRet, out repErr))
                {
                    summary.PulledInvoices = pulledInv;
                    summary.PulledReturns = pulledRet;
                }
            }
            catch
            {
            }

            if (summary.PulledItems > 0 || summary.PulledCustomers > 0 || summary.PulledSuppliers > 0 || summary.PulledOrders > 0 || summary.PulledInvoices > 0 || summary.PulledReturns > 0 || summary.PulledStaff > 0 || summary.PulledCoupons > 0 || summary.RemovedCancelledOrders > 0)
            {
                ApiClient.Instance.NotifySyncedDataChanged();
            }

            if (!ordersOk)
            {
                error = "Đồng bộ danh mục xong, nhưng không tải được đơn đặt hàng KiotViet: " + ordersError;
                SalesChannelManager.Instance.RaiseSyncWarning(error);
                return false;
            }

            if (summary.SkippedEmptySkuOrders.Count > 0)
            {
                SalesChannelManager.Instance.RaiseSyncWarning("KiotViet bỏ qua " + summary.SkippedEmptySkuOrders.Count.ToString(CultureInfo.InvariantCulture) + " đơn thiếu mã SKU (" + string.Join(", ", summary.SkippedEmptySkuOrders.ToArray()) + ").");
            }
            if (summary.RemovedCancelledOrders > 0)
            {
                SalesChannelManager.Instance.RaiseSyncWarning("Đã gỡ " + summary.RemovedCancelledOrders.ToString(CultureInfo.InvariantCulture) + " phiếu xuất chờ kiểm do đơn hàng đã hủy/xử lý trên KiotViet.");
            }

            return true;
        }

        private bool PullOpenOrders(ChannelSyncSummary summary, out string error)
        {
            error = "";
            DateTime windowStartLocal = DateTime.Now.AddDays(-14);
            var activeCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var remoteOrders = new List<Dictionary<string, object>>();

            int offset = 0;
            while (offset < 2000)
            {
                string query = "/orders?status=1&status=2&includePayment=false&pageSize=50&currentItem=" + offset.ToString(CultureInfo.InvariantCulture);
                if (BranchId > 0)
                {
                    query += "&branchIds=" + BranchId.ToString(CultureInfo.InvariantCulture);
                }
                Dictionary<string, object> res;
                if (!ApiGet(query, out res, out error))
                {
                    return false;
                }
                var rows = ExtractDataArray(res);
                if (rows.Count == 0) break;
                for (int i = 0; i < rows.Count; i++)
                {
                    remoteOrders.Add(rows[i]);
                }
                int total = GetInt(res, "total", 0);
                offset += rows.Count;
                if (total > 0 && offset >= total) break;
                if (rows.Count < 50) break;
            }

            for (int i = 0; i < remoteOrders.Count; i++)
            {
                var o = remoteOrders[i];
                if (o == null) continue;
                int status = GetInt(o, "status", 1);
                if (status != 1 && status != 2) continue;

                string createdDateStr = GetStr(o, "createdDate").Trim();
                if (!string.IsNullOrEmpty(createdDateStr))
                {
                    DateTime createdDt;
                    if (DateTime.TryParse(createdDateStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out createdDt) && createdDt < windowStartLocal)
                    {
                        continue;
                    }
                }

                string rawCode = GetStr(o, "code").Trim();
                if (string.IsNullOrEmpty(rawCode))
                {
                    long oid = GetLong(o, "id");
                    if (oid <= 0) continue;
                    rawCode = oid.ToString(CultureInfo.InvariantCulture);
                }
                string externalCode = SalesChannelManager.SanitizeExternalOrderCode("KV", rawCode);
                if (string.IsNullOrEmpty(externalCode)) continue;

                var orderLines = new List<Dictionary<string, object>>();
                bool hasEmptySku = false;
                if (o.ContainsKey("orderDetails") && o["orderDetails"] is object[])
                {
                    var details = (object[])o["orderDetails"];
                    for (int j = 0; j < details.Length; j++)
                    {
                        var d = details[j] as Dictionary<string, object>;
                        if (d == null) continue;
                        string sku = GetStr(d, "productCode").Trim();
                        if (string.IsNullOrEmpty(sku))
                        {
                            hasEmptySku = true;
                            break;
                        }
                        int qty = (int)Math.Round(GetDouble(d, "quantity"));
                        if (qty <= 0) qty = GetInt(d, "quantity", 0);
                        if (qty <= 0) continue;
                        string pName = GetStr(d, "productName").Trim();
                        double price = GetDouble(d, "price");
                        orderLines.Add(new Dictionary<string, object>
                        {
                            { "sku", sku },
                            { "name", string.IsNullOrEmpty(pName) ? sku : pName },
                            { "quantity", qty },
                            { "price", price }
                        });
                    }
                }

                if (hasEmptySku)
                {
                    summary.SkippedEmptySkuOrders.Add(externalCode);
                    continue;
                }
                if (orderLines.Count == 0) continue;

                string custCode = GetStr(o, "customerCode").Trim();
                string custName = GetStr(o, "customerName").Trim();
                bool created, skipped;
                ApiClient.Instance.SyncExternalPendingOrder(
                    externalCode,
                    custCode,
                    custName,
                    "Đơn đặt hàng KiotViet " + rawCode,
                    orderLines,
                    out created,
                    out skipped);

                if (skipped)
                {
                    summary.SkippedEmptySkuOrders.Add(externalCode);
                }
                else
                {
                    activeCodes.Add(externalCode);
                    if (created)
                    {
                        summary.PulledOrders++;
                    }
                }
            }

            summary.RemovedCancelledOrders = ApiClient.Instance.CleanupCancelledExternalOrders("KV-", activeCodes, windowStartLocal);
            return true;
        }

        public bool PullCouponsFromKiotViet(out int pulledCount, out string error)
        {
            pulledCount = 0;
            error = "";
            if (!IsConfigured) return false;

            var localCoupons = ApiClient.Instance.GetCoupons() ?? new List<Dictionary<string, object>>();
            var localCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < localCoupons.Count; i++)
            {
                string lc = GetStr(localCoupons[i], "code").Trim();
                if (!string.IsNullOrEmpty(lc)) localCodes.Add(lc);
            }

            int offset = 0;
            while (true)
            {
                Dictionary<string, object> res;
                if (!ApiGet("/vouchercampaign?pageSize=100&currentItem=" + offset, out res, out error))
                {
                    return false;
                }
                var rows = ExtractDataArray(res);
                if (rows.Count == 0) break;

                for (int i = 0; i < rows.Count; i++)
                {
                    var camp = rows[i];
                    long campId = GetLong(camp, "id");
                    string campCode = GetStr(camp, "code").Trim().ToUpperInvariant();
                    double priceVal = GetDouble(camp, "price");
                    if (priceVal <= 0) continue;
                    double minOrder = Math.Max(0, GetDouble(camp, "minOrder"));
                    if (minOrder <= 0) minOrder = Math.Max(0, GetDouble(camp, "prereqPrice"));
                    int usageLimit = Math.Max(0, GetInt(camp, "quantity", 0));
                    bool isActive = !camp.ContainsKey("isActive") || Convert.ToBoolean(camp["isActive"], CultureInfo.InvariantCulture);
                    if (!isActive) continue;

                    string endDateStr = GetStr(camp, "endDate").Trim();
                    string normEnds = "";
                    DateTime endDt;
                    if (!string.IsNullOrEmpty(endDateStr) && DateTime.TryParse(endDateStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out endDt))
                    {
                        normEnds = endDt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    }

                    var codesToImport = new List<string>();
                    if (campId > 0)
                    {
                        Dictionary<string, object> vRes;
                        string vErr;
                        if (ApiGet("/voucher?voucherCampaignId=" + campId.ToString(CultureInfo.InvariantCulture) + "&pageSize=100", out vRes, out vErr))
                        {
                            var vRows = ExtractDataArray(vRes);
                            for (int v = 0; v < vRows.Count; v++)
                            {
                                int st = GetInt(vRows[v], "status", 0);
                                if (st == 2 || st == 3) continue;
                                string vc = GetStr(vRows[v], "code").Trim().ToUpperInvariant();
                                if (!string.IsNullOrEmpty(vc)) codesToImport.Add(vc);
                            }
                        }
                    }
                    if (codesToImport.Count == 0 && !string.IsNullOrEmpty(campCode))
                    {
                        codesToImport.Add(campCode);
                    }

                    for (int cIdx = 0; cIdx < codesToImport.Count; cIdx++)
                    {
                        string code = codesToImport[cIdx];
                        if (localCodes.Contains(code)) continue;
                        var createPayload = new Dictionary<string, object>
                        {
                            { "code", code },
                            { "discount_type", "FIXED" },
                            { "discount_value", priceVal },
                            { "min_order_amount", minOrder },
                            { "max_discount_amount", 0 },
                            { "expires_at", normEnds },
                            { "usage_limit", usageLimit > 0 ? usageLimit : 1 },
                            { "is_active", true },
                            { "apply_scope", "ALL" }
                        };
                        string newId;
                        string cErr;
                        if (ApiClient.Instance.CreateCoupon(createPayload, out newId, out cErr))
                        {
                            localCodes.Add(code);
                            pulledCount++;
                        }
                    }
                }

                int total = GetInt(res, "total", 0);
                offset += rows.Count;
                if (total > 0 && offset >= total) break;
                if (rows.Count < 100) break;
            }

            return true;
        }

        public bool PullStaffAccounts(out int pulledCount, out string error)
        {
            pulledCount = 0;
            error = "";
            if (!IsConfigured) return false;

            Dictionary<string, object> res;
            if (!ApiGet("/users?pageSize=100", out res, out error))
            {
                return false;
            }

            var rows = ExtractDataArray(res);
            if (rows.Count == 0) return true;

            var list = new List<Dictionary<string, object>>();
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                long uId = GetLong(r, "id");
                string uName = GetStr(r, "userName").Trim();
                string gName = GetStr(r, "givenName").Trim();
                if (string.IsNullOrEmpty(gName)) gName = uName;
                if (string.IsNullOrEmpty(uName)) uName = "kv_" + uId;
                if (uId > 0 && !string.IsNullOrEmpty(gName))
                {
                    lock (_staffNameToKvUserId)
                    {
                        _staffNameToKvUserId[gName] = uId;
                        if (!string.IsNullOrEmpty(uName)) _staffNameToKvUserId[uName] = uId;
                    }
                }
                list.Add(new Dictionary<string, object>
                {
                    { "username", uName },
                    { "full_name", gName },
                    { "external_id", uId.ToString(CultureInfo.InvariantCulture) },
                    { "channel", "KIOTVIET" },
                    { "role", "STAFF" }
                });
            }

            pulledCount = ApiClient.Instance.SyncStaffAccountsFromChannel(list);
            return true;
        }

        public bool PullSalesReports(out int pulledInvoices, out int pulledReturns, out string error)
        {
            pulledInvoices = 0;
            pulledReturns = 0;
            error = "";
            if (!IsConfigured) return false;
            if (!EnsureBranchResolved(out error)) return false;

            var invoicesPayload = new List<Dictionary<string, object>>();
            int offset = 0;
            while (offset < 1000)
            {
                string query = "/invoices?status=1&pageSize=100&currentItem=" + offset.ToString(CultureInfo.InvariantCulture);
                if (BranchId > 0)
                {
                    query += "&branchIds=" + BranchId.ToString(CultureInfo.InvariantCulture);
                }
                Dictionary<string, object> res;
                string invErr;
                if (!ApiGet(query, out res, out invErr))
                {
                    break;
                }
                var rows = ExtractDataArray(res);
                if (rows.Count == 0) break;

                for (int i = 0; i < rows.Count; i++)
                {
                    var inv = rows[i];
                    if (inv == null) continue;
                    int st = GetInt(inv, "status", 1);
                    if (st != 1) continue;

                    string desc = GetStr(inv, "description").Trim();
                    if (desc.StartsWith("WMS ", StringComparison.OrdinalIgnoreCase)) continue;

                    string rawCode = GetStr(inv, "code").Trim();
                    if (string.IsNullOrEmpty(rawCode))
                    {
                        long iid = GetLong(inv, "id");
                        if (iid <= 0) continue;
                        rawCode = iid.ToString(CultureInfo.InvariantCulture);
                    }
                    string extCode = SalesChannelManager.SanitizeExternalOrderCode("KV-HD", rawCode);
                    if (string.IsNullOrEmpty(extCode)) continue;

                    string custName = GetStr(inv, "customerName").Trim();
                    if (string.IsNullOrEmpty(custName)) custName = "Khách lẻ";
                    string soldBy = GetStr(inv, "soldByName").Trim();
                    double total = GetDouble(inv, "total");
                    double discount = GetDouble(inv, "discount");
                    string purchaseDateStr = GetStr(inv, "purchaseDate").Trim();
                    if (string.IsNullOrEmpty(purchaseDateStr)) purchaseDateStr = GetStr(inv, "createdDate").Trim();
                    DateTime pDt;
                    string normCreatedAt = DateTime.TryParse(purchaseDateStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out pDt)
                        ? pDt.ToString("s")
                        : DateTime.Now.ToString("s");

                    var lines = new List<Dictionary<string, object>>();
                    int totalQty = 0;
                    if (inv.ContainsKey("invoiceDetails") && inv["invoiceDetails"] is object[])
                    {
                        var details = (object[])inv["invoiceDetails"];
                        for (int j = 0; j < details.Length; j++)
                        {
                            var d = details[j] as Dictionary<string, object>;
                            if (d == null) continue;
                            string sku = GetStr(d, "productCode").Trim();
                            string pName = GetStr(d, "productName").Trim();
                            if (string.IsNullOrEmpty(sku)) sku = !string.IsNullOrEmpty(pName) ? pName : "SP";
                            if (string.IsNullOrEmpty(pName)) pName = sku;
                            int q = (int)Math.Round(GetDouble(d, "quantity"));
                            if (q <= 0) q = GetInt(d, "quantity", 1);
                            if (q <= 0) q = 1;
                            double price = GetDouble(d, "price");
                            double lineDisc = GetDouble(d, "discount");
                            double netUnitPrice = Math.Max(0.0, price - lineDisc);
                            totalQty += q;
                            lines.Add(new Dictionary<string, object>
                            {
                                { "sku", sku },
                                { "name", pName },
                                { "quantity", q },
                                { "price", netUnitPrice }
                            });
                        }
                    }

                    invoicesPayload.Add(new Dictionary<string, object>
                    {
                        { "code", extCode },
                        { "customer_name", custName },
                        { "salesperson_name", soldBy },
                        { "discount_amount", discount },
                        { "subtotal_amount", total + discount },
                        { "total_amount", total },
                        { "total_items", totalQty > 0 ? totalQty : 1 },
                        { "payment_method", "CASH" },
                        { "created_at", normCreatedAt },
                        { "items", lines }
                    });
                }

                int totalCount = GetInt(res, "total", 0);
                offset += rows.Count;
                if (totalCount > 0 && offset >= totalCount) break;
                if (rows.Count < 100) break;
            }

            if (invoicesPayload.Count > 0)
            {
                pulledInvoices = ApiClient.Instance.SyncSalesOrdersBatchFromChannel(invoicesPayload);
            }

            var returnsPayload = new List<Dictionary<string, object>>();
            offset = 0;
            while (offset < 500)
            {
                string rQuery = "/returns?status=1&pageSize=100&currentItem=" + offset.ToString(CultureInfo.InvariantCulture);
                if (BranchId > 0)
                {
                    rQuery += "&branchIds=" + BranchId.ToString(CultureInfo.InvariantCulture);
                }
                Dictionary<string, object> rRes;
                string retErr;
                if (!ApiGet(rQuery, out rRes, out retErr))
                {
                    break;
                }
                var rows = ExtractDataArray(rRes);
                if (rows.Count == 0) break;

                for (int i = 0; i < rows.Count; i++)
                {
                    var ret = rows[i];
                    if (ret == null) continue;
                    string rawCode = GetStr(ret, "code").Trim();
                    if (string.IsNullOrEmpty(rawCode))
                    {
                        long rid = GetLong(ret, "id");
                        if (rid <= 0) continue;
                        rawCode = rid.ToString(CultureInfo.InvariantCulture);
                    }
                    string extCode = SalesChannelManager.SanitizeExternalOrderCode("KV-TH", rawCode);
                    if (string.IsNullOrEmpty(extCode)) continue;

                    string soldBy = GetStr(ret, "receivedByName").Trim();
                    if (string.IsNullOrEmpty(soldBy)) soldBy = GetStr(ret, "soldByName").Trim();
                    double retTotal = GetDouble(ret, "returnTotal");
                    if (retTotal <= 0) retTotal = GetDouble(ret, "totalPayment");
                    string retDateStr = GetStr(ret, "returnDate").Trim();
                    if (string.IsNullOrEmpty(retDateStr)) retDateStr = GetStr(ret, "createdDate").Trim();
                    DateTime rDt;
                    string normCreatedAt = DateTime.TryParse(retDateStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out rDt)
                        ? rDt.ToString("s")
                        : DateTime.Now.ToString("s");

                    var lines = new List<Dictionary<string, object>>();
                    int totalQty = 0;
                    if (ret.ContainsKey("returnDetails") && ret["returnDetails"] is object[])
                    {
                        var details = (object[])ret["returnDetails"];
                        for (int j = 0; j < details.Length; j++)
                        {
                            var d = details[j] as Dictionary<string, object>;
                            if (d == null) continue;
                            string sku = GetStr(d, "productCode").Trim();
                            string pName = GetStr(d, "productName").Trim();
                            if (string.IsNullOrEmpty(sku)) sku = !string.IsNullOrEmpty(pName) ? pName : "SP";
                            if (string.IsNullOrEmpty(pName)) pName = sku;
                            int q = (int)Math.Round(GetDouble(d, "quantity"));
                            if (q <= 0) q = GetInt(d, "quantity", 1);
                            if (q <= 0) q = 1;
                            double price = GetDouble(d, "price");
                            totalQty += q;
                            lines.Add(new Dictionary<string, object>
                            {
                                { "sku", sku },
                                { "name", pName },
                                { "quantity", q },
                                { "price", price }
                            });
                        }
                    }

                    returnsPayload.Add(new Dictionary<string, object>
                    {
                        { "code", extCode },
                        { "salesperson_name", soldBy },
                        { "reason", "Trả hàng KiotViet " + rawCode },
                        { "total_amount", retTotal },
                        { "total_items", totalQty > 0 ? totalQty : 1 },
                        { "created_at", normCreatedAt },
                        { "items", lines }
                    });
                }

                int totalCount = GetInt(rRes, "total", 0);
                offset += rows.Count;
                if (totalCount > 0 && offset >= totalCount) break;
                if (rows.Count < 100) break;
            }

            if (returnsPayload.Count > 0)
            {
                pulledReturns = ApiClient.Instance.SyncSalesReturnsBatchFromChannel(returnsPayload);
            }

            return true;
        }

        public void PushProductInBackground(string sku, string barcode, string name, double retailPrice, double costPrice, string unit, string imageUrl = "")
        {
            if (!IsConfigured) return;
            string cleanSku = (sku ?? "").Trim();
            string cleanName = (name ?? "").Trim();
            if (string.IsNullOrEmpty(cleanSku) || string.IsNullOrEmpty(cleanName)) return;

            string cleanBarcode = (barcode ?? "").Trim();
            string cleanUnit = string.IsNullOrEmpty((unit ?? "").Trim()) ? "Cái" : unit.Trim();
            string cleanImg = (imageUrl ?? "").Trim();

            System.Threading.ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    Dictionary<string, object> lookupRes;
                    string lookupErr;
                    long existingId = 0;
                    if (ApiGet("/products/code/" + Uri.EscapeDataString(cleanSku), out lookupRes, out lookupErr))
                    {
                        existingId = ExtractEntityId(lookupRes);
                    }

                    var payload = new Dictionary<string, object>
                    {
                        { "code", cleanSku },
                        { "name", cleanName },
                        { "basePrice", retailPrice },
                        { "unit", cleanUnit },
                        { "allowsSale", true }
                    };
                    if (costPrice > 0) payload["cost"] = costPrice;
                    if (!string.IsNullOrEmpty(cleanBarcode) && !string.Equals(cleanBarcode, cleanSku, StringComparison.OrdinalIgnoreCase))
                    {
                        payload["barCode"] = cleanBarcode;
                    }
                    if (IsHttpUrl(cleanImg))
                    {
                        payload["images"] = new object[] { cleanImg };
                    }

                    Dictionary<string, object> saveRes;
                    string saveErr;
                    if (existingId > 0)
                    {
                        ApiPut("/products/" + existingId.ToString(CultureInfo.InvariantCulture), payload, out saveRes, out saveErr);
                    }
                    else
                    {
                        long catId;
                        if (GetDefaultCategoryId(out catId, out saveErr))
                        {
                            payload["categoryId"] = catId;
                            ApiPost("/products", payload, out saveRes, out saveErr);
                        }
                    }
                }
                catch
                {
                }
            });
        }

        public void PushCustomerInBackground(string code, string name, string phone, string address, string notes)
        {
            if (!IsConfigured) return;
            string cleanCode = (code ?? "").Trim();
            string cleanName = (name ?? "").Trim();
            if (string.IsNullOrEmpty(cleanCode) || string.IsNullOrEmpty(cleanName)) return;

            string cleanPhone = (phone ?? "").Trim();
            string cleanAddress = (address ?? "").Trim();
            string cleanNotes = (notes ?? "").Trim();

            System.Threading.ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    string err;
                    if (!EnsureBranchResolved(out err)) return;

                    Dictionary<string, object> lookupRes;
                    string lookupErr;
                    long existingId = 0;
                    if (ApiGet("/customers/code/" + Uri.EscapeDataString(cleanCode), out lookupRes, out lookupErr))
                    {
                        existingId = ExtractEntityId(lookupRes);
                    }

                    var payload = new Dictionary<string, object>
                    {
                        { "code", cleanCode },
                        { "name", cleanName },
                        { "branchId", BranchId }
                    };
                    if (!string.IsNullOrEmpty(cleanPhone)) payload["contactNumber"] = cleanPhone;
                    if (!string.IsNullOrEmpty(cleanAddress)) payload["address"] = cleanAddress;
                    if (!string.IsNullOrEmpty(cleanNotes)) payload["comments"] = cleanNotes;

                    Dictionary<string, object> saveRes;
                    string saveErr;
                    if (existingId > 0)
                    {
                        ApiPut("/customers/" + existingId.ToString(CultureInfo.InvariantCulture), payload, out saveRes, out saveErr);
                    }
                    else
                    {
                        ApiPost("/customers", payload, out saveRes, out saveErr);
                    }
                }
                catch
                {
                }
            });
        }

        public bool PushSalesInvoice(string orderCode, string customerCode, string customerName, string customerPhone, decimal discountAmount, decimal totalPaid, List<Dictionary<string, object>> items, out string kiotInvoiceCode, out string error, string salespersonName = "")
        {
            kiotInvoiceCode = "";
            error = "";

            if (!IsConfigured)
            {
                error = "Tích hợp KiotViet đang tắt hoặc chưa cấu hình.";
                return false;
            }

            if (!EnsureBranchResolved(out error)) return false;
            long branchId = BranchId;

            var details = new List<Dictionary<string, object>>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    string sku = GetStr(it, "sku").Trim();
                    string name = GetStr(it, "name").Trim();
                    int qty = GetInt(it, "quantity", 1);
                    double price = GetDouble(it, "unit_price");
                    if (string.IsNullOrEmpty(sku) || qty <= 0) continue;

                    details.Add(new Dictionary<string, object>
                    {
                        { "productCode", sku },
                        { "productName", name },
                        { "quantity", qty },
                        { "price", price },
                        { "discount", 0 }
                    });
                }
            }

            if (details.Count == 0)
            {
                error = "Không có dòng sản phẩm hợp lệ để đẩy lên KiotViet.";
                return false;
            }

            string cleanCustCode = (customerCode ?? "").Trim();
            string cleanCustName = (customerName ?? "").Trim();
            string cleanCustPhone = (customerPhone ?? "").Trim();
            string desc = "WMS " + (orderCode ?? "");
            if (!string.IsNullOrEmpty(cleanCustName) && !string.Equals(cleanCustName, "Khách lẻ", StringComparison.OrdinalIgnoreCase))
            {
                desc += " | KH: " + cleanCustName + (string.IsNullOrEmpty(cleanCustPhone) ? "" : (" (" + cleanCustPhone + ")"));
            }

            var payload = new Dictionary<string, object>
            {
                { "branchId", branchId },
                { "discount", (double)discountAmount },
                { "totalPayment", (double)totalPaid },
                { "description", desc },
                { "invoiceDetails", details }
            };

            long soldById = 0;
            lock (_staffNameToKvUserId)
            {
                if (!string.IsNullOrEmpty(salespersonName))
                {
                    _staffNameToKvUserId.TryGetValue(salespersonName, out soldById);
                }
                if (soldById <= 0 && _staffNameToKvUserId.Count > 0)
                {
                    foreach (var kv in _staffNameToKvUserId)
                    {
                        if (kv.Value > 0)
                        {
                            soldById = kv.Value;
                            break;
                        }
                    }
                }
            }
            if (soldById <= 0)
            {
                Dictionary<string, object> usersRes;
                string usersErr;
                if (ApiGet("/users?pageSize=20", out usersRes, out usersErr))
                {
                    var uRows = ExtractDataArray(usersRes);
                    for (int i = 0; i < uRows.Count; i++)
                    {
                        long uid = GetLong(uRows[i], "id");
                        string uname = GetStr(uRows[i], "givenName").Trim();
                        if (string.IsNullOrEmpty(uname)) uname = GetStr(uRows[i], "userName").Trim();
                        if (uid > 0)
                        {
                            if (soldById <= 0) soldById = uid;
                            if (!string.IsNullOrEmpty(uname))
                            {
                                lock (_staffNameToKvUserId)
                                {
                                    _staffNameToKvUserId[uname] = uid;
                                }
                            }
                        }
                    }
                }
            }
            if (soldById > 0)
            {
                payload["soldById"] = soldById;
            }

            if (!string.IsNullOrEmpty(cleanCustCode))
            {
                payload["customerCode"] = cleanCustCode;
            }

            Dictionary<string, object> res;
            if (!ApiPost("/invoices", payload, out res, out error))
            {
                if (!string.IsNullOrEmpty(cleanCustCode))
                {
                    payload.Remove("customerCode");
                    string retryErr;
                    if (ApiPost("/invoices", payload, out res, out retryErr))
                    {
                        error = "";
                        if (res != null) kiotInvoiceCode = GetStr(res, "code");
                        return true;
                    }
                }
                return false;
            }

            if (res != null)
            {
                kiotInvoiceCode = GetStr(res, "code");
            }
            return true;
        }

        public void PushPurchaseOrderInBackground(string receiptCode, string supplierCode, string supplierName, string notes, List<Dictionary<string, object>> lines)
        {
            if (!IsConfigured || lines == null || lines.Count == 0) return;
            var linesCopy = new List<Dictionary<string, object>>(lines);
            System.Threading.ThreadPool.QueueUserWorkItem((state) =>
            {
                string poCode;
                string err;
                if (PushPurchaseOrder(receiptCode, supplierCode, supplierName, notes, linesCopy, out poCode, out err))
                {
                    SalesChannelManager.Instance.RaiseSyncWarning("Đã đồng bộ phiếu nhập KiotViet: " + (string.IsNullOrEmpty(poCode) ? receiptCode : poCode));
                }
                else if (!string.IsNullOrEmpty(err))
                {
                    SalesChannelManager.Instance.RaiseSyncWarning("Lỗi đẩy phiếu nhập KiotViet: " + err);
                }
            });
        }

        public bool PushPurchaseOrder(string receiptCode, string supplierCode, string supplierName, string notes, List<Dictionary<string, object>> lines, out string kiotPoCode, out string error)
        {
            kiotPoCode = "";
            error = "";
            if (!IsConfigured)
            {
                error = "Tích hợp KiotViet đang tắt hoặc chưa cấu hình.";
                return false;
            }
            if (!EnsureBranchResolved(out error)) return false;
            long branchId = BranchId;

            var qtyBySku = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var nameBySku = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var costBySku = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var skuOrder = new List<string>();
            if (lines != null)
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    var ln = lines[i];
                    if (ln == null) continue;
                    string sku = GetStr(ln, "sku").Trim();
                    int qty = GetInt(ln, "quantity", 0);
                    if (string.IsNullOrEmpty(sku) || qty <= 0) continue;
                    if (!qtyBySku.ContainsKey(sku))
                    {
                        qtyBySku[sku] = 0;
                        skuOrder.Add(sku);
                    }
                    qtyBySku[sku] += qty;
                    string nm = GetStr(ln, "name").Trim();
                    if (!string.IsNullOrEmpty(nm) && !nameBySku.ContainsKey(sku)) nameBySku[sku] = nm;
                    double cp = GetDouble(ln, "cost_price");
                    if (cp > 0 && !costBySku.ContainsKey(sku)) costBySku[sku] = cp;
                }
            }
            if (skuOrder.Count == 0)
            {
                error = "Không có dòng sản phẩm hợp lệ để đẩy phiếu nhập lên KiotViet.";
                return false;
            }

            var prodIdBySku = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var prodNameBySku = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var prodCostBySku = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            int offset = 0;
            while (true)
            {
                Dictionary<string, object> pRes;
                string pErr;
                if (!ApiGet("/products?includeInventory=true&pageSize=100&currentItem=" + offset, out pRes, out pErr)) break;
                var rows = ExtractDataArray(pRes);
                if (rows.Count == 0) break;
                for (int i = 0; i < rows.Count; i++)
                {
                    string pCode = GetStr(rows[i], "code").Trim();
                    long pId = GetLong(rows[i], "id");
                    if (string.IsNullOrEmpty(pCode) || pId <= 0) continue;
                    prodIdBySku[pCode] = pId;
                    prodNameBySku[pCode] = GetStr(rows[i], "name").Trim();
                    prodCostBySku[pCode] = ExtractProductCost(rows[i], branchId);
                }
                int total = GetInt(pRes, "total", 0);
                offset += rows.Count;
                if ((total > 0 && offset >= total) || rows.Count < 100) break;
            }

            var details = new List<Dictionary<string, object>>();
            for (int i = 0; i < skuOrder.Count; i++)
            {
                string sku = skuOrder[i];
                long pId = 0;
                prodIdBySku.TryGetValue(sku, out pId);
                if (pId <= 0) continue;
                string pName = prodNameBySku.ContainsKey(sku) && !string.IsNullOrEmpty(prodNameBySku[sku])
                    ? prodNameBySku[sku]
                    : (nameBySku.ContainsKey(sku) ? nameBySku[sku] : sku);
                double pCost = prodCostBySku.ContainsKey(sku) && prodCostBySku[sku] > 0
                    ? prodCostBySku[sku]
                    : (costBySku.ContainsKey(sku) ? costBySku[sku] : 0);
                details.Add(new Dictionary<string, object>
                {
                    { "productId", pId },
                    { "productCode", sku },
                    { "productName", pName },
                    { "quantity", qtyBySku[sku] },
                    { "price", pCost },
                    { "discount", 0 }
                });
            }
            if (details.Count == 0)
            {
                error = "Không tìm thấy mã hàng tương ứng trên KiotViet.";
                return false;
            }

            long purchaseById = 0;
            lock (_staffNameToKvUserId)
            {
                foreach (var kv in _staffNameToKvUserId)
                {
                    if (kv.Value > 0)
                    {
                        purchaseById = kv.Value;
                        break;
                    }
                }
            }
            if (purchaseById <= 0)
            {
                Dictionary<string, object> usersRes;
                string usersErr;
                if (ApiGet("/users?pageSize=20", out usersRes, out usersErr))
                {
                    var uRows = ExtractDataArray(usersRes);
                    for (int i = 0; i < uRows.Count; i++)
                    {
                        long uid = GetLong(uRows[i], "id");
                        string uname = GetStr(uRows[i], "givenName").Trim();
                        if (string.IsNullOrEmpty(uname)) uname = GetStr(uRows[i], "userName").Trim();
                        if (uid > 0)
                        {
                            if (purchaseById <= 0) purchaseById = uid;
                            if (!string.IsNullOrEmpty(uname))
                            {
                                lock (_staffNameToKvUserId)
                                {
                                    _staffNameToKvUserId[uname] = uid;
                                }
                            }
                        }
                    }
                }
            }

            long supplierId = 0;
            long fallbackSupplierId = 0;
            string cleanSupCode = (supplierCode ?? "").Trim();
            string cleanSupName = (supplierName ?? "").Trim();
            Dictionary<string, object> supRes;
            string supErr;
            if (ApiGet("/suppliers?pageSize=100", out supRes, out supErr))
            {
                var sRows = ExtractDataArray(supRes);
                for (int i = 0; i < sRows.Count; i++)
                {
                    long sid = GetLong(sRows[i], "id");
                    if (sid <= 0) continue;
                    if (fallbackSupplierId <= 0) fallbackSupplierId = sid;
                    string sc = GetStr(sRows[i], "code").Trim();
                    string sn = GetStr(sRows[i], "name").Trim();
                    if (!string.IsNullOrEmpty(cleanSupCode) && string.Equals(sc, cleanSupCode, StringComparison.OrdinalIgnoreCase))
                    {
                        supplierId = sid;
                        break;
                    }
                    if (!string.IsNullOrEmpty(cleanSupName) && string.Equals(sn, cleanSupName, StringComparison.OrdinalIgnoreCase))
                    {
                        supplierId = sid;
                    }
                }
            }

            string desc = "WMS " + (receiptCode ?? "");
            if (!string.IsNullOrEmpty(notes)) desc += " · " + notes.Trim();
            var payload = new Dictionary<string, object>
            {
                { "branchId", branchId },
                { "isDraft", false },
                { "discount", 0 },
                { "totalPayment", 0 },
                { "description", desc },
                { "purchaseOrderDetails", details }
            };
            if (purchaseById > 0) payload["purchaseById"] = purchaseById;
            if (supplierId > 0) payload["supplierId"] = supplierId;

            Dictionary<string, object> res;
            if (!ApiPost("/purchaseorders", payload, out res, out error))
            {
                if (supplierId <= 0 && fallbackSupplierId > 0)
                {
                    payload["supplierId"] = fallbackSupplierId;
                    string retryErr;
                    if (ApiPost("/purchaseorders", payload, out res, out retryErr))
                    {
                        error = "";
                        if (res != null) kiotPoCode = GetStr(res, "code");
                        return true;
                    }
                    if (!string.IsNullOrEmpty(retryErr)) error = retryErr;
                }
                return false;
            }
            if (res != null) kiotPoCode = GetStr(res, "code");
            return true;
        }

        private static bool IsHttpUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            return url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        private static string ExtractFirstImageUrl(Dictionary<string, object> product)
        {
            if (product == null || !product.ContainsKey("images") || product["images"] == null) return "";
            var arr = product["images"] as object[];
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    string u = Convert.ToString(arr[i], CultureInfo.InvariantCulture) ?? "";
                    u = u.Trim();
                    if (!string.IsNullOrEmpty(u)) return u;
                }
            }
            string single = product["images"] as string;
            return (single ?? "").Trim();
        }

        private static int ExtractProductOnHand(Dictionary<string, object> product, long preferredBranchId)
        {
            if (product == null || !product.ContainsKey("inventories") || product["inventories"] == null) return 0;
            var arr = product["inventories"] as object[];
            if (arr == null || arr.Length == 0) return 0;

            int fallbackQty = 0;
            for (int i = 0; i < arr.Length; i++)
            {
                var inv = arr[i] as Dictionary<string, object>;
                if (inv == null) continue;
                int q = Math.Max(0, (int)Math.Round(GetDouble(inv, "onHand"), MidpointRounding.AwayFromZero));
                if (i == 0) fallbackQty = q;
                if (preferredBranchId > 0 && GetLong(inv, "branchId") == preferredBranchId)
                {
                    return q;
                }
            }
            return fallbackQty;
        }

        private static double ExtractProductCost(Dictionary<string, object> product, long preferredBranchId)
        {
            if (product == null || !product.ContainsKey("inventories") || product["inventories"] == null) return 0;
            var arr = product["inventories"] as object[];
            if (arr == null || arr.Length == 0) return 0;

            double fallbackCost = 0;
            for (int i = 0; i < arr.Length; i++)
            {
                var inv = arr[i] as Dictionary<string, object>;
                if (inv == null) continue;
                double c = GetDouble(inv, "cost");
                if (i == 0) fallbackCost = c;
                if (preferredBranchId > 0 && GetLong(inv, "branchId") == preferredBranchId)
                {
                    return c;
                }
            }
            return fallbackCost;
        }

        private static string BuildAddress(Dictionary<string, object> obj)
        {
            string addr = GetStr(obj, "address").Trim();
            if (!string.IsNullOrEmpty(addr)) return addr;
            string ward = GetStr(obj, "wardName").Trim();
            string loc = GetStr(obj, "locationName").Trim();
            if (!string.IsNullOrEmpty(ward) && !string.IsNullOrEmpty(loc)) return ward + ", " + loc;
            return !string.IsNullOrEmpty(loc) ? loc : ward;
        }

        private static List<Dictionary<string, object>> ExtractDataArray(Dictionary<string, object> root)
        {
            var list = new List<Dictionary<string, object>>();
            if (root == null || !root.ContainsKey("data") || root["data"] == null) return list;
            var arr = root["data"] as object[];
            if (arr == null) return list;
            for (int i = 0; i < arr.Length; i++)
            {
                var d = arr[i] as Dictionary<string, object>;
                if (d != null) list.Add(d);
            }
            return list;
        }

        private string ExtractWebError(WebException wex, string fallback)
        {
            try
            {
                if (wex.Response != null)
                {
                    using (var resp = (HttpWebResponse)wex.Response)
                    using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string body = reader.ReadToEnd();
                        var obj = _serializer.DeserializeObject(body) as Dictionary<string, object>;
                        if (obj != null)
                        {
                            string errDesc = GetStr(obj, "error_description");
                            if (!string.IsNullOrEmpty(errDesc)) return "KiotViet: " + errDesc;
                            string msg = GetStr(obj, "message");
                            if (!string.IsNullOrEmpty(msg)) return "KiotViet: " + msg;
                            if (obj.ContainsKey("responseStatus") && obj["responseStatus"] is Dictionary<string, object>)
                            {
                                var rs = (Dictionary<string, object>)obj["responseStatus"];
                                string rsMsg = GetStr(rs, "message");
                                if (!string.IsNullOrEmpty(rsMsg)) return "KiotViet: " + rsMsg;
                            }
                        }
                        return fallback + " (HTTP " + ((int)resp.StatusCode).ToString(CultureInfo.InvariantCulture) + ")";
                    }
                }
            }
            catch
            {
            }
            return fallback + " (" + wex.Message + ")";
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return Convert.ToString(d[key], CultureInfo.InvariantCulture) ?? "";
        }

        private static int GetInt(Dictionary<string, object> d, string key, int defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            int v;
            return int.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : defVal;
        }

        private static long GetLong(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            long v;
            return long.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        private static double GetDouble(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            double v;
            return double.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            if (d[key] is bool) return (bool)d[key];
            string s = (Convert.ToString(d[key], CultureInfo.InvariantCulture) ?? "").Trim();
            bool b;
            if (bool.TryParse(s, out b)) return b;
            if (s == "1") return true;
            if (s == "0") return false;
            return defVal;
        }

        private static bool HasBranchIds(Dictionary<string, object> d)
        {
            if (d == null || !d.ContainsKey("branchIds") || d["branchIds"] == null) return false;
            var arr = d["branchIds"] as object[];
            if (arr != null) return arr.Length > 0;
            var col = d["branchIds"] as ICollection;
            if (col != null) return col.Count > 0;
            return false;
        }

        private static bool ContainsBranchId(Dictionary<string, object> d, long branchId)
        {
            if (d == null || branchId <= 0 || !d.ContainsKey("branchIds") || d["branchIds"] == null) return false;
            var arr = d["branchIds"] as object[];
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    long v;
                    if (arr[i] != null && long.TryParse(Convert.ToString(arr[i], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v) && v == branchId)
                    {
                        return true;
                    }
                }
                return false;
            }
            var col = d["branchIds"] as IEnumerable;
            if (col != null)
            {
                foreach (var item in col)
                {
                    long v;
                    if (item != null && long.TryParse(Convert.ToString(item, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v) && v == branchId)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}


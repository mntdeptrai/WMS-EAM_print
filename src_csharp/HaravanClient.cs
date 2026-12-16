using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace WmsNative
{
    public class HaravanVariantRef
    {
        public long ProductId { get; set; }
        public long VariantId { get; set; }
    }

    public class HaravanClient : ISalesChannelClient
    {
        private static HaravanClient _instance;
        private static readonly object _lock = new object();

        public static HaravanClient Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                        {
                            _instance = new HaravanClient(true);
                            SalesChannelManager.Instance.RegisterClient(_instance);
                        }
                    }
                }
                return _instance;
            }
        }

        private readonly bool _isSingleton;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer { MaxJsonLength = 33554432 };
        private readonly object _stateLock = new object();
        private readonly object _syncLock = new object();
        private readonly Dictionary<string, HaravanVariantRef> _skuVariantMap = new Dictionary<string, HaravanVariantRef>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _custCodeToHaravanId = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _custNameToHaravanId = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private bool _variantsLoadedOnce;
        private bool _localEnabled;
        private string _apiBaseUrl = "https://apis.haravan.com";
        private volatile bool _backgroundSyncing = false;
        private DateTime _lastAutoSyncUtc = DateTime.MinValue;

        public HaravanClient() : this(false)
        {
        }

        private HaravanClient(bool isSingleton)
        {
            _isSingleton = isSingleton;
        }

        public SalesChannelKind Kind { get { return SalesChannelKind.Haravan; } }
        public string DisplayName { get { return "Haravan"; } }
        public string SelectedBranchName { get { return LocationName ?? ""; } }

        public string ApiBaseUrl
        {
            get { return _apiBaseUrl; }
            set
            {
                string v = (value ?? "").Trim().TrimEnd('/');
                _apiBaseUrl = string.IsNullOrEmpty(v) ? "https://apis.haravan.com" : v;
            }
        }

        public bool Enabled
        {
            get
            {
                return _isSingleton
                    ? (SalesChannelManager.Instance.ActiveKind == SalesChannelKind.Haravan)
                    : _localEnabled;
            }
            set
            {
                if (_isSingleton)
                {
                    if (value)
                    {
                        SalesChannelManager.Instance.ActiveKind = SalesChannelKind.Haravan;
                    }
                    else if (SalesChannelManager.Instance.ActiveKind == SalesChannelKind.Haravan)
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

        public string ShopDomain { get; set; }
        public string AccessToken { get; set; }
        public long LocationId { get; set; }
        public string LocationName { get; set; }

        public bool IsConfigured
        {
            get
            {
                return Enabled && !string.IsNullOrEmpty((AccessToken ?? "").Trim());
            }
        }

        public void ApplyConfig(string shopDomain, string accessToken, long locationId, string locationName)
        {
            ApplyConfig(Enabled, shopDomain, accessToken, locationId, locationName);
        }

        public void ApplyConfig(bool enabled, string shopDomain, string accessToken, long locationId, string locationName)
        {
            Enabled = enabled;
            ShopDomain = (shopDomain ?? "").Trim();
            AccessToken = (accessToken ?? "").Trim();
            LocationId = locationId;
            LocationName = (locationName ?? "").Trim();
        }

        public void ClearConfig()
        {
            lock (_stateLock)
            {
                _skuVariantMap.Clear();
                _custCodeToHaravanId.Clear();
                _custNameToHaravanId.Clear();
                _variantsLoadedOnce = false;
            }
            _lastAutoSyncUtc = DateTime.MinValue;
            Enabled = false;
            ShopDomain = "";
            AccessToken = "";
            LocationId = 0;
            LocationName = "";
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

        private bool ApiRequest(string method, string pathAndQuery, object bodyPayload, out Dictionary<string, object> result, out string error)
        {
            result = null;
            string token = (AccessToken ?? "").Trim();
            if (string.IsNullOrEmpty(token))
            {
                error = "Vui lòng nhập Private App AccessToken của Haravan.";
                return false;
            }

            EnsureTls12();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(_apiBaseUrl + pathAndQuery);
                req.Method = method;
                req.Accept = "application/json";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 20000;
                req.Headers.Add("Authorization", "Bearer " + token);

                if (bodyPayload != null)
                {
                    req.ContentType = "application/json; charset=utf-8";
                    string json = _serializer.Serialize(bodyPayload);
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    req.ContentLength = bytes.Length;
                    using (var stream = req.GetRequestStream())
                    {
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }

                string raw;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    raw = reader.ReadToEnd();
                }

                if (!string.IsNullOrEmpty((raw ?? "").Trim()))
                {
                    result = _serializer.DeserializeObject(raw) as Dictionary<string, object>;
                }
                if (result == null)
                {
                    result = new Dictionary<string, object>();
                }
                error = "";
                return true;
            }
            catch (WebException wex)
            {
                error = ExtractWebError(wex, "Lỗi gọi API Haravan.");
                return false;
            }
            catch (Exception ex)
            {
                error = "Lỗi kết nối Haravan: " + ex.Message;
                return false;
            }
        }

        public bool TestConnection(out List<ChannelBranchOption> branches, out string error)
        {
            branches = new List<ChannelBranchOption>();
            Dictionary<string, object> res;
            if (!ApiRequest("GET", "/com/locations.json", null, out res, out error))
            {
                return false;
            }

            var locs = ExtractSubDictList(res, "locations");
            for (int i = 0; i < locs.Count; i++)
            {
                long id = GetLong(locs[i], "id");
                string name = GetStr(locs[i], "name").Trim();
                if (id > 0 && !string.IsNullOrEmpty(name))
                {
                    branches.Add(new ChannelBranchOption { Id = id, Name = name });
                }
            }
            return true;
        }

        public void TriggerBackgroundSync(bool forceImmediate)
        {
            if (!IsConfigured || _backgroundSyncing) return;
            if (!forceImmediate && (DateTime.UtcNow - _lastAutoSyncUtc).TotalSeconds < 60) return;

            _backgroundSyncing = true;
            ThreadPool.QueueUserWorkItem((state) =>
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

        private bool RefreshProductMap(List<Dictionary<string, object>> flattenedOutput, HashSet<string> remoteSkuSet, out string error)
        {
            error = "";
            for (int page = 1; page <= 200; page++)
            {
                Dictionary<string, object> res;
                if (!ApiRequest("GET", "/com/products.json?page=" + page.ToString(CultureInfo.InvariantCulture) + "&limit=50", null, out res, out error))
                {
                    return false;
                }
                var products = ExtractSubDictList(res, "products");
                if (products.Count == 0) break;

                for (int i = 0; i < products.Count; i++)
                {
                    var prod = products[i];
                    long productId = GetLong(prod, "id");
                    string prodTitle = GetStr(prod, "title").Trim();
                    string prodType = GetStr(prod, "product_type").Trim();
                    string imageUrl = ExtractHaravanProductImage(prod);
                    var variants = ExtractSubDictList(prod, "variants");

                    for (int v = 0; v < variants.Count; v++)
                    {
                        var vr = variants[v];
                        long variantId = GetLong(vr, "id");
                        string sku = GetStr(vr, "sku").Trim();
                        if (string.IsNullOrEmpty(sku)) continue;

                        string barcode = GetStr(vr, "barcode").Trim();
                        string vTitle = GetStr(vr, "title").Trim();
                        string fullName = prodTitle;
                        if (!string.IsNullOrEmpty(vTitle) && !string.Equals(vTitle, "Default Title", StringComparison.OrdinalIgnoreCase))
                        {
                            fullName = string.IsNullOrEmpty(prodTitle) ? vTitle : (prodTitle + " - " + vTitle);
                        }
                        if (string.IsNullOrEmpty(fullName)) fullName = sku;

                        double retailPrice = GetDouble(vr, "price");
                        double costPrice = GetDouble(vr, "cost_price");
                        int onHand = Math.Max(0, (int)Math.Round(GetDouble(vr, "inventory_quantity"), MidpointRounding.AwayFromZero));

                        if (productId > 0 && variantId > 0)
                        {
                            lock (_stateLock)
                            {
                                _skuVariantMap[sku] = new HaravanVariantRef { ProductId = productId, VariantId = variantId };
                            }
                        }
                        if (remoteSkuSet != null)
                        {
                            remoteSkuSet.Add(sku);
                        }
                        if (flattenedOutput != null)
                        {
                            flattenedOutput.Add(new Dictionary<string, object>
                            {
                                { "sku", sku },
                                { "barcode", barcode },
                                { "name", fullName },
                                { "unit", "Cái" },
                                { "retail_price", retailPrice },
                                { "cost_price", costPrice },
                                { "channel_stock", onHand },
                                { "image_url", imageUrl },
                                { "product_type", prodType }
                            });
                        }
                    }
                }

                if (products.Count < 50) break;
            }

            lock (_stateLock)
            {
                _variantsLoadedOnce = true;
            }
            return true;
        }

        public bool SyncTwoWay(out ChannelSyncSummary summary, out string error)
        {
            summary = new ChannelSyncSummary();
            error = "";

            lock (_syncLock)
            {
                var pulledItemsPayload = new List<Dictionary<string, object>>();
                var remoteSkuSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (!RefreshProductMap(pulledItemsPayload, remoteSkuSet, out error))
                {
                    return false;
                }

                var localItems = ApiClient.Instance.GetItemsForSync();
                int failedPushItems = 0;
                string firstPushItemErr = "";
                for (int i = 0; i < localItems.Count; i++)
                {
                    var item = localItems[i];
                    string sku = GetStr(item, "sku").Trim();
                    string barcode = GetStr(item, "barcode").Trim();
                    string name = GetStr(item, "name").Trim();
                    if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name)) continue;
                    if (remoteSkuSet.Contains(sku)) continue;

                    double retailPrice = GetDouble(item, "retail_price");
                    int totalStock = Math.Max(0, GetInt(item, "total_stock", 0));
                    string productType = GetStr(item, "product_type").Trim();
                    var req = BuildHaravanProductPayload(name, sku, barcode, retailPrice, totalStock, productType);
                    Dictionary<string, object> postRes;
                    string postErr;
                    if (ApiRequest("POST", "/com/products.json", req, out postRes, out postErr))
                    {
                        summary.PushedItems++;
                        remoteSkuSet.Add(sku);
                        CacheCreatedProductVariant(postRes, sku);
                    }
                    else
                    {
                        failedPushItems++;
                        if (string.IsNullOrEmpty(firstPushItemErr) && !string.IsNullOrEmpty(postErr))
                        {
                            firstPushItemErr = postErr;
                        }
                    }
                }
                if (failedPushItems > 0)
                {
                    string warn = "Không đẩy được " + failedPushItems.ToString(CultureInfo.InvariantCulture) + " SKU lên Haravan"
                        + (string.IsNullOrEmpty(firstPushItemErr) ? "." : (": " + firstPushItemErr));
                    summary.SyncWarning = warn;
                    SalesChannelManager.Instance.RaiseSyncWarning(warn);
                }

                var pulledCustPayload = new List<Dictionary<string, object>>();
                var remoteCustCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var remoteCustPhones = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int page = 1; page <= 200; page++)
                {
                    Dictionary<string, object> res;
                    if (!ApiRequest("GET", "/com/customers.json?page=" + page.ToString(CultureInfo.InvariantCulture) + "&limit=50", null, out res, out error))
                    {
                        return false;
                    }
                    var customers = ExtractSubDictList(res, "customers");
                    if (customers.Count == 0) break;

                    for (int i = 0; i < customers.Count; i++)
                    {
                        var c = customers[i];
                        long cid = GetLong(c, "id");
                        string note = GetStr(c, "note").Trim();
                        string code = ExtractWmsCodeFromNote(note);
                        if (string.IsNullOrEmpty(code) && cid > 0)
                        {
                            code = "HRV-" + cid.ToString(CultureInfo.InvariantCulture);
                        }
                        string name = BuildHaravanCustomerName(c);
                        string phone = GetStr(c, "phone").Trim();
                        string normPhone = SalesChannelManager.NormalizePhone(phone);
                        string address = ExtractHaravanAddress(c);

                        if (!string.IsNullOrEmpty(code))
                        {
                            remoteCustCodes.Add(code);
                            if (cid > 0)
                            {
                                lock (_stateLock)
                                {
                                    _custCodeToHaravanId[code] = cid;
                                    if (!string.IsNullOrEmpty(name)) _custNameToHaravanId[name] = cid;
                                }
                            }
                        }
                        if (!string.IsNullOrEmpty(normPhone)) remoteCustPhones.Add(normPhone);

                        if (!string.IsNullOrEmpty(code) && !string.IsNullOrEmpty(name))
                        {
                            pulledCustPayload.Add(new Dictionary<string, object>
                            {
                                { "code", code },
                                { "name", name },
                                { "phone", string.IsNullOrEmpty(normPhone) ? phone : normPhone },
                                { "address", address },
                                { "notes", StripWmsTagFromNote(note) }
                            });
                        }
                    }

                    if (customers.Count < 50) break;
                }

                var localCustomers = ApiClient.Instance.GetCustomersForSync();
                for (int i = 0; i < localCustomers.Count; i++)
                {
                    var c = localCustomers[i];
                    string code = GetStr(c, "code").Trim();
                    string name = GetStr(c, "name").Trim();
                    string phone = GetStr(c, "phone").Trim();
                    string normPhone = SalesChannelManager.NormalizePhone(phone);
                    if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) continue;
                    if (remoteCustCodes.Contains(code) || (!string.IsNullOrEmpty(normPhone) && remoteCustPhones.Contains(normPhone))) continue;

                    string address = GetStr(c, "address").Trim();
                    string notes = GetStr(c, "notes").Trim();
                    var custReq = BuildHaravanCustomerPayload(code, name, normPhone, address, notes);
                    Dictionary<string, object> postRes;
                    string postErr;
                    if (ApiRequest("POST", "/com/customers.json", custReq, out postRes, out postErr))
                    {
                        summary.PushedCustomers++;
                        remoteCustCodes.Add(code);
                        if (!string.IsNullOrEmpty(normPhone)) remoteCustPhones.Add(normPhone);
                        CacheCreatedCustomerId(postRes, code);
                    }
                }

                if (pulledItemsPayload.Count > 0)
                {
                    ApiClient.Instance.SyncItemsBatchFromChannel(pulledItemsPayload);
                    summary.PulledItems = pulledItemsPayload.Count;
                }
                if (pulledCustPayload.Count > 0)
                {
                    ApiClient.Instance.SyncCustomersBatchFromChannel(pulledCustPayload);
                    summary.PulledCustomers = pulledCustPayload.Count;
                }
                summary.PulledSuppliers = 0;

                if (SalesChannelManager.Instance.AutoPullOrders)
                {
                    string orderErr;
                    if (!PullOpenOrders(summary, out orderErr))
                    {
                        error = orderErr;
                        return false;
                    }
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

                int syncedInvCount;
                string invErr;
                if (SyncInventoryLevelsToHaravan(localItems, pulledItemsPayload, out syncedInvCount, out invErr))
                {
                    summary.SyncedInventory = syncedInvCount;
                }
                else if (!string.IsNullOrEmpty(invErr))
                {
                    string invWarn = "Cập nhật tồn kho Haravan lỗi: " + invErr;
                    summary.SyncWarning = string.IsNullOrEmpty(summary.SyncWarning) ? invWarn : (summary.SyncWarning + " " + invWarn);
                    SalesChannelManager.Instance.RaiseSyncWarning(invWarn);
                }

                int pushedCoupons, pulledCoupons;
                string couponErr;
                if (SyncCouponsTwoWay(out pushedCoupons, out pulledCoupons, out couponErr))
                {
                    summary.PushedCoupons = pushedCoupons;
                    summary.PulledCoupons = pulledCoupons;
                }
                else if (!string.IsNullOrEmpty(couponErr))
                {
                    string cpWarn = "Đồng bộ mã khuyến mãi Haravan lỗi: " + couponErr;
                    summary.SyncWarning = string.IsNullOrEmpty(summary.SyncWarning) ? cpWarn : (summary.SyncWarning + " " + cpWarn);
                    SalesChannelManager.Instance.RaiseSyncWarning(cpWarn);
                }

                int failedPushOrders;
                string firstPushOrderErr;
                summary.PushedInvoices = PushLocalSalesOrdersToHaravan(out failedPushOrders, out firstPushOrderErr);
                if (failedPushOrders > 0)
                {
                    string ordWarn = "Không đẩy được " + failedPushOrders.ToString(CultureInfo.InvariantCulture) + " đơn hàng lên Haravan"
                        + (string.IsNullOrEmpty(firstPushOrderErr) ? "." : (": " + firstPushOrderErr));
                    summary.SyncWarning = string.IsNullOrEmpty(summary.SyncWarning) ? ordWarn : (summary.SyncWarning + " " + ordWarn);
                    SalesChannelManager.Instance.RaiseSyncWarning(ordWarn);
                }

                if (summary.PulledItems > 0 || summary.PulledCustomers > 0 || summary.PulledOrders > 0 || summary.PulledInvoices > 0 || summary.PulledReturns > 0 || summary.PulledStaff > 0 || summary.PulledCoupons > 0 || summary.RemovedCancelledOrders > 0)
                {
                    ApiClient.Instance.NotifySyncedDataChanged();
                }

                if (summary.SkippedEmptySkuOrders.Count > 0)
                {
                    SalesChannelManager.Instance.RaiseSyncWarning(
                        "Đã bỏ qua " + summary.SkippedEmptySkuOrders.Count.ToString(CultureInfo.InvariantCulture)
                        + " đơn Haravan thiếu mã SKU (" + string.Join(", ", summary.SkippedEmptySkuOrders.ToArray()) + ").");
                }
                if (summary.RemovedCancelledOrders > 0)
                {
                    SalesChannelManager.Instance.RaiseSyncWarning(
                        "Đã gỡ " + summary.RemovedCancelledOrders.ToString(CultureInfo.InvariantCulture)
                        + " phiếu chờ xuất Haravan do đơn đã hủy hoặc hoàn tất từ xa.");
                }

                return true;
            }
        }

        private bool PullOpenOrders(ChannelSyncSummary summary, out string error)
        {
            error = "";
            DateTime windowStartLocal = DateTime.Now.Date.AddDays(-14);
            var activeCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int page = 1; page <= 100; page++)
            {
                Dictionary<string, object> res;
                string url = "/com/orders.json?status=open&fulfillment_status=unfulfilled&limit=50&page="
                    + page.ToString(CultureInfo.InvariantCulture);
                if (!ApiRequest("GET", url, null, out res, out error))
                {
                    return false;
                }

                var orders = ExtractSubDictList(res, "orders");
                if (orders.Count == 0) break;

                for (int i = 0; i < orders.Count; i++)
                {
                    var o = orders[i];
                    if (!IsPullableHaravanOrder(o)) continue;

                    string rawOrderNum = GetStr(o, "order_number").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum)) rawOrderNum = GetStr(o, "name").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum))
                    {
                        long oid = GetLong(o, "id");
                        rawOrderNum = oid > 0 ? oid.ToString(CultureInfo.InvariantCulture) : "";
                    }
                    string hrvCode = SalesChannelManager.SanitizeExternalOrderCode("HRV", rawOrderNum);
                    if (string.IsNullOrEmpty(hrvCode)) continue;

                    var custObj = o.ContainsKey("customer") ? o["customer"] as Dictionary<string, object> : null;
                    string custName = BuildHaravanCustomerName(custObj);
                    if (string.IsNullOrEmpty(custName)) custName = "Khách Haravan";
                    string custCode = custObj != null ? ExtractWmsCodeFromNote(GetStr(custObj, "note")) : "";
                    if (string.IsNullOrEmpty(custCode) && custObj != null)
                    {
                        long cid = GetLong(custObj, "id");
                        if (cid > 0) custCode = "HRV-" + cid.ToString(CultureInfo.InvariantCulture);
                    }

                    var lineItems = new List<Dictionary<string, object>>();
                    var lines = ExtractSubDictList(o, "line_items");
                    for (int j = 0; j < lines.Count; j++)
                    {
                        var l = lines[j];
                        string pSku = GetStr(l, "sku").Trim();
                        string pName = GetStr(l, "title").Trim();
                        if (string.IsNullOrEmpty(pName)) pName = GetStr(l, "name").Trim();
                        int qty = GetInt(l, "quantity", 0);
                        double price = GetDouble(l, "price");
                        lineItems.Add(new Dictionary<string, object>
                        {
                            { "sku", pSku },
                            { "name", pName },
                            { "quantity", qty > 0 ? qty : 1 },
                            { "price", price }
                        });
                    }
                    if (lineItems.Count == 0) continue;

                    bool created;
                    bool skippedEmptySku;
                    ApiClient.Instance.SyncExternalPendingOrder(
                        hrvCode,
                        custCode,
                        custName,
                        "Đơn chờ xuất từ Haravan",
                        lineItems,
                        out created,
                        out skippedEmptySku);

                    if (skippedEmptySku)
                    {
                        summary.SkippedEmptySkuOrders.Add(hrvCode);
                        continue;
                    }

                    activeCodes.Add(hrvCode);
                    if (created) summary.PulledOrders++;
                }

                if (orders.Count < 50) break;
            }

            summary.RemovedCancelledOrders = ApiClient.Instance.CleanupCancelledExternalOrders("HRV-", activeCodes, windowStartLocal);
            return true;
        }

        public bool PullStaffAccounts(out int pulledCount, out string error)
        {
            pulledCount = 0;
            error = "";
            if (!IsConfigured) return false;

            Dictionary<string, object> res;
            if (!ApiRequest("GET", "/users.json", null, out res, out error))
            {
                return false;
            }

            var rows = ExtractSubDictList(res, "users");
            if (rows.Count == 0) return true;

            var list = new List<Dictionary<string, object>>();
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                long uId = GetLong(r, "id");
                string email = GetStr(r, "email").Trim();
                string fn = GetStr(r, "first_name").Trim();
                string ln = GetStr(r, "last_name").Trim();
                string fullName = (fn + " " + ln).Trim();
                if (string.IsNullOrEmpty(fullName)) fullName = email;
                string uName = email;
                int atIdx = uName.IndexOf('@');
                if (atIdx > 0) uName = uName.Substring(0, atIdx);
                if (string.IsNullOrEmpty(uName)) uName = "hrv_" + uId;
                list.Add(new Dictionary<string, object>
                {
                    { "username", uName },
                    { "full_name", fullName },
                    { "external_id", uId.ToString(CultureInfo.InvariantCulture) },
                    { "channel", "HARAVAN" },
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

            var invoicesPayload = new List<Dictionary<string, object>>();
            var returnsPayload = new List<Dictionary<string, object>>();

            for (int page = 1; page <= 20; page++)
            {
                Dictionary<string, object> res;
                string url = "/com/orders.json?status=any&limit=50&page=" + page.ToString(CultureInfo.InvariantCulture);
                if (!ApiRequest("GET", url, null, out res, out error))
                {
                    break;
                }
                var orders = ExtractSubDictList(res, "orders");
                if (orders.Count == 0) break;

                for (int i = 0; i < orders.Count; i++)
                {
                    var o = orders[i];
                    if (o == null) continue;
                    string cancelledAt = GetStr(o, "cancelled_at").Trim();
                    if (!string.IsNullOrEmpty(cancelledAt)) continue;
                    string finStatus = GetStr(o, "financial_status").Trim().ToLowerInvariant();
                    if (finStatus != "paid" && finStatus != "partially_paid" && finStatus != "partially_refunded" && finStatus != "refunded")
                    {
                        continue;
                    }
                    string srcName = GetStr(o, "source_name").Trim();
                    string note = GetStr(o, "note").Trim();
                    if (string.Equals(srcName, "pos_wms", StringComparison.OrdinalIgnoreCase) || note.StartsWith("WMS POS:", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string rawOrderNum = GetStr(o, "order_number").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum)) rawOrderNum = GetStr(o, "name").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum))
                    {
                        long oid = GetLong(o, "id");
                        rawOrderNum = oid > 0 ? oid.ToString(CultureInfo.InvariantCulture) : "";
                    }
                    string extCode = SalesChannelManager.SanitizeExternalOrderCode("HRV-HD", rawOrderNum);
                    if (string.IsNullOrEmpty(extCode)) continue;

                    var custObj = o.ContainsKey("customer") ? o["customer"] as Dictionary<string, object> : null;
                    string custName = BuildHaravanCustomerName(custObj);
                    if (string.IsNullOrEmpty(custName)) custName = "Khách lẻ";

                    double totalAmt = GetDouble(o, "total_price");
                    double discountAmt = GetDouble(o, "total_discounts");
                    string gateway = GetStr(o, "gateway").Trim().ToLowerInvariant();
                    string payMethod = (gateway.Contains("cod") || gateway.Contains("cash") || gateway.Contains("tiền mặt") || gateway.Contains("tien mat")) ? "CASH" : "TRANSFER";
                    string createdStr = GetStr(o, "created_at").Trim();
                    DateTime oDt;
                    string normCreatedAt = DateTime.TryParse(createdStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out oDt)
                        ? oDt.ToString("s")
                        : DateTime.Now.ToString("s");

                    var lines = new List<Dictionary<string, object>>();
                    int totalQty = 0;
                    var lineRows = ExtractSubDictList(o, "line_items");
                    for (int j = 0; j < lineRows.Count; j++)
                    {
                        var l = lineRows[j];
                        string pSku = GetStr(l, "sku").Trim();
                        string pName = GetStr(l, "title").Trim();
                        if (string.IsNullOrEmpty(pName)) pName = GetStr(l, "name").Trim();
                        if (string.IsNullOrEmpty(pSku)) pSku = !string.IsNullOrEmpty(pName) ? pName : "SP";
                        if (string.IsNullOrEmpty(pName)) pName = pSku;
                        int q = GetInt(l, "quantity", 1);
                        if (q <= 0) q = 1;
                        double price = GetDouble(l, "price");
                        totalQty += q;
                        lines.Add(new Dictionary<string, object>
                        {
                            { "sku", pSku },
                            { "name", pName },
                            { "quantity", q },
                            { "price", price }
                        });
                    }

                    invoicesPayload.Add(new Dictionary<string, object>
                    {
                        { "code", extCode },
                        { "customer_name", custName },
                        { "salesperson_name", "Haravan" },
                        { "discount_amount", discountAmt },
                        { "subtotal_amount", totalAmt + discountAmt },
                        { "total_amount", totalAmt },
                        { "total_items", totalQty > 0 ? totalQty : 1 },
                        { "payment_method", payMethod },
                        { "created_at", normCreatedAt },
                        { "items", lines }
                    });

                    var refunds = ExtractSubDictList(o, "refunds");
                    if (refunds.Count > 0)
                    {
                        for (int r = 0; r < refunds.Count; r++)
                        {
                            var rf = refunds[r];
                            long rfId = GetLong(rf, "id");
                            string retCode = SalesChannelManager.SanitizeExternalOrderCode("HRV-TH", rfId > 0 ? rfId.ToString(CultureInfo.InvariantCulture) : (rawOrderNum + "_" + (r + 1).ToString(CultureInfo.InvariantCulture)));
                            if (string.IsNullOrEmpty(retCode)) continue;

                            string rfCreated = GetStr(rf, "created_at").Trim();
                            DateTime rfDt;
                            string normRfAt = DateTime.TryParse(rfCreated, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out rfDt)
                                ? rfDt.ToString("s")
                                : normCreatedAt;

                            double rfTotal = 0;
                            var rfTxns = ExtractSubDictList(rf, "transactions");
                            for (int t = 0; t < rfTxns.Count; t++)
                            {
                                rfTotal += Math.Abs(GetDouble(rfTxns[t], "amount"));
                            }

                            var rfLines = new List<Dictionary<string, object>>();
                            int rfQty = 0;
                            var rfLineItems = ExtractSubDictList(rf, "refund_line_items");
                            for (int rl = 0; rl < rfLineItems.Count; rl++)
                            {
                                var rli = rfLineItems[rl];
                                var li = rli.ContainsKey("line_item") ? rli["line_item"] as Dictionary<string, object> : null;
                                string rSku = li != null ? GetStr(li, "sku").Trim() : "";
                                string rName = li != null ? GetStr(li, "title").Trim() : "";
                                if (string.IsNullOrEmpty(rSku)) rSku = !string.IsNullOrEmpty(rName) ? rName : "SP";
                                if (string.IsNullOrEmpty(rName)) rName = rSku;
                                int rq = GetInt(rli, "quantity", 1);
                                if (rq <= 0) rq = 1;
                                double rPrice = li != null ? GetDouble(li, "price") : 0;
                                rfQty += rq;
                                rfLines.Add(new Dictionary<string, object>
                                {
                                    { "sku", rSku },
                                    { "name", rName },
                                    { "quantity", rq },
                                    { "price", rPrice }
                                });
                            }
                            if (rfTotal <= 0 && rfLines.Count > 0)
                            {
                                for (int rl = 0; rl < rfLines.Count; rl++)
                                {
                                    rfTotal += GetDouble(rfLines[rl], "price") * GetInt(rfLines[rl], "quantity", 1);
                                }
                            }
                            if (rfTotal <= 0) rfTotal = totalAmt;

                            string rfNote = GetStr(rf, "note").Trim();
                            returnsPayload.Add(new Dictionary<string, object>
                            {
                                { "code", retCode },
                                { "salesperson_name", "Haravan" },
                                { "reason", string.IsNullOrEmpty(rfNote) ? ("Hoàn trả Haravan " + rawOrderNum) : rfNote },
                                { "total_amount", rfTotal },
                                { "total_items", rfQty > 0 ? rfQty : 1 },
                                { "created_at", normRfAt },
                                { "items", rfLines.Count > 0 ? rfLines : lines }
                            });
                        }
                    }
                    else if (finStatus == "refunded")
                    {
                        string retCode = SalesChannelManager.SanitizeExternalOrderCode("HRV-TH", rawOrderNum);
                        if (!string.IsNullOrEmpty(retCode))
                        {
                            returnsPayload.Add(new Dictionary<string, object>
                            {
                                { "code", retCode },
                                { "salesperson_name", "Haravan" },
                                { "reason", "Hoàn trả Haravan " + rawOrderNum },
                                { "total_amount", totalAmt },
                                { "total_items", totalQty > 0 ? totalQty : 1 },
                                { "created_at", normCreatedAt },
                                { "items", lines }
                            });
                        }
                    }
                }

                if (orders.Count < 50) break;
            }

            if (invoicesPayload.Count > 0)
            {
                pulledInvoices = ApiClient.Instance.SyncSalesOrdersBatchFromChannel(invoicesPayload);
            }
            if (returnsPayload.Count > 0)
            {
                pulledReturns = ApiClient.Instance.SyncSalesReturnsBatchFromChannel(returnsPayload);
            }
            return true;
        }

        public void PushProductInBackground(string sku, string barcode, string name, double retailPrice, double costPrice, string unit, string imageUrl)
        {
            string cleanSku = (sku ?? "").Trim();
            string cleanName = (name ?? "").Trim();
            if (!IsConfigured || string.IsNullOrEmpty(cleanSku) || string.IsNullOrEmpty(cleanName)) return;

            ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    lock (_syncLock)
                    {
                        bool needLoad;
                        lock (_stateLock)
                        {
                            needLoad = !_variantsLoadedOnce;
                        }
                        if (needLoad)
                        {
                            string mapErr;
                            RefreshProductMap(null, null, out mapErr);
                        }

                        HaravanVariantRef existingRef = null;
                        lock (_stateLock)
                        {
                            _skuVariantMap.TryGetValue(cleanSku, out existingRef);
                        }

                        long roundedPrice = (long)Math.Round(Math.Max(0, retailPrice));
                        if (existingRef != null && existingRef.VariantId > 0)
                        {
                            var varBody = new Dictionary<string, object>
                            {
                                { "id", existingRef.VariantId },
                                { "sku", cleanSku },
                                { "price", roundedPrice }
                            };
                            if (!string.IsNullOrEmpty((barcode ?? "").Trim())) varBody["barcode"] = barcode.Trim();
                            var req = new Dictionary<string, object> { { "variant", varBody } };
                            Dictionary<string, object> putRes;
                            string putErr;
                            ApiRequest(
                                "PUT",
                                "/com/variants/" + existingRef.VariantId.ToString(CultureInfo.InvariantCulture) + ".json",
                                req,
                                out putRes,
                                out putErr);
                            return;
                        }

                        var createReq = BuildHaravanProductPayload(cleanName, cleanSku, (barcode ?? "").Trim(), retailPrice, 0, "");
                        Dictionary<string, object> postRes;
                        string postErr;
                        if (ApiRequest("POST", "/com/products.json", createReq, out postRes, out postErr))
                        {
                            CacheCreatedProductVariant(postRes, cleanSku);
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
            string cleanCode = (code ?? "").Trim();
            string cleanName = (name ?? "").Trim();
            if (!IsConfigured || string.IsNullOrEmpty(cleanCode) || string.IsNullOrEmpty(cleanName)) return;

            ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    string normPhone = SalesChannelManager.NormalizePhone(phone);
                    long existingId = 0;
                    lock (_stateLock)
                    {
                        _custCodeToHaravanId.TryGetValue(cleanCode, out existingId);
                    }
                    var payload = BuildHaravanCustomerPayload(cleanCode, cleanName, normPhone, (address ?? "").Trim(), (notes ?? "").Trim());
                    Dictionary<string, object> res;
                    string err;
                    if (existingId > 0)
                    {
                        ApiRequest("PUT", "/com/customers/" + existingId.ToString(CultureInfo.InvariantCulture) + ".json", payload, out res, out err);
                    }
                    else
                    {
                        if (ApiRequest("POST", "/com/customers.json", payload, out res, out err))
                        {
                            CacheCreatedCustomerId(res, cleanCode);
                        }
                    }
                }
                catch
                {
                }
            });
        }

        public bool PushSalesInvoice(
            string orderCode,
            string customerCode,
            string customerName,
            string customerPhone,
            decimal discountAmount,
            decimal totalPaid,
            List<Dictionary<string, object>> items,
            out string externalCode,
            out string error,
            string salespersonName = "")
        {
            return PushSalesInvoiceInternal(
                orderCode,
                customerCode,
                customerName,
                customerPhone,
                discountAmount,
                totalPaid,
                items,
                false,
                "",
                out externalCode,
                out error,
                salespersonName);
        }

        private bool PushSalesInvoiceInternal(
            string orderCode,
            string customerCode,
            string customerName,
            string customerPhone,
            decimal discountAmount,
            decimal totalPaid,
            List<Dictionary<string, object>> items,
            bool bypassInventory,
            string createdAtIso,
            out string externalCode,
            out string error,
            string salespersonName)
        {
            externalCode = "";
            error = "";
            if (!IsConfigured)
            {
                error = "Chưa bật cấu hình Haravan.";
                return false;
            }
            if (items == null || items.Count == 0)
            {
                error = "Đơn hàng không có sản phẩm.";
                return false;
            }

            var lineItems = new List<Dictionary<string, object>>();
            for (int i = 0; i < items.Count; i++)
            {
                var line = items[i];
                string sku = GetStr(line, "sku").Trim();
                string title = GetStr(line, "name").Trim();
                if (string.IsNullOrEmpty(title)) title = string.IsNullOrEmpty(sku) ? "Sản phẩm" : sku;
                int qty = GetInt(line, "quantity", 0);
                if (qty <= 0) qty = GetInt(line, "qty", 1);
                double unitPrice = GetDouble(line, "unit_price");
                if (unitPrice <= 0) unitPrice = GetDouble(line, "price");

                HaravanVariantRef vref = null;
                if (!string.IsNullOrEmpty(sku))
                {
                    lock (_stateLock)
                    {
                        _skuVariantMap.TryGetValue(sku, out vref);
                    }
                }

                var obj = new Dictionary<string, object>
                {
                    { "sku", sku },
                    { "title", title },
                    { "quantity", qty },
                    { "price", (long)Math.Round(Math.Max(0, unitPrice)) }
                };
                if (vref != null && vref.VariantId > 0)
                {
                    obj["variant_id"] = vref.VariantId;
                    if (vref.ProductId > 0) obj["product_id"] = vref.ProductId;
                }
                lineItems.Add(obj);
            }

            long discVal = (long)Math.Round(Math.Max(0m, discountAmount));
            string noteText = "WMS POS: " + (orderCode ?? "") + (string.IsNullOrEmpty((salespersonName ?? "").Trim()) ? "" : (" | NV: " + salespersonName.Trim()));
            string cleanCustPhone = SalesChannelManager.NormalizePhone(customerPhone);
            string cleanCustName = (customerName ?? "").Trim();
            if (string.IsNullOrEmpty(cleanCustName)) cleanCustName = "Khách lẻ";

            long matchedCustId = 0;
            lock (_stateLock)
            {
                if (!string.IsNullOrEmpty((customerCode ?? "").Trim()))
                {
                    _custCodeToHaravanId.TryGetValue(customerCode.Trim(), out matchedCustId);
                }
                if (matchedCustId <= 0 && !string.IsNullOrEmpty(cleanCustName))
                {
                    _custNameToHaravanId.TryGetValue(cleanCustName, out matchedCustId);
                }
            }

            var billingAddr = new Dictionary<string, object>
            {
                { "first_name", cleanCustName },
                { "name", cleanCustName },
                { "country_code", "VN" }
            };
            if (!string.IsNullOrEmpty(cleanCustPhone)) billingAddr["phone"] = cleanCustPhone;

            var orderObj = new Dictionary<string, object>
            {
                { "financial_status", "paid" },
                { "fulfillment_status", "fulfilled" },
                { "gateway", "Tiền mặt" },
                { "source_name", "pos_wms" },
                { "tags", "WMS_POS" },
                { "note", noteText },
                { "billing_address", billingAddr },
                { "line_items", lineItems.ToArray() }
            };
            if (discVal > 0)
            {
                orderObj["total_discounts"] = discVal;
            }
            if (!string.IsNullOrEmpty((createdAtIso ?? "").Trim()))
            {
                DateTime parsedDt;
                if (DateTime.TryParse(createdAtIso.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out parsedDt))
                {
                    string formattedIso = parsedDt.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
                    orderObj["created_at"] = formattedIso;
                    orderObj["processed_at"] = formattedIso;
                }
            }
            if (LocationId > 0)
            {
                orderObj["location_id"] = LocationId;
            }
            if (matchedCustId > 0)
            {
                orderObj["customer"] = new Dictionary<string, object> { { "id", matchedCustId } };
            }

            var req = new Dictionary<string, object> { { "order", orderObj } };
            Dictionary<string, object> res;
            if (!ApiRequest("POST", "/com/orders.json", req, out res, out error))
            {
                var fallbackOrder = new Dictionary<string, object>
                {
                    { "financial_status", "paid" },
                    { "fulfillment_status", "fulfilled" },
                    { "gateway", "Tiền mặt" },
                    { "source_name", "pos_wms" },
                    { "tags", "WMS_POS" },
                    { "note", noteText },
                    { "billing_address", billingAddr },
                    { "line_items", lineItems.ToArray() }
                };
                if (discVal > 0) fallbackOrder["total_discounts"] = discVal;
                if (orderObj.ContainsKey("created_at")) fallbackOrder["created_at"] = orderObj["created_at"];
                if (orderObj.ContainsKey("processed_at")) fallbackOrder["processed_at"] = orderObj["processed_at"];
                if (matchedCustId > 0) fallbackOrder["customer"] = new Dictionary<string, object> { { "id", matchedCustId } };

                string retryErr;
                if (!ApiRequest("POST", "/com/orders.json", new Dictionary<string, object> { { "order", fallbackOrder } }, out res, out retryErr))
                {
                    fallbackOrder.Remove("fulfillment_status");
                    fallbackOrder.Remove("created_at");
                    fallbackOrder.Remove("processed_at");
                    string retryErr2;
                    if (!ApiRequest("POST", "/com/orders.json", new Dictionary<string, object> { { "order", fallbackOrder } }, out res, out retryErr2))
                    {
                        error = !string.IsNullOrEmpty(retryErr2) ? retryErr2 : (!string.IsNullOrEmpty(retryErr) ? retryErr : error);
                        return false;
                    }
                }
            }

            if (res.ContainsKey("order") && res["order"] is Dictionary<string, object>)
            {
                var ordRes = (Dictionary<string, object>)res["order"];
                externalCode = GetStr(ordRes, "order_number").Trim();
                if (string.IsNullOrEmpty(externalCode)) externalCode = GetStr(ordRes, "name").Trim();
                if (string.IsNullOrEmpty(externalCode))
                {
                    long oid = GetLong(ordRes, "id");
                    if (oid > 0) externalCode = "HRV-" + oid.ToString(CultureInfo.InvariantCulture);
                }
            }
            if (string.IsNullOrEmpty(externalCode)) externalCode = orderCode ?? "";
            return true;
        }

        private void CacheCreatedProductVariant(Dictionary<string, object> postRes, string fallbackSku)
        {
            if (postRes == null || !postRes.ContainsKey("product") || !(postRes["product"] is Dictionary<string, object>))
            {
                return;
            }
            var prod = (Dictionary<string, object>)postRes["product"];
            long prodId = GetLong(prod, "id");
            var variants = ExtractSubDictList(prod, "variants");
            for (int i = 0; i < variants.Count; i++)
            {
                long varId = GetLong(variants[i], "id");
                string vSku = GetStr(variants[i], "sku").Trim();
                if (string.IsNullOrEmpty(vSku)) vSku = fallbackSku;
                if (prodId > 0 && varId > 0 && !string.IsNullOrEmpty(vSku))
                {
                    lock (_stateLock)
                    {
                        _skuVariantMap[vSku] = new HaravanVariantRef { ProductId = prodId, VariantId = varId };
                    }
                }
            }
        }

        private void CacheCreatedCustomerId(Dictionary<string, object> postRes, string code)
        {
            if (postRes == null || string.IsNullOrEmpty(code)) return;
            if (postRes.ContainsKey("customer") && postRes["customer"] is Dictionary<string, object>)
            {
                long cid = GetLong((Dictionary<string, object>)postRes["customer"], "id");
                if (cid > 0)
                {
                    lock (_stateLock)
                    {
                        _custCodeToHaravanId[code] = cid;
                    }
                }
            }
        }

        private long ResolveTargetLocationId()
        {
            if (LocationId > 0) return LocationId;
            List<ChannelBranchOption> branches;
            string err;
            if (TestConnection(out branches, out err) && branches != null && branches.Count > 0)
            {
                LocationId = branches[0].Id;
                LocationName = branches[0].Name;
                return LocationId;
            }
            return 0;
        }

        private bool SyncInventoryLevelsToHaravan(
            List<Dictionary<string, object>> localItems,
            List<Dictionary<string, object>> pulledItemsPayload,
            out int syncedCount,
            out string error)
        {
            syncedCount = 0;
            error = "";
            if (!IsConfigured || localItems == null || localItems.Count == 0) return true;

            long locId = ResolveTargetLocationId();
            if (locId <= 0) return true;

            var remoteStock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (pulledItemsPayload != null)
            {
                for (int i = 0; i < pulledItemsPayload.Count; i++)
                {
                    string rSku = GetStr(pulledItemsPayload[i], "sku").Trim();
                    if (!string.IsNullOrEmpty(rSku))
                    {
                        remoteStock[rSku] = Math.Max(0, GetInt(pulledItemsPayload[i], "channel_stock", 0));
                    }
                }
            }

            var adjustLines = new List<Dictionary<string, object>>();
            for (int i = 0; i < localItems.Count; i++)
            {
                var item = localItems[i];
                string sku = GetStr(item, "sku").Trim();
                if (string.IsNullOrEmpty(sku)) continue;
                int localQty = Math.Max(0, GetInt(item, "total_stock", 0));
                double costPrice = Math.Max(0, GetDouble(item, "cost_price"));

                HaravanVariantRef vref = null;
                lock (_stateLock)
                {
                    _skuVariantMap.TryGetValue(sku, out vref);
                }
                if (vref == null || vref.ProductId <= 0 || vref.VariantId <= 0) continue;

                int currRemote;
                if (remoteStock.TryGetValue(sku, out currRemote) && currRemote == localQty)
                {
                    continue;
                }

                adjustLines.Add(new Dictionary<string, object>
                {
                    { "product_id", vref.ProductId },
                    { "product_variant_id", vref.VariantId },
                    { "quantity", localQty },
                    { "cost_amount", (long)Math.Round(costPrice) }
                });
            }

            if (adjustLines.Count == 0) return true;

            long fallbackLocId = 0;
            List<ChannelBranchOption> allBranches;
            string brErr;
            if (TestConnection(out allBranches, out brErr) && allBranches != null)
            {
                for (int b = 0; b < allBranches.Count; b++)
                {
                    if (allBranches[b].Id != locId && allBranches[b].Id > 0)
                    {
                        fallbackLocId = allBranches[b].Id;
                        break;
                    }
                }
            }

            const int batchSize = 50;
            for (int offset = 0; offset < adjustLines.Count; offset += batchSize)
            {
                int take = Math.Min(batchSize, adjustLines.Count - offset);
                var chunk = adjustLines.GetRange(offset, take);
                var payload = new Dictionary<string, object>
                {
                    {
                        "inventory", new Dictionary<string, object>
                        {
                            { "location_id", locId },
                            { "type", "set" },
                            { "reason", "newproduct" },
                            { "note", "Đồng bộ tồn kho từ WMS" },
                            { "line_items", chunk.ToArray() }
                        }
                    }
                };
                Dictionary<string, object> res;
                string batchErr;
                if (ApiRequest("POST", "/com/inventories/adjustorset.json", payload, out res, out batchErr))
                {
                    syncedCount += chunk.Count;
                }
                else if (fallbackLocId > 0)
                {
                    var fallbackPayload = new Dictionary<string, object>
                    {
                        {
                            "inventory", new Dictionary<string, object>
                            {
                                { "location_id", fallbackLocId },
                                { "type", "set" },
                                { "reason", "newproduct" },
                                { "note", "Đồng bộ tồn kho từ WMS" },
                                { "line_items", chunk.ToArray() }
                            }
                        }
                    };
                    string fbErr;
                    if (ApiRequest("POST", "/com/inventories/adjustorset.json", fallbackPayload, out res, out fbErr))
                    {
                        locId = fallbackLocId;
                        syncedCount += chunk.Count;
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(error)) error = string.IsNullOrEmpty(fbErr) ? batchErr : fbErr;
                    }
                }
                else
                {
                    if (string.IsNullOrEmpty(error)) error = batchErr;
                }
            }

            return string.IsNullOrEmpty(error);
        }

        private bool SyncCouponsTwoWay(out int pushedCount, out int pulledCount, out string error)
        {
            pushedCount = 0;
            pulledCount = 0;
            error = "";
            if (!IsConfigured) return true;

            var remoteCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var localCoupons = ApiClient.Instance.GetCoupons() ?? new List<Dictionary<string, object>>();
            var localCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < localCoupons.Count; i++)
            {
                string lc = GetStr(localCoupons[i], "code").Trim();
                if (!string.IsNullOrEmpty(lc)) localCodes.Add(lc);
            }

            for (int page = 1; page <= 20; page++)
            {
                Dictionary<string, object> res;
                string listErr;
                if (!ApiRequest("GET", "/com/discounts.json?limit=50&page=" + page.ToString(CultureInfo.InvariantCulture), null, out res, out listErr))
                {
                    error = listErr;
                    return false;
                }
                var discounts = ExtractSubDictList(res, "discounts");
                if (discounts.Count == 0) break;

                for (int i = 0; i < discounts.Count; i++)
                {
                    var d = discounts[i];
                    string code = GetStr(d, "code").Trim().ToUpperInvariant();
                    if (string.IsNullOrEmpty(code)) continue;
                    remoteCodes.Add(code);
                    if (localCodes.Contains(code)) continue;

                    string hrvType = GetStr(d, "take_type").Trim().ToLowerInvariant();
                    if (string.IsNullOrEmpty(hrvType)) hrvType = GetStr(d, "discount_type").Trim().ToLowerInvariant();
                    if (hrvType != "percentage" && hrvType != "fixed_amount" && hrvType != "order_amount") continue;
                    double val = GetDouble(d, "value");
                    if (val <= 0) continue;

                    double minOrder = Math.Max(0, GetDouble(d, "minimum_order_amount"));
                    int usageLimit = Math.Max(0, GetInt(d, "usage_limit", 0));
                    string endsAt = GetStr(d, "ends_at").Trim();
                    string normEnds = "";
                    DateTime endDt;
                    if (!string.IsNullOrEmpty(endsAt) && DateTime.TryParse(endsAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out endDt))
                    {
                        normEnds = endDt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    }

                    var createPayload = new Dictionary<string, object>
                    {
                        { "code", code },
                        { "discount_type", hrvType == "percentage" ? "PERCENT" : "FIXED" },
                        { "discount_value", val },
                        { "min_order_amount", minOrder },
                        { "max_discount_amount", 0 },
                        { "expires_at", normEnds },
                        { "usage_limit", usageLimit },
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

                if (discounts.Count < 50) break;
            }

            for (int i = 0; i < localCoupons.Count; i++)
            {
                var c = localCoupons[i];
                string code = GetStr(c, "code").Trim().ToUpperInvariant();
                if (string.IsNullOrEmpty(code) || remoteCodes.Contains(code)) continue;
                int isActive = GetInt(c, "is_active", 1);
                if (isActive == 0) continue;

                string dType = GetStr(c, "discount_type").Trim().ToUpperInvariant();
                double dVal = GetDouble(c, "discount_value");
                if (dVal <= 0) continue;

                double minOrder = Math.Max(0, GetDouble(c, "min_order_amount"));
                int usageLimit = Math.Max(0, GetInt(c, "usage_limit", 0));
                string expStr = GetStr(c, "expires_at").Trim();

                var discountObj = new Dictionary<string, object>
                {
                    { "code", code },
                    { "discount_type", dType == "PERCENT" ? "percentage" : "fixed_amount" },
                    { "take_type", dType == "PERCENT" ? "percentage" : "fixed_amount" },
                    { "value", dVal },
                    { "minimum_order_amount", (long)Math.Round(minOrder) },
                    { "applies_once", false },
                    { "starts_at", DateTime.UtcNow.AddMinutes(-5).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) }
                };
                if (usageLimit > 0) discountObj["usage_limit"] = usageLimit;
                DateTime expDt;
                if (!string.IsNullOrEmpty(expStr) && DateTime.TryParse(expStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out expDt))
                {
                    discountObj["ends_at"] = expDt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                }

                var req = new Dictionary<string, object> { { "discount", discountObj } };
                Dictionary<string, object> postRes;
                string postErr;
                if (ApiRequest("POST", "/com/discounts.json", req, out postRes, out postErr))
                {
                    remoteCodes.Add(code);
                    pushedCount++;
                }
                else
                {
                    if (string.IsNullOrEmpty(error)) error = postErr;
                }
            }

            return string.IsNullOrEmpty(error);
        }

        private int PushLocalSalesOrdersToHaravan(out int failedCount, out string firstError)
        {
            failedCount = 0;
            firstError = "";
            int pushed = 0;
            if (!IsConfigured) return 0;

            try
            {
                var existingWmsCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int page = 1; page <= 20; page++)
                {
                    Dictionary<string, object> res;
                    string listErr;
                    if (!ApiRequest("GET", "/com/orders.json?status=any&limit=50&page=" + page.ToString(CultureInfo.InvariantCulture), null, out res, out listErr))
                    {
                        break;
                    }
                    var orders = ExtractSubDictList(res, "orders");
                    if (orders.Count == 0) break;
                    for (int i = 0; i < orders.Count; i++)
                    {
                        string note = GetStr(orders[i], "note").Trim();
                        int idx = note.IndexOf("WMS POS:", StringComparison.OrdinalIgnoreCase);
                        if (idx >= 0)
                        {
                            string rest = note.Substring(idx + 8).Trim();
                            int sep = rest.IndexOf('|');
                            string codePart = (sep >= 0 ? rest.Substring(0, sep) : rest).Trim();
                            if (!string.IsNullOrEmpty(codePart)) existingWmsCodes.Add(codePart);
                        }
                    }
                    if (orders.Count < 50) break;
                }

                var localOrders = ApiClient.Instance.GetSalesOrders(null, null);
                if (localOrders == null || localOrders.Count == 0) return 0;

                for (int i = localOrders.Count - 1; i >= 0; i--)
                {
                    var ord = localOrders[i];
                    string code = GetStr(ord, "code").Trim();
                    if (string.IsNullOrEmpty(code)) continue;
                    if (code.StartsWith("HRV-", StringComparison.OrdinalIgnoreCase)) continue;
                    if (existingWmsCodes.Contains(code)) continue;

                    decimal totalAmt = Convert.ToDecimal(GetDouble(ord, "total_amount"));
                    decimal discAmt = Convert.ToDecimal(GetDouble(ord, "discount_amount"));
                    if (totalAmt <= 0m) continue;

                    string itemsJson = GetStr(ord, "items_json").Trim();
                    var lineItems = new List<Dictionary<string, object>>();
                    if (!string.IsNullOrEmpty(itemsJson))
                    {
                        try
                        {
                            object parsed = _serializer.DeserializeObject(itemsJson);
                            if (parsed is object[])
                            {
                                var arr = (object[])parsed;
                                for (int j = 0; j < arr.Length; j++)
                                {
                                    var d = arr[j] as Dictionary<string, object>;
                                    if (d != null) lineItems.Add(d);
                                }
                            }
                            else if (parsed is ArrayList)
                            {
                                var arr = (ArrayList)parsed;
                                for (int j = 0; j < arr.Count; j++)
                                {
                                    var d = arr[j] as Dictionary<string, object>;
                                    if (d != null) lineItems.Add(d);
                                }
                            }
                        }
                        catch
                        {
                        }
                    }
                    if (lineItems.Count == 0) continue;

                    string custName = GetStr(ord, "customer_name").Trim();
                    string sellerName = GetStr(ord, "salesperson_name").Trim();
                    string createdAt = GetStr(ord, "created_at").Trim();
                    string extCode;
                    string pushErr;
                    if (PushSalesInvoiceInternal(code, "", custName, "", discAmt, totalAmt, lineItems, true, createdAt, out extCode, out pushErr, sellerName))
                    {
                        existingWmsCodes.Add(code);
                        pushed++;
                    }
                    else
                    {
                        failedCount++;
                        if (string.IsNullOrEmpty(firstError) && !string.IsNullOrEmpty(pushErr))
                        {
                            firstError = pushErr;
                        }
                    }
                }
            }
            catch
            {
            }
            return pushed;
        }

        private static Dictionary<string, object> BuildHaravanProductPayload(string name, string sku, string barcode, double retailPrice, int stockQty, string productType)
        {
            string finalType = string.IsNullOrEmpty((productType ?? "").Trim()) ? "Khác" : productType.Trim();
            var variantObj = new Dictionary<string, object>
            {
                { "option1", "Default Title" },
                { "sku", sku },
                { "price", (long)Math.Round(Math.Max(0, retailPrice)) },
                { "inventory_management", "haravan" },
                { "inventory_quantity", Math.Max(0, stockQty) },
                { "inventory_policy", "continue" }
            };
            if (!string.IsNullOrEmpty(barcode)) variantObj["barcode"] = barcode;
            return new Dictionary<string, object>
            {
                {
                    "product", new Dictionary<string, object>
                    {
                        { "title", name },
                        { "product_type", finalType },
                        { "vendor", "Khác" },
                        { "variants", new object[] { variantObj } }
                    }
                }
            };
        }

        private static Dictionary<string, object> BuildHaravanCustomerPayload(string code, string name, string phone, string address, string notes)
        {
            string tag = "WMS:" + code;
            string combinedNote = string.IsNullOrEmpty(notes) ? tag : (tag + " | " + notes);
            var cust = new Dictionary<string, object>
            {
                { "first_name", name },
                { "note", combinedNote }
            };
            if (!string.IsNullOrEmpty(phone)) cust["phone"] = phone;
            if (!string.IsNullOrEmpty(address))
            {
                cust["addresses"] = new object[]
                {
                    new Dictionary<string, object> { { "address1", address } }
                };
            }
            return new Dictionary<string, object> { { "customer", cust } };
        }

        private static bool IsPullableHaravanOrder(Dictionary<string, object> o)
        {
            if (o == null) return false;
            if (!string.IsNullOrEmpty(GetStr(o, "cancelled_at").Trim())) return false;
            if (!string.IsNullOrEmpty(GetStr(o, "closed_at").Trim())) return false;
            string fulfill = GetStr(o, "fulfillment_status").Trim();
            if (string.Equals(fulfill, "fulfilled", StringComparison.OrdinalIgnoreCase)) return false;
            string source = GetStr(o, "source_name").Trim();
            if (string.Equals(source, "pos_wms", StringComparison.OrdinalIgnoreCase)) return false;
            if (HasTag(GetStr(o, "tags"), "WMS_POS")) return false;
            return true;
        }

        private static bool HasTag(string tagsCsv, string targetTag)
        {
            if (string.IsNullOrEmpty(tagsCsv) || string.IsNullOrEmpty(targetTag)) return false;
            string[] parts = tagsCsv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(parts[i].Trim(), targetTag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string ExtractWmsCodeFromNote(string note)
        {
            if (string.IsNullOrEmpty(note)) return "";
            int idx = note.IndexOf("WMS:", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            int start = idx + 4;
            int end = start;
            while (end < note.Length)
            {
                char ch = note[end];
                if (char.IsWhiteSpace(ch) || ch == '|' || ch == ',' || ch == ';') break;
                end++;
            }
            return end > start ? note.Substring(start, end - start).Trim() : "";
        }

        private static string StripWmsTagFromNote(string note)
        {
            if (string.IsNullOrEmpty(note)) return "";
            string code = ExtractWmsCodeFromNote(note);
            if (string.IsNullOrEmpty(code)) return note.Trim();
            string cleaned = note.Replace("WMS:" + code, "").Trim();
            if (cleaned.StartsWith("|", StringComparison.Ordinal)) cleaned = cleaned.Substring(1).Trim();
            if (cleaned.EndsWith("|", StringComparison.Ordinal)) cleaned = cleaned.Substring(0, cleaned.Length - 1).Trim();
            return cleaned;
        }

        private static string BuildHaravanCustomerName(Dictionary<string, object> c)
        {
            if (c == null) return "";
            string first = GetStr(c, "first_name").Trim();
            string last = GetStr(c, "last_name").Trim();
            string combined = (first + " " + last).Trim();
            if (!string.IsNullOrEmpty(combined)) return combined;
            return GetStr(c, "full_name").Trim();
        }

        private static string ExtractHaravanAddress(Dictionary<string, object> c)
        {
            var addrs = ExtractSubDictList(c, "addresses");
            if (addrs.Count > 0)
            {
                string a1 = GetStr(addrs[0], "address1").Trim();
                if (!string.IsNullOrEmpty(a1)) return a1;
            }
            return GetStr(c, "address").Trim();
        }

        private static string ExtractHaravanProductImage(Dictionary<string, object> p)
        {
            if (p != null && p.ContainsKey("image") && p["image"] is Dictionary<string, object>)
            {
                string s = GetStr((Dictionary<string, object>)p["image"], "src").Trim();
                if (!string.IsNullOrEmpty(s)) return s;
            }
            var imgs = ExtractSubDictList(p, "images");
            if (imgs.Count > 0)
            {
                string s = GetStr(imgs[0], "src").Trim();
                if (!string.IsNullOrEmpty(s)) return s;
            }
            return "";
        }

        private static List<Dictionary<string, object>> ExtractSubDictList(Dictionary<string, object> root, string key)
        {
            var list = new List<Dictionary<string, object>>();
            if (root == null || !root.ContainsKey(key) || root[key] == null) return list;
            object raw = root[key];
            if (raw is object[])
            {
                var arr = (object[])raw;
                for (int i = 0; i < arr.Length; i++)
                {
                    if (arr[i] is Dictionary<string, object>) list.Add((Dictionary<string, object>)arr[i]);
                }
            }
            else if (raw is ArrayList)
            {
                var arr = (ArrayList)raw;
                for (int i = 0; i < arr.Count; i++)
                {
                    if (arr[i] is Dictionary<string, object>) list.Add((Dictionary<string, object>)arr[i]);
                }
            }
            return list;
        }

        private string ExtractWebError(WebException wex, string fallback)
        {
            try
            {
                if (wex.Response != null)
                {
                    using (var resp = wex.Response)
                    using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string raw = reader.ReadToEnd();
                        var parsed = _serializer.DeserializeObject(raw) as Dictionary<string, object>;
                        if (parsed != null && parsed.ContainsKey("errors") && parsed["errors"] != null)
                        {
                            if (parsed["errors"] is string)
                            {
                                string sErr = (string)parsed["errors"];
                                if (!string.Equals(sErr, "Unprocessable Entity", StringComparison.OrdinalIgnoreCase))
                                {
                                    return sErr;
                                }
                            }
                            else
                            {
                                return _serializer.Serialize(parsed["errors"]);
                            }
                        }
                        if (!string.IsNullOrEmpty(raw)) return raw;
                    }
                }
            }
            catch
            {
            }
            return string.IsNullOrEmpty(wex.Message) ? fallback : wex.Message;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return Convert.ToString(d[key], CultureInfo.InvariantCulture) ?? "";
        }

        private static int GetInt(Dictionary<string, object> d, string key, int defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            try
            {
                return Convert.ToInt32(d[key], CultureInfo.InvariantCulture);
            }
            catch
            {
                return defVal;
            }
        }

        private static long GetLong(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            try
            {
                return Convert.ToInt64(d[key], CultureInfo.InvariantCulture);
            }
            catch
            {
                return 0;
            }
        }

        private static double GetDouble(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            try
            {
                return Convert.ToDouble(d[key], CultureInfo.InvariantCulture);
            }
            catch
            {
                return 0;
            }
        }
    }
}


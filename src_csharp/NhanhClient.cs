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
    public class NhanhClient : ISalesChannelClient
    {
        private static NhanhClient _instance;
        private static readonly object _lock = new object();

        public static NhanhClient Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                        {
                            _instance = new NhanhClient(true);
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
        private readonly Dictionary<string, long> _skuToNhanhId = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _staffNameToNhanhUserId = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private bool _localEnabled;
        private string _apiBaseUrl = "https://pos.open.nhanh.vn";
        private volatile bool _backgroundSyncing = false;
        private DateTime _lastAutoSyncUtc = DateTime.MinValue;

        public NhanhClient() : this(false)
        {
        }

        private NhanhClient(bool isSingleton)
        {
            _isSingleton = isSingleton;
        }

        public SalesChannelKind Kind { get { return SalesChannelKind.NhanhVn; } }
        public string DisplayName { get { return "Nhanh.vn (API v3.0)"; } }
        public string SelectedBranchName { get { return DepotName ?? ""; } }

        public string ApiBaseUrl
        {
            get { return _apiBaseUrl; }
            set
            {
                string v = (value ?? "").Trim().TrimEnd('/');
                _apiBaseUrl = string.IsNullOrEmpty(v) ? "https://pos.open.nhanh.vn" : v;
            }
        }

        public bool Enabled
        {
            get
            {
                return _isSingleton
                    ? (SalesChannelManager.Instance.ActiveKind == SalesChannelKind.NhanhVn)
                    : _localEnabled;
            }
            set
            {
                if (_isSingleton)
                {
                    if (value)
                    {
                        SalesChannelManager.Instance.ActiveKind = SalesChannelKind.NhanhVn;
                    }
                    else if (SalesChannelManager.Instance.ActiveKind == SalesChannelKind.NhanhVn)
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

        public string AppId { get; set; }
        public string BusinessId { get; set; }
        public string AccessToken { get; set; }
        public long DepotId { get; set; }
        public string DepotName { get; set; }

        public bool IsConfigured
        {
            get
            {
                return Enabled
                    && !string.IsNullOrEmpty((AppId ?? "").Trim())
                    && !string.IsNullOrEmpty((BusinessId ?? "").Trim())
                    && !string.IsNullOrEmpty((AccessToken ?? "").Trim());
            }
        }

        public void ApplyConfig(string appId, string businessId, string accessToken, long depotId, string depotName)
        {
            ApplyConfig(Enabled, appId, businessId, accessToken, depotId, depotName);
        }

        public void ApplyConfig(bool enabled, string appId, string businessId, string accessToken, long depotId, string depotName)
        {
            Enabled = enabled;
            AppId = (appId ?? "").Trim();
            BusinessId = (businessId ?? "").Trim();
            AccessToken = (accessToken ?? "").Trim();
            DepotId = depotId;
            DepotName = (depotName ?? "").Trim();
        }

        public void ClearConfig()
        {
            lock (_stateLock)
            {
                _skuToNhanhId.Clear();
            }
            _lastAutoSyncUtc = DateTime.MinValue;
            Enabled = false;
            AppId = "";
            BusinessId = "";
            AccessToken = "";
            DepotId = 0;
            DepotName = "";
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

        private bool ApiPostRoute(string route, object bodyPayload, out Dictionary<string, object> result, out string error)
        {
            result = null;
            string appId = (AppId ?? "").Trim();
            string businessId = (BusinessId ?? "").Trim();
            string accessToken = (AccessToken ?? "").Trim();
            if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(businessId) || string.IsNullOrEmpty(accessToken))
            {
                error = "Vui lòng nhập đầy đủ AppId, BusinessId và AccessToken Nhanh.vn.";
                return false;
            }

            EnsureTls12();
            try
            {
                string url = _apiBaseUrl + "/v3.0/" + route.TrimStart('/')
                    + "?appId=" + Uri.EscapeDataString(appId)
                    + "&businessId=" + Uri.EscapeDataString(businessId);
                string json = _serializer.Serialize(bodyPayload);
                byte[] bytes = Encoding.UTF8.GetBytes(json);

                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Accept = "application/json";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 20000;
                req.Headers.Add("Authorization", accessToken);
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
                if (result == null)
                {
                    error = "Phản hồi JSON từ Nhanh.vn không hợp lệ.";
                    return false;
                }

                int code = GetInt(result, "code", -1);
                if (code != 1)
                {
                    string apiMsg = ExtractNhanhMessages(result);
                    string errCode = GetStr(result, "errorCode").Trim();
                    if (string.Equals(apiMsg, "No data", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(errCode, "ERR_NO_DATA", StringComparison.OrdinalIgnoreCase))
                    {
                        result["data"] = new object[0];
                        error = "";
                        return true;
                    }
                    error = string.IsNullOrEmpty(apiMsg)
                        ? ("Nhanh.vn trả về lỗi (" + route + ").")
                        : ("Lỗi Nhanh.vn: " + apiMsg);
                    return false;
                }
                error = "";
                return true;
            }
            catch (WebException wex)
            {
                error = ExtractWebError(wex, "Lỗi kết nối API Nhanh.vn.");
                return false;
            }
            catch (Exception ex)
            {
                error = "Lỗi kết nối Nhanh.vn: " + ex.Message;
                return false;
            }
        }

        public bool TestConnection(out List<ChannelBranchOption> branches, out string error)
        {
            branches = new List<ChannelBranchOption>();
            var payload = new Dictionary<string, object>
            {
                { "filters", new Dictionary<string, object>() }
            };
            Dictionary<string, object> res;
            if (!ApiPostRoute("business/depot", payload, out res, out error))
            {
                return false;
            }

            var rows = ExtractDataList(res);
            for (int i = 0; i < rows.Count; i++)
            {
                long id = GetLong(rows[i], "id");
                string name = GetStr(rows[i], "name").Trim();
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

        public bool SyncTwoWay(out ChannelSyncSummary summary, out string error)
        {
            summary = new ChannelSyncSummary();
            error = "";

            lock (_syncLock)
            {
                var remoteProducts = new List<Dictionary<string, object>>();
                var remoteSkuSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                object nextProdCursor = null;
                string lastProdCursorJson = "";

                for (int page = 0; page < 200; page++)
                {
                    var paginator = new Dictionary<string, object> { { "size", 100 } };
                    if (nextProdCursor != null) paginator["next"] = nextProdCursor;
                    var req = new Dictionary<string, object>
                    {
                        { "filters", new Dictionary<string, object>() },
                        { "paginator", paginator }
                    };
                    Dictionary<string, object> res;
                    if (!ApiPostRoute("product/list", req, out res, out error))
                    {
                        return false;
                    }
                    var rows = ExtractDataList(res);
                    if (rows.Count == 0) break;

                    for (int i = 0; i < rows.Count; i++)
                    {
                        var p = rows[i];
                        remoteProducts.Add(p);
                        long pid = GetLong(p, "id");
                        string code = GetStr(p, "code").Trim();
                        string barcode = GetStr(p, "barcode").Trim();
                        if (!string.IsNullOrEmpty(code)) remoteSkuSet.Add(code);
                        if (!string.IsNullOrEmpty(barcode)) remoteSkuSet.Add(barcode);
                        CacheProductId(code, barcode, pid);
                    }

                    nextProdCursor = ExtractPaginatorNext(res);
                    if (!HasNextCursor(nextProdCursor, ref lastProdCursorJson)) break;
                }

                var localItems = ApiClient.Instance.GetItemsForSync();
                var batchToPush = new List<Dictionary<string, object>>();
                for (int i = 0; i < localItems.Count; i++)
                {
                    var item = localItems[i];
                    string sku = GetStr(item, "sku").Trim();
                    string barcode = GetStr(item, "barcode").Trim();
                    string name = GetStr(item, "name").Trim();
                    if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name)) continue;
                    if (remoteSkuSet.Contains(sku) || (!string.IsNullOrEmpty(barcode) && remoteSkuSet.Contains(barcode))) continue;

                    double retailPrice = GetDouble(item, "retail_price");
                    double costPrice = GetDouble(item, "cost_price");
                    var entry = new Dictionary<string, object>
                    {
                        { "appProductId", sku },
                        { "code", sku },
                        { "name", name },
                        { "price", (long)Math.Round(Math.Max(0, retailPrice)) }
                    };
                    if (!string.IsNullOrEmpty(barcode)) entry["barcode"] = barcode;
                    if (costPrice > 0) entry["importPrice"] = (long)Math.Round(costPrice);
                    batchToPush.Add(entry);
                    remoteSkuSet.Add(sku);
                }

                for (int offset = 0; offset < batchToPush.Count; offset += 50)
                {
                    int take = Math.Min(50, batchToPush.Count - offset);
                    var slice = batchToPush.GetRange(offset, take);
                    Dictionary<string, object> addRes;
                    string addErr;
                    if (ApiPostRoute("product/add", slice.ToArray(), out addRes, out addErr))
                    {
                        summary.PushedItems += slice.Count;
                        CacheProductIdsFromAddResponse(addRes);
                    }
                }

                var remoteCustomers = new List<Dictionary<string, object>>();
                var remoteCustCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var remoteCustPhones = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                object nextCustCursor = null;
                string lastCustCursorJson = "";

                for (int page = 0; page < 200; page++)
                {
                    var paginator = new Dictionary<string, object> { { "size", 100 } };
                    if (nextCustCursor != null) paginator["next"] = nextCustCursor;
                    var req = new Dictionary<string, object>
                    {
                        { "filters", new Dictionary<string, object>() },
                        { "paginator", paginator }
                    };
                    Dictionary<string, object> res;
                    if (!ApiPostRoute("customer/list", req, out res, out error))
                    {
                        return false;
                    }
                    var rows = ExtractDataList(res);
                    if (rows.Count == 0) break;

                    for (int i = 0; i < rows.Count; i++)
                    {
                        var c = rows[i];
                        remoteCustomers.Add(c);
                        string code = GetStr(c, "code").Trim();
                        string phone = SalesChannelManager.NormalizePhone(GetMobileOrPhone(c));
                        if (!string.IsNullOrEmpty(code)) remoteCustCodes.Add(code);
                        if (!string.IsNullOrEmpty(phone)) remoteCustPhones.Add(phone);
                    }

                    nextCustCursor = ExtractPaginatorNext(res);
                    if (!HasNextCursor(nextCustCursor, ref lastCustCursorJson)) break;
                }

                var localCustomers = ApiClient.Instance.GetCustomersForSync();
                for (int i = 0; i < localCustomers.Count; i++)
                {
                    var c = localCustomers[i];
                    string code = GetStr(c, "code").Trim();
                    string name = GetStr(c, "name").Trim();
                    string normPhone = SalesChannelManager.NormalizePhone(GetStr(c, "phone"));
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(normPhone)) continue;
                    if ((!string.IsNullOrEmpty(code) && remoteCustCodes.Contains(code)) || remoteCustPhones.Contains(normPhone)) continue;

                    var custPayload = new Dictionary<string, object>
                    {
                        { "name", name },
                        { "mobile", normPhone }
                    };
                    string address = GetStr(c, "address").Trim();
                    string notes = GetStr(c, "notes").Trim();
                    if (!string.IsNullOrEmpty(address)) custPayload["address"] = address;
                    if (!string.IsNullOrEmpty(notes)) custPayload["description"] = notes;

                    Dictionary<string, object> addRes;
                    string addErr;
                    if (ApiPostRoute("customer/add", new object[] { custPayload }, out addRes, out addErr))
                    {
                        summary.PushedCustomers++;
                        if (!string.IsNullOrEmpty(code)) remoteCustCodes.Add(code);
                        remoteCustPhones.Add(normPhone);
                    }
                }

                var pulledItemsPayload = new List<Dictionary<string, object>>();
                for (int i = 0; i < remoteProducts.Count; i++)
                {
                    var p = remoteProducts[i];
                    string sku = GetStr(p, "code").Trim();
                    string barcode = GetStr(p, "barcode").Trim();
                    if (string.IsNullOrEmpty(sku)) sku = barcode;
                    string name = GetStr(p, "name").Trim();
                    if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name)) continue;

                    string unit = GetStr(p, "unit").Trim();
                    if (string.IsNullOrEmpty(unit)) unit = "Cái";
                    double retailPrice = ExtractNhanhPrice(p, "retail", "price");
                    double costPrice = ExtractNhanhPrice(p, "import", "importPrice");
                    int onHand = ExtractNhanhStock(p);
                    string imageUrl = ExtractNhanhImage(p);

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
                    string name = GetStr(c, "name").Trim();
                    if (string.IsNullOrEmpty(name)) continue;
                    string code = GetStr(c, "code").Trim();
                    if (string.IsNullOrEmpty(code))
                    {
                        long cid = GetLong(c, "id");
                        code = cid > 0 ? ("NH-KH-" + cid.ToString(CultureInfo.InvariantCulture)) : "";
                    }
                    if (string.IsNullOrEmpty(code)) continue;

                    pulledCustPayload.Add(new Dictionary<string, object>
                    {
                        { "code", code },
                        { "name", name },
                        { "phone", GetMobileOrPhone(c) },
                        { "address", GetStr(c, "address").Trim() },
                        { "notes", GetStr(c, "description").Trim() }
                    });
                }
                if (pulledCustPayload.Count > 0)
                {
                    ApiClient.Instance.SyncCustomersBatchFromChannel(pulledCustPayload);
                    summary.PulledCustomers = pulledCustPayload.Count;
                }

                var pulledSupPayload = new List<Dictionary<string, object>>();
                object nextSupCursor = null;
                string lastSupCursorJson = "";
                for (int page = 0; page < 100; page++)
                {
                    var paginator = new Dictionary<string, object> { { "size", 100 } };
                    if (nextSupCursor != null) paginator["next"] = nextSupCursor;
                    var req = new Dictionary<string, object>
                    {
                        { "filters", new Dictionary<string, object>() },
                        { "paginator", paginator }
                    };
                    Dictionary<string, object> res;
                    if (!ApiPostRoute("business/supplier", req, out res, out error))
                    {
                        return false;
                    }
                    var rows = ExtractDataList(res);
                    if (rows.Count == 0) break;

                    for (int i = 0; i < rows.Count; i++)
                    {
                        var s = rows[i];
                        string name = GetStr(s, "name").Trim();
                        if (string.IsNullOrEmpty(name)) continue;
                        string code = GetStr(s, "code").Trim();
                        if (string.IsNullOrEmpty(code))
                        {
                            long sid = GetLong(s, "id");
                            code = sid > 0 ? ("NH-NCC-" + sid.ToString(CultureInfo.InvariantCulture)) : "";
                        }
                        if (string.IsNullOrEmpty(code)) continue;

                        pulledSupPayload.Add(new Dictionary<string, object>
                        {
                            { "code", code },
                            { "name", name },
                            { "phone", GetMobileOrPhone(s) },
                            { "address", GetStr(s, "address").Trim() }
                        });
                    }

                    nextSupCursor = ExtractPaginatorNext(res);
                    if (!HasNextCursor(nextSupCursor, ref lastSupCursorJson)) break;
                }
                if (pulledSupPayload.Count > 0)
                {
                    ApiClient.Instance.SyncSuppliersBatchFromChannel(pulledSupPayload);
                    summary.PulledSuppliers = pulledSupPayload.Count;
                }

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
                    summary.PushedInvoices = PushLocalSalesOrdersToNhanh();
                }
                catch
                {
                }

                if (summary.PulledItems > 0 || summary.PulledCustomers > 0 || summary.PulledSuppliers > 0 || summary.PulledOrders > 0 || summary.PulledInvoices > 0 || summary.PulledReturns > 0 || summary.PulledStaff > 0 || summary.RemovedCancelledOrders > 0)
                {
                    ApiClient.Instance.NotifySyncedDataChanged();
                }

                if (summary.SkippedEmptySkuOrders.Count > 0)
                {
                    SalesChannelManager.Instance.RaiseSyncWarning(
                        "Đã bỏ qua " + summary.SkippedEmptySkuOrders.Count.ToString(CultureInfo.InvariantCulture)
                        + " đơn Nhanh.vn thiếu mã SKU (" + string.Join(", ", summary.SkippedEmptySkuOrders.ToArray()) + ").");
                }
                if (summary.RemovedCancelledOrders > 0)
                {
                    SalesChannelManager.Instance.RaiseSyncWarning(
                        "Đã gỡ " + summary.RemovedCancelledOrders.ToString(CultureInfo.InvariantCulture)
                        + " phiếu chờ xuất Nhanh.vn do đơn đã hủy hoặc hoàn tất từ xa.");
                }

                return true;
            }
        }

        private bool PullOpenOrders(ChannelSyncSummary summary, out string error)
        {
            error = "";
            DateTime nowLocal = DateTime.Now;
            DateTime windowStartLocal = nowLocal.Date.AddDays(-14);
            long createdAtFrom = ToUnixSeconds(windowStartLocal.ToUniversalTime());
            long createdAtTo = ToUnixSeconds(DateTime.UtcNow);
            if (createdAtTo <= createdAtFrom) createdAtTo = createdAtFrom + 60;

            var activeCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            object nextOrderCursor = null;
            string lastOrderCursorJson = "";

            for (int page = 0; page < 100; page++)
            {
                var filters = new Dictionary<string, object>
                {
                    { "createdAtFrom", createdAtFrom },
                    { "createdAtTo", createdAtTo },
                    { "statuses", new[] { "New", "Confirmed", "Packing", "Packed" } }
                };
                if (DepotId > 0)
                {
                    filters["depotIds"] = new[] { DepotId };
                }
                var paginator = new Dictionary<string, object> { { "size", 50 } };
                if (nextOrderCursor != null) paginator["next"] = nextOrderCursor;

                var req = new Dictionary<string, object>
                {
                    { "filters", filters },
                    { "paginator", paginator },
                    { "dataOptions", new Dictionary<string, object>() }
                };

                Dictionary<string, object> res;
                if (!ApiPostRoute("order/list", req, out res, out error))
                {
                    return false;
                }

                var rows = ExtractDataList(res);
                if (rows.Count == 0) break;

                for (int i = 0; i < rows.Count; i++)
                {
                    var order = rows[i];
                    var info = order.ContainsKey("info") ? order["info"] as Dictionary<string, object> : null;
                    long orderId = info != null ? GetLong(info, "id") : GetLong(order, "id");
                    string rawOrderCode = info != null ? GetStr(info, "code").Trim() : GetStr(order, "code").Trim();
                    string orderIdentifier = orderId > 0 ? orderId.ToString(CultureInfo.InvariantCulture) : rawOrderCode;
                    if (string.IsNullOrEmpty(orderIdentifier)) continue;

                    string statusText = info != null ? GetStr(info, "status").Trim() : GetStr(order, "status").Trim();
                    if (!IsOpenNhanhOrderStatus(statusText)) continue;

                    string nhCode = SalesChannelManager.SanitizeExternalOrderCode("NH", orderIdentifier);
                    if (string.IsNullOrEmpty(nhCode)) continue;

                    var custObj = order.ContainsKey("customer") ? order["customer"] as Dictionary<string, object> : null;
                    var shipObj = order.ContainsKey("shippingAddress") ? order["shippingAddress"] as Dictionary<string, object> : null;
                    long custId = custObj != null ? GetLong(custObj, "id") : 0;
                    string custName = custObj != null ? GetStr(custObj, "name").Trim() : "";
                    if (string.IsNullOrEmpty(custName) && shipObj != null)
                    {
                        custName = GetStr(shipObj, "customerName").Trim();
                    }
                    if (string.IsNullOrEmpty(custName)) custName = "Khách Nhanh.vn";
                    string custCode = custObj != null ? GetStr(custObj, "code").Trim() : "";
                    if (string.IsNullOrEmpty(custCode) && custId > 0)
                    {
                        custCode = "NH-KH-" + custId.ToString(CultureInfo.InvariantCulture);
                    }

                    var lineItems = new List<Dictionary<string, object>>();
                    var prodRows = ExtractSubDictList(order, "products");
                    for (int j = 0; j < prodRows.Count; j++)
                    {
                        var pr = prodRows[j];
                        string pSku = GetStr(pr, "code").Trim();
                        if (string.IsNullOrEmpty(pSku)) pSku = GetStr(pr, "productCode").Trim();
                        string pName = GetStr(pr, "name").Trim();
                        if (string.IsNullOrEmpty(pName)) pName = GetStr(pr, "productName").Trim();
                        int qty = GetInt(pr, "quantity", 0);
                        double price = GetDouble(pr, "price");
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
                        nhCode,
                        custCode,
                        custName,
                        "Đơn chờ xuất từ Nhanh.vn",
                        lineItems,
                        out created,
                        out skippedEmptySku);

                    if (skippedEmptySku)
                    {
                        summary.SkippedEmptySkuOrders.Add(nhCode);
                        continue;
                    }

                    activeCodes.Add(nhCode);
                    if (created) summary.PulledOrders++;
                }

                nextOrderCursor = ExtractPaginatorNext(res);
                if (!HasNextCursor(nextOrderCursor, ref lastOrderCursorJson)) break;
            }

            summary.RemovedCancelledOrders = ApiClient.Instance.CleanupCancelledExternalOrders("NH-", activeCodes, windowStartLocal);
            return true;
        }

        public bool PullStaffAccounts(out int pulledCount, out string error)
        {
            pulledCount = 0;
            error = "";
            if (!IsConfigured) return false;

            Dictionary<string, object> res;
            if (!ApiPostRoute("business/user", new Dictionary<string, object>(), out res, out error))
            {
                return false;
            }

            var rows = ExtractDataList(res);
            if (rows.Count == 0) return true;

            var list = new List<Dictionary<string, object>>();
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                long uId = GetLong(r, "id");
                string uName = GetStr(r, "username").Trim();
                if (string.IsNullOrEmpty(uName)) uName = GetStr(r, "userName").Trim();
                if (string.IsNullOrEmpty(uName)) uName = GetStr(r, "name").Trim();
                string fName = GetStr(r, "fullName").Trim();
                if (string.IsNullOrEmpty(fName)) fName = GetStr(r, "name").Trim();
                if (string.IsNullOrEmpty(fName)) fName = uName;
                if (string.IsNullOrEmpty(uName)) uName = "nh_" + uId;
                if (uId > 0 && !string.IsNullOrEmpty(fName))
                {
                    lock (_staffNameToNhanhUserId)
                    {
                        _staffNameToNhanhUserId[fName] = uId;
                        if (!string.IsNullOrEmpty(uName)) _staffNameToNhanhUserId[uName] = uId;
                    }
                }
                list.Add(new Dictionary<string, object>
                {
                    { "username", uName },
                    { "full_name", fName },
                    { "external_id", uId.ToString(CultureInfo.InvariantCulture) },
                    { "channel", "NHANHVN" },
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

            DateTime nowLocal = DateTime.Now;
            DateTime windowStartLocal = nowLocal.Date.AddDays(-60);
            long createdAtFrom = ToUnixSeconds(windowStartLocal.ToUniversalTime());
            long createdAtTo = ToUnixSeconds(DateTime.UtcNow);
            if (createdAtTo <= createdAtFrom) createdAtTo = createdAtFrom + 60;

            var invoicesPayload = new List<Dictionary<string, object>>();
            var returnsPayload = new List<Dictionary<string, object>>();

            object nextBillCursor = null;
            string lastBillCursorJson = "";
            for (int page = 0; page < 20; page++)
            {
                var filters = new Dictionary<string, object>
                {
                    { "fromDate", windowStartLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                    { "toDate", nowLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }
                };
                if (DepotId > 0)
                {
                    filters["depotIds"] = new[] { DepotId };
                }
                var paginator = new Dictionary<string, object> { { "size", 50 } };
                if (nextBillCursor != null) paginator["next"] = nextBillCursor;
                var req = new Dictionary<string, object>
                {
                    { "filters", filters },
                    { "paginator", paginator }
                };

                Dictionary<string, object> res;
                string billErr;
                if (!ApiPostRoute("bill/list", req, out res, out billErr))
                {
                    break;
                }
                var rows = ExtractDataList(res);
                if (rows.Count == 0) break;

                for (int i = 0; i < rows.Count; i++)
                {
                    var b = rows[i];
                    if (b == null) continue;
                    string desc = GetStr(b, "description").Trim();
                    if (desc.StartsWith("WMS POS:", StringComparison.OrdinalIgnoreCase)) continue;

                    long bid = GetLong(b, "id");
                    string rawCode = GetStr(b, "code").Trim();
                    string idStr = !string.IsNullOrEmpty(rawCode) ? rawCode : (bid > 0 ? bid.ToString(CultureInfo.InvariantCulture) : "");
                    if (string.IsNullOrEmpty(idStr)) continue;

                    int billType = GetInt(b, "type", 2);
                    string modeStr = GetStr(b, "mode").Trim().ToLowerInvariant();
                    bool isReturn = (billType == 1 || modeStr == "return" || modeStr == "import");

                    var custObj = b.ContainsKey("customer") ? b["customer"] as Dictionary<string, object> : null;
                    string custName = custObj != null ? GetStr(custObj, "name").Trim() : GetStr(b, "customerName").Trim();
                    if (string.IsNullOrEmpty(custName)) custName = "Khách lẻ";
                    string sellerName = GetStr(b, "saleName").Trim();
                    if (string.IsNullOrEmpty(sellerName)) sellerName = GetStr(b, "createdByName").Trim();

                    double totalAmt = GetDouble(b, "money");
                    if (totalAmt <= 0) totalAmt = GetDouble(b, "totalAmount");
                    double discountAmt = GetDouble(b, "moneyDiscount");
                    string dateStr = GetStr(b, "createdDateTime").Trim();
                    if (string.IsNullOrEmpty(dateStr)) dateStr = GetStr(b, "date").Trim();
                    DateTime bDt;
                    string normCreatedAt = DateTime.TryParse(dateStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out bDt)
                        ? bDt.ToString("s")
                        : nowLocal.ToString("s");

                    var lines = new List<Dictionary<string, object>>();
                    int totalQty = 0;
                    var prodRows = ExtractSubDictList(b, "products");
                    for (int j = 0; j < prodRows.Count; j++)
                    {
                        var pr = prodRows[j];
                        string pSku = GetStr(pr, "code").Trim();
                        if (string.IsNullOrEmpty(pSku)) pSku = GetStr(pr, "productCode").Trim();
                        string pName = GetStr(pr, "name").Trim();
                        if (string.IsNullOrEmpty(pName)) pName = GetStr(pr, "productName").Trim();
                        if (string.IsNullOrEmpty(pSku)) pSku = !string.IsNullOrEmpty(pName) ? pName : "SP";
                        if (string.IsNullOrEmpty(pName)) pName = pSku;
                        int q = GetInt(pr, "quantity", 1);
                        if (q <= 0) q = 1;
                        double price = GetDouble(pr, "price");
                        totalQty += q;
                        lines.Add(new Dictionary<string, object>
                        {
                            { "sku", pSku },
                            { "name", pName },
                            { "quantity", q },
                            { "price", price }
                        });
                    }

                    if (isReturn)
                    {
                        string extRetCode = SalesChannelManager.SanitizeExternalOrderCode("NH-TH", idStr);
                        if (!string.IsNullOrEmpty(extRetCode))
                        {
                            returnsPayload.Add(new Dictionary<string, object>
                            {
                                { "code", extRetCode },
                                { "salesperson_name", sellerName },
                                { "reason", "Trả hàng Nhanh.vn " + idStr },
                                { "total_amount", totalAmt },
                                { "total_items", totalQty > 0 ? totalQty : 1 },
                                { "created_at", normCreatedAt },
                                { "items", lines }
                            });
                        }
                    }
                    else
                    {
                        string extInvCode = SalesChannelManager.SanitizeExternalOrderCode("NH-HD", idStr);
                        if (!string.IsNullOrEmpty(extInvCode))
                        {
                            invoicesPayload.Add(new Dictionary<string, object>
                            {
                                { "code", extInvCode },
                                { "customer_name", custName },
                                { "salesperson_name", sellerName },
                                { "discount_amount", discountAmt },
                                { "subtotal_amount", totalAmt + discountAmt },
                                { "total_amount", totalAmt },
                                { "total_items", totalQty > 0 ? totalQty : 1 },
                                { "payment_method", "CASH" },
                                { "created_at", normCreatedAt },
                                { "items", lines }
                            });
                        }
                    }
                }

                nextBillCursor = ExtractPaginatorNext(res);
                if (!HasNextCursor(nextBillCursor, ref lastBillCursorJson)) break;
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
            if (!IsConfigured || string.IsNullOrEmpty((sku ?? "").Trim()) || string.IsNullOrEmpty((name ?? "").Trim())) return;

            ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    var entry = new Dictionary<string, object>
                    {
                        { "appProductId", sku.Trim() },
                        { "code", sku.Trim() },
                        { "name", name.Trim() },
                        { "price", (long)Math.Round(Math.Max(0, retailPrice)) }
                    };
                    if (!string.IsNullOrEmpty((barcode ?? "").Trim())) entry["barcode"] = barcode.Trim();
                    if (costPrice > 0) entry["importPrice"] = (long)Math.Round(costPrice);

                    Dictionary<string, object> res;
                    string err;
                    if (ApiPostRoute("product/add", new[] { entry }, out res, out err))
                    {
                        CacheProductIdsFromAddResponse(res);
                    }
                }
                catch
                {
                }
            });
        }

        public void PushCustomerInBackground(string code, string name, string phone, string address, string notes)
        {
            string normPhone = SalesChannelManager.NormalizePhone(phone);
            if (!IsConfigured || string.IsNullOrEmpty((name ?? "").Trim()) || string.IsNullOrEmpty(normPhone))
            {
                return;
            }

            ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    var payload = new Dictionary<string, object>
                    {
                        { "name", name.Trim() },
                        { "mobile", normPhone }
                    };
                    if (!string.IsNullOrEmpty((address ?? "").Trim())) payload["address"] = address.Trim();
                    if (!string.IsNullOrEmpty((notes ?? "").Trim())) payload["description"] = notes.Trim();

                    Dictionary<string, object> res;
                    string err;
                    ApiPostRoute("customer/add", new object[] { payload }, out res, out err);
                }
                catch
                {
                }
            });
        }

        private int PushLocalSalesOrdersToNhanh()
        {
            int pushed = 0;
            try
            {
                var existingWmsCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                object nextCursor = null;
                string lastCursorJson = "";
                for (int page = 0; page < 20; page++)
                {
                    var paginator = new Dictionary<string, object> { { "size", 100 } };
                    if (nextCursor != null) paginator["next"] = nextCursor;
                    var req = new Dictionary<string, object>
                    {
                        { "filters", new Dictionary<string, object>() },
                        { "paginator", paginator }
                    };
                    Dictionary<string, object> res;
                    string err;
                    if (!ApiPostRoute("bill/list", req, out res, out err)) break;
                    var rows = ExtractDataList(res);
                    if (rows.Count == 0) break;
                    for (int i = 0; i < rows.Count; i++)
                    {
                        string desc = GetStr(rows[i], "description").Trim();
                        int idx = desc.IndexOf("WMS POS:", StringComparison.OrdinalIgnoreCase);
                        if (idx >= 0)
                        {
                            string rest = desc.Substring(idx + 8).Trim();
                            int sep = rest.IndexOf('|');
                            string codePart = (sep >= 0 ? rest.Substring(0, sep) : rest).Trim();
                            if (!string.IsNullOrEmpty(codePart)) existingWmsCodes.Add(codePart);
                        }
                    }
                    nextCursor = ExtractPaginatorNext(res);
                    if (!HasNextCursor(nextCursor, ref lastCursorJson)) break;
                }

                var localOrders = ApiClient.Instance.GetSalesOrders(null, null);
                if (localOrders == null || localOrders.Count == 0) return 0;

                for (int i = localOrders.Count - 1; i >= 0; i--)
                {
                    var ord = localOrders[i];
                    string code = GetStr(ord, "code").Trim();
                    if (string.IsNullOrEmpty(code)) continue;
                    if (code.StartsWith("NH-", StringComparison.OrdinalIgnoreCase)) continue;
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
                    string extCode;
                    string pushErr;
                    if (PushSalesInvoice(code, "", custName, "", discAmt, totalAmt, lineItems, out extCode, out pushErr, sellerName))
                    {
                        existingWmsCodes.Add(code);
                        pushed++;
                    }
                }
            }
            catch
            {
            }
            return pushed;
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
            externalCode = "";
            error = "";
            if (!IsConfigured)
            {
                error = "Chưa bật cấu hình Nhanh.vn.";
                return false;
            }
            if (items == null || items.Count == 0)
            {
                error = "Đơn hàng không có sản phẩm.";
                return false;
            }

            long targetDepotId = DepotId;
            if (targetDepotId <= 0)
            {
                List<ChannelBranchOption> depots;
                string connErr;
                if (TestConnection(out depots, out connErr) && depots.Count > 0)
                {
                    targetDepotId = depots[0].Id;
                }
            }

            var productsPayload = new List<Dictionary<string, object>>();
            for (int i = 0; i < items.Count; i++)
            {
                var line = items[i];
                string sku = GetStr(line, "sku").Trim();
                int qty = GetInt(line, "quantity", 0);
                if (qty <= 0) qty = GetInt(line, "qty", 1);
                double unitPrice = GetDouble(line, "unit_price");
                if (unitPrice <= 0) unitPrice = GetDouble(line, "price");

                long nhanhId;
                if (!ResolveNhanhProductId(sku, out nhanhId, out error))
                {
                    return false;
                }

                productsPayload.Add(new Dictionary<string, object>
                {
                    { "id", nhanhId },
                    { "quantity", qty },
                    { "price", (long)Math.Round(Math.Max(0, unitPrice)) },
                    { "discount", new Dictionary<string, object> { { "type", "cash" }, { "value", 0 } } }
                });
            }

            long paidValue = (long)Math.Round(Math.Max(0m, totalPaid));
            string normPhone = SalesChannelManager.NormalizePhone(customerPhone);
            var customerObj = new Dictionary<string, object>
            {
                { "name", string.IsNullOrEmpty((customerName ?? "").Trim()) ? "Khách lẻ POS" : customerName.Trim() }
            };
            if (!string.IsNullOrEmpty(normPhone)) customerObj["mobile"] = normPhone;

            var billPayload = new Dictionary<string, object>
            {
                { "depotId", targetDepotId },
                { "customer", customerObj },
                { "description", "WMS POS: " + (orderCode ?? "") },
                { "products", productsPayload },
                {
                    "payment", new Dictionary<string, object>
                    {
                        { "customerAmount", paidValue },
                        { "cash", new Dictionary<string, object> { { "value", paidValue } } },
                        { "transfer", new Dictionary<string, object> { { "value", 0 } } }
                    }
                }
            };

            long saleId = 0;
            if (!string.IsNullOrEmpty(salespersonName))
            {
                lock (_staffNameToNhanhUserId)
                {
                    _staffNameToNhanhUserId.TryGetValue(salespersonName, out saleId);
                }
            }
            if (saleId > 0)
            {
                billPayload["saleId"] = saleId;
            }

            Dictionary<string, object> res;
            if (!ApiPostRoute("bill/addretail", billPayload, out res, out error))
            {
                return false;
            }

            if (res.ContainsKey("data") && res["data"] is Dictionary<string, object>)
            {
                var d = (Dictionary<string, object>)res["data"];
                long billId = GetLong(d, "id");
                externalCode = GetStr(d, "code").Trim();
                if (string.IsNullOrEmpty(externalCode) && billId > 0)
                {
                    externalCode = billId.ToString(CultureInfo.InvariantCulture);
                }
            }
            if (string.IsNullOrEmpty(externalCode)) externalCode = orderCode ?? "";
            return true;
        }

        private bool ResolveNhanhProductId(string sku, out long nhanhId, out string error)
        {
            nhanhId = 0;
            error = "";
            string cleanSku = (sku ?? "").Trim();
            if (string.IsNullOrEmpty(cleanSku))
            {
                error = "Sản phẩm đẩy hóa đơn lên Nhanh.vn bị thiếu mã SKU.";
                return false;
            }

            lock (_stateLock)
            {
                if (_skuToNhanhId.TryGetValue(cleanSku, out nhanhId) && nhanhId > 0)
                {
                    return true;
                }
            }

            var req = new Dictionary<string, object>
            {
                { "filters", new Dictionary<string, object> { { "name", cleanSku } } },
                { "paginator", new Dictionary<string, object> { { "size", 20 } } }
            };
            Dictionary<string, object> res;
            string apiErr;
            if (!ApiPostRoute("product/list", req, out res, out apiErr))
            {
                error = "Không thể tra cứu mã SKU '" + cleanSku + "' trên Nhanh.vn: " + apiErr;
                return false;
            }

            var rows = ExtractDataList(res);
            for (int i = 0; i < rows.Count; i++)
            {
                var p = rows[i];
                long pid = GetLong(p, "id");
                string code = GetStr(p, "code").Trim();
                string barcode = GetStr(p, "barcode").Trim();
                if (pid > 0) CacheProductId(code, barcode, pid);
                if (pid > 0 && (string.Equals(code, cleanSku, StringComparison.OrdinalIgnoreCase) || string.Equals(barcode, cleanSku, StringComparison.OrdinalIgnoreCase)))
                {
                    nhanhId = pid;
                    return true;
                }
            }

            error = "Không tìm thấy mã hàng '" + cleanSku + "' trên Nhanh.vn (hãy đồng bộ sản phẩm trước khi thanh toán POS).";
            return false;
        }

        private void CacheProductId(string code, string barcode, long nhanhId)
        {
            if (nhanhId <= 0) return;
            lock (_stateLock)
            {
                if (!string.IsNullOrEmpty(code)) _skuToNhanhId[code] = nhanhId;
                if (!string.IsNullOrEmpty(barcode)) _skuToNhanhId[barcode] = nhanhId;
            }
        }

        private void CacheProductIdsFromAddResponse(Dictionary<string, object> res)
        {
            if (res == null || !res.ContainsKey("data") || res["data"] == null) return;
            var dict = res["data"] as Dictionary<string, object>;
            if (dict != null)
            {
                lock (_stateLock)
                {
                    foreach (var kv in dict)
                    {
                        long idVal = ToLong(kv.Value);
                        if (idVal > 0 && !string.IsNullOrEmpty(kv.Key))
                        {
                            _skuToNhanhId[kv.Key] = idVal;
                        }
                    }
                }
                return;
            }

            var arr = ExtractDataList(res);
            for (int i = 0; i < arr.Count; i++)
            {
                var item = arr[i];
                long idVal = GetLong(item, "id");
                string code = GetStr(item, "code").Trim();
                if (string.IsNullOrEmpty(code)) code = GetStr(item, "appProductId").Trim();
                string barcode = GetStr(item, "barcode").Trim();
                CacheProductId(code, barcode, idVal);
            }
        }

        private static bool IsOpenNhanhOrderStatus(string statusText)
        {
            if (string.IsNullOrEmpty(statusText)) return true;
            string s = statusText.Trim().ToUpperInvariant();
            if (s == "CANCELED" || s == "CANCELLED" || s == "ABORTED" || s == "SUCCESS"
                || s == "SHIPPING" || s == "FAILED" || s == "RETURNED" || s == "RETURNING")
            {
                return false;
            }
            if (s == "59" || s == "60" || s == "61" || s == "62" || s == "63" || s == "64")
            {
                return false;
            }
            return true;
        }

        private static long ToUnixSeconds(DateTime utcTime)
        {
            var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return (long)(utcTime.ToUniversalTime() - epoch).TotalSeconds;
        }

        private object ExtractPaginatorNext(Dictionary<string, object> res)
        {
            if (res == null || !res.ContainsKey("paginator") || !(res["paginator"] is Dictionary<string, object>))
            {
                return null;
            }
            var p = (Dictionary<string, object>)res["paginator"];
            if (!p.ContainsKey("next")) return null;
            return p["next"];
        }

        private bool HasNextCursor(object nextCursor, ref string lastCursorJson)
        {
            if (nextCursor == null) return false;
            if (nextCursor is Dictionary<string, object>)
            {
                var d = (Dictionary<string, object>)nextCursor;
                if (d.Count == 0) return false;
            }
            else if (nextCursor is string)
            {
                if (string.IsNullOrEmpty(((string)nextCursor).Trim())) return false;
            }
            string serialized = _serializer.Serialize(nextCursor);
            if (string.IsNullOrEmpty(serialized) || serialized == "{}" || serialized == "[]" || serialized == "null" || serialized == lastCursorJson)
            {
                return false;
            }
            lastCursorJson = serialized;
            return true;
        }

        private static List<Dictionary<string, object>> ExtractDataList(Dictionary<string, object> root)
        {
            return ExtractSubDictList(root, "data");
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

        private static string GetMobileOrPhone(Dictionary<string, object> d)
        {
            string m = GetStr(d, "mobile").Trim();
            return !string.IsNullOrEmpty(m) ? m : GetStr(d, "phone").Trim();
        }

        private static double ExtractNhanhPrice(Dictionary<string, object> p, string nestedKey, string directKey)
        {
            if (p != null && p.ContainsKey("prices") && p["prices"] is Dictionary<string, object>)
            {
                var prices = (Dictionary<string, object>)p["prices"];
                double val = GetDouble(prices, nestedKey);
                if (val > 0) return val;
            }
            return GetDouble(p, directKey);
        }

        private static int ExtractNhanhStock(Dictionary<string, object> p)
        {
            if (p == null) return 0;
            if (p.ContainsKey("inventory") && p["inventory"] is Dictionary<string, object>)
            {
                var inv = (Dictionary<string, object>)p["inventory"];
                double rem = GetDouble(inv, "remain");
                if (rem <= 0) rem = GetDouble(inv, "available");
                return Math.Max(0, (int)Math.Round(rem, MidpointRounding.AwayFromZero));
            }
            double direct = GetDouble(p, "remain");
            if (direct <= 0) direct = GetDouble(p, "available");
            return Math.Max(0, (int)Math.Round(direct, MidpointRounding.AwayFromZero));
        }

        private static string ExtractNhanhImage(Dictionary<string, object> p)
        {
            string img = GetStr(p, "image").Trim();
            if (!string.IsNullOrEmpty(img)) return img;
            if (p != null && p.ContainsKey("images") && p["images"] != null)
            {
                if (p["images"] is object[])
                {
                    var arr = (object[])p["images"];
                    if (arr.Length > 0 && arr[0] != null) return Convert.ToString(arr[0], CultureInfo.InvariantCulture) ?? "";
                }
                else if (p["images"] is ArrayList)
                {
                    var arr = (ArrayList)p["images"];
                    if (arr.Count > 0 && arr[0] != null) return Convert.ToString(arr[0], CultureInfo.InvariantCulture) ?? "";
                }
            }
            return "";
        }

        private static string ExtractNhanhMessages(Dictionary<string, object> result)
        {
            if (result == null) return "";
            if (result.ContainsKey("messages") && result["messages"] != null)
            {
                object msgs = result["messages"];
                if (msgs is string) return (string)msgs;
                var parts = new List<string>();
                if (msgs is object[])
                {
                    var arr = (object[])msgs;
                    for (int i = 0; i < arr.Length; i++)
                    {
                        if (arr[i] != null) parts.Add(Convert.ToString(arr[i], CultureInfo.InvariantCulture));
                    }
                }
                else if (msgs is ArrayList)
                {
                    var arr = (ArrayList)msgs;
                    for (int i = 0; i < arr.Count; i++)
                    {
                        if (arr[i] != null) parts.Add(Convert.ToString(arr[i], CultureInfo.InvariantCulture));
                    }
                }
                else if (msgs is Dictionary<string, object>)
                {
                    foreach (var kv in (Dictionary<string, object>)msgs)
                    {
                        if (kv.Value != null) parts.Add(Convert.ToString(kv.Value, CultureInfo.InvariantCulture));
                    }
                }
                if (parts.Count > 0) return string.Join("; ", parts.ToArray());
            }
            return GetStr(result, "errorCode");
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
                        string msg = ExtractNhanhMessages(parsed);
                        if (!string.IsNullOrEmpty(msg)) return msg;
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
            return ToLong(d[key]);
        }

        private static long ToLong(object v)
        {
            if (v == null) return 0;
            try
            {
                return Convert.ToInt64(v, CultureInfo.InvariantCulture);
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


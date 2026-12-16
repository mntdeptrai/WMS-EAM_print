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
    public class SapoVariantRef
    {
        public long ProductId { get; set; }
        public long VariantId { get; set; }
        public long InventoryItemId { get; set; }
    }

    public class SapoClient : ISalesChannelClient
    {
        private static SapoClient _instance;
        private static readonly object _lock = new object();

        public static SapoClient Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                        {
                            _instance = new SapoClient(true);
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
        private readonly Dictionary<string, SapoVariantRef> _skuVariantMap = new Dictionary<string, SapoVariantRef>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _custCodeToSapoId = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private bool _variantsLoadedOnce;
        private bool _localEnabled;
        private volatile bool _backgroundSyncing = false;
        private DateTime _lastAutoSyncUtc = DateTime.MinValue;

        public SapoClient() : this(false)
        {
        }

        private SapoClient(bool isSingleton)
        {
            _isSingleton = isSingleton;
        }

        public SalesChannelKind Kind { get { return SalesChannelKind.Sapo; } }
        public string DisplayName { get { return "Sapo"; } }
        public string SelectedBranchName { get { return LocationName ?? ""; } }

        public bool Enabled
        {
            get
            {
                return _isSingleton
                    ? (SalesChannelManager.Instance.ActiveKind == SalesChannelKind.Sapo)
                    : _localEnabled;
            }
            set
            {
                if (_isSingleton)
                {
                    if (value)
                    {
                        SalesChannelManager.Instance.ActiveKind = SalesChannelKind.Sapo;
                    }
                    else if (SalesChannelManager.Instance.ActiveKind == SalesChannelKind.Sapo)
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
                return Enabled
                    && !string.IsNullOrEmpty((ShopDomain ?? "").Trim())
                    && !string.IsNullOrEmpty((AccessToken ?? "").Trim());
            }
        }

        private bool IsSapoWebDomain()
        {
            string d = (ShopDomain ?? "").Trim().ToLowerInvariant();
            return d.Contains(".mysapo.net");
        }

        private string ResolveApiBaseUrl()
        {
            string raw = (ShopDomain ?? "").Trim();
            if (string.IsNullOrEmpty(raw)) return "";
            raw = raw.TrimEnd('/');
            if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return raw;
            }
            if (raw.IndexOf('.') < 0)
            {
                return "https://" + raw + ".mysapogo.com";
            }
            return "https://" + raw;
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
                _custCodeToSapoId.Clear();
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
            string baseUrl = ResolveApiBaseUrl();
            if (string.IsNullOrEmpty(baseUrl))
            {
                error = "Vui lòng nhập tên miền cửa hàng Sapo (VD: myshop.mysapogo.com hoặc myshop.mysapo.net).";
                return false;
            }
            string token = (AccessToken ?? "").Trim();
            if (string.IsNullOrEmpty(token))
            {
                error = "Vui lòng nhập Access Token hoặc API_Key:API_Secret của Sapo.";
                return false;
            }

            EnsureTls12();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(baseUrl + pathAndQuery);
                req.Method = method;
                req.Accept = "application/json";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 20000;

                if (token.Contains(":"))
                {
                    string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(token));
                    req.Headers.Add("Authorization", "Basic " + b64);
                }
                else
                {
                    req.Headers.Add("X-Sapo-Access-Token", token);
                }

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
                error = ExtractWebError(wex, "Lỗi gọi API Sapo.");
                return false;
            }
            catch (Exception ex)
            {
                error = "Lỗi kết nối Sapo: " + ex.Message;
                return false;
            }
        }

        public bool TestConnection(out List<ChannelBranchOption> branches, out string error)
        {
            branches = new List<ChannelBranchOption>();
            Dictionary<string, object> res;
            if (!ApiRequest("GET", "/admin/locations.json", null, out res, out error))
            {
                return false;
            }

            var locs = ExtractSubDictList(res, "locations");
            for (int i = 0; i < locs.Count; i++)
            {
                long id = GetLong(locs[i], "id");
                string name = GetStr(locs[i], "label").Trim();
                if (string.IsNullOrEmpty(name)) name = GetStr(locs[i], "name").Trim();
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

        private int ExtractVariantStock(Dictionary<string, object> vr)
        {
            var invs = ExtractSubDictList(vr, "inventories");
            if (invs.Count > 0)
            {
                double sum = 0;
                bool matchedLoc = false;
                for (int i = 0; i < invs.Count; i++)
                {
                    var inv = invs[i];
                    long locId = GetLong(inv, "location_id");
                    double qty = inv.ContainsKey("on_hand") ? GetDouble(inv, "on_hand") : GetDouble(inv, "available");
                    if (LocationId > 0)
                    {
                        if (locId == LocationId)
                        {
                            sum = qty;
                            matchedLoc = true;
                            break;
                        }
                    }
                    else
                    {
                        sum += qty;
                    }
                }
                if (LocationId > 0 && !matchedLoc)
                {
                    sum = invs[0].ContainsKey("on_hand") ? GetDouble(invs[0], "on_hand") : GetDouble(invs[0], "available");
                }
                return Math.Max(0, (int)Math.Round(sum, MidpointRounding.AwayFromZero));
            }
            return Math.Max(0, (int)Math.Round(GetDouble(vr, "inventory_quantity"), MidpointRounding.AwayFromZero));
        }

        private bool RefreshProductMap(List<Dictionary<string, object>> flattenedOutput, HashSet<string> remoteSkuSet, out string error)
        {
            error = "";
            for (int page = 1; page <= 200; page++)
            {
                Dictionary<string, object> res;
                if (!ApiRequest("GET", "/admin/products.json?page=" + page.ToString(CultureInfo.InvariantCulture) + "&limit=50", null, out res, out error))
                {
                    return false;
                }
                var products = ExtractSubDictList(res, "products");
                if (products.Count == 0) break;

                for (int i = 0; i < products.Count; i++)
                {
                    var prod = products[i];
                    long productId = GetLong(prod, "id");
                    string prodName = GetStr(prod, "name").Trim();
                    if (string.IsNullOrEmpty(prodName)) prodName = GetStr(prod, "title").Trim();
                    string imageUrl = ExtractProductImage(prod);
                    var variants = ExtractSubDictList(prod, "variants");

                    for (int v = 0; v < variants.Count; v++)
                    {
                        var vr = variants[v];
                        long variantId = GetLong(vr, "id");
                        long invItemId = GetLong(vr, "inventory_item_id");
                        string sku = GetStr(vr, "sku").Trim();
                        if (string.IsNullOrEmpty(sku)) continue;

                        string barcode = GetStr(vr, "barcode").Trim();
                        string vName = GetStr(vr, "name").Trim();
                        if (string.IsNullOrEmpty(vName)) vName = GetStr(vr, "title").Trim();
                        string fullName = prodName;
                        if (!string.IsNullOrEmpty(vName)
                            && !string.Equals(vName, "Default Title", StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(vName, prodName, StringComparison.OrdinalIgnoreCase))
                        {
                            fullName = string.IsNullOrEmpty(prodName) ? vName : (vName.StartsWith(prodName, StringComparison.OrdinalIgnoreCase) ? vName : (prodName + " - " + vName));
                        }
                        if (string.IsNullOrEmpty(fullName)) fullName = sku;

                        double retailPrice = vr.ContainsKey("variant_retail_price") ? GetDouble(vr, "variant_retail_price") : GetDouble(vr, "price");
                        double costPrice = vr.ContainsKey("variant_import_price") ? GetDouble(vr, "variant_import_price") : GetDouble(vr, "cost_price");
                        string unit = GetStr(vr, "unit").Trim();
                        if (string.IsNullOrEmpty(unit)) unit = "Cái";
                        int onHand = ExtractVariantStock(vr);

                        if (productId > 0 && variantId > 0)
                        {
                            lock (_stateLock)
                            {
                                _skuVariantMap[sku] = new SapoVariantRef { ProductId = productId, VariantId = variantId, InventoryItemId = invItemId };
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
                                { "unit", unit },
                                { "retail_price", retailPrice },
                                { "cost_price", costPrice },
                                { "channel_stock", onHand },
                                { "image_url", imageUrl }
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

        private Dictionary<string, object> BuildCreateProductPayload(string sku, string barcode, string name, double retailPrice, double costPrice, string unit, int initialStock = 0)
        {
            long roundedPrice = (long)Math.Round(Math.Max(0, retailPrice));
            long roundedCost = (long)Math.Round(Math.Max(0, costPrice));
            int safeStock = Math.Max(0, initialStock);
            if (IsSapoWebDomain())
            {
                var variantObj = new Dictionary<string, object>
                {
                    { "sku", sku },
                    { "price", roundedPrice },
                    { "inventory_management", "bizweb" },
                    { "inventory_quantity", safeStock }
                };
                if (!string.IsNullOrEmpty(barcode)) variantObj["barcode"] = barcode;
                return new Dictionary<string, object>
                {
                    {
                        "product", new Dictionary<string, object>
                        {
                            { "name", name },
                            { "variants", new object[] { variantObj } }
                        }
                    }
                };
            }

            var posVariant = new Dictionary<string, object>
            {
                { "sku", sku },
                { "name", name },
                { "unit", string.IsNullOrEmpty(unit) ? "Cái" : unit },
                { "variant_retail_price", roundedPrice },
                { "variant_import_price", roundedCost },
                { "sellable", true },
                { "packsize", false }
            };
            if (!string.IsNullOrEmpty(barcode)) posVariant["barcode"] = barcode;
            return new Dictionary<string, object>
            {
                {
                    "product", new Dictionary<string, object>
                    {
                        { "name", name },
                        { "status", "active" },
                        { "variants", new object[] { posVariant } }
                    }
                }
            };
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

                var remoteStockMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < pulledItemsPayload.Count; i++)
                {
                    string rSku = GetStr(pulledItemsPayload[i], "sku").Trim();
                    if (!string.IsNullOrEmpty(rSku))
                    {
                        remoteStockMap[rSku] = GetInt(pulledItemsPayload[i], "channel_stock", 0);
                    }
                }

                long activeLocId = LocationId;
                if (activeLocId <= 0)
                {
                    List<ChannelBranchOption> locs;
                    string locErr;
                    if (TestConnection(out locs, out locErr) && locs != null && locs.Count > 0)
                    {
                        activeLocId = locs[0].Id;
                    }
                }

                var localItems = ApiClient.Instance.GetItemsForSync();
                for (int i = 0; i < localItems.Count; i++)
                {
                    var item = localItems[i];
                    string sku = GetStr(item, "sku").Trim();
                    string barcode = GetStr(item, "barcode").Trim();
                    string name = GetStr(item, "name").Trim();
                    int localStock = GetInt(item, "total_stock", 0);
                    if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name)) continue;

                    if (remoteSkuSet.Contains(sku))
                    {
                        int remoteStock = remoteStockMap.ContainsKey(sku) ? remoteStockMap[sku] : 0;
                        if (localStock > 0 && remoteStock != localStock)
                        {
                            SapoVariantRef vRef = LookupVariant(sku);
                            if (vRef != null && vRef.VariantId > 0)
                            {
                                PushVariantStockToSapo(vRef, activeLocId, localStock, remoteStock);
                            }
                        }
                        continue;
                    }

                    var req = BuildCreateProductPayload(sku, barcode, name, GetDouble(item, "retail_price"), GetDouble(item, "cost_price"), GetStr(item, "unit"), localStock);
                    Dictionary<string, object> postRes;
                    string postErr;
                    if (ApiRequest("POST", "/admin/products.json", req, out postRes, out postErr))
                    {
                        summary.PushedItems++;
                        remoteSkuSet.Add(sku);
                        CacheCreatedProductVariant(postRes, sku);
                        if (localStock > 0)
                        {
                            SapoVariantRef createdRef = LookupVariant(sku);
                            if (createdRef != null && createdRef.VariantId > 0)
                            {
                                PushVariantStockToSapo(createdRef, activeLocId, localStock, 0);
                            }
                        }
                    }
                }

                var pulledCustPayload = new List<Dictionary<string, object>>();
                var remoteCustCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var remoteCustPhones = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int page = 1; page <= 200; page++)
                {
                    Dictionary<string, object> res;
                    if (!ApiRequest("GET", "/admin/customers.json?page=" + page.ToString(CultureInfo.InvariantCulture) + "&limit=50", null, out res, out error))
                    {
                        return false;
                    }
                    var customers = ExtractSubDictList(res, "customers");
                    if (customers.Count == 0) break;

                    for (int i = 0; i < customers.Count; i++)
                    {
                        var c = customers[i];
                        long cId = GetLong(c, "id");
                        string name = BuildCustomerName(c);
                        string phone = GetStr(c, "phone_number").Trim();
                        if (string.IsNullOrEmpty(phone)) phone = GetStr(c, "phone").Trim();
                        string note = GetStr(c, "description").Trim();
                        if (string.IsNullOrEmpty(note)) note = GetStr(c, "note").Trim();
                        string address = ExtractCustomerAddress(c);
                        string code = GetStr(c, "code").Trim();
                        if (string.IsNullOrEmpty(code)) code = ExtractWmsCodeFromNote(note);
                        if (string.IsNullOrEmpty(code) && cId > 0) code = "SAPO-" + cId.ToString(CultureInfo.InvariantCulture);
                        if (string.IsNullOrEmpty(name)) name = code;
                        if (string.IsNullOrEmpty(code)) continue;

                        if (cId > 0)
                        {
                            lock (_stateLock)
                            {
                                _custCodeToSapoId[code] = cId;
                            }
                        }
                        remoteCustCodes.Add(code);
                        string normPhone = SalesChannelManager.NormalizePhone(phone);
                        if (!string.IsNullOrEmpty(normPhone)) remoteCustPhones.Add(normPhone);

                        pulledCustPayload.Add(new Dictionary<string, object>
                        {
                            { "code", code },
                            { "name", name },
                            { "phone", phone },
                            { "address", address },
                            { "notes", StripWmsTagFromNote(note) }
                        });
                    }

                    if (customers.Count < 50) break;
                }

                var localCusts = ApiClient.Instance.GetCustomersForSync();
                for (int i = 0; i < localCusts.Count; i++)
                {
                    var c = localCusts[i];
                    string code = GetStr(c, "code").Trim();
                    string name = GetStr(c, "name").Trim();
                    string phone = GetStr(c, "phone").Trim();
                    string address = GetStr(c, "address").Trim();
                    string notes = GetStr(c, "notes").Trim();
                    if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) continue;
                    if (remoteCustCodes.Contains(code)) continue;
                    string normPhone = SalesChannelManager.NormalizePhone(phone);
                    if (!string.IsNullOrEmpty(normPhone) && remoteCustPhones.Contains(normPhone)) continue;

                    var custBody = BuildCreateCustomerPayload(code, name, phone, address, notes);
                    Dictionary<string, object> postRes;
                    string postErr;
                    if (ApiRequest("POST", "/admin/customers.json", custBody, out postRes, out postErr))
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

                if (SalesChannelManager.Instance.AutoPullOrders)
                {
                    string orderErr;
                    PullOpenOrders(summary, out orderErr);
                }

                int invCount;
                int retCount;
                string repErr;
                if (PullSalesReports(out invCount, out retCount, out repErr))
                {
                    summary.PulledInvoices = invCount;
                    summary.PulledReturns = retCount;
                }

                int pushedCoupons;
                int pulledCoupons;
                string couponErr;
                if (SyncCouponsTwoWay(out pushedCoupons, out pulledCoupons, out couponErr))
                {
                    summary.PushedCoupons = pushedCoupons;
                    summary.PulledCoupons = pulledCoupons;
                }
                else if (!string.IsNullOrEmpty(couponErr))
                {
                    summary.SyncWarning = string.IsNullOrEmpty(summary.SyncWarning) ? ("Đồng bộ mã KM Sapo lỗi: " + couponErr) : (summary.SyncWarning + " Đồng bộ mã KM Sapo lỗi: " + couponErr);
                }

                summary.PushedInvoices = PushLocalSalesOrdersToSapo();

                int staffCount;
                string staffErr;
                if (PullStaffAccounts(out staffCount, out staffErr))
                {
                    summary.PulledStaff = staffCount;
                }

                if (summary.PulledItems > 0 || summary.PulledCustomers > 0 || summary.PulledOrders > 0 || summary.PulledInvoices > 0 || summary.PulledReturns > 0 || summary.PulledStaff > 0 || summary.PulledCoupons > 0 || summary.RemovedCancelledOrders > 0)
                {
                    ApiClient.Instance.NotifySyncedDataChanged();
                }

                return true;
            }
        }

        private bool PullOpenOrders(ChannelSyncSummary summary, out string error)
        {
            error = "";
            DateTime windowStartLocal = DateTime.Now.Date.AddDays(-14);
            var activeCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int page = 1; page <= 50; page++)
            {
                Dictionary<string, object> res;
                string url = IsSapoWebDomain()
                    ? ("/admin/orders.json?status=open&fulfillment_status=unfulfilled&limit=50&page=" + page.ToString(CultureInfo.InvariantCulture))
                    : ("/admin/orders.json?status=draft,finalized&limit=50&page=" + page.ToString(CultureInfo.InvariantCulture));
                if (!ApiRequest("GET", url, null, out res, out error))
                {
                    return false;
                }

                var orders = ExtractSubDictList(res, "orders");
                if (orders.Count == 0) break;

                for (int i = 0; i < orders.Count; i++)
                {
                    var o = orders[i];
                    string st = GetStr(o, "status").Trim().ToLowerInvariant();
                    if (st == "cancelled" || st == "completed") continue;
                    if (!string.IsNullOrEmpty(GetStr(o, "cancelled_at").Trim())) continue;
                    string note = GetStr(o, "note").Trim();
                    if (note.StartsWith("WMS POS:", StringComparison.OrdinalIgnoreCase)) continue;

                    string rawOrderNum = GetStr(o, "code").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum)) rawOrderNum = GetStr(o, "order_number").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum)) rawOrderNum = GetStr(o, "name").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum))
                    {
                        long oid = GetLong(o, "id");
                        rawOrderNum = oid > 0 ? oid.ToString(CultureInfo.InvariantCulture) : "";
                    }
                    string sapoCode = SalesChannelManager.SanitizeExternalOrderCode("SAPO", rawOrderNum);
                    if (string.IsNullOrEmpty(sapoCode)) continue;

                    var custObj = o.ContainsKey("customer_data") && o["customer_data"] is Dictionary<string, object>
                        ? (Dictionary<string, object>)o["customer_data"]
                        : (o.ContainsKey("customer") ? o["customer"] as Dictionary<string, object> : null);
                    string custName = BuildCustomerName(custObj);
                    if (string.IsNullOrEmpty(custName)) custName = "Khách Sapo";
                    string custCode = custObj != null ? GetStr(custObj, "code").Trim() : "";
                    if (string.IsNullOrEmpty(custCode) && custObj != null)
                    {
                        long cid = GetLong(custObj, "id");
                        if (cid > 0) custCode = "SAPO-" + cid.ToString(CultureInfo.InvariantCulture);
                    }

                    var lineItems = new List<Dictionary<string, object>>();
                    var lines = ExtractSubDictList(o, "order_line_items");
                    if (lines.Count == 0) lines = ExtractSubDictList(o, "line_items");
                    for (int j = 0; j < lines.Count; j++)
                    {
                        var l = lines[j];
                        string pSku = GetStr(l, "sku").Trim();
                        string pName = GetStr(l, "product_name").Trim();
                        if (string.IsNullOrEmpty(pName)) pName = GetStr(l, "name").Trim();
                        if (string.IsNullOrEmpty(pName)) pName = GetStr(l, "title").Trim();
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
                        sapoCode,
                        custCode,
                        custName,
                        "Đơn chờ xuất từ Sapo",
                        lineItems,
                        out created,
                        out skippedEmptySku);

                    if (skippedEmptySku)
                    {
                        summary.SkippedEmptySkuOrders.Add(sapoCode);
                        continue;
                    }

                    activeCodes.Add(sapoCode);
                    if (created) summary.PulledOrders++;
                }

                if (orders.Count < 50) break;
            }

            summary.RemovedCancelledOrders = ApiClient.Instance.CleanupCancelledExternalOrders("SAPO-", activeCodes, windowStartLocal);
            return true;
        }

        public bool PullStaffAccounts(out int pulledCount, out string error)
        {
            pulledCount = 0;
            error = "";
            if (!IsConfigured) return false;

            Dictionary<string, object> res;
            string endpoint = IsSapoWebDomain() ? "/admin/users.json" : "/admin/accounts.json";
            if (!ApiRequest("GET", endpoint, null, out res, out error))
            {
                return false;
            }

            var rows = ExtractSubDictList(res, IsSapoWebDomain() ? "users" : "accounts");
            if (rows.Count == 0) return true;

            var list = new List<Dictionary<string, object>>();
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                long uId = GetLong(r, "id");
                string email = GetStr(r, "email").Trim();
                string fullName = GetStr(r, "full_name").Trim();
                if (string.IsNullOrEmpty(fullName))
                {
                    fullName = (GetStr(r, "first_name").Trim() + " " + GetStr(r, "last_name").Trim()).Trim();
                }
                if (string.IsNullOrEmpty(fullName)) fullName = email;
                string uName = GetStr(r, "user_name").Trim();
                if (string.IsNullOrEmpty(uName))
                {
                    uName = email;
                    int atIdx = uName.IndexOf('@');
                    if (atIdx > 0) uName = uName.Substring(0, atIdx);
                }
                if (string.IsNullOrEmpty(uName)) uName = "sapo_" + uId;
                list.Add(new Dictionary<string, object>
                {
                    { "username", uName },
                    { "full_name", fullName },
                    { "external_id", uId.ToString(CultureInfo.InvariantCulture) },
                    { "channel", "SAPO" },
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

            for (int page = 1; page <= 10; page++)
            {
                Dictionary<string, object> res;
                string url = IsSapoWebDomain()
                    ? ("/admin/orders.json?financial_status=paid&limit=50&page=" + page.ToString(CultureInfo.InvariantCulture))
                    : ("/admin/orders.json?status=completed&limit=50&page=" + page.ToString(CultureInfo.InvariantCulture));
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
                    if (!string.IsNullOrEmpty(GetStr(o, "cancelled_at").Trim())) continue;
                    string note = GetStr(o, "note").Trim();
                    if (note.StartsWith("WMS POS:", StringComparison.OrdinalIgnoreCase)) continue;

                    string rawOrderNum = GetStr(o, "code").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum)) rawOrderNum = GetStr(o, "order_number").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum)) rawOrderNum = GetStr(o, "name").Trim();
                    if (string.IsNullOrEmpty(rawOrderNum))
                    {
                        long oid = GetLong(o, "id");
                        rawOrderNum = oid > 0 ? oid.ToString(CultureInfo.InvariantCulture) : "";
                    }
                    string extCode = SalesChannelManager.SanitizeExternalOrderCode("SAPO-HD", rawOrderNum);
                    if (string.IsNullOrEmpty(extCode)) continue;

                    var custObj = o.ContainsKey("customer_data") && o["customer_data"] is Dictionary<string, object>
                        ? (Dictionary<string, object>)o["customer_data"]
                        : (o.ContainsKey("customer") ? o["customer"] as Dictionary<string, object> : null);
                    string custName = BuildCustomerName(custObj);
                    if (string.IsNullOrEmpty(custName)) custName = "Khách Sapo";

                    string createdStr = GetStr(o, "created_on").Trim();
                    if (string.IsNullOrEmpty(createdStr)) createdStr = GetStr(o, "created_at").Trim();
                    if (string.IsNullOrEmpty(createdStr)) createdStr = DateTime.Now.ToString("s");

                    double totalVal = o.ContainsKey("total") ? GetDouble(o, "total") : GetDouble(o, "total_price");
                    double discVal = o.ContainsKey("total_discount") ? GetDouble(o, "total_discount") : GetDouble(o, "total_discounts");
                    double subVal = o.ContainsKey("subtotal_price") ? GetDouble(o, "subtotal_price") : (totalVal + discVal);

                    var lineList = new List<Dictionary<string, object>>();
                    var lines = ExtractSubDictList(o, "order_line_items");
                    if (lines.Count == 0) lines = ExtractSubDictList(o, "line_items");
                    int totalQty = 0;
                    for (int j = 0; j < lines.Count; j++)
                    {
                        var l = lines[j];
                        string pSku = GetStr(l, "sku").Trim();
                        string pName = GetStr(l, "product_name").Trim();
                        if (string.IsNullOrEmpty(pName)) pName = GetStr(l, "name").Trim();
                        if (string.IsNullOrEmpty(pName)) pName = GetStr(l, "title").Trim();
                        int qty = GetInt(l, "quantity", 1);
                        if (qty <= 0) qty = 1;
                        double price = GetDouble(l, "price");
                        totalQty += qty;
                        lineList.Add(new Dictionary<string, object>
                        {
                            { "sku", pSku },
                            { "name", string.IsNullOrEmpty(pName) ? pSku : pName },
                            { "quantity", qty },
                            { "unit_price", price },
                            { "line_total", price * qty }
                        });
                    }

                    invoicesPayload.Add(new Dictionary<string, object>
                    {
                        { "code", extCode },
                        { "salesperson_name", "Sapo" },
                        { "customer_name", custName },
                        { "subtotal_amount", subVal },
                        { "discount_amount", discVal },
                        { "total_amount", totalVal },
                        { "total_items", totalQty },
                        { "payment_method", "SAPO" },
                        { "created_at", createdStr },
                        { "items", lineList }
                    });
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
            if (!IsConfigured || string.IsNullOrEmpty((sku ?? "").Trim())) return;
            string s = sku.Trim();
            string b = (barcode ?? "").Trim();
            string n = string.IsNullOrEmpty((name ?? "").Trim()) ? s : name.Trim();
            string u = string.IsNullOrEmpty((unit ?? "").Trim()) ? "Cái" : unit.Trim();

            ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    SapoVariantRef vRef = LookupVariant(s);
                    if (vRef == null)
                    {
                        var req = BuildCreateProductPayload(s, b, n, retailPrice, costPrice, u);
                        Dictionary<string, object> postRes;
                        string postErr;
                        if (ApiRequest("POST", "/admin/products.json", req, out postRes, out postErr))
                        {
                            CacheCreatedProductVariant(postRes, s);
                        }
                    }
                    else
                    {
                        var putReq = IsSapoWebDomain()
                            ? new Dictionary<string, object>
                            {
                                {
                                    "variant", new Dictionary<string, object>
                                    {
                                        { "id", vRef.VariantId },
                                        { "sku", s },
                                        { "price", (long)Math.Round(Math.Max(0, retailPrice)) }
                                    }
                                }
                            }
                            : new Dictionary<string, object>
                            {
                                {
                                    "variant", new Dictionary<string, object>
                                    {
                                        { "id", vRef.VariantId },
                                        { "sku", s },
                                        { "name", n },
                                        { "variant_retail_price", (long)Math.Round(Math.Max(0, retailPrice)) },
                                        { "variant_import_price", (long)Math.Round(Math.Max(0, costPrice)) }
                                    }
                                }
                            };
                        string putPath = IsSapoWebDomain()
                            ? ("/admin/variants/" + vRef.VariantId.ToString(CultureInfo.InvariantCulture) + ".json")
                            : ("/admin/products/" + vRef.ProductId.ToString(CultureInfo.InvariantCulture) + "/variants/" + vRef.VariantId.ToString(CultureInfo.InvariantCulture) + ".json");
                        Dictionary<string, object> putRes;
                        string putErr;
                        ApiRequest("PUT", putPath, putReq, out putRes, out putErr);
                    }
                }
                catch
                {
                }
            });
        }

        public void PushCustomerInBackground(string code, string name, string phone, string address, string notes)
        {
            if (!IsConfigured || string.IsNullOrEmpty((code ?? "").Trim()) || string.IsNullOrEmpty((name ?? "").Trim())) return;
            string c = code.Trim();
            string n = name.Trim();
            string p = (phone ?? "").Trim();
            string a = (address ?? "").Trim();
            string nt = (notes ?? "").Trim();

            ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    long existingId = 0;
                    lock (_stateLock)
                    {
                        _custCodeToSapoId.TryGetValue(c, out existingId);
                    }
                    var payload = BuildCreateCustomerPayload(c, n, p, a, nt);
                    Dictionary<string, object> res;
                    string err;
                    if (existingId > 0)
                    {
                        ApiRequest("PUT", "/admin/customers/" + existingId.ToString(CultureInfo.InvariantCulture) + ".json", payload, out res, out err);
                    }
                    else if (ApiRequest("POST", "/admin/customers.json", payload, out res, out err))
                    {
                        CacheCreatedCustomerId(res, c);
                    }
                }
                catch
                {
                }
            });
        }

        public bool PushSalesInvoice(string orderCode, string customerCode, string customerName, string customerPhone, decimal discountAmount, decimal totalPaid, List<Dictionary<string, object>> items, out string externalCode, out string error, string salespersonName = "")
        {
            return PushSalesInvoiceInternal(orderCode, customerCode, customerName, customerPhone, discountAmount, totalPaid, items, false, "", out externalCode, out error, salespersonName);
        }

        private bool PushSalesInvoiceInternal(string orderCode, string customerCode, string customerName, string customerPhone, decimal discountAmount, decimal totalPaid, List<Dictionary<string, object>> items, bool bypassInventory, string createdOnIso, out string externalCode, out string error, string salespersonName)
        {
            externalCode = "";
            error = "";
            if (!IsConfigured)
            {
                error = "Chưa bật tích hợp Sapo.";
                return false;
            }
            if (items == null || items.Count == 0)
            {
                error = "Đơn hàng không có sản phẩm.";
                return false;
            }

            if (!_variantsLoadedOnce)
            {
                string mapErr;
                RefreshProductMap(null, null, out mapErr);
            }

            var lineItems = new List<object>();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                string sku = GetStr(it, "sku").Trim();
                string pName = GetStr(it, "name").Trim();
                if (string.IsNullOrEmpty(pName)) pName = sku;
                int qty = GetInt(it, "quantity", 1);
                if (qty <= 0) qty = 1;
                double price = GetDouble(it, "unit_price");
                if (price <= 0) price = GetDouble(it, "price");

                SapoVariantRef vRef = LookupVariant(sku);
                var line = new Dictionary<string, object>
                {
                    { "quantity", qty },
                    { "price", (long)Math.Round(Math.Max(0, price)) }
                };
                if (vRef != null && vRef.VariantId > 0)
                {
                    line["variant_id"] = vRef.VariantId;
                    if (!IsSapoWebDomain() && vRef.ProductId > 0) line["product_id"] = vRef.ProductId;
                }
                else
                {
                    line["sku"] = sku;
                    line[IsSapoWebDomain() ? "title" : "product_name"] = pName;
                }
                lineItems.Add(line);
            }

            var orderObj = new Dictionary<string, object>
            {
                { "note", "WMS POS: " + (orderCode ?? "") + (string.IsNullOrEmpty(salespersonName) ? "" : (" | NV: " + salespersonName)) }
            };

            if (IsSapoWebDomain())
            {
                orderObj["line_items"] = lineItems.ToArray();
                orderObj["financial_status"] = "paid";
                orderObj["fulfillment_status"] = "fulfilled";
                orderObj["inventory_behaviour"] = bypassInventory ? "bypass" : "decrement_ignoring_policy";
                orderObj["send_receipt"] = false;
                if (totalPaid > 0m)
                {
                    orderObj["transactions"] = new object[]
                    {
                        new Dictionary<string, object>
                        {
                            { "kind", "sale" },
                            { "status", "success" },
                            { "amount", (long)Math.Round(totalPaid) }
                        }
                    };
                }
                if (!string.IsNullOrEmpty(createdOnIso))
                {
                    orderObj["processed_on"] = createdOnIso;
                }
                if (LocationId > 0) orderObj["location_id"] = LocationId;
                if (discountAmount > 0m)
                {
                    orderObj["discount_codes"] = new object[]
                    {
                        new Dictionary<string, object>
                        {
                            { "code", "WMS" },
                            { "amount", (long)Math.Round(discountAmount) },
                            { "type", "fixed_amount" }
                        }
                    };
                }
            }
            else
            {
                orderObj["order_line_items"] = lineItems.ToArray();
                orderObj["status"] = "finalized";
                if (LocationId > 0) orderObj["location_id"] = LocationId;
                if (discountAmount > 0m)
                {
                    orderObj["order_discount_value"] = (long)Math.Round(discountAmount);
                    orderObj["order_discount_type"] = "value";
                }
            }

            long sapoCustId = 0;
            if (!string.IsNullOrEmpty(customerCode))
            {
                lock (_stateLock)
                {
                    _custCodeToSapoId.TryGetValue(customerCode.Trim(), out sapoCustId);
                }
            }
            if (sapoCustId > 0)
            {
                if (IsSapoWebDomain())
                {
                    orderObj["customer"] = new Dictionary<string, object> { { "id", sapoCustId } };
                }
                else
                {
                    orderObj["customer_id"] = sapoCustId;
                }
            }

            var payload = new Dictionary<string, object> { { "order", orderObj } };
            Dictionary<string, object> res;
            if (!ApiRequest("POST", "/admin/orders.json", payload, out res, out error))
            {
                return false;
            }

            var createdOrder = res != null && res.ContainsKey("order") ? res["order"] as Dictionary<string, object> : null;
            if (createdOrder != null)
            {
                string code = GetStr(createdOrder, "code").Trim();
                if (string.IsNullOrEmpty(code)) code = GetStr(createdOrder, "order_number").Trim();
                if (string.IsNullOrEmpty(code)) code = GetStr(createdOrder, "name").Trim();
                if (string.IsNullOrEmpty(code))
                {
                    long oid = GetLong(createdOrder, "id");
                    if (oid > 0) code = oid.ToString(CultureInfo.InvariantCulture);
                }
                externalCode = SalesChannelManager.SanitizeExternalOrderCode("SAPO", code);
            }
            return true;
        }

        private int PushLocalSalesOrdersToSapo()
        {
            int pushed = 0;
            try
            {
                var existingWmsCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int page = 1; page <= 10; page++)
                {
                    Dictionary<string, object> res;
                    string err;
                    if (!ApiRequest("GET", "/admin/orders.json?status=any&limit=50&page=" + page.ToString(CultureInfo.InvariantCulture), null, out res, out err))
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
                    if (code.StartsWith("SAPO-", StringComparison.OrdinalIgnoreCase)) continue;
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
                }
            }
            catch
            {
            }
            return pushed;
        }

        private bool SyncCouponsTwoWay(out int pushedCount, out int pulledCount, out string error)
        {
            pushedCount = 0;
            pulledCount = 0;
            error = "";
            if (!IsConfigured || !IsSapoWebDomain()) return true;

            var localCoupons = ApiClient.Instance.GetCoupons() ?? new List<Dictionary<string, object>>();
            var localCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < localCoupons.Count; i++)
            {
                string lc = GetStr(localCoupons[i], "code").Trim();
                if (!string.IsNullOrEmpty(lc)) localCodes.Add(lc);
            }

            var remoteCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int page = 1; page <= 10; page++)
            {
                Dictionary<string, object> res;
                string listErr;
                if (!ApiRequest("GET", "/admin/price_rules.json?limit=50&page=" + page.ToString(CultureInfo.InvariantCulture), null, out res, out listErr))
                {
                    error = listErr;
                    return false;
                }
                var rules = ExtractSubDictList(res, "price_rules");
                if (rules.Count == 0) break;

                for (int i = 0; i < rules.Count; i++)
                {
                    var r = rules[i];
                    long ruleId = GetLong(r, "id");
                    string titleCode = GetStr(r, "title").Trim().ToUpperInvariant();
                    string valType = GetStr(r, "value_type").Trim().ToLowerInvariant();
                    double val = Math.Abs(GetDouble(r, "value"));
                    double minOrder = 0;
                    if (r.ContainsKey("prerequisite_subtotal_range") && r["prerequisite_subtotal_range"] is Dictionary<string, object>)
                    {
                        minOrder = Math.Max(0, GetDouble((Dictionary<string, object>)r["prerequisite_subtotal_range"], "greater_than_or_equal_to"));
                    }
                    int usageLimit = Math.Max(0, GetInt(r, "usage_limit", 0));
                    string endsAt = GetStr(r, "ends_on").Trim();
                    if (string.IsNullOrEmpty(endsAt)) endsAt = GetStr(r, "ends_at").Trim();
                    string normEnds = "";
                    DateTime endDt;
                    if (!string.IsNullOrEmpty(endsAt) && DateTime.TryParse(endsAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out endDt))
                    {
                        normEnds = endDt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    }

                    var ruleCodes = new List<string>();
                    if (ruleId > 0)
                    {
                        Dictionary<string, object> dcRes;
                        string dcErr;
                        if (ApiRequest("GET", "/admin/price_rules/" + ruleId.ToString(CultureInfo.InvariantCulture) + "/discount_codes.json", null, out dcRes, out dcErr))
                        {
                            var dcs = ExtractSubDictList(dcRes, "discount_codes");
                            for (int d = 0; d < dcs.Count; d++)
                            {
                                string c = GetStr(dcs[d], "code").Trim().ToUpperInvariant();
                                if (!string.IsNullOrEmpty(c)) ruleCodes.Add(c);
                            }
                        }
                    }
                    if (ruleCodes.Count == 0 && !string.IsNullOrEmpty(titleCode))
                    {
                        ruleCodes.Add(titleCode);
                    }

                    for (int cIdx = 0; cIdx < ruleCodes.Count; cIdx++)
                    {
                        string code = ruleCodes[cIdx];
                        remoteCodes.Add(code);
                        if (localCodes.Contains(code)) continue;
                        if ((valType != "percentage" && valType != "fixed_amount") || val <= 0) continue;

                        var createPayload = new Dictionary<string, object>
                        {
                            { "code", code },
                            { "discount_type", valType == "percentage" ? "PERCENT" : "FIXED" },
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
                }

                if (rules.Count < 50) break;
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

                var ruleObj = new Dictionary<string, object>
                {
                    { "title", code },
                    { "target_type", "line_item" },
                    { "target_selection", "all" },
                    { "allocation_method", "across" },
                    { "value_type", dType == "PERCENT" ? "percentage" : "fixed_amount" },
                    { "value", (-Math.Abs(dVal)).ToString(CultureInfo.InvariantCulture) },
                    { "customer_selection", "all" },
                    { "starts_on", DateTime.UtcNow.AddMinutes(-5).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) }
                };
                if (minOrder > 0)
                {
                    ruleObj["prerequisite_subtotal_range"] = new Dictionary<string, object>
                    {
                        { "greater_than_or_equal_to", ((long)Math.Round(minOrder)).ToString(CultureInfo.InvariantCulture) }
                    };
                }
                if (usageLimit > 0) ruleObj["usage_limit"] = usageLimit;
                DateTime expDt;
                if (!string.IsNullOrEmpty(expStr) && DateTime.TryParse(expStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out expDt))
                {
                    ruleObj["ends_on"] = expDt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                }

                Dictionary<string, object> postRes;
                string postErr;
                if (ApiRequest("POST", "/admin/price_rules.json", new Dictionary<string, object> { { "price_rule", ruleObj } }, out postRes, out postErr))
                {
                    long createdRuleId = 0;
                    if (postRes != null && postRes.ContainsKey("price_rule") && postRes["price_rule"] is Dictionary<string, object>)
                    {
                        createdRuleId = GetLong((Dictionary<string, object>)postRes["price_rule"], "id");
                    }
                    if (createdRuleId > 0)
                    {
                        Dictionary<string, object> dcPostRes;
                        string dcPostErr;
                        ApiRequest(
                            "POST",
                            "/admin/price_rules/" + createdRuleId.ToString(CultureInfo.InvariantCulture) + "/discount_codes.json",
                            new Dictionary<string, object> { { "discount_code", new Dictionary<string, object> { { "code", code } } } },
                            out dcPostRes,
                            out dcPostErr);
                    }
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

        public void PushPurchaseOrderInBackground(string receiptCode, string supplierCode, string supplierName, string notes, List<Dictionary<string, object>> lines)
        {
            if (!IsConfigured || lines == null || lines.Count == 0) return;

            var linesCopy = new List<Dictionary<string, object>>();
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i] != null) linesCopy.Add(new Dictionary<string, object>(lines[i]));
            }
            if (linesCopy.Count == 0) return;

            string code = (receiptCode ?? "").Trim();
            string noteText = (notes ?? "").Trim();

            ThreadPool.QueueUserWorkItem((state) =>
            {
                try
                {
                    if (!_variantsLoadedOnce)
                    {
                        string mapErr;
                        RefreshProductMap(null, null, out mapErr);
                    }

                    long locId = LocationId;
                    if (locId <= 0)
                    {
                        List<ChannelBranchOption> locs;
                        string locErr;
                        if (TestConnection(out locs, out locErr) && locs != null && locs.Count > 0)
                        {
                            locId = locs[0].Id;
                        }
                    }

                    if (IsSapoWebDomain())
                    {
                        for (int i = 0; i < linesCopy.Count; i++)
                        {
                            var ln = linesCopy[i];
                            string sku = GetStr(ln, "sku").Trim();
                            int qty = GetInt(ln, "quantity", 0);
                            if (string.IsNullOrEmpty(sku) || qty <= 0) continue;
                            SapoVariantRef vRef = LookupVariant(sku);
                            if (vRef == null || vRef.VariantId <= 0) continue;
                            string varPath = "/admin/variants/" + vRef.VariantId.ToString(CultureInfo.InvariantCulture) + ".json";
                            Dictionary<string, object> curRes;
                            string curErr;
                            int curQty = 0;
                            if (ApiRequest("GET", varPath, null, out curRes, out curErr)
                                && curRes != null
                                && curRes.ContainsKey("variant")
                                && curRes["variant"] is Dictionary<string, object>)
                            {
                                curQty = Math.Max(0, GetInt((Dictionary<string, object>)curRes["variant"], "inventory_quantity", 0));
                            }
                            var putPayload = new Dictionary<string, object>
                            {
                                {
                                    "variant", new Dictionary<string, object>
                                    {
                                        { "id", vRef.VariantId },
                                        { "inventory_management", "bizweb" },
                                        { "inventory_quantity", curQty + qty }
                                    }
                                }
                            };
                            Dictionary<string, object> putRes;
                            string putErr;
                            if (!ApiRequest("PUT", varPath, putPayload, out putRes, out putErr))
                            {
                                SalesChannelManager.Instance.RaiseSyncWarning("Không cập nhật được tồn kho nhập " + sku + " lên Sapo: " + putErr);
                            }
                        }
                        return;
                    }

                    var poLines = new List<object>();
                    for (int i = 0; i < linesCopy.Count; i++)
                    {
                        var ln = linesCopy[i];
                        string sku = GetStr(ln, "sku").Trim();
                        int qty = GetInt(ln, "quantity", 0);
                        double price = GetDouble(ln, "cost_price");
                        if (string.IsNullOrEmpty(sku) || qty <= 0) continue;
                        SapoVariantRef vRef = LookupVariant(sku);
                        if (vRef == null || vRef.VariantId <= 0) continue;
                        var itemObj = new Dictionary<string, object>
                        {
                            { "product_id", vRef.ProductId },
                            { "variant_id", vRef.VariantId },
                            { "quantity", qty },
                            { "price", (long)Math.Round(Math.Max(0, price)) }
                        };
                        poLines.Add(itemObj);
                    }
                    if (poLines.Count == 0) return;

                    var poObj = new Dictionary<string, object>
                    {
                        { "status", "completed" },
                        { "note", string.IsNullOrEmpty(noteText) ? ("WMS PN: " + code) : ("WMS PN: " + code + " | " + noteText) },
                        { "line_items", poLines.ToArray() }
                    };
                    if (locId > 0) poObj["location_id"] = locId;

                    Dictionary<string, object> poRes;
                    string poErr;
                    if (!ApiRequest("POST", "/admin/purchase_orders.json", new Dictionary<string, object> { { "purchase_order", poObj } }, out poRes, out poErr))
                    {
                        SalesChannelManager.Instance.RaiseSyncWarning("Không đẩy được phiếu nhập " + code + " lên Sapo: " + poErr);
                    }
                }
                catch
                {
                }
            });
        }

        private void PushVariantStockToSapo(SapoVariantRef vRef, long locId, int targetStock, int currentRemoteStock)
        {
            if (vRef == null || vRef.VariantId <= 0) return;
            int safeTarget = Math.Max(0, targetStock);
            int delta = safeTarget - Math.Max(0, currentRemoteStock);
            if (delta == 0) return;

            if (IsSapoWebDomain())
            {
                var varPayload = new Dictionary<string, object>
                {
                    {
                        "variant", new Dictionary<string, object>
                        {
                            { "id", vRef.VariantId },
                            { "inventory_management", "bizweb" },
                            { "inventory_quantity", safeTarget }
                        }
                    }
                };
                Dictionary<string, object> vRes;
                string vErr;
                ApiRequest("PUT", "/admin/variants/" + vRef.VariantId.ToString(CultureInfo.InvariantCulture) + ".json", varPayload, out vRes, out vErr);
                return;
            }

            if (delta > 0)
            {
                var poObj = new Dictionary<string, object>
                {
                    { "status", "completed" },
                    { "note", "WMS đồng bộ tồn kho" },
                    {
                        "line_items", new object[]
                        {
                            new Dictionary<string, object>
                            {
                                { "product_id", vRef.ProductId },
                                { "variant_id", vRef.VariantId },
                                { "quantity", delta },
                                { "price", 0 }
                            }
                        }
                    }
                };
                if (locId > 0) poObj["location_id"] = locId;
                Dictionary<string, object> poRes;
                string poErr;
                ApiRequest("POST", "/admin/purchase_orders.json", new Dictionary<string, object> { { "purchase_order", poObj } }, out poRes, out poErr);
            }
        }

        private SapoVariantRef LookupVariant(string sku)
        {
            if (string.IsNullOrEmpty(sku)) return null;
            lock (_stateLock)
            {
                SapoVariantRef v;
                return _skuVariantMap.TryGetValue(sku, out v) ? v : null;
            }
        }

        private void CacheCreatedProductVariant(Dictionary<string, object> postRes, string sku)
        {
            if (postRes == null || !postRes.ContainsKey("product")) return;
            var prod = postRes["product"] as Dictionary<string, object>;
            if (prod == null) return;
            long pid = GetLong(prod, "id");
            var variants = ExtractSubDictList(prod, "variants");
            if (pid > 0 && variants.Count > 0)
            {
                long vid = GetLong(variants[0], "id");
                long iid = GetLong(variants[0], "inventory_item_id");
                if (vid > 0)
                {
                    lock (_stateLock)
                    {
                        _skuVariantMap[sku] = new SapoVariantRef { ProductId = pid, VariantId = vid, InventoryItemId = iid };
                    }
                }
            }
        }

        private void CacheCreatedCustomerId(Dictionary<string, object> postRes, string code)
        {
            if (postRes == null || !postRes.ContainsKey("customer")) return;
            var cust = postRes["customer"] as Dictionary<string, object>;
            if (cust == null) return;
            long cid = GetLong(cust, "id");
            if (cid > 0)
            {
                lock (_stateLock)
                {
                    _custCodeToSapoId[code] = cid;
                }
            }
        }

        private Dictionary<string, object> BuildCreateCustomerPayload(string code, string name, string phone, string address, string notes)
        {
            string fullNote = string.IsNullOrEmpty(notes) ? ("WMS:" + code) : ("WMS:" + code + " | " + notes);
            if (IsSapoWebDomain())
            {
                var c = new Dictionary<string, object>
                {
                    { "first_name", name },
                    { "note", fullNote }
                };
                if (!string.IsNullOrEmpty(phone)) c["phone"] = phone;
                if (!string.IsNullOrEmpty(address))
                {
                    c["addresses"] = new object[] { new Dictionary<string, object> { { "address1", address } } };
                }
                return new Dictionary<string, object> { { "customer", c } };
            }

            var posC = new Dictionary<string, object>
            {
                { "code", code },
                { "name", name },
                { "description", fullNote }
            };
            if (!string.IsNullOrEmpty(phone)) posC["phone_number"] = phone;
            if (!string.IsNullOrEmpty(address))
            {
                posC["addresses"] = new object[] { new Dictionary<string, object> { { "address1", address } } };
            }
            return new Dictionary<string, object> { { "customer", posC } };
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

        private static string BuildCustomerName(Dictionary<string, object> c)
        {
            if (c == null) return "";
            string n = GetStr(c, "name").Trim();
            if (!string.IsNullOrEmpty(n)) return n;
            string combined = (GetStr(c, "first_name").Trim() + " " + GetStr(c, "last_name").Trim()).Trim();
            if (!string.IsNullOrEmpty(combined)) return combined;
            return GetStr(c, "full_name").Trim();
        }

        private static string ExtractCustomerAddress(Dictionary<string, object> c)
        {
            var addrs = ExtractSubDictList(c, "addresses");
            if (addrs.Count > 0)
            {
                string a1 = GetStr(addrs[0], "address1").Trim();
                if (!string.IsNullOrEmpty(a1)) return a1;
            }
            return GetStr(c, "address").Trim();
        }

        private static string ExtractProductImage(Dictionary<string, object> p)
        {
            if (p != null && p.ContainsKey("image") && p["image"] is Dictionary<string, object>)
            {
                string s = GetStr((Dictionary<string, object>)p["image"], "src").Trim();
                if (string.IsNullOrEmpty(s)) s = GetStr((Dictionary<string, object>)p["image"], "full_path").Trim();
                if (!string.IsNullOrEmpty(s)) return s;
            }
            var imgs = ExtractSubDictList(p, "images");
            if (imgs.Count > 0)
            {
                string s = GetStr(imgs[0], "full_path").Trim();
                if (string.IsNullOrEmpty(s)) s = GetStr(imgs[0], "src").Trim();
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
                                return (string)parsed["errors"];
                            }
                            return _serializer.Serialize(parsed["errors"]);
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

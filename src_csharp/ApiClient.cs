using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Web.Script.Serialization;

namespace WmsNative
{
    public class ApiClient
    {
        private static ApiClient _instance;
        private static readonly object _lock = new object();

        static ApiClient()
        {
            ServicePointManager.DefaultConnectionLimit = 64;
            ServicePointManager.Expect100Continue = false;
        }

        internal static void EnsureTls12()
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

        public static ApiClient Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                        {
                            _instance = new ApiClient();
                        }
                    }
                }
                return _instance;
            }
        }

        private string _baseUrl = GetDefaultLanBaseUrl();
        private JavaScriptSerializer _serializer
        {
            get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
        }

        public static string GetLocalLanIp()
        {
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    socket.Connect("8.8.8.8", 65530);
                    var endPoint = socket.LocalEndPoint as IPEndPoint;
                    if (endPoint != null)
                    {
                        string ip = endPoint.Address.ToString();
                        if (!string.IsNullOrEmpty(ip) && !ip.StartsWith("127.") && !ip.StartsWith("169.254."))
                        {
                            return ip;
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                var nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    var nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback || nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var props = nic.GetIPProperties();
                    for (int j = 0; j < props.UnicastAddresses.Count; j++)
                    {
                        var addr = props.UnicastAddresses[j].Address;
                        if (addr.AddressFamily == AddressFamily.InterNetwork)
                        {
                            string ip = addr.ToString();
                            if (!ip.StartsWith("127.") && !ip.StartsWith("169.254."))
                            {
                                return ip;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return "127.0.0.1";
        }

        public static string GetDefaultLanBaseUrl()
        {
            return "http://" + GetLocalLanIp() + ":3000/api/v1";
        }

        public string BaseUrl
        {
            get { return _baseUrl; }
            set
            {
                _baseUrl = value.Trim().TrimEnd('/');
                if (!_baseUrl.EndsWith("/api/v1"))
                {
                    _baseUrl += "/api/v1";
                }
            }
        }

        private string _localEndpointKey;
        private bool _localEndpointValue;
        private int _localEndpointTick;
        private readonly object _localEndpointLock = new object();

        public bool IsLocalEndpoint()
        {
            string url = _baseUrl;
            lock (_localEndpointLock)
            {
                if (_localEndpointKey == url && unchecked(Environment.TickCount - _localEndpointTick) < 30000)
                {
                    return _localEndpointValue;
                }
            }
            bool value = ComputeIsLocalEndpoint(url);
            lock (_localEndpointLock)
            {
                _localEndpointKey = url;
                _localEndpointValue = value;
                _localEndpointTick = Environment.TickCount;
            }
            return value;
        }

        private static bool ComputeIsLocalEndpoint(string baseUrl)
        {
            if (string.IsNullOrEmpty(baseUrl)) return true;
            try
            {
                var uri = new Uri(baseUrl);
                if (uri.Port != 3000) return false;
                string host = uri.Host;
                if (string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(host, "::1", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                if (string.Equals(host, GetLocalLanIp(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                var localAddrs = Dns.GetHostAddresses(Dns.GetHostName());
                for (int i = 0; i < localAddrs.Length; i++)
                {
                    if (string.Equals(localAddrs[i].ToString(), host, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private string Request(string method, string endpoint, object body = null)
        {
            return Request(method, endpoint, body, 3000);
        }

        private string Request(string method, string endpoint, object body, int timeoutMs)
        {
            try
            {
                string bodyJson = (body != null && (method == "POST" || method == "PUT")) ? _serializer.Serialize(body) : "";
                if (IsLocalEndpoint())
                {
                    return LocalDatabase.HandleApiRequest(method, endpoint, bodyJson);
                }

                var url = _baseUrl + endpoint;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.Timeout = timeoutMs > 0 ? timeoutMs : 3000;
                req.ReadWriteTimeout = timeoutMs > 0 ? timeoutMs : 3000;
                req.KeepAlive = false;
                req.ContentType = "application/json";
                req.Accept = "application/json";

                if (!string.IsNullOrEmpty(bodyJson) && (method == "POST" || method == "PUT"))
                {
                    var bytes = Encoding.UTF8.GetBytes(bodyJson);
                    req.ContentLength = bytes.Length;
                    using (var stream = req.GetRequestStream())
                    {
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }

                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (Exception ex)
            {
                RfidManager.LogToFile("[API REQ EX] " + method + " " + endpoint + ": " + ex.Message);
                return null;
            }
        }

        public bool Ping()
        {
            if (IsLocalEndpoint())
            {
                LocalDatabase.EnsureInitialized();
                return true;
            }
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(_baseUrl + "/health");
                req.Method = "GET";
                req.Timeout = 1500;
                req.ReadWriteTimeout = 1500;
                req.KeepAlive = false;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    return resp.StatusCode == HttpStatusCode.OK;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool TestServerConnection(string targetUrl, out string message)
        {
            message = "";
            string clean = (targetUrl ?? "").Trim().TrimEnd('/');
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

        public List<Dictionary<string, object>> GetItems()
        {
            var res = Request("GET", "/items");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public List<Dictionary<string, object>> GetAssets()
        {
            var res = Request("GET", "/assets");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public List<Dictionary<string, object>> GetSuppliers()
        {
            var res = Request("GET", "/suppliers");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public bool CreateSupplier(string code, string name, string phone, string address)
        {
            var payload = new Dictionary<string, object>
            {
                { "code", code },
                { "name", name },
                { "phone", phone },
                { "address", address }
            };
            var res = Request("POST", "/suppliers", payload);
            return !string.IsNullOrEmpty(res);
        }

        public List<Dictionary<string, object>> GetInboundOrders()
        {
            var res = Request("GET", "/inbound-orders");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public bool CreateInboundOrder(string code, string supplierId, string supplierName, string notes, List<Dictionary<string, object>> items, out string poCode, out int totalRequired, out string error)
        {
            poCode = null;
            totalRequired = 0;
            var payload = new Dictionary<string, object>
            {
                { "code", code ?? "" },
                { "supplier_id", supplierId ?? "" },
                { "supplier_name", supplierName ?? "" },
                { "notes", notes ?? "" },
                { "items", items ?? new List<Dictionary<string, object>>() }
            };
            var res = Request("POST", "/inbound-orders", payload);
            Dictionary<string, object> data;
            if (!TryParseSuccess(res, out data, out error)) return false;
            if (data != null)
            {
                if (data.ContainsKey("code") && data["code"] != null) poCode = Convert.ToString(data["code"]);
                if (data.ContainsKey("total_required") && data["total_required"] != null) int.TryParse(Convert.ToString(data["total_required"]), out totalRequired);
            }
            return true;
        }

        public bool DeleteInboundOrder(string id, out string error)
        {
            var res = Request("DELETE", "/inbound-orders/" + Uri.EscapeDataString(id));
            Dictionary<string, object> data;
            return TryParseSuccess(res, out data, out error);
        }

        public List<Dictionary<string, object>> GetInboundReceipts()
        {
            var res = Request("GET", "/inbound-receipts");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public bool CreateInboundReceipt(string code, string supplierId, string supplierName, string notes, string warehouseId, List<Dictionary<string, object>> lines, out string receiptCode, out int totalItems, out string error)
        {
            receiptCode = null;
            totalItems = 0;
            var payload = new Dictionary<string, object>
            {
                { "code", code ?? "" },
                { "supplier_id", supplierId ?? "" },
                { "supplier_name", supplierName ?? "" },
                { "notes", notes ?? "" },
                { "warehouse_id", warehouseId ?? "" },
                { "lines", lines ?? new List<Dictionary<string, object>>() }
            };
            var res = Request("POST", "/inbound-receipts", payload);
            Dictionary<string, object> data;
            if (!TryParseSuccess(res, out data, out error)) return false;
            if (data != null)
            {
                if (data.ContainsKey("code") && data["code"] != null) receiptCode = Convert.ToString(data["code"]);
                if (data.ContainsKey("total_items") && data["total_items"] != null) int.TryParse(Convert.ToString(data["total_items"]), out totalItems);
            }
            return true;
        }

        public bool DeleteInboundReceipt(string id, out string error)
        {
            var res = Request("DELETE", "/inbound-receipts/" + Uri.EscapeDataString(id));
            Dictionary<string, object> data;
            return TryParseSuccess(res, out data, out error);
        }

        public List<Dictionary<string, object>> GetCustomers()
        {
            var res = Request("GET", "/customers");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public bool CreateCustomer(string code, string name, string phone, string address, string notes, out string id, out string error)
        {
            id = null;
            var payload = new Dictionary<string, object>
            {
                { "code", code },
                { "name", name },
                { "phone", phone },
                { "address", address },
                { "notes", notes }
            };
            var res = Request("POST", "/customers", payload);
            Dictionary<string, object> data;
            if (!TryParseSuccess(res, out data, out error)) return false;
            if (data != null && data.ContainsKey("id") && data["id"] != null) id = Convert.ToString(data["id"]);
            var ch = SalesChannelManager.Instance.ActiveClient;
            if (ch != null) ch.PushCustomerInBackground(code, name, phone, address, notes);
            return true;
        }

        public bool UpdateCustomer(string id, string code, string name, string phone, string address, string notes, out string error)
        {
            var payload = new Dictionary<string, object>
            {
                { "code", code },
                { "name", name },
                { "phone", phone },
                { "address", address },
                { "notes", notes }
            };
            var res = Request("PUT", "/customers/" + Uri.EscapeDataString(id), payload);
            Dictionary<string, object> data;
            if (!TryParseSuccess(res, out data, out error)) return false;
            var ch = SalesChannelManager.Instance.ActiveClient;
            if (ch != null) ch.PushCustomerInBackground(code, name, phone, address, notes);
            return true;
        }

        public bool DeleteCustomer(string id, out string error)
        {
            var res = Request("DELETE", "/customers/" + Uri.EscapeDataString(id));
            Dictionary<string, object> data;
            return TryParseSuccess(res, out data, out error);
        }

        public List<Dictionary<string, object>> GetCoupons()
        {
            var res = Request("GET", "/coupons");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public bool CreateCoupon(Dictionary<string, object> payload, out string id, out string error)
        {
            id = null;
            var res = Request("POST", "/coupons", payload);
            Dictionary<string, object> data;
            if (!TryParseSuccess(res, out data, out error)) return false;
            if (data != null && data.ContainsKey("id") && data["id"] != null) id = Convert.ToString(data["id"]);
            return true;
        }

        public bool UpdateCoupon(string id, Dictionary<string, object> payload, out string error)
        {
            var res = Request("PUT", "/coupons/" + Uri.EscapeDataString(id), payload);
            Dictionary<string, object> data;
            return TryParseSuccess(res, out data, out error);
        }

        public bool DeleteCoupon(string id, out string error)
        {
            var res = Request("DELETE", "/coupons/" + Uri.EscapeDataString(id));
            Dictionary<string, object> data;
            return TryParseSuccess(res, out data, out error);
        }

        public bool ValidateCoupon(string code, List<Dictionary<string, object>> items, out Dictionary<string, object> result, out string error)
        {
            return ValidateCoupon(code, items, "", out result, out error);
        }

        public bool ValidateCoupon(string code, List<Dictionary<string, object>> items, string customerId, out Dictionary<string, object> result, out string error)
        {
            result = null;
            error = null;
            var payload = new Dictionary<string, object>
            {
                { "code", code },
                { "items", items ?? new List<Dictionary<string, object>>() },
                { "customer_id", customerId ?? "" }
            };
            var res = Request("POST", "/coupons/validate", payload);
            result = ParseDict(res);
            if (result == null)
            {
                error = "Không thể kiểm tra mã coupon.";
                return false;
            }
            bool valid = result.ContainsKey("valid") && result["valid"] is bool && (bool)result["valid"];
            if (!valid)
            {
                error = (result.ContainsKey("error") && result["error"] != null) ? Convert.ToString(result["error"]) : "Mã coupon không hợp lệ.";
                return false;
            }
            return true;
        }

        public bool FindBestCoupon(List<Dictionary<string, object>> items, string customerId, out Dictionary<string, object> result)
        {
            result = null;
            var payload = new Dictionary<string, object>
            {
                { "items", items ?? new List<Dictionary<string, object>>() },
                { "customer_id", customerId ?? "" }
            };
            var res = Request("POST", "/coupons/best", payload);
            result = ParseDict(res);
            if (result == null) return false;
            return result.ContainsKey("found") && result["found"] is bool && (bool)result["found"];
        }

        public bool CreateItem(string sku, string barcode, string name, decimal retailPrice, string unit = "Cái", string imageUrl = "")
        {
            var payload = new Dictionary<string, object>
            {
                { "sku", sku },
                { "barcode", string.IsNullOrEmpty(barcode) ? sku : barcode },
                { "name", name },
                { "retail_price", retailPrice },
                { "unit", string.IsNullOrEmpty(unit) ? "Cái" : unit },
                { "image_url", imageUrl ?? "" }
            };
            var res = Request("POST", "/items", payload);
            bool ok = !string.IsNullOrEmpty(res);
            if (ok)
            {
                var ch = SalesChannelManager.Instance.ActiveClient;
                if (ch != null) ch.PushProductInBackground(sku, barcode, name, (double)retailPrice, 0, unit, imageUrl);
            }
            return ok;
        }

        public bool BatchCreateItems(List<Dictionary<string, object>> items)
        {
            int count;
            string error;
            return BatchCreateItems(items, out count, out error);
        }

        public bool BatchCreateItems(List<Dictionary<string, object>> items, out int insertedCount, out string error)
        {
            insertedCount = 0;
            error = "";
            var res = Request("POST", "/items/batch", items, 15000);
            if (string.IsNullOrEmpty(res))
            {
                error = "Không nhận được phản hồi từ máy chủ (" + _baseUrl + ").";
                return false;
            }
            try
            {
                var parsed = _serializer.DeserializeObject(res) as Dictionary<string, object>;
                if (parsed != null)
                {
                    if (parsed.ContainsKey("success") && parsed["success"] is bool && !(bool)parsed["success"])
                    {
                        error = parsed.ContainsKey("error") && parsed["error"] != null
                            ? parsed["error"].ToString()
                            : "Máy chủ từ chối lưu danh sách sản phẩm.";
                        return false;
                    }
                    if (parsed.ContainsKey("count") && parsed["count"] != null)
                    {
                        insertedCount = Convert.ToInt32(parsed["count"], CultureInfo.InvariantCulture);
                        if (insertedCount <= 0 && items != null && items.Count > 0)
                        {
                            error = "Máy chủ xử lý xong nhưng không lưu được sản phẩm nào (count=0).";
                            return false;
                        }
                    }
                    else
                    {
                        insertedCount = items != null ? items.Count : 0;
                    }
                }
                else
                {
                    insertedCount = items != null ? items.Count : 0;
                }
            }
            catch
            {
                insertedCount = items != null ? items.Count : 0;
            }

            if (items != null && items.Count > 0)
            {
                SalesChannelManager.Instance.PollBackgroundSync(true, IsLocalEndpoint());
            }
            return true;
        }

        public bool UpdateItem(string id, string sku, string barcode, string name, decimal retailPrice, string unit = "Cái", string imageUrl = "")
        {
            var payload = new Dictionary<string, object>
            {
                { "sku", sku },
                { "barcode", string.IsNullOrEmpty(barcode) ? sku : barcode },
                { "name", name },
                { "retail_price", retailPrice },
                { "unit", string.IsNullOrEmpty(unit) ? "Cái" : unit },
                { "image_url", imageUrl ?? "" }
            };
            var res = Request("PUT", "/items/" + id, payload);
            bool ok = !string.IsNullOrEmpty(res);
            if (ok)
            {
                var ch = SalesChannelManager.Instance.ActiveClient;
                if (ch != null) ch.PushProductInBackground(sku, barcode, name, (double)retailPrice, 0, unit, imageUrl);
            }
            return ok;
        }

        public bool DeleteItem(string id)
        {
            var res = Request("DELETE", "/items/" + id);
            return !string.IsNullOrEmpty(res);
        }

        public List<Dictionary<string, object>> GetWarehouses()
        {
            var res = Request("GET", "/warehouses");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public List<Dictionary<string, object>> GetBins(string warehouseId = null)
        {
            var endpoint = string.IsNullOrEmpty(warehouseId) ? "/bins" : "/bins?warehouse_id=" + warehouseId;
            var res = Request("GET", endpoint);
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public bool CreateBin(string warehouseId, string code, string name, string rackId = null)
        {
            var payload = new Dictionary<string, object>
            {
                { "warehouse_id", warehouseId },
                { "rack_id", rackId },
                { "code", code },
                { "name", string.IsNullOrEmpty(name) ? code : name }
            };
            var res = Request("POST", "/bins", payload);
            return !string.IsNullOrEmpty(res);
        }

        public bool BatchCreateAssets(List<Dictionary<string, object>> assets)
        {
            var res = Request("POST", "/assets/batch", assets);
            return !string.IsNullOrEmpty(res);
        }

        public List<Dictionary<string, object>> GetBalances()
        {
            var res = Request("GET", "/inventory-balances");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public List<Dictionary<string, object>> GetInventoryTrend(string warehouseId = null, string mode = "7d")
        {
            var endpoint = "/reports/inventory-trend?mode=" + Uri.EscapeDataString(mode ?? "7d");
            if (!string.IsNullOrEmpty(warehouseId))
            {
                endpoint += "&warehouse_id=" + Uri.EscapeDataString(warehouseId);
            }
            var res = Request("GET", endpoint);
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public List<Dictionary<string, object>> GetGdns()
        {
            var res = Request("GET", "/goods-deliveries");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public bool CreateGdn(string code, string customerId, string customer, string reason, string deliveryMode, List<Dictionary<string, object>> items, out string error)
        {
            var payload = new Dictionary<string, object>
            {
                { "code", code },
                { "customer_id", customerId },
                { "customer", customer },
                { "reason", reason },
                { "delivery_mode", deliveryMode ?? "COUNT" },
                { "items", items ?? new List<Dictionary<string, object>>() }
            };
            var res = Request("POST", "/goods-deliveries", payload);
            Dictionary<string, object> data;
            return TryParseSuccess(res, out data, out error);
        }

        public bool CreateGdn(string code, string customerId, string customer, string reason, string itemId, int quantity)
        {
            var mode = string.IsNullOrEmpty(itemId) ? "COUNT" : "VERIFY";
            var items = new List<Dictionary<string, object>>();
            if (!string.IsNullOrEmpty(itemId))
            {
                items.Add(new Dictionary<string, object> { { "item_id", itemId }, { "quantity", quantity } });
            }
            string err;
            return CreateGdn(code, customerId, customer, reason, mode, items, out err);
        }

        public bool CreateGdn(string code, string customerId, string customer, string reason)
        {
            string err;
            return CreateGdn(code, customerId, customer, reason, "COUNT", null, out err);
        }

        public bool CreateGdn(string code, string customer, string reason, string itemId, int quantity)
        {
            return CreateGdn(code, null, customer, reason, itemId, quantity);
        }

        public bool CreateGdn(string code, string customer, string itemId, int quantity)
        {
            return CreateGdn(code, null, customer, "Xuất điều chuyển", itemId, quantity);
        }

        public bool DispatchGdn(string gdnId, List<string> scannedEpcs, List<Dictionary<string, object>> scannedItems, out string error)
        {
            var payload = new Dictionary<string, object>
            {
                { "scannedEpcs", scannedEpcs }
            };
            if (scannedItems != null && scannedItems.Count > 0)
            {
                payload["scannedItems"] = scannedItems;
            }
            var res = Request("POST", "/goods-deliveries/" + gdnId + "/dispatch", payload);
            Dictionary<string, object> data;
            return TryParseSuccess(res, out data, out error);
        }

        public bool DispatchGdn(string gdnId, List<string> scannedEpcs, out string error)
        {
            return DispatchGdn(gdnId, scannedEpcs, null, out error);
        }

        public bool DispatchGdn(string gdnId, List<string> scannedEpcs)
        {
            string err;
            return DispatchGdn(gdnId, scannedEpcs, out err);
        }

        public bool DeleteGdn(string gdnId)
        {
            var res = Request("DELETE", "/goods-deliveries/" + gdnId);
            return !string.IsNullOrEmpty(res);
        }

        public bool HasAnyAccount()
        {
            var res = Request("GET", "/accounts/has-any");
            var dict = ParseDict(res);
            if (dict == null || !dict.ContainsKey("has_accounts")) return false;
            return dict["has_accounts"] is bool && (bool)dict["has_accounts"];
        }

        public bool SetupInitialAdmin(string username, string fullName, string password, out Dictionary<string, object> account, out string error)
        {
            account = null;
            var payload = new Dictionary<string, object>
            {
                { "username", username ?? "" },
                { "full_name", fullName ?? "" },
                { "password", password ?? "" }
            };
            var res = Request("POST", "/accounts/setup-admin", payload);
            Dictionary<string, object> data;
            if (!TryParseSuccess(res, out data, out error)) return false;
            if (data != null && data.ContainsKey("account")) account = data["account"] as Dictionary<string, object>;
            return account != null;
        }

        public bool LoginAccount(string username, string password, out Dictionary<string, object> account, out string error)
        {
            account = null;
            var payload = new Dictionary<string, object>
            {
                { "username", username ?? "" },
                { "password", password ?? "" }
            };
            var res = Request("POST", "/accounts/login", payload);
            Dictionary<string, object> data;
            if (!TryParseSuccess(res, out data, out error)) return false;
            if (data != null && data.ContainsKey("account")) account = data["account"] as Dictionary<string, object>;
            return account != null;
        }

        public List<Dictionary<string, object>> GetAccounts()
        {
            var res = Request("GET", "/accounts");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public bool CreateAccount(string username, string fullName, string role, string password, int isActive, out string id, out string error)
        {
            id = null;
            var payload = new Dictionary<string, object>
            {
                { "username", username ?? "" },
                { "full_name", fullName ?? "" },
                { "role", role ?? "STAFF" },
                { "password", password ?? "" },
                { "is_active", isActive }
            };
            var res = Request("POST", "/accounts", payload);
            Dictionary<string, object> data;
            if (!TryParseSuccess(res, out data, out error)) return false;
            if (data != null && data.ContainsKey("id") && data["id"] != null) id = Convert.ToString(data["id"]);
            return true;
        }

        public bool UpdateAccount(string id, string fullName, string role, int isActive, string newPassword, out string error)
        {
            var payload = new Dictionary<string, object>
            {
                { "full_name", fullName ?? "" },
                { "role", role ?? "STAFF" },
                { "is_active", isActive },
                { "password", newPassword ?? "" }
            };
            var res = Request("PUT", "/accounts/" + Uri.EscapeDataString(id), payload);
            Dictionary<string, object> data;
            return TryParseSuccess(res, out data, out error);
        }

        public bool DeleteAccount(string id, out string error)
        {
            var res = Request("DELETE", "/accounts/" + Uri.EscapeDataString(id));
            Dictionary<string, object> data;
            return TryParseSuccess(res, out data, out error);
        }

        public List<Dictionary<string, object>> GetSalesReturns()
        {
            var res = Request("GET", "/sales-returns");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public bool PosCheckout(List<Dictionary<string, object>> items, decimal totalAmount, string customerId, string customerName, string couponCode, string accountId, string salespersonName, out Dictionary<string, object> result, out string error)
        {
            var payload = new Dictionary<string, object>
            {
                { "items", items },
                { "total_amount", totalAmount },
                { "customer_id", customerId ?? "" },
                { "customer_name", customerName ?? "Khách lẻ" },
                { "coupon_code", couponCode ?? "" },
                { "account_id", accountId ?? "" },
                { "salesperson_name", salespersonName ?? "" },
                { "vat_percent", AppConfig.VatRate },
                { "payment_method", "CASH" }
            };
            var res = Request("POST", "/pos/checkout", payload);
            return TryParseSuccess(res, out result, out error);
        }

        public bool PosCheckout(List<Dictionary<string, object>> items, decimal totalAmount, string customerId, string customerName, string couponCode, out Dictionary<string, object> result, out string error)
        {
            return PosCheckout(items, totalAmount, customerId, customerName, couponCode, null, null, out result, out error);
        }

        public bool PosCheckout(List<Dictionary<string, object>> items, decimal totalAmount)
        {
            Dictionary<string, object> result;
            string err;
            return PosCheckout(items, totalAmount, null, "Khách lẻ", null, null, null, out result, out err);
        }

        public bool PosReturn(List<Dictionary<string, object>> items, decimal totalAmount, string reason, string accountId, string salespersonName, out Dictionary<string, object> result, out string error)
        {
            var payload = new Dictionary<string, object>
            {
                { "items", items },
                { "total_amount", totalAmount },
                { "reason", reason ?? "" },
                { "account_id", accountId ?? "" },
                { "salesperson_name", salespersonName ?? "" }
            };
            var res = Request("POST", "/pos/return", payload);
            return TryParseSuccess(res, out result, out error);
        }

        public bool PosReturn(List<Dictionary<string, object>> items, decimal totalAmount)
        {
            Dictionary<string, object> result;
            string err;
            return PosReturn(items, totalAmount, "Khách trả hàng", null, null, out result, out err);
        }

        public List<Dictionary<string, object>> GetSalesOrders(string startDate = null, string endDate = null)
        {
            string url = "/sales-orders";
            if (!string.IsNullOrEmpty(startDate) && !string.IsNullOrEmpty(endDate))
            {
                url += "?start_date=" + startDate + "&end_date=" + endDate;
            }
            else if (!string.IsNullOrEmpty(startDate))
            {
                url += "?start_date=" + startDate;
            }
            var res = Request("GET", url);
            return ExtractList(res);
        }

        public List<Dictionary<string, object>> GetStocktakes()
        {
            var res = Request("GET", "/stocktakes");
            if (string.IsNullOrEmpty(res)) return new List<Dictionary<string, object>>();
            return ExtractList(res);
        }

        public Dictionary<string, object> GetStocktake(string id)
        {
            var res = Request("GET", "/stocktakes/" + Uri.EscapeDataString(id));
            if (string.IsNullOrEmpty(res)) return null;
            try
            {
                var root = _serializer.DeserializeObject(res) as Dictionary<string, object>;
                if (root != null && root.ContainsKey("data")) return root["data"] as Dictionary<string, object>;
            }
            catch
            {
            }
            return null;
        }

        public bool DeleteStocktake(string id)
        {
            var res = Request("DELETE", "/stocktakes/" + Uri.EscapeDataString(id));
            return !string.IsNullOrEmpty(res);
        }

        public List<Dictionary<string, object>> GetItemsForSync()
        {
            return IsLocalEndpoint() ? LocalDatabase.GetAllItemsForSync() : GetItems();
        }

        public List<Dictionary<string, object>> GetCustomersForSync()
        {
            return IsLocalEndpoint() ? LocalDatabase.GetAllCustomersForSync() : GetCustomers();
        }

        public void SyncItemsBatchFromChannel(List<Dictionary<string, object>> items)
        {
            if (items == null || items.Count == 0) return;
            if (IsLocalEndpoint())
            {
                LocalDatabase.UpsertSyncedItemsBatch(items);
                return;
            }
            const int batchSize = 250;
            for (int offset = 0; offset < items.Count; offset += batchSize)
            {
                int take = Math.Min(batchSize, items.Count - offset);
                var chunk = new List<Dictionary<string, object>>(take);
                for (int i = 0; i < take; i++)
                {
                    var src = items[offset + i];
                    if (src == null) continue;
                    string sku = SyncStr(src, "sku").Trim();
                    string name = SyncStr(src, "name").Trim();
                    if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name)) continue;
                    string barcode = SyncStr(src, "barcode").Trim();
                    string unit = SyncStr(src, "unit").Trim();
                    string imageUrl = SyncStr(src, "image_url").Trim();
                    double retailPrice = SyncDbl(src, "retail_price", SyncDbl(src, "selling_price", 0));
                    double costPrice = SyncDbl(src, "cost_price", 0);
                    var entry = new Dictionary<string, object>
                    {
                        { "sku", sku },
                        { "barcode", string.IsNullOrEmpty(barcode) ? sku : barcode },
                        { "name", name },
                        { "unit", string.IsNullOrEmpty(unit) ? "Cái" : unit },
                        { "retail_price", retailPrice },
                        { "cost_price", costPrice },
                        { "image_url", imageUrl }
                    };
                    if (src.ContainsKey("channel_stock") && src["channel_stock"] != null)
                    {
                        entry["channel_stock"] = src["channel_stock"];
                    }
                    chunk.Add(entry);
                }
                if (chunk.Count > 0)
                {
                    Request("POST", "/items/batch", chunk);
                }
            }
        }

        public void SyncCustomersBatchFromChannel(List<Dictionary<string, object>> customers)
        {
            if (customers == null || customers.Count == 0) return;
            if (IsLocalEndpoint())
            {
                LocalDatabase.UpsertSyncedCustomersBatch(customers);
                return;
            }
            var existingList = GetCustomers();
            var byCode = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < existingList.Count; i++)
            {
                string c = SyncStr(existingList[i], "code").Trim().ToUpperInvariant();
                if (!string.IsNullOrEmpty(c) && !byCode.ContainsKey(c))
                {
                    byCode[c] = existingList[i];
                }
            }
            for (int i = 0; i < customers.Count; i++)
            {
                var c = customers[i];
                if (c == null) continue;
                string code = SyncStr(c, "code").Trim().ToUpperInvariant();
                string name = SyncStr(c, "name").Trim();
                if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) continue;
                string phone = SyncStr(c, "phone").Trim();
                string address = SyncStr(c, "address").Trim();
                string notes = SyncStr(c, "notes").Trim();

                Dictionary<string, object> ex;
                if (byCode.TryGetValue(code, out ex))
                {
                    string exName = SyncStr(ex, "name").Trim();
                    string exPhone = SyncStr(ex, "phone").Trim();
                    string exAddress = SyncStr(ex, "address").Trim();
                    string exNotes = SyncStr(ex, "notes").Trim();
                    string finalPhone = !string.IsNullOrEmpty(phone) ? phone : exPhone;
                    string finalAddress = !string.IsNullOrEmpty(address) ? address : exAddress;
                    string finalNotes = !string.IsNullOrEmpty(notes) ? notes : exNotes;
                    if (exName != name || exPhone != finalPhone || exAddress != finalAddress || exNotes != finalNotes)
                    {
                        var payload = new Dictionary<string, object>
                        {
                            { "code", code },
                            { "name", name },
                            { "phone", finalPhone },
                            { "address", finalAddress },
                            { "notes", finalNotes }
                        };
                        string exId = SyncStr(ex, "id").Trim();
                        string routeKey = !string.IsNullOrEmpty(exId) ? exId : code;
                        Request("PUT", "/customers/" + Uri.EscapeDataString(routeKey), payload);
                        ex["name"] = name;
                        ex["phone"] = finalPhone;
                        ex["address"] = finalAddress;
                        ex["notes"] = finalNotes;
                    }
                }
                else
                {
                    var payload = new Dictionary<string, object>
                    {
                        { "code", code },
                        { "name", name },
                        { "phone", phone },
                        { "address", address },
                        { "notes", notes }
                    };
                    var res = Request("POST", "/customers", payload);
                    Dictionary<string, object> data;
                    string err;
                    string newId = "";
                    if (TryParseSuccess(res, out data, out err) && data != null && data.ContainsKey("id") && data["id"] != null)
                    {
                        newId = Convert.ToString(data["id"], CultureInfo.InvariantCulture) ?? "";
                    }
                    byCode[code] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                    {
                        { "id", newId },
                        { "code", code },
                        { "name", name },
                        { "phone", phone },
                        { "address", address },
                        { "notes", notes }
                    };
                }
            }
        }

        public void SyncSuppliersBatchFromChannel(List<Dictionary<string, object>> suppliers)
        {
            if (suppliers == null || suppliers.Count == 0) return;
            if (IsLocalEndpoint())
            {
                LocalDatabase.UpsertSyncedSuppliersBatch(suppliers);
                return;
            }
            for (int i = 0; i < suppliers.Count; i++)
            {
                var s = suppliers[i];
                if (s == null) continue;
                string code = SyncStr(s, "code").Trim().ToUpperInvariant();
                string name = SyncStr(s, "name").Trim();
                if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) continue;
                var payload = new Dictionary<string, object>
                {
                    { "code", code },
                    { "name", name },
                    { "phone", SyncStr(s, "phone").Trim() },
                    { "address", SyncStr(s, "address").Trim() }
                };
                Request("POST", "/suppliers", payload);
            }
        }

        public bool SyncExternalPendingOrder(string orderCode, string customerCode, string customerName, string reason, List<Dictionary<string, object>> orderLines, out bool created, out bool skippedEmptySku)
        {
            if (IsLocalEndpoint())
            {
                return LocalDatabase.UpsertExternalPendingOrder(orderCode, customerCode, customerName, reason, orderLines, out created, out skippedEmptySku);
            }

            created = false;
            skippedEmptySku = false;
            string cleanCode = (orderCode ?? "").Trim();
            if (string.IsNullOrEmpty(cleanCode)) return false;
            if (SalesChannelManager.Instance.IsExternalOrderDeleted(cleanCode)) return false;
            if (orderLines == null || orderLines.Count == 0) return false;

            var orderedSkus = new List<string>();
            var qtyBySku = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var metaBySku = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < orderLines.Count; i++)
            {
                var line = orderLines[i];
                if (line == null) continue;
                string sku = SyncStr(line, "sku").Trim();
                if (string.IsNullOrEmpty(sku))
                {
                    skippedEmptySku = true;
                    return false;
                }
                int qty = SyncInt(line, "quantity", SyncInt(line, "qty", 0));
                if (qty <= 0) continue;
                if (!qtyBySku.ContainsKey(sku))
                {
                    orderedSkus.Add(sku);
                    qtyBySku[sku] = qty;
                    metaBySku[sku] = line;
                }
                else
                {
                    qtyBySku[sku] += qty;
                }
            }

            if (orderedSkus.Count == 0) return false;

            var existingGdns = GetGdns();
            for (int i = 0; i < existingGdns.Count; i++)
            {
                if (string.Equals(SyncStr(existingGdns[i], "code").Trim(), cleanCode, StringComparison.OrdinalIgnoreCase))
                {
                    created = false;
                    return true;
                }
            }

            var itemRows = GetItems();
            var skuToId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < itemRows.Count; i++)
            {
                string s = SyncStr(itemRows[i], "sku").Trim();
                string iid = SyncStr(itemRows[i], "id").Trim();
                if (!string.IsNullOrEmpty(s) && !string.IsNullOrEmpty(iid) && !skuToId.ContainsKey(s))
                {
                    skuToId[s] = iid;
                }
            }

            var missingItems = new List<Dictionary<string, object>>();
            for (int i = 0; i < orderedSkus.Count; i++)
            {
                string sku = orderedSkus[i];
                if (!skuToId.ContainsKey(sku))
                {
                    var meta = metaBySku[sku];
                    string lineName = SyncStr(meta, "name").Trim();
                    if (string.IsNullOrEmpty(lineName)) lineName = sku;
                    string lineBarcode = SyncStr(meta, "barcode").Trim();
                    string lineUnit = SyncStr(meta, "unit").Trim();
                    double linePrice = SyncDbl(meta, "price", SyncDbl(meta, "retail_price", 0));
                    missingItems.Add(new Dictionary<string, object>
                    {
                        { "sku", sku },
                        { "barcode", string.IsNullOrEmpty(lineBarcode) ? sku : lineBarcode },
                        { "name", lineName },
                        { "unit", string.IsNullOrEmpty(lineUnit) ? "Cái" : lineUnit },
                        { "retail_price", linePrice },
                        { "image_url", "" }
                    });
                }
            }

            if (missingItems.Count > 0)
            {
                Request("POST", "/items/batch", missingItems);
                itemRows = GetItems();
                for (int i = 0; i < itemRows.Count; i++)
                {
                    string s = SyncStr(itemRows[i], "sku").Trim();
                    string iid = SyncStr(itemRows[i], "id").Trim();
                    if (!string.IsNullOrEmpty(s) && !string.IsNullOrEmpty(iid) && !skuToId.ContainsKey(s))
                    {
                        skuToId[s] = iid;
                    }
                }
            }

            var gdnLines = new List<Dictionary<string, object>>();
            for (int i = 0; i < orderedSkus.Count; i++)
            {
                string itemId;
                if (!skuToId.TryGetValue(orderedSkus[i], out itemId) || string.IsNullOrEmpty(itemId))
                {
                    return false;
                }
                gdnLines.Add(new Dictionary<string, object>
                {
                    { "item_id", itemId },
                    { "quantity", qtyBySku[orderedSkus[i]] }
                });
            }

            string cleanCustCode = (customerCode ?? "").Trim().ToUpperInvariant();
            string cleanCustName = (customerName ?? "").Trim();
            string resolvedCustId = "";
            if (!string.IsNullOrEmpty(cleanCustCode))
            {
                var custRows = GetCustomers();
                for (int i = 0; i < custRows.Count; i++)
                {
                    if (string.Equals(SyncStr(custRows[i], "code").Trim(), cleanCustCode, StringComparison.OrdinalIgnoreCase))
                    {
                        resolvedCustId = SyncStr(custRows[i], "id").Trim();
                        if (string.IsNullOrEmpty(cleanCustName)) cleanCustName = SyncStr(custRows[i], "name").Trim();
                        break;
                    }
                }
                if (string.IsNullOrEmpty(resolvedCustId) && !string.IsNullOrEmpty(cleanCustName))
                {
                    var custRes = Request("POST", "/customers", new Dictionary<string, object>
                    {
                        { "code", cleanCustCode },
                        { "name", cleanCustName },
                        { "phone", "" },
                        { "address", "" },
                        { "notes", "" }
                    });
                    Dictionary<string, object> custData;
                    string custErr;
                    if (TryParseSuccess(custRes, out custData, out custErr) && custData != null && custData.ContainsKey("id") && custData["id"] != null)
                    {
                        resolvedCustId = Convert.ToString(custData["id"], CultureInfo.InvariantCulture) ?? "";
                    }
                }
            }

            if (string.IsNullOrEmpty(cleanCustName)) cleanCustName = "Khách kênh bán";
            string cleanReason = (reason ?? "").Trim();
            if (string.IsNullOrEmpty(cleanReason)) cleanReason = "Đơn hàng đồng bộ từ kênh bán";

            string gdnErr;
            bool ok = CreateGdn(cleanCode, resolvedCustId, cleanCustName, cleanReason, "VERIFY", gdnLines, out gdnErr);
            created = ok;
            return ok;
        }

        public int CleanupCancelledExternalOrders(string codePrefix, HashSet<string> activeRemoteCodes, DateTime windowStartLocal)
        {
            if (IsLocalEndpoint())
            {
                return LocalDatabase.RemoveUntouchedExternalPendingOrders(codePrefix, activeRemoteCodes, windowStartLocal);
            }

            string prefix = (codePrefix ?? "").Trim();
            if (string.IsNullOrEmpty(prefix)) return 0;

            var gdns = GetGdns();
            int removed = 0;
            for (int i = 0; i < gdns.Count; i++)
            {
                var g = gdns[i];
                if (g == null) continue;
                string id = SyncStr(g, "id").Trim();
                string code = SyncStr(g, "code").Trim();
                string status = SyncStr(g, "status").Trim();
                string createdAtStr = SyncStr(g, "created_at").Trim();
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(code)) continue;
                if (!string.Equals(status, "PENDING", StringComparison.OrdinalIgnoreCase)) continue;
                if (!code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (activeRemoteCodes != null && activeRemoteCodes.Contains(code)) continue;

                DateTime createdDt;
                if (!DateTime.TryParse(createdAtStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out createdDt)) continue;
                if (createdDt < windowStartLocal) continue;

                bool touched = false;
                if (g.ContainsKey("items") && g["items"] is IEnumerable && !(g["items"] is string))
                {
                    foreach (var lineObj in (IEnumerable)g["items"])
                    {
                        var lineDict = lineObj as Dictionary<string, object>;
                        if (lineDict != null && SyncInt(lineDict, "picked_quantity", 0) > 0)
                        {
                            touched = true;
                            break;
                        }
                    }
                }
                if (touched) continue;

                if (DeleteGdn(id))
                {
                    removed++;
                }
            }
            return removed;
        }

        public void NotifySyncedDataChanged()
        {
            LocalDatabase.NotifyExternalDataChanged();
        }

        public int SyncSalesOrdersBatchFromChannel(List<Dictionary<string, object>> orders)
        {
            if (orders == null || orders.Count == 0) return 0;
            if (IsLocalEndpoint())
            {
                return LocalDatabase.UpsertSyncedSalesOrdersBatch(orders);
            }
            const int batchSize = 150;
            int total = 0;
            for (int offset = 0; offset < orders.Count; offset += batchSize)
            {
                int take = Math.Min(batchSize, orders.Count - offset);
                var chunk = orders.GetRange(offset, take);
                var res = Request("POST", "/sales-orders/sync-batch", new Dictionary<string, object> { { "items", chunk } });
                if (!string.IsNullOrEmpty(res)) total += chunk.Count;
            }
            return total;
        }

        public int SyncSalesReturnsBatchFromChannel(List<Dictionary<string, object>> returnsList)
        {
            if (returnsList == null || returnsList.Count == 0) return 0;
            if (IsLocalEndpoint())
            {
                return LocalDatabase.UpsertSyncedSalesReturnsBatch(returnsList);
            }
            const int batchSize = 150;
            int total = 0;
            for (int offset = 0; offset < returnsList.Count; offset += batchSize)
            {
                int take = Math.Min(batchSize, returnsList.Count - offset);
                var chunk = returnsList.GetRange(offset, take);
                var res = Request("POST", "/sales-returns/sync-batch", new Dictionary<string, object> { { "items", chunk } });
                if (!string.IsNullOrEmpty(res)) total += chunk.Count;
            }
            return total;
        }

        public int SyncStaffAccountsFromChannel(List<Dictionary<string, object>> staffList)
        {
            if (staffList == null || staffList.Count == 0) return 0;
            if (IsLocalEndpoint())
            {
                return LocalDatabase.UpsertSyncedStaffAccountsBatch(staffList);
            }
            var res = Request("POST", "/accounts/sync-batch", new Dictionary<string, object> { { "staff", staffList } });
            if (!string.IsNullOrEmpty(res))
            {
                try
                {
                    var dict = ParseDict(res);
                    if (dict != null && dict.ContainsKey("synced"))
                    {
                        int s = 0;
                        int.TryParse(Convert.ToString(dict["synced"], CultureInfo.InvariantCulture), out s);
                        return s;
                    }
                }
                catch { }
            }
            return staffList.Count;
        }

        private static string SyncStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return Convert.ToString(d[key], CultureInfo.InvariantCulture) ?? "";
        }

        private static int SyncInt(Dictionary<string, object> d, string key, int defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            int v;
            return int.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : defVal;
        }

        private static double SyncDbl(Dictionary<string, object> d, string key, double defVal)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
            double v;
            return double.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : defVal;
        }

        private Dictionary<string, object> ParseDict(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                return _serializer.DeserializeObject(json) as Dictionary<string, object>;
            }
            catch
            {
                return null;
            }
        }

        private bool TryParseSuccess(string res, out Dictionary<string, object> data, out string error)
        {
            error = null;
            data = ParseDict(res);
            if (data == null)
            {
                error = string.IsNullOrEmpty(res) ? "Không nhận được phản hồi từ máy chủ." : "Dữ liệu phản hồi không hợp lệ.";
                return false;
            }
            if (data.ContainsKey("success") && data["success"] is bool && !(bool)data["success"])
            {
                error = (data.ContainsKey("error") && data["error"] != null) ? Convert.ToString(data["error"]) : "Thao tác thất bại.";
                return false;
            }
            return true;
        }

        private List<Dictionary<string, object>> ExtractList(string json)
        {
            var list = new List<Dictionary<string, object>>();
            try
            {
                var obj = _serializer.DeserializeObject(json);
                var dict = obj as Dictionary<string, object>;
                if (dict != null)
                {
                    if (dict.ContainsKey("data"))
                    {
                        var arr = dict["data"] as object[];
                        if (arr != null)
                        {
                            foreach (var item in arr)
                            {
                                var d = item as Dictionary<string, object>;
                                if (d != null)
                                {
                                    list.Add(d);
                                }
                            }
                        }
                    }
                }
                else
                {
                    var rawArr = obj as object[];
                    if (rawArr != null)
                    {
                        foreach (var item in rawArr)
                        {
                            var d = item as Dictionary<string, object>;
                            if (d != null)
                            {
                                list.Add(d);
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return list;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WmsNative
{
    public enum SalesChannelKind
    {
        None = 0,
        KiotViet = 1,
        NhanhVn = 2,
        Haravan = 3,
        Sapo = 4
    }

    public class ChannelBranchOption
    {
        public long Id { get; set; }
        public string Name { get; set; }

        public override string ToString()
        {
            return Name ?? "";
        }
    }

    public class ChannelSyncSummary
    {
        public int PushedItems { get; set; }
        public int PushedCustomers { get; set; }
        public int PushedInvoices { get; set; }
        public int PushedCoupons { get; set; }
        public int SyncedInventory { get; set; }
        public int PulledItems { get; set; }
        public int PulledCustomers { get; set; }
        public int PulledSuppliers { get; set; }
        public int PulledCoupons { get; set; }
        public int PulledOrders { get; set; }
        public int PulledInvoices { get; set; }
        public int PulledReturns { get; set; }
        public int PulledStaff { get; set; }
        public int RemovedCancelledOrders { get; set; }
        public string SyncWarning { get; set; }
        public List<string> SkippedEmptySkuOrders { get; private set; }

        public ChannelSyncSummary()
        {
            SkippedEmptySkuOrders = new List<string>();
        }

        public string FormatSummary()
        {
            var parts = new List<string>();
            if (PushedItems > 0) parts.Add("đẩy lên " + PushedItems.ToString(CultureInfo.InvariantCulture) + " SKU");
            if (SyncedInventory > 0) parts.Add("cập nhật tồn " + SyncedInventory.ToString(CultureInfo.InvariantCulture) + " SKU");
            if (PushedCustomers > 0) parts.Add("đẩy lên " + PushedCustomers.ToString(CultureInfo.InvariantCulture) + " KH");
            if (PushedInvoices > 0) parts.Add("đẩy lên " + PushedInvoices.ToString(CultureInfo.InvariantCulture) + " đơn bán");
            if (PushedCoupons > 0) parts.Add("đẩy lên " + PushedCoupons.ToString(CultureInfo.InvariantCulture) + " mã KM");
            if (PulledItems > 0) parts.Add("kéo về " + PulledItems.ToString(CultureInfo.InvariantCulture) + " SKU");
            if (PulledCustomers > 0) parts.Add("kéo về " + PulledCustomers.ToString(CultureInfo.InvariantCulture) + " KH");
            if (PulledSuppliers > 0) parts.Add("kéo về " + PulledSuppliers.ToString(CultureInfo.InvariantCulture) + " NCC");
            if (PulledCoupons > 0) parts.Add("kéo về " + PulledCoupons.ToString(CultureInfo.InvariantCulture) + " mã KM");
            if (PulledOrders > 0) parts.Add("tạo " + PulledOrders.ToString(CultureInfo.InvariantCulture) + " phiếu xuất chờ kiểm");
            if (PulledInvoices > 0) parts.Add("đồng bộ " + PulledInvoices.ToString(CultureInfo.InvariantCulture) + " hóa đơn bán");
            if (PulledReturns > 0) parts.Add("đồng bộ " + PulledReturns.ToString(CultureInfo.InvariantCulture) + " phiếu trả hàng");
            if (PulledStaff > 0) parts.Add("đồng bộ " + PulledStaff.ToString(CultureInfo.InvariantCulture) + " nhân viên");
            if (RemovedCancelledOrders > 0) parts.Add("gỡ " + RemovedCancelledOrders.ToString(CultureInfo.InvariantCulture) + " đơn đã hủy/xử lý");
            string text = parts.Count > 0
                ? ("Đồng bộ thành công: " + string.Join(", ", parts.ToArray()) + ".")
                : "Dữ liệu đã đồng bộ, không có thay đổi mới.";
            if (SkippedEmptySkuOrders != null && SkippedEmptySkuOrders.Count > 0)
            {
                text += " Bỏ qua " + SkippedEmptySkuOrders.Count.ToString(CultureInfo.InvariantCulture) + " đơn thiếu mã SKU (" + string.Join(", ", SkippedEmptySkuOrders.ToArray()) + ").";
            }
            if (!string.IsNullOrEmpty(SyncWarning))
            {
                text += " " + SyncWarning;
            }
            return text;
        }
    }

    public interface ISalesChannelClient
    {
        SalesChannelKind Kind { get; }
        string DisplayName { get; }
        bool IsConfigured { get; }
        string SelectedBranchName { get; }

        bool TestConnection(out List<ChannelBranchOption> branches, out string error);
        bool SyncTwoWay(out ChannelSyncSummary summary, out string error);
        bool PullStaffAccounts(out int pulledCount, out string error);
        bool PullSalesReports(out int pulledInvoices, out int pulledReturns, out string error);
        void TriggerBackgroundSync(bool forceImmediate);
        void PushProductInBackground(string sku, string barcode, string name, double retailPrice, double costPrice, string unit, string imageUrl);
        void PushCustomerInBackground(string code, string name, string phone, string address, string notes);
        bool PushSalesInvoice(string orderCode, string customerCode, string customerName, string customerPhone, decimal discountAmount, decimal totalPaid, List<Dictionary<string, object>> items, out string externalCode, out string error, string salespersonName = "");
        void ClearConfig();
    }

    public class SalesChannelManager
    {
        private static SalesChannelManager _instance;
        private static readonly object _instanceLock = new object();

        public static SalesChannelManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_instanceLock)
                    {
                        if (_instance == null)
                        {
                            _instance = new SalesChannelManager();
                        }
                    }
                }
                return _instance;
            }
        }

        private readonly object _stateLock = new object();
        private readonly Dictionary<SalesChannelKind, ISalesChannelClient> _clients = new Dictionary<SalesChannelKind, ISalesChannelClient>();
        private readonly HashSet<string> _deletedExternalOrders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private SalesChannelKind _activeKind = SalesChannelKind.None;
        private bool _autoPullOrders = true;
        private string _lastSyncWarning = "";

        public event Action<string> SyncWarningRaised;

        private SalesChannelManager()
        {
        }

        public SalesChannelKind ActiveKind
        {
            get
            {
                lock (_stateLock)
                {
                    return _activeKind;
                }
            }
            set
            {
                lock (_stateLock)
                {
                    _activeKind = value;
                }
            }
        }

        public bool AutoPullOrders
        {
            get
            {
                lock (_stateLock)
                {
                    return _autoPullOrders;
                }
            }
            set
            {
                lock (_stateLock)
                {
                    _autoPullOrders = value;
                }
            }
        }

        public ISalesChannelClient ActiveClient
        {
            get
            {
                return GetClient(ActiveKind);
            }
        }

        public string LastSyncWarning
        {
            get
            {
                lock (_stateLock)
                {
                    return _lastSyncWarning;
                }
            }
        }

        public void RegisterClient(ISalesChannelClient client)
        {
            if (client == null || client.Kind == SalesChannelKind.None) return;
            lock (_stateLock)
            {
                _clients[client.Kind] = client;
            }
        }

        public ISalesChannelClient GetClient(SalesChannelKind kind)
        {
            if (kind == SalesChannelKind.None) return null;
            lock (_stateLock)
            {
                ISalesChannelClient client;
                return _clients.TryGetValue(kind, out client) ? client : null;
            }
        }

        public void PollBackgroundSync(bool forceImmediate, bool isLocalHost)
        {
            if (!forceImmediate && !isLocalHost) return;
            ISalesChannelClient client = ActiveClient;
            if (client != null && client.IsConfigured)
            {
                client.TriggerBackgroundSync(forceImmediate);
            }
        }

        public void RaiseSyncWarning(string message)
        {
            string trimmed = (message ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed)) return;
            lock (_stateLock)
            {
                _lastSyncWarning = trimmed;
            }
            Action<string> handler = SyncWarningRaised;
            if (handler != null)
            {
                try
                {
                    handler(trimmed);
                }
                catch
                {
                }
            }
        }

        public string[] GetDeletedExternalOrderCodes()
        {
            lock (_stateLock)
            {
                var list = new List<string>(_deletedExternalOrders);
                list.Sort(StringComparer.OrdinalIgnoreCase);
                return list.ToArray();
            }
        }

        public void SetDeletedExternalOrderCodes(IEnumerable<string> codes)
        {
            lock (_stateLock)
            {
                _deletedExternalOrders.Clear();
                if (codes == null) return;
                foreach (string raw in codes)
                {
                    string clean = (raw ?? "").Trim().ToUpperInvariant();
                    if (IsExternalOrderCode(clean))
                    {
                        _deletedExternalOrders.Add(clean);
                    }
                }
            }
        }

        public void MarkExternalOrderDeleted(string code)
        {
            string clean = (code ?? "").Trim().ToUpperInvariant();
            if (!IsExternalOrderCode(clean)) return;
            lock (_stateLock)
            {
                _deletedExternalOrders.Add(clean);
            }
        }

        public bool IsExternalOrderDeleted(string code)
        {
            string clean = (code ?? "").Trim();
            if (string.IsNullOrEmpty(clean)) return false;
            lock (_stateLock)
            {
                return _deletedExternalOrders.Contains(clean);
            }
        }

        public int ClearDeletedExternalOrderCodes()
        {
            lock (_stateLock)
            {
                int count = _deletedExternalOrders.Count;
                _deletedExternalOrders.Clear();
                return count;
            }
        }

        public static string KindToCode(SalesChannelKind kind)
        {
            switch (kind)
            {
                case SalesChannelKind.KiotViet:
                    return "KIOTVIET";
                case SalesChannelKind.NhanhVn:
                    return "NHANH";
                case SalesChannelKind.Haravan:
                    return "HARAVAN";
                case SalesChannelKind.Sapo:
                    return "SAPO";
                default:
                    return "NONE";
            }
        }

        public static SalesChannelKind CodeToKind(string code)
        {
            string upper = (code ?? "").Trim().ToUpperInvariant();
            if (upper == "KIOTVIET") return SalesChannelKind.KiotViet;
            if (upper == "NHANH" || upper == "NHANHVN" || upper == "NHANH.VN") return SalesChannelKind.NhanhVn;
            if (upper == "HARAVAN") return SalesChannelKind.Haravan;
            if (upper == "SAPO") return SalesChannelKind.Sapo;
            return SalesChannelKind.None;
        }

        public static bool IsExternalOrderCode(string code)
        {
            string trimmed = (code ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed)) return false;
            if (trimmed.StartsWith("KV-", StringComparison.OrdinalIgnoreCase) && trimmed.Length > 3) return true;
            if (trimmed.StartsWith("NH-", StringComparison.OrdinalIgnoreCase) && trimmed.Length > 3) return true;
            if (trimmed.StartsWith("HRV-", StringComparison.OrdinalIgnoreCase) && trimmed.Length > 4) return true;
            if (trimmed.StartsWith("SAPO-", StringComparison.OrdinalIgnoreCase) && trimmed.Length > 5) return true;
            return false;
        }

        public static string SanitizeExternalOrderCode(string prefix, string rawCode)
        {
            string cleanPrefix = (prefix ?? "").Trim().TrimEnd('-').ToUpperInvariant();
            string cleanRaw = (rawCode ?? "").Trim();
            if (string.IsNullOrEmpty(cleanPrefix) || string.IsNullOrEmpty(cleanRaw)) return "";
            if (cleanRaw.StartsWith(cleanPrefix + "-", StringComparison.OrdinalIgnoreCase))
            {
                cleanRaw = cleanRaw.Substring(cleanPrefix.Length + 1);
            }
            var sb = new StringBuilder();
            bool lastUnderscore = false;
            for (int i = 0; i < cleanRaw.Length; i++)
            {
                char c = cleanRaw[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                {
                    sb.Append(c);
                    lastUnderscore = (c == '_');
                }
                else
                {
                    if (sb.Length > 0 && !lastUnderscore)
                    {
                        sb.Append('_');
                        lastUnderscore = true;
                    }
                }
            }
            string suffix = sb.ToString().Trim('_', '-');
            if (string.IsNullOrEmpty(suffix)) return "";
            return cleanPrefix + "-" + suffix;
        }

        public static string NormalizePhone(string raw)
        {
            string s = raw ?? "";
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= '0' && c <= '9')
                {
                    sb.Append(c);
                }
            }
            string digits = sb.ToString();
            if (digits.StartsWith("0084", StringComparison.Ordinal) && digits.Length >= 12)
            {
                return "0" + digits.Substring(4);
            }
            if (digits.StartsWith("84", StringComparison.Ordinal) && digits.Length >= 10)
            {
                return "0" + digits.Substring(2);
            }
            return digits;
        }
    }
}


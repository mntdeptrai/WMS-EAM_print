using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace WmsNative
{
    public static class LocalDatabase
    {
        private const int SQLITE_OK = 0;
        private const int SQLITE_ROW = 100;
        private const int SQLITE_DONE = 101;
        private const int SQLITE_INTEGER = 1;
        private const int SQLITE_FLOAT = 2;
        private const int SQLITE_TEXT = 3;
        private const int SQLITE_NULL = 5;
        private static readonly IntPtr SQLITE_TRANSIENT = new IntPtr(-1);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_open(byte[] filename, out IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_close(IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_busy_timeout(IntPtr db, int ms);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr cb, IntPtr arg, out IntPtr errMsg);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern void sqlite3_free(IntPtr ptr);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr sqlite3_errmsg(IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] zSql, int nByte, out IntPtr ppStmt, out IntPtr pzTail);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_step(IntPtr pStmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_finalize(IntPtr pStmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_bind_text(IntPtr pStmt, int idx, byte[] val, int n, IntPtr dtor);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_bind_double(IntPtr pStmt, int idx, double val);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_bind_int(IntPtr pStmt, int idx, int val);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_bind_int64(IntPtr pStmt, int idx, long val);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_bind_null(IntPtr pStmt, int idx);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_column_count(IntPtr pStmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr sqlite3_column_name(IntPtr pStmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_column_type(IntPtr pStmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern long sqlite3_column_int64(IntPtr pStmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern double sqlite3_column_double(IntPtr pStmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr sqlite3_column_text(IntPtr pStmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_column_bytes(IntPtr pStmt, int iCol);

        private static readonly object _dbLock = new object();
        private static readonly object _pathLock = new object();
        private static string _resolvedDbFilePath;
        private static bool _initialized;
        private static TcpListener _httpListener;
        private static volatile bool _serverRunning;
        public static event Action ExternalDataChanged;

        public static string DbFilePath
        {
            get
            {
                if (!string.IsNullOrEmpty(_resolvedDbFilePath))
                {
                    return _resolvedDbFilePath;
                }
                lock (_pathLock)
                {
                    if (!string.IsNullOrEmpty(_resolvedDbFilePath))
                    {
                        return _resolvedDbFilePath;
                    }
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string baseDb = Path.Combine(baseDir, "wms.db");
                    bool canWriteBase = false;
                    try
                    {
                        string probe = Path.Combine(baseDir, ".db_write_" + Guid.NewGuid().ToString("N"));
                        File.WriteAllText(probe, "1");
                        File.Delete(probe);
                        canWriteBase = true;
                    }
                    catch
                    {
                        canWriteBase = false;
                    }

                    if (canWriteBase)
                    {
                        _resolvedDbFilePath = baseDb;
                        return _resolvedDbFilePath;
                    }

                    try
                    {
                        string appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WMS");
                        if (!Directory.Exists(appDir))
                        {
                            Directory.CreateDirectory(appDir);
                        }
                        string fallbackDb = Path.Combine(appDir, "wms.db");
                        if (!File.Exists(fallbackDb) && File.Exists(baseDb))
                        {
                            try { File.Copy(baseDb, fallbackDb, false); } catch { }
                        }
                        _resolvedDbFilePath = fallbackDb;
                        return _resolvedDbFilePath;
                    }
                    catch
                    {
                        _resolvedDbFilePath = baseDb;
                        return _resolvedDbFilePath;
                    }
                }
            }
        }

        private static byte[] ToUtf8Null(string s)
        {
            if (s == null) s = "";
            int len = Encoding.UTF8.GetByteCount(s);
            byte[] buf = new byte[len + 1];
            Encoding.UTF8.GetBytes(s, 0, s.Length, buf, 0);
            buf[len] = 0;
            return buf;
        }

        private static string PtrToUtf8(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return "";
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0)
            {
                len++;
            }
            if (len == 0) return "";
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        private static int _walEnsuredFlag;

        private static IntPtr OpenConnection()
        {
            string targetPath = DbFilePath;
            IntPtr db = IntPtr.Zero;
            int rc = -1;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                rc = sqlite3_open(ToUtf8Null(targetPath), out db);
                if (rc == SQLITE_OK && db != IntPtr.Zero)
                {
                    break;
                }
                if (db != IntPtr.Zero)
                {
                    try { sqlite3_close(db); } catch { }
                    db = IntPtr.Zero;
                }
                if (attempt < 2)
                {
                    Thread.Sleep(40);
                }
            }

            if (rc != SQLITE_OK || db == IntPtr.Zero)
            {
                throw new InvalidOperationException("Cannot open SQLite database (" + targetPath + ", rc=" + rc + ").");
            }

            sqlite3_busy_timeout(db, 5000);
            if (Interlocked.CompareExchange(ref _walEnsuredFlag, 1, 0) == 0)
            {
                ExecNonQueryInternal(db, "PRAGMA journal_mode = WAL;");
            }
            ExecNonQueryInternal(db, "PRAGMA synchronous = NORMAL;");
            ExecNonQueryInternal(db, "PRAGMA temp_store = MEMORY;");
            ExecNonQueryInternal(db, "PRAGMA cache_size = -16000;");
            return db;
        }

        private static void ExecNonQueryInternal(IntPtr db, string sql)
        {
            IntPtr err = IntPtr.Zero;
            try
            {
                sqlite3_exec(db, ToUtf8Null(sql), IntPtr.Zero, IntPtr.Zero, out err);
            }
            finally
            {
                if (err != IntPtr.Zero)
                {
                    try { sqlite3_free(err); } catch { }
                }
            }
        }

        private static void BindParam(IntPtr stmt, int index, object val)
        {
            if (val == null)
            {
                sqlite3_bind_null(stmt, index);
            }
            else if (val is int)
            {
                sqlite3_bind_int(stmt, index, (int)val);
            }
            else if (val is long)
            {
                sqlite3_bind_int64(stmt, index, (long)val);
            }
            else if (val is double)
            {
                sqlite3_bind_double(stmt, index, (double)val);
            }
            else if (val is decimal)
            {
                sqlite3_bind_double(stmt, index, (double)(decimal)val);
            }
            else if (val is float)
            {
                sqlite3_bind_double(stmt, index, (double)(float)val);
            }
            else
            {
                string s = Convert.ToString(val, CultureInfo.InvariantCulture) ?? "";
                byte[] b = Encoding.UTF8.GetBytes(s);
                sqlite3_bind_text(stmt, index, b, b.Length, SQLITE_TRANSIENT);
            }
        }

        private static void Execute(IntPtr db, string sql, params object[] args)
        {
            IntPtr stmt;
            IntPtr tail;
            int rc = sqlite3_prepare_v2(db, ToUtf8Null(sql), -1, out stmt, out tail);
            if (rc != SQLITE_OK || stmt == IntPtr.Zero) return;
            try
            {
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        BindParam(stmt, i + 1, args[i]);
                    }
                }
                sqlite3_step(stmt);
            }
            finally
            {
                sqlite3_finalize(stmt);
            }
        }

        private static List<Dictionary<string, object>> Query(IntPtr db, string sql, params object[] args)
        {
            var rows = new List<Dictionary<string, object>>();
            IntPtr stmt;
            IntPtr tail;
            int rc = sqlite3_prepare_v2(db, ToUtf8Null(sql), -1, out stmt, out tail);
            if (rc != SQLITE_OK || stmt == IntPtr.Zero) return rows;
            try
            {
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        BindParam(stmt, i + 1, args[i]);
                    }
                }

                int colCount = sqlite3_column_count(stmt);
                string[] colNames = new string[colCount];
                for (int c = 0; c < colCount; c++)
                {
                    colNames[c] = PtrToUtf8(sqlite3_column_name(stmt, c));
                }

                while (sqlite3_step(stmt) == SQLITE_ROW)
                {
                    var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    for (int c = 0; c < colCount; c++)
                    {
                        int cType = sqlite3_column_type(stmt, c);
                        if (cType == SQLITE_NULL)
                        {
                            row[colNames[c]] = null;
                        }
                        else if (cType == SQLITE_INTEGER)
                        {
                            row[colNames[c]] = sqlite3_column_int64(stmt, c);
                        }
                        else if (cType == SQLITE_FLOAT)
                        {
                            row[colNames[c]] = sqlite3_column_double(stmt, c);
                        }
                        else
                        {
                            IntPtr pText = sqlite3_column_text(stmt, c);
                            int bLen = sqlite3_column_bytes(stmt, c);
                            if (pText == IntPtr.Zero || bLen <= 0)
                            {
                                row[colNames[c]] = "";
                            }
                            else
                            {
                                byte[] buf = new byte[bLen];
                                Marshal.Copy(pText, buf, 0, bLen);
                                row[colNames[c]] = Encoding.UTF8.GetString(buf);
                            }
                        }
                    }
                    rows.Add(row);
                }
            }
            finally
            {
                sqlite3_finalize(stmt);
            }
            return rows;
        }

        public static void EnsureInitialized()
        {
            if (_initialized && File.Exists(DbFilePath)) return;
            lock (_dbLock)
            {
                if (_initialized && File.Exists(DbFilePath)) return;
                IntPtr db = OpenConnection();
                try
                {
                    ExecNonQueryInternal(db, @"
                        CREATE TABLE IF NOT EXISTS warehouses (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            name TEXT NOT NULL,
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS zones (
                            id TEXT PRIMARY KEY,
                            warehouse_id TEXT,
                            code TEXT NOT NULL,
                            name TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS racks (
                            id TEXT PRIMARY KEY,
                            zone_id TEXT,
                            code TEXT NOT NULL,
                            name TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS bins (
                            id TEXT PRIMARY KEY,
                            warehouse_id TEXT,
                            zone_id TEXT,
                            rack_id TEXT,
                            code TEXT NOT NULL UNIQUE,
                            name TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS items (
                            id TEXT PRIMARY KEY,
                            sku TEXT NOT NULL UNIQUE,
                            barcode TEXT,
                            name TEXT NOT NULL,
                            unit TEXT DEFAULT 'Cái',
                            retail_price REAL NOT NULL DEFAULT 0,
                            cost_price REAL NOT NULL DEFAULT 0,
                            image_url TEXT DEFAULT '',
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS assets (
                            id TEXT PRIMARY KEY,
                            code TEXT,
                            name TEXT,
                            item_id TEXT,
                            warehouse_id TEXT,
                            bin_id TEXT,
                            serial_number TEXT,
                            rfid_epc TEXT NOT NULL UNIQUE,
                            quantity INTEGER NOT NULL DEFAULT 1,
                            is_bulk INTEGER NOT NULL DEFAULT 0,
                            status TEXT NOT NULL DEFAULT 'IN_STOCK',
                            cost_price REAL DEFAULT 0,
                            notes TEXT,
                            supplier_id TEXT,
                            supplier_name TEXT,
                            inbound_receipt_id TEXT,
                            inbound_receipt_code TEXT,
                            created_at TEXT NOT NULL,
                            updated_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS goods_deliveries (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            customer TEXT NOT NULL,
                            reason TEXT NOT NULL DEFAULT 'Xuất điều chuyển',
                            delivery_mode TEXT NOT NULL DEFAULT 'COUNT',
                            status TEXT NOT NULL DEFAULT 'DRAFT',
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS goods_delivery_items (
                            id TEXT PRIMARY KEY,
                            gdn_id TEXT NOT NULL,
                            item_id TEXT NOT NULL,
                            quantity INTEGER NOT NULL DEFAULT 1,
                            picked_quantity INTEGER NOT NULL DEFAULT 0,
                            epcs_json TEXT DEFAULT '[]'
                        );
                        CREATE TABLE IF NOT EXISTS sales_orders (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            total_amount REAL NOT NULL DEFAULT 0,
                            total_items INTEGER NOT NULL DEFAULT 0,
                            payment_method TEXT NOT NULL DEFAULT 'CASH',
                            items_json TEXT DEFAULT '[]',
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS suppliers (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            name TEXT NOT NULL,
                            phone TEXT,
                            address TEXT,
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS customers (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            name TEXT NOT NULL,
                            phone TEXT,
                            address TEXT,
                            notes TEXT,
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS coupons (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            discount_type TEXT NOT NULL DEFAULT 'PERCENT',
                            discount_value REAL NOT NULL DEFAULT 0,
                            min_order_amount REAL NOT NULL DEFAULT 0,
                            max_discount_amount REAL NOT NULL DEFAULT 0,
                            expires_at TEXT,
                            usage_limit INTEGER NOT NULL DEFAULT 0,
                            used_count INTEGER NOT NULL DEFAULT 0,
                            is_active INTEGER NOT NULL DEFAULT 1,
                            apply_scope TEXT NOT NULL DEFAULT 'ALL',
                            target_skus TEXT DEFAULT '[]',
                            target_receipts TEXT DEFAULT '[]',
                            target_customers TEXT DEFAULT '[]',
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS inbound_order_items (
                            id TEXT PRIMARY KEY,
                            order_id TEXT NOT NULL,
                            item_id TEXT,
                            sku TEXT NOT NULL,
                            name TEXT DEFAULT '',
                            required_qty INTEGER NOT NULL DEFAULT 1,
                            received_qty INTEGER NOT NULL DEFAULT 0,
                            expected_epcs_json TEXT DEFAULT '[]',
                            received_epcs_json TEXT DEFAULT '[]'
                        );
                        CREATE TABLE IF NOT EXISTS inbound_orders (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            supplier_id TEXT,
                            supplier_name TEXT DEFAULT '',
                            notes TEXT DEFAULT '',
                            status TEXT NOT NULL DEFAULT 'PENDING',
                            total_required INTEGER NOT NULL DEFAULT 0,
                            total_received INTEGER NOT NULL DEFAULT 0,
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS inbound_receipts (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            supplier_id TEXT,
                            supplier_name TEXT,
                            notes TEXT,
                            total_items INTEGER NOT NULL DEFAULT 0,
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS inbound_receipt_items (
                            id TEXT PRIMARY KEY,
                            receipt_id TEXT NOT NULL,
                            item_id TEXT NOT NULL,
                            bin_id TEXT,
                            bin_code TEXT,
                            quantity INTEGER NOT NULL DEFAULT 0,
                            epcs_json TEXT DEFAULT '[]'
                        );
                        CREATE TABLE IF NOT EXISTS stocktakes (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            bin_code TEXT,
                            total_scanned INTEGER NOT NULL DEFAULT 0,
                            matched INTEGER NOT NULL DEFAULT 0,
                            misplaced INTEGER NOT NULL DEFAULT 0,
                            unknown INTEGER NOT NULL DEFAULT 0,
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS stocktake_items (
                            id TEXT PRIMARY KEY,
                            stocktake_id TEXT NOT NULL,
                            epc TEXT NOT NULL,
                            status TEXT NOT NULL,
                            sku TEXT,
                            name TEXT,
                            recorded_bin TEXT
                        );
                        CREATE TABLE IF NOT EXISTS accounts (
                            id TEXT PRIMARY KEY,
                            username TEXT NOT NULL UNIQUE,
                            full_name TEXT NOT NULL,
                            role TEXT NOT NULL DEFAULT 'STAFF',
                            password_hash TEXT NOT NULL,
                            is_active INTEGER NOT NULL DEFAULT 1,
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS sales_returns (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            account_id TEXT,
                            salesperson_name TEXT,
                            reason TEXT NOT NULL,
                            total_amount REAL NOT NULL DEFAULT 0,
                            total_items INTEGER NOT NULL DEFAULT 0,
                            items_json TEXT DEFAULT '[]',
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS inbound_orders (
                            id TEXT PRIMARY KEY,
                            code TEXT NOT NULL UNIQUE,
                            supplier_id TEXT,
                            supplier_name TEXT DEFAULT '',
                            notes TEXT DEFAULT '',
                            status TEXT NOT NULL DEFAULT 'PENDING',
                            total_required INTEGER NOT NULL DEFAULT 0,
                            total_received INTEGER NOT NULL DEFAULT 0,
                            created_at TEXT NOT NULL
                        );
                        CREATE TABLE IF NOT EXISTS inbound_order_items (
                            id TEXT PRIMARY KEY,
                            order_id TEXT NOT NULL,
                            item_id TEXT,
                            sku TEXT NOT NULL,
                            name TEXT DEFAULT '',
                            required_qty INTEGER NOT NULL DEFAULT 1,
                            received_qty INTEGER NOT NULL DEFAULT 0,
                            expected_epcs_json TEXT DEFAULT '[]',
                            received_epcs_json TEXT DEFAULT '[]',
                            FOREIGN KEY (order_id) REFERENCES inbound_orders (id) ON DELETE CASCADE
                        );
                    ");
                    ExecNonQueryInternal(db, "ALTER TABLE assets ADD COLUMN supplier_id TEXT;");
                    ExecNonQueryInternal(db, "ALTER TABLE assets ADD COLUMN supplier_name TEXT;");
                    ExecNonQueryInternal(db, "ALTER TABLE assets ADD COLUMN cost_price REAL DEFAULT 0;");
                    ExecNonQueryInternal(db, "ALTER TABLE assets ADD COLUMN inbound_receipt_id TEXT;");
                    ExecNonQueryInternal(db, "ALTER TABLE assets ADD COLUMN inbound_receipt_code TEXT;");
                    ExecNonQueryInternal(db, "ALTER TABLE assets ADD COLUMN quantity INTEGER NOT NULL DEFAULT 1;");
                    ExecNonQueryInternal(db, "ALTER TABLE assets ADD COLUMN is_bulk INTEGER NOT NULL DEFAULT 0;");
                    ExecNonQueryInternal(db, "ALTER TABLE coupons ADD COLUMN target_receipts TEXT DEFAULT '[]';");
                    ExecNonQueryInternal(db, "ALTER TABLE coupons ADD COLUMN target_customers TEXT DEFAULT '[]';");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN items_json TEXT DEFAULT '[]';");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN customer_id TEXT;");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN customer_name TEXT DEFAULT 'Khách lẻ';");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN coupon_code TEXT;");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN discount_amount REAL DEFAULT 0;");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN subtotal_amount REAL DEFAULT 0;");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN account_id TEXT;");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN salesperson_name TEXT DEFAULT '';");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN vat_percent REAL DEFAULT 0;");
                    ExecNonQueryInternal(db, "ALTER TABLE sales_orders ADD COLUMN vat_amount REAL DEFAULT 0;");
                    ExecNonQueryInternal(db, "ALTER TABLE accounts ADD COLUMN external_id TEXT DEFAULT '';");
                    ExecNonQueryInternal(db, "ALTER TABLE accounts ADD COLUMN channel TEXT DEFAULT '';");
                    var gdnCols = Query(db, "PRAGMA table_info(goods_deliveries);");
                    bool hasDeliveryMode = false;
                    for (int i = 0; i < gdnCols.Count; i++)
                    {
                        if (GetStr(gdnCols[i], "name").Equals("delivery_mode", StringComparison.OrdinalIgnoreCase))
                        {
                            hasDeliveryMode = true;
                            break;
                        }
                    }
                    ExecNonQueryInternal(db, "ALTER TABLE goods_deliveries ADD COLUMN reason TEXT NOT NULL DEFAULT 'Xuất điều chuyển';");
                    ExecNonQueryInternal(db, "ALTER TABLE goods_deliveries ADD COLUMN customer_id TEXT;");
                    ExecNonQueryInternal(db, "ALTER TABLE goods_deliveries ADD COLUMN delivery_mode TEXT NOT NULL DEFAULT 'COUNT';");
                    ExecNonQueryInternal(db, "ALTER TABLE goods_delivery_items ADD COLUMN epcs_json TEXT DEFAULT '[]';");
                    if (!hasDeliveryMode)
                    {
                        ExecNonQueryInternal(db, "UPDATE goods_deliveries SET delivery_mode = 'VERIFY' WHERE EXISTS (SELECT 1 FROM goods_delivery_items gdi WHERE gdi.gdn_id = goods_deliveries.id);");
                    }
                    ExecNonQueryInternal(db, "ALTER TABLE items ADD COLUMN unit TEXT DEFAULT 'Cái';");
                    ExecNonQueryInternal(db, "ALTER TABLE items ADD COLUMN image_url TEXT DEFAULT '';");
                    ExecNonQueryInternal(db, "ALTER TABLE items ADD COLUMN product_type TEXT DEFAULT '';");
                    ExecNonQueryInternal(db, "ALTER TABLE stocktakes ADD COLUMN missing INTEGER DEFAULT -1;");
                    ExecNonQueryInternal(db, "ALTER TABLE stocktakes ADD COLUMN expected_stock INTEGER DEFAULT -1;");
                    ExecNonQueryInternal(db, @"
                        CREATE INDEX IF NOT EXISTS idx_stocktakes_created ON stocktakes (created_at);
                        CREATE INDEX IF NOT EXISTS idx_stocktake_items_sid ON stocktake_items (stocktake_id);
                        CREATE INDEX IF NOT EXISTS idx_assets_epc ON assets (rfid_epc);
                        CREATE INDEX IF NOT EXISTS idx_assets_status ON assets (status);
                        CREATE INDEX IF NOT EXISTS idx_assets_item_id ON assets (item_id);
                        CREATE INDEX IF NOT EXISTS idx_assets_bin_id ON assets (bin_id);
                        CREATE INDEX IF NOT EXISTS idx_assets_receipt_id ON assets (inbound_receipt_id);
                        CREATE INDEX IF NOT EXISTS idx_assets_status_item ON assets (status, item_id);
                        CREATE INDEX IF NOT EXISTS idx_assets_status_created ON assets (status, created_at);
                        CREATE INDEX IF NOT EXISTS idx_assets_status_wh_created ON assets (status, warehouse_id, created_at);
                        CREATE INDEX IF NOT EXISTS idx_items_sku ON items (sku);
                        CREATE INDEX IF NOT EXISTS idx_bins_code ON bins (code);
                        CREATE INDEX IF NOT EXISTS idx_suppliers_code ON suppliers (code);
                        CREATE INDEX IF NOT EXISTS idx_customers_code ON customers (code);
                        CREATE INDEX IF NOT EXISTS idx_customers_phone ON customers (phone);
                        CREATE INDEX IF NOT EXISTS idx_coupons_code ON coupons (code);
                        CREATE INDEX IF NOT EXISTS idx_inbound_receipts_code ON inbound_receipts (code);
                        CREATE INDEX IF NOT EXISTS idx_inbound_receipts_created ON inbound_receipts (created_at);
                        CREATE INDEX IF NOT EXISTS idx_inbound_receipt_items_rid ON inbound_receipt_items (receipt_id);
                        CREATE INDEX IF NOT EXISTS idx_inbound_orders_created ON inbound_orders (created_at);
                        CREATE INDEX IF NOT EXISTS idx_inbound_order_items_oid ON inbound_order_items (order_id);
                        CREATE INDEX IF NOT EXISTS idx_gdi_gdn_id ON goods_delivery_items (gdn_id);
                        CREATE INDEX IF NOT EXISTS idx_sales_created ON sales_orders (created_at);
                        CREATE INDEX IF NOT EXISTS idx_sales_account_id ON sales_orders (account_id);
                        CREATE INDEX IF NOT EXISTS idx_accounts_username ON accounts (username);
                        CREATE INDEX IF NOT EXISTS idx_sales_returns_created ON sales_returns (created_at);
                    ");
                    Execute(db, "UPDATE assets SET created_at = '2026-11-09T09:31:43' WHERE rfid_epc = 'E28069950000' AND cost_price = 0");
                    var legacySt = Query(db, "SELECT id, bin_code, matched, created_at FROM stocktakes WHERE expected_stock IS NULL OR expected_stock < 0");
                    if (legacySt.Count > 0)
                    {
                        var allAssets = Query(db, @"
                            SELECT a.rfid_epc, a.created_at, i.sku, i.name, b.code AS bin_code
                            FROM assets a
                            LEFT JOIN items i ON a.item_id = i.id
                            LEFT JOIN bins b ON a.bin_id = b.id
                        ");
                        for (int s = 0; s < legacySt.Count; s++)
                        {
                            string sId = GetStr(legacySt[s], "id");
                            string bCode = GetStr(legacySt[s], "bin_code").Trim();
                            string stCreated = GetStr(legacySt[s], "created_at").Trim();
                            int matched = GetInt(legacySt[s], "matched");
                            var stItems = Query(db, "SELECT epc, status FROM stocktake_items WHERE stocktake_id = ?", sId);
                            var scannedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            int missCount = 0;
                            for (int k = 0; k < stItems.Count; k++)
                            {
                                string epcVal = GetStr(stItems[k], "epc");
                                if (!string.IsNullOrEmpty(epcVal)) scannedSet.Add(epcVal);
                                if (GetStr(stItems[k], "status") == "MISSING") missCount++;
                            }
                            if (missCount == 0)
                            {
                                for (int a = 0; a < allAssets.Count; a++)
                                {
                                    string aEpc = GetStr(allAssets[a], "rfid_epc");
                                    string aBin = GetStr(allAssets[a], "bin_code").Trim();
                                    string aCreated = GetStr(allAssets[a], "created_at").Trim();
                                    bool existed = string.IsNullOrEmpty(aCreated) || string.IsNullOrEmpty(stCreated) || string.CompareOrdinal(aCreated, stCreated) <= 0;
                                    bool inBin = string.IsNullOrEmpty(bCode) || string.Equals(aBin, bCode, StringComparison.OrdinalIgnoreCase);
                                    if (existed && inBin && !scannedSet.Contains(aEpc))
                                    {
                                        missCount++;
                                        Execute(db, "INSERT INTO stocktake_items (id, stocktake_id, epc, status, sku, name, recorded_bin) VALUES (?, ?, ?, 'MISSING', ?, ?, ?)",
                                            Guid.NewGuid().ToString(), sId, aEpc, GetStr(allAssets[a], "sku", null), GetStr(allAssets[a], "name", null), string.IsNullOrEmpty(aBin) ? null : aBin);
                                    }
                                }
                            }
                            Execute(db, "UPDATE stocktakes SET missing = ?, expected_stock = ? WHERE id = ?", missCount, matched + missCount, sId);
                        }
                    }
                    _initialized = true;
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        private static string GetStr(Dictionary<string, object> d, string key, string def = "")
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            return Convert.ToString(d[key], CultureInfo.InvariantCulture) ?? def;
        }

        private static double GetDbl(Dictionary<string, object> d, string key, double def = 0)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            double v;
            if (double.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v))
            {
                return v;
            }
            return def;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int def = 0)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            if (d[key] is bool) return ((bool)d[key]) ? 1 : 0;
            int v;
            if (int.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v))
            {
                return v;
            }
            return def;
        }

        public static string HandleApiRequest(string method, string endpointAndQuery, string bodyJson)
        {
            EnsureInitialized();
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

            string path = endpointAndQuery ?? "";
            string queryStr = "";
            int qIdx = path.IndexOf('?');
            if (qIdx >= 0)
            {
                queryStr = path.Substring(qIdx + 1);
                path = path.Substring(0, qIdx);
            }
            path = path.TrimEnd('/');
            if (!path.StartsWith("/api/v1") && path != "/health" && path != "/healthz")
            {
                path = "/api/v1" + (path.StartsWith("/") ? path : ("/" + path));
            }

            var queryParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(queryStr))
            {
                string[] parts = queryStr.Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    int eq = parts[i].IndexOf('=');
                    if (eq > 0)
                    {
                        string k = Uri.UnescapeDataString(parts[i].Substring(0, eq));
                        string v = Uri.UnescapeDataString(parts[i].Substring(eq + 1));
                        queryParams[k] = v;
                    }
                }
            }

            if (path == "/health" || path == "/healthz" || path == "/api/v1/health" || path == "/api/v1/healthz")
            {
                return serializer.Serialize(new Dictionary<string, object>
                {
                    { "status", "ok" },
                    { "service", "wms-embedded-sqlite" },
                    { "time", DateTime.Now.ToString("s") }
                });
            }

            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    string m = (method ?? "GET").Trim().ToUpperInvariant();
                    if (m == "GET")
                    {
                        if (path == "/api/v1/warehouses")
                        {
                            var rows = Query(db, "SELECT id, code, name FROM warehouses ORDER BY name");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/zones")
                        {
                            string whId = queryParams.ContainsKey("warehouse_id") ? queryParams["warehouse_id"] : null;
                            var rows = !string.IsNullOrEmpty(whId)
                                ? Query(db, "SELECT id, warehouse_id, code, name FROM zones WHERE warehouse_id = ? ORDER BY code", whId)
                                : Query(db, "SELECT id, warehouse_id, code, name FROM zones ORDER BY code");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/racks")
                        {
                            string zId = queryParams.ContainsKey("zone_id") ? queryParams["zone_id"] : null;
                            var rows = !string.IsNullOrEmpty(zId)
                                ? Query(db, "SELECT id, zone_id, code, name FROM racks WHERE zone_id = ? ORDER BY code", zId)
                                : Query(db, "SELECT id, zone_id, code, name FROM racks ORDER BY code");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/bins")
                        {
                            string whId = queryParams.ContainsKey("warehouse_id") ? queryParams["warehouse_id"] : null;
                            var rows = !string.IsNullOrEmpty(whId)
                                ? Query(db, "SELECT id, warehouse_id, zone_id, rack_id, code, name FROM bins WHERE warehouse_id = ? ORDER BY code", whId)
                                : Query(db, "SELECT id, warehouse_id, zone_id, rack_id, code, name FROM bins ORDER BY code");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/items")
                        {
                            var rows = Query(db, @"
                                SELECT 
                                    i.id, i.sku, i.barcode, i.name, COALESCE(i.unit, 'Cái') AS unit, i.retail_price, i.cost_price,
                                    COALESCE(i.image_url, '') AS image_url,
                                    COALESCE(SUM(CASE WHEN a.id IS NOT NULL THEN COALESCE(a.quantity, 1) ELSE 0 END), 0) AS total_stock
                                FROM items i
                                LEFT JOIN assets a ON a.item_id = i.id AND a.status = 'IN_STOCK'
                                GROUP BY i.id
                                ORDER BY i.created_at DESC
                            ");
                            Dictionary<string, int> actualBySku;
                            HashSet<string> stocktakenSkus;
                            Dictionary<string, int> actualBySkuBin;
                            HashSet<string> stocktakenSkuBins;
                            ComputeActualStockSnapshots(db, out actualBySku, out stocktakenSkus, out actualBySkuBin, out stocktakenSkuBins);
                            for (int i = 0; i < rows.Count; i++)
                            {
                                string sku = GetStr(rows[i], "sku");
                                int bookStock = GetInt(rows[i], "total_stock");
                                bool hasSt = stocktakenSkus.Contains(sku);
                                int actualStock = bookStock;
                                if (actualBySku.ContainsKey(sku))
                                {
                                    actualStock = actualBySku[sku];
                                }
                                else if (hasSt)
                                {
                                    actualStock = 0;
                                }
                                rows[i]["actual_stock"] = actualStock;
                                rows[i]["has_stocktake"] = hasSt ? 1 : 0;
                                rows[i]["stock_diff"] = actualStock - bookStock;
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/assets")
                        {
                            var rows = Query(db, @"
                                SELECT a.id, a.rfid_epc, a.item_id, i.sku, i.barcode, i.name, i.retail_price,
                                       COALESCE(a.cost_price, i.cost_price, 0) AS cost_price,
                                       COALESCE(a.quantity, 1) AS quantity,
                                       COALESCE(a.is_bulk, 0) AS is_bulk,
                                       a.status, COALESCE(b.code, '') AS bin_code
                                FROM assets a
                                JOIN items i ON a.item_id = i.id
                                LEFT JOIN bins b ON a.bin_id = b.id
                                ORDER BY a.created_at DESC
                            ");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/inventory-balances")
                        {
                            var rows = Query(db, @"
                                SELECT 
                                    i.sku,
                                    i.name,
                                    COALESCE(b.code, 'CHƯA GÁN') AS bin_code,
                                    COALESCE(SUM(COALESCE(a.quantity, 1)), 0) AS quantity
                                FROM assets a
                                JOIN items i ON a.item_id = i.id
                                LEFT JOIN bins b ON a.bin_id = b.id
                                WHERE a.status = 'IN_STOCK'
                                GROUP BY i.sku, i.name, b.code
                                ORDER BY i.sku, b.code
                            ");
                            Dictionary<string, int> actualBySku;
                            HashSet<string> stocktakenSkus;
                            Dictionary<string, int> actualBySkuBin;
                            HashSet<string> stocktakenSkuBins;
                            ComputeActualStockSnapshots(db, out actualBySku, out stocktakenSkus, out actualBySkuBin, out stocktakenSkuBins);
                            for (int i = 0; i < rows.Count; i++)
                            {
                                string sku = GetStr(rows[i], "sku");
                                string bin = GetStr(rows[i], "bin_code");
                                if (string.IsNullOrEmpty(bin)) bin = "CHƯA GÁN";
                                string key = sku + "|" + bin;
                                int bookQty = GetInt(rows[i], "quantity");
                                bool hasSt = stocktakenSkuBins.Contains(key) || stocktakenSkus.Contains(sku);
                                int actualQty = bookQty;
                                if (actualBySkuBin.ContainsKey(key))
                                {
                                    actualQty = actualBySkuBin[key];
                                }
                                else if (hasSt)
                                {
                                    actualQty = 0;
                                }
                                rows[i]["actual_quantity"] = actualQty;
                                rows[i]["has_stocktake"] = hasSt ? 1 : 0;
                                rows[i]["diff"] = actualQty - bookQty;
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/reports/inventory-trend")
                        {
                            string whId = queryParams.ContainsKey("warehouse_id") ? queryParams["warehouse_id"].Trim() : "";
                            string mode = queryParams.ContainsKey("mode") ? queryParams["mode"].Trim().ToLowerInvariant() : "7d";
                            DateTime today = DateTime.Today;
                            var targets = new List<KeyValuePair<string, string>>();
                            int prefixLen;

                            if (mode == "6m")
                            {
                                prefixLen = 7;
                                for (int offset = 5; offset >= 0; offset--)
                                {
                                    var dt = today.AddMonths(-offset);
                                    targets.Add(new KeyValuePair<string, string>(dt.ToString("yyyy-MM"), "T" + dt.ToString("MM/yy")));
                                }
                            }
                            else
                            {
                                prefixLen = 10;
                                int days = mode == "30d" ? 30 : 7;
                                for (int offset = days - 1; offset >= 0; offset--)
                                {
                                    var dt = today.AddDays(-offset);
                                    string label = offset == 0 ? "Hôm nay" : dt.ToString("dd/MM");
                                    targets.Add(new KeyValuePair<string, string>(dt.ToString("yyyy-MM-dd"), label));
                                }
                            }

                            string sql = "SELECT substr(created_at, 1, " + prefixLen + ") AS bucket, COALESCE(SUM(COALESCE(quantity, 1)), 0) AS qty FROM assets WHERE status = 'IN_STOCK' AND created_at IS NOT NULL" +
                                (!string.IsNullOrEmpty(whId) ? " AND warehouse_id = ?" : "") +
                                " GROUP BY bucket ORDER BY bucket ASC";
                            var bucketRows = !string.IsNullOrEmpty(whId) ? Query(db, sql, whId) : Query(db, sql);

                            var result = new List<Dictionary<string, object>>(targets.Count);
                            int running = 0;
                            int idx = 0;
                            for (int i = 0; i < targets.Count; i++)
                            {
                                string target = targets[i].Key;
                                while (idx < bucketRows.Count && string.CompareOrdinal(GetStr(bucketRows[idx], "bucket"), target) <= 0)
                                {
                                    running += GetInt(bucketRows[idx], "qty", 0);
                                    idx++;
                                }
                                result.Add(new Dictionary<string, object>
                                {
                                    { "label", targets[i].Value },
                                    { "value", running },
                                    { "extra", running + " SP" }
                                });
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "data", result }, { "mode", mode } });
                        }
                        if (path == "/api/v1/goods-deliveries")
                        {
                            var gdns = Query(db, @"
                                SELECT id, code, COALESCE(customer_id, '') AS customer_id, customer, COALESCE(reason, 'Xuất điều chuyển') AS reason, COALESCE(NULLIF(UPPER(delivery_mode), ''), 'COUNT') AS delivery_mode, status, created_at
                                FROM goods_deliveries
                                ORDER BY created_at DESC
                            ");
                            var gdiRows = Query(db, @"
                                SELECT gdi.id, gdi.gdn_id, gdi.item_id, i.sku, i.barcode, i.name, COALESCE(NULLIF(i.unit, ''), 'Cái') AS unit, gdi.quantity, gdi.picked_quantity, COALESCE(gdi.epcs_json, '[]') AS epcs_json
                                FROM goods_delivery_items gdi
                                JOIN items i ON gdi.item_id = i.id
                            ");
                            var itemsByGdn = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < gdiRows.Count; i++)
                            {
                                string gId = GetStr(gdiRows[i], "gdn_id");
                                if (!itemsByGdn.ContainsKey(gId))
                                {
                                    itemsByGdn[gId] = new List<Dictionary<string, object>>();
                                }
                                itemsByGdn[gId].Add(gdiRows[i]);
                            }
                            for (int i = 0; i < gdns.Count; i++)
                            {
                                string gId = GetStr(gdns[i], "id");
                                var subItems = itemsByGdn.ContainsKey(gId) ? itemsByGdn[gId] : new List<Dictionary<string, object>>();
                                gdns[i]["items"] = subItems;
                                gdns[i]["items_json"] = serializer.Serialize(subItems);
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "data", gdns } });
                        }
                        if (path == "/api/v1/suppliers")
                        {
                            var rows = Query(db, "SELECT id, code, name, phone, address, created_at FROM suppliers ORDER BY name ASC");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/customers")
                        {
                            var rows = Query(db, "SELECT id, code, name, COALESCE(phone, '') AS phone, COALESCE(address, '') AS address, COALESCE(notes, '') AS notes, created_at FROM customers ORDER BY created_at DESC");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/coupons")
                        {
                            var rows = Query(db, @"
                                SELECT id, code, discount_type, discount_value, min_order_amount, max_discount_amount,
                                       COALESCE(expires_at, '') AS expires_at, usage_limit, used_count, is_active,
                                       COALESCE(apply_scope, 'ALL') AS apply_scope, COALESCE(target_skus, '[]') AS target_skus,
                                       COALESCE(target_receipts, '[]') AS target_receipts,
                                       COALESCE(target_customers, '[]') AS target_customers, created_at
                                FROM coupons
                                ORDER BY created_at DESC
                            ");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/inbound-orders")
                        {
                            var orders = Query(db, @"
                                SELECT id, code, COALESCE(supplier_id, '') AS supplier_id, COALESCE(supplier_name, '') AS supplier_name,
                                       COALESCE(notes, '') AS notes, COALESCE(status, 'PENDING') AS status,
                                       total_required, total_received, created_at
                                FROM inbound_orders
                                ORDER BY created_at DESC
                                LIMIT 200
                            ");
                            var poItems = Query(db, @"
                                SELECT ioi.id, ioi.order_id, COALESCE(ioi.item_id, '') AS item_id, ioi.sku,
                                       COALESCE(NULLIF(ioi.name, ''), COALESCE(i.name, ioi.sku)) AS name,
                                       ioi.required_qty, ioi.received_qty,
                                       COALESCE(ioi.expected_epcs_json, '[]') AS expected_epcs_json,
                                       COALESCE(ioi.received_epcs_json, '[]') AS received_epcs_json
                                FROM inbound_order_items ioi
                                LEFT JOIN items i ON ioi.item_id = i.id
                                ORDER BY ioi.rowid ASC
                            ");
                            var byOrder = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < poItems.Count; i++)
                            {
                                var row = poItems[i];
                                try { row["expected_epcs"] = serializer.Deserialize<object[]>(GetStr(row, "expected_epcs_json")) ?? new object[0]; }
                                catch { row["expected_epcs"] = new object[0]; }
                                try { row["received_epcs"] = serializer.Deserialize<object[]>(GetStr(row, "received_epcs_json")) ?? new object[0]; }
                                catch { row["received_epcs"] = new object[0]; }
                                string oid = GetStr(row, "order_id");
                                List<Dictionary<string, object>> list;
                                if (!byOrder.TryGetValue(oid, out list))
                                {
                                    list = new List<Dictionary<string, object>>();
                                    byOrder[oid] = list;
                                }
                                list.Add(row);
                            }
                            for (int i = 0; i < orders.Count; i++)
                            {
                                string oid = GetStr(orders[i], "id");
                                List<Dictionary<string, object>> lines;
                                if (!byOrder.TryGetValue(oid, out lines)) lines = new List<Dictionary<string, object>>();
                                orders[i]["items"] = lines;
                                orders[i]["line_count"] = lines.Count;
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "data", orders } });
                        }
                        if (path == "/api/v1/inbound-orders")
                        {
                            var orders = Query(db, @"
                                SELECT id, code, COALESCE(supplier_id, '') AS supplier_id, COALESCE(supplier_name, '') AS supplier_name,
                                       COALESCE(notes, '') AS notes, COALESCE(status, 'PENDING') AS status,
                                       total_required, total_received, created_at
                                FROM inbound_orders
                                ORDER BY created_at DESC
                                LIMIT 200
                            ");
                            var itemRows = Query(db, @"
                                SELECT ioi.id, ioi.order_id, COALESCE(ioi.item_id, '') AS item_id, ioi.sku,
                                       COALESCE(NULLIF(ioi.name, ''), COALESCE(i.name, ioi.sku)) AS name,
                                       ioi.required_qty, ioi.received_qty,
                                       COALESCE(ioi.expected_epcs_json, '[]') AS expected_epcs_json,
                                       COALESCE(ioi.received_epcs_json, '[]') AS received_epcs_json
                                FROM inbound_order_items ioi
                                LEFT JOIN items i ON ioi.item_id = i.id
                                ORDER BY ioi.rowid ASC
                            ");
                            var byOrder = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < itemRows.Count; i++)
                            {
                                var d = itemRows[i];
                                try { d["expected_epcs"] = serializer.Deserialize<object[]>(GetStr(d, "expected_epcs_json")) ?? new object[0]; }
                                catch { d["expected_epcs"] = new object[0]; }
                                try { d["received_epcs"] = serializer.Deserialize<object[]>(GetStr(d, "received_epcs_json")) ?? new object[0]; }
                                catch { d["received_epcs"] = new object[0]; }
                                string oId = GetStr(d, "order_id");
                                if (!byOrder.ContainsKey(oId)) byOrder[oId] = new List<Dictionary<string, object>>();
                                byOrder[oId].Add(d);
                            }
                            for (int i = 0; i < orders.Count; i++)
                            {
                                string oId = GetStr(orders[i], "id");
                                var lines = byOrder.ContainsKey(oId) ? byOrder[oId] : new List<Dictionary<string, object>>();
                                orders[i]["items"] = lines;
                                orders[i]["line_count"] = lines.Count;
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "data", orders } });
                        }
                        if (path == "/api/v1/inbound-receipts")
                        {
                            var receipts = Query(db, @"
                                SELECT id, code, COALESCE(supplier_id, '') AS supplier_id, COALESCE(supplier_name, '') AS supplier_name,
                                       COALESCE(notes, '') AS notes, total_items, created_at
                                FROM inbound_receipts
                                ORDER BY created_at DESC
                                LIMIT 300
                            ");
                            var itemRows = Query(db, @"
                                SELECT iri.id, iri.receipt_id, iri.item_id, COALESCE(i.sku, '') AS sku, COALESCE(i.name, '') AS name,
                                       COALESCE(iri.bin_id, '') AS bin_id, COALESCE(NULLIF(iri.bin_code, ''), COALESCE(b.code, '')) AS bin_code,
                                       iri.quantity, COALESCE(iri.epcs_json, '[]') AS epcs_json
                                FROM inbound_receipt_items iri
                                LEFT JOIN items i ON iri.item_id = i.id
                                LEFT JOIN bins b ON iri.bin_id = b.id
                                ORDER BY iri.rowid ASC
                            ");
                            var byReceipt = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < itemRows.Count; i++)
                            {
                                string rId = GetStr(itemRows[i], "receipt_id");
                                if (!byReceipt.ContainsKey(rId)) byReceipt[rId] = new List<Dictionary<string, object>>();
                                byReceipt[rId].Add(itemRows[i]);
                            }
                            for (int i = 0; i < receipts.Count; i++)
                            {
                                string rId = GetStr(receipts[i], "id");
                                var lines = byReceipt.ContainsKey(rId) ? byReceipt[rId] : new List<Dictionary<string, object>>();
                                receipts[i]["items"] = lines;
                                receipts[i]["line_count"] = lines.Count;
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "data", receipts } });
                        }
                        if (path == "/api/v1/accounts/has-any")
                        {
                            var cntRows = Query(db, "SELECT COUNT(1) AS cnt FROM accounts");
                            int cnt = cntRows.Count > 0 ? GetInt(cntRows[0], "cnt", 0) : 0;
                            return serializer.Serialize(new Dictionary<string, object> { { "has_accounts", cnt > 0 }, { "count", cnt } });
                        }
                        if (path == "/api/v1/accounts")
                        {
                            var rows = Query(db, @"
                                SELECT a.id, a.username, a.full_name, a.role, a.is_active, a.created_at,
                                       COUNT(s.id) AS order_count,
                                       COALESCE(SUM(s.total_items), 0) AS total_items,
                                       COALESCE(SUM(s.total_amount), 0) AS total_revenue
                                FROM accounts a
                                LEFT JOIN sales_orders s ON s.account_id = a.id
                                GROUP BY a.id, a.username, a.full_name, a.role, a.is_active, a.created_at
                                ORDER BY total_revenue DESC, a.created_at ASC
                            ");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/sales-returns")
                        {
                            var rows = Query(db, @"
                                SELECT id, code, COALESCE(account_id, '') AS account_id,
                                       COALESCE(salesperson_name, '') AS salesperson_name,
                                       COALESCE(reason, '') AS reason, total_amount, total_items,
                                       COALESCE(items_json, '[]') AS items_json, created_at
                                FROM sales_returns
                                ORDER BY created_at DESC
                                LIMIT 200
                            ");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/sales-orders")
                        {
                            string startDate = queryParams.ContainsKey("start_date") ? queryParams["start_date"] : null;
                            string endDate = queryParams.ContainsKey("end_date") ? queryParams["end_date"] : null;
                            string orderCols = "id, code, COALESCE(account_id, '') AS account_id, COALESCE(salesperson_name, '') AS salesperson_name, COALESCE(customer_id, '') AS customer_id, COALESCE(NULLIF(customer_name, ''), 'Khách lẻ') AS customer_name, COALESCE(coupon_code, '') AS coupon_code, COALESCE(discount_amount, 0) AS discount_amount, COALESCE(vat_percent, 0) AS vat_percent, COALESCE(vat_amount, 0) AS vat_amount, CASE WHEN COALESCE(subtotal_amount, 0) > 0 THEN subtotal_amount ELSE total_amount + COALESCE(discount_amount, 0) END AS subtotal_amount, total_amount, total_items, payment_method, created_at, COALESCE(items_json, '[]') AS items_json";
                            List<Dictionary<string, object>> rows;
                            if (!string.IsNullOrEmpty(startDate) && !string.IsNullOrEmpty(endDate))
                            {
                                rows = Query(db, "SELECT " + orderCols + " FROM sales_orders WHERE created_at >= ? AND created_at <= ? ORDER BY created_at DESC", startDate, endDate + "T23:59:59");
                            }
                            else if (!string.IsNullOrEmpty(startDate))
                            {
                                rows = Query(db, "SELECT " + orderCols + " FROM sales_orders WHERE created_at >= ? ORDER BY created_at DESC", startDate);
                            }
                            else
                            {
                                rows = Query(db, "SELECT " + orderCols + " FROM sales_orders ORDER BY created_at DESC");
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path == "/api/v1/stocktakes")
                        {
                            var rows = Query(db, @"
                                SELECT id, code, bin_code, total_scanned, matched,
                                       CASE WHEN missing >= 0 THEN missing ELSE 0 END AS missing,
                                       CASE WHEN expected_stock >= 0 THEN expected_stock ELSE matched END AS expected_stock,
                                       misplaced, unknown, created_at
                                FROM stocktakes
                                ORDER BY created_at DESC
                                LIMIT 200
                            ");
                            return serializer.Serialize(new Dictionary<string, object> { { "data", rows } });
                        }
                        if (path.StartsWith("/api/v1/stocktakes/"))
                        {
                            string stId = path.Substring("/api/v1/stocktakes/".Length);
                            var headers = Query(db, @"
                                SELECT id, code, bin_code, total_scanned, matched,
                                       CASE WHEN missing >= 0 THEN missing ELSE 0 END AS missing,
                                       CASE WHEN expected_stock >= 0 THEN expected_stock ELSE matched END AS expected_stock,
                                       misplaced, unknown, created_at
                                FROM stocktakes
                                WHERE id = ? OR code = ?
                            ", stId, stId);
                            if (headers.Count == 0) return null;
                            var detail = headers[0];
                            string realStId = GetStr(detail, "id");
                            var stItems = Query(db, @"
                                SELECT epc, status, sku, name, recorded_bin
                                FROM stocktake_items
                                WHERE stocktake_id = ?
                                ORDER BY rowid
                            ", realStId);
                            detail["items"] = stItems;
                            return serializer.Serialize(new Dictionary<string, object> { { "data", detail } });
                        }
                    }

                    object parsedObj = !string.IsNullOrEmpty(bodyJson) ? serializer.DeserializeObject(bodyJson) : null;
                    var body = parsedObj as Dictionary<string, object>;

                    if (m == "PUT")
                    {
                        if (path.StartsWith("/api/v1/items/"))
                        {
                            string itemId = path.Substring("/api/v1/items/".Length);
                            string sku = GetStr(body, "sku").Trim();
                            string name = GetStr(body, "name").Trim();
                            string barcode = GetStr(body, "barcode").Trim();
                            if (string.IsNullOrEmpty(barcode)) barcode = sku;
                            string unit = GetStr(body, "unit").Trim();
                            string imageUrl = GetStr(body, "image_url").Trim();
                            double retailPrice = GetDbl(body, "retail_price", GetDbl(body, "selling_price", 0));
                            Execute(db, @"
                                UPDATE items
                                SET sku = COALESCE(NULLIF(?, ''), sku),
                                    barcode = COALESCE(NULLIF(?, ''), barcode),
                                    name = COALESCE(NULLIF(?, ''), name),
                                    unit = COALESCE(NULLIF(?, ''), unit),
                                    retail_price = ?,
                                    image_url = ?
                                WHERE id = ? OR sku = ?
                            ", sku, barcode, name, unit, retailPrice, imageUrl, itemId, itemId);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", itemId } });
                        }
                        if (path.StartsWith("/api/v1/suppliers/"))
                        {
                            string supId = path.Substring("/api/v1/suppliers/".Length);
                            string code = GetStr(body, "code").Trim().ToUpperInvariant();
                            string name = GetStr(body, "name").Trim();
                            string phone = GetStr(body, "phone").Trim();
                            string address = GetStr(body, "address").Trim();
                            Execute(db, @"
                                UPDATE suppliers
                                SET code = COALESCE(NULLIF(?, ''), code),
                                    name = COALESCE(NULLIF(?, ''), name),
                                    phone = ?,
                                    address = ?
                                WHERE id = ? OR code = ?
                            ", code, name, phone, address, supId, supId);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", supId } });
                        }
                        if (path.StartsWith("/api/v1/customers/"))
                        {
                            string custId = Uri.UnescapeDataString(path.Substring("/api/v1/customers/".Length));
                            string code = GetStr(body, "code").Trim().ToUpperInvariant();
                            string name = GetStr(body, "name").Trim();
                            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name))
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Vui lòng nhập Mã KH và Tên khách hàng." } });
                            }
                            var dup = Query(db, "SELECT id FROM customers WHERE UPPER(code) = ? AND id <> ? AND UPPER(code) <> ?", code, custId, custId.ToUpperInvariant());
                            if (dup.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mã khách hàng đã tồn tại." } });
                            }
                            string phone = GetStr(body, "phone").Trim();
                            string address = GetStr(body, "address").Trim();
                            string notes = GetStr(body, "notes").Trim();
                            Execute(db, @"
                                UPDATE customers
                                SET code = ?, name = ?, phone = ?, address = ?, notes = ?
                                WHERE id = ? OR UPPER(code) = ?
                            ", code, name, phone, address, notes, custId, custId.ToUpperInvariant());
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", custId } });
                        }
                        if (path.StartsWith("/api/v1/coupons/"))
                        {
                            string cId = Uri.UnescapeDataString(path.Substring("/api/v1/coupons/".Length));
                            string cErr;
                            Dictionary<string, object> norm = ParseAndValidateCouponInput(body, serializer, out cErr);
                            if (norm == null)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", cErr } });
                            }
                            string code = GetStr(norm, "code");
                            var dup = Query(db, "SELECT id FROM coupons WHERE UPPER(code) = ? AND id <> ? AND UPPER(code) <> ?", code, cId, cId.ToUpperInvariant());
                            if (dup.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mã coupon đã tồn tại." } });
                            }
                            Execute(db, @"
                                UPDATE coupons
                                SET code = ?, discount_type = ?, discount_value = ?, min_order_amount = ?, max_discount_amount = ?,
                                    expires_at = ?, usage_limit = ?, is_active = ?, apply_scope = ?, target_skus = ?, target_receipts = ?, target_customers = ?
                                WHERE id = ? OR UPPER(code) = ?
                            ",
                                code,
                                GetStr(norm, "discount_type"),
                                GetDbl(norm, "discount_value"),
                                GetDbl(norm, "min_order_amount"),
                                GetDbl(norm, "max_discount_amount"),
                                GetStr(norm, "expires_at"),
                                GetInt(norm, "usage_limit"),
                                GetInt(norm, "is_active"),
                                GetStr(norm, "apply_scope"),
                                GetStr(norm, "target_skus"),
                                GetStr(norm, "target_receipts"),
                                GetStr(norm, "target_customers"),
                                cId,
                                cId.ToUpperInvariant());
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", cId } });
                        }
                        if (path.StartsWith("/api/v1/accounts/"))
                        {
                            string accId = Uri.UnescapeDataString(path.Substring("/api/v1/accounts/".Length));
                            string fullName = GetStr(body, "full_name").Trim();
                            string role = GetStr(body, "role", "STAFF").Trim().ToUpperInvariant();
                            if (role != "ADMIN" && role != "STAFF") role = "STAFF";
                            int isActive = GetInt(body, "is_active", 1) == 1 ? 1 : 0;
                            string newPwd = GetStr(body, "password");
                            if (string.IsNullOrEmpty(fullName))
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Vui lòng nhập họ tên tài khoản." } });
                            }
                            var curRows = Query(db, "SELECT id, role, is_active FROM accounts WHERE id = ? OR LOWER(username) = LOWER(?)", accId, accId);
                            if (curRows.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Không tìm thấy tài khoản." } });
                            }
                            string realId = GetStr(curRows[0], "id");
                            if (GetStr(curRows[0], "role") == "ADMIN" && (role != "ADMIN" || isActive != 1))
                            {
                                var adminLeft = Query(db, "SELECT COUNT(1) AS cnt FROM accounts WHERE role = 'ADMIN' AND is_active = 1 AND id <> ?", realId);
                                if ((adminLeft.Count > 0 ? GetInt(adminLeft[0], "cnt", 0) : 0) == 0)
                                {
                                    return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Phải giữ lại ít nhất một tài khoản Quản trị (Admin) đang hoạt động." } });
                                }
                            }
                            if (!string.IsNullOrEmpty(newPwd))
                            {
                                if (newPwd.Length < 4)
                                {
                                    return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mật khẩu mới phải từ 4 ký tự trở lên." } });
                                }
                                Execute(db, "UPDATE accounts SET full_name = ?, role = ?, is_active = ?, password_hash = ? WHERE id = ?",
                                    fullName, role, isActive, HashPassword(newPwd), realId);
                            }
                            else
                            {
                                Execute(db, "UPDATE accounts SET full_name = ?, role = ?, is_active = ? WHERE id = ?",
                                    fullName, role, isActive, realId);
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", realId } });
                        }
                    }

                    if (m == "DELETE")
                    {
                        if (path.StartsWith("/api/v1/accounts/"))
                        {
                            string accId = Uri.UnescapeDataString(path.Substring("/api/v1/accounts/".Length));
                            var curRows = Query(db, "SELECT id, role, is_active FROM accounts WHERE id = ? OR LOWER(username) = LOWER(?)", accId, accId);
                            if (curRows.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Không tìm thấy tài khoản." } });
                            }
                            string realId = GetStr(curRows[0], "id");
                            if (GetStr(curRows[0], "role") == "ADMIN")
                            {
                                var adminLeft = Query(db, "SELECT COUNT(1) AS cnt FROM accounts WHERE role = 'ADMIN' AND is_active = 1 AND id <> ?", realId);
                                if ((adminLeft.Count > 0 ? GetInt(adminLeft[0], "cnt", 0) : 0) == 0)
                                {
                                    return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Không thể xóa tài khoản Quản trị (Admin) cuối cùng." } });
                                }
                            }
                            Execute(db, "DELETE FROM accounts WHERE id = ?", realId);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "deleted", realId } });
                        }
                        if (path.StartsWith("/api/v1/items/"))
                        {
                            string itemId = path.Substring("/api/v1/items/".Length);
                            Execute(db, "DELETE FROM assets WHERE item_id IN (SELECT id FROM items WHERE id = ? OR sku = ?)", itemId, itemId);
                            Execute(db, "DELETE FROM items WHERE id = ? OR sku = ?", itemId, itemId);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "deleted", itemId } });
                        }
                        if (path.StartsWith("/api/v1/sales-orders/") || path.StartsWith("/api/v1/goods-deliveries/"))
                        {
                            string[] segs = path.Split('/');
                            string orderId = segs.Length > 4 ? segs[4] : "";
                            Execute(db, "DELETE FROM goods_delivery_items WHERE gdn_id IN (SELECT id FROM goods_deliveries WHERE id = ? OR code = ?)", orderId, orderId);
                            Execute(db, "DELETE FROM sales_orders WHERE id = ? OR code = ?", orderId, orderId);
                            Execute(db, "DELETE FROM goods_deliveries WHERE id = ? OR code = ?", orderId, orderId);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "deleted", orderId } });
                        }
                        if (path.StartsWith("/api/v1/suppliers/"))
                        {
                            string supId = path.Substring("/api/v1/suppliers/".Length);
                            Execute(db, "DELETE FROM suppliers WHERE id = ? OR code = ?", supId, supId);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "deleted", supId } });
                        }
                        if (path.StartsWith("/api/v1/customers/"))
                        {
                            string custId = Uri.UnescapeDataString(path.Substring("/api/v1/customers/".Length));
                            Execute(db, "DELETE FROM customers WHERE id = ? OR UPPER(code) = ?", custId, custId.ToUpperInvariant());
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "deleted", custId } });
                        }
                        if (path.StartsWith("/api/v1/coupons/"))
                        {
                            string cId = Uri.UnescapeDataString(path.Substring("/api/v1/coupons/".Length));
                            Execute(db, "DELETE FROM coupons WHERE id = ? OR UPPER(code) = ?", cId, cId.ToUpperInvariant());
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "deleted", cId } });
                        }
                        if (path.StartsWith("/api/v1/inbound-orders/"))
                        {
                            string oId = Uri.UnescapeDataString(path.Substring("/api/v1/inbound-orders/".Length));
                            var found = Query(db, "SELECT id FROM inbound_orders WHERE id = ? OR UPPER(code) = ?", oId, oId.ToUpperInvariant());
                            for (int i = 0; i < found.Count; i++)
                            {
                                string realId = GetStr(found[i], "id");
                                Execute(db, "DELETE FROM inbound_order_items WHERE order_id = ?", realId);
                                Execute(db, "DELETE FROM inbound_orders WHERE id = ?", realId);
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "deleted", oId } });
                        }
                        if (path.StartsWith("/api/v1/inbound-receipts/"))
                        {
                            string rId = Uri.UnescapeDataString(path.Substring("/api/v1/inbound-receipts/".Length));
                            var found = Query(db, "SELECT id FROM inbound_receipts WHERE id = ? OR UPPER(code) = ?", rId, rId.ToUpperInvariant());
                            for (int i = 0; i < found.Count; i++)
                            {
                                string realId = GetStr(found[i], "id");
                                Execute(db, "UPDATE assets SET inbound_receipt_id = NULL, inbound_receipt_code = NULL WHERE inbound_receipt_id = ?", realId);
                                Execute(db, "DELETE FROM inbound_receipt_items WHERE receipt_id = ?", realId);
                                Execute(db, "DELETE FROM inbound_receipts WHERE id = ?", realId);
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "deleted", rId } });
                        }
                        if (path.StartsWith("/api/v1/stocktakes/"))
                        {
                            string stId = Uri.UnescapeDataString(path.Substring("/api/v1/stocktakes/".Length));
                            Execute(db, "DELETE FROM stocktake_items WHERE stocktake_id IN (SELECT id FROM stocktakes WHERE id = ? OR code = ?)", stId, stId);
                            Execute(db, "DELETE FROM stocktakes WHERE id = ? OR code = ?", stId, stId);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "deleted", stId } });
                        }
                    }

                    if (m == "POST")
                    {
                        if (path == "/api/v1/accounts/setup-admin")
                        {
                            var cntRows = Query(db, "SELECT COUNT(1) AS cnt FROM accounts");
                            int cnt = cntRows.Count > 0 ? GetInt(cntRows[0], "cnt", 0) : 0;
                            if (cnt > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Hệ thống đã có tài khoản, vui lòng đăng nhập." } });
                            }
                            string username = GetStr(body, "username").Trim();
                            string fullName = GetStr(body, "full_name").Trim();
                            string password = GetStr(body, "password");
                            if (string.IsNullOrEmpty(username) || username.Length < 3 || username.IndexOf(' ') >= 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Tên đăng nhập phải từ 3 ký tự trở lên và không chứa khoảng trắng." } });
                            }
                            if (string.IsNullOrEmpty(fullName))
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Vui lòng nhập họ tên quản trị viên." } });
                            }
                            if (string.IsNullOrEmpty(password) || password.Length < 4)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mật khẩu phải từ 4 ký tự trở lên." } });
                            }
                            string accId = Guid.NewGuid().ToString();
                            string now = DateTime.Now.ToString("s");
                            Execute(db, @"
                                INSERT INTO accounts (id, username, full_name, role, password_hash, is_active, created_at)
                                VALUES (?, ?, ?, 'ADMIN', ?, 1, ?)
                            ", accId, username, fullName, HashPassword(password), now);
                            var accObj = new Dictionary<string, object>
                            {
                                { "id", accId },
                                { "username", username },
                                { "full_name", fullName },
                                { "role", "ADMIN" },
                                { "is_active", 1 },
                                { "created_at", now }
                            };
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "account", accObj } });
                        }
                        if (path == "/api/v1/accounts/login")
                        {
                            string username = GetStr(body, "username").Trim();
                            string password = GetStr(body, "password");
                            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Vui lòng nhập tên đăng nhập và mật khẩu." } });
                            }
                            var accRows = Query(db, "SELECT id, username, full_name, role, password_hash, is_active, created_at FROM accounts WHERE LOWER(username) = LOWER(?)", username);
                            if (accRows.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Tên đăng nhập hoặc mật khẩu không đúng." } });
                            }
                            var acc = accRows[0];
                            if (GetInt(acc, "is_active", 1) != 1)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Tài khoản này đang bị tạm khóa." } });
                            }
                            if (!VerifyPassword(password, GetStr(acc, "password_hash")))
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Tên đăng nhập hoặc mật khẩu không đúng." } });
                            }
                            var safeAcc = new Dictionary<string, object>
                            {
                                { "id", GetStr(acc, "id") },
                                { "username", GetStr(acc, "username") },
                                { "full_name", GetStr(acc, "full_name") },
                                { "role", GetStr(acc, "role", "STAFF") },
                                { "is_active", GetInt(acc, "is_active", 1) },
                                { "created_at", GetStr(acc, "created_at") }
                            };
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "account", safeAcc } });
                        }
                        if (path == "/api/v1/accounts")
                        {
                            string username = GetStr(body, "username").Trim();
                            string fullName = GetStr(body, "full_name").Trim();
                            string role = GetStr(body, "role", "STAFF").Trim().ToUpperInvariant();
                            if (role != "ADMIN" && role != "STAFF") role = "STAFF";
                            int isActive = GetInt(body, "is_active", 1) == 1 ? 1 : 0;
                            string password = GetStr(body, "password");
                            if (string.IsNullOrEmpty(username) || username.Length < 3 || username.IndexOf(' ') >= 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Tên đăng nhập phải từ 3 ký tự trở lên và không chứa khoảng trắng." } });
                            }
                            if (string.IsNullOrEmpty(fullName))
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Vui lòng nhập họ tên." } });
                            }
                            if (string.IsNullOrEmpty(password) || password.Length < 4)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mật khẩu phải từ 4 ký tự trở lên." } });
                            }
                            var dupAcc = Query(db, "SELECT id FROM accounts WHERE LOWER(username) = LOWER(?)", username);
                            if (dupAcc.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Tên đăng nhập đã tồn tại." } });
                            }
                            string accId = Guid.NewGuid().ToString();
                            string now = DateTime.Now.ToString("s");
                            Execute(db, @"
                                INSERT INTO accounts (id, username, full_name, role, password_hash, is_active, created_at)
                                VALUES (?, ?, ?, ?, ?, ?, ?)
                            ", accId, username, fullName, role, HashPassword(password), isActive, now);
                            return serializer.Serialize(new Dictionary<string, object>
                            {
                                { "success", true },
                                { "id", accId },
                                { "username", username },
                                { "full_name", fullName },
                                { "role", role }
                            });
                        }
                        if (path == "/api/v1/items")
                        {
                            string sku = GetStr(body, "sku").Trim();
                            string name = GetStr(body, "name").Trim();
                            if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name)) return null;
                            string barcode = GetStr(body, "barcode").Trim();
                            if (string.IsNullOrEmpty(barcode)) barcode = sku;
                            string unit = GetStr(body, "unit", "Cái").Trim();
                            if (string.IsNullOrEmpty(unit)) unit = "Cái";
                            string imageUrl = GetStr(body, "image_url").Trim();
                            double retailPrice = GetDbl(body, "retail_price", 0);
                            string itemId = Guid.NewGuid().ToString();
                            string now = DateTime.Now.ToString("s");
                            UpsertItem(db, itemId, sku, barcode, name, unit, retailPrice, imageUrl, now);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", itemId } });
                        }

                        if (path == "/api/v1/items/batch")
                        {
                            object[] rawItems = parsedObj as object[];
                            if (rawItems == null && body != null && body.ContainsKey("data"))
                            {
                                rawItems = body["data"] as object[];
                            }
                            int inserted = 0;
                            string now = DateTime.Now.ToString("s");
                            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                            try
                            {
                                if (rawItems != null)
                                {
                                    for (int i = 0; i < rawItems.Length; i++)
                                    {
                                        var it = rawItems[i] as Dictionary<string, object>;
                                        if (it == null) continue;
                                        string sku = GetStr(it, "sku").Trim();
                                        string name = GetStr(it, "name").Trim();
                                        if (string.IsNullOrEmpty(sku) || string.IsNullOrEmpty(name)) continue;
                                        string barcode = GetStr(it, "barcode").Trim();
                                        if (string.IsNullOrEmpty(barcode)) barcode = sku;
                                        string unit = GetStr(it, "unit", "Cái").Trim();
                                        if (string.IsNullOrEmpty(unit)) unit = "Cái";
                                        string imageUrl = GetStr(it, "image_url").Trim();
                                        double retailPrice = GetDbl(it, "retail_price", GetDbl(it, "selling_price", 0));
                                        double costPrice = GetDbl(it, "cost_price", 0);
                                        UpsertItem(db, Guid.NewGuid().ToString(), sku, barcode, name, unit, retailPrice, imageUrl, now);
                                        if (it.ContainsKey("channel_stock") && it["channel_stock"] != null)
                                        {
                                            int channelStock = Math.Max(0, GetInt(it, "channel_stock", 0));
                                            var idRows = Query(db, "SELECT id FROM items WHERE sku = ?", sku);
                                            if (idRows.Count > 0)
                                            {
                                                SyncChannelStockAsset(db, GetStr(idRows[0], "id"), sku, name, channelStock, costPrice, now);
                                            }
                                        }
                                        inserted++;
                                    }
                                }
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "count", inserted } });
                        }

                        if (path == "/api/v1/bins")
                        {
                            string whId = GetStr(body, "warehouse_id");
                            string code = GetStr(body, "code").Trim().ToUpperInvariant();
                            string name = GetStr(body, "name").Trim();
                            if (string.IsNullOrEmpty(name)) name = code;
                            if (string.IsNullOrEmpty(code)) return null;
                            string binId = Guid.NewGuid().ToString();
                            var existing = Query(db, "SELECT id FROM bins WHERE code = ?", code);
                            if (existing.Count > 0)
                            {
                                binId = GetStr(existing[0], "id");
                                Execute(db, "UPDATE bins SET name = ? WHERE id = ?", name, binId);
                            }
                            else
                            {
                                Execute(db, "INSERT INTO bins (id, warehouse_id, zone_id, rack_id, code, name) VALUES (?, ?, ?, ?, ?, ?)",
                                    binId, whId, GetStr(body, "zone_id", null), GetStr(body, "rack_id", null), code, name);
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", binId }, { "code", code }, { "name", name } });
                        }

                        if (path == "/api/v1/assets/batch")
                        {
                            object[] rawAssets = parsedObj as object[];
                            if (rawAssets == null && body != null && body.ContainsKey("data"))
                            {
                                rawAssets = body["data"] as object[];
                            }
                            string now = DateTime.Now.ToString("s");
                            int inserted = 0;

                            var itemRows = Query(db, "SELECT id, sku FROM items");
                            var skuMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var idSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < itemRows.Count; i++)
                            {
                                string idVal = GetStr(itemRows[i], "id");
                                string s = GetStr(itemRows[i], "sku");
                                if (!string.IsNullOrEmpty(idVal)) idSet.Add(idVal);
                                if (!string.IsNullOrEmpty(s)) skuMap[s] = idVal;
                            }

                            var binRows = Query(db, "SELECT id, code FROM bins");
                            var binMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < binRows.Count; i++)
                            {
                                string c = GetStr(binRows[i], "code");
                                if (!string.IsNullOrEmpty(c)) binMap[c] = GetStr(binRows[i], "id");
                            }

                            var existingAssetMap = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            var existingInStockMap = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            if (rawAssets != null && rawAssets.Length > 0)
                            {
                                var batchEpcs = new List<string>();
                                var batchSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                for (int i = 0; i < rawAssets.Length; i++)
                                {
                                    var a = rawAssets[i] as Dictionary<string, object>;
                                    if (a == null) continue;
                                    string epc = GetStr(a, "rfid_epc", GetStr(a, "code")).Trim().ToUpperInvariant();
                                    if (!string.IsNullOrEmpty(epc) && batchSeen.Add(epc)) batchEpcs.Add(epc);
                                }
                                if (batchEpcs.Count > 0)
                                {
                                    var phEpc = new string[batchEpcs.Count];
                                    var epcArgs = new object[batchEpcs.Count];
                                    for (int i = 0; i < batchEpcs.Count; i++)
                                    {
                                        phEpc[i] = "?";
                                        epcArgs[i] = batchEpcs[i];
                                    }
                                    var dupRows = Query(db, "SELECT rfid_epc, status, COALESCE(item_id, '') AS item_id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc IN (" + string.Join(",", phEpc) + ")", epcArgs);
                                    for (int i = 0; i < dupRows.Count; i++)
                                    {
                                        string eVal = GetStr(dupRows[i], "rfid_epc").Trim().ToUpperInvariant();
                                        if (string.IsNullOrEmpty(eVal)) continue;
                                        existingAssetMap[eVal] = dupRows[i];
                                        if (GetStr(dupRows[i], "status").Trim().Equals("IN_STOCK", StringComparison.OrdinalIgnoreCase))
                                        {
                                            existingInStockMap[eVal] = dupRows[i];
                                        }
                                    }
                                }
                                var dupInStock = new List<string>();
                                var conflictItem = new List<string>();
                                for (int i = 0; i < rawAssets.Length; i++)
                                {
                                    var a = rawAssets[i] as Dictionary<string, object>;
                                    if (a == null) continue;
                                    string epc = GetStr(a, "rfid_epc", GetStr(a, "code")).Trim().ToUpperInvariant();
                                    if (string.IsNullOrEmpty(epc) || !existingAssetMap.ContainsKey(epc)) continue;
                                    var exAny = existingAssetMap[epc];
                                    string itemIdCheck = GetStr(a, "item_id").Trim();
                                    if (string.IsNullOrEmpty(itemIdCheck))
                                    {
                                        string skuCheck = GetStr(a, "sku").Trim();
                                        if (!string.IsNullOrEmpty(skuCheck) && skuMap.ContainsKey(skuCheck)) itemIdCheck = skuMap[skuCheck];
                                    }
                                    string exItemId = GetStr(exAny, "item_id").Trim();
                                    if (!string.IsNullOrEmpty(exItemId) && !string.IsNullOrEmpty(itemIdCheck) && !exItemId.Equals(itemIdCheck, StringComparison.OrdinalIgnoreCase))
                                    {
                                        if (!conflictItem.Contains(epc)) conflictItem.Add(epc);
                                        continue;
                                    }
                                    if (!existingInStockMap.ContainsKey(epc)) continue;
                                    int qty = Math.Max(1, GetInt(a, "quantity", 1));
                                    int isBulk = (GetInt(a, "is_bulk", 0) == 1 || GetStr(a, "is_bulk").Equals("true", StringComparison.OrdinalIgnoreCase) || qty > 1) ? 1 : 0;
                                    if (isBulk == 0)
                                    {
                                        if (!dupInStock.Contains(epc)) dupInStock.Add(epc);
                                    }
                                }
                                if (conflictItem.Count > 0)
                                {
                                    string preview = string.Join(", ", conflictItem.GetRange(0, Math.Min(5, conflictItem.Count)).ToArray()) + (conflictItem.Count > 5 ? "..." : "");
                                    return serializer.Serialize(new Dictionary<string, object>
                                    {
                                        { "success", false },
                                        { "error", "Thẻ RFID đã gắn với mặt hàng khác, không thể nhập cho sản phẩm mới: " + preview }
                                    });
                                }
                                if (dupInStock.Count > 0)
                                {
                                    string preview = string.Join(", ", dupInStock.GetRange(0, Math.Min(5, dupInStock.Count)).ToArray()) + (dupInStock.Count > 5 ? "..." : "");
                                    return serializer.Serialize(new Dictionary<string, object>
                                    {
                                        { "success", false },
                                        { "error", "Thẻ RFID đã có trong kho, không thể nhập lại: " + preview },
                                        { "duplicate_epcs", dupInStock }
                                    });
                                }
                            }

                            string receiptId = Guid.NewGuid().ToString();
                            string receiptCode = "PN-PDA-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                            if (Query(db, "SELECT id FROM inbound_receipts WHERE UPPER(code) = ?", receiptCode).Count > 0)
                            {
                                receiptCode = receiptCode + "-" + receiptId.Substring(0, 4).ToUpperInvariant();
                            }
                            string receiptSupplierId = body != null ? GetStr(body, "supplier_id").Trim() : "";
                            string receiptSupplierName = body != null ? GetStr(body, "supplier_name").Trim() : "";
                            string receiptNotes = body != null ? GetStr(body, "notes").Trim() : "";
                            int totalUnits = 0;
                            var receiptLineGroups = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            var receiptLineOrder = new List<string>();

                            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                            try
                            {
                                if (rawAssets != null)
                                {
                                    for (int i = 0; i < rawAssets.Length; i++)
                                    {
                                        var a = rawAssets[i] as Dictionary<string, object>;
                                        if (a == null) continue;
                                        string epc = GetStr(a, "rfid_epc", GetStr(a, "code")).Trim().ToUpperInvariant();
                                        if (string.IsNullOrEmpty(epc)) continue;
                                        string name = GetStr(a, "name", "Sản phẩm #" + epc);
                                        string itemId = GetStr(a, "item_id").Trim();
                                        string sku = GetStr(a, "sku").Trim();
                                        if (string.IsNullOrEmpty(itemId) || !idSet.Contains(itemId))
                                        {
                                            if (!string.IsNullOrEmpty(sku) && skuMap.ContainsKey(sku))
                                            {
                                                itemId = skuMap[sku];
                                            }
                                            else if (!string.IsNullOrEmpty(sku))
                                            {
                                                string newItemId = string.IsNullOrEmpty(itemId) ? Guid.NewGuid().ToString() : itemId;
                                                string baseName = name;
                                                int hashIdx = baseName.LastIndexOf(" #", StringComparison.Ordinal);
                                                if (hashIdx > 0) baseName = baseName.Substring(0, hashIdx).Trim();
                                                if (string.IsNullOrEmpty(baseName)) baseName = sku;
                                                UpsertItem(db, newItemId, sku, sku, baseName, "Cái", 0, now);
                                                itemId = newItemId;
                                                idSet.Add(itemId);
                                                skuMap[sku] = itemId;
                                            }
                                        }
                                        string binId = GetStr(a, "bin_id").Trim();
                                        string bCode = GetStr(a, "bin_code").Trim().ToUpperInvariant();
                                        if (string.IsNullOrEmpty(binId) && !string.IsNullOrEmpty(bCode))
                                        {
                                            if (binMap.ContainsKey(bCode))
                                            {
                                                binId = binMap[bCode];
                                            }
                                            else
                                            {
                                                binId = Guid.NewGuid().ToString();
                                                Execute(db, "INSERT INTO bins (id, warehouse_id, zone_id, rack_id, code, name) VALUES (?, ?, ?, ?, ?, ?)",
                                                    binId, null, null, null, bCode, "Ô kệ " + bCode);
                                                binMap[bCode] = binId;
                                            }
                                        }
                                        string dbBinId = string.IsNullOrEmpty(binId) ? null : binId;
                                        string whId = GetStr(a, "warehouse_id", null);
                                        string status = GetStr(a, "status", "IN_STOCK");
                                        string notes = GetStr(a, "notes", "");
                                        string supId = GetStr(a, "supplier_id", null);
                                        string supName = GetStr(a, "supplier_name", "");
                                        if (string.IsNullOrEmpty(receiptSupplierId) && !string.IsNullOrEmpty(supId)) receiptSupplierId = supId;
                                        if (string.IsNullOrEmpty(receiptSupplierName) && !string.IsNullOrEmpty(supName)) receiptSupplierName = supName;
                                        if (string.IsNullOrEmpty(receiptNotes) && !string.IsNullOrEmpty(notes)) receiptNotes = notes;
                                        int qty = Math.Max(1, GetInt(a, "quantity", 1));
                                        int isBulk = (GetInt(a, "is_bulk", 0) == 1 || GetStr(a, "is_bulk").Equals("true", StringComparison.OrdinalIgnoreCase) || qty > 1) ? 1 : 0;

                                        if (existingInStockMap.ContainsKey(epc) && isBulk == 1)
                                        {
                                            Execute(db, @"
                                                UPDATE assets
                                                SET quantity = COALESCE(quantity, 0) + ?,
                                                    is_bulk = 1,
                                                    bin_id = COALESCE(?, bin_id),
                                                    warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id),
                                                    status = 'IN_STOCK',
                                                    inbound_receipt_id = ?,
                                                    inbound_receipt_code = ?,
                                                    updated_at = ?
                                                WHERE rfid_epc = ?
                                            ", qty, dbBinId, whId, receiptId, receiptCode, now, epc);
                                        }
                                        else
                                        {
                                            var exAsset = Query(db, "SELECT id FROM assets WHERE rfid_epc = ?", epc);
                                            if (exAsset.Count > 0)
                                            {
                                                Execute(db, @"
                                                    UPDATE assets
                                                    SET item_id = COALESCE(NULLIF(?, ''), item_id),
                                                        warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id),
                                                        bin_id = ?,
                                                        quantity = ?,
                                                        is_bulk = ?,
                                                        status = ?,
                                                        notes = ?,
                                                        supplier_id = COALESCE(NULLIF(?, ''), supplier_id),
                                                        supplier_name = COALESCE(NULLIF(?, ''), supplier_name),
                                                        inbound_receipt_id = ?,
                                                        inbound_receipt_code = ?,
                                                        updated_at = ?
                                                    WHERE rfid_epc = ?
                                                ", itemId, whId, dbBinId, qty, isBulk, status, notes, supId, supName, receiptId, receiptCode, now, epc);
                                            }
                                            else
                                            {
                                                Execute(db, @"
                                                    INSERT INTO assets (id, code, name, item_id, warehouse_id, bin_id, serial_number, rfid_epc, quantity, is_bulk, status, notes, supplier_id, supplier_name, inbound_receipt_id, inbound_receipt_code, cost_price, created_at, updated_at)
                                                    VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0, ?, ?)
                                                ", Guid.NewGuid().ToString(), epc, name, itemId, whId, dbBinId, epc, epc, qty, isBulk, status, notes, supId, supName, receiptId, receiptCode, now, now);
                                            }
                                        }
                                        if (!string.IsNullOrEmpty(itemId))
                                        {
                                            string lineKey = itemId + "|" + (dbBinId ?? "") + "|" + bCode;
                                            Dictionary<string, object> grp;
                                            if (!receiptLineGroups.TryGetValue(lineKey, out grp))
                                            {
                                                grp = new Dictionary<string, object>
                                                {
                                                    { "item_id", itemId },
                                                    { "bin_id", dbBinId },
                                                    { "bin_code", bCode },
                                                    { "quantity", 0 },
                                                    { "epcs", new List<string>() }
                                                };
                                                receiptLineGroups[lineKey] = grp;
                                                receiptLineOrder.Add(lineKey);
                                            }
                                            grp["quantity"] = (int)grp["quantity"] + qty;
                                            var grpEpcs = (List<string>)grp["epcs"];
                                            if (!grpEpcs.Contains(epc)) grpEpcs.Add(epc);
                                        }
                                        inserted++;
                                        totalUnits += qty;
                                    }
                                }
                                if (inserted > 0)
                                {
                                    if (string.IsNullOrEmpty(receiptNotes)) receiptNotes = "Nhập kho từ PDA";
                                    string dbRecSupId = string.IsNullOrEmpty(receiptSupplierId) ? null : receiptSupplierId;
                                    Execute(db, @"
                                        INSERT INTO inbound_receipts (id, code, supplier_id, supplier_name, notes, total_items, created_at)
                                        VALUES (?, ?, ?, ?, ?, ?, ?)
                                    ", receiptId, receiptCode, dbRecSupId, receiptSupplierName, receiptNotes, totalUnits, now);
                                    for (int i = 0; i < receiptLineOrder.Count; i++)
                                    {
                                        var grp = receiptLineGroups[receiptLineOrder[i]];
                                        Execute(db, @"
                                            INSERT INTO inbound_receipt_items (id, receipt_id, item_id, bin_id, bin_code, quantity, epcs_json)
                                            VALUES (?, ?, ?, ?, ?, ?, ?)
                                        ", Guid.NewGuid().ToString(), receiptId, GetStr(grp, "item_id"), grp["bin_id"], GetStr(grp, "bin_code"), (int)grp["quantity"], serializer.Serialize(grp["epcs"]));
                                    }
                                }
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }
                            if (inserted > 0 && receiptLineOrder.Count > 0 && KiotVietClient.Instance.IsConfigured)
                            {
                                var itemInfoMap = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                                var iInfoRows = Query(db, "SELECT id, sku, name, COALESCE(cost_price, 0) AS cost_price FROM items");
                                for (int k = 0; k < iInfoRows.Count; k++)
                                {
                                    string iid = GetStr(iInfoRows[k], "id");
                                    if (!string.IsNullOrEmpty(iid)) itemInfoMap[iid] = iInfoRows[k];
                                }
                                string pushSupCode = "";
                                if (!string.IsNullOrEmpty(receiptSupplierId))
                                {
                                    var sRows = Query(db, "SELECT code FROM suppliers WHERE id = ?", receiptSupplierId);
                                    if (sRows.Count > 0) pushSupCode = GetStr(sRows[0], "code");
                                }
                                var kvLines = new List<Dictionary<string, object>>();
                                for (int k = 0; k < receiptLineOrder.Count; k++)
                                {
                                    var grp = receiptLineGroups[receiptLineOrder[k]];
                                    string iid = GetStr(grp, "item_id");
                                    Dictionary<string, object> iInfo;
                                    if (!itemInfoMap.TryGetValue(iid, out iInfo)) continue;
                                    kvLines.Add(new Dictionary<string, object>
                                    {
                                        { "sku", GetStr(iInfo, "sku") },
                                        { "name", GetStr(iInfo, "name") },
                                        { "quantity", (int)grp["quantity"] },
                                        { "cost_price", GetDbl(iInfo, "cost_price", 0) }
                                    });
                                }
                                KiotVietClient.Instance.PushPurchaseOrderInBackground(receiptCode, pushSupCode, receiptSupplierName, receiptNotes, kvLines);
                                SapoClient.Instance.PushPurchaseOrderInBackground(receiptCode, pushSupCode, receiptSupplierName, receiptNotes, kvLines);
                            }
                            return serializer.Serialize(new Dictionary<string, object>
                            {
                                { "success", true },
                                { "count", inserted },
                                { "total_units", totalUnits },
                                { "receipt_id", inserted > 0 ? receiptId : "" },
                                { "receipt_code", inserted > 0 ? receiptCode : "" }
                            });
                        }

                        if (path == "/api/v1/suppliers")
                        {
                            string code = GetStr(body, "code").Trim().ToUpperInvariant();
                            string name = GetStr(body, "name").Trim();
                            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name)) return null;
                            string sid = Guid.NewGuid().ToString();
                            string phone = GetStr(body, "phone").Trim();
                            string address = GetStr(body, "address").Trim();
                            string now = DateTime.Now.ToString("s");
                            var exSup = Query(db, "SELECT id FROM suppliers WHERE code = ?", code);
                            if (exSup.Count > 0)
                            {
                                sid = GetStr(exSup[0], "id");
                                Execute(db, "UPDATE suppliers SET name = ?, phone = ?, address = ? WHERE id = ?", name, phone, address, sid);
                            }
                            else
                            {
                                Execute(db, "INSERT INTO suppliers (id, code, name, phone, address, created_at) VALUES (?, ?, ?, ?, ?, ?)",
                                    sid, code, name, phone, address, now);
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", sid }, { "code", code }, { "name", name } });
                        }

                        if (path == "/api/v1/customers")
                        {
                            string code = GetStr(body, "code").Trim().ToUpperInvariant();
                            string name = GetStr(body, "name").Trim();
                            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name))
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Vui lòng nhập Mã KH và Tên khách hàng." } });
                            }
                            var exCust = Query(db, "SELECT id FROM customers WHERE UPPER(code) = ?", code);
                            if (exCust.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mã khách hàng đã tồn tại." } });
                            }
                            string cid = Guid.NewGuid().ToString();
                            string phone = GetStr(body, "phone").Trim();
                            string address = GetStr(body, "address").Trim();
                            string notes = GetStr(body, "notes").Trim();
                            string now = DateTime.Now.ToString("s");
                            Execute(db, "INSERT INTO customers (id, code, name, phone, address, notes, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                                cid, code, name, phone, address, notes, now);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", cid }, { "code", code }, { "name", name } });
                        }

                        if (path == "/api/v1/inbound-orders")
                        {
                            string code = GetStr(body, "code").Trim().ToUpperInvariant();
                            if (string.IsNullOrEmpty(code)) code = "PO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                            if (Query(db, "SELECT id FROM inbound_orders WHERE UPPER(code) = ?", code).Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mã đơn PO " + code + " đã tồn tại." } });
                            }
                            string supplierId = GetStr(body, "supplier_id").Trim();
                            string supplierName = GetStr(body, "supplier_name").Trim();
                            string notes = GetStr(body, "notes").Trim();
                            object[] rawItems = null;
                            if (body != null && body.ContainsKey("items")) rawItems = body["items"] as object[];
                            if (rawItems == null && body != null && body.ContainsKey("lines")) rawItems = body["lines"] as object[];
                            if (rawItems == null || rawItems.Length == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Đơn PO phải có ít nhất 1 dòng sản phẩm." } });
                            }

                            string now = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
                            var allItemsRows = Query(db, "SELECT id, sku, name FROM items");
                            var itemIdBySku = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var itemNameBySku = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < allItemsRows.Count; i++)
                            {
                                string s = GetStr(allItemsRows[i], "sku").Trim().ToUpperInvariant();
                                if (!string.IsNullOrEmpty(s))
                                {
                                    itemIdBySku[s] = GetStr(allItemsRows[i], "id");
                                    itemNameBySku[s] = GetStr(allItemsRows[i], "name");
                                }
                            }

                            var merged = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            var orderKeys = new List<string>();
                            for (int i = 0; i < rawItems.Length; i++)
                            {
                                var it = rawItems[i] as Dictionary<string, object>;
                                if (it == null) continue;
                                string sku = GetStr(it, "sku").Trim();
                                if (string.IsNullOrEmpty(sku)) continue;
                                string skuKey = sku.ToUpperInvariant();
                                string name = GetStr(it, "name").Trim();
                                if (string.IsNullOrEmpty(name)) name = GetStr(it, "product_name").Trim();
                                int qty = GetInt(it, "required_qty", 0);
                                if (qty <= 0) qty = GetInt(it, "quantity", 1);
                                if (qty < 1) qty = 1;
                                var expEpcs = new List<string>();
                                var expSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                object[] rawExp = it.ContainsKey("expected_epcs") ? (it["expected_epcs"] as object[]) : (it.ContainsKey("epcs") ? (it["epcs"] as object[]) : null);
                                if (rawExp != null)
                                {
                                    for (int j = 0; j < rawExp.Length; j++)
                                    {
                                        string ev = Convert.ToString(rawExp[j] ?? "").Trim().ToUpperInvariant();
                                        if (!string.IsNullOrEmpty(ev) && expSeen.Add(ev)) expEpcs.Add(ev);
                                    }
                                }
                                if (expEpcs.Count > 0 && qty < expEpcs.Count) qty = expEpcs.Count;
                                if (!merged.ContainsKey(skuKey))
                                {
                                    orderKeys.Add(skuKey);
                                    merged[skuKey] = new Dictionary<string, object>
                                    {
                                        { "item_id", GetStr(it, "item_id").Trim() },
                                        { "sku", sku },
                                        { "name", name },
                                        { "required_qty", qty },
                                        { "expected_epcs", expEpcs }
                                    };
                                }
                                else
                                {
                                    var entry = merged[skuKey];
                                    entry["required_qty"] = Convert.ToInt32(entry["required_qty"]) + qty;
                                    if (string.IsNullOrEmpty(Convert.ToString(entry["name"])) && !string.IsNullOrEmpty(name)) entry["name"] = name;
                                    var existingE = entry["expected_epcs"] as List<string>;
                                    var existingSet = new HashSet<string>(existingE, StringComparer.OrdinalIgnoreCase);
                                    for (int j = 0; j < expEpcs.Count; j++)
                                    {
                                        if (existingSet.Add(expEpcs[j])) existingE.Add(expEpcs[j]);
                                    }
                                }
                            }
                            if (orderKeys.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Không có dòng sản phẩm hợp lệ (thiếu mã SKU)." } });
                            }

                            string orderId = Guid.NewGuid().ToString();
                            int totalRequired = 0;
                            Execute(db, "BEGIN IMMEDIATE");
                            try
                            {
                                for (int i = 0; i < orderKeys.Count; i++)
                                {
                                    string skuKey = orderKeys[i];
                                    var entry = merged[skuKey];
                                    string sku = Convert.ToString(entry["sku"]);
                                    string name = Convert.ToString(entry["name"]);
                                    if (itemIdBySku.ContainsKey(skuKey))
                                    {
                                        entry["item_id"] = itemIdBySku[skuKey];
                                        if (string.IsNullOrEmpty(name)) entry["name"] = itemNameBySku[skuKey];
                                    }
                                    else
                                    {
                                        string newItemId = Guid.NewGuid().ToString();
                                        string itemName = string.IsNullOrEmpty(name) ? sku : name;
                                        Execute(db, "INSERT INTO items (id, sku, barcode, name, unit, retail_price, cost_price, image_url, created_at) VALUES (?, ?, ?, ?, 'Cái', 0, 0, '', ?)",
                                            newItemId, sku, sku, itemName, now);
                                        entry["item_id"] = newItemId;
                                        entry["name"] = itemName;
                                        itemIdBySku[skuKey] = newItemId;
                                        itemNameBySku[skuKey] = itemName;
                                    }
                                    totalRequired += Convert.ToInt32(entry["required_qty"]);
                                }
                                Execute(db, "INSERT INTO inbound_orders (id, code, supplier_id, supplier_name, notes, status, total_required, total_received, created_at) VALUES (?, ?, ?, ?, ?, 'PENDING', ?, 0, ?)",
                                    orderId, code, string.IsNullOrEmpty(supplierId) ? null : (object)supplierId, supplierName, notes, totalRequired, now);
                                for (int i = 0; i < orderKeys.Count; i++)
                                {
                                    var entry = merged[orderKeys[i]];
                                    Execute(db, "INSERT INTO inbound_order_items (id, order_id, item_id, sku, name, required_qty, received_qty, expected_epcs_json, received_epcs_json) VALUES (?, ?, ?, ?, ?, ?, 0, ?, '[]')",
                                        Guid.NewGuid().ToString(), orderId, Convert.ToString(entry["item_id"]), Convert.ToString(entry["sku"]), Convert.ToString(entry["name"]),
                                        Convert.ToInt32(entry["required_qty"]), serializer.Serialize(entry["expected_epcs"]));
                                }
                                Execute(db, "COMMIT");
                            }
                            catch
                            {
                                try { Execute(db, "ROLLBACK"); } catch { }
                                throw;
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", orderId }, { "code", code }, { "total_required", totalRequired } });
                        }

                        if (path.StartsWith("/api/v1/inbound-orders/") && path.EndsWith("/receive"))
                        {
                            string ordId = Uri.UnescapeDataString(path.Substring("/api/v1/inbound-orders/".Length, path.Length - "/api/v1/inbound-orders/".Length - "/receive".Length));
                            var ordRows = Query(db, "SELECT id, code, COALESCE(supplier_id, '') AS supplier_id, COALESCE(supplier_name, '') AS supplier_name, COALESCE(status, 'PENDING') AS status, total_required, total_received FROM inbound_orders WHERE id = ? OR UPPER(code) = ?",
                                ordId, ordId.ToUpperInvariant());
                            if (ordRows.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Không tìm thấy đơn PO." } });
                            }
                            var ordRow = ordRows[0];
                            if (GetStr(ordRow, "status").Trim().ToUpperInvariant() == "COMPLETED")
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Đơn PO này đã hoàn tất nhập kho." } });
                            }
                            string realOrdId = GetStr(ordRow, "id");
                            string poCode = GetStr(ordRow, "code");
                            string supplierId = GetStr(body, "supplier_id").Trim();
                            if (string.IsNullOrEmpty(supplierId)) supplierId = GetStr(ordRow, "supplier_id").Trim();
                            string supplierName = GetStr(body, "supplier_name").Trim();
                            if (string.IsNullOrEmpty(supplierName)) supplierName = GetStr(ordRow, "supplier_name").Trim();
                            string notes = GetStr(body, "notes").Trim();
                            if (string.IsNullOrEmpty(notes)) notes = "Nhập kho theo PO " + poCode;
                            string defaultWhId = GetStr(body, "warehouse_id").Trim();
                            if (string.IsNullOrEmpty(defaultWhId))
                            {
                                var whDef = Query(db, "SELECT id FROM warehouses ORDER BY created_at ASC LIMIT 1");
                                if (whDef.Count > 0) defaultWhId = GetStr(whDef[0], "id").Trim();
                            }
                            object[] rawLines = (body != null && body.ContainsKey("lines")) ? (body["lines"] as object[]) : null;

                            var poItems = Query(db, "SELECT id, COALESCE(item_id, '') AS item_id, sku, name, required_qty, received_qty, COALESCE(received_epcs_json, '[]') AS received_epcs_json FROM inbound_order_items WHERE order_id = ?", realOrdId);
                            var poBySku = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            var poByItemId = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < poItems.Count; i++)
                            {
                                string s = GetStr(poItems[i], "sku").Trim().ToUpperInvariant();
                                string iid = GetStr(poItems[i], "item_id").Trim();
                                if (!string.IsNullOrEmpty(s)) poBySku[s] = poItems[i];
                                if (!string.IsNullOrEmpty(iid)) poByItemId[iid] = poItems[i];
                            }

                            var allItemsRows = Query(db, "SELECT id, sku, name FROM items");
                            var itemBySku = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var itemLabelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < allItemsRows.Count; i++)
                            {
                                string iid = GetStr(allItemsRows[i], "id");
                                string isku = GetStr(allItemsRows[i], "sku").Trim();
                                string iname = GetStr(allItemsRows[i], "name").Trim();
                                if (!string.IsNullOrEmpty(isku)) itemBySku[isku.ToUpperInvariant()] = iid;
                                itemLabelMap[iid] = string.IsNullOrEmpty(isku) ? iname : (isku + " · " + iname);
                            }
                            var allBinsRows = Query(db, "SELECT id, code, COALESCE(warehouse_id, '') AS warehouse_id FROM bins");
                            var binByCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var binCodeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var binWhMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < allBinsRows.Count; i++)
                            {
                                string bid = GetStr(allBinsRows[i], "id");
                                string bcode = GetStr(allBinsRows[i], "code").Trim();
                                if (!string.IsNullOrEmpty(bcode)) binByCode[bcode.ToUpperInvariant()] = bid;
                                binCodeMap[bid] = bcode;
                                binWhMap[bid] = GetStr(allBinsRows[i], "warehouse_id").Trim();
                            }

                            var preparedLines = new List<Dictionary<string, object>>();
                            var globalEpcSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            var allEpcsList = new List<string>();
                            int totalReceiptQty = 0;
                            if (rawLines != null)
                            {
                                for (int i = 0; i < rawLines.Length; i++)
                                {
                                    var line = rawLines[i] as Dictionary<string, object>;
                                    if (line == null) continue;
                                    string itemId = GetStr(line, "item_id").Trim();
                                    string sku = GetStr(line, "sku").Trim().ToUpperInvariant();
                                    if (string.IsNullOrEmpty(itemId) && !string.IsNullOrEmpty(sku) && itemBySku.ContainsKey(sku)) itemId = itemBySku[sku];
                                    if (string.IsNullOrEmpty(itemId)) continue;
                                    string binId = GetStr(line, "bin_id").Trim();
                                    string binCode = GetStr(line, "bin_code").Trim().ToUpperInvariant();
                                    if (string.IsNullOrEmpty(binId) && !string.IsNullOrEmpty(binCode) && binByCode.ContainsKey(binCode)) binId = binByCode[binCode];
                                    if (string.IsNullOrEmpty(binCode) && !string.IsNullOrEmpty(binId) && binCodeMap.ContainsKey(binId)) binCode = binCodeMap[binId];
                                    string whId = GetStr(line, "warehouse_id").Trim();
                                    if (string.IsNullOrEmpty(whId) && !string.IsNullOrEmpty(binId) && binWhMap.ContainsKey(binId)) whId = binWhMap[binId];
                                    if (string.IsNullOrEmpty(whId)) whId = defaultWhId;

                                    var lineEpcs = new List<string>();
                                    var lineEntries = new List<Dictionary<string, object>>();
                                    object[] rawEpcItems = line.ContainsKey("epc_items") ? (line["epc_items"] as object[]) : null;
                                    if (rawEpcItems != null && rawEpcItems.Length > 0)
                                    {
                                        for (int j = 0; j < rawEpcItems.Length; j++)
                                        {
                                            var entry = rawEpcItems[j] as Dictionary<string, object>;
                                            if (entry == null) continue;
                                            string epc = GetStr(entry, "epc").Trim().ToUpperInvariant();
                                            if (string.IsNullOrEmpty(epc)) epc = GetStr(entry, "rfid_epc").Trim().ToUpperInvariant();
                                            if (string.IsNullOrEmpty(epc) || !globalEpcSeen.Add(epc)) continue;
                                            int qty = Math.Max(1, GetInt(entry, "quantity", 1));
                                            int isBulk = (GetInt(entry, "is_bulk", 0) == 1 || qty > 1 || string.Equals(GetStr(entry, "is_bulk"), "true", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
                                            lineEpcs.Add(epc);
                                            lineEntries.Add(new Dictionary<string, object> { { "epc", epc }, { "quantity", qty }, { "is_bulk", isBulk } });
                                            allEpcsList.Add(epc);
                                        }
                                    }
                                    else
                                    {
                                        object[] rawEpcs = line.ContainsKey("epcs") ? (line["epcs"] as object[]) : null;
                                        if (rawEpcs != null)
                                        {
                                            for (int j = 0; j < rawEpcs.Length; j++)
                                            {
                                                string epc = Convert.ToString(rawEpcs[j] ?? "").Trim().ToUpperInvariant();
                                                if (string.IsNullOrEmpty(epc) || !globalEpcSeen.Add(epc)) continue;
                                                lineEpcs.Add(epc);
                                                lineEntries.Add(new Dictionary<string, object> { { "epc", epc }, { "quantity", 1 }, { "is_bulk", 0 } });
                                                allEpcsList.Add(epc);
                                            }
                                        }
                                    }
                                    if (lineEntries.Count == 0) continue;
                                    int lineQty = 0;
                                    for (int j = 0; j < lineEntries.Count; j++) lineQty += Convert.ToInt32(lineEntries[j]["quantity"]);
                                    totalReceiptQty += lineQty;
                                    preparedLines.Add(new Dictionary<string, object>
                                    {
                                        { "item_id", itemId },
                                        { "sku", sku },
                                        { "bin_id", binId },
                                        { "bin_code", binCode },
                                        { "warehouse_id", whId },
                                        { "epcs", lineEpcs },
                                        { "epc_entries", lineEntries },
                                        { "total_qty", lineQty }
                                    });
                                }
                            }
                            if (preparedLines.Count == 0 || allEpcsList.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Chưa có thẻ RFID nào để xác nhận nhập theo PO." } });
                            }

                            var existingMap = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            var phParts = new string[allEpcsList.Count];
                            var epcParams = new object[allEpcsList.Count];
                            for (int i = 0; i < allEpcsList.Count; i++) { phParts[i] = "?"; epcParams[i] = allEpcsList[i]; }
                            var exRows = Query(db, "SELECT rfid_epc, status, COALESCE(item_id, '') AS item_id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc IN (" + string.Join(",", phParts) + ")", epcParams);
                            for (int i = 0; i < exRows.Count; i++) existingMap[GetStr(exRows[i], "rfid_epc").ToUpperInvariant()] = exRows[i];

                            var inStockEpcs = new List<string>();
                            var conflictEpcs = new List<string>();
                            for (int i = 0; i < preparedLines.Count; i++)
                            {
                                string plItemId = Convert.ToString(preparedLines[i]["item_id"]);
                                var entries = preparedLines[i]["epc_entries"] as List<Dictionary<string, object>>;
                                for (int j = 0; j < entries.Count; j++)
                                {
                                    string epcVal = Convert.ToString(entries[j]["epc"]);
                                    if (!existingMap.ContainsKey(epcVal)) continue;
                                    var ex = existingMap[epcVal];
                                    string exItem = GetStr(ex, "item_id").Trim();
                                    if (!string.IsNullOrEmpty(exItem) && !string.IsNullOrEmpty(plItemId) && !string.Equals(exItem, plItemId, StringComparison.OrdinalIgnoreCase))
                                    {
                                        if (!conflictEpcs.Contains(epcVal)) conflictEpcs.Add(epcVal);
                                        continue;
                                    }
                                    if (string.Equals(GetStr(ex, "status").Trim(), "IN_STOCK", StringComparison.OrdinalIgnoreCase) && Convert.ToInt32(entries[j]["is_bulk"]) == 0)
                                    {
                                        if (!inStockEpcs.Contains(epcVal)) inStockEpcs.Add(epcVal);
                                    }
                                }
                            }
                            if (conflictEpcs.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Thẻ RFID đã gắn với mặt hàng khác: " + string.Join(", ", conflictEpcs.GetRange(0, Math.Min(5, conflictEpcs.Count)).ToArray()) } });
                            }
                            if (inStockEpcs.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Thẻ RFID đã có trong kho, không thể nhập lại: " + string.Join(", ", inStockEpcs.GetRange(0, Math.Min(5, inStockEpcs.Count)).ToArray()) } });
                            }

                            string receiptId = Guid.NewGuid().ToString();
                            string now = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
                            string receiptCode = "PN-" + poCode + "-" + DateTime.Now.ToString("HHmmss");
                            if (Query(db, "SELECT id FROM inbound_receipts WHERE UPPER(code) = ?", receiptCode.ToUpperInvariant()).Count > 0)
                            {
                                receiptCode = receiptCode + "-" + receiptId.Substring(0, 4).ToUpperInvariant();
                            }
                            object dbSupplierId = string.IsNullOrEmpty(supplierId) ? null : (object)supplierId;
                            int newTotalReceived = GetInt(ordRow, "total_received", 0) + totalReceiptQty;
                            int totalReq = GetInt(ordRow, "total_required", 0);
                            string newStatus = (totalReq > 0 && newTotalReceived >= totalReq) ? "COMPLETED" : "PROCESSING";

                            Execute(db, "BEGIN IMMEDIATE");
                            try
                            {
                                Execute(db, "INSERT INTO inbound_receipts (id, code, supplier_id, supplier_name, notes, total_items, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                                    receiptId, receiptCode, dbSupplierId, supplierName, notes, totalReceiptQty, now);
                                for (int i = 0; i < preparedLines.Count; i++)
                                {
                                    var pl = preparedLines[i];
                                    string itemId = Convert.ToString(pl["item_id"]);
                                    string binId = Convert.ToString(pl["bin_id"]);
                                    object dbBinId = string.IsNullOrEmpty(binId) ? null : (object)binId;
                                    string dbWhId = Convert.ToString(pl["warehouse_id"]);
                                    if (string.IsNullOrEmpty(dbWhId)) dbWhId = defaultWhId;
                                    string itemLabel = itemLabelMap.ContainsKey(itemId) ? itemLabelMap[itemId] : itemId;
                                    var lineEpcs = pl["epcs"] as List<string>;
                                    int lineQty = Convert.ToInt32(pl["total_qty"]);
                                    Execute(db, "INSERT INTO inbound_receipt_items (id, receipt_id, item_id, bin_id, bin_code, quantity, epcs_json) VALUES (?, ?, ?, ?, ?, ?, ?)",
                                        Guid.NewGuid().ToString(), receiptId, itemId, dbBinId, Convert.ToString(pl["bin_code"]), lineQty, serializer.Serialize(lineEpcs));

                                    var entries = pl["epc_entries"] as List<Dictionary<string, object>>;
                                    for (int j = 0; j < entries.Count; j++)
                                    {
                                        string epc = Convert.ToString(entries[j]["epc"]);
                                        int qty = Convert.ToInt32(entries[j]["quantity"]);
                                        int isBulk = Convert.ToInt32(entries[j]["is_bulk"]);
                                        string assetName = itemLabel + " #" + epc;
                                        if (existingMap.ContainsKey(epc))
                                        {
                                            var ex = existingMap[epc];
                                            if (isBulk == 1 && string.Equals(GetStr(ex, "status").Trim(), "IN_STOCK", StringComparison.OrdinalIgnoreCase))
                                            {
                                                Execute(db, "UPDATE assets SET item_id = ?, name = ?, warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id), bin_id = COALESCE(?, bin_id), quantity = COALESCE(quantity, 0) + ?, is_bulk = 1, status = 'IN_STOCK', notes = ?, supplier_id = COALESCE(NULLIF(?, ''), supplier_id), supplier_name = COALESCE(NULLIF(?, ''), supplier_name), inbound_receipt_id = ?, inbound_receipt_code = ?, updated_at = ? WHERE rfid_epc = ?",
                                                    itemId, assetName, dbWhId, dbBinId, qty, notes, dbSupplierId, supplierName, receiptId, receiptCode, now, epc);
                                            }
                                            else
                                            {
                                                Execute(db, "UPDATE assets SET item_id = ?, name = ?, warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id), bin_id = ?, quantity = ?, is_bulk = ?, status = 'IN_STOCK', notes = ?, supplier_id = COALESCE(NULLIF(?, ''), supplier_id), supplier_name = COALESCE(NULLIF(?, ''), supplier_name), inbound_receipt_id = ?, inbound_receipt_code = ?, updated_at = ? WHERE rfid_epc = ?",
                                                    itemId, assetName, dbWhId, dbBinId, qty, isBulk, notes, dbSupplierId, supplierName, receiptId, receiptCode, now, epc);
                                            }
                                        }
                                        else
                                        {
                                            Execute(db, "INSERT INTO assets (id, code, name, item_id, warehouse_id, bin_id, serial_number, rfid_epc, quantity, is_bulk, status, notes, supplier_id, supplier_name, inbound_receipt_id, inbound_receipt_code, cost_price, created_at, updated_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'IN_STOCK', ?, ?, ?, ?, ?, 0, ?, ?)",
                                                Guid.NewGuid().ToString(), epc, assetName, itemId, dbWhId, dbBinId, epc, epc, qty, isBulk, notes, dbSupplierId, supplierName, receiptId, receiptCode, now, now);
                                        }
                                    }

                                    Dictionary<string, object> poLine = null;
                                    if (poByItemId.ContainsKey(itemId)) poLine = poByItemId[itemId];
                                    else if (poBySku.ContainsKey(Convert.ToString(pl["sku"]))) poLine = poBySku[Convert.ToString(pl["sku"])];
                                    if (poLine != null)
                                    {
                                        var prevList = new List<string>();
                                        try
                                        {
                                            var arr = serializer.Deserialize<object[]>(GetStr(poLine, "received_epcs_json"));
                                            if (arr != null) for (int k = 0; k < arr.Length; k++) prevList.Add(Convert.ToString(arr[k] ?? ""));
                                        }
                                        catch { }
                                        var seenM = new HashSet<string>(prevList, StringComparer.OrdinalIgnoreCase);
                                        for (int k = 0; k < lineEpcs.Count; k++) if (seenM.Add(lineEpcs[k])) prevList.Add(lineEpcs[k]);
                                        int newRecQty = GetInt(poLine, "received_qty", 0) + lineQty;
                                        poLine["received_qty"] = newRecQty;
                                        string mergedJson = serializer.Serialize(prevList);
                                        poLine["received_epcs_json"] = mergedJson;
                                        Execute(db, "UPDATE inbound_order_items SET received_qty = ?, received_epcs_json = ? WHERE id = ?",
                                            newRecQty, mergedJson, GetStr(poLine, "id"));
                                    }
                                }
                                Execute(db, "UPDATE inbound_orders SET total_received = ?, status = ? WHERE id = ?",
                                    newTotalReceived, newStatus, realOrdId);
                                Execute(db, "COMMIT");
                            }
                            catch
                            {
                                try { Execute(db, "ROLLBACK"); } catch { }
                                throw;
                            }
                            return serializer.Serialize(new Dictionary<string, object>
                            {
                                { "success", true },
                                { "receipt_id", receiptId },
                                { "code", receiptCode },
                                { "po_code", poCode },
                                { "order_status", newStatus },
                                { "total_items", totalReceiptQty },
                                { "total_received", newTotalReceived },
                                { "total_required", totalReq }
                            });
                        }

                        if (path == "/api/v1/inbound-orders")
                        {
                            string code = GetStr(body, "code").Trim().ToUpperInvariant();
                            if (string.IsNullOrEmpty(code)) code = "PO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                            var dupPo = Query(db, "SELECT id FROM inbound_orders WHERE UPPER(code) = ?", code);
                            if (dupPo.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mã đơn PO " + code + " đã tồn tại." } });
                            }
                            string supplierId = GetStr(body, "supplier_id").Trim();
                            string supplierName = GetStr(body, "supplier_name").Trim();
                            string notes = GetStr(body, "notes").Trim();
                            object[] rawItems = (body != null && body.ContainsKey("items")) ? (body["items"] as object[]) : ((body != null && body.ContainsKey("lines")) ? (body["lines"] as object[]) : null);
                            if (rawItems == null || rawItems.Length == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Đơn PO phải có ít nhất 1 dòng sản phẩm." } });
                            }
                            string now = DateTime.Now.ToString("s");
                            var allItems = Query(db, "SELECT id, sku, name FROM items");
                            var itemIdBySku = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var itemNameBySku = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < allItems.Count; i++)
                            {
                                string s = GetStr(allItems[i], "sku").Trim();
                                if (!string.IsNullOrEmpty(s))
                                {
                                    itemIdBySku[s] = GetStr(allItems[i], "id");
                                    itemNameBySku[s] = GetStr(allItems[i], "name");
                                }
                            }
                            var merged = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            var orderKeys = new List<string>();
                            for (int i = 0; i < rawItems.Length; i++)
                            {
                                var it = rawItems[i] as Dictionary<string, object>;
                                if (it == null) continue;
                                string sku = GetStr(it, "sku").Trim();
                                if (string.IsNullOrEmpty(sku)) continue;
                                string name = GetStr(it, "name").Trim();
                                if (string.IsNullOrEmpty(name)) name = GetStr(it, "product_name").Trim();
                                int qty = GetInt(it, "required_qty", 0);
                                if (qty <= 0) qty = GetInt(it, "quantity", 1);
                                if (qty < 1) qty = 1;
                                var expList = new List<string>();
                                var rawExp = it.ContainsKey("expected_epcs") ? (it["expected_epcs"] as object[]) : (it.ContainsKey("epcs") ? (it["epcs"] as object[]) : null);
                                if (rawExp != null)
                                {
                                    for (int k = 0; k < rawExp.Length; k++)
                                    {
                                        string ep = (rawExp[k] != null ? rawExp[k].ToString() : "").Trim().ToUpperInvariant();
                                        if (!string.IsNullOrEmpty(ep) && !expList.Contains(ep)) expList.Add(ep);
                                    }
                                }
                                if (expList.Count > qty) qty = expList.Count;
                                Dictionary<string, object> entry;
                                if (!merged.TryGetValue(sku, out entry))
                                {
                                    orderKeys.Add(sku);
                                    entry = new Dictionary<string, object>
                                    {
                                        { "sku", sku },
                                        { "name", name },
                                        { "required_qty", qty },
                                        { "expected_epcs", expList }
                                    };
                                    merged[sku] = entry;
                                }
                                else
                                {
                                    entry["required_qty"] = ((int)entry["required_qty"]) + qty;
                                    if (string.IsNullOrEmpty((string)entry["name"]) && !string.IsNullOrEmpty(name)) entry["name"] = name;
                                    var curExp = (List<string>)entry["expected_epcs"];
                                    for (int k = 0; k < expList.Count; k++)
                                    {
                                        if (!curExp.Contains(expList[k])) curExp.Add(expList[k]);
                                    }
                                }
                            }
                            if (orderKeys.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Không có dòng sản phẩm hợp lệ (thiếu mã SKU)." } });
                            }
                            string orderId = Guid.NewGuid().ToString();
                            int totalRequired = 0;
                            ExecNonQueryInternal(db, "BEGIN IMMEDIATE;");
                            try
                            {
                                for (int i = 0; i < orderKeys.Count; i++)
                                {
                                    var entry = merged[orderKeys[i]];
                                    string sku = (string)entry["sku"];
                                    string name = (string)entry["name"];
                                    string resolvedId;
                                    if (itemIdBySku.TryGetValue(sku, out resolvedId))
                                    {
                                        entry["item_id"] = resolvedId;
                                        if (string.IsNullOrEmpty(name) && itemNameBySku.ContainsKey(sku)) entry["name"] = itemNameBySku[sku];
                                    }
                                    else
                                    {
                                        string newItemId = Guid.NewGuid().ToString();
                                        string finalName = string.IsNullOrEmpty(name) ? sku : name;
                                        Execute(db, "INSERT INTO items (id, sku, barcode, name, unit, retail_price, cost_price, image_url, created_at) VALUES (?, ?, ?, ?, 'Cái', 0, 0, '', ?)",
                                            newItemId, sku, sku, finalName, now);
                                        entry["item_id"] = newItemId;
                                        entry["name"] = finalName;
                                        itemIdBySku[sku] = newItemId;
                                    }
                                    totalRequired += (int)entry["required_qty"];
                                }
                                Execute(db, "INSERT INTO inbound_orders (id, code, supplier_id, supplier_name, notes, status, total_required, total_received, created_at) VALUES (?, ?, ?, ?, ?, 'PENDING', ?, 0, ?)",
                                    orderId, code, string.IsNullOrEmpty(supplierId) ? null : (object)supplierId, supplierName, notes, totalRequired, now);
                                for (int i = 0; i < orderKeys.Count; i++)
                                {
                                    var entry = merged[orderKeys[i]];
                                    Execute(db, "INSERT INTO inbound_order_items (id, order_id, item_id, sku, name, required_qty, received_qty, expected_epcs_json, received_epcs_json) VALUES (?, ?, ?, ?, ?, ?, 0, ?, '[]')",
                                        Guid.NewGuid().ToString(), orderId, (string)entry["item_id"], (string)entry["sku"], (string)entry["name"], (int)entry["required_qty"], serializer.Serialize(entry["expected_epcs"]));
                                }
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", orderId }, { "code", code }, { "total_required", totalRequired } });
                        }

                        if (path.StartsWith("/api/v1/inbound-orders/") && path.EndsWith("/receive"))
                        {
                            string oId = Uri.UnescapeDataString(path.Substring("/api/v1/inbound-orders/".Length, path.Length - "/api/v1/inbound-orders/".Length - "/receive".Length));
                            var ordRows = Query(db, "SELECT id, code, COALESCE(supplier_id, '') AS supplier_id, COALESCE(supplier_name, '') AS supplier_name, COALESCE(status, 'PENDING') AS status, total_required, total_received FROM inbound_orders WHERE id = ? OR UPPER(code) = ?", oId, oId.ToUpperInvariant());
                            if (ordRows.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Không tìm thấy đơn PO." } });
                            }
                            var ord = ordRows[0];
                            if (GetStr(ord, "status").ToUpperInvariant() == "COMPLETED")
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Đơn PO này đã hoàn tất nhập kho." } });
                            }
                            string realOrdId = GetStr(ord, "id");
                            string poCode = GetStr(ord, "code");
                            string supplierId = GetStr(body, "supplier_id").Trim();
                            if (string.IsNullOrEmpty(supplierId)) supplierId = GetStr(ord, "supplier_id");
                            string supplierName = GetStr(body, "supplier_name").Trim();
                            if (string.IsNullOrEmpty(supplierName)) supplierName = GetStr(ord, "supplier_name");
                            string notes = GetStr(body, "notes").Trim();
                            if (string.IsNullOrEmpty(notes)) notes = "Nhập kho theo PO " + poCode;
                            var whRows = Query(db, "SELECT id FROM warehouses ORDER BY created_at ASC LIMIT 1");
                            string defaultWhId = GetStr(body, "warehouse_id").Trim();
                            if (string.IsNullOrEmpty(defaultWhId) && whRows.Count > 0) defaultWhId = GetStr(whRows[0], "id");
                            object[] rawLines = (body != null && body.ContainsKey("lines")) ? (body["lines"] as object[]) : null;
                            if (rawLines == null || rawLines.Length == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Chưa có thẻ RFID nào để xác nhận nhập theo PO." } });
                            }

                            var allItems = Query(db, "SELECT id, sku, name FROM items");
                            var itemBySku = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var itemLabel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < allItems.Count; i++)
                            {
                                string id = GetStr(allItems[i], "id");
                                string sk = GetStr(allItems[i], "sku").Trim();
                                string nm = GetStr(allItems[i], "name").Trim();
                                if (!string.IsNullOrEmpty(sk)) itemBySku[sk] = id;
                                itemLabel[id] = string.IsNullOrEmpty(sk) ? nm : (sk + " · " + nm);
                            }
                            var allBins = Query(db, "SELECT id, code, COALESCE(warehouse_id, '') AS warehouse_id FROM bins");
                            var binByCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var binWhById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < allBins.Count; i++)
                            {
                                string bid = GetStr(allBins[i], "id");
                                string bc = GetStr(allBins[i], "code").Trim();
                                if (!string.IsNullOrEmpty(bc)) binByCode[bc] = bid;
                                binWhById[bid] = GetStr(allBins[i], "warehouse_id");
                            }
                            var poItems = Query(db, "SELECT id, COALESCE(item_id, '') AS item_id, sku, received_qty, COALESCE(received_epcs_json, '[]') AS received_epcs_json FROM inbound_order_items WHERE order_id = ?", realOrdId);
                            var poByItem = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            var poBySku = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < poItems.Count; i++)
                            {
                                string iid = GetStr(poItems[i], "item_id");
                                string sk = GetStr(poItems[i], "sku").Trim();
                                if (!string.IsNullOrEmpty(iid)) poByItem[iid] = poItems[i];
                                if (!string.IsNullOrEmpty(sk)) poBySku[sk] = poItems[i];
                            }

                            var prepared = new List<Dictionary<string, object>>();
                            var seenEpc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            int totalQty = 0;
                            for (int i = 0; i < rawLines.Length; i++)
                            {
                                var ln = rawLines[i] as Dictionary<string, object>;
                                if (ln == null) continue;
                                string itemId = GetStr(ln, "item_id").Trim();
                                string sku = GetStr(ln, "sku").Trim();
                                if (string.IsNullOrEmpty(itemId) && !string.IsNullOrEmpty(sku) && itemBySku.ContainsKey(sku)) itemId = itemBySku[sku];
                                if (string.IsNullOrEmpty(itemId)) continue;
                                string binCode = GetStr(ln, "bin_code").Trim().ToUpperInvariant();
                                string binId = GetStr(ln, "bin_id").Trim();
                                if (string.IsNullOrEmpty(binId) && !string.IsNullOrEmpty(binCode) && binByCode.ContainsKey(binCode)) binId = binByCode[binCode];
                                string whId = !string.IsNullOrEmpty(binId) && binWhById.ContainsKey(binId) && !string.IsNullOrEmpty(binWhById[binId]) ? binWhById[binId] : defaultWhId;
                                var rawEpcs = ln.ContainsKey("epc_items") ? (ln["epc_items"] as object[]) : null;
                                if (rawEpcs == null) continue;
                                var epcList = new List<string>();
                                var entries = new List<Dictionary<string, object>>();
                                int lineQty = 0;
                                for (int k = 0; k < rawEpcs.Length; k++)
                                {
                                    var ent = rawEpcs[k] as Dictionary<string, object>;
                                    if (ent == null) continue;
                                    string epc = GetStr(ent, "epc").Trim().ToUpperInvariant();
                                    if (string.IsNullOrEmpty(epc) || !seenEpc.Add(epc)) continue;
                                    int q = GetInt(ent, "quantity", 1);
                                    if (q < 1) q = 1;
                                    int isBulk = (GetInt(ent, "is_bulk", 0) == 1 || q > 1) ? 1 : 0;
                                    epcList.Add(epc);
                                    entries.Add(new Dictionary<string, object> { { "epc", epc }, { "quantity", q }, { "is_bulk", isBulk } });
                                    lineQty += q;
                                }
                                if (entries.Count == 0) continue;
                                totalQty += lineQty;
                                prepared.Add(new Dictionary<string, object>
                                {
                                    { "item_id", itemId }, { "sku", sku }, { "bin_id", binId }, { "bin_code", binCode },
                                    { "warehouse_id", whId }, { "epcs", epcList }, { "entries", entries }, { "qty", lineQty }
                                });
                            }
                            if (prepared.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Chưa có thẻ RFID nào để xác nhận nhập theo PO." } });
                            }

                            string receiptId = Guid.NewGuid().ToString();
                            string now = DateTime.Now.ToString("s");
                            string receiptCode = "PN-" + poCode + "-" + DateTime.Now.ToString("HHmmss");
                            object dbSupplierId = string.IsNullOrEmpty(supplierId) ? null : (object)supplierId;
                            int newTotalReceived = GetInt(ord, "total_received", 0) + totalQty;
                            int totalReq = GetInt(ord, "total_required", 0);
                            string newStatus = (totalReq > 0 && newTotalReceived >= totalReq) ? "COMPLETED" : "PROCESSING";

                            ExecNonQueryInternal(db, "BEGIN IMMEDIATE;");
                            try
                            {
                                Execute(db, "INSERT INTO inbound_receipts (id, code, supplier_id, supplier_name, notes, total_items, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                                    receiptId, receiptCode, dbSupplierId, supplierName, notes, totalQty, now);
                                for (int i = 0; i < prepared.Count; i++)
                                {
                                    var pl = prepared[i];
                                    string itemId = (string)pl["item_id"];
                                    string binId = (string)pl["bin_id"];
                                    string binCode = (string)pl["bin_code"];
                                    string whId = (string)pl["warehouse_id"];
                                    var epcs = (List<string>)pl["epcs"];
                                    var entries = (List<Dictionary<string, object>>)pl["entries"];
                                    int lineQty = (int)pl["qty"];
                                    string lbl = itemLabel.ContainsKey(itemId) ? itemLabel[itemId] : itemId;
                                    Execute(db, "INSERT INTO inbound_receipt_items (id, receipt_id, item_id, bin_id, bin_code, quantity, epcs_json) VALUES (?, ?, ?, ?, ?, ?, ?)",
                                        Guid.NewGuid().ToString(), receiptId, itemId, string.IsNullOrEmpty(binId) ? null : (object)binId, binCode, lineQty, serializer.Serialize(epcs));
                                    for (int k = 0; k < entries.Count; k++)
                                    {
                                        string epc = (string)entries[k]["epc"];
                                        int q = (int)entries[k]["quantity"];
                                        int isBulk = (int)entries[k]["is_bulk"];
                                        string assetName = lbl + " #" + epc;
                                        var exRows = Query(db, "SELECT status FROM assets WHERE rfid_epc = ? LIMIT 1", epc);
                                        if (exRows.Count > 0)
                                        {
                                            if (isBulk == 1 && GetStr(exRows[0], "status").ToUpperInvariant() == "IN_STOCK")
                                            {
                                                Execute(db, "UPDATE assets SET item_id = ?, name = ?, warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id), bin_id = COALESCE(?, bin_id), quantity = COALESCE(quantity, 0) + ?, is_bulk = 1, status = 'IN_STOCK', notes = ?, supplier_id = COALESCE(NULLIF(?, ''), supplier_id), supplier_name = COALESCE(NULLIF(?, ''), supplier_name), inbound_receipt_id = ?, inbound_receipt_code = ?, updated_at = ? WHERE rfid_epc = ?",
                                                    itemId, assetName, whId, string.IsNullOrEmpty(binId) ? null : (object)binId, q, notes, dbSupplierId, supplierName, receiptId, receiptCode, now, epc);
                                            }
                                            else
                                            {
                                                Execute(db, "UPDATE assets SET item_id = ?, name = ?, warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id), bin_id = ?, quantity = ?, is_bulk = ?, status = 'IN_STOCK', notes = ?, supplier_id = COALESCE(NULLIF(?, ''), supplier_id), supplier_name = COALESCE(NULLIF(?, ''), supplier_name), inbound_receipt_id = ?, inbound_receipt_code = ?, updated_at = ? WHERE rfid_epc = ?",
                                                    itemId, assetName, whId, string.IsNullOrEmpty(binId) ? null : (object)binId, q, isBulk, notes, dbSupplierId, supplierName, receiptId, receiptCode, now, epc);
                                            }
                                        }
                                        else
                                        {
                                            Execute(db, "INSERT INTO assets (id, code, name, item_id, warehouse_id, bin_id, serial_number, rfid_epc, quantity, is_bulk, status, notes, supplier_id, supplier_name, inbound_receipt_id, inbound_receipt_code, cost_price, created_at, updated_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'IN_STOCK', ?, ?, ?, ?, ?, 0, ?, ?)",
                                                Guid.NewGuid().ToString(), epc, assetName, itemId, whId ?? "", string.IsNullOrEmpty(binId) ? null : (object)binId, epc, epc, q, isBulk, notes, dbSupplierId, supplierName, receiptId, receiptCode, now, now);
                                        }
                                    }
                                    Dictionary<string, object> poLine = null;
                                    if (!poByItem.TryGetValue(itemId, out poLine)) poBySku.TryGetValue((string)pl["sku"], out poLine);
                                    if (poLine != null)
                                    {
                                        int newRecQty = GetInt(poLine, "received_qty", 0) + lineQty;
                                        poLine["received_qty"] = newRecQty;
                                        var mergedEpcs = new List<string>();
                                        try
                                        {
                                            var prev = serializer.Deserialize<object[]>(GetStr(poLine, "received_epcs_json"));
                                            if (prev != null) for (int p = 0; p < prev.Length; p++) if (prev[p] != null) mergedEpcs.Add(prev[p].ToString());
                                        }
                                        catch { }
                                        for (int p = 0; p < epcs.Count; p++) if (!mergedEpcs.Contains(epcs[p])) mergedEpcs.Add(epcs[p]);
                                        string mergedJson = serializer.Serialize(mergedEpcs);
                                        poLine["received_epcs_json"] = mergedJson;
                                        Execute(db, "UPDATE inbound_order_items SET received_qty = ?, received_epcs_json = ? WHERE id = ?", newRecQty, mergedJson, GetStr(poLine, "id"));
                                    }
                                }
                                Execute(db, "UPDATE inbound_orders SET total_received = ?, status = ? WHERE id = ?", newTotalReceived, newStatus, realOrdId);
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }
                            return serializer.Serialize(new Dictionary<string, object>
                            {
                                { "success", true }, { "receipt_id", receiptId }, { "code", receiptCode },
                                { "po_code", poCode }, { "order_status", newStatus },
                                { "total_items", totalQty }, { "total_received", newTotalReceived }, { "total_required", totalReq }
                            });
                        }

                        if (path == "/api/v1/inbound-receipts")
                        {
                            string code = GetStr(body, "code").Trim().ToUpperInvariant();
                            if (string.IsNullOrEmpty(code)) code = "PN-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                            var dupR = Query(db, "SELECT id FROM inbound_receipts WHERE UPPER(code) = ?", code);
                            if (dupR.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mã phiếu nhập đã tồn tại." } });
                            }
                            string supplierId = GetStr(body, "supplier_id").Trim();
                            string supplierName = GetStr(body, "supplier_name").Trim();
                            string notes = GetStr(body, "notes").Trim();
                            string defaultWhId = GetStr(body, "warehouse_id").Trim();
                            object[] rawLines = (body != null && body.ContainsKey("lines")) ? (body["lines"] as object[]) : null;

                            var preparedLines = new List<Dictionary<string, object>>();
                            var globalEpcSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            int totalEpcs = 0;
                            int totalReceiptQty = 0;

                            if (rawLines != null)
                            {
                                for (int i = 0; i < rawLines.Length; i++)
                                {
                                    var line = rawLines[i] as Dictionary<string, object>;
                                    if (line == null) continue;
                                    string itemId = GetStr(line, "item_id").Trim();
                                    string sku = GetStr(line, "sku").Trim();
                                    string binId = GetStr(line, "bin_id").Trim();
                                    string binCode = GetStr(line, "bin_code").Trim().ToUpperInvariant();

                                    if (string.IsNullOrEmpty(itemId) && !string.IsNullOrEmpty(sku))
                                    {
                                        var iRows = Query(db, "SELECT id, name FROM items WHERE UPPER(sku) = ?", sku.ToUpperInvariant());
                                        if (iRows.Count > 0) itemId = GetStr(iRows[0], "id");
                                    }
                                    if (string.IsNullOrEmpty(itemId)) continue;

                                    if (string.IsNullOrEmpty(binId) && !string.IsNullOrEmpty(binCode))
                                    {
                                        var bRows = Query(db, "SELECT id FROM bins WHERE UPPER(code) = ?", binCode);
                                        if (bRows.Count > 0) binId = GetStr(bRows[0], "id");
                                    }

                                    var lineEpcs = new List<string>();
                                    var lineEntries = new List<Dictionary<string, object>>();
                                    int lineQty = 0;
                                    object[] rawEpcItems = line.ContainsKey("epc_items") ? (line["epc_items"] as object[]) : null;
                                    if (rawEpcItems != null && rawEpcItems.Length > 0)
                                    {
                                        for (int e = 0; e < rawEpcItems.Length; e++)
                                        {
                                            var ent = rawEpcItems[e] as Dictionary<string, object>;
                                            if (ent == null) continue;
                                            string epc = GetStr(ent, "epc", GetStr(ent, "rfid_epc")).Trim().ToUpperInvariant();
                                            if (string.IsNullOrEmpty(epc) || !globalEpcSeen.Add(epc)) continue;
                                            int q = Math.Max(1, GetInt(ent, "quantity", 1));
                                            int isBulk = (GetInt(ent, "is_bulk", 0) == 1 || GetStr(ent, "is_bulk").Equals("true", StringComparison.OrdinalIgnoreCase) || q > 1) ? 1 : 0;
                                            lineEpcs.Add(epc);
                                            lineEntries.Add(new Dictionary<string, object> { { "epc", epc }, { "quantity", q }, { "is_bulk", isBulk } });
                                            lineQty += q;
                                        }
                                    }
                                    else
                                    {
                                        object[] rawEpcs = line.ContainsKey("epcs") ? (line["epcs"] as object[]) : null;
                                        if (rawEpcs != null)
                                        {
                                            for (int e = 0; e < rawEpcs.Length; e++)
                                            {
                                                string epc = Convert.ToString(rawEpcs[e] ?? "").Trim().ToUpperInvariant();
                                                if (!string.IsNullOrEmpty(epc) && globalEpcSeen.Add(epc))
                                                {
                                                    lineEpcs.Add(epc);
                                                    lineEntries.Add(new Dictionary<string, object> { { "epc", epc }, { "quantity", 1 }, { "is_bulk", 0 } });
                                                    lineQty += 1;
                                                }
                                            }
                                        }
                                    }
                                    if (lineEntries.Count == 0) continue;

                                    totalEpcs += lineEpcs.Count;
                                    totalReceiptQty += lineQty;
                                    preparedLines.Add(new Dictionary<string, object>
                                    {
                                        { "item_id", itemId },
                                        { "bin_id", binId },
                                        { "bin_code", binCode },
                                        { "warehouse_id", GetStr(line, "warehouse_id", defaultWhId).Trim() },
                                        { "epcs", lineEpcs },
                                        { "epc_entries", lineEntries },
                                        { "total_qty", lineQty }
                                    });
                                }
                            }

                            if (preparedLines.Count == 0 || totalEpcs == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Vui lòng thêm ít nhất một dòng sản phẩm và quét thẻ RFID." } });
                            }

                            var existingAssetMap = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            if (globalEpcSeen.Count > 0)
                            {
                                var allEpcsArr = new List<string>(globalEpcSeen);
                                var phArr = new string[allEpcsArr.Count];
                                var qArgs = new object[allEpcsArr.Count];
                                for (int k = 0; k < allEpcsArr.Count; k++) { phArr[k] = "?"; qArgs[k] = allEpcsArr[k]; }
                                var exRows = Query(db, "SELECT rfid_epc, status, COALESCE(item_id, '') AS item_id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc IN (" + string.Join(",", phArr) + ")", qArgs);
                                for (int k = 0; k < exRows.Count; k++)
                                {
                                    string ev = GetStr(exRows[k], "rfid_epc").Trim().ToUpperInvariant();
                                    if (!string.IsNullOrEmpty(ev)) existingAssetMap[ev] = exRows[k];
                                }
                            }
                            var inStockEpcs = new List<string>();
                            var conflictItemEpcs = new List<string>();
                            for (int i = 0; i < preparedLines.Count; i++)
                            {
                                string plItemId = GetStr(preparedLines[i], "item_id");
                                var entries = (List<Dictionary<string, object>>)preparedLines[i]["epc_entries"];
                                for (int e = 0; e < entries.Count; e++)
                                {
                                    string epcVal = GetStr(entries[e], "epc");
                                    int isBulk = GetInt(entries[e], "is_bulk", 0);
                                    if (!existingAssetMap.ContainsKey(epcVal)) continue;
                                    var ex = existingAssetMap[epcVal];
                                    string exItem = GetStr(ex, "item_id").Trim();
                                    if (!string.IsNullOrEmpty(exItem) && !string.IsNullOrEmpty(plItemId) && !exItem.Equals(plItemId, StringComparison.OrdinalIgnoreCase))
                                    {
                                        if (!conflictItemEpcs.Contains(epcVal)) conflictItemEpcs.Add(epcVal);
                                        continue;
                                    }
                                    if (!GetStr(ex, "status").Trim().Equals("IN_STOCK", StringComparison.OrdinalIgnoreCase)) continue;
                                    if (isBulk == 0)
                                    {
                                        if (!inStockEpcs.Contains(epcVal)) inStockEpcs.Add(epcVal);
                                    }
                                }
                            }
                            if (conflictItemEpcs.Count > 0)
                            {
                                string preview = string.Join(", ", conflictItemEpcs.GetRange(0, Math.Min(5, conflictItemEpcs.Count)).ToArray()) + (conflictItemEpcs.Count > 5 ? "..." : "");
                                return serializer.Serialize(new Dictionary<string, object>
                                {
                                    { "success", false },
                                    { "error", "Thẻ RFID đã gắn với mặt hàng khác, không thể nhập cho sản phẩm mới: " + preview }
                                });
                            }
                            if (inStockEpcs.Count > 0)
                            {
                                string preview = string.Join(", ", inStockEpcs.GetRange(0, Math.Min(5, inStockEpcs.Count)).ToArray()) + (inStockEpcs.Count > 5 ? "..." : "");
                                return serializer.Serialize(new Dictionary<string, object>
                                {
                                    { "success", false },
                                    { "error", "Thẻ RFID đã có trong kho, không thể nhập lại: " + preview },
                                    { "duplicate_epcs", inStockEpcs }
                                });
                            }

                            string receiptId = Guid.NewGuid().ToString();
                            string now = DateTime.Now.ToString("s");
                            var itemNameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var allItems = Query(db, "SELECT id, sku, name FROM items");
                            for (int i = 0; i < allItems.Count; i++)
                            {
                                string iid = GetStr(allItems[i], "id");
                                string isku = GetStr(allItems[i], "sku");
                                string iname = GetStr(allItems[i], "name");
                                itemNameMap[iid] = string.IsNullOrEmpty(isku) ? iname : (isku + " · " + iname);
                            }

                            var binWhMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var binCodeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            var allBins = Query(db, "SELECT id, code, COALESCE(warehouse_id, '') AS warehouse_id FROM bins");
                            for (int i = 0; i < allBins.Count; i++)
                            {
                                string bid = GetStr(allBins[i], "id");
                                binCodeMap[bid] = GetStr(allBins[i], "code");
                                binWhMap[bid] = GetStr(allBins[i], "warehouse_id");
                            }

                            string dbSupplierId = string.IsNullOrEmpty(supplierId) ? null : supplierId;
                            string assetNote = !string.IsNullOrEmpty(notes) ? notes : ("Phiếu nhập " + code + (string.IsNullOrEmpty(supplierName) ? "" : (" · " + supplierName)));

                            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                            try
                            {
                                Execute(db, @"
                                    INSERT INTO inbound_receipts (id, code, supplier_id, supplier_name, notes, total_items, created_at)
                                    VALUES (?, ?, ?, ?, ?, ?, ?)
                                ", receiptId, code, dbSupplierId, supplierName, notes, totalReceiptQty, now);

                                for (int i = 0; i < preparedLines.Count; i++)
                                {
                                    var pl = preparedLines[i];
                                    string itemId = GetStr(pl, "item_id");
                                    string binId = GetStr(pl, "bin_id");
                                    string binCode = GetStr(pl, "bin_code");
                                    if (string.IsNullOrEmpty(binCode) && !string.IsNullOrEmpty(binId) && binCodeMap.ContainsKey(binId))
                                    {
                                        binCode = binCodeMap[binId];
                                    }
                                    string whId = GetStr(pl, "warehouse_id");
                                    if (string.IsNullOrEmpty(whId) && !string.IsNullOrEmpty(binId) && binWhMap.ContainsKey(binId))
                                    {
                                        whId = binWhMap[binId];
                                    }
                                    string dbBinId = string.IsNullOrEmpty(binId) ? null : binId;
                                    string dbWhId = string.IsNullOrEmpty(whId) ? null : whId;
                                    string itemLabel = itemNameMap.ContainsKey(itemId) ? itemNameMap[itemId] : itemId;
                                    var lineEpcs = (List<string>)pl["epcs"];
                                    var lineEntries = (List<Dictionary<string, object>>)pl["epc_entries"];
                                    int lineTotalQty = GetInt(pl, "total_qty", lineEpcs.Count);

                                    Execute(db, @"
                                        INSERT INTO inbound_receipt_items (id, receipt_id, item_id, bin_id, bin_code, quantity, epcs_json)
                                        VALUES (?, ?, ?, ?, ?, ?, ?)
                                    ", Guid.NewGuid().ToString(), receiptId, itemId, dbBinId, binCode, lineTotalQty, serializer.Serialize(lineEpcs));

                                    for (int e = 0; e < lineEntries.Count; e++)
                                    {
                                        string epc = GetStr(lineEntries[e], "epc");
                                        int qty = Math.Max(1, GetInt(lineEntries[e], "quantity", 1));
                                        int isBulk = GetInt(lineEntries[e], "is_bulk", 0);
                                        string assetName = itemLabel + " #" + epc;
                                        if (existingAssetMap.ContainsKey(epc))
                                        {
                                            var ex = existingAssetMap[epc];
                                            if (isBulk == 1 && GetStr(ex, "status").Trim().Equals("IN_STOCK", StringComparison.OrdinalIgnoreCase))
                                            {
                                                Execute(db, @"
                                                    UPDATE assets
                                                    SET item_id = ?,
                                                        name = ?,
                                                        warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id),
                                                        bin_id = COALESCE(?, bin_id),
                                                        quantity = COALESCE(quantity, 0) + ?,
                                                        is_bulk = 1,
                                                        status = 'IN_STOCK',
                                                        notes = ?,
                                                        supplier_id = COALESCE(NULLIF(?, ''), supplier_id),
                                                        supplier_name = COALESCE(NULLIF(?, ''), supplier_name),
                                                        inbound_receipt_id = ?,
                                                        inbound_receipt_code = ?,
                                                        updated_at = ?
                                                    WHERE rfid_epc = ?
                                                ", itemId, assetName, dbWhId, dbBinId, qty, assetNote, dbSupplierId, supplierName, receiptId, code, now, epc);
                                            }
                                            else
                                            {
                                                Execute(db, @"
                                                    UPDATE assets
                                                    SET item_id = ?,
                                                        name = ?,
                                                        warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id),
                                                        bin_id = ?,
                                                        quantity = ?,
                                                        is_bulk = ?,
                                                        status = 'IN_STOCK',
                                                        notes = ?,
                                                        supplier_id = COALESCE(NULLIF(?, ''), supplier_id),
                                                        supplier_name = COALESCE(NULLIF(?, ''), supplier_name),
                                                        inbound_receipt_id = ?,
                                                        inbound_receipt_code = ?,
                                                        updated_at = ?
                                                    WHERE rfid_epc = ?
                                                ", itemId, assetName, dbWhId, dbBinId, qty, isBulk, assetNote, dbSupplierId, supplierName, receiptId, code, now, epc);
                                            }
                                        }
                                        else
                                        {
                                            Execute(db, @"
                                                INSERT INTO assets (id, code, name, item_id, warehouse_id, bin_id, serial_number, rfid_epc, quantity, is_bulk, status, notes, supplier_id, supplier_name, inbound_receipt_id, inbound_receipt_code, cost_price, created_at, updated_at)
                                                VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'IN_STOCK', ?, ?, ?, ?, ?, 0, ?, ?)
                                            ", Guid.NewGuid().ToString(), epc, assetName, itemId, dbWhId, dbBinId, epc, epc, qty, isBulk, assetNote, dbSupplierId, supplierName, receiptId, code, now, now);
                                        }
                                    }
                                }
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }
                            if (preparedLines.Count > 0 && KiotVietClient.Instance.IsConfigured)
                            {
                                var itemInfoMap = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                                var iInfoRows = Query(db, "SELECT id, sku, name, COALESCE(cost_price, 0) AS cost_price FROM items");
                                for (int k = 0; k < iInfoRows.Count; k++)
                                {
                                    string iid = GetStr(iInfoRows[k], "id");
                                    if (!string.IsNullOrEmpty(iid)) itemInfoMap[iid] = iInfoRows[k];
                                }
                                string pushSupCode = "";
                                if (!string.IsNullOrEmpty(supplierId))
                                {
                                    var sRows = Query(db, "SELECT code FROM suppliers WHERE id = ?", supplierId);
                                    if (sRows.Count > 0) pushSupCode = GetStr(sRows[0], "code");
                                }
                                var kvLines = new List<Dictionary<string, object>>();
                                for (int k = 0; k < preparedLines.Count; k++)
                                {
                                    var pl = preparedLines[k];
                                    string iid = GetStr(pl, "item_id");
                                    Dictionary<string, object> iInfo;
                                    if (!itemInfoMap.TryGetValue(iid, out iInfo)) continue;
                                    kvLines.Add(new Dictionary<string, object>
                                    {
                                        { "sku", GetStr(iInfo, "sku") },
                                        { "name", GetStr(iInfo, "name") },
                                        { "quantity", GetInt(pl, "total_qty", 0) },
                                        { "cost_price", GetDbl(iInfo, "cost_price", 0) }
                                    });
                                }
                                KiotVietClient.Instance.PushPurchaseOrderInBackground(code, pushSupCode, supplierName, notes, kvLines);
                                SapoClient.Instance.PushPurchaseOrderInBackground(code, pushSupCode, supplierName, notes, kvLines);
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", receiptId }, { "code", code }, { "total_items", totalReceiptQty } });
                        }

                        if (path == "/api/v1/coupons")
                        {
                            string cErr;
                            Dictionary<string, object> norm = ParseAndValidateCouponInput(body, serializer, out cErr);
                            if (norm == null)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", cErr } });
                            }
                            string code = GetStr(norm, "code");
                            var exCoupon = Query(db, "SELECT id FROM coupons WHERE UPPER(code) = ?", code);
                            if (exCoupon.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", "Mã coupon đã tồn tại." } });
                            }
                            string cid = Guid.NewGuid().ToString();
                            string now = DateTime.Now.ToString("s");
                            Execute(db, @"
                                INSERT INTO coupons (id, code, discount_type, discount_value, min_order_amount, max_discount_amount,
                                                     expires_at, usage_limit, used_count, is_active, apply_scope, target_skus, target_receipts, target_customers, created_at)
                                VALUES (?, ?, ?, ?, ?, ?, ?, ?, 0, ?, ?, ?, ?, ?, ?)
                            ",
                                cid,
                                code,
                                GetStr(norm, "discount_type"),
                                GetDbl(norm, "discount_value"),
                                GetDbl(norm, "min_order_amount"),
                                GetDbl(norm, "max_discount_amount"),
                                GetStr(norm, "expires_at"),
                                GetInt(norm, "usage_limit"),
                                GetInt(norm, "is_active"),
                                GetStr(norm, "apply_scope"),
                                GetStr(norm, "target_skus"),
                                GetStr(norm, "target_receipts"),
                                GetStr(norm, "target_customers"),
                                now);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "id", cid }, { "code", code } });
                        }

                        if (path == "/api/v1/coupons/validate")
                        {
                            string code = GetStr(body, "code").Trim().ToUpperInvariant();
                            if (string.IsNullOrEmpty(code))
                            {
                                return serializer.Serialize(new Dictionary<string, object> { { "valid", false }, { "error", "Vui lòng nhập mã coupon." } });
                            }
                            string custId = GetStr(body, "customer_id").Trim();
                            string custCode = GetStr(body, "customer_code").Trim();
                            if (!string.IsNullOrEmpty(custId))
                            {
                                var custLookup = Query(db, "SELECT id, code FROM customers WHERE id = ? OR UPPER(code) = UPPER(?)", custId, custId);
                                if (custLookup.Count > 0)
                                {
                                    custId = GetStr(custLookup[0], "id");
                                    if (string.IsNullOrEmpty(custCode)) custCode = GetStr(custLookup[0], "code");
                                }
                            }
                            var rows = Query(db, "SELECT id, code, discount_type, discount_value, min_order_amount, max_discount_amount, COALESCE(expires_at, '') AS expires_at, usage_limit, used_count, is_active, COALESCE(apply_scope, 'ALL') AS apply_scope, COALESCE(target_skus, '[]') AS target_skus, COALESCE(target_receipts, '[]') AS target_receipts, COALESCE(target_customers, '[]') AS target_customers FROM coupons WHERE UPPER(code) = ?", code);
                            var cartItems = ExtractCartItemsList(body);
                            var couponRow = rows.Count > 0 ? rows[0] : null;
                            Dictionary<string, HashSet<string>> epcReceipts;
                            Dictionary<string, int> skuFallbackCounts;
                            BuildReceiptContextForCoupon(db, couponRow, cartItems, serializer, out epcReceipts, out skuFallbackCounts);
                            var evalResult = EvaluateCoupon(couponRow, cartItems, DateTime.Now, epcReceipts, skuFallbackCounts, custId, custCode);
                            return serializer.Serialize(evalResult);
                        }
                        if (path == "/api/v1/coupons/best")
                        {
                            string custId = GetStr(body, "customer_id").Trim();
                            string custCode = GetStr(body, "customer_code").Trim();
                            if (!string.IsNullOrEmpty(custId))
                            {
                                var custLookup = Query(db, "SELECT id, code FROM customers WHERE id = ? OR UPPER(code) = UPPER(?)", custId, custId);
                                if (custLookup.Count > 0)
                                {
                                    custId = GetStr(custLookup[0], "id");
                                    if (string.IsNullOrEmpty(custCode)) custCode = GetStr(custLookup[0], "code");
                                }
                            }
                            var cartItems = ExtractCartItemsList(body);
                            var rows = Query(db, "SELECT id, code, discount_type, discount_value, min_order_amount, max_discount_amount, COALESCE(expires_at, '') AS expires_at, usage_limit, used_count, is_active, COALESCE(apply_scope, 'ALL') AS apply_scope, COALESCE(target_skus, '[]') AS target_skus, COALESCE(target_receipts, '[]') AS target_receipts, COALESCE(target_customers, '[]') AS target_customers FROM coupons WHERE is_active = 1");
                            Dictionary<string, object> bestRes = null;
                            double bestDiscount = 0.0;
                            string bestCode = "";
                            DateTime nowDt = DateTime.Now;
                            for (int i = 0; i < rows.Count; i++)
                            {
                                var cRow = rows[i];
                                Dictionary<string, HashSet<string>> epcReceipts;
                                Dictionary<string, int> skuFallbackCounts;
                                BuildReceiptContextForCoupon(db, cRow, cartItems, serializer, out epcReceipts, out skuFallbackCounts);
                                var evalResult = EvaluateCoupon(cRow, cartItems, nowDt, epcReceipts, skuFallbackCounts, custId, custCode);
                                bool isValid = evalResult != null && evalResult.ContainsKey("valid") && evalResult["valid"] is bool && (bool)evalResult["valid"];
                                if (!isValid) continue;
                                double disc = GetDbl(evalResult, "discount_amount", 0);
                                string cCode = GetStr(evalResult, "code", GetStr(cRow, "code"));
                                if (disc > bestDiscount || (disc > 0.0 && Math.Abs(disc - bestDiscount) < 0.001 && string.Compare(cCode, bestCode, StringComparison.OrdinalIgnoreCase) < 0))
                                {
                                    bestDiscount = disc;
                                    bestCode = cCode;
                                    bestRes = evalResult;
                                }
                            }
                            if (bestRes != null && bestDiscount > 0.0)
                            {
                                bestRes["found"] = true;
                                return serializer.Serialize(bestRes);
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "found", false } });
                        }

                        if (path == "/api/v1/goods-deliveries")
                        {
                            string code = GetStr(body, "code").Trim();
                            string customerId = GetStr(body, "customer_id").Trim();
                            string customer = GetStr(body, "customer").Trim();
                            if (string.IsNullOrEmpty(customer) && !string.IsNullOrEmpty(customerId))
                            {
                                var cRows = Query(db, "SELECT name FROM customers WHERE id = ?", customerId);
                                if (cRows.Count > 0) customer = GetStr(cRows[0], "name");
                            }
                            if (string.IsNullOrEmpty(customer)) customer = "Điều chuyển nội bộ";
                            string reason = GetStr(body, "reason", "Xuất điều chuyển").Trim();
                            if (string.IsNullOrEmpty(reason)) reason = "Xuất điều chuyển";
                            if (string.IsNullOrEmpty(code)) code = "PX-" + DateTime.Now.ToString("yyyyMMddHHmmss");

                            var existingCode = Query(db, "SELECT 1 FROM goods_deliveries WHERE UPPER(code) = UPPER(?) LIMIT 1", code);
                            if (existingCode.Count > 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> {
                                    { "success", false },
                                    { "error", "Mã phiếu xuất " + code + " đã tồn tại." }
                                });
                            }

                            var orderedItemIds = new List<string>();
                            var mergedQtyByItem = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                            string itemId = GetStr(body, "item_id").Trim();
                            int quantity = Math.Max(1, GetInt(body, "quantity", 1));
                            if (!string.IsNullOrEmpty(itemId))
                            {
                                orderedItemIds.Add(itemId);
                                mergedQtyByItem[itemId] = quantity;
                            }

                            if (body != null && body.ContainsKey("items"))
                            {
                                var itemsList = body["items"] as object[];
                                if (itemsList != null)
                                {
                                    for (int i = 0; i < itemsList.Length; i++)
                                    {
                                        var it = itemsList[i] as Dictionary<string, object>;
                                        if (it == null) continue;
                                        string subItemId = GetStr(it, "item_id").Trim();
                                        int subQty = GetInt(it, "quantity", 1);
                                        if (!string.IsNullOrEmpty(subItemId) && subQty > 0)
                                        {
                                            if (!mergedQtyByItem.ContainsKey(subItemId))
                                            {
                                                orderedItemIds.Add(subItemId);
                                                mergedQtyByItem[subItemId] = subQty;
                                            }
                                            else
                                            {
                                                mergedQtyByItem[subItemId] += subQty;
                                            }
                                        }
                                    }
                                }
                            }

                            string rawMode = GetStr(body, "delivery_mode").Trim().ToUpperInvariant();
                            string deliveryMode = (rawMode == "VERIFY" || rawMode == "COUNT")
                                ? rawMode
                                : (orderedItemIds.Count > 0 ? "VERIFY" : "COUNT");

                            if (deliveryMode == "VERIFY" && orderedItemIds.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> {
                                    { "success", false },
                                    { "error", "Phiếu đối chiếu cần chọn ít nhất 1 sản phẩm và số lượng." }
                                });
                            }

                            string gdnId = Guid.NewGuid().ToString();
                            string now = DateTime.Now.ToString("s");

                            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                            try
                            {
                                Execute(db, "INSERT INTO goods_deliveries (id, code, customer_id, customer, reason, delivery_mode, status, created_at) VALUES (?, ?, ?, ?, ?, ?, 'PENDING', ?)",
                                    gdnId, code, string.IsNullOrEmpty(customerId) ? null : customerId, customer, reason, deliveryMode, now);

                                if (deliveryMode == "VERIFY")
                                {
                                    for (int i = 0; i < orderedItemIds.Count; i++)
                                    {
                                        string targetId = orderedItemIds[i];
                                        Execute(db, "INSERT INTO goods_delivery_items (id, gdn_id, item_id, quantity, picked_quantity) VALUES (?, ?, ?, ?, 0)",
                                            Guid.NewGuid().ToString(), gdnId, targetId, mergedQtyByItem[targetId]);
                                    }
                                }
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }

                            return serializer.Serialize(new Dictionary<string, object> {
                                { "success", true },
                                { "id", gdnId },
                                { "code", code },
                                { "delivery_mode", deliveryMode }
                            });
                        }

                        if (path.StartsWith("/api/v1/goods-deliveries/") && path.EndsWith("/dispatch"))
                        {
                            string[] parts = path.Split('/');
                            string gdnId = parts.Length > 4 ? parts[4] : "";
                            var gdnCheck = Query(db, "SELECT status, COALESCE(NULLIF(UPPER(delivery_mode), ''), 'COUNT') AS delivery_mode FROM goods_deliveries WHERE id = ?", gdnId);
                            if (gdnCheck.Count == 0)
                            {
                                return serializer.Serialize(new Dictionary<string, object> {
                                    { "success", false },
                                    { "error", "Không tìm thấy phiếu điều chuyển." }
                                });
                            }
                            if (GetStr(gdnCheck[0], "status").Equals("COMPLETED", StringComparison.OrdinalIgnoreCase))
                            {
                                return serializer.Serialize(new Dictionary<string, object> {
                                    { "success", false },
                                    { "error", "Phiếu điều chuyển này đã hoàn tất xuất kho." }
                                });
                            }
                            string deliveryMode = GetStr(gdnCheck[0], "delivery_mode", "COUNT").ToUpperInvariant();
                            string now = DateTime.Now.ToString("s");
                            int count = 0;
                            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                            try
                            {
                                var expectedRows = Query(db, @"
                                    SELECT gdi.item_id, gdi.quantity, gdi.picked_quantity, COALESCE(gdi.epcs_json, '[]') AS epcs_json, COALESCE(i.sku, '') AS sku, COALESCE(i.name, '') AS name
                                    FROM goods_delivery_items gdi
                                    LEFT JOIN items i ON gdi.item_id = i.id
                                    WHERE gdi.gdn_id = ?
                                ", gdnId);

                                var existingEpcsByItem = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                                for (int i = 0; i < expectedRows.Count; i++)
                                {
                                    string exId = GetStr(expectedRows[i], "item_id");
                                    if (string.IsNullOrEmpty(exId)) continue;
                                    if (!existingEpcsByItem.ContainsKey(exId))
                                    {
                                        existingEpcsByItem[exId] = new List<string>();
                                    }
                                    try
                                    {
                                        var parsedEpcs = serializer.DeserializeObject(GetStr(expectedRows[i], "epcs_json", "[]")) as object[];
                                        if (parsedEpcs != null)
                                        {
                                            for (int p = 0; p < parsedEpcs.Length; p++)
                                            {
                                                string epVal = Convert.ToString(parsedEpcs[p] ?? "").Trim().ToUpperInvariant();
                                                if (!string.IsNullOrEmpty(epVal) && !existingEpcsByItem[exId].Contains(epVal))
                                                {
                                                    existingEpcsByItem[exId].Add(epVal);
                                                }
                                            }
                                        }
                                    }
                                    catch
                                    {
                                    }
                                }

                                var epcList = new List<string>();
                                var requestedQtyByEpc = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                                var epcSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                if (body != null && body.ContainsKey("scannedItems"))
                                {
                                    var sItems = body["scannedItems"] as object[];
                                    if (sItems != null)
                                    {
                                        for (int i = 0; i < sItems.Length; i++)
                                        {
                                            var si = sItems[i] as Dictionary<string, object>;
                                            if (si == null) continue;
                                            string ce = GetStr(si, "epc", GetStr(si, "rfid_epc")).Trim().ToUpperInvariant();
                                            if (string.IsNullOrEmpty(ce)) continue;
                                            int rq = GetInt(si, "quantity", 0);
                                            if (epcSeen.Add(ce))
                                            {
                                                epcList.Add(ce);
                                                if (rq > 0) requestedQtyByEpc[ce] = rq;
                                            }
                                            else if (rq > 0)
                                            {
                                                requestedQtyByEpc[ce] = (requestedQtyByEpc.ContainsKey(ce) ? requestedQtyByEpc[ce] : 0) + rq;
                                            }
                                        }
                                    }
                                }
                                if (body != null && body.ContainsKey("scannedEpcs"))
                                {
                                    var epcs = body["scannedEpcs"] as object[];
                                    if (epcs != null)
                                    {
                                        for (int i = 0; i < epcs.Length; i++)
                                        {
                                            string cleanEpc = Convert.ToString(epcs[i] ?? "").Trim().ToUpperInvariant();
                                            if (!string.IsNullOrEmpty(cleanEpc) && epcSeen.Add(cleanEpc))
                                            {
                                                epcList.Add(cleanEpc);
                                            }
                                        }
                                    }
                                }

                                if (epcList.Count == 0)
                                {
                                    ExecNonQueryInternal(db, "ROLLBACK;");
                                    return serializer.Serialize(new Dictionary<string, object> {
                                        { "success", false },
                                        { "error", "Chưa có thẻ RFID nào để xác nhận xuất kho." }
                                    });
                                }

                                var ph = new string[epcList.Count];
                                var qArgs = new object[epcList.Count];
                                for (int i = 0; i < epcList.Count; i++)
                                {
                                    ph[i] = "?";
                                    qArgs[i] = epcList[i];
                                }
                                var assetRows = Query(db, "SELECT id, rfid_epc, status, COALESCE(item_id, '') AS item_id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc IN (" + string.Join(",", ph) + ")", qArgs);
                                var assetByEpc = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                                for (int i = 0; i < assetRows.Count; i++)
                                {
                                    assetByEpc[GetStr(assetRows[i], "rfid_epc")] = assetRows[i];
                                }

                                if (deliveryMode == "VERIFY")
                                {
                                    if (expectedRows.Count == 0)
                                    {
                                        ExecNonQueryInternal(db, "ROLLBACK;");
                                        return serializer.Serialize(new Dictionary<string, object> {
                                            { "success", false },
                                            { "error", "Phiếu đối chiếu chưa có sản phẩm định mức." }
                                        });
                                    }

                                    var expectedNeedByItem = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                                    var expectedOrderedIds = new List<string>();
                                    var expectedLabelByItem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                    for (int i = 0; i < expectedRows.Count; i++)
                                    {
                                        string exId = GetStr(expectedRows[i], "item_id");
                                        if (string.IsNullOrEmpty(exId)) continue;
                                        int need = Math.Max(0, GetInt(expectedRows[i], "quantity", 1) - GetInt(expectedRows[i], "picked_quantity", 0));
                                        if (!expectedNeedByItem.ContainsKey(exId))
                                        {
                                            expectedNeedByItem[exId] = need;
                                            expectedOrderedIds.Add(exId);
                                            string sku = GetStr(expectedRows[i], "sku");
                                            string nm = GetStr(expectedRows[i], "name");
                                            expectedLabelByItem[exId] = string.IsNullOrEmpty(sku) ? nm : (sku + " - " + nm);
                                        }
                                        else
                                        {
                                            expectedNeedByItem[exId] += need;
                                        }
                                    }

                                    var scannedCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                                    var scannedEpcsByItem = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                                    var deductions = new List<Dictionary<string, object>>();
                                    for (int i = 0; i < epcList.Count; i++)
                                    {
                                        string epc = epcList[i];
                                        if (!assetByEpc.ContainsKey(epc))
                                        {
                                            ExecNonQueryInternal(db, "ROLLBACK;");
                                            return serializer.Serialize(new Dictionary<string, object> {
                                                { "success", false },
                                                { "error", "Thẻ " + epc + " chưa có trong kho." }
                                            });
                                        }
                                        var ar = assetByEpc[epc];
                                        if (!GetStr(ar, "status").Equals("IN_STOCK", StringComparison.OrdinalIgnoreCase))
                                        {
                                            ExecNonQueryInternal(db, "ROLLBACK;");
                                            return serializer.Serialize(new Dictionary<string, object> {
                                                { "success", false },
                                                { "error", "Thẻ " + epc + " không còn ở trạng thái tồn kho." }
                                            });
                                        }
                                        string itId = GetStr(ar, "item_id");
                                        if (string.IsNullOrEmpty(itId) || !expectedNeedByItem.ContainsKey(itId))
                                        {
                                            ExecNonQueryInternal(db, "ROLLBACK;");
                                            return serializer.Serialize(new Dictionary<string, object> {
                                                { "success", false },
                                                { "error", "Thẻ " + epc + " thuộc sản phẩm không nằm trong phiếu đối chiếu." }
                                            });
                                        }
                                        int avail = Math.Max(0, GetInt(ar, "quantity", 0));
                                        int isBulk = GetInt(ar, "is_bulk", 0);
                                        int takeQty = requestedQtyByEpc.ContainsKey(epc) ? requestedQtyByEpc[epc] : (isBulk == 1 ? avail : 1);
                                        if (takeQty <= 0 || takeQty > avail)
                                        {
                                            ExecNonQueryInternal(db, "ROLLBACK;");
                                            return serializer.Serialize(new Dictionary<string, object> {
                                                { "success", false },
                                                { "error", "Thẻ " + epc + " chỉ còn " + avail + " sản phẩm trong kho (yêu cầu xuất " + takeQty + ")." }
                                            });
                                        }
                                        scannedCounts[itId] = scannedCounts.ContainsKey(itId) ? (scannedCounts[itId] + takeQty) : takeQty;
                                        if (!scannedEpcsByItem.ContainsKey(itId)) scannedEpcsByItem[itId] = new List<string>();
                                        scannedEpcsByItem[itId].Add(epc);
                                        deductions.Add(new Dictionary<string, object> {
                                            { "id", GetStr(ar, "id") }, { "is_bulk", isBulk }, { "avail", avail }, { "take", takeQty }
                                        });
                                    }

                                    for (int i = 0; i < expectedOrderedIds.Count; i++)
                                    {
                                        string exId = expectedOrderedIds[i];
                                        int need = expectedNeedByItem[exId];
                                        int got = scannedCounts.ContainsKey(exId) ? scannedCounts[exId] : 0;
                                        string lbl = expectedLabelByItem.ContainsKey(exId) ? expectedLabelByItem[exId] : exId;
                                        if (got < need)
                                        {
                                            ExecNonQueryInternal(db, "ROLLBACK;");
                                            return serializer.Serialize(new Dictionary<string, object> {
                                                { "success", false },
                                                { "error", "Chưa đủ số lượng đối chiếu cho " + lbl + " (" + got + "/" + need + ")." }
                                            });
                                        }
                                        if (got > need)
                                        {
                                            ExecNonQueryInternal(db, "ROLLBACK;");
                                            return serializer.Serialize(new Dictionary<string, object> {
                                                { "success", false },
                                                { "error", "Quét thừa số lượng cho " + lbl + " (" + got + "/" + need + ")." }
                                            });
                                        }
                                    }

                                    for (int i = 0; i < deductions.Count; i++)
                                    {
                                        var d = deductions[i];
                                        string aid = GetStr(d, "id");
                                        int isBulk = GetInt(d, "is_bulk", 0);
                                        int avail = GetInt(d, "avail", 0);
                                        int takeQty = GetInt(d, "take", 1);
                                        if (isBulk == 1 && avail - takeQty > 0)
                                        {
                                            Execute(db, "UPDATE assets SET quantity = quantity - ?, updated_at = ? WHERE id = ? AND status = 'IN_STOCK'", takeQty, now, aid);
                                        }
                                        else
                                        {
                                            Execute(db, "UPDATE assets SET quantity = 0, status = 'DISPATCHED', updated_at = ? WHERE id = ? AND status = 'IN_STOCK'", now, aid);
                                        }
                                        count += takeQty;
                                    }
                                    for (int i = 0; i < expectedOrderedIds.Count; i++)
                                    {
                                        string exId = expectedOrderedIds[i];
                                        int got = scannedCounts.ContainsKey(exId) ? scannedCounts[exId] : 0;
                                        var mergedEpcs = existingEpcsByItem.ContainsKey(exId) ? new List<string>(existingEpcsByItem[exId]) : new List<string>();
                                        if (scannedEpcsByItem.ContainsKey(exId))
                                        {
                                            for (int k = 0; k < scannedEpcsByItem[exId].Count; k++)
                                            {
                                                string ep = scannedEpcsByItem[exId][k];
                                                if (!mergedEpcs.Contains(ep)) mergedEpcs.Add(ep);
                                            }
                                        }
                                        Execute(db, "UPDATE goods_delivery_items SET picked_quantity = picked_quantity + ?, epcs_json = ? WHERE gdn_id = ? AND item_id = ?", got, serializer.Serialize(mergedEpcs), gdnId, exId);
                                    }
                                }
                                else
                                {
                                    var itemCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                                    var scannedEpcsByItem = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                                    var deductions = new List<Dictionary<string, object>>();
                                    for (int i = 0; i < epcList.Count; i++)
                                    {
                                        string epc = epcList[i];
                                        if (!assetByEpc.ContainsKey(epc)) continue;
                                        var ar = assetByEpc[epc];
                                        if (!GetStr(ar, "status").Equals("IN_STOCK", StringComparison.OrdinalIgnoreCase)) continue;
                                        int avail = Math.Max(0, GetInt(ar, "quantity", 0));
                                        int isBulk = GetInt(ar, "is_bulk", 0);
                                        int takeQty = requestedQtyByEpc.ContainsKey(epc) ? requestedQtyByEpc[epc] : (isBulk == 1 ? avail : 1);
                                        if (takeQty <= 0 || takeQty > avail)
                                        {
                                            ExecNonQueryInternal(db, "ROLLBACK;");
                                            return serializer.Serialize(new Dictionary<string, object> {
                                                { "success", false },
                                                { "error", "Thẻ " + epc + " chỉ còn " + avail + " sản phẩm trong kho (yêu cầu xuất " + takeQty + ")." }
                                            });
                                        }
                                        deductions.Add(new Dictionary<string, object> {
                                            { "id", GetStr(ar, "id") }, { "item_id", GetStr(ar, "item_id") }, { "epc", epc },
                                            { "is_bulk", isBulk }, { "avail", avail }, { "take", takeQty }
                                        });
                                    }
                                    for (int i = 0; i < deductions.Count; i++)
                                    {
                                        var d = deductions[i];
                                        string aId = GetStr(d, "id");
                                        string itId = GetStr(d, "item_id");
                                        string epc = GetStr(d, "epc");
                                        int isBulk = GetInt(d, "is_bulk", 0);
                                        int avail = GetInt(d, "avail", 0);
                                        int takeQty = GetInt(d, "take", 1);
                                        if (isBulk == 1 && avail - takeQty > 0)
                                        {
                                            Execute(db, "UPDATE assets SET quantity = quantity - ?, updated_at = ? WHERE id = ? AND status = 'IN_STOCK'", takeQty, now, aId);
                                        }
                                        else
                                        {
                                            Execute(db, "UPDATE assets SET quantity = 0, status = 'DISPATCHED', updated_at = ? WHERE id = ? AND status = 'IN_STOCK'", now, aId);
                                        }
                                        if (!string.IsNullOrEmpty(itId))
                                        {
                                            itemCounts[itId] = itemCounts.ContainsKey(itId) ? (itemCounts[itId] + takeQty) : takeQty;
                                            if (!scannedEpcsByItem.ContainsKey(itId)) scannedEpcsByItem[itId] = new List<string>();
                                            scannedEpcsByItem[itId].Add(epc);
                                        }
                                        count += takeQty;
                                    }
                                    if (count <= 0)
                                    {
                                        ExecNonQueryInternal(db, "ROLLBACK;");
                                        return serializer.Serialize(new Dictionary<string, object> {
                                            { "success", false },
                                            { "error", "Không có thẻ RFID hợp lệ đang tồn kho để xuất." }
                                        });
                                    }
                                    foreach (var kv in itemCounts)
                                    {
                                        var itemEpcs = scannedEpcsByItem.ContainsKey(kv.Key) ? scannedEpcsByItem[kv.Key] : new List<string>();
                                        if (existingEpcsByItem.ContainsKey(kv.Key))
                                        {
                                            var merged = new List<string>(existingEpcsByItem[kv.Key]);
                                            for (int k = 0; k < itemEpcs.Count; k++)
                                            {
                                                if (!merged.Contains(itemEpcs[k])) merged.Add(itemEpcs[k]);
                                            }
                                            Execute(db, "UPDATE goods_delivery_items SET picked_quantity = picked_quantity + ?, epcs_json = ? WHERE gdn_id = ? AND item_id = ?", kv.Value, serializer.Serialize(merged), gdnId, kv.Key);
                                        }
                                        else
                                        {
                                            Execute(db, "INSERT INTO goods_delivery_items (id, gdn_id, item_id, quantity, picked_quantity, epcs_json) VALUES (?, ?, ?, ?, ?, ?)",
                                                Guid.NewGuid().ToString(), gdnId, kv.Key, kv.Value, kv.Value, serializer.Serialize(itemEpcs));
                                        }
                                    }
                                }

                                if (count <= 0)
                                {
                                    ExecNonQueryInternal(db, "ROLLBACK;");
                                    return serializer.Serialize(new Dictionary<string, object> {
                                        { "success", false },
                                        { "error", "Không có thẻ RFID nào được xuất." }
                                    });
                                }
                                Execute(db, "UPDATE goods_deliveries SET status = 'COMPLETED' WHERE id = ?", gdnId);
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "dispatched_epcs", count } });
                        }

                        if (path == "/api/v1/stocktakes")
                        {
                            string binCode = GetStr(body, "bin_code").Trim().ToUpperInvariant();
                            string filterSku = GetStr(body, "sku").Trim();
                            var epcList = new List<string>();
                            var epcSeen = new HashSet<string>();
                            object[] rawEpcs = (body != null && body.ContainsKey("epcs")) ? (body["epcs"] as object[]) : null;
                            if (rawEpcs != null)
                            {
                                for (int i = 0; i < rawEpcs.Length; i++)
                                {
                                    string cleanEpc = Convert.ToString(rawEpcs[i] ?? "").Trim().ToUpperInvariant();
                                    if (!string.IsNullOrEmpty(cleanEpc) && epcSeen.Add(cleanEpc)) epcList.Add(cleanEpc);
                                }
                            }
                            if (epcList.Count == 0 && string.IsNullOrEmpty(filterSku)) return null;

                            var allAssets = Query(db, @"
                                SELECT a.rfid_epc, i.sku, i.name, b.code AS bin_code
                                FROM assets a
                                LEFT JOIN items i ON a.item_id = i.id
                                LEFT JOIN bins b ON a.bin_id = b.id
                                WHERE a.status = 'IN_STOCK'
                            ");
                            var knownByEpc = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                            for (int f = 0; f < allAssets.Count; f++)
                            {
                                string kEpc = GetStr(allAssets[f], "rfid_epc");
                                if (!string.IsNullOrEmpty(kEpc))
                                {
                                    knownByEpc[kEpc] = allAssets[f];
                                }
                            }

                            string stId = Guid.NewGuid().ToString();
                            string stCode = "KK-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                            string now = DateTime.Now.ToString("s");
                            int matched = 0;
                            int misplaced = 0;
                            int unknown = 0;
                            int missing = 0;
                            int totalScannedAccepted = 0;

                            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                            try
                            {
                                for (int i = 0; i < epcList.Count; i++)
                                {
                                    string epc = epcList[i];
                                    string status = "UNKNOWN";
                                    string sku = null;
                                    string name = null;
                                    string recordedBin = null;
                                    Dictionary<string, object> asset;
                                    if (knownByEpc.TryGetValue(epc, out asset))
                                    {
                                        sku = GetStr(asset, "sku", null);
                                        name = GetStr(asset, "name", null);
                                        recordedBin = GetStr(asset, "bin_code", null);
                                        if (!string.IsNullOrEmpty(filterSku) && !string.Equals(sku ?? "", filterSku, StringComparison.OrdinalIgnoreCase))
                                        {
                                            continue;
                                        }
                                        bool sameBin = string.IsNullOrEmpty(binCode) ||
                                            string.Equals(recordedBin ?? "", binCode, StringComparison.OrdinalIgnoreCase);
                                        status = sameBin ? "MATCH" : "MISPLACED";
                                    }
                                    else if (!string.IsNullOrEmpty(filterSku))
                                    {
                                        continue;
                                    }
                                    totalScannedAccepted++;
                                    if (status == "MATCH") matched++;
                                    else if (status == "MISPLACED") misplaced++;
                                    else unknown++;
                                    Execute(db, "INSERT INTO stocktake_items (id, stocktake_id, epc, status, sku, name, recorded_bin) VALUES (?, ?, ?, ?, ?, ?, ?)",
                                        Guid.NewGuid().ToString(), stId, epc, status, sku, name, recordedBin);
                                }
                                for (int f = 0; f < allAssets.Count; f++)
                                {
                                    string aEpc = GetStr(allAssets[f], "rfid_epc");
                                    if (string.IsNullOrEmpty(aEpc) || epcSeen.Contains(aEpc)) continue;
                                    string aBin = GetStr(allAssets[f], "bin_code", null);
                                    string aSku = GetStr(allAssets[f], "sku", null);
                                    bool inBinScope = string.IsNullOrEmpty(binCode) ||
                                        string.Equals(aBin ?? "", binCode, StringComparison.OrdinalIgnoreCase);
                                    bool inSkuScope = string.IsNullOrEmpty(filterSku) ||
                                        string.Equals(aSku ?? "", filterSku, StringComparison.OrdinalIgnoreCase);
                                    if (inBinScope && inSkuScope)
                                    {
                                        missing++;
                                        Execute(db, "INSERT INTO stocktake_items (id, stocktake_id, epc, status, sku, name, recorded_bin) VALUES (?, ?, ?, 'MISSING', ?, ?, ?)",
                                            Guid.NewGuid().ToString(), stId, aEpc, aSku, GetStr(allAssets[f], "name", null), aBin);
                                    }
                                }
                                Execute(db, "INSERT INTO stocktakes (id, code, bin_code, total_scanned, matched, missing, expected_stock, misplaced, unknown, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                                    stId, stCode, string.IsNullOrEmpty(binCode) ? null : binCode, totalScannedAccepted, matched, missing, matched + missing, misplaced, unknown, now);
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }
                            return serializer.Serialize(new Dictionary<string, object>
                            {
                                { "success", true }, { "id", stId }, { "code", stCode },
                                { "matched", matched }, { "missing", missing }, { "misplaced", misplaced }, { "unknown", unknown }
                            });
                        }

                        if (path == "/api/v1/pos/checkout")
                        {
                            double bodyTotal = GetDbl(body, "total_amount", 0);
                            string accountId = GetStr(body, "account_id").Trim();
                            string salespersonName = GetStr(body, "salesperson_name").Trim();
                            string customerId = GetStr(body, "customer_id").Trim();
                            string customerName = GetStr(body, "customer_name").Trim();
                            string couponCode = GetStr(body, "coupon_code").Trim().ToUpperInvariant();
                            string now = DateTime.Now.ToString("s");
                            string orderId = Guid.NewGuid().ToString();
                            string orderCode = "POS-" + DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + orderId.Substring(0, 4).ToUpperInvariant();
                            int totalItems = 0;
                            object[] itemsArr = (body != null && body.ContainsKey("items")) ? (body["items"] as object[]) : new object[0];
                            var cartList = ExtractCartItemsList(body);

                            double subtotal = 0;
                            for (int i = 0; i < cartList.Count; i++)
                            {
                                int q = Math.Max(0, GetInt(cartList[i], "quantity", GetInt(cartList[i], "qty", 1)));
                                double p = Math.Max(0.0, GetDbl(cartList[i], "unit_price", GetDbl(cartList[i], "price", 0)));
                                subtotal += q * p;
                            }
                            if (subtotal <= 0 && bodyTotal > 0) subtotal = bodyTotal;

                            double discountAmount = 0;
                            double vatPercent = Math.Max(0.0, Math.Min(100.0, GetDbl(body, "vat_percent", 0)));
                            double vatAmount = 0;
                            double totalAmount = subtotal;
                            string appliedCouponId = null;
                            string appliedCouponCode = "";
                            HashSet<string> appliedReceiptTargets = null;
                            HashSet<string> appliedReceiptSkuTargets = null;

                            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                            try
                            {
                                if (!string.IsNullOrEmpty(accountId))
                                {
                                    var accRows = Query(db, "SELECT full_name FROM accounts WHERE id = ?", accountId);
                                    if (accRows.Count > 0)
                                    {
                                        string dbName = GetStr(accRows[0], "full_name").Trim();
                                        if (!string.IsNullOrEmpty(dbName)) salespersonName = dbName;
                                    }
                                    else
                                    {
                                        accountId = "";
                                    }
                                }
                                string customerCode = GetStr(body, "customer_code").Trim();
                                if (!string.IsNullOrEmpty(customerId))
                                {
                                    var custRows = Query(db, "SELECT id, code, name FROM customers WHERE id = ? OR UPPER(code) = UPPER(?)", customerId, customerId);
                                    if (custRows.Count > 0)
                                    {
                                        customerId = GetStr(custRows[0], "id");
                                        if (string.IsNullOrEmpty(customerCode)) customerCode = GetStr(custRows[0], "code");
                                        if (string.IsNullOrEmpty(customerName)) customerName = GetStr(custRows[0], "name");
                                    }
                                }
                                if (string.IsNullOrEmpty(customerName)) customerName = "Khách lẻ";

                                if (!string.IsNullOrEmpty(couponCode))
                                {
                                    var cRows = Query(db, "SELECT id, code, discount_type, discount_value, min_order_amount, max_discount_amount, COALESCE(expires_at, '') AS expires_at, usage_limit, used_count, is_active, COALESCE(apply_scope, 'ALL') AS apply_scope, COALESCE(target_skus, '[]') AS target_skus, COALESCE(target_receipts, '[]') AS target_receipts, COALESCE(target_customers, '[]') AS target_customers FROM coupons WHERE UPPER(code) = ?", couponCode);
                                    var cRow = cRows.Count > 0 ? cRows[0] : null;
                                    Dictionary<string, HashSet<string>> epcReceipts;
                                    Dictionary<string, int> skuFallbackCounts;
                                    BuildReceiptContextForCoupon(db, cRow, cartList, serializer, out epcReceipts, out skuFallbackCounts);
                                    var evalRes = EvaluateCoupon(cRow, cartList, DateTime.Now, epcReceipts, skuFallbackCounts, customerId, customerCode);
                                    bool valid = evalRes.ContainsKey("valid") && evalRes["valid"] is bool && (bool)evalRes["valid"];
                                    if (!valid)
                                    {
                                        ExecNonQueryInternal(db, "ROLLBACK;");
                                        return serializer.Serialize(new Dictionary<string, object>
                                        {
                                            { "success", false },
                                            { "error", GetStr(evalRes, "error", "Mã coupon không hợp lệ.") }
                                        });
                                    }
                                    appliedCouponId = GetStr(cRows[0], "id");
                                    appliedCouponCode = GetStr(cRows[0], "code");
                                    discountAmount = GetDbl(evalRes, "discount_amount", 0);
                                    totalAmount = GetDbl(evalRes, "final_amount", Math.Max(0.0, subtotal - discountAmount));
                                    if (string.Equals(GetStr(cRows[0], "apply_scope", "ALL"), "RECEIPTS", StringComparison.OrdinalIgnoreCase))
                                    {
                                        appliedReceiptTargets = new HashSet<string>(
                                            ParseTargetCodes(cRows[0].ContainsKey("target_receipts") ? cRows[0]["target_receipts"] : null, serializer),
                                            StringComparer.OrdinalIgnoreCase);
                                        appliedReceiptSkuTargets = new HashSet<string>(
                                            ParseTargetCodes(cRows[0].ContainsKey("target_skus") ? cRows[0]["target_skus"] : null, serializer),
                                            StringComparer.OrdinalIgnoreCase);
                                    }
                                }

                                if (itemsArr != null)
                                {
                                    for (int i = 0; i < itemsArr.Length; i++)
                                    {
                                        var it = itemsArr[i] as Dictionary<string, object>;
                                        if (it == null) continue;
                                        int qty = GetInt(it, "quantity", GetInt(it, "qty", 1));
                                        totalItems += qty;
                                        string sku = GetStr(it, "sku");
                                        int soldByEpc = 0;
                                        if (it.ContainsKey("epcs") && it["epcs"] is object[])
                                        {
                                            var epcArr = (object[])it["epcs"];
                                            for (int e = 0; e < epcArr.Length && soldByEpc < qty; e++)
                                            {
                                                string epc = Convert.ToString(epcArr[e] ?? "").Trim().ToUpperInvariant();
                                                if (string.IsNullOrEmpty(epc)) continue;
                                                var ex = Query(db, "SELECT id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc = ? AND status = 'IN_STOCK'", epc);
                                                if (ex.Count > 0)
                                                {
                                                    int avail = Math.Max(1, GetInt(ex[0], "quantity", 1));
                                                    int isBulk = GetInt(ex[0], "is_bulk", 0);
                                                    int take = (isBulk == 1) ? Math.Min(qty - soldByEpc, avail) : 1;
                                                    if (isBulk == 1 && avail - take > 0)
                                                    {
                                                        Execute(db, "UPDATE assets SET quantity = quantity - ?, updated_at = ? WHERE id = ?", take, now, GetStr(ex[0], "id"));
                                                    }
                                                    else
                                                    {
                                                        Execute(db, "UPDATE assets SET quantity = 0, status = 'SOLD', updated_at = ? WHERE id = ?", now, GetStr(ex[0], "id"));
                                                    }
                                                    soldByEpc += take;
                                                }
                                            }
                                        }
                                        int rem = qty - soldByEpc;
                                        if (rem > 0)
                                        {
                                            var assetRows = Query(db, "SELECT id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk, COALESCE(inbound_receipt_id, '') AS inbound_receipt_id, COALESCE(inbound_receipt_code, '') AS inbound_receipt_code FROM assets WHERE status = 'IN_STOCK' AND item_id IN (SELECT id FROM items WHERE sku = ?) ORDER BY created_at ASC", sku);
                                            if (appliedReceiptTargets != null && appliedReceiptTargets.Count > 0 &&
                                                (appliedReceiptSkuTargets == null || appliedReceiptSkuTargets.Count == 0 || appliedReceiptSkuTargets.Contains(sku)))
                                            {
                                                assetRows.Sort((a1, a2) =>
                                                {
                                                    bool m1 = appliedReceiptTargets.Contains(GetStr(a1, "inbound_receipt_id")) || appliedReceiptTargets.Contains(GetStr(a1, "inbound_receipt_code"));
                                                    bool m2 = appliedReceiptTargets.Contains(GetStr(a2, "inbound_receipt_id")) || appliedReceiptTargets.Contains(GetStr(a2, "inbound_receipt_code"));
                                                    if (m1 == m2) return 0;
                                                    return m1 ? -1 : 1;
                                                });
                                            }
                                            for (int a = 0; a < assetRows.Count && rem > 0; a++)
                                            {
                                                int avail = Math.Max(1, GetInt(assetRows[a], "quantity", 1));
                                                int isBulk = GetInt(assetRows[a], "is_bulk", 0);
                                                int take = (isBulk == 1) ? Math.Min(rem, avail) : 1;
                                                if (isBulk == 1 && avail - take > 0)
                                                {
                                                    Execute(db, "UPDATE assets SET quantity = quantity - ?, updated_at = ? WHERE id = ?", take, now, GetStr(assetRows[a], "id"));
                                                }
                                                else
                                                {
                                                    Execute(db, "UPDATE assets SET quantity = 0, status = 'SOLD', updated_at = ? WHERE id = ?", now, GetStr(assetRows[a], "id"));
                                                }
                                                rem -= take;
                                            }
                                        }
                                    }
                                }
                                if (!string.IsNullOrEmpty(appliedCouponId))
                                {
                                    Execute(db, "UPDATE coupons SET used_count = used_count + 1 WHERE id = ?", appliedCouponId);
                                }
                                double afterDiscount = Math.Max(0.0, subtotal - discountAmount);
                                vatAmount = vatPercent > 0.0 ? Math.Round(afterDiscount * vatPercent / 100.0, 0, MidpointRounding.AwayFromZero) : 0.0;
                                totalAmount = afterDiscount + vatAmount;
                                string itemsJson = serializer.Serialize(itemsArr ?? new object[0]);
                                Execute(db, @"
                                    INSERT INTO sales_orders (id, code, account_id, salesperson_name, customer_id, customer_name, coupon_code, discount_amount, vat_percent, vat_amount, subtotal_amount, total_amount, total_items, payment_method, created_at, items_json)
                                    VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'CASH', ?, ?)
                                ", orderId, orderCode, string.IsNullOrEmpty(accountId) ? null : accountId, salespersonName, string.IsNullOrEmpty(customerId) ? null : customerId, customerName, string.IsNullOrEmpty(appliedCouponCode) ? null : appliedCouponCode, discountAmount, vatPercent, vatAmount, subtotal, totalAmount, totalItems, now, itemsJson);
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }
                            return serializer.Serialize(new Dictionary<string, object>
                            {
                                { "success", true },
                                { "id", orderId },
                                { "order_code", orderCode },
                                { "account_id", accountId },
                                { "salesperson_name", salespersonName },
                                { "customer_name", customerName },
                                { "coupon_code", appliedCouponCode },
                                { "subtotal_amount", subtotal },
                                { "discount_amount", discountAmount },
                                { "vat_percent", vatPercent },
                                { "vat_amount", vatAmount },
                                { "total_amount", totalAmount },
                                { "total_items", totalItems },
                                { "created_at", now }
                            });
                        }

                        if (path == "/api/v1/pos/return")
                        {
                            string now = DateTime.Now.ToString("s");
                            string reason = GetStr(body, "reason").Trim();
                            if (string.IsNullOrEmpty(reason)) reason = "Khách trả hàng";
                            string accountId = GetStr(body, "account_id").Trim();
                            string salespersonName = GetStr(body, "salesperson_name").Trim();
                            int totalReturned = 0;
                            double totalReturnAmt = 0.0;
                            object[] itemsArr = (body != null && body.ContainsKey("items")) ? (body["items"] as object[]) : new object[0];
                            var returnSummary = new List<Dictionary<string, object>>();
                            string returnId = Guid.NewGuid().ToString();
                            string returnCode = "TH-" + DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + returnId.Substring(0, 4).ToUpperInvariant();

                            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                            try
                            {
                                if (!string.IsNullOrEmpty(accountId) && string.IsNullOrEmpty(salespersonName))
                                {
                                    var accRows = Query(db, "SELECT full_name FROM accounts WHERE id = ?", accountId);
                                    if (accRows.Count > 0) salespersonName = GetStr(accRows[0], "full_name").Trim();
                                }
                                if (itemsArr != null)
                                {
                                    var orders = Query(db, "SELECT id, total_amount, total_items, COALESCE(items_json, '[]') AS items_json FROM sales_orders ORDER BY created_at DESC");
                                    for (int i = 0; i < itemsArr.Length; i++)
                                    {
                                        var it = itemsArr[i] as Dictionary<string, object>;
                                        if (it == null) continue;
                                        int qty = Math.Max(1, GetInt(it, "quantity", GetInt(it, "qty", 1)));
                                        string sku = GetStr(it, "sku");
                                        string itemName = GetStr(it, "name", sku);
                                        double unitPrice = GetDbl(it, "unit_price", GetDbl(it, "price", 0));

                                        int remOrderDeduct = qty;
                                        int actualDeductedForSku = 0;
                                        double actualAmtDeductedForSku = 0.0;
                                        for (int o = 0; o < orders.Count && remOrderDeduct > 0; o++)
                                        {
                                            string ordId = GetStr(orders[o], "id");
                                            double ordTotalAmt = GetDbl(orders[o], "total_amount", 0);
                                            int ordTotalItems = GetInt(orders[o], "total_items", 0);
                                            if (ordTotalItems <= 0) continue;
                                            string rawJson = GetStr(orders[o], "items_json", "[]");

                                            object[] ordItems = null;
                                            try
                                            {
                                                ordItems = serializer.DeserializeObject(rawJson) as object[];
                                            }
                                            catch
                                            {
                                                ordItems = null;
                                            }

                                            if (ordItems != null && ordItems.Length > 0)
                                            {
                                                bool orderModified = false;
                                                var updatedList = new List<Dictionary<string, object>>();
                                                int deductedInOrder = 0;
                                                double deductedAmtInOrder = 0.0;

                                                for (int k = 0; k < ordItems.Length; k++)
                                                {
                                                    var oi = ordItems[k] as Dictionary<string, object>;
                                                    if (oi == null) continue;
                                                    string oiSku = GetStr(oi, "sku");
                                                    int oiQty = Math.Max(0, GetInt(oi, "quantity", GetInt(oi, "qty", 1)));
                                                    double oiPrice = GetDbl(oi, "unit_price", GetDbl(oi, "price", unitPrice));

                                                    if (remOrderDeduct > 0 && string.Equals(oiSku, sku, StringComparison.OrdinalIgnoreCase) && oiQty > 0)
                                                    {
                                                        int take = Math.Min(remOrderDeduct, oiQty);
                                                        oiQty -= take;
                                                        remOrderDeduct -= take;
                                                        deductedInOrder += take;
                                                        actualDeductedForSku += take;
                                                        deductedAmtInOrder += (take * oiPrice);
                                                        orderModified = true;
                                                    }

                                                    if (oiQty > 0)
                                                    {
                                                        oi["quantity"] = oiQty;
                                                        updatedList.Add(oi);
                                                    }
                                                }

                                                if (orderModified)
                                                {
                                                    int newTotalItems = Math.Max(0, ordTotalItems - deductedInOrder);
                                                    double newTotalAmt = Math.Max(0.0, ordTotalAmt - deductedAmtInOrder);
                                                    double droppedAmt = Math.Max(0.0, ordTotalAmt - newTotalAmt);
                                                    actualAmtDeductedForSku += droppedAmt;
                                                    orders[o]["total_items"] = newTotalItems;
                                                    orders[o]["total_amount"] = newTotalAmt;
                                                    orders[o]["items_json"] = serializer.Serialize(updatedList);
                                                    if (updatedList.Count == 0 || newTotalItems <= 0)
                                                    {
                                                        Execute(db, "DELETE FROM sales_orders WHERE id = ?", ordId);
                                                    }
                                                    else
                                                    {
                                                        Execute(db, "UPDATE sales_orders SET total_amount = ?, total_items = ?, items_json = ? WHERE id = ?",
                                                            newTotalAmt, newTotalItems, GetStr(orders[o], "items_json"), ordId);
                                                    }
                                                }
                                            }
                                        }

                                        if (actualDeductedForSku <= 0) continue;

                                        int restoredByEpc = 0;
                                        if (it.ContainsKey("epcs") && it["epcs"] is object[])
                                        {
                                            var epcArr = (object[])it["epcs"];
                                            for (int e = 0; e < epcArr.Length && restoredByEpc < actualDeductedForSku; e++)
                                            {
                                                string epc = Convert.ToString(epcArr[e] ?? "").Trim().ToUpperInvariant();
                                                if (string.IsNullOrEmpty(epc)) continue;
                                                var ex = Query(db, "SELECT id, status FROM assets WHERE rfid_epc = ?", epc);
                                                if (ex.Count > 0)
                                                {
                                                    string st = GetStr(ex[0], "status");
                                                    if (st == "SOLD" || st == "DISPATCHED")
                                                    {
                                                        Execute(db, "UPDATE assets SET status = 'IN_STOCK', updated_at = ? WHERE id = ?", now, GetStr(ex[0], "id"));
                                                        restoredByEpc++;
                                                    }
                                                }
                                            }
                                        }

                                        int remRestore = actualDeductedForSku - restoredByEpc;
                                        if (remRestore > 0 && !string.IsNullOrEmpty(sku))
                                        {
                                            var soldAssets = Query(db, @"
                                                SELECT id FROM assets
                                                WHERE status = 'SOLD'
                                                  AND item_id IN (SELECT id FROM items WHERE sku = ?)
                                                ORDER BY updated_at DESC
                                                LIMIT ?
                                            ", sku, remRestore);
                                            for (int a = 0; a < soldAssets.Count; a++)
                                            {
                                                Execute(db, "UPDATE assets SET status = 'IN_STOCK', updated_at = ? WHERE id = ?", now, GetStr(soldAssets[a], "id"));
                                            }
                                        }

                                        totalReturned += actualDeductedForSku;
                                        totalReturnAmt += actualAmtDeductedForSku;
                                        returnSummary.Add(new Dictionary<string, object>
                                        {
                                            { "sku", sku },
                                            { "name", itemName },
                                            { "quantity", actualDeductedForSku },
                                            { "unit_price", unitPrice },
                                            { "amount", actualAmtDeductedForSku }
                                        });
                                    }
                                }
                                if (totalReturned <= 0)
                                {
                                    ExecNonQueryInternal(db, "ROLLBACK;");
                                    return null;
                                }
                                Execute(db, @"
                                    INSERT INTO sales_returns (id, code, account_id, salesperson_name, reason, total_amount, total_items, items_json, created_at)
                                    VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)
                                ", returnId, returnCode, string.IsNullOrEmpty(accountId) ? null : accountId, salespersonName, reason, totalReturnAmt, totalReturned, serializer.Serialize(returnSummary), now);
                                ExecNonQueryInternal(db, "COMMIT;");
                            }
                            catch
                            {
                                ExecNonQueryInternal(db, "ROLLBACK;");
                                throw;
                            }
                            return serializer.Serialize(new Dictionary<string, object>
                            {
                                { "success", true },
                                { "returned_items", totalReturned },
                                { "return_code", returnCode },
                                { "reason", reason },
                                { "total_amount", totalReturnAmt }
                            });
                        }

                        if (path == "/api/v1/accounts/sync-batch")
                        {
                            var batchList = ExtractBatchRecords(bodyJson, body, serializer);
                            int synced = UpsertSyncedStaffAccountsInternal(db, batchList, serializer);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "synced", synced } });
                        }

                        if (path == "/api/v1/sales-orders/sync-batch")
                        {
                            var batchList = ExtractBatchRecords(bodyJson, body, serializer);
                            int synced = UpsertSyncedSalesOrdersInternal(db, batchList, serializer);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "synced", synced } });
                        }

                        if (path == "/api/v1/sales-returns/sync-batch")
                        {
                            var batchList = ExtractBatchRecords(bodyJson, body, serializer);
                            int synced = UpsertSyncedSalesReturnsInternal(db, batchList, serializer);
                            return serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "synced", synced } });
                        }
                    }

                    return null;
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        private static List<Dictionary<string, object>> ExtractCartItemsList(Dictionary<string, object> body)
        {
            var result = new List<Dictionary<string, object>>();
            if (body == null || !body.ContainsKey("items")) return result;
            var arr = body["items"] as object[];
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    var d = arr[i] as Dictionary<string, object>;
                    if (d != null) result.Add(d);
                }
            }
            return result;
        }

        private static List<string> ParseTargetCodes(object raw, JavaScriptSerializer serializer)
        {
            var skus = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            object[] arr = raw as object[];
            if (arr == null && raw is IList<string>)
            {
                var list = (IList<string>)raw;
                for (int i = 0; i < list.Count; i++)
                {
                    string s = (list[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(s) && seen.Add(s)) skus.Add(s);
                }
                return skus;
            }
            if (arr == null && raw is string)
            {
                string rawStr = ((string)raw).Trim();
                if (rawStr.StartsWith("["))
                {
                    try
                    {
                        arr = serializer.DeserializeObject(rawStr) as object[];
                    }
                    catch
                    {
                        arr = null;
                    }
                }
                else if (!string.IsNullOrEmpty(rawStr))
                {
                    string[] split = rawStr.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < split.Length; i++)
                    {
                        string s = split[i].Trim();
                        if (!string.IsNullOrEmpty(s) && seen.Add(s)) skus.Add(s);
                    }
                    return skus;
                }
            }
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    string s = Convert.ToString(arr[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(s) && seen.Add(s)) skus.Add(s);
                }
            }
            return skus;
        }

        private static Dictionary<string, object> ParseAndValidateCouponInput(Dictionary<string, object> body, JavaScriptSerializer serializer, out string error)
        {
            error = null;
            string code = GetStr(body, "code").Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(code))
            {
                error = "Vui lòng nhập mã coupon.";
                return null;
            }
            string discountType = GetStr(body, "discount_type", "PERCENT").Trim().ToUpperInvariant();
            if (discountType != "PERCENT" && discountType != "FIXED")
            {
                discountType = "PERCENT";
            }
            double discountValue = GetDbl(body, "discount_value", 0);
            if (discountValue <= 0)
            {
                error = "Giá trị giảm giá phải lớn hơn 0.";
                return null;
            }
            if (discountType == "PERCENT" && discountValue > 100)
            {
                error = "Giảm theo % không được vượt quá 100%.";
                return null;
            }
            double minOrder = Math.Max(0.0, GetDbl(body, "min_order_amount", 0));
            double maxDiscount = discountType == "PERCENT" ? Math.Max(0.0, GetDbl(body, "max_discount_amount", 0)) : 0.0;
            int usageLimit = Math.Max(0, GetInt(body, "usage_limit", 0));
            int isActive = GetInt(body, "is_active", 1) != 0 ? 1 : 0;
            string expiresAt = GetStr(body, "expires_at").Trim();
            if (!string.IsNullOrEmpty(expiresAt))
            {
                DateTime parsedDate;
                if (!DateTime.TryParseExact(expiresAt, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedDate) &&
                    !DateTime.TryParse(expiresAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedDate))
                {
                    error = "Hạn sử dụng không hợp lệ.";
                    return null;
                }
                expiresAt = parsedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            string applyScope = GetStr(body, "apply_scope", "ALL").Trim().ToUpperInvariant();
            if (applyScope != "ALL" && applyScope != "ITEMS" && applyScope != "RECEIPTS") applyScope = "ALL";
            object rawTargets = (body != null && body.ContainsKey("target_skus")) ? body["target_skus"] : null;
            var targetSkus = ParseTargetCodes(rawTargets, serializer);
            object rawReceipts = (body != null && body.ContainsKey("target_receipts")) ? body["target_receipts"] : null;
            var targetReceipts = ParseTargetCodes(rawReceipts, serializer);
            if (applyScope == "ITEMS" && targetSkus.Count == 0)
            {
                error = "Vui lòng chọn ít nhất một sản phẩm áp dụng coupon.";
                return null;
            }
            if (applyScope == "RECEIPTS" && targetReceipts.Count == 0)
            {
                error = "Vui lòng chọn ít nhất một phiếu nhập hàng áp dụng coupon.";
                return null;
            }
            string receiptItemScope = GetStr(body, "receipt_item_scope", "").Trim().ToUpperInvariant();
            if (applyScope == "RECEIPTS" && (receiptItemScope == "SELECTED" || receiptItemScope == "ITEMS") && targetSkus.Count == 0)
            {
                error = "Vui lòng chọn ít nhất một sản phẩm trong phiếu nhập áp dụng coupon.";
                return null;
            }
            if (applyScope == "RECEIPTS" && receiptItemScope == "ALL") targetSkus.Clear();
            if (applyScope != "ITEMS" && applyScope != "RECEIPTS") targetSkus.Clear();
            if (applyScope != "RECEIPTS") targetReceipts.Clear();

            string customerScope = GetStr(body, "customer_scope", "").Trim().ToUpperInvariant();
            object rawCustomers = (body != null && body.ContainsKey("target_customers")) ? body["target_customers"] : null;
            var targetCustomers = ParseTargetCodes(rawCustomers, serializer);
            if (customerScope == "CUSTOMERS" && targetCustomers.Count == 0)
            {
                error = "Vui lòng chọn ít nhất một khách hàng áp dụng coupon.";
                return null;
            }
            if (customerScope == "ALL") targetCustomers.Clear();

            return new Dictionary<string, object>
            {
                { "code", code },
                { "discount_type", discountType },
                { "discount_value", discountValue },
                { "min_order_amount", minOrder },
                { "max_discount_amount", maxDiscount },
                { "expires_at", expiresAt },
                { "usage_limit", usageLimit },
                { "is_active", isActive },
                { "apply_scope", applyScope },
                { "target_skus", serializer.Serialize(targetSkus) },
                { "target_receipts", serializer.Serialize(targetReceipts) },
                { "target_customers", serializer.Serialize(targetCustomers) }
            };
        }

        private static void BuildReceiptContextForCoupon(
            IntPtr db,
            Dictionary<string, object> coupon,
            List<Dictionary<string, object>> cartItems,
            JavaScriptSerializer serializer,
            out Dictionary<string, HashSet<string>> epcReceipts,
            out Dictionary<string, int> skuFallbackCounts)
        {
            epcReceipts = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            skuFallbackCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (coupon == null || cartItems == null) return;
            string scope = GetStr(coupon, "apply_scope", "ALL").Trim().ToUpperInvariant();
            if (scope != "RECEIPTS") return;

            var targetReceipts = new HashSet<string>(
                ParseTargetCodes(coupon.ContainsKey("target_receipts") ? coupon["target_receipts"] : null, serializer),
                StringComparer.OrdinalIgnoreCase);
            if (targetReceipts.Count == 0) return;

            var scannedEpcs = new List<string>();
            var scannedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var skuList = new List<string>();
            var skuSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < cartItems.Count; i++)
            {
                var it = cartItems[i];
                if (it == null) continue;
                string sku = GetStr(it, "sku").Trim();
                if (!string.IsNullOrEmpty(sku) && skuSet.Add(sku)) skuList.Add(sku);
                object rawEpcs = it.ContainsKey("epcs") ? it["epcs"] : null;
                var lineEpcs = ParseTargetCodes(rawEpcs, serializer);
                for (int e = 0; e < lineEpcs.Count; e++)
                {
                    string epc = lineEpcs[e].ToUpperInvariant();
                    if (scannedSet.Add(epc)) scannedEpcs.Add(epc);
                }
            }

            if (scannedEpcs.Count > 0)
            {
                var ph = new string[scannedEpcs.Count];
                var qArgs = new object[scannedEpcs.Count];
                for (int i = 0; i < scannedEpcs.Count; i++)
                {
                    ph[i] = "?";
                    qArgs[i] = scannedEpcs[i];
                }
                var aRows = Query(db, "SELECT rfid_epc, COALESCE(inbound_receipt_id, '') AS inbound_receipt_id, COALESCE(inbound_receipt_code, '') AS inbound_receipt_code FROM assets WHERE rfid_epc IN (" + string.Join(",", ph) + ")", qArgs);
                for (int i = 0; i < aRows.Count; i++)
                {
                    string epc = GetStr(aRows[i], "rfid_epc").Trim().ToUpperInvariant();
                    if (string.IsNullOrEmpty(epc)) continue;
                    var refs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    string rId = GetStr(aRows[i], "inbound_receipt_id").Trim();
                    string rCode = GetStr(aRows[i], "inbound_receipt_code").Trim();
                    if (!string.IsNullOrEmpty(rId)) refs.Add(rId);
                    if (!string.IsNullOrEmpty(rCode)) refs.Add(rCode);
                    epcReceipts[epc] = refs;
                }
            }

            if (skuList.Count > 0)
            {
                var skuPh = new string[skuList.Count];
                var skuArgs = new object[skuList.Count];
                for (int i = 0; i < skuList.Count; i++)
                {
                    skuPh[i] = "?";
                    skuArgs[i] = skuList[i];
                }
                var inStockRows = Query(db, "SELECT a.rfid_epc, i.sku, COALESCE(a.inbound_receipt_id, '') AS inbound_receipt_id, COALESCE(a.inbound_receipt_code, '') AS inbound_receipt_code FROM assets a JOIN items i ON a.item_id = i.id WHERE a.status = 'IN_STOCK' AND i.sku IN (" + string.Join(",", skuPh) + ")", skuArgs);
                for (int i = 0; i < inStockRows.Count; i++)
                {
                    string epc = GetStr(inStockRows[i], "rfid_epc").Trim().ToUpperInvariant();
                    if (scannedSet.Contains(epc)) continue;
                    string rId = GetStr(inStockRows[i], "inbound_receipt_id").Trim();
                    string rCode = GetStr(inStockRows[i], "inbound_receipt_code").Trim();
                    if (targetReceipts.Contains(rId) || targetReceipts.Contains(rCode))
                    {
                        string sku = GetStr(inStockRows[i], "sku").Trim();
                        skuFallbackCounts[sku] = skuFallbackCounts.ContainsKey(sku) ? (skuFallbackCounts[sku] + 1) : 1;
                    }
                }
            }
        }

        public static Dictionary<string, object> EvaluateCoupon(
            Dictionary<string, object> coupon,
            List<Dictionary<string, object>> cartItems,
            DateTime today,
            Dictionary<string, HashSet<string>> epcReceipts = null,
            Dictionary<string, int> skuFallbackCounts = null,
            string customerId = null,
            string customerCode = null)
        {
            if (coupon == null)
            {
                return new Dictionary<string, object> { { "valid", false }, { "error", "Không tìm thấy mã coupon." } };
            }
            if (GetInt(coupon, "is_active", 1) != 1)
            {
                return new Dictionary<string, object> { { "valid", false }, { "error", "Mã coupon đang tạm tắt." } };
            }
            string exp = GetStr(coupon, "expires_at").Trim();
            if (!string.IsNullOrEmpty(exp))
            {
                DateTime expDate;
                if (DateTime.TryParseExact(exp, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out expDate) ||
                    DateTime.TryParse(exp, CultureInfo.InvariantCulture, DateTimeStyles.None, out expDate))
                {
                    if (today.Date > expDate.Date)
                    {
                        return new Dictionary<string, object> { { "valid", false }, { "error", "Mã coupon đã hết hạn (" + expDate.ToString("dd/MM/yyyy") + ")." } };
                    }
                }
            }
            int usageLimit = GetInt(coupon, "usage_limit", 0);
            int usedCount = GetInt(coupon, "used_count", 0);
            if (usageLimit > 0 && usedCount >= usageLimit)
            {
                return new Dictionary<string, object> { { "valid", false }, { "error", "Mã coupon đã hết lượt sử dụng." } };
            }

            var custSerializer = new JavaScriptSerializer();
            object rawCustomers = coupon.ContainsKey("target_customers") ? coupon["target_customers"] : null;
            var targetCustomers = ParseTargetCodes(rawCustomers, custSerializer);
            if (targetCustomers.Count > 0)
            {
                var targetCustSet = new HashSet<string>(targetCustomers, StringComparer.OrdinalIgnoreCase);
                string cleanCustId = (customerId ?? "").Trim();
                string cleanCustCode = (customerCode ?? "").Trim();
                if (string.IsNullOrEmpty(cleanCustId) && string.IsNullOrEmpty(cleanCustCode))
                {
                    return new Dictionary<string, object> { { "valid", false }, { "error", "Mã coupon này chỉ áp dụng cho khách hàng chỉ định. Vui lòng chọn khách hàng." } };
                }
                bool matchedCust = (!string.IsNullOrEmpty(cleanCustId) && targetCustSet.Contains(cleanCustId)) ||
                    (!string.IsNullOrEmpty(cleanCustCode) && targetCustSet.Contains(cleanCustCode));
                if (!matchedCust)
                {
                    return new Dictionary<string, object> { { "valid", false }, { "error", "Khách hàng hiện tại không thuộc đối tượng áp dụng của mã coupon này." } };
                }
            }

            double cartSubtotal = 0.0;
            if (cartItems != null)
            {
                for (int i = 0; i < cartItems.Count; i++)
                {
                    var it = cartItems[i];
                    if (it == null) continue;
                    int qty = Math.Max(0, GetInt(it, "quantity", GetInt(it, "qty", 1)));
                    double unitPrice = Math.Max(0.0, GetDbl(it, "unit_price", GetDbl(it, "price", 0)));
                    cartSubtotal += (qty * unitPrice);
                }
            }
            if (cartSubtotal <= 0.0)
            {
                return new Dictionary<string, object> { { "valid", false }, { "error", "Giỏ hàng đang trống." } };
            }

            double minOrder = Math.Max(0.0, GetDbl(coupon, "min_order_amount", 0));
            if (minOrder > 0.0 && cartSubtotal < minOrder)
            {
                return new Dictionary<string, object>
                {
                    { "valid", false },
                    { "error", "Đơn hàng tối thiểu phải từ " + ((decimal)minOrder).ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ." }
                };
            }

            string scope = GetStr(coupon, "apply_scope", "ALL").Trim().ToUpperInvariant();
            double eligibleSubtotal = cartSubtotal;
            if (scope == "ITEMS")
            {
                var serializer = new JavaScriptSerializer();
                object rawTargets = coupon.ContainsKey("target_skus") ? coupon["target_skus"] : null;
                var targetSkus = ParseTargetCodes(rawTargets, serializer);
                var targetSet = new HashSet<string>(targetSkus, StringComparer.OrdinalIgnoreCase);
                eligibleSubtotal = 0.0;
                for (int i = 0; i < cartItems.Count; i++)
                {
                    var it = cartItems[i];
                    if (it == null) continue;
                    string sku = GetStr(it, "sku").Trim();
                    if (!targetSet.Contains(sku)) continue;
                    int qty = Math.Max(0, GetInt(it, "quantity", GetInt(it, "qty", 1)));
                    double unitPrice = Math.Max(0.0, GetDbl(it, "unit_price", GetDbl(it, "price", 0)));
                    eligibleSubtotal += (qty * unitPrice);
                }
                if (eligibleSubtotal <= 0.0)
                {
                    return new Dictionary<string, object> { { "valid", false }, { "error", "Giỏ hàng chưa có sản phẩm thuộc phạm vi giảm giá của coupon này." } };
                }
            }
            else if (scope == "RECEIPTS")
            {
                var serializer = new JavaScriptSerializer();
                object rawReceipts = coupon.ContainsKey("target_receipts") ? coupon["target_receipts"] : null;
                var targetSet = new HashSet<string>(ParseTargetCodes(rawReceipts, serializer), StringComparer.OrdinalIgnoreCase);
                object rawSkuFilter = coupon.ContainsKey("target_skus") ? coupon["target_skus"] : null;
                var skuFilterSet = new HashSet<string>(ParseTargetCodes(rawSkuFilter, serializer), StringComparer.OrdinalIgnoreCase);
                var remainingFallback = skuFallbackCounts != null
                    ? new Dictionary<string, int>(skuFallbackCounts, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                eligibleSubtotal = 0.0;
                for (int i = 0; i < cartItems.Count; i++)
                {
                    var it = cartItems[i];
                    if (it == null) continue;
                    string sku = GetStr(it, "sku").Trim();
                    if (skuFilterSet.Count > 0 && !skuFilterSet.Contains(sku)) continue;
                    int qty = Math.Max(0, GetInt(it, "quantity", GetInt(it, "qty", 1)));
                    double unitPrice = Math.Max(0.0, GetDbl(it, "unit_price", GetDbl(it, "price", 0)));
                    if (qty <= 0 || unitPrice <= 0.0) continue;

                    int scannedAssetCount = 0;
                    int matchedEpcCount = 0;
                    object rawEpcs = it.ContainsKey("epcs") ? it["epcs"] : null;
                    var lineEpcs = ParseTargetCodes(rawEpcs, serializer);
                    if (epcReceipts != null)
                    {
                        for (int e = 0; e < lineEpcs.Count && scannedAssetCount < qty; e++)
                        {
                            string epc = lineEpcs[e].ToUpperInvariant();
                            HashSet<string> refs;
                            if (epcReceipts.TryGetValue(epc, out refs))
                            {
                                scannedAssetCount++;
                                foreach (string r in refs)
                                {
                                    if (targetSet.Contains(r))
                                    {
                                        matchedEpcCount++;
                                        break;
                                    }
                                }
                            }
                        }
                    }

                    int unscanned = Math.Max(0, qty - scannedAssetCount);
                    int fallbackMatch = 0;
                    if (unscanned > 0 && remainingFallback.ContainsKey(sku) && remainingFallback[sku] > 0)
                    {
                        fallbackMatch = Math.Min(unscanned, remainingFallback[sku]);
                        remainingFallback[sku] -= fallbackMatch;
                    }
                    int eligibleQty = Math.Min(qty, matchedEpcCount + fallbackMatch);
                    eligibleSubtotal += (eligibleQty * unitPrice);
                }
                if (eligibleSubtotal <= 0.0)
                {
                    return new Dictionary<string, object>
                    {
                        { "valid", false },
                        { "error", skuFilterSet.Count > 0 ? "Giỏ hàng chưa có sản phẩm được chọn thuộc phiếu nhập hàng của coupon này." : "Giỏ hàng chưa có sản phẩm thuộc phiếu nhập hàng của coupon này." }
                    };
                }
            }

            string dtype = GetStr(coupon, "discount_type", "PERCENT").Trim().ToUpperInvariant();
            double dval = Math.Max(0.0, GetDbl(coupon, "discount_value", 0));
            double maxDisc = Math.Max(0.0, GetDbl(coupon, "max_discount_amount", 0));
            double discount = 0.0;
            if (dtype == "PERCENT")
            {
                double pct = Math.Min(100.0, dval);
                discount = Math.Round(eligibleSubtotal * (pct / 100.0), 0, MidpointRounding.AwayFromZero);
                if (maxDisc > 0.0 && discount > maxDisc) discount = maxDisc;
            }
            else
            {
                discount = dval;
            }
            discount = Math.Max(0.0, Math.Min(discount, eligibleSubtotal));
            double finalAmount = Math.Max(0.0, cartSubtotal - discount);

            return new Dictionary<string, object>
            {
                { "valid", true },
                { "code", GetStr(coupon, "code") },
                { "discount_type", dtype },
                { "discount_value", dval },
                { "apply_scope", scope },
                { "subtotal", cartSubtotal },
                { "eligible_amount", eligibleSubtotal },
                { "discount_amount", discount },
                { "final_amount", finalAmount },
                { "coupon", coupon }
            };
        }

        private static void UpsertItem(IntPtr db, string itemId, string sku, string barcode, string name, string unit, double retailPrice, string now)
        {
            UpsertItem(db, itemId, sku, barcode, name, unit, retailPrice, "", now);
        }

        private static void UpsertItem(IntPtr db, string itemId, string sku, string barcode, string name, string unit, double retailPrice, string imageUrl, string now)
        {
            var existing = Query(db, "SELECT id, COALESCE(image_url, '') AS image_url FROM items WHERE sku = ?", sku);
            if (existing.Count > 0)
            {
                string finalImg = !string.IsNullOrEmpty(imageUrl) ? imageUrl : GetStr(existing[0], "image_url");
                Execute(db, @"
                    UPDATE items
                    SET barcode = ?, name = ?, unit = ?, retail_price = ?, image_url = ?
                    WHERE sku = ?
                ", barcode, name, unit, retailPrice, finalImg, sku);
            }
            else
            {
                Execute(db, @"
                    INSERT INTO items (id, sku, barcode, name, unit, retail_price, cost_price, image_url, created_at)
                    VALUES (?, ?, ?, ?, ?, ?, 0, ?, ?)
                ", itemId, sku, barcode, name, unit, retailPrice, imageUrl ?? "", now);
            }
        }

        private static string BytesToHex(byte[] bytes)
        {
            if (bytes == null) return "";
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                sb.Append(bytes[i].ToString("x2"));
            }
            return sb.ToString();
        }

        private static byte[] HexToBytes(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length % 2 != 0) return null;
            byte[] res = new byte[hex.Length / 2];
            for (int i = 0; i < res.Length; i++)
            {
                byte b;
                if (!byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                {
                    return null;
                }
                res[i] = b;
            }
            return res;
        }

        public static string HashPassword(string password)
        {
            byte[] salt = new byte[16];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(salt);
            }
            byte[] pwdBytes = Encoding.UTF8.GetBytes(password ?? "");
            byte[] combined = new byte[salt.Length + pwdBytes.Length];
            Buffer.BlockCopy(salt, 0, combined, 0, salt.Length);
            Buffer.BlockCopy(pwdBytes, 0, combined, salt.Length, pwdBytes.Length);
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(combined);
                return "sha256$" + BytesToHex(salt) + "$" + BytesToHex(hash);
            }
        }

        public static bool VerifyPassword(string password, string storedHash)
        {
            if (string.IsNullOrEmpty(storedHash) || password == null) return false;
            string[] parts = storedHash.Split('$');
            if (parts.Length != 3 || parts[0] != "sha256") return false;
            byte[] salt = HexToBytes(parts[1]);
            byte[] expected = HexToBytes(parts[2]);
            if (salt == null || expected == null || expected.Length == 0) return false;
            byte[] pwdBytes = Encoding.UTF8.GetBytes(password);
            byte[] combined = new byte[salt.Length + pwdBytes.Length];
            Buffer.BlockCopy(salt, 0, combined, 0, salt.Length);
            Buffer.BlockCopy(pwdBytes, 0, combined, salt.Length, pwdBytes.Length);
            using (var sha = SHA256.Create())
            {
                byte[] actual = sha.ComputeHash(combined);
                if (actual.Length != expected.Length) return false;
                int diff = 0;
                for (int i = 0; i < actual.Length; i++) diff |= (actual[i] ^ expected[i]);
                return diff == 0;
            }
        }

        public static void StartEmbeddedServer(int port = 3000)
        {
            EnsureInitialized();
            if (_serverRunning) return;
            try
            {
                _httpListener = new TcpListener(IPAddress.Any, port);
                _httpListener.Start();
                _serverRunning = true;
                var t = new Thread(HttpAcceptLoop)
                {
                    IsBackground = true,
                    Name = "EmbeddedWmsHttpThread"
                };
                t.Start();
            }
            catch
            {
                _serverRunning = false;
            }
        }

        private static void HttpAcceptLoop()
        {
            while (_serverRunning && _httpListener != null)
            {
                try
                {
                    var client = _httpListener.AcceptTcpClient();
                    SafeThread.Run(HandleTcpClient, client);
                }
                catch
                {
                    break;
                }
            }
        }

        private static void HandleTcpClient(object state)
        {
            var client = state as TcpClient;
            if (client == null) return;
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 3000;
                    client.SendTimeout = 3000;
                    var stream = client.GetStream();
                    byte[] headerBuf = new byte[8192];
                    int totalRead = 0;
                    int headerEnd = -1;

                    while (totalRead < headerBuf.Length)
                    {
                        int n = stream.Read(headerBuf, totalRead, headerBuf.Length - totalRead);
                        if (n <= 0) break;
                        totalRead += n;
                        for (int i = 0; i <= totalRead - 4; i++)
                        {
                            if (headerBuf[i] == 13 && headerBuf[i + 1] == 10 && headerBuf[i + 2] == 13 && headerBuf[i + 3] == 10)
                            {
                                headerEnd = i + 4;
                                break;
                            }
                        }
                        if (headerEnd >= 0) break;
                    }

                    if (headerEnd < 0) return;

                    string headerText = Encoding.ASCII.GetString(headerBuf, 0, headerEnd);
                    string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length == 0) return;

                    string[] reqParts = lines[0].Split(' ');
                    if (reqParts.Length < 2) return;
                    string method = reqParts[0].Trim().ToUpperInvariant();
                    string rawUrl = reqParts[1].Trim();

                    if (method == "OPTIONS")
                    {
                        byte[] optResp = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 204 No Content\r\n" +
                            "Access-Control-Allow-Origin: *\r\n" +
                            "Access-Control-Allow-Methods: GET, POST, PUT, DELETE, OPTIONS\r\n" +
                            "Access-Control-Allow-Headers: Content-Type, X-Api-Key, Authorization\r\n" +
                            "Connection: close\r\n\r\n");
                        stream.Write(optResp, 0, optResp.Length);
                        return;
                    }

                    int contentLen = 0;
                    bool isChunked = false;
                    for (int i = 1; i < lines.Length; i++)
                    {
                        if (lines[i].StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        {
                            int.TryParse(lines[i].Substring(15).Trim(), out contentLen);
                        }
                        else if (lines[i].StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase) &&
                                 lines[i].IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            isChunked = true;
                        }
                    }

                    string bodyJson = ReadHttpBody(stream, headerBuf, totalRead, headerEnd, contentLen, isChunked);

                    string respJson = HandleApiRequest(method, rawUrl, bodyJson);
                    int statusCode = respJson != null ? 200 : 404;
                    if (respJson == null)
                    {
                        respJson = "{\"error\":\"Not found\"}";
                    }
                    byte[] payload = Encoding.UTF8.GetBytes(respJson);
                    string respHeader = string.Format(
                        "HTTP/1.1 {0} OK\r\n" +
                        "Content-Type: application/json; charset=utf-8\r\n" +
                        "Content-Length: {1}\r\n" +
                        "Access-Control-Allow-Origin: *\r\n" +
                        "Connection: close\r\n\r\n",
                        statusCode, payload.Length);
                    byte[] respHeaderBytes = Encoding.ASCII.GetBytes(respHeader);
                    stream.Write(respHeaderBytes, 0, respHeaderBytes.Length);
                    stream.Write(payload, 0, payload.Length);
                    stream.Flush();

                    if (statusCode == 200 && (method == "POST" || method == "PUT" || method == "DELETE"))
                    {
                        var handler = ExternalDataChanged;
                        if (handler != null)
                        {
                            SafeThread.Run(_ =>
                            {
                                try { handler(); } catch { }
                            });
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private static int ReadNextStreamByte(NetworkStream stream, byte[] initialBuf, ref int initialPos, int initialLen)
        {
            if (initialPos < initialLen)
            {
                return initialBuf[initialPos++];
            }
            return stream.ReadByte();
        }

        private static string ReadHttpBody(NetworkStream stream, byte[] headerBuf, int totalRead, int headerEnd, int contentLen, bool isChunked)
        {
            if (isChunked)
            {
                int pos = headerEnd;
                using (var ms = new MemoryStream())
                {
                    var lineSb = new StringBuilder();
                    while (true)
                    {
                        lineSb.Length = 0;
                        while (true)
                        {
                            int b = ReadNextStreamByte(stream, headerBuf, ref pos, totalRead);
                            if (b < 0 || b == 10) break;
                            if (b != 13) lineSb.Append((char)b);
                        }
                        string sizeLine = lineSb.ToString().Trim();
                        int semi = sizeLine.IndexOf(';');
                        if (semi >= 0) sizeLine = sizeLine.Substring(0, semi).Trim();
                        int chunkSize;
                        if (string.IsNullOrEmpty(sizeLine) || !int.TryParse(sizeLine, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out chunkSize) || chunkSize <= 0)
                        {
                            ReadNextStreamByte(stream, headerBuf, ref pos, totalRead);
                            ReadNextStreamByte(stream, headerBuf, ref pos, totalRead);
                            break;
                        }
                        int remaining = chunkSize;
                        if (pos < totalRead)
                        {
                            int take = Math.Min(remaining, totalRead - pos);
                            ms.Write(headerBuf, pos, take);
                            pos += take;
                            remaining -= take;
                        }
                        byte[] chunkBuf = new byte[Math.Min(4096, Math.Max(1, remaining))];
                        while (remaining > 0)
                        {
                            int r = stream.Read(chunkBuf, 0, Math.Min(chunkBuf.Length, remaining));
                            if (r <= 0) break;
                            ms.Write(chunkBuf, 0, r);
                            remaining -= r;
                        }
                        ReadNextStreamByte(stream, headerBuf, ref pos, totalRead);
                        ReadNextStreamByte(stream, headerBuf, ref pos, totalRead);
                    }
                    byte[] result = ms.ToArray();
                    return result.Length > 0 ? Encoding.UTF8.GetString(result) : "";
                }
            }

            if (contentLen > 0)
            {
                byte[] bodyBytes = new byte[contentLen];
                int already = totalRead - headerEnd;
                if (already > 0)
                {
                    int copyLen = Math.Min(already, contentLen);
                    Buffer.BlockCopy(headerBuf, headerEnd, bodyBytes, 0, copyLen);
                }
                int bodyRead = Math.Max(0, Math.Min(already, contentLen));
                while (bodyRead < contentLen)
                {
                    int r = stream.Read(bodyBytes, bodyRead, contentLen - bodyRead);
                    if (r <= 0) break;
                    bodyRead += r;
                }
                return Encoding.UTF8.GetString(bodyBytes, 0, bodyRead);
            }

            return "";
        }

        private static void ComputeActualStockSnapshots(
            IntPtr db,
            out Dictionary<string, int> actualBySku,
            out HashSet<string> stocktakenSkus,
            out Dictionary<string, int> actualBySkuBin,
            out HashSet<string> stocktakenSkuBins)
        {
            actualBySku = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            stocktakenSkus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            actualBySkuBin = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            stocktakenSkuBins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var stocktakes = Query(db, @"
                SELECT id, bin_code, created_at
                FROM stocktakes
                ORDER BY created_at DESC
            ");
            var stItems = Query(db, @"
                SELECT stocktake_id, epc, status, sku
                FROM stocktake_items
            ");

            var scannedBySt = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var missingBySt = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var skusBySt = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < stItems.Count; i++)
            {
                string stId = GetStr(stItems[i], "stocktake_id");
                string epc = GetStr(stItems[i], "epc");
                string status = GetStr(stItems[i], "status");
                string sku = GetStr(stItems[i], "sku");
                if (!scannedBySt.ContainsKey(stId))
                {
                    scannedBySt[stId] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    missingBySt[stId] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    skusBySt[stId] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                }
                if (!string.IsNullOrEmpty(sku))
                {
                    skusBySt[stId].Add(sku);
                    stocktakenSkus.Add(sku);
                }
                if (status == "MATCH" || status == "MISPLACED")
                {
                    if (!string.IsNullOrEmpty(epc)) scannedBySt[stId].Add(epc);
                }
                else if (status == "MISSING")
                {
                    if (!string.IsNullOrEmpty(epc)) missingBySt[stId].Add(epc);
                }
            }

            var inStockAssets = Query(db, @"
                SELECT a.rfid_epc, a.created_at, COALESCE(a.quantity, 1) AS quantity, i.sku, COALESCE(b.code, 'CHƯA GÁN') AS bin_code, COALESCE(b.code, '') AS raw_bin
                FROM assets a
                JOIN items i ON a.item_id = i.id
                LEFT JOIN bins b ON a.bin_id = b.id
                WHERE a.status = 'IN_STOCK'
            ");

            for (int a = 0; a < inStockAssets.Count; a++)
            {
                string epc = GetStr(inStockAssets[a], "rfid_epc");
                string aCreated = GetStr(inStockAssets[a], "created_at");
                string sku = GetStr(inStockAssets[a], "sku");
                string bin = GetStr(inStockAssets[a], "bin_code");
                if (string.IsNullOrEmpty(bin)) bin = "CHƯA GÁN";
                string rawBin = GetStr(inStockAssets[a], "raw_bin");
                string skuBinKey = sku + "|" + bin;

                if (!actualBySku.ContainsKey(sku)) actualBySku[sku] = 0;
                if (!actualBySkuBin.ContainsKey(skuBinKey)) actualBySkuBin[skuBinKey] = 0;

                bool decided = false;
                bool present = true;

                for (int s = 0; s < stocktakes.Count; s++)
                {
                    string stId = GetStr(stocktakes[s], "id");
                    string stBin = GetStr(stocktakes[s], "bin_code").Trim();
                    string stCreated = GetStr(stocktakes[s], "created_at");

                    HashSet<string> scannedSet;
                    scannedBySt.TryGetValue(stId, out scannedSet);
                    HashSet<string> missingSet;
                    missingBySt.TryGetValue(stId, out missingSet);
                    HashSet<string> skuSet;
                    skusBySt.TryGetValue(stId, out skuSet);

                    if (scannedSet != null && scannedSet.Contains(epc))
                    {
                        present = true;
                        decided = true;
                        stocktakenSkus.Add(sku);
                        stocktakenSkuBins.Add(skuBinKey);
                        break;
                    }
                    if (missingSet != null && missingSet.Contains(epc))
                    {
                        present = false;
                        decided = true;
                        stocktakenSkus.Add(sku);
                        stocktakenSkuBins.Add(skuBinKey);
                        break;
                    }
                }

                if (!decided)
                {
                    present = true;
                }

                if (present)
                {
                    int aQty = Math.Max(1, GetInt(inStockAssets[a], "quantity", 1));
                    actualBySku[sku] = actualBySku[sku] + aQty;
                    actualBySkuBin[skuBinKey] = actualBySkuBin[skuBinKey] + aQty;
                }
            }
        }

        public static void NotifyExternalDataChanged()
        {
            var handler = ExternalDataChanged;
            if (handler != null)
            {
                try
                {
                    handler();
                }
                catch
                {
                }
            }
        }

        public static void UpsertKiotVietItem(string sku, string barcode, string name, string unit, double retailPrice, double costPrice, string imageUrl = "")
        {
            UpsertSyncedItem(sku, barcode, name, unit, retailPrice, costPrice, imageUrl);
        }

        public static void UpsertSyncedItem(string sku, string barcode, string name, string unit, double retailPrice, double costPrice, string imageUrl = "")
        {
            string cleanSku = (sku ?? "").Trim();
            string cleanName = (name ?? "").Trim();
            if (string.IsNullOrEmpty(cleanSku) || string.IsNullOrEmpty(cleanName)) return;

            string cleanBarcode = (barcode ?? "").Trim();
            string cleanUnit = string.IsNullOrEmpty((unit ?? "").Trim()) ? "Cái" : unit.Trim();
            string cleanImg = (imageUrl ?? "").Trim();
            string now = DateTime.Now.ToString("s");

            EnsureInitialized();
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    var existing = Query(db, "SELECT id, barcode, cost_price, COALESCE(image_url, '') AS image_url FROM items WHERE UPPER(sku) = ?", cleanSku.ToUpperInvariant());
                    if (existing.Count > 0)
                    {
                        string id = GetStr(existing[0], "id");
                        string finalBarcode = !string.IsNullOrEmpty(cleanBarcode) ? cleanBarcode : GetStr(existing[0], "barcode");
                        double finalCost = costPrice > 0 ? costPrice : GetDbl(existing[0], "cost_price");
                        string finalImg = !string.IsNullOrEmpty(cleanImg) ? cleanImg : GetStr(existing[0], "image_url");
                        Execute(db, "UPDATE items SET barcode = ?, name = ?, unit = ?, retail_price = ?, cost_price = ?, image_url = ? WHERE id = ?",
                            finalBarcode, cleanName, cleanUnit, retailPrice, finalCost, finalImg, id);
                    }
                    else
                    {
                        Execute(db, "INSERT INTO items (id, sku, barcode, name, unit, retail_price, cost_price, image_url, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                            Guid.NewGuid().ToString(), cleanSku, cleanBarcode, cleanName, cleanUnit, retailPrice, costPrice, cleanImg, now);
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        private static void SyncChannelStockAsset(IntPtr db, string itemId, string sku, string name, int channelStock, double costPrice, string now)
        {
            if (string.IsNullOrEmpty(itemId) || string.IsNullOrEmpty(sku)) return;
            string syncEpc = "CH-STOCK-" + sku.Trim().ToUpperInvariant();
            string legacyEpc = "KV-STOCK-" + sku.Trim().ToUpperInvariant();
            Execute(db, "DELETE FROM assets WHERE rfid_epc = ?", legacyEpc);
            var otherRows = Query(db, "SELECT COALESCE(SUM(COALESCE(quantity, 1)), 0) AS total FROM assets WHERE item_id = ? AND status = 'IN_STOCK' AND rfid_epc != ?", itemId, syncEpc);
            int otherStock = otherRows.Count > 0 ? GetInt(otherRows[0], "total", 0) : 0;
            int syncQty = Math.Max(0, channelStock - otherStock);
            if (syncQty > 0)
            {
                var exSync = Query(db, "SELECT id FROM assets WHERE rfid_epc = ?", syncEpc);
                string assetName = sku + " · " + name + " #" + syncEpc;
                if (exSync.Count > 0)
                {
                    Execute(db, "UPDATE assets SET item_id = ?, name = ?, quantity = ?, is_bulk = 1, status = 'IN_STOCK', cost_price = ?, updated_at = ? WHERE rfid_epc = ?",
                        itemId, assetName, syncQty, costPrice, now, syncEpc);
                }
                else
                {
                    Execute(db, @"
                        INSERT INTO assets (id, code, name, item_id, warehouse_id, bin_id, serial_number, rfid_epc, quantity, is_bulk, status, notes, cost_price, created_at, updated_at)
                        VALUES (?, ?, ?, ?, NULL, NULL, ?, ?, ?, 1, 'IN_STOCK', 'Tồn đồng bộ kênh bán hàng', ?, ?, ?)
                    ", Guid.NewGuid().ToString(), syncEpc, assetName, itemId, syncEpc, syncEpc, syncQty, costPrice, now, now);
                }
            }
            else
            {
                Execute(db, "DELETE FROM assets WHERE rfid_epc = ?", syncEpc);
            }
        }

        public static int UpsertSyncedItemsBatch(List<Dictionary<string, object>> items)
        {
            if (items == null || items.Count == 0) return 0;
            EnsureInitialized();
            int count = 0;
            string now = DateTime.Now.ToString("s");
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    var existingRows = Query(db, "SELECT id, sku, barcode, cost_price, COALESCE(image_url, '') AS image_url, COALESCE(product_type, '') AS product_type FROM items");
                    var bySku = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < existingRows.Count; i++)
                    {
                        string esku = GetStr(existingRows[i], "sku").Trim();
                        if (!string.IsNullOrEmpty(esku) && !bySku.ContainsKey(esku))
                        {
                            bySku[esku] = existingRows[i];
                        }
                    }

                    ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                    try
                    {
                        for (int i = 0; i < items.Count; i++)
                        {
                            var it = items[i];
                            if (it == null) continue;
                            string cleanSku = GetStr(it, "sku").Trim();
                            string cleanName = GetStr(it, "name").Trim();
                            if (string.IsNullOrEmpty(cleanSku) || string.IsNullOrEmpty(cleanName)) continue;

                            string cleanBarcode = GetStr(it, "barcode").Trim();
                            string cleanUnit = GetStr(it, "unit", "Cái").Trim();
                            if (string.IsNullOrEmpty(cleanUnit)) cleanUnit = "Cái";
                            double retailPrice = GetDbl(it, "retail_price", GetDbl(it, "selling_price", 0));
                            double costPrice = GetDbl(it, "cost_price", 0);
                            string cleanImg = GetStr(it, "image_url").Trim();
                            string cleanProductType = GetStr(it, "product_type").Trim();

                            Dictionary<string, object> ex;
                            string resolvedItemId;
                            if (bySku.TryGetValue(cleanSku, out ex))
                            {
                                string id = GetStr(ex, "id");
                                resolvedItemId = id;
                                string finalBarcode = !string.IsNullOrEmpty(cleanBarcode) ? cleanBarcode : GetStr(ex, "barcode");
                                double finalCost = costPrice > 0 ? costPrice : GetDbl(ex, "cost_price");
                                string finalImg = !string.IsNullOrEmpty(cleanImg) ? cleanImg : GetStr(ex, "image_url");
                                string finalProductType = !string.IsNullOrEmpty(cleanProductType) ? cleanProductType : GetStr(ex, "product_type");
                                Execute(db, "UPDATE items SET barcode = ?, name = ?, unit = ?, retail_price = ?, cost_price = ?, image_url = ?, product_type = ? WHERE id = ?",
                                    finalBarcode, cleanName, cleanUnit, retailPrice, finalCost, finalImg, finalProductType, id);
                                ex["barcode"] = finalBarcode;
                                ex["cost_price"] = finalCost;
                                ex["image_url"] = finalImg;
                                ex["product_type"] = finalProductType;
                            }
                            else
                            {
                                string newId = Guid.NewGuid().ToString();
                                resolvedItemId = newId;
                                Execute(db, "INSERT INTO items (id, sku, barcode, name, unit, retail_price, cost_price, image_url, product_type, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                                    newId, cleanSku, cleanBarcode, cleanName, cleanUnit, retailPrice, costPrice, cleanImg, cleanProductType, now);
                                bySku[cleanSku] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                                {
                                    { "id", newId },
                                    { "sku", cleanSku },
                                    { "barcode", cleanBarcode },
                                    { "cost_price", costPrice },
                                    { "image_url", cleanImg }
                                };
                            }
                            if (it.ContainsKey("channel_stock") && it["channel_stock"] != null)
                            {
                                int channelStock = Math.Max(0, GetInt(it, "channel_stock", 0));
                                SyncChannelStockAsset(db, resolvedItemId, cleanSku, cleanName, channelStock, costPrice, now);
                            }
                            count++;
                        }
                        ExecNonQueryInternal(db, "COMMIT;");
                    }
                    catch
                    {
                        ExecNonQueryInternal(db, "ROLLBACK;");
                        throw;
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
            return count;
        }

        public static void UpsertKiotVietCustomer(string code, string name, string phone, string address, string notes)
        {
            UpsertSyncedCustomer(code, name, phone, address, notes);
        }

        public static void UpsertSyncedCustomer(string code, string name, string phone, string address, string notes)
        {
            string cleanCode = (code ?? "").Trim().ToUpperInvariant();
            string cleanName = (name ?? "").Trim();
            if (string.IsNullOrEmpty(cleanCode) || string.IsNullOrEmpty(cleanName)) return;

            string cleanPhone = (phone ?? "").Trim();
            string cleanAddress = (address ?? "").Trim();
            string cleanNotes = (notes ?? "").Trim();
            string now = DateTime.Now.ToString("s");

            EnsureInitialized();
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    var existing = Query(db, "SELECT id, phone, address, notes FROM customers WHERE UPPER(code) = ?", cleanCode);
                    if (existing.Count > 0)
                    {
                        string id = GetStr(existing[0], "id");
                        string finalPhone = !string.IsNullOrEmpty(cleanPhone) ? cleanPhone : GetStr(existing[0], "phone");
                        string finalAddress = !string.IsNullOrEmpty(cleanAddress) ? cleanAddress : GetStr(existing[0], "address");
                        string finalNotes = !string.IsNullOrEmpty(cleanNotes) ? cleanNotes : GetStr(existing[0], "notes");
                        Execute(db, "UPDATE customers SET name = ?, phone = ?, address = ?, notes = ? WHERE id = ?",
                            cleanName, finalPhone, finalAddress, finalNotes, id);
                    }
                    else
                    {
                        Execute(db, "INSERT INTO customers (id, code, name, phone, address, notes, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                            Guid.NewGuid().ToString(), cleanCode, cleanName, cleanPhone, cleanAddress, cleanNotes, now);
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public static void UpsertSyncedCustomersBatch(List<Dictionary<string, object>> customers)
        {
            if (customers == null || customers.Count == 0) return;
            EnsureInitialized();
            string now = DateTime.Now.ToString("s");
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    var rows = Query(db, "SELECT id, code, phone, address, notes FROM customers");
                    var byCode = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < rows.Count; i++)
                    {
                        string c = GetStr(rows[i], "code").Trim();
                        if (!string.IsNullOrEmpty(c) && !byCode.ContainsKey(c))
                        {
                            byCode[c] = rows[i];
                        }
                    }

                    ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                    try
                    {
                        for (int i = 0; i < customers.Count; i++)
                        {
                            var cust = customers[i];
                            if (cust == null) continue;
                            string cleanCode = GetStr(cust, "code").Trim().ToUpperInvariant();
                            string cleanName = GetStr(cust, "name").Trim();
                            if (string.IsNullOrEmpty(cleanCode) || string.IsNullOrEmpty(cleanName)) continue;

                            string cleanPhone = GetStr(cust, "phone").Trim();
                            string cleanAddress = GetStr(cust, "address").Trim();
                            string cleanNotes = GetStr(cust, "notes").Trim();

                            Dictionary<string, object> ex;
                            if (byCode.TryGetValue(cleanCode, out ex))
                            {
                                string id = GetStr(ex, "id");
                                string finalPhone = !string.IsNullOrEmpty(cleanPhone) ? cleanPhone : GetStr(ex, "phone");
                                string finalAddress = !string.IsNullOrEmpty(cleanAddress) ? cleanAddress : GetStr(ex, "address");
                                string finalNotes = !string.IsNullOrEmpty(cleanNotes) ? cleanNotes : GetStr(ex, "notes");
                                Execute(db, "UPDATE customers SET name = ?, phone = ?, address = ?, notes = ? WHERE id = ?",
                                    cleanName, finalPhone, finalAddress, finalNotes, id);
                                ex["phone"] = finalPhone;
                                ex["address"] = finalAddress;
                                ex["notes"] = finalNotes;
                            }
                            else
                            {
                                string newId = Guid.NewGuid().ToString();
                                Execute(db, "INSERT INTO customers (id, code, name, phone, address, notes, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                                    newId, cleanCode, cleanName, cleanPhone, cleanAddress, cleanNotes, now);
                                byCode[cleanCode] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                                {
                                    { "id", newId },
                                    { "code", cleanCode },
                                    { "phone", cleanPhone },
                                    { "address", cleanAddress },
                                    { "notes", cleanNotes }
                                };
                            }
                        }
                        ExecNonQueryInternal(db, "COMMIT;");
                    }
                    catch
                    {
                        ExecNonQueryInternal(db, "ROLLBACK;");
                        throw;
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public static void UpsertKiotVietSupplier(string code, string name, string phone, string address)
        {
            UpsertSyncedSupplier(code, name, phone, address);
        }

        public static void UpsertSyncedSupplier(string code, string name, string phone, string address)
        {
            string cleanCode = (code ?? "").Trim().ToUpperInvariant();
            string cleanName = (name ?? "").Trim();
            if (string.IsNullOrEmpty(cleanCode) || string.IsNullOrEmpty(cleanName)) return;

            string cleanPhone = (phone ?? "").Trim();
            string cleanAddress = (address ?? "").Trim();
            string now = DateTime.Now.ToString("s");

            EnsureInitialized();
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    var existing = Query(db, "SELECT id, phone, address FROM suppliers WHERE UPPER(code) = ?", cleanCode);
                    if (existing.Count > 0)
                    {
                        string id = GetStr(existing[0], "id");
                        string finalPhone = !string.IsNullOrEmpty(cleanPhone) ? cleanPhone : GetStr(existing[0], "phone");
                        string finalAddress = !string.IsNullOrEmpty(cleanAddress) ? cleanAddress : GetStr(existing[0], "address");
                        Execute(db, "UPDATE suppliers SET name = ?, phone = ?, address = ? WHERE id = ?",
                            cleanName, finalPhone, finalAddress, id);
                    }
                    else
                    {
                        Execute(db, "INSERT INTO suppliers (id, code, name, phone, address, created_at) VALUES (?, ?, ?, ?, ?, ?)",
                            Guid.NewGuid().ToString(), cleanCode, cleanName, cleanPhone, cleanAddress, now);
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public static void UpsertSyncedSuppliersBatch(List<Dictionary<string, object>> suppliers)
        {
            if (suppliers == null || suppliers.Count == 0) return;
            EnsureInitialized();
            string now = DateTime.Now.ToString("s");
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    var rows = Query(db, "SELECT id, code, phone, address FROM suppliers");
                    var byCode = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < rows.Count; i++)
                    {
                        string c = GetStr(rows[i], "code").Trim();
                        if (!string.IsNullOrEmpty(c) && !byCode.ContainsKey(c))
                        {
                            byCode[c] = rows[i];
                        }
                    }

                    ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                    try
                    {
                        for (int i = 0; i < suppliers.Count; i++)
                        {
                            var sup = suppliers[i];
                            if (sup == null) continue;
                            string cleanCode = GetStr(sup, "code").Trim().ToUpperInvariant();
                            string cleanName = GetStr(sup, "name").Trim();
                            if (string.IsNullOrEmpty(cleanCode) || string.IsNullOrEmpty(cleanName)) continue;

                            string cleanPhone = GetStr(sup, "phone").Trim();
                            string cleanAddress = GetStr(sup, "address").Trim();

                            Dictionary<string, object> ex;
                            if (byCode.TryGetValue(cleanCode, out ex))
                            {
                                string id = GetStr(ex, "id");
                                string finalPhone = !string.IsNullOrEmpty(cleanPhone) ? cleanPhone : GetStr(ex, "phone");
                                string finalAddress = !string.IsNullOrEmpty(cleanAddress) ? cleanAddress : GetStr(ex, "address");
                                Execute(db, "UPDATE suppliers SET name = ?, phone = ?, address = ? WHERE id = ?",
                                    cleanName, finalPhone, finalAddress, id);
                                ex["phone"] = finalPhone;
                                ex["address"] = finalAddress;
                            }
                            else
                            {
                                string newId = Guid.NewGuid().ToString();
                                Execute(db, "INSERT INTO suppliers (id, code, name, phone, address, created_at) VALUES (?, ?, ?, ?, ?, ?)",
                                    newId, cleanCode, cleanName, cleanPhone, cleanAddress, now);
                                byCode[cleanCode] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                                {
                                    { "id", newId },
                                    { "code", cleanCode },
                                    { "phone", cleanPhone },
                                    { "address", cleanAddress }
                                };
                            }
                        }
                        ExecNonQueryInternal(db, "COMMIT;");
                    }
                    catch
                    {
                        ExecNonQueryInternal(db, "ROLLBACK;");
                        throw;
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public static bool UpsertExternalPendingOrder(string orderCode, string customerCode, string customerName, string reason, List<Dictionary<string, object>> orderLines, out bool created, out bool skippedEmptySku)
        {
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
                string sku = GetStr(line, "sku").Trim();
                if (string.IsNullOrEmpty(sku))
                {
                    skippedEmptySku = true;
                    return false;
                }
                int qty = GetInt(line, "quantity", GetInt(line, "qty", 0));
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

            string cleanCustCode = (customerCode ?? "").Trim().ToUpperInvariant();
            string cleanCustName = (customerName ?? "").Trim();
            if (string.IsNullOrEmpty(cleanCustName)) cleanCustName = "Khách kênh bán";
            string cleanReason = (reason ?? "").Trim();
            if (string.IsNullOrEmpty(cleanReason)) cleanReason = "Đơn hàng đồng bộ từ kênh bán";
            string now = DateTime.Now.ToString("s");

            EnsureInitialized();
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    var dup = Query(db, "SELECT 1 FROM goods_deliveries WHERE UPPER(code) = UPPER(?) LIMIT 1", cleanCode);
                    if (dup.Count > 0)
                    {
                        created = false;
                        return true;
                    }

                    string resolvedCustId = "";
                    if (!string.IsNullOrEmpty(cleanCustCode))
                    {
                        var custRows = Query(db, "SELECT id, name FROM customers WHERE UPPER(code) = ?", cleanCustCode);
                        if (custRows.Count > 0)
                        {
                            resolvedCustId = GetStr(custRows[0], "id");
                            if (string.IsNullOrEmpty((customerName ?? "").Trim()))
                            {
                                string dbCustName = GetStr(custRows[0], "name").Trim();
                                if (!string.IsNullOrEmpty(dbCustName)) cleanCustName = dbCustName;
                            }
                        }
                    }

                    var itemRows = Query(db, "SELECT id, sku FROM items");
                    var skuToId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < itemRows.Count; i++)
                    {
                        string isku = GetStr(itemRows[i], "sku").Trim();
                        string iid = GetStr(itemRows[i], "id").Trim();
                        if (!string.IsNullOrEmpty(isku) && !string.IsNullOrEmpty(iid) && !skuToId.ContainsKey(isku))
                        {
                            skuToId[isku] = iid;
                        }
                    }

                    ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                    try
                    {
                        var gdnItemRows = new List<KeyValuePair<string, int>>();
                        for (int i = 0; i < orderedSkus.Count; i++)
                        {
                            string sku = orderedSkus[i];
                            string itemId;
                            if (!skuToId.TryGetValue(sku, out itemId))
                            {
                                var meta = metaBySku[sku];
                                string lineName = GetStr(meta, "name").Trim();
                                if (string.IsNullOrEmpty(lineName)) lineName = sku;
                                string lineBarcode = GetStr(meta, "barcode").Trim();
                                if (string.IsNullOrEmpty(lineBarcode)) lineBarcode = sku;
                                string lineUnit = GetStr(meta, "unit", "Cái").Trim();
                                if (string.IsNullOrEmpty(lineUnit)) lineUnit = "Cái";
                                double linePrice = GetDbl(meta, "price", GetDbl(meta, "retail_price", 0));

                                itemId = Guid.NewGuid().ToString();
                                Execute(db, "INSERT INTO items (id, sku, barcode, name, unit, retail_price, cost_price, image_url, created_at) VALUES (?, ?, ?, ?, ?, ?, 0, '', ?)",
                                    itemId, sku, lineBarcode, lineName, lineUnit, linePrice, now);
                                skuToId[sku] = itemId;
                            }
                            gdnItemRows.Add(new KeyValuePair<string, int>(itemId, qtyBySku[sku]));
                        }

                        string gdnId = Guid.NewGuid().ToString();
                        Execute(db, "INSERT INTO goods_deliveries (id, code, customer_id, customer, reason, delivery_mode, status, created_at) VALUES (?, ?, ?, ?, ?, 'VERIFY', 'PENDING', ?)",
                            gdnId, cleanCode, string.IsNullOrEmpty(resolvedCustId) ? null : resolvedCustId, cleanCustName, cleanReason, now);

                        for (int i = 0; i < gdnItemRows.Count; i++)
                        {
                            Execute(db, "INSERT INTO goods_delivery_items (id, gdn_id, item_id, quantity, picked_quantity) VALUES (?, ?, ?, ?, 0)",
                                Guid.NewGuid().ToString(), gdnId, gdnItemRows[i].Key, gdnItemRows[i].Value);
                        }

                        ExecNonQueryInternal(db, "COMMIT;");
                        created = true;
                        return true;
                    }
                    catch
                    {
                        ExecNonQueryInternal(db, "ROLLBACK;");
                        throw;
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public static int RemoveUntouchedExternalPendingOrders(string codePrefix, HashSet<string> activeRemoteCodes, DateTime windowStartLocal)
        {
            string prefix = (codePrefix ?? "").Trim();
            if (string.IsNullOrEmpty(prefix)) return 0;

            EnsureInitialized();
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    var pendingRows = Query(db, "SELECT id, code, created_at FROM goods_deliveries WHERE UPPER(status) = 'PENDING'");
                    if (pendingRows.Count == 0) return 0;

                    var touchedRows = Query(db, "SELECT DISTINCT gdn_id FROM goods_delivery_items WHERE picked_quantity > 0");
                    var touchedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < touchedRows.Count; i++)
                    {
                        string gid = GetStr(touchedRows[i], "gdn_id").Trim();
                        if (!string.IsNullOrEmpty(gid)) touchedSet.Add(gid);
                    }

                    var deleteIds = new List<string>();
                    for (int i = 0; i < pendingRows.Count; i++)
                    {
                        string id = GetStr(pendingRows[i], "id").Trim();
                        string code = GetStr(pendingRows[i], "code").Trim();
                        string createdAtStr = GetStr(pendingRows[i], "created_at").Trim();
                        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(code)) continue;
                        if (!code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        if (activeRemoteCodes != null && activeRemoteCodes.Contains(code)) continue;
                        if (touchedSet.Contains(id)) continue;

                        DateTime createdDt;
                        if (!DateTime.TryParse(createdAtStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out createdDt)) continue;
                        if (createdDt < windowStartLocal) continue;

                        deleteIds.Add(id);
                    }

                    if (deleteIds.Count == 0) return 0;

                    ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
                    try
                    {
                        for (int i = 0; i < deleteIds.Count; i++)
                        {
                            Execute(db, "DELETE FROM goods_delivery_items WHERE gdn_id = ?", deleteIds[i]);
                            Execute(db, "DELETE FROM goods_deliveries WHERE id = ?", deleteIds[i]);
                        }
                        ExecNonQueryInternal(db, "COMMIT;");
                        return deleteIds.Count;
                    }
                    catch
                    {
                        ExecNonQueryInternal(db, "ROLLBACK;");
                        throw;
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public static List<Dictionary<string, object>> GetAllItemsForSync()
        {
            EnsureInitialized();
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    return Query(db, @"
                        SELECT i.sku, i.barcode, i.name, i.unit, i.retail_price, i.cost_price,
                               COALESCE(i.image_url, '') AS image_url,
                               COALESCE(i.product_type, '') AS product_type,
                               COALESCE(SUM(CASE WHEN a.id IS NOT NULL THEN COALESCE(a.quantity, 1) ELSE 0 END), 0) AS total_stock
                        FROM items i
                        LEFT JOIN assets a ON a.item_id = i.id AND a.status = 'IN_STOCK'
                        GROUP BY i.id
                    ");
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public static List<Dictionary<string, object>> GetAllCustomersForSync()
        {
            EnsureInitialized();
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    return Query(db, "SELECT code, name, phone, address, notes FROM customers");
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        private static List<Dictionary<string, object>> ExtractBatchRecords(string rawPayload, Dictionary<string, object> body, JavaScriptSerializer serializer)
        {
            var list = new List<Dictionary<string, object>>();
            if (body != null && body.ContainsKey("items") && body["items"] is object[])
            {
                var arr = (object[])body["items"];
                for (int i = 0; i < arr.Length; i++)
                {
                    var d = arr[i] as Dictionary<string, object>;
                    if (d != null) list.Add(d);
                }
                return list;
            }
            if (!string.IsNullOrEmpty(rawPayload))
            {
                try
                {
                    var rawArr = serializer.DeserializeObject(rawPayload) as object[];
                    if (rawArr != null)
                    {
                        for (int i = 0; i < rawArr.Length; i++)
                        {
                            var d = rawArr[i] as Dictionary<string, object>;
                            if (d != null) list.Add(d);
                        }
                    }
                }
                catch
                {
                }
            }
            return list;
        }

        private static int UpsertSyncedSalesOrdersInternal(IntPtr db, List<Dictionary<string, object>> orders, JavaScriptSerializer serializer)
        {
            if (orders == null || orders.Count == 0) return 0;
            string now = DateTime.Now.ToString("s");
            var existingRows = Query(db, "SELECT id, code FROM sales_orders");
            var byCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < existingRows.Count; i++)
            {
                string c = GetStr(existingRows[i], "code").Trim();
                string id = GetStr(existingRows[i], "id").Trim();
                if (!string.IsNullOrEmpty(c) && !string.IsNullOrEmpty(id) && !byCode.ContainsKey(c))
                {
                    byCode[c] = id;
                }
            }

            var accRows = Query(db, "SELECT id, username, full_name FROM accounts");
            var accByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < accRows.Count; i++)
            {
                string aid = GetStr(accRows[i], "id").Trim();
                string fn = GetStr(accRows[i], "full_name").Trim();
                string un = GetStr(accRows[i], "username").Trim();
                if (!string.IsNullOrEmpty(aid))
                {
                    if (!string.IsNullOrEmpty(fn) && !accByName.ContainsKey(fn)) accByName[fn] = aid;
                    if (!string.IsNullOrEmpty(un) && !accByName.ContainsKey(un)) accByName[un] = aid;
                }
            }

            int affected = 0;
            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
            try
            {
                for (int i = 0; i < orders.Count; i++)
                {
                    var o = orders[i];
                    if (o == null) continue;
                    string code = GetStr(o, "code").Trim();
                    if (string.IsNullOrEmpty(code)) continue;

                    string custName = GetStr(o, "customer_name", "Khách lẻ").Trim();
                    if (string.IsNullOrEmpty(custName)) custName = "Khách lẻ";
                    string sellerName = GetStr(o, "salesperson_name").Trim();
                    string accId = GetStr(o, "account_id").Trim();
                    if (string.IsNullOrEmpty(accId) && !string.IsNullOrEmpty(sellerName))
                    {
                        accByName.TryGetValue(sellerName, out accId);
                    }

                    double totalAmt = GetDbl(o, "total_amount", 0.0);
                    double discountAmt = GetDbl(o, "discount_amount", 0.0);
                    double subtotalAmt = GetDbl(o, "subtotal_amount", totalAmt + discountAmt);
                    int totalItems = GetInt(o, "total_items", 0);
                    string payMethod = GetStr(o, "payment_method", "CASH").Trim();
                    if (string.IsNullOrEmpty(payMethod)) payMethod = "CASH";
                    string createdAt = GetStr(o, "created_at", now).Trim();
                    if (string.IsNullOrEmpty(createdAt)) createdAt = now;

                    string itemsJson = GetStr(o, "items_json", "").Trim();
                    if (string.IsNullOrEmpty(itemsJson) && o.ContainsKey("items") && o["items"] != null)
                    {
                        itemsJson = serializer.Serialize(o["items"]);
                    }
                    if (string.IsNullOrEmpty(itemsJson)) itemsJson = "[]";

                    string exId;
                    if (byCode.TryGetValue(code, out exId))
                    {
                        Execute(db, @"
                            UPDATE sales_orders
                            SET account_id = COALESCE(NULLIF(?, ''), account_id),
                                salesperson_name = ?,
                                customer_name = ?,
                                discount_amount = ?,
                                subtotal_amount = ?,
                                total_amount = ?,
                                total_items = ?,
                                payment_method = ?,
                                created_at = ?,
                                items_json = ?
                            WHERE id = ?
                        ", string.IsNullOrEmpty(accId) ? null : accId, sellerName, custName, discountAmt, subtotalAmt, totalAmt, totalItems, payMethod, createdAt, itemsJson, exId);
                    }
                    else
                    {
                        string newId = Guid.NewGuid().ToString();
                        Execute(db, @"
                            INSERT INTO sales_orders (id, code, account_id, salesperson_name, customer_id, customer_name, coupon_code, discount_amount, subtotal_amount, total_amount, total_items, payment_method, created_at, items_json)
                            VALUES (?, ?, ?, ?, NULL, ?, NULL, ?, ?, ?, ?, ?, ?, ?)
                        ", newId, code, string.IsNullOrEmpty(accId) ? null : accId, sellerName, custName, discountAmt, subtotalAmt, totalAmt, totalItems, payMethod, createdAt, itemsJson);
                        byCode[code] = newId;
                    }
                    affected++;
                }
                ExecNonQueryInternal(db, "COMMIT;");
            }
            catch
            {
                ExecNonQueryInternal(db, "ROLLBACK;");
                throw;
            }
            return affected;
        }

        private static int UpsertSyncedSalesReturnsInternal(IntPtr db, List<Dictionary<string, object>> returnsList, JavaScriptSerializer serializer)
        {
            if (returnsList == null || returnsList.Count == 0) return 0;
            string now = DateTime.Now.ToString("s");
            var existingRows = Query(db, "SELECT id, code FROM sales_returns");
            var byCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < existingRows.Count; i++)
            {
                string c = GetStr(existingRows[i], "code").Trim();
                string id = GetStr(existingRows[i], "id").Trim();
                if (!string.IsNullOrEmpty(c) && !string.IsNullOrEmpty(id) && !byCode.ContainsKey(c))
                {
                    byCode[c] = id;
                }
            }

            int affected = 0;
            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
            try
            {
                for (int i = 0; i < returnsList.Count; i++)
                {
                    var r = returnsList[i];
                    if (r == null) continue;
                    string code = GetStr(r, "code").Trim();
                    if (string.IsNullOrEmpty(code)) continue;

                    string sellerName = GetStr(r, "salesperson_name").Trim();
                    string reason = GetStr(r, "reason", "Trả hàng kênh bán").Trim();
                    if (string.IsNullOrEmpty(reason)) reason = "Trả hàng kênh bán";
                    double totalAmt = GetDbl(r, "total_amount", 0.0);
                    int totalItems = GetInt(r, "total_items", 0);
                    string createdAt = GetStr(r, "created_at", now).Trim();
                    if (string.IsNullOrEmpty(createdAt)) createdAt = now;

                    string itemsJson = GetStr(r, "items_json", "").Trim();
                    if (string.IsNullOrEmpty(itemsJson) && r.ContainsKey("items") && r["items"] != null)
                    {
                        itemsJson = serializer.Serialize(r["items"]);
                    }
                    if (string.IsNullOrEmpty(itemsJson)) itemsJson = "[]";

                    string exId;
                    if (byCode.TryGetValue(code, out exId))
                    {
                        Execute(db, @"
                            UPDATE sales_returns
                            SET salesperson_name = ?,
                                reason = ?,
                                total_amount = ?,
                                total_items = ?,
                                items_json = ?,
                                created_at = ?
                            WHERE id = ?
                        ", sellerName, reason, totalAmt, totalItems, itemsJson, createdAt, exId);
                    }
                    else
                    {
                        string newId = Guid.NewGuid().ToString();
                        Execute(db, @"
                            INSERT INTO sales_returns (id, code, account_id, salesperson_name, reason, total_amount, total_items, items_json, created_at)
                            VALUES (?, ?, NULL, ?, ?, ?, ?, ?, ?)
                        ", newId, code, sellerName, reason, totalAmt, totalItems, itemsJson, createdAt);
                        byCode[code] = newId;
                    }
                    affected++;
                }
                ExecNonQueryInternal(db, "COMMIT;");
            }
            catch
            {
                ExecNonQueryInternal(db, "ROLLBACK;");
                throw;
            }
            return affected;
        }

        public static int UpsertSyncedSalesOrdersBatch(List<Dictionary<string, object>> orders)
        {
            if (orders == null || orders.Count == 0) return 0;
            EnsureInitialized();
            var serializer = new JavaScriptSerializer { MaxJsonLength = 33554432 };
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    return UpsertSyncedSalesOrdersInternal(db, orders, serializer);
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public static int UpsertSyncedSalesReturnsBatch(List<Dictionary<string, object>> returnsList)
        {
            if (returnsList == null || returnsList.Count == 0) return 0;
            EnsureInitialized();
            var serializer = new JavaScriptSerializer { MaxJsonLength = 33554432 };
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    return UpsertSyncedSalesReturnsInternal(db, returnsList, serializer);
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public static int UpsertSyncedStaffAccountsBatch(List<Dictionary<string, object>> staffList)
        {
            if (staffList == null || staffList.Count == 0) return 0;
            EnsureInitialized();
            var serializer = new JavaScriptSerializer { MaxJsonLength = 33554432 };
            lock (_dbLock)
            {
                IntPtr db = OpenConnection();
                try
                {
                    return UpsertSyncedStaffAccountsInternal(db, staffList, serializer);
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        private static int UpsertSyncedStaffAccountsInternal(IntPtr db, List<Dictionary<string, object>> staffList, JavaScriptSerializer serializer)
        {
            if (staffList == null || staffList.Count == 0) return 0;
            string now = DateTime.Now.ToString("s");
            var existingRows = Query(db, "SELECT id, username, full_name, role, COALESCE(external_id, '') AS external_id, COALESCE(channel, '') AS channel FROM accounts");
            var byExtId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var byUsername = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var byFullName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var usedUsernames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < existingRows.Count; i++)
            {
                string id = GetStr(existingRows[i], "id").Trim();
                string un = GetStr(existingRows[i], "username").Trim();
                string fn = GetStr(existingRows[i], "full_name").Trim();
                string ext = GetStr(existingRows[i], "external_id").Trim();
                if (!string.IsNullOrEmpty(un))
                {
                    usedUsernames.Add(un);
                    if (!byUsername.ContainsKey(un)) byUsername[un] = id;
                }
                if (!string.IsNullOrEmpty(fn) && !byFullName.ContainsKey(fn)) byFullName[fn] = id;
                if (!string.IsNullOrEmpty(ext) && !byExtId.ContainsKey(ext)) byExtId[ext] = id;
            }

            int affected = 0;
            string defaultPwdHash = HashPassword("1234");
            ExecNonQueryInternal(db, "BEGIN TRANSACTION;");
            try
            {
                for (int i = 0; i < staffList.Count; i++)
                {
                    var s = staffList[i];
                    if (s == null) continue;
                    string extId = GetStr(s, "external_id").Trim();
                    string uName = GetStr(s, "username").Trim();
                    string fName = GetStr(s, "full_name").Trim();
                    string ch = GetStr(s, "channel").Trim().ToUpperInvariant();
                    string role = GetStr(s, "role", "STAFF").Trim().ToUpperInvariant();
                    if (role != "ADMIN" && role != "STAFF") role = "STAFF";

                    if (string.IsNullOrEmpty(fName)) fName = uName;
                    if (string.IsNullOrEmpty(fName)) continue;

                    string matchedId = null;
                    if (!string.IsNullOrEmpty(extId) && byExtId.ContainsKey(extId))
                    {
                        matchedId = byExtId[extId];
                    }
                    else if (!string.IsNullOrEmpty(uName) && byUsername.ContainsKey(uName))
                    {
                        matchedId = byUsername[uName];
                    }
                    else if (!string.IsNullOrEmpty(fName) && byFullName.ContainsKey(fName))
                    {
                        matchedId = byFullName[fName];
                    }

                    if (!string.IsNullOrEmpty(matchedId))
                    {
                        Execute(db, @"
                            UPDATE accounts
                            SET full_name = ?,
                                external_id = COALESCE(NULLIF(?, ''), external_id),
                                channel = COALESCE(NULLIF(?, ''), channel)
                            WHERE id = ?
                        ", fName, extId, ch, matchedId);
                        if (!string.IsNullOrEmpty(extId)) byExtId[extId] = matchedId;
                        if (!string.IsNullOrEmpty(uName)) byUsername[uName] = matchedId;
                        byFullName[fName] = matchedId;
                    }
                    else
                    {
                        string newId = Guid.NewGuid().ToString();
                        string finalUname = uName;
                        if (string.IsNullOrEmpty(finalUname) || usedUsernames.Contains(finalUname))
                        {
                            string prefix = !string.IsNullOrEmpty(ch) ? (ch.ToLowerInvariant() + "_") : "staff_";
                            string baseSlug = !string.IsNullOrEmpty(uName) ? uName : (prefix + extId);
                            if (string.IsNullOrEmpty(baseSlug)) baseSlug = prefix + (affected + 1);
                            finalUname = baseSlug;
                            int suffix = 1;
                            while (usedUsernames.Contains(finalUname))
                            {
                                finalUname = baseSlug + "_" + suffix;
                                suffix++;
                            }
                        }
                        usedUsernames.Add(finalUname);
                        Execute(db, @"
                            INSERT INTO accounts (id, username, full_name, role, password_hash, is_active, created_at, external_id, channel)
                            VALUES (?, ?, ?, ?, ?, 1, ?, ?, ?)
                        ", newId, finalUname, fName, role, defaultPwdHash, now, extId, ch);
                        matchedId = newId;
                        if (!string.IsNullOrEmpty(extId)) byExtId[extId] = newId;
                        byUsername[finalUname] = newId;
                        byFullName[fName] = newId;
                    }

                    if (!string.IsNullOrEmpty(matchedId))
                    {
                        Execute(db, "UPDATE sales_orders SET account_id = ? WHERE account_id IS NULL AND (LOWER(salesperson_name) = LOWER(?) OR LOWER(salesperson_name) = LOWER(?))", matchedId, fName, uName);
                        Execute(db, "UPDATE sales_returns SET account_id = ? WHERE account_id IS NULL AND (LOWER(salesperson_name) = LOWER(?) OR LOWER(salesperson_name) = LOWER(?))", matchedId, fName, uName);
                    }
                    affected++;
                }
                ExecNonQueryInternal(db, "COMMIT;");
            }
            catch
            {
                ExecNonQueryInternal(db, "ROLLBACK;");
                throw;
            }
            return affected;
        }
    }
}
import os
import sys
import json
import uuid
import hmac
import hashlib
import sqlite3
import datetime
import traceback
import urllib.parse
from http.server import ThreadingHTTPServer, BaseHTTPRequestHandler

DB_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "wms.db")

def get_db():
    conn = sqlite3.connect(DB_PATH, timeout=15.0)
    conn.row_factory = sqlite3.Row
    conn.execute("PRAGMA foreign_keys = ON")
    conn.execute("PRAGMA synchronous = NORMAL")
    conn.execute("PRAGMA temp_store = MEMORY")
    conn.execute("PRAGMA cache_size = -16000")
    conn.execute("PRAGMA busy_timeout = 15000")
    return conn

def init_db():
    conn = get_db()
    conn.execute("PRAGMA journal_mode = WAL")
    with conn:
        conn.execute("""
            CREATE TABLE IF NOT EXISTS warehouses (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                name TEXT NOT NULL,
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS zones (
                id TEXT PRIMARY KEY,
                warehouse_id TEXT NOT NULL,
                code TEXT NOT NULL,
                name TEXT NOT NULL,
                FOREIGN KEY (warehouse_id) REFERENCES warehouses (id) ON DELETE CASCADE
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS racks (
                id TEXT PRIMARY KEY,
                zone_id TEXT NOT NULL,
                code TEXT NOT NULL,
                name TEXT NOT NULL,
                FOREIGN KEY (zone_id) REFERENCES zones (id) ON DELETE CASCADE
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS bins (
                id TEXT PRIMARY KEY,
                warehouse_id TEXT,
                zone_id TEXT,
                rack_id TEXT,
                code TEXT NOT NULL UNIQUE,
                name TEXT NOT NULL
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS items (
                id TEXT PRIMARY KEY,
                sku TEXT NOT NULL UNIQUE,
                barcode TEXT,
                name TEXT NOT NULL,
                unit TEXT DEFAULT 'Cái',
                retail_price REAL NOT NULL DEFAULT 0,
                cost_price REAL NOT NULL DEFAULT 0,
                image_url TEXT DEFAULT '',
                product_type TEXT DEFAULT '',
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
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
                updated_at TEXT NOT NULL,
                FOREIGN KEY (item_id) REFERENCES items (id) ON DELETE SET NULL,
                FOREIGN KEY (bin_id) REFERENCES bins (id) ON DELETE SET NULL
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS goods_deliveries (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                customer TEXT NOT NULL,
                reason TEXT NOT NULL DEFAULT 'Xuất điều chuyển',
                delivery_mode TEXT NOT NULL DEFAULT 'COUNT',
                status TEXT NOT NULL DEFAULT 'DRAFT',
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS goods_delivery_items (
                id TEXT PRIMARY KEY,
                gdn_id TEXT NOT NULL,
                item_id TEXT NOT NULL,
                quantity INTEGER NOT NULL DEFAULT 1,
                picked_quantity INTEGER NOT NULL DEFAULT 0,
                epcs_json TEXT DEFAULT '[]',
                FOREIGN KEY (gdn_id) REFERENCES goods_deliveries (id) ON DELETE CASCADE,
                FOREIGN KEY (item_id) REFERENCES items (id) ON DELETE CASCADE
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS sales_orders (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                total_amount REAL NOT NULL DEFAULT 0,
                total_items INTEGER NOT NULL DEFAULT 0,
                payment_method TEXT NOT NULL DEFAULT 'CASH',
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS suppliers (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                name TEXT NOT NULL,
                phone TEXT,
                address TEXT,
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS customers (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                name TEXT NOT NULL,
                phone TEXT,
                address TEXT,
                notes TEXT,
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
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
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS inbound_receipts (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                supplier_id TEXT,
                supplier_name TEXT,
                notes TEXT,
                total_items INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS inbound_receipt_items (
                id TEXT PRIMARY KEY,
                receipt_id TEXT NOT NULL,
                item_id TEXT NOT NULL,
                bin_id TEXT,
                bin_code TEXT,
                quantity INTEGER NOT NULL DEFAULT 0,
                epcs_json TEXT DEFAULT '[]'
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS accounts (
                id TEXT PRIMARY KEY,
                username TEXT NOT NULL UNIQUE,
                full_name TEXT NOT NULL,
                role TEXT NOT NULL DEFAULT 'STAFF',
                password_hash TEXT NOT NULL,
                is_active INTEGER NOT NULL DEFAULT 1,
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS sales_returns (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                account_id TEXT,
                salesperson_name TEXT DEFAULT '',
                reason TEXT NOT NULL DEFAULT '',
                total_amount REAL NOT NULL DEFAULT 0,
                total_items INTEGER NOT NULL DEFAULT 0,
                items_json TEXT DEFAULT '[]',
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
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
            )
        """)
        conn.execute("""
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
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS stocktakes (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                bin_code TEXT,
                total_scanned INTEGER NOT NULL DEFAULT 0,
                matched INTEGER NOT NULL DEFAULT 0,
                missing INTEGER DEFAULT -1,
                expected_stock INTEGER DEFAULT -1,
                misplaced INTEGER NOT NULL DEFAULT 0,
                unknown INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL
            )
        """)
        conn.execute("""
            CREATE TABLE IF NOT EXISTS stocktake_items (
                id TEXT PRIMARY KEY,
                stocktake_id TEXT NOT NULL,
                epc TEXT NOT NULL,
                status TEXT NOT NULL,
                sku TEXT,
                name TEXT,
                recorded_bin TEXT
            )
        """)

        for col_def in [
            "supplier_id TEXT",
            "supplier_name TEXT",
            "inbound_receipt_id TEXT",
            "inbound_receipt_code TEXT",
            "quantity INTEGER NOT NULL DEFAULT 1",
            "is_bulk INTEGER NOT NULL DEFAULT 0",
        ]:
            try:
                conn.execute("ALTER TABLE assets ADD COLUMN " + col_def)
            except Exception:
                pass

        try:
            conn.execute("ALTER TABLE coupons ADD COLUMN target_receipts TEXT DEFAULT '[]'")
        except Exception:
            pass

        try:
            conn.execute("ALTER TABLE coupons ADD COLUMN target_customers TEXT DEFAULT '[]'")
        except Exception:
            pass

        try:
            conn.execute("ALTER TABLE items ADD COLUMN image_url TEXT DEFAULT ''")
        except Exception:
            pass
        try:
            conn.execute("ALTER TABLE items ADD COLUMN product_type TEXT DEFAULT ''")
        except Exception:
            pass

        for col_def in [
            "items_json TEXT DEFAULT '[]'",
            "customer_id TEXT",
            "customer_name TEXT DEFAULT 'Khách lẻ'",
            "coupon_code TEXT",
            "discount_amount REAL DEFAULT 0",
            "subtotal_amount REAL DEFAULT 0",
            "account_id TEXT",
            "salesperson_name TEXT DEFAULT ''",
            "vat_percent REAL DEFAULT 0",
            "vat_amount REAL DEFAULT 0",
        ]:
            try:
                conn.execute("ALTER TABLE sales_orders ADD COLUMN " + col_def)
            except Exception:
                pass

        for col_def in [
            "external_id TEXT DEFAULT ''",
            "channel TEXT DEFAULT ''",
        ]:
            try:
                conn.execute("ALTER TABLE accounts ADD COLUMN " + col_def)
            except Exception:
                pass

        existing_gdn_cols = {
            row[1].lower()
            for row in conn.execute("PRAGMA table_info(goods_deliveries)").fetchall()
        }
        try:
            conn.execute("ALTER TABLE items ADD COLUMN image_url TEXT DEFAULT ''")
        except Exception:
            pass
        try:
            conn.execute("ALTER TABLE items ADD COLUMN product_type TEXT DEFAULT ''")
        except Exception:
            pass

        for col_def in [
            "reason TEXT NOT NULL DEFAULT 'Xuất điều chuyển'",
            "customer_id TEXT",
            "delivery_mode TEXT NOT NULL DEFAULT 'COUNT'",
        ]:
            try:
                conn.execute("ALTER TABLE goods_deliveries ADD COLUMN " + col_def)
            except Exception:
                pass
        if "delivery_mode" not in existing_gdn_cols:
            conn.execute(
                "UPDATE goods_deliveries SET delivery_mode = 'VERIFY' WHERE EXISTS (SELECT 1 FROM goods_delivery_items gdi WHERE gdi.gdn_id = goods_deliveries.id)"
            )

        try:
            conn.execute("ALTER TABLE goods_delivery_items ADD COLUMN epcs_json TEXT DEFAULT '[]'")
        except Exception:
            pass

        try:
            conn.execute("ALTER TABLE items ADD COLUMN unit TEXT DEFAULT 'Cái'")
        except Exception:
            pass

        try:
            conn.execute("ALTER TABLE assets ADD COLUMN cost_price REAL DEFAULT 0")
        except Exception:
            pass

        conn.execute("CREATE INDEX IF NOT EXISTS idx_assets_epc ON assets (rfid_epc)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_assets_status ON assets (status)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_assets_item_id ON assets (item_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_assets_bin_id ON assets (bin_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_assets_receipt_id ON assets (inbound_receipt_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_assets_status_item ON assets (status, item_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_assets_status_created ON assets (status, created_at)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_assets_status_wh_created ON assets (status, warehouse_id, created_at)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_gdi_gdn_id ON goods_delivery_items (gdn_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_sales_created ON sales_orders (created_at)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_items_sku ON items (sku)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_bins_code ON bins (code)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_bins_rack_id ON bins (rack_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_bins_zone_id ON bins (zone_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_suppliers_code ON suppliers (code)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_customers_code ON customers (code)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_customers_phone ON customers (phone)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_coupons_code ON coupons (code)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_inbound_receipts_code ON inbound_receipts (code)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_inbound_receipts_created ON inbound_receipts (created_at)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_inbound_receipt_items_rid ON inbound_receipt_items (receipt_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_inbound_orders_created ON inbound_orders (created_at)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_inbound_order_items_oid ON inbound_order_items (order_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_stocktakes_created ON stocktakes (created_at)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_stocktake_items_sid ON stocktake_items (stocktake_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_sales_account_id ON sales_orders (account_id)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_accounts_username ON accounts (username)")
        conn.execute("CREATE INDEX IF NOT EXISTS idx_sales_returns_created ON sales_returns (created_at)")

        conn.commit()
    conn.close()

def get_default_warehouse_id(conn):
    row = conn.execute("SELECT id FROM warehouses ORDER BY created_at ASC LIMIT 1").fetchone()
    val = str(row["id"] or "").strip() if row else ""
    return val or None

def resolve_valid_warehouse_id(conn, candidate, fallback=None):
    cand = str(candidate or "").strip()
    if cand:
        exists = conn.execute("SELECT id FROM warehouses WHERE id = ?", (cand,)).fetchone()
        if exists:
            return cand
    fb = str(fallback or "").strip()
    if fb:
        exists = conn.execute("SELECT id FROM warehouses WHERE id = ?", (fb,)).fetchone()
        if exists:
            return fb
    return get_default_warehouse_id(conn)

def compute_inventory_trend(cur, mode, wh_id="", today=None):
    if today is None:
        today = datetime.date.today()
    targets = []
    if mode == "6m":
        prefix_len = 7
        for offset in range(5, -1, -1):
            year = today.year
            month = today.month - offset
            while month <= 0:
                month += 12
                year -= 1
            targets.append((f"{year:04d}-{month:02d}", f"T{month:02d}/{str(year)[2:]}"))
    else:
        prefix_len = 10
        days = 30 if mode == "30d" else 7
        for offset in range(days - 1, -1, -1):
            day = today - datetime.timedelta(days=offset)
            label = "Hôm nay" if offset == 0 else day.strftime("%d/%m")
            targets.append((day.isoformat(), label))

    params = []
    wh_cond = ""
    if wh_id:
        wh_cond = " AND warehouse_id = ?"
        params.append(wh_id)

    sql = f"SELECT substr(created_at, 1, {prefix_len}) AS bucket, COALESCE(SUM(COALESCE(quantity, 1)), 0) AS qty FROM assets WHERE status = 'IN_STOCK' AND created_at IS NOT NULL{wh_cond} GROUP BY bucket ORDER BY bucket ASC"
    rows = cur.execute(sql, params).fetchall()

    result = []
    running = 0
    idx = 0
    n = len(rows)
    for target, label in targets:
        while idx < n and rows[idx]["bucket"] <= target:
            running += int(rows[idx]["qty"] or 0)
            idx += 1
        result.append({"label": label, "value": running, "extra": f"{running} SP"})
    return result

def hash_password(password):
    salt = os.urandom(16)
    digest = hashlib.sha256(salt + (password or "").encode("utf-8")).hexdigest()
    return f"sha256${salt.hex()}${digest}"

def verify_password(password, stored_hash):
    if not stored_hash or password is None:
        return False
    parts = str(stored_hash).split("$")
    if len(parts) != 3 or parts[0] != "sha256":
        return False
    try:
        salt = bytes.fromhex(parts[1])
        expected = bytes.fromhex(parts[2])
    except Exception:
        return False
    if not expected:
        return False
    actual = hashlib.sha256(salt + password.encode("utf-8")).digest()
    return hmac.compare_digest(actual, expected)

def parse_target_skus(raw):
    skus = []
    seen = set()
    arr = None
    if isinstance(raw, list):
        arr = raw
    elif isinstance(raw, str):
        s = raw.strip()
        if s.startswith("["):
            try:
                parsed = json.loads(s)
                if isinstance(parsed, list):
                    arr = parsed
            except Exception:
                arr = None
        elif s:
            for part in s.replace(";", ",").split(","):
                item = part.strip()
                if item and item.upper() not in seen:
                    seen.add(item.upper())
                    skus.append(item)
            return skus
    if arr:
        for v in arr:
            item = str(v or "").strip()
            if item and item.upper() not in seen:
                seen.add(item.upper())
                skus.append(item)
    return skus

def parse_and_validate_coupon_input(body):
    code = str(body.get("code") or "").strip().upper()
    if not code:
        return None, "Vui lòng nhập mã coupon."
    dtype = str(body.get("discount_type") or "PERCENT").strip().upper()
    if dtype not in ("PERCENT", "FIXED"):
        dtype = "PERCENT"
    try:
        dval = float(body.get("discount_value") or 0)
    except Exception:
        dval = 0.0
    if dval <= 0:
        return None, "Giá trị giảm giá phải lớn hơn 0."
    if dtype == "PERCENT" and dval > 100:
        return None, "Giảm theo % không được vượt quá 100%."
    try:
        min_order = max(0.0, float(body.get("min_order_amount") or 0))
    except Exception:
        min_order = 0.0
    try:
        max_disc = max(0.0, float(body.get("max_discount_amount") or 0)) if dtype == "PERCENT" else 0.0
    except Exception:
        max_disc = 0.0
    try:
        usage_limit = max(0, int(body.get("usage_limit") or 0))
    except Exception:
        usage_limit = 0
    raw_active = body.get("is_active", 1)
    if isinstance(raw_active, bool):
        is_active = 1 if raw_active else 0
    else:
        try:
            is_active = 1 if int(raw_active) != 0 else 0
        except Exception:
            is_active = 1
    expires_at = str(body.get("expires_at") or "").strip()
    if expires_at:
        parsed_date = None
        for fmt in ("%Y-%m-%d", "%d/%m/%Y"):
            try:
                parsed_date = datetime.datetime.strptime(expires_at[:10], fmt).date()
                break
            except Exception:
                pass
        if parsed_date is None:
            try:
                parsed_date = datetime.datetime.fromisoformat(expires_at).date()
            except Exception:
                return None, "Hạn sử dụng không hợp lệ."
        expires_at = parsed_date.strftime("%Y-%m-%d")
    apply_scope = str(body.get("apply_scope") or "ALL").strip().upper()
    if apply_scope not in ("ALL", "ITEMS", "RECEIPTS"):
        apply_scope = "ALL"
    target_skus = parse_target_skus(body.get("target_skus"))
    target_receipts = parse_target_skus(body.get("target_receipts"))
    if apply_scope == "ITEMS" and not target_skus:
        return None, "Vui lòng chọn ít nhất một sản phẩm áp dụng coupon."
    if apply_scope == "RECEIPTS" and not target_receipts:
        return None, "Vui lòng chọn ít nhất một phiếu nhập hàng áp dụng coupon."
    receipt_item_scope = str(body.get("receipt_item_scope") or "").strip().upper()
    if apply_scope == "RECEIPTS" and receipt_item_scope in ("SELECTED", "ITEMS") and not target_skus:
        return None, "Vui lòng chọn ít nhất một sản phẩm trong phiếu nhập áp dụng coupon."
    if apply_scope == "RECEIPTS" and receipt_item_scope == "ALL":
        target_skus = []
    if apply_scope not in ("ITEMS", "RECEIPTS"):
        target_skus = []
    if apply_scope != "RECEIPTS":
        target_receipts = []
    customer_scope = str(body.get("customer_scope") or "").strip().upper()
    target_customers = parse_target_skus(body.get("target_customers"))
    if customer_scope == "CUSTOMERS" and not target_customers:
        return None, "Vui lòng chọn ít nhất một khách hàng áp dụng coupon."
    if customer_scope == "ALL":
        target_customers = []
    return {
        "code": code,
        "discount_type": dtype,
        "discount_value": dval,
        "min_order_amount": min_order,
        "max_discount_amount": max_disc,
        "expires_at": expires_at,
        "usage_limit": usage_limit,
        "is_active": is_active,
        "apply_scope": apply_scope,
        "target_skus": json.dumps(target_skus, ensure_ascii=False),
        "target_receipts": json.dumps(target_receipts, ensure_ascii=False),
        "target_customers": json.dumps(target_customers, ensure_ascii=False),
    }, None

def build_receipt_context_for_coupon(conn, coupon, cart_items):
    epc_receipts = {}
    sku_fallback_counts = {}
    if not coupon or not cart_items:
        return epc_receipts, sku_fallback_counts
    if str(coupon.get("apply_scope") or "ALL").strip().upper() != "RECEIPTS":
        return epc_receipts, sku_fallback_counts
    target_receipts = {r.upper() for r in parse_target_skus(coupon.get("target_receipts"))}
    if not target_receipts:
        return epc_receipts, sku_fallback_counts

    scanned_epcs = []
    scanned_set = set()
    sku_list = []
    sku_set = set()
    for it in cart_items:
        if not isinstance(it, dict):
            continue
        sku = str(it.get("sku") or "").strip()
        if sku and sku.upper() not in sku_set:
            sku_set.add(sku.upper())
            sku_list.append(sku)
        for raw_epc in parse_target_skus(it.get("epcs")):
            epc = raw_epc.upper()
            if epc not in scanned_set:
                scanned_set.add(epc)
                scanned_epcs.append(epc)

    if scanned_epcs:
        ph = ",".join("?" * len(scanned_epcs))
        rows = conn.execute(
            "SELECT rfid_epc, COALESCE(inbound_receipt_id, '') AS inbound_receipt_id, COALESCE(inbound_receipt_code, '') AS inbound_receipt_code FROM assets WHERE rfid_epc IN (" + ph + ")",
            scanned_epcs
        ).fetchall()
        for r in rows:
            epc = str(r["rfid_epc"] or "").strip().upper()
            if not epc:
                continue
            refs = set()
            if str(r["inbound_receipt_id"] or "").strip():
                refs.add(str(r["inbound_receipt_id"]).strip().upper())
            if str(r["inbound_receipt_code"] or "").strip():
                refs.add(str(r["inbound_receipt_code"]).strip().upper())
            epc_receipts[epc] = refs

    if sku_list:
        sku_ph = ",".join("?" * len(sku_list))
        in_rows = conn.execute(
            "SELECT a.rfid_epc, i.sku, COALESCE(a.inbound_receipt_id, '') AS inbound_receipt_id, COALESCE(a.inbound_receipt_code, '') AS inbound_receipt_code FROM assets a JOIN items i ON a.item_id = i.id WHERE a.status = 'IN_STOCK' AND i.sku IN (" + sku_ph + ")",
            sku_list
        ).fetchall()
        for r in in_rows:
            epc = str(r["rfid_epc"] or "").strip().upper()
            if epc in scanned_set:
                continue
            rid = str(r["inbound_receipt_id"] or "").strip().upper()
            rcode = str(r["inbound_receipt_code"] or "").strip().upper()
            if rid in target_receipts or rcode in target_receipts:
                sku_key = str(r["sku"] or "").strip().upper()
                sku_fallback_counts[sku_key] = sku_fallback_counts.get(sku_key, 0) + 1

    return epc_receipts, sku_fallback_counts

def evaluate_coupon(coupon, cart_items, today_date=None, epc_receipts=None, sku_fallback_counts=None, customer_id=None, customer_code=None):
    if not coupon:
        return {"valid": False, "error": "Không tìm thấy mã coupon."}
    if int(coupon.get("is_active", 1)) != 1:
        return {"valid": False, "error": "Mã coupon đang tạm tắt."}
    if today_date is None:
        today_date = datetime.date.today()
    exp = str(coupon.get("expires_at") or "").strip()
    if exp:
        try:
            exp_date = datetime.datetime.strptime(exp[:10], "%Y-%m-%d").date()
            if today_date > exp_date:
                return {"valid": False, "error": "Mã coupon đã hết hạn (" + exp_date.strftime("%d/%m/%Y") + ")."}
        except Exception:
            pass
    usage_limit = int(coupon.get("usage_limit") or 0)
    used_count = int(coupon.get("used_count") or 0)
    if usage_limit > 0 and used_count >= usage_limit:
        return {"valid": False, "error": "Mã coupon đã hết lượt sử dụng."}
    target_customers = parse_target_skus(coupon.get("target_customers"))
    if target_customers:
        target_cust_set = {c.upper() for c in target_customers}
        clean_cust_id = str(customer_id or "").strip().upper()
        clean_cust_code = str(customer_code or "").strip().upper()
        if not clean_cust_id and not clean_cust_code:
            return {"valid": False, "error": "Mã coupon này chỉ áp dụng cho khách hàng chỉ định. Vui lòng chọn khách hàng."}
        if clean_cust_id not in target_cust_set and (not clean_cust_code or clean_cust_code not in target_cust_set):
            return {"valid": False, "error": "Khách hàng hiện tại không thuộc đối tượng áp dụng của mã coupon này."}

    cart_subtotal = 0.0
    for it in (cart_items or []):
        if not isinstance(it, dict):
            continue
        qty = max(0, int(it.get("quantity", it.get("qty", 1)) or 0))
        price = max(0.0, float(it.get("unit_price", it.get("price", 0)) or 0))
        cart_subtotal += qty * price
    if cart_subtotal <= 0.0:
        return {"valid": False, "error": "Giỏ hàng đang trống."}

    min_order = max(0.0, float(coupon.get("min_order_amount") or 0))
    if min_order > 0.0 and cart_subtotal < min_order:
        formatted = f"{int(min_order):,}".replace(",", ".")
        return {"valid": False, "error": "Đơn hàng tối thiểu phải từ " + formatted + " đ."}

    scope = str(coupon.get("apply_scope") or "ALL").strip().upper()
    eligible_subtotal = cart_subtotal
    if scope == "ITEMS":
        target_set = {s.upper() for s in parse_target_skus(coupon.get("target_skus"))}
        eligible_subtotal = 0.0
        for it in (cart_items or []):
            if not isinstance(it, dict):
                continue
            sku = str(it.get("sku") or "").strip().upper()
            if sku not in target_set:
                continue
            qty = max(0, int(it.get("quantity", it.get("qty", 1)) or 0))
            price = max(0.0, float(it.get("unit_price", it.get("price", 0)) or 0))
            eligible_subtotal += qty * price
        if eligible_subtotal <= 0.0:
            return {"valid": False, "error": "Giỏ hàng chưa có sản phẩm thuộc phạm vi giảm giá của coupon này."}
    elif scope == "RECEIPTS":
        target_set = {r.upper() for r in parse_target_skus(coupon.get("target_receipts"))}
        sku_filter_set = {s.upper() for s in parse_target_skus(coupon.get("target_skus"))}
        rem_fallback = dict(sku_fallback_counts or {})
        eligible_subtotal = 0.0
        for it in (cart_items or []):
            if not isinstance(it, dict):
                continue
            sku_key = str(it.get("sku") or "").strip().upper()
            if sku_filter_set and sku_key not in sku_filter_set:
                continue
            qty = max(0, int(it.get("quantity", it.get("qty", 1)) or 0))
            price = max(0.0, float(it.get("unit_price", it.get("price", 0)) or 0))
            if qty <= 0 or price <= 0.0:
                continue
            scanned_asset_count = 0
            matched_epc_count = 0
            line_epcs = [e.upper() for e in parse_target_skus(it.get("epcs"))]
            if epc_receipts:
                for epc in line_epcs:
                    if scanned_asset_count >= qty:
                        break
                    if epc in epc_receipts:
                        scanned_asset_count += 1
                        if epc_receipts[epc] & target_set:
                            matched_epc_count += 1
            unscanned = max(0, qty - scanned_asset_count)
            fallback_match = 0
            if unscanned > 0 and rem_fallback.get(sku_key, 0) > 0:
                fallback_match = min(unscanned, rem_fallback[sku_key])
                rem_fallback[sku_key] -= fallback_match
            eligible_qty = min(qty, matched_epc_count + fallback_match)
            eligible_subtotal += eligible_qty * price
        if eligible_subtotal <= 0.0:
            err_msg = "Giỏ hàng chưa có sản phẩm được chọn thuộc phiếu nhập hàng của coupon này." if sku_filter_set else "Giỏ hàng chưa có sản phẩm thuộc phiếu nhập hàng của coupon này."
            return {"valid": False, "error": err_msg}

    dtype = str(coupon.get("discount_type") or "PERCENT").strip().upper()
    dval = max(0.0, float(coupon.get("discount_value") or 0))
    max_disc = max(0.0, float(coupon.get("max_discount_amount") or 0))
    if dtype == "PERCENT":
        pct = min(100.0, dval)
        discount = float(int(eligible_subtotal * (pct / 100.0) + 0.5))
        if max_disc > 0.0 and discount > max_disc:
            discount = max_disc
    else:
        discount = dval
    discount = max(0.0, min(discount, eligible_subtotal))
    final_amount = max(0.0, cart_subtotal - discount)
    return {
        "valid": True,
        "code": coupon.get("code") or "",
        "discount_type": dtype,
        "discount_value": dval,
        "apply_scope": scope,
        "subtotal": cart_subtotal,
        "eligible_amount": eligible_subtotal,
        "discount_amount": discount,
        "final_amount": final_amount,
        "coupon": coupon,
    }

class WmsHandler(BaseHTTPRequestHandler):
    def _send_json(self, status_code, data):
        body = json.dumps(data, ensure_ascii=False).encode("utf-8")
        self.send_response(status_code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Connection", "close")
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS")
        self.send_header("Access-Control-Allow-Headers", "Content-Type, X-Api-Key, Authorization")
        self.end_headers()
        self.wfile.write(body)

    def do_OPTIONS(self):
        self.send_response(204)
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS")
        self.send_header("Access-Control-Allow-Headers", "Content-Type, X-Api-Key, Authorization")
        self.end_headers()

    def do_GET(self):
        url = urllib.parse.urlparse(self.path)
        path = url.path.rstrip("/")
        query = urllib.parse.parse_qs(url.query)

        if path in ("", "/health", "/healthz", "/api/v1/health", "/api/v1/healthz"):
            return self._send_json(200, {"status": "ok", "service": "wms-sqlite-backend", "time": datetime.datetime.now().isoformat()})

        conn = get_db()
        try:
            if path == "/api/v1/warehouses":
                cur = conn.cursor()
                cur.execute("SELECT id, code, name FROM warehouses ORDER BY name")
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/zones":
                wh_id = query.get("warehouse_id", [None])[0]
                cur = conn.cursor()
                if wh_id:
                    cur.execute("SELECT id, warehouse_id, code, name FROM zones WHERE warehouse_id = ? ORDER BY code", (wh_id,))
                else:
                    cur.execute("SELECT id, warehouse_id, code, name FROM zones ORDER BY code")
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/racks":
                zone_id = query.get("zone_id", [None])[0]
                cur = conn.cursor()
                if zone_id:
                    cur.execute("SELECT id, zone_id, code, name FROM racks WHERE zone_id = ? ORDER BY code", (zone_id,))
                else:
                    cur.execute("SELECT id, zone_id, code, name FROM racks ORDER BY code")
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/bins":
                wh_id = query.get("warehouse_id", [None])[0]
                cur = conn.cursor()
                if wh_id:
                    cur.execute("SELECT id, warehouse_id, zone_id, rack_id, code, name FROM bins WHERE warehouse_id = ? ORDER BY code", (wh_id,))
                else:
                    cur.execute("SELECT id, warehouse_id, zone_id, rack_id, code, name FROM bins ORDER BY code")
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/items":
                cur = conn.cursor()
                cur.execute("""
                    SELECT 
                        i.id, i.sku, i.barcode, i.name, COALESCE(i.unit, 'Cái') AS unit, i.retail_price, i.cost_price,
                        COALESCE(i.image_url, '') AS image_url,
                        COALESCE(i.product_type, '') AS product_type,
                        COALESCE(SUM(CASE WHEN a.id IS NOT NULL THEN COALESCE(a.quantity, 1) ELSE 0 END), 0) AS total_stock
                    FROM items i
                    LEFT JOIN assets a ON a.item_id = i.id AND a.status = 'IN_STOCK'
                    GROUP BY i.id
                    ORDER BY i.created_at DESC
                """)
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/assets":
                cur = conn.cursor()
                cur.execute("""
                    SELECT a.id, a.rfid_epc, a.item_id, i.sku, i.barcode, i.name, i.retail_price,
                           COALESCE(a.cost_price, i.cost_price, 0) AS cost_price,
                           COALESCE(a.quantity, 1) AS quantity,
                           COALESCE(a.is_bulk, 0) AS is_bulk,
                           a.status
                    FROM assets a
                    JOIN items i ON a.item_id = i.id
                    ORDER BY a.created_at DESC
                """)
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/inventory-balances":
                cur = conn.cursor()
                cur.execute("""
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
                """)
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/reports/inventory-trend":
                wh_id = (query.get("warehouse_id", [""])[0] or "").strip()
                mode = (query.get("mode", ["7d"])[0] or "7d").strip().lower()
                result = compute_inventory_trend(conn.cursor(), mode, wh_id, datetime.date.today())
                return self._send_json(200, {"data": result, "mode": mode})

            elif path == "/api/v1/goods-deliveries":
                cur = conn.cursor()
                cur.execute("""
                    SELECT 
                        g.id, g.code, COALESCE(g.customer_id, '') AS customer_id, g.customer, COALESCE(g.reason, 'Xuất điều chuyển') AS reason, COALESCE(NULLIF(UPPER(g.delivery_mode), ''), 'COUNT') AS delivery_mode, g.status, g.created_at,
                        COALESCE((
                            SELECT json_group_array(json_object(
                                'id', gdi.id,
                                'item_id', gdi.item_id,
                                'sku', i.sku,
                                'barcode', i.barcode,
                                'name', i.name,
                                'unit', COALESCE(NULLIF(i.unit, ''), 'Cái'),
                                'quantity', gdi.quantity,
                                'picked_quantity', gdi.picked_quantity,
                                'epcs_json', COALESCE(gdi.epcs_json, '[]')
                            ))
                            FROM goods_delivery_items gdi
                            JOIN items i ON gdi.item_id = i.id
                            WHERE gdi.gdn_id = g.id
                        ), '[]') AS items_json
                    FROM goods_deliveries g
                    ORDER BY g.created_at DESC
                """)
                rows = []
                for r in cur.fetchall():
                    d = dict(r)
                    try:
                        d["items"] = json.loads(d.get("items_json") or "[]")
                    except Exception:
                        d["items"] = []
                    rows.append(d)
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/suppliers":
                cur = conn.cursor()
                cur.execute("SELECT id, code, name, phone, address, created_at FROM suppliers ORDER BY name ASC")
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/customers":
                cur = conn.cursor()
                cur.execute("SELECT id, code, name, COALESCE(phone, '') AS phone, COALESCE(address, '') AS address, COALESCE(notes, '') AS notes, created_at FROM customers ORDER BY created_at DESC")
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/coupons":
                cur = conn.cursor()
                cur.execute("""
                    SELECT id, code, discount_type, discount_value, min_order_amount, max_discount_amount,
                           COALESCE(expires_at, '') AS expires_at, usage_limit, used_count, is_active,
                           COALESCE(apply_scope, 'ALL') AS apply_scope, COALESCE(target_skus, '[]') AS target_skus,
                           COALESCE(target_receipts, '[]') AS target_receipts,
                           COALESCE(target_customers, '[]') AS target_customers, created_at
                    FROM coupons
                    ORDER BY created_at DESC
                """)
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/inbound-orders":
                cur = conn.cursor()
                cur.execute("""
                    SELECT id, code, COALESCE(supplier_id, '') AS supplier_id, COALESCE(supplier_name, '') AS supplier_name,
                           COALESCE(notes, '') AS notes, COALESCE(status, 'PENDING') AS status,
                           total_required, total_received, created_at
                    FROM inbound_orders
                    ORDER BY created_at DESC
                    LIMIT 200
                """)
                orders = [dict(r) for r in cur.fetchall()]
                cur.execute("""
                    SELECT ioi.id, ioi.order_id, COALESCE(ioi.item_id, '') AS item_id, ioi.sku,
                           COALESCE(NULLIF(ioi.name, ''), COALESCE(i.name, ioi.sku)) AS name,
                           ioi.required_qty, ioi.received_qty,
                           COALESCE(ioi.expected_epcs_json, '[]') AS expected_epcs_json,
                           COALESCE(ioi.received_epcs_json, '[]') AS received_epcs_json
                    FROM inbound_order_items ioi
                    LEFT JOIN items i ON ioi.item_id = i.id
                    ORDER BY ioi.rowid ASC
                """)
                by_order = {}
                for ir in cur.fetchall():
                    d = dict(ir)
                    try:
                        d["expected_epcs"] = json.loads(d.get("expected_epcs_json") or "[]")
                    except Exception:
                        d["expected_epcs"] = []
                    try:
                        d["received_epcs"] = json.loads(d.get("received_epcs_json") or "[]")
                    except Exception:
                        d["received_epcs"] = []
                    by_order.setdefault(d.get("order_id"), []).append(d)
                for ord_row in orders:
                    lines = by_order.get(ord_row["id"], [])
                    ord_row["items"] = lines
                    ord_row["line_count"] = len(lines)
                return self._send_json(200, {"data": orders})

            elif path == "/api/v1/inbound-receipts":
                cur = conn.cursor()
                cur.execute("""
                    SELECT id, code, COALESCE(supplier_id, '') AS supplier_id, COALESCE(supplier_name, '') AS supplier_name,
                           COALESCE(notes, '') AS notes, total_items, created_at
                    FROM inbound_receipts
                    ORDER BY created_at DESC
                    LIMIT 300
                """)
                receipts = [dict(r) for r in cur.fetchall()]
                cur.execute("""
                    SELECT iri.id, iri.receipt_id, iri.item_id, COALESCE(i.sku, '') AS sku, COALESCE(i.name, '') AS name,
                           COALESCE(iri.bin_id, '') AS bin_id, COALESCE(NULLIF(iri.bin_code, ''), COALESCE(b.code, '')) AS bin_code,
                           iri.quantity, COALESCE(iri.epcs_json, '[]') AS epcs_json
                    FROM inbound_receipt_items iri
                    LEFT JOIN items i ON iri.item_id = i.id
                    LEFT JOIN bins b ON iri.bin_id = b.id
                    ORDER BY iri.rowid ASC
                """)
                by_receipt = {}
                for ir in cur.fetchall():
                    d = dict(ir)
                    by_receipt.setdefault(d.get("receipt_id"), []).append(d)
                for rec in receipts:
                    lines = by_receipt.get(rec["id"], [])
                    rec["items"] = lines
                    rec["line_count"] = len(lines)
                return self._send_json(200, {"data": receipts})

            elif path == "/api/v1/accounts/has-any":
                row = conn.execute("SELECT COUNT(1) AS cnt FROM accounts").fetchone()
                cnt = int(row["cnt"] or 0) if row else 0
                return self._send_json(200, {"has_accounts": cnt > 0, "count": cnt})

            elif path == "/api/v1/accounts":
                cur = conn.cursor()
                cur.execute("""
                    SELECT a.id, a.username, a.full_name, a.role, a.is_active, a.created_at,
                           COUNT(s.id) AS order_count,
                           COALESCE(SUM(s.total_items), 0) AS total_items,
                           COALESCE(SUM(s.total_amount), 0) AS total_revenue
                    FROM accounts a
                    LEFT JOIN sales_orders s ON s.account_id = a.id
                    GROUP BY a.id, a.username, a.full_name, a.role, a.is_active, a.created_at
                    ORDER BY total_revenue DESC, a.created_at ASC
                """)
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/sales-returns":
                cur = conn.cursor()
                cur.execute("""
                    SELECT id, code, COALESCE(account_id, '') AS account_id,
                           COALESCE(salesperson_name, '') AS salesperson_name,
                           COALESCE(reason, '') AS reason, total_amount, total_items,
                           COALESCE(items_json, '[]') AS items_json, created_at
                    FROM sales_returns
                    ORDER BY created_at DESC
                    LIMIT 200
                """)
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path == "/api/v1/stocktakes":
                cur = conn.cursor()
                cur.execute("""
                    SELECT id, code, bin_code, total_scanned, matched,
                           CASE WHEN COALESCE(missing, -1) >= 0 THEN missing ELSE 0 END AS missing,
                           CASE WHEN COALESCE(expected_stock, -1) >= 0 THEN expected_stock ELSE matched END AS expected_stock,
                           misplaced, unknown, created_at
                    FROM stocktakes
                    ORDER BY created_at DESC
                    LIMIT 200
                """)
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            elif path.startswith("/api/v1/stocktakes/"):
                st_id = urllib.parse.unquote(path.split("/")[4])
                header = conn.execute("""
                    SELECT id, code, bin_code, total_scanned, matched,
                           CASE WHEN COALESCE(missing, -1) >= 0 THEN missing ELSE 0 END AS missing,
                           CASE WHEN COALESCE(expected_stock, -1) >= 0 THEN expected_stock ELSE matched END AS expected_stock,
                           misplaced, unknown, created_at
                    FROM stocktakes
                    WHERE id = ? OR code = ?
                """, (st_id, st_id)).fetchone()
                if not header:
                    return self._send_json(404, {"error": "Not found"})
                detail = dict(header)
                st_items = conn.execute(
                    "SELECT epc, status, sku, name, recorded_bin FROM stocktake_items WHERE stocktake_id = ? ORDER BY rowid",
                    (detail["id"],)
                ).fetchall()
                detail["items"] = [dict(r) for r in st_items]
                return self._send_json(200, {"data": detail})

            elif path == "/api/v1/sales-orders":
                cur = conn.cursor()
                start_date = query.get("start_date", [None])[0]
                end_date = query.get("end_date", [None])[0]
                order_cols = "id, code, COALESCE(account_id, '') AS account_id, COALESCE(salesperson_name, '') AS salesperson_name, COALESCE(customer_id, '') AS customer_id, COALESCE(NULLIF(customer_name, ''), 'Khách lẻ') AS customer_name, COALESCE(coupon_code, '') AS coupon_code, COALESCE(discount_amount, 0) AS discount_amount, CASE WHEN COALESCE(subtotal_amount, 0) > 0 THEN subtotal_amount ELSE total_amount + COALESCE(discount_amount, 0) END AS subtotal_amount, total_amount, total_items, payment_method, created_at, COALESCE(items_json, '[]') AS items_json"
                if start_date and end_date:
                    cur.execute("SELECT " + order_cols + " FROM sales_orders WHERE created_at >= ? AND created_at <= ? ORDER BY created_at DESC", (start_date, end_date + "T23:59:59"))
                elif start_date:
                    cur.execute("SELECT " + order_cols + " FROM sales_orders WHERE created_at >= ? ORDER BY created_at DESC", (start_date,))
                else:
                    cur.execute("SELECT " + order_cols + " FROM sales_orders ORDER BY created_at DESC")
                rows = [dict(r) for r in cur.fetchall()]
                return self._send_json(200, {"data": rows})

            else:
                return self._send_json(404, {"error": "Not found", "path": path})
        except Exception as ex:
            traceback.print_exc()
            return self._send_json(500, {"success": False, "error": str(ex)})
        finally:
            conn.close()

    def do_PUT(self):
        url = urllib.parse.urlparse(self.path)
        path = url.path.rstrip("/")
        content_len = int(self.headers.get("Content-Length", 0))
        post_data = self.rfile.read(content_len).decode("utf-8", errors="replace") if content_len > 0 else ""

        try:
            body = json.loads(post_data) if post_data else {}
        except Exception:
            return self._send_json(400, {"error": "Invalid JSON format"})

        conn = get_db()
        try:
            if path.startswith("/api/v1/items/"):
                item_id = urllib.parse.unquote(path.split("/")[4])
                sku = (body.get("sku") or "").strip()
                name = (body.get("name") or "").strip()
                barcode = (body.get("barcode") or "").strip() or sku
                unit = (body.get("unit") or "").strip()
                image_url = (body.get("image_url") or "").strip()
                retail_price = float(body.get("retail_price") or body.get("selling_price") or 0)
                with conn:
                    conn.execute("""
                        UPDATE items
                        SET sku = COALESCE(NULLIF(?, ''), sku),
                            barcode = COALESCE(NULLIF(?, ''), barcode),
                            name = COALESCE(NULLIF(?, ''), name),
                            unit = COALESCE(NULLIF(?, ''), unit),
                            retail_price = ?,
                            image_url = ?
                        WHERE id = ? OR sku = ?
                    """, (sku, barcode, name, unit, retail_price, image_url, item_id, item_id))
                return self._send_json(200, {"success": True, "id": item_id})
            elif path.startswith("/api/v1/suppliers/"):
                supplier_id = urllib.parse.unquote(path.split("/")[4])
                code = (body.get("code") or "").strip().upper()
                name = (body.get("name") or "").strip()
                phone = (body.get("phone") or "").strip()
                address = (body.get("address") or "").strip()
                with conn:
                    conn.execute("""
                        UPDATE suppliers
                        SET code = COALESCE(NULLIF(?, ''), code),
                            name = COALESCE(NULLIF(?, ''), name),
                            phone = ?,
                            address = ?
                        WHERE id = ? OR code = ?
                    """, (code, name, phone, address, supplier_id, supplier_id))
                return self._send_json(200, {"success": True, "id": supplier_id})
            elif path.startswith("/api/v1/customers/"):
                cust_id = urllib.parse.unquote(path.split("/")[4])
                code = (body.get("code") or "").strip().upper()
                name = (body.get("name") or "").strip()
                if not code or not name:
                    return self._send_json(200, {"success": False, "error": "Vui lòng nhập Mã KH và Tên khách hàng."})
                dup = conn.execute("SELECT id FROM customers WHERE UPPER(code) = ? AND id <> ? AND UPPER(code) <> ?", (code, cust_id, cust_id.upper())).fetchall()
                if dup:
                    return self._send_json(200, {"success": False, "error": "Mã khách hàng đã tồn tại."})
                phone = (body.get("phone") or "").strip()
                address = (body.get("address") or "").strip()
                notes = (body.get("notes") or "").strip()
                with conn:
                    conn.execute("""
                        UPDATE customers
                        SET code = ?, name = ?, phone = ?, address = ?, notes = ?
                        WHERE id = ? OR UPPER(code) = ?
                    """, (code, name, phone, address, notes, cust_id, cust_id.upper()))
                return self._send_json(200, {"success": True, "id": cust_id})
            elif path.startswith("/api/v1/coupons/"):
                coupon_id = urllib.parse.unquote(path.split("/")[4])
                norm, err = parse_and_validate_coupon_input(body)
                if norm is None:
                    return self._send_json(200, {"success": False, "error": err})
                dup = conn.execute("SELECT id FROM coupons WHERE UPPER(code) = ? AND id <> ? AND UPPER(code) <> ?", (norm["code"], coupon_id, coupon_id.upper())).fetchall()
                if dup:
                    return self._send_json(200, {"success": False, "error": "Mã coupon đã tồn tại."})
                with conn:
                    conn.execute("""
                        UPDATE coupons
                        SET code = ?, discount_type = ?, discount_value = ?, min_order_amount = ?, max_discount_amount = ?,
                            expires_at = ?, usage_limit = ?, is_active = ?, apply_scope = ?, target_skus = ?, target_receipts = ?, target_customers = ?
                        WHERE id = ? OR UPPER(code) = ?
                    """, (
                        norm["code"],
                        norm["discount_type"],
                        norm["discount_value"],
                        norm["min_order_amount"],
                        norm["max_discount_amount"],
                        norm["expires_at"],
                        norm["usage_limit"],
                        norm["is_active"],
                        norm["apply_scope"],
                        norm["target_skus"],
                        norm["target_receipts"],
                        norm["target_customers"],
                        coupon_id,
                        coupon_id.upper(),
                    ))
                return self._send_json(200, {"success": True, "id": coupon_id})
            elif path.startswith("/api/v1/accounts/"):
                acc_id = urllib.parse.unquote(path.split("/")[4])
                full_name = str(body.get("full_name") or "").strip()
                role = str(body.get("role") or "STAFF").strip().upper()
                if role not in ("ADMIN", "STAFF"):
                    role = "STAFF"
                raw_active = body.get("is_active", 1)
                is_active = 1 if (raw_active is True or str(raw_active) == "1" or (isinstance(raw_active, (int, float)) and int(raw_active) == 1)) else 0
                new_pwd = str(body.get("password") or "")
                if not full_name:
                    return self._send_json(200, {"success": False, "error": "Vui lòng nhập họ tên tài khoản."})
                cur_row = conn.execute("SELECT id, role, is_active FROM accounts WHERE id = ? OR LOWER(username) = LOWER(?)", (acc_id, acc_id)).fetchone()
                if not cur_row:
                    return self._send_json(200, {"success": False, "error": "Không tìm thấy tài khoản."})
                real_id = cur_row["id"]
                if cur_row["role"] == "ADMIN" and (role != "ADMIN" or is_active != 1):
                    left = conn.execute("SELECT COUNT(1) AS cnt FROM accounts WHERE role = 'ADMIN' AND is_active = 1 AND id <> ?", (real_id,)).fetchone()
                    if (int(left["cnt"] or 0) if left else 0) == 0:
                        return self._send_json(200, {"success": False, "error": "Phải giữ lại ít nhất một tài khoản Quản trị (Admin) đang hoạt động."})
                if new_pwd:
                    if len(new_pwd) < 4:
                        return self._send_json(200, {"success": False, "error": "Mật khẩu mới phải từ 4 ký tự trở lên."})
                    with conn:
                        conn.execute(
                            "UPDATE accounts SET full_name = ?, role = ?, is_active = ?, password_hash = ? WHERE id = ?",
                            (full_name, role, is_active, hash_password(new_pwd), real_id)
                        )
                else:
                    with conn:
                        conn.execute(
                            "UPDATE accounts SET full_name = ?, role = ?, is_active = ? WHERE id = ?",
                            (full_name, role, is_active, real_id)
                        )
                return self._send_json(200, {"success": True, "id": real_id})
            else:
                return self._send_json(404, {"error": "Not found", "path": path})
        except Exception as ex:
            traceback.print_exc()
            return self._send_json(500, {"success": False, "error": str(ex)})
        finally:
            conn.close()

    def do_DELETE(self):
        url = urllib.parse.urlparse(self.path)
        path = url.path.rstrip("/")
        conn = get_db()
        try:
            if path.startswith("/api/v1/items/"):
                item_id = urllib.parse.unquote(path.split("/")[4])
                with conn:
                    conn.execute("DELETE FROM items WHERE id = ? OR sku = ?", (item_id, item_id))
                return self._send_json(200, {"success": True, "deleted": item_id})
            elif path.startswith("/api/v1/sales-orders/") or path.startswith("/api/v1/goods-deliveries/"):
                order_id = urllib.parse.unquote(path.split("/")[4])
                with conn:
                    conn.execute("DELETE FROM goods_delivery_items WHERE gdn_id IN (SELECT id FROM goods_deliveries WHERE id = ? OR code = ?)", (order_id, order_id))
                    conn.execute("DELETE FROM sales_orders WHERE id = ? OR code = ?", (order_id, order_id))
                    conn.execute("DELETE FROM goods_deliveries WHERE id = ? OR code = ?", (order_id, order_id))
                return self._send_json(200, {"success": True, "deleted": order_id})
            elif path.startswith("/api/v1/accounts/"):
                acc_id = urllib.parse.unquote(path.split("/")[4])
                cur_row = conn.execute("SELECT id, role FROM accounts WHERE id = ? OR LOWER(username) = LOWER(?)", (acc_id, acc_id)).fetchone()
                if not cur_row:
                    return self._send_json(200, {"success": False, "error": "Không tìm thấy tài khoản."})
                real_id = cur_row["id"]
                if cur_row["role"] == "ADMIN":
                    left = conn.execute("SELECT COUNT(1) AS cnt FROM accounts WHERE role = 'ADMIN' AND is_active = 1 AND id <> ?", (real_id,)).fetchone()
                    if (int(left["cnt"] or 0) if left else 0) == 0:
                        return self._send_json(200, {"success": False, "error": "Không thể xóa tài khoản Quản trị (Admin) cuối cùng."})
                with conn:
                    conn.execute("DELETE FROM accounts WHERE id = ?", (real_id,))
                return self._send_json(200, {"success": True, "deleted": real_id})
            elif path.startswith("/api/v1/suppliers/"):
                supplier_id = urllib.parse.unquote(path.split("/")[4])
                with conn:
                    conn.execute("DELETE FROM suppliers WHERE id = ? OR code = ?", (supplier_id, supplier_id))
                return self._send_json(200, {"success": True, "deleted": supplier_id})
            elif path.startswith("/api/v1/customers/"):
                cust_id = urllib.parse.unquote(path.split("/")[4])
                with conn:
                    conn.execute("DELETE FROM customers WHERE id = ? OR UPPER(code) = ?", (cust_id, cust_id.upper()))
                return self._send_json(200, {"success": True, "deleted": cust_id})
            elif path.startswith("/api/v1/coupons/"):
                coupon_id = urllib.parse.unquote(path.split("/")[4])
                with conn:
                    conn.execute("DELETE FROM coupons WHERE id = ? OR UPPER(code) = ?", (coupon_id, coupon_id.upper()))
                return self._send_json(200, {"success": True, "deleted": coupon_id})
            elif path.startswith("/api/v1/stocktakes/"):
                st_id = urllib.parse.unquote(path.split("/")[4])
                with conn:
                    conn.execute("DELETE FROM stocktake_items WHERE stocktake_id IN (SELECT id FROM stocktakes WHERE id = ? OR code = ?)", (st_id, st_id))
                    conn.execute("DELETE FROM stocktakes WHERE id = ? OR code = ?", (st_id, st_id))
                return self._send_json(200, {"success": True, "deleted": st_id})
            elif path.startswith("/api/v1/inbound-orders/"):
                ord_id = urllib.parse.unquote(path.split("/")[4])
                with conn:
                    found = conn.execute("SELECT id FROM inbound_orders WHERE id = ? OR UPPER(code) = ?", (ord_id, ord_id.upper())).fetchall()
                    for row in found:
                        real_id = row["id"]
                        conn.execute("DELETE FROM inbound_order_items WHERE order_id = ?", (real_id,))
                        conn.execute("DELETE FROM inbound_orders WHERE id = ?", (real_id,))
                return self._send_json(200, {"success": True, "deleted": ord_id})
            elif path.startswith("/api/v1/inbound-receipts/"):
                rec_id = urllib.parse.unquote(path.split("/")[4])
                with conn:
                    found = conn.execute("SELECT id FROM inbound_receipts WHERE id = ? OR UPPER(code) = ?", (rec_id, rec_id.upper())).fetchall()
                    for row in found:
                        real_id = row["id"]
                        conn.execute("UPDATE assets SET inbound_receipt_id = NULL, inbound_receipt_code = NULL WHERE inbound_receipt_id = ?", (real_id,))
                        conn.execute("DELETE FROM inbound_receipt_items WHERE receipt_id = ?", (real_id,))
                        conn.execute("DELETE FROM inbound_receipts WHERE id = ?", (real_id,))
                return self._send_json(200, {"success": True, "deleted": rec_id})
            else:
                return self._send_json(404, {"error": "Not found", "path": path})
        except Exception as ex:
            traceback.print_exc()
            return self._send_json(500, {"success": False, "error": str(ex)})
        finally:
            conn.close()

    def do_POST(self):
        url = urllib.parse.urlparse(self.path)
        path = url.path.rstrip("/")
        content_len = int(self.headers.get("Content-Length", 0))
        post_data = self.rfile.read(content_len).decode("utf-8", errors="replace") if content_len > 0 else ""

        try:
            body = json.loads(post_data) if post_data else {}
        except Exception:
            return self._send_json(400, {"error": "Invalid JSON format"})

        conn = get_db()
        try:
            if path == "/api/v1/accounts/setup-admin":
                cnt_row = conn.execute("SELECT COUNT(1) AS cnt FROM accounts").fetchone()
                if (int(cnt_row["cnt"] or 0) if cnt_row else 0) > 0:
                    return self._send_json(200, {"success": False, "error": "Hệ thống đã có tài khoản, vui lòng đăng nhập."})
                username = str(body.get("username") or "").strip()
                full_name = str(body.get("full_name") or "").strip()
                password = str(body.get("password") or "")
                if not username or len(username) < 3 or " " in username:
                    return self._send_json(200, {"success": False, "error": "Tên đăng nhập phải từ 3 ký tự trở lên và không chứa khoảng trắng."})
                if not full_name:
                    return self._send_json(200, {"success": False, "error": "Vui lòng nhập họ tên quản trị viên."})
                if len(password) < 4:
                    return self._send_json(200, {"success": False, "error": "Mật khẩu phải từ 4 ký tự trở lên."})
                acc_id = str(uuid.uuid4())
                now = datetime.datetime.now().isoformat()
                with conn:
                    conn.execute(
                        "INSERT INTO accounts (id, username, full_name, role, password_hash, is_active, created_at) VALUES (?, ?, ?, 'ADMIN', ?, 1, ?)",
                        (acc_id, username, full_name, hash_password(password), now)
                    )
                return self._send_json(200, {
                    "success": True,
                    "account": {"id": acc_id, "username": username, "full_name": full_name, "role": "ADMIN", "is_active": 1, "created_at": now}
                })

            elif path == "/api/v1/accounts/login":
                username = str(body.get("username") or "").strip()
                password = str(body.get("password") or "")
                if not username or not password:
                    return self._send_json(200, {"success": False, "error": "Vui lòng nhập tên đăng nhập và mật khẩu."})
                row = conn.execute(
                    "SELECT id, username, full_name, role, password_hash, is_active, created_at FROM accounts WHERE LOWER(username) = LOWER(?)",
                    (username,)
                ).fetchone()
                if not row:
                    return self._send_json(200, {"success": False, "error": "Tên đăng nhập hoặc mật khẩu không đúng."})
                if int(row["is_active"] or 0) != 1:
                    return self._send_json(200, {"success": False, "error": "Tài khoản này đang bị tạm khóa."})
                if not verify_password(password, row["password_hash"]):
                    return self._send_json(200, {"success": False, "error": "Tên đăng nhập hoặc mật khẩu không đúng."})
                return self._send_json(200, {
                    "success": True,
                    "account": {
                        "id": row["id"],
                        "username": row["username"],
                        "full_name": row["full_name"],
                        "role": row["role"] or "STAFF",
                        "is_active": int(row["is_active"] or 0),
                        "created_at": row["created_at"],
                    }
                })

            elif path == "/api/v1/accounts":
                username = str(body.get("username") or "").strip()
                full_name = str(body.get("full_name") or "").strip()
                role = str(body.get("role") or "STAFF").strip().upper()
                if role not in ("ADMIN", "STAFF"):
                    role = "STAFF"
                raw_active = body.get("is_active", 1)
                is_active = 1 if (raw_active is True or str(raw_active) == "1" or (isinstance(raw_active, (int, float)) and int(raw_active) == 1)) else 0
                password = str(body.get("password") or "")
                if not username or len(username) < 3 or " " in username:
                    return self._send_json(200, {"success": False, "error": "Tên đăng nhập phải từ 3 ký tự trở lên và không chứa khoảng trắng."})
                if not full_name:
                    return self._send_json(200, {"success": False, "error": "Vui lòng nhập họ tên."})
                if len(password) < 4:
                    return self._send_json(200, {"success": False, "error": "Mật khẩu phải từ 4 ký tự trở lên."})
                dup = conn.execute("SELECT id FROM accounts WHERE LOWER(username) = LOWER(?)", (username,)).fetchall()
                if dup:
                    return self._send_json(200, {"success": False, "error": "Tên đăng nhập đã tồn tại."})
                acc_id = str(uuid.uuid4())
                now = datetime.datetime.now().isoformat()
                with conn:
                    conn.execute(
                        "INSERT INTO accounts (id, username, full_name, role, password_hash, is_active, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                        (acc_id, username, full_name, role, hash_password(password), is_active, now)
                    )
                return self._send_json(201, {"success": True, "id": acc_id, "username": username, "full_name": full_name, "role": role})

            elif path == "/api/v1/items":
                sku = body.get("sku", "").strip()
                name = body.get("name", "").strip()
                if not sku or not name:
                    return self._send_json(400, {"error": "Mã SKU và Tên sản phẩm là bắt buộc"})
                barcode = body.get("barcode", "").strip() or sku
                unit = (body.get("unit") or "Cái").strip() or "Cái"
                image_url = (body.get("image_url") or "").strip()
                retail_price = float(body.get("retail_price", 0))
                item_id = str(uuid.uuid4())
                now = datetime.datetime.now().isoformat()
                with conn:
                    conn.execute("""
                        INSERT INTO items (id, sku, barcode, name, unit, retail_price, cost_price, image_url, created_at)
                        VALUES (?, ?, ?, ?, ?, ?, 0, ?, ?)
                        ON CONFLICT(sku) DO UPDATE SET
                            barcode = excluded.barcode,
                            name = excluded.name,
                            unit = excluded.unit,
                            retail_price = excluded.retail_price,
                            image_url = COALESCE(NULLIF(excluded.image_url, ''), items.image_url)
                    """, (item_id, sku, barcode, name, unit, retail_price, image_url, now))
                return self._send_json(201, {"success": True, "id": item_id})

            elif path == "/api/v1/items/batch":
                items = body if isinstance(body, list) else body.get("data", [])
                now = datetime.datetime.now().isoformat()
                inserted = 0
                with conn:
                    for it in items:
                        sku = (it.get("sku") or "").strip()
                        name = (it.get("name") or "").strip()
                        if not sku or not name:
                            continue
                        barcode = (it.get("barcode") or "").strip() or sku
                        unit = (it.get("unit") or "Cái").strip() or "Cái"
                        image_url = (it.get("image_url") or "").strip()
                        retail_price = float(it.get("retail_price") or it.get("selling_price") or 0)
                        cost_price = float(it.get("cost_price") or 0)
                        item_id = str(uuid.uuid4())
                        conn.execute("""
                            INSERT INTO items (id, sku, barcode, name, unit, retail_price, cost_price, image_url, created_at)
                            VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)
                            ON CONFLICT(sku) DO UPDATE SET
                                barcode = excluded.barcode,
                                name = excluded.name,
                                unit = excluded.unit,
                                retail_price = excluded.retail_price,
                                image_url = COALESCE(NULLIF(excluded.image_url, ''), items.image_url)
                        """, (item_id, sku, barcode, name, unit, retail_price, cost_price, image_url, now))
                        if "channel_stock" in it and it.get("channel_stock") is not None:
                            channel_stock = max(0, int(round(float(it.get("channel_stock") or 0))))
                            row_item = conn.execute("SELECT id FROM items WHERE sku = ?", (sku,)).fetchone()
                            if row_item:
                                resolved_id = row_item["id"]
                                sync_epc = "KV-STOCK-" + sku.upper()
                                other_row = conn.execute(
                                    "SELECT COALESCE(SUM(COALESCE(quantity, 1)), 0) AS total FROM assets WHERE item_id = ? AND status = 'IN_STOCK' AND rfid_epc != ?",
                                    (resolved_id, sync_epc)
                                ).fetchone()
                                other_stock = int(other_row["total"] or 0) if other_row else 0
                                sync_qty = max(0, channel_stock - other_stock)
                                if sync_qty > 0:
                                    asset_name = f"{sku} · {name} #{sync_epc}"
                                    default_wh = get_default_warehouse_id(conn)
                                    conn.execute("""
                                        INSERT INTO assets (id, code, name, item_id, warehouse_id, bin_id, serial_number, rfid_epc, quantity, is_bulk, status, notes, cost_price, created_at, updated_at)
                                        VALUES (?, ?, ?, ?, ?, NULL, ?, ?, ?, 1, 'IN_STOCK', 'Tồn đồng bộ KiotViet', ?, ?, ?)
                                        ON CONFLICT(rfid_epc) DO UPDATE SET
                                            item_id = excluded.item_id,
                                            name = excluded.name,
                                            quantity = excluded.quantity,
                                            is_bulk = 1,
                                            status = 'IN_STOCK',
                                            cost_price = excluded.cost_price,
                                            updated_at = excluded.updated_at
                                    """, (str(uuid.uuid4()), sync_epc, asset_name, resolved_id, default_wh, sync_epc, sync_epc, sync_qty, cost_price, now, now))
                                else:
                                    conn.execute("DELETE FROM assets WHERE rfid_epc = ?", (sync_epc,))
                        inserted += 1
                return self._send_json(200, {"success": True, "count": inserted})

            elif path == "/api/v1/bins":
                wh_id = body.get("warehouse_id") or None
                code = body.get("code", "").strip().upper()
                name = body.get("name", "").strip() or code
                if not code:
                    return self._send_json(400, {"error": "Mã ô là bắt buộc"})
                bin_id = str(uuid.uuid4())
                with conn:
                    conn.execute("""
                        INSERT INTO bins (id, warehouse_id, zone_id, rack_id, code, name)
                        VALUES (?, ?, ?, ?, ?, ?)
                        ON CONFLICT(code) DO UPDATE SET name = excluded.name
                    """, (bin_id, wh_id, body.get("zone_id"), body.get("rack_id"), code, name))
                return self._send_json(201, {"success": True, "id": bin_id})

            elif path == "/api/v1/assets/batch":
                assets = body if isinstance(body, list) else body.get("data", [])
                now = datetime.datetime.now().isoformat()
                inserted = 0
                sku_set = list({a["sku"] for a in assets if not a.get("item_id") and a.get("sku")})
                bin_set = list({a["bin_code"].strip().upper() for a in assets if not a.get("bin_id") and a.get("bin_code")})
                sku_map = {}
                bin_map = {}
                c = conn.cursor()
                if sku_set:
                    placeholders = ",".join("?" * len(sku_set))
                    c.execute("SELECT sku, id FROM items WHERE sku IN (" + placeholders + ")", sku_set)
                    for r in c.fetchall():
                        sku_map[r[0]] = r[1]
                if bin_set:
                    placeholders = ",".join("?" * len(bin_set))
                    c.execute("SELECT code, id FROM bins WHERE code IN (" + placeholders + ")", bin_set)
                    for r in c.fetchall():
                        bin_map[r[0]] = r[1]
                batch_entries = []
                batch_epcs = []
                for a in assets:
                    epc = (a.get("rfid_epc") or a.get("code") or "").strip().upper()
                    if not epc:
                        continue
                    qty = max(1, int(a.get("quantity") or 1))
                    is_bulk = 1 if (a.get("is_bulk") in (True, 1, "1", "true", "TRUE") or qty > 1) else 0
                    item_id = a.get("item_id") or sku_map.get(a.get("sku"))
                    batch_entries.append((a, epc, qty, is_bulk, item_id))
                    if epc not in batch_epcs:
                        batch_epcs.append(epc)
                existing_assets = {}
                existing_in_stock = {}
                if batch_epcs:
                    ph_epc = ",".join("?" * len(batch_epcs))
                    dup_rows = conn.execute(
                        "SELECT rfid_epc, status, COALESCE(item_id, '') AS item_id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc IN (" + ph_epc + ")",
                        batch_epcs,
                    ).fetchall()
                    for r in dup_rows:
                        if r["rfid_epc"]:
                            epc_k = str(r["rfid_epc"]).upper()
                            existing_assets[epc_k] = r
                            if str(r["status"] or "").strip().upper() == "IN_STOCK":
                                existing_in_stock[epc_k] = r
                dup_in_stock = []
                conflict_item = []
                for _, epc, qty, is_bulk, item_id in batch_entries:
                    ex_any = existing_assets.get(epc)
                    if not ex_any:
                        continue
                    ex_item_id = str(ex_any["item_id"] or "").strip()
                    if ex_item_id and item_id and ex_item_id != str(item_id).strip():
                        if epc not in conflict_item:
                            conflict_item.append(epc)
                        continue
                    ex = existing_in_stock.get(epc)
                    if not ex:
                        continue
                    if is_bulk == 0:
                        if epc not in dup_in_stock:
                            dup_in_stock.append(epc)
                if conflict_item:
                    preview = ", ".join(conflict_item[:5]) + ("..." if len(conflict_item) > 5 else "")
                    return self._send_json(200, {
                        "success": False,
                        "error": "Thẻ RFID đã gắn với mặt hàng khác, không thể nhập cho sản phẩm mới: " + preview,
                    })
                if dup_in_stock:
                    preview = ", ".join(dup_in_stock[:5]) + ("..." if len(dup_in_stock) > 5 else "")
                    return self._send_json(200, {
                        "success": False,
                        "error": "Thẻ RFID đã có trong kho, không thể nhập lại: " + preview,
                        "duplicate_epcs": dup_in_stock,
                    })
                total_units = 0
                receipt_id = str(uuid.uuid4())
                receipt_code = "PN-PDA-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
                if conn.execute("SELECT id FROM inbound_receipts WHERE UPPER(code) = ?", (receipt_code,)).fetchall():
                    receipt_code = receipt_code + "-" + receipt_id[:4].upper()
                receipt_supplier_id = str(body.get("supplier_id") or "").strip() if isinstance(body, dict) else ""
                receipt_supplier_name = str(body.get("supplier_name") or "").strip() if isinstance(body, dict) else ""
                receipt_notes = str(body.get("notes") or "").strip() if isinstance(body, dict) else ""
                receipt_lines = {}
                receipt_line_order = []
                fallback_wh_id = get_default_warehouse_id(conn)
                with conn:
                    for a, epc, qty, is_bulk, item_id in batch_entries:
                        asset_id = str(uuid.uuid4())
                        name = a.get("name") or ("Sản phẩm #" + epc)
                        b_code = (a.get("bin_code") or "").strip().upper()
                        raw_bin_id = str(a.get("bin_id") or "").strip()
                        bin_id = raw_bin_id if raw_bin_id in bin_id_set else bin_map.get(b_code)
                        if not bin_id:
                            bin_id = None
                        wh_id = resolve_valid_warehouse_id(conn, a.get("warehouse_id"), fallback_wh_id)
                        status = a.get("status") or "IN_STOCK"
                        notes = a.get("notes") or ""
                        supplier_id = a.get("supplier_id")
                        supplier_name = a.get("supplier_name") or ""
                        if not receipt_supplier_id and supplier_id:
                            receipt_supplier_id = str(supplier_id).strip()
                        if not receipt_supplier_name and supplier_name:
                            receipt_supplier_name = str(supplier_name).strip()
                        if not receipt_notes and notes:
                            receipt_notes = str(notes).strip()
                        ex = existing_in_stock.get(epc)
                        if ex and is_bulk == 1:
                            conn.execute("""
                                UPDATE assets
                                SET quantity = COALESCE(quantity, 0) + ?,
                                    is_bulk = 1,
                                    bin_id = COALESCE(?, bin_id),
                                    warehouse_id = COALESCE(?, warehouse_id),
                                    status = 'IN_STOCK',
                                    inbound_receipt_id = ?,
                                    inbound_receipt_code = ?,
                                    updated_at = ?
                                WHERE rfid_epc = ?
                            """, (qty, bin_id, wh_id, receipt_id, receipt_code, now, epc))
                        else:
                            conn.execute("""
                                INSERT INTO assets (id, code, name, item_id, warehouse_id, bin_id, serial_number, rfid_epc, quantity, is_bulk, status, notes, supplier_id, supplier_name, inbound_receipt_id, inbound_receipt_code, cost_price, created_at, updated_at)
                                VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0, ?, ?)
                                ON CONFLICT(rfid_epc) DO UPDATE SET
                                    item_id = COALESCE(excluded.item_id, assets.item_id),
                                    warehouse_id = COALESCE(excluded.warehouse_id, assets.warehouse_id),
                                    bin_id = COALESCE(excluded.bin_id, assets.bin_id),
                                    quantity = excluded.quantity,
                                    is_bulk = excluded.is_bulk,
                                    status = excluded.status,
                                    notes = excluded.notes,
                                    supplier_id = COALESCE(excluded.supplier_id, assets.supplier_id),
                                    supplier_name = COALESCE(excluded.supplier_name, assets.supplier_name),
                                    inbound_receipt_id = excluded.inbound_receipt_id,
                                    inbound_receipt_code = excluded.inbound_receipt_code,
                                    updated_at = excluded.updated_at
                            """, (asset_id, epc, name, item_id, wh_id, bin_id, epc, epc, qty, is_bulk, status, notes, supplier_id, supplier_name, receipt_id, receipt_code, now, now))
                        if item_id:
                            lkey = (str(item_id), str(bin_id or ""), b_code)
                            if lkey not in receipt_lines:
                                receipt_lines[lkey] = {
                                    "item_id": item_id,
                                    "bin_id": bin_id,
                                    "bin_code": b_code,
                                    "quantity": 0,
                                    "epcs": [],
                                }
                                receipt_line_order.append(lkey)
                            receipt_lines[lkey]["quantity"] += qty
                            if epc not in receipt_lines[lkey]["epcs"]:
                                receipt_lines[lkey]["epcs"].append(epc)
                        inserted += 1
                        total_units += qty
                    if inserted > 0:
                        final_notes = receipt_notes or "Nhập kho từ PDA"
                        conn.execute("""
                            INSERT INTO inbound_receipts (id, code, supplier_id, supplier_name, notes, total_items, created_at)
                            VALUES (?, ?, ?, ?, ?, ?, ?)
                        """, (receipt_id, receipt_code, receipt_supplier_id or None, receipt_supplier_name, final_notes, total_units, now))
                        for lkey in receipt_line_order:
                            grp = receipt_lines[lkey]
                            conn.execute("""
                                INSERT INTO inbound_receipt_items (id, receipt_id, item_id, bin_id, bin_code, quantity, epcs_json)
                                VALUES (?, ?, ?, ?, ?, ?, ?)
                            """, (str(uuid.uuid4()), receipt_id, grp["item_id"], grp["bin_id"], grp["bin_code"], grp["quantity"], json.dumps(grp["epcs"], ensure_ascii=False)))
                return self._send_json(200, {
                    "success": True,
                    "count": inserted,
                    "total_units": total_units,
                    "receipt_id": receipt_id if inserted > 0 else "",
                    "receipt_code": receipt_code if inserted > 0 else "",
                })

            elif path == "/api/v1/suppliers":
                code = (body.get("code") or "").strip().upper()
                name = (body.get("name") or "").strip()
                if not code or not name:
                    return self._send_json(400, {"error": "Mã và Tên nhà cung cấp là bắt buộc"})
                sid = str(uuid.uuid4())
                phone = (body.get("phone") or "").strip()
                address = (body.get("address") or "").strip()
                now = datetime.datetime.now().isoformat()
                with conn:
                    conn.execute("""
                        INSERT INTO suppliers (id, code, name, phone, address, created_at)
                        VALUES (?, ?, ?, ?, ?, ?)
                        ON CONFLICT(code) DO UPDATE SET
                            name = excluded.name,
                            phone = excluded.phone,
                            address = excluded.address
                    """, (sid, code, name, phone, address, now))
                return self._send_json(201, {"success": True, "id": sid, "code": code, "name": name})

            elif path == "/api/v1/customers":
                code = (body.get("code") or "").strip().upper()
                name = (body.get("name") or "").strip()
                if not code or not name:
                    return self._send_json(200, {"success": False, "error": "Vui lòng nhập Mã KH và Tên khách hàng."})
                dup = conn.execute("SELECT id FROM customers WHERE UPPER(code) = ?", (code,)).fetchall()
                if dup:
                    return self._send_json(200, {"success": False, "error": "Mã khách hàng đã tồn tại."})
                cid = str(uuid.uuid4())
                phone = (body.get("phone") or "").strip()
                address = (body.get("address") or "").strip()
                notes = (body.get("notes") or "").strip()
                now = datetime.datetime.now().isoformat()
                with conn:
                    conn.execute(
                        "INSERT INTO customers (id, code, name, phone, address, notes, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                        (cid, code, name, phone, address, notes, now)
                    )
                return self._send_json(201, {"success": True, "id": cid, "code": code, "name": name})

            elif path == "/api/v1/inbound-orders":
                code = str(body.get("code") or "").strip().upper()
                if not code:
                    code = "PO-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
                if conn.execute("SELECT id FROM inbound_orders WHERE UPPER(code) = ?", (code,)).fetchone():
                    return self._send_json(200, {"success": False, "error": f"Mã đơn PO {code} đã tồn tại."})
                supplier_id = str(body.get("supplier_id") or "").strip()
                supplier_name = str(body.get("supplier_name") or "").strip()
                notes = str(body.get("notes") or "").strip()
                raw_items = body.get("items") or body.get("lines") or []
                if not isinstance(raw_items, list) or len(raw_items) == 0:
                    return self._send_json(200, {"success": False, "error": "Đơn PO phải có ít nhất 1 dòng sản phẩm."})

                now = datetime.datetime.now().isoformat()
                all_items_rows = conn.execute("SELECT id, sku, name FROM items").fetchall()
                item_by_sku = {str(r["sku"] or "").strip().upper(): (r["id"], str(r["name"] or "")) for r in all_items_rows if r["sku"]}

                merged = {}
                order_keys = []
                for it in raw_items:
                    if not isinstance(it, dict):
                        continue
                    sku = str(it.get("sku") or "").strip()
                    if not sku:
                        continue
                    sku_key = sku.upper()
                    name = str(it.get("name") or it.get("product_name") or "").strip()
                    qty = max(1, int(it.get("required_qty") or it.get("quantity") or 1))
                    exp_epcs = [str(e or "").strip().upper() for e in (it.get("expected_epcs") or it.get("epcs") or []) if str(e or "").strip()]
                    if exp_epcs and qty < len(exp_epcs):
                        qty = len(exp_epcs)
                    if sku_key not in merged:
                        order_keys.append(sku_key)
                        merged[sku_key] = {
                            "item_id": str(it.get("item_id") or "").strip(),
                            "sku": sku,
                            "name": name,
                            "required_qty": qty,
                            "expected_epcs": list(dict.fromkeys(exp_epcs)),
                        }
                    else:
                        merged[sku_key]["required_qty"] += qty
                        if not merged[sku_key]["name"] and name:
                            merged[sku_key]["name"] = name
                        existing_e = set(merged[sku_key]["expected_epcs"])
                        for e in exp_epcs:
                            if e not in existing_e:
                                existing_e.add(e)
                                merged[sku_key]["expected_epcs"].append(e)

                if not order_keys:
                    return self._send_json(200, {"success": False, "error": "Không có dòng sản phẩm hợp lệ (thiếu mã SKU)."})

                order_id = str(uuid.uuid4())
                total_required = 0
                with conn:
                    for sku_key in order_keys:
                        entry = merged[sku_key]
                        if sku_key in item_by_sku:
                            resolved_id, resolved_name = item_by_sku[sku_key]
                            entry["item_id"] = resolved_id
                            if not entry["name"]:
                                entry["name"] = resolved_name
                        else:
                            new_item_id = str(uuid.uuid4())
                            item_name = entry["name"] or entry["sku"]
                            conn.execute(
                                "INSERT INTO items (id, sku, barcode, name, unit, retail_price, cost_price, image_url, created_at) VALUES (?, ?, ?, ?, 'Cái', 0, 0, '', ?)",
                                (new_item_id, entry["sku"], entry["sku"], item_name, now)
                            )
                            entry["item_id"] = new_item_id
                            entry["name"] = item_name
                            item_by_sku[sku_key] = (new_item_id, item_name)
                        total_required += entry["required_qty"]

                    conn.execute("""
                        INSERT INTO inbound_orders (id, code, supplier_id, supplier_name, notes, status, total_required, total_received, created_at)
                        VALUES (?, ?, ?, ?, ?, 'PENDING', ?, 0, ?)
                    """, (order_id, code, supplier_id or None, supplier_name, notes, total_required, now))
                    for sku_key in order_keys:
                        entry = merged[sku_key]
                        conn.execute("""
                            INSERT INTO inbound_order_items (id, order_id, item_id, sku, name, required_qty, received_qty, expected_epcs_json, received_epcs_json)
                            VALUES (?, ?, ?, ?, ?, ?, 0, ?, '[]')
                        """, (str(uuid.uuid4()), order_id, entry["item_id"], entry["sku"], entry["name"], entry["required_qty"], json.dumps(entry["expected_epcs"], ensure_ascii=False)))
                return self._send_json(201, {"success": True, "id": order_id, "code": code, "total_required": total_required})

            elif path.startswith("/api/v1/inbound-orders/") and path.endswith("/receive"):
                ord_id = urllib.parse.unquote(path.split("/")[4])
                ord_row = conn.execute(
                    "SELECT id, code, COALESCE(supplier_id, '') AS supplier_id, COALESCE(supplier_name, '') AS supplier_name, COALESCE(status, 'PENDING') AS status, total_required, total_received FROM inbound_orders WHERE id = ? OR UPPER(code) = ?",
                    (ord_id, ord_id.upper())
                ).fetchone()
                if not ord_row:
                    return self._send_json(200, {"success": False, "error": "Không tìm thấy đơn PO."})
                if str(ord_row["status"] or "").upper() == "COMPLETED":
                    return self._send_json(200, {"success": False, "error": "Đơn PO này đã hoàn tất nhập kho."})

                real_ord_id = ord_row["id"]
                po_code = ord_row["code"]
                supplier_id = str(body.get("supplier_id") or ord_row["supplier_id"] or "").strip()
                supplier_name = str(body.get("supplier_name") or ord_row["supplier_name"] or "").strip()
                notes = str(body.get("notes") or f"Nhập kho theo PO {po_code}").strip()
                default_wh_id = str(body.get("warehouse_id") or "").strip() or get_default_warehouse_id(conn)
                raw_lines = body.get("lines") or []

                po_items = conn.execute(
                    "SELECT id, COALESCE(item_id, '') AS item_id, sku, name, required_qty, received_qty, COALESCE(received_epcs_json, '[]') AS received_epcs_json FROM inbound_order_items WHERE order_id = ?",
                    (real_ord_id,)
                ).fetchall()
                po_by_sku = {str(r["sku"] or "").strip().upper(): dict(r) for r in po_items}
                po_by_item_id = {str(r["item_id"] or "").strip(): dict(r) for r in po_items if r["item_id"]}

                all_items_rows = conn.execute("SELECT id, sku, name FROM items").fetchall()
                item_by_sku = {str(r["sku"] or "").strip().upper(): r["id"] for r in all_items_rows if r["sku"]}
                item_label_map = {r["id"]: ((str(r["sku"] or "").strip() + " · " + str(r["name"] or "").strip()) if r["sku"] else str(r["name"] or "")) for r in all_items_rows}
                all_bins_rows = conn.execute("SELECT id, code, COALESCE(warehouse_id, '') AS warehouse_id FROM bins").fetchall()
                bin_by_code = {str(r["code"] or "").strip().upper(): r["id"] for r in all_bins_rows if r["code"]}
                bin_code_map = {r["id"]: str(r["code"] or "") for r in all_bins_rows}
                bin_wh_map = {r["id"]: str(r["warehouse_id"] or "") for r in all_bins_rows}

                prepared_lines = []
                global_epc_seen = set()
                all_epcs_list = []
                total_receipt_qty = 0
                for line in raw_lines:
                    if not isinstance(line, dict):
                        continue
                    item_id = str(line.get("item_id") or "").strip()
                    sku = str(line.get("sku") or "").strip().upper()
                    if not item_id and sku:
                        item_id = item_by_sku.get(sku, "")
                    if not item_id:
                        continue
                    bin_id = str(line.get("bin_id") or "").strip()
                    bin_code = str(line.get("bin_code") or "").strip().upper()
                    if not bin_id and bin_code:
                        bin_id = bin_by_code.get(bin_code, "")
                    if not bin_code and bin_id:
                        bin_code = bin_code_map.get(bin_id, "")
                    wh_id = str(line.get("warehouse_id") or default_wh_id or "").strip()
                    if not wh_id and bin_id:
                        wh_id = bin_wh_map.get(bin_id, "")
                    line_epcs = []
                    line_epc_entries = []
                    raw_epc_items = line.get("epc_items") or []
                    for entry in raw_epc_items:
                        if not isinstance(entry, dict):
                            continue
                        epc = str(entry.get("epc") or entry.get("rfid_epc") or "").strip().upper()
                        if not epc or epc in global_epc_seen:
                            continue
                        qty = max(1, int(entry.get("quantity") or 1))
                        is_bulk = 1 if (entry.get("is_bulk") in (True, 1, "1", "true", "TRUE") or qty > 1) else 0
                        global_epc_seen.add(epc)
                        line_epcs.append(epc)
                        line_epc_entries.append({"epc": epc, "quantity": qty, "is_bulk": is_bulk})
                        all_epcs_list.append(epc)
                    if not line_epc_entries:
                        continue
                    line_qty = sum(e["quantity"] for e in line_epc_entries)
                    total_receipt_qty += line_qty
                    prepared_lines.append({
                        "item_id": item_id,
                        "sku": sku,
                        "bin_id": bin_id,
                        "bin_code": bin_code,
                        "warehouse_id": wh_id or default_wh_id or "",
                        "epcs": line_epcs,
                        "epc_entries": line_epc_entries,
                        "total_qty": line_qty,
                    })

                if not prepared_lines or not all_epcs_list:
                    return self._send_json(200, {"success": False, "error": "Chưa có thẻ RFID nào để xác nhận nhập theo PO."})

                existing_assets_map = {}
                ph = ",".join("?" * len(all_epcs_list))
                for er in conn.execute("SELECT rfid_epc, status, COALESCE(item_id, '') AS item_id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc IN (" + ph + ")", all_epcs_list).fetchall():
                    existing_assets_map[str(er["rfid_epc"] or "").upper()] = er
                in_stock_epcs = []
                conflict_item_epcs = []
                for pl in prepared_lines:
                    pl_item_id = pl["item_id"]
                    for ent in pl["epc_entries"]:
                        epc_val = ent["epc"]
                        ex = existing_assets_map.get(epc_val)
                        if not ex:
                            continue
                        ex_item = str(ex["item_id"] or "").strip()
                        if ex_item and pl_item_id and ex_item != str(pl_item_id).strip():
                            if epc_val not in conflict_item_epcs:
                                conflict_item_epcs.append(epc_val)
                            continue
                        if str(ex["status"] or "").strip().upper() == "IN_STOCK" and ent["is_bulk"] == 0:
                            if epc_val not in in_stock_epcs:
                                in_stock_epcs.append(epc_val)
                if conflict_item_epcs:
                    preview = ", ".join(conflict_item_epcs[:5])
                    return self._send_json(200, {"success": False, "error": "Thẻ RFID đã gắn với mặt hàng khác: " + preview})
                if in_stock_epcs:
                    preview = ", ".join(in_stock_epcs[:5])
                    return self._send_json(200, {"success": False, "error": "Thẻ RFID đã có trong kho, không thể nhập lại: " + preview})

                receipt_id = str(uuid.uuid4())
                now = datetime.datetime.now().isoformat()
                receipt_code = "PN-" + po_code + "-" + datetime.datetime.now().strftime("%H%M%S")
                if conn.execute("SELECT id FROM inbound_receipts WHERE UPPER(code) = ?", (receipt_code.upper(),)).fetchone():
                    receipt_code = receipt_code + "-" + receipt_id[:4].upper()
                db_supplier_id = supplier_id or None

                with conn:
                    conn.execute("""
                        INSERT INTO inbound_receipts (id, code, supplier_id, supplier_name, notes, total_items, created_at)
                        VALUES (?, ?, ?, ?, ?, ?, ?)
                    """, (receipt_id, receipt_code, db_supplier_id, supplier_name, notes, total_receipt_qty, now))
                    for pl in prepared_lines:
                        item_id = pl["item_id"]
                        db_bin_id = pl["bin_id"] or None
                        db_wh_id = resolve_valid_warehouse_id(conn, pl["warehouse_id"], default_wh_id)
                        item_label = item_label_map.get(item_id, item_id)
                        conn.execute("""
                            INSERT INTO inbound_receipt_items (id, receipt_id, item_id, bin_id, bin_code, quantity, epcs_json)
                            VALUES (?, ?, ?, ?, ?, ?, ?)
                        """, (str(uuid.uuid4()), receipt_id, item_id, db_bin_id, pl["bin_code"], pl["total_qty"], json.dumps(pl["epcs"], ensure_ascii=False)))
                        for ent in pl["epc_entries"]:
                            epc = ent["epc"]
                            qty = ent["quantity"]
                            is_bulk = ent["is_bulk"]
                            asset_name = item_label + " #" + epc
                            ex = existing_assets_map.get(epc)
                            if ex:
                                if is_bulk == 1 and str(ex["status"] or "").strip().upper() == "IN_STOCK":
                                    conn.execute("""
                                        UPDATE assets
                                        SET item_id = ?, name = ?, warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id),
                                            bin_id = COALESCE(?, bin_id), quantity = COALESCE(quantity, 0) + ?, is_bulk = 1,
                                            status = 'IN_STOCK', notes = ?, supplier_id = COALESCE(NULLIF(?, ''), supplier_id),
                                            supplier_name = COALESCE(NULLIF(?, ''), supplier_name), inbound_receipt_id = ?,
                                            inbound_receipt_code = ?, updated_at = ?
                                        WHERE rfid_epc = ?
                                    """, (item_id, asset_name, db_wh_id, db_bin_id, qty, notes, db_supplier_id, supplier_name, receipt_id, receipt_code, now, epc))
                                else:
                                    conn.execute("""
                                        UPDATE assets
                                        SET item_id = ?, name = ?, warehouse_id = COALESCE(NULLIF(?, ''), warehouse_id),
                                            bin_id = ?, quantity = ?, is_bulk = ?, status = 'IN_STOCK', notes = ?,
                                            supplier_id = COALESCE(NULLIF(?, ''), supplier_id),
                                            supplier_name = COALESCE(NULLIF(?, ''), supplier_name), inbound_receipt_id = ?,
                                            inbound_receipt_code = ?, updated_at = ?
                                        WHERE rfid_epc = ?
                                    """, (item_id, asset_name, db_wh_id, db_bin_id, qty, is_bulk, notes, db_supplier_id, supplier_name, receipt_id, receipt_code, now, epc))
                            else:
                                conn.execute("""
                                    INSERT INTO assets (id, code, name, item_id, warehouse_id, bin_id, serial_number, rfid_epc, quantity, is_bulk, status, notes, supplier_id, supplier_name, inbound_receipt_id, inbound_receipt_code, cost_price, created_at, updated_at)
                                    VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'IN_STOCK', ?, ?, ?, ?, ?, 0, ?, ?)
                                """, (str(uuid.uuid4()), epc, asset_name, item_id, db_wh_id, db_bin_id, epc, epc, qty, is_bulk, notes, db_supplier_id, supplier_name, receipt_id, receipt_code, now, now))

                        po_line = po_by_item_id.get(item_id) or po_by_sku.get(pl["sku"])
                        if po_line:
                            try:
                                prev_epcs = json.loads(po_line.get("received_epcs_json") or "[]")
                            except Exception:
                                prev_epcs = []
                            merged_epcs = list(dict.fromkeys(prev_epcs + pl["epcs"]))
                            new_rec_qty = int(po_line["received_qty"] or 0) + pl["total_qty"]
                            po_line["received_qty"] = new_rec_qty
                            po_line["received_epcs_json"] = json.dumps(merged_epcs, ensure_ascii=False)
                            conn.execute(
                                "UPDATE inbound_order_items SET received_qty = ?, received_epcs_json = ? WHERE id = ?",
                                (new_rec_qty, po_line["received_epcs_json"], po_line["id"])
                            )

                    new_total_received = int(ord_row["total_received"] or 0) + total_receipt_qty
                    total_req = int(ord_row["total_required"] or 0)
                    new_status = "COMPLETED" if (total_req > 0 and new_total_received >= total_req) else "PROCESSING"
                    conn.execute(
                        "UPDATE inbound_orders SET total_received = ?, status = ? WHERE id = ?",
                        (new_total_received, new_status, real_ord_id)
                    )
                return self._send_json(200, {
                    "success": True,
                    "receipt_id": receipt_id,
                    "code": receipt_code,
                    "po_code": po_code,
                    "order_status": new_status,
                    "total_items": total_receipt_qty,
                    "total_received": new_total_received,
                    "total_required": total_req,
                })

            elif path == "/api/v1/inbound-receipts":
                code = str(body.get("code") or "").strip().upper()
                if not code:
                    code = "PN-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
                dup_r = conn.execute("SELECT id FROM inbound_receipts WHERE UPPER(code) = ?", (code,)).fetchall()
                if dup_r:
                    return self._send_json(200, {"success": False, "error": "Mã phiếu nhập đã tồn tại."})
                supplier_id = str(body.get("supplier_id") or "").strip()
                supplier_name = str(body.get("supplier_name") or "").strip()
                notes = str(body.get("notes") or "").strip()
                default_wh_id = str(body.get("warehouse_id") or "").strip() or get_default_warehouse_id(conn)
                raw_lines = body.get("lines") or []

                all_items_rows = conn.execute("SELECT id, sku, name FROM items").fetchall()
                item_by_sku = {str(r["sku"] or "").strip().upper(): r["id"] for r in all_items_rows if r["sku"]}
                item_label_map = {}
                for r in all_items_rows:
                    isku = str(r["sku"] or "").strip()
                    iname = str(r["name"] or "").strip()
                    item_label_map[r["id"]] = (isku + " · " + iname) if isku else iname

                all_bins_rows = conn.execute("SELECT id, code, COALESCE(warehouse_id, '') AS warehouse_id FROM bins").fetchall()
                bin_by_code = {str(r["code"] or "").strip().upper(): r["id"] for r in all_bins_rows if r["code"]}
                bin_code_map = {r["id"]: str(r["code"] or "") for r in all_bins_rows}
                bin_wh_map = {r["id"]: str(r["warehouse_id"] or "") for r in all_bins_rows}

                prepared_lines = []
                global_epc_seen = set()
                all_epcs_list = []
                total_receipt_qty = 0
                for line in raw_lines:
                    if not isinstance(line, dict):
                        continue
                    item_id = str(line.get("item_id") or "").strip()
                    sku = str(line.get("sku") or "").strip().upper()
                    if (not item_id or item_id not in item_label_map) and sku:
                        item_id = item_by_sku.get(sku, "")
                    if not item_id or item_id not in item_label_map:
                        continue
                    bin_id = str(line.get("bin_id") or "").strip()
                    if bin_id and bin_id not in bin_code_map:
                        bin_id = ""
                    bin_code = str(line.get("bin_code") or "").strip().upper()
                    if not bin_id and bin_code:
                        bin_id = bin_by_code.get(bin_code, "")
                    if not bin_code and bin_id:
                        bin_code = bin_code_map.get(bin_id, "")
                    wh_id = str(line.get("warehouse_id") or default_wh_id or "").strip()
                    if not wh_id and bin_id:
                        wh_id = bin_wh_map.get(bin_id, "")
                    line_epcs = []
                    line_epc_entries = []
                    raw_epc_items = line.get("epc_items") or []
                    if isinstance(raw_epc_items, list) and len(raw_epc_items) > 0:
                        for entry in raw_epc_items:
                            if not isinstance(entry, dict):
                                continue
                            epc = str(entry.get("epc") or entry.get("rfid_epc") or "").strip().upper()
                            if not epc or epc in global_epc_seen:
                                continue
                            qty = max(1, int(entry.get("quantity") or 1))
                            is_bulk = 1 if (entry.get("is_bulk") in (True, 1, "1", "true", "TRUE") or qty > 1) else 0
                            global_epc_seen.add(epc)
                            line_epcs.append(epc)
                            line_epc_entries.append({"epc": epc, "quantity": qty, "is_bulk": is_bulk})
                            all_epcs_list.append(epc)
                    else:
                        for raw_epc in (line.get("epcs") or []):
                            epc = str(raw_epc or "").strip().upper()
                            if epc and epc not in global_epc_seen:
                                global_epc_seen.add(epc)
                                line_epcs.append(epc)
                                line_epc_entries.append({"epc": epc, "quantity": 1, "is_bulk": 0})
                                all_epcs_list.append(epc)
                    if not line_epc_entries:
                        continue
                    line_qty = sum(e["quantity"] for e in line_epc_entries)
                    total_receipt_qty += line_qty
                    prepared_lines.append({
                        "item_id": item_id,
                        "bin_id": bin_id,
                        "bin_code": bin_code,
                        "warehouse_id": wh_id,
                        "epcs": line_epcs,
                        "epc_entries": line_epc_entries,
                        "total_qty": line_qty,
                    })

                if not prepared_lines or not all_epcs_list:
                    return self._send_json(200, {"success": False, "error": "Vui lòng thêm ít nhất một dòng sản phẩm và quét thẻ RFID."})

                receipt_id = str(uuid.uuid4())
                now = datetime.datetime.now().isoformat()
                asset_note = notes if notes else ("Phiếu nhập " + code + ((" · " + supplier_name) if supplier_name else ""))
                db_supplier_id = supplier_id or None

                existing_assets_map = {}
                if all_epcs_list:
                    ph = ",".join("?" * len(all_epcs_list))
                    for er in conn.execute("SELECT rfid_epc, status, COALESCE(item_id, '') AS item_id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc IN (" + ph + ")", all_epcs_list).fetchall():
                        epc_val = str(er["rfid_epc"] or "").upper()
                        existing_assets_map[epc_val] = er
                in_stock_epcs = []
                conflict_item_epcs = []
                for pl in prepared_lines:
                    pl_item_id = pl["item_id"]
                    for ent in pl["epc_entries"]:
                        epc_val = ent["epc"]
                        ex = existing_assets_map.get(epc_val)
                        if not ex:
                            continue
                        ex_item = str(ex["item_id"] or "").strip()
                        if ex_item and pl_item_id and ex_item != str(pl_item_id).strip():
                            if epc_val not in conflict_item_epcs:
                                conflict_item_epcs.append(epc_val)
                            continue
                        if str(ex["status"] or "").strip().upper() != "IN_STOCK":
                            continue
                        if ent["is_bulk"] == 0:
                            if epc_val not in in_stock_epcs:
                                in_stock_epcs.append(epc_val)
                if conflict_item_epcs:
                    preview = ", ".join(conflict_item_epcs[:5]) + ("..." if len(conflict_item_epcs) > 5 else "")
                    return self._send_json(200, {
                        "success": False,
                        "error": "Thẻ RFID đã gắn với mặt hàng khác, không thể nhập cho sản phẩm mới: " + preview,
                    })
                if in_stock_epcs:
                    preview = ", ".join(in_stock_epcs[:5]) + ("..." if len(in_stock_epcs) > 5 else "")
                    return self._send_json(200, {
                        "success": False,
                        "error": "Thẻ RFID đã có trong kho, không thể nhập lại: " + preview,
                        "duplicate_epcs": in_stock_epcs,
                    })

                with conn:
                    conn.execute("""
                        INSERT INTO inbound_receipts (id, code, supplier_id, supplier_name, notes, total_items, created_at)
                        VALUES (?, ?, ?, ?, ?, ?, ?)
                    """, (receipt_id, code, db_supplier_id, supplier_name, notes, total_receipt_qty, now))
                    for pl in prepared_lines:
                        item_id = pl["item_id"]
                        db_bin_id = pl["bin_id"] or None
                        db_wh_id = resolve_valid_warehouse_id(conn, pl["warehouse_id"], default_wh_id)
                        item_label = item_label_map.get(item_id, item_id)
                        conn.execute("""
                            INSERT INTO inbound_receipt_items (id, receipt_id, item_id, bin_id, bin_code, quantity, epcs_json)
                            VALUES (?, ?, ?, ?, ?, ?, ?)
                        """, (str(uuid.uuid4()), receipt_id, item_id, db_bin_id, pl["bin_code"], pl["total_qty"], json.dumps(pl["epcs"], ensure_ascii=False)))
                        for ent in pl["epc_entries"]:
                            epc = ent["epc"]
                            qty = ent["quantity"]
                            is_bulk = ent["is_bulk"]
                            asset_name = item_label + " #" + epc
                            ex = existing_assets_map.get(epc)
                            if ex:
                                if is_bulk == 1 and str(ex["status"] or "").strip().upper() == "IN_STOCK":
                                    conn.execute("""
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
                                    """, (item_id, asset_name, db_wh_id, db_bin_id, qty, asset_note, db_supplier_id, supplier_name, receipt_id, code, now, epc))
                                else:
                                    conn.execute("""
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
                                    """, (item_id, asset_name, db_wh_id, db_bin_id, qty, is_bulk, asset_note, db_supplier_id, supplier_name, receipt_id, code, now, epc))
                            else:
                                conn.execute("""
                                    INSERT INTO assets (id, code, name, item_id, warehouse_id, bin_id, serial_number, rfid_epc, quantity, is_bulk, status, notes, supplier_id, supplier_name, inbound_receipt_id, inbound_receipt_code, cost_price, created_at, updated_at)
                                    VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'IN_STOCK', ?, ?, ?, ?, ?, 0, ?, ?)
                                """, (str(uuid.uuid4()), epc, asset_name, item_id, db_wh_id, db_bin_id, epc, epc, qty, is_bulk, asset_note, db_supplier_id, supplier_name, receipt_id, code, now, now))
                return self._send_json(201, {"success": True, "id": receipt_id, "code": code, "total_items": total_receipt_qty})

            elif path == "/api/v1/coupons":
                norm, err = parse_and_validate_coupon_input(body)
                if norm is None:
                    return self._send_json(200, {"success": False, "error": err})
                dup = conn.execute("SELECT id FROM coupons WHERE UPPER(code) = ?", (norm["code"],)).fetchall()
                if dup:
                    return self._send_json(200, {"success": False, "error": "Mã coupon đã tồn tại."})
                cid = str(uuid.uuid4())
                now = datetime.datetime.now().isoformat()
                with conn:
                    conn.execute("""
                        INSERT INTO coupons (id, code, discount_type, discount_value, min_order_amount, max_discount_amount,
                                             expires_at, usage_limit, used_count, is_active, apply_scope, target_skus, target_receipts, target_customers, created_at)
                        VALUES (?, ?, ?, ?, ?, ?, ?, ?, 0, ?, ?, ?, ?, ?, ?)
                    """, (
                        cid,
                        norm["code"],
                        norm["discount_type"],
                        norm["discount_value"],
                        norm["min_order_amount"],
                        norm["max_discount_amount"],
                        norm["expires_at"],
                        norm["usage_limit"],
                        norm["is_active"],
                        norm["apply_scope"],
                        norm["target_skus"],
                        norm["target_receipts"],
                        norm["target_customers"],
                        now,
                    ))
                return self._send_json(201, {"success": True, "id": cid, "code": norm["code"]})

            elif path == "/api/v1/coupons/validate":
                code = str(body.get("code") or "").strip().upper()
                if not code:
                    return self._send_json(200, {"valid": False, "error": "Vui lòng nhập mã coupon."})
                cust_id = str(body.get("customer_id") or "").strip()
                cust_code = str(body.get("customer_code") or "").strip()
                if cust_id:
                    crow_cust = conn.execute("SELECT id, code FROM customers WHERE id = ? OR UPPER(code) = UPPER(?)", (cust_id, cust_id)).fetchone()
                    if crow_cust:
                        cust_id = crow_cust["id"] or cust_id
                        if not cust_code:
                            cust_code = crow_cust["code"] or ""
                c = conn.cursor()
                c.execute("""
                    SELECT id, code, discount_type, discount_value, min_order_amount, max_discount_amount,
                           COALESCE(expires_at, '') AS expires_at, usage_limit, used_count, is_active,
                           COALESCE(apply_scope, 'ALL') AS apply_scope, COALESCE(target_skus, '[]') AS target_skus,
                           COALESCE(target_receipts, '[]') AS target_receipts,
                           COALESCE(target_customers, '[]') AS target_customers
                    FROM coupons WHERE UPPER(code) = ?
                """, (code,))
                row = c.fetchone()
                coupon_dict = dict(row) if row else None
                cart_items = body.get("items") or []
                epc_receipts, sku_fallback_counts = build_receipt_context_for_coupon(conn, coupon_dict, cart_items)
                return self._send_json(200, evaluate_coupon(coupon_dict, cart_items, None, epc_receipts, sku_fallback_counts, cust_id, cust_code))

            elif path == "/api/v1/coupons/best":
                cust_id = str(body.get("customer_id") or "").strip()
                cust_code = str(body.get("customer_code") or "").strip()
                if cust_id:
                    crow_cust = conn.execute("SELECT id, code FROM customers WHERE id = ? OR UPPER(code) = UPPER(?)", (cust_id, cust_id)).fetchone()
                    if crow_cust:
                        cust_id = crow_cust["id"] or cust_id
                        if not cust_code:
                            cust_code = crow_cust["code"] or ""
                cart_items = body.get("items") or []
                rows = conn.execute("""
                    SELECT id, code, discount_type, discount_value, min_order_amount, max_discount_amount,
                           COALESCE(expires_at, '') AS expires_at, usage_limit, used_count, is_active,
                           COALESCE(apply_scope, 'ALL') AS apply_scope, COALESCE(target_skus, '[]') AS target_skus,
                           COALESCE(target_receipts, '[]') AS target_receipts,
                           COALESCE(target_customers, '[]') AS target_customers
                    FROM coupons WHERE is_active = 1
                """).fetchall()
                best_res = None
                best_disc = 0.0
                best_code = ""
                for row in rows:
                    cdict = dict(row)
                    epc_receipts, sku_fallback_counts = build_receipt_context_for_coupon(conn, cdict, cart_items)
                    ev = evaluate_coupon(cdict, cart_items, None, epc_receipts, sku_fallback_counts, cust_id, cust_code)
                    if not ev or not ev.get("valid"):
                        continue
                    disc = float(ev.get("discount_amount") or 0.0)
                    ccode = str(ev.get("code") or cdict.get("code") or "")
                    if disc > best_disc or (disc > 0.0 and abs(disc - best_disc) < 0.001 and ccode.upper() < best_code.upper()):
                        best_disc = disc
                        best_code = ccode
                        best_res = ev
                if best_res is not None and best_disc > 0.0:
                    best_res["found"] = True
                    return self._send_json(200, best_res)
                return self._send_json(200, {"found": False})

            elif path == "/api/v1/goods-deliveries":
                code = (body.get("code") or "").strip()
                customer_id = (body.get("customer_id") or "").strip()
                customer = (body.get("customer") or "").strip()
                if not customer and customer_id:
                    crow = conn.execute("SELECT name FROM customers WHERE id = ?", (customer_id,)).fetchone()
                    if crow:
                        customer = crow["name"] or ""
                if not customer:
                    customer = "Điều chuyển nội bộ"
                reason = (body.get("reason") or "Xuất điều chuyển").strip() or "Xuất điều chuyển"
                if not code:
                    code = "PX-" + datetime.datetime.now().strftime("%Y%m%d%H%M%S")
                if conn.execute("SELECT 1 FROM goods_deliveries WHERE UPPER(code) = UPPER(?) LIMIT 1", (code,)).fetchone():
                    return self._send_json(200, {"success": False, "error": f"Mã phiếu xuất {code} đã tồn tại."})

                ordered_item_ids = []
                merged_qty_by_item = {}
                item_id = (body.get("item_id") or "").strip()
                quantity = int(body.get("quantity", 1) or 1)
                if item_id:
                    ordered_item_ids.append(item_id)
                    merged_qty_by_item[item_id] = max(1, quantity)

                items_list = body.get("items", []) or []
                for it in items_list:
                    if not isinstance(it, dict):
                        continue
                    it_id = str(it.get("item_id") or "").strip()
                    it_qty = int(it.get("quantity", 0) or 0)
                    if it_id and it_qty > 0:
                        if it_id not in merged_qty_by_item:
                            ordered_item_ids.append(it_id)
                            merged_qty_by_item[it_id] = it_qty
                        else:
                            merged_qty_by_item[it_id] += it_qty

                raw_mode = str(body.get("delivery_mode") or "").strip().upper()
                if raw_mode in ("VERIFY", "COUNT"):
                    delivery_mode = raw_mode
                else:
                    delivery_mode = "VERIFY" if ordered_item_ids else "COUNT"

                if delivery_mode == "VERIFY" and not ordered_item_ids:
                    return self._send_json(200, {"success": False, "error": "Phiếu đối chiếu cần chọn ít nhất 1 sản phẩm và số lượng."})

                gdn_id = str(uuid.uuid4())
                now = datetime.datetime.now().isoformat()
                with conn:
                    conn.execute(
                        "INSERT INTO goods_deliveries (id, code, customer_id, customer, reason, delivery_mode, status, created_at) VALUES (?, ?, ?, ?, ?, ?, 'PENDING', ?)",
                        (gdn_id, code, customer_id or None, customer, reason, delivery_mode, now)
                    )
                    if delivery_mode == "VERIFY":
                        for target_id in ordered_item_ids:
                            conn.execute(
                                "INSERT INTO goods_delivery_items (id, gdn_id, item_id, quantity, picked_quantity) VALUES (?, ?, ?, ?, 0)",
                                (str(uuid.uuid4()), gdn_id, target_id, merged_qty_by_item[target_id])
                            )
                return self._send_json(201, {"success": True, "id": gdn_id, "code": code, "delivery_mode": delivery_mode})

            elif path.startswith("/api/v1/goods-deliveries/") and path.endswith("/dispatch"):
                parts = path.split("/")
                gdn_id = parts[4]
                gdn_row = conn.execute(
                    "SELECT status, COALESCE(NULLIF(UPPER(delivery_mode), ''), 'COUNT') AS delivery_mode FROM goods_deliveries WHERE id = ?",
                    (gdn_id,)
                ).fetchone()
                if not gdn_row:
                    return self._send_json(200, {"success": False, "error": "Không tìm thấy phiếu điều chuyển."})
                if str(gdn_row["status"] or "").upper() == "COMPLETED":
                    return self._send_json(200, {"success": False, "error": "Phiếu điều chuyển này đã hoàn tất xuất kho."})
                delivery_mode = str(gdn_row["delivery_mode"] or "COUNT").upper()

                raw_items = body.get("scannedItems", []) or []
                raw_epcs = body.get("scannedEpcs", []) or []
                clean_epcs = []
                requested_qty_by_epc = {}
                seen = set()
                for si in raw_items:
                    if not isinstance(si, dict):
                        continue
                    ce = str(si.get("epc") or si.get("rfid_epc") or "").strip().upper()
                    if not ce:
                        continue
                    rq = int(si.get("quantity") or 0)
                    if ce not in seen:
                        seen.add(ce)
                        clean_epcs.append(ce)
                        if rq > 0:
                            requested_qty_by_epc[ce] = rq
                    elif rq > 0:
                        requested_qty_by_epc[ce] = requested_qty_by_epc.get(ce, 0) + rq
                for e in raw_epcs:
                    ce = str(e or "").strip().upper()
                    if ce and ce not in seen:
                        seen.add(ce)
                        clean_epcs.append(ce)
                if not clean_epcs:
                    return self._send_json(200, {"success": False, "error": "Chưa có thẻ RFID nào để xác nhận xuất kho."})
                now = datetime.datetime.now().isoformat()
                dispatched_count = 0
                conn.isolation_level = None
                try:
                    conn.execute("BEGIN IMMEDIATE")
                    expected_rows = conn.execute("""
                        SELECT gdi.item_id, gdi.quantity, gdi.picked_quantity, COALESCE(gdi.epcs_json, '[]') AS epcs_json, COALESCE(i.sku, '') AS sku, COALESCE(i.name, '') AS name
                        FROM goods_delivery_items gdi
                        LEFT JOIN items i ON gdi.item_id = i.id
                        WHERE gdi.gdn_id = ?
                    """, (gdn_id,)).fetchall()
                    existing_epcs_by_item = {}
                    for er in expected_rows:
                        ex_id = str(er["item_id"] or "")
                        if not ex_id:
                            continue
                        cur_list = existing_epcs_by_item.setdefault(ex_id, [])
                        try:
                            raw_list = json.loads(er["epcs_json"] or "[]")
                            if isinstance(raw_list, list):
                                for rv in raw_list:
                                    sv = str(rv or "").strip().upper()
                                    if sv and sv not in cur_list:
                                        cur_list.append(sv)
                        except Exception:
                            pass
                    ph = ",".join("?" * len(clean_epcs))
                    asset_rows = conn.execute(
                        "SELECT id, rfid_epc, status, COALESCE(item_id, '') AS item_id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc IN (" + ph + ")",
                        clean_epcs
                    ).fetchall()
                    asset_by_epc = {str(ar["rfid_epc"] or "").upper(): ar for ar in asset_rows}

                    if delivery_mode == "VERIFY":
                        if not expected_rows:
                            conn.execute("ROLLBACK")
                            return self._send_json(200, {"success": False, "error": "Phiếu đối chiếu chưa có sản phẩm định mức."})
                        expected_need = {}
                        expected_order = []
                        expected_label = {}
                        for er in expected_rows:
                            ex_id = str(er["item_id"] or "")
                            if not ex_id:
                                continue
                            need = max(0, int(er["quantity"] or 1) - int(er["picked_quantity"] or 0))
                            if ex_id not in expected_need:
                                expected_need[ex_id] = need
                                expected_order.append(ex_id)
                                sku = str(er["sku"] or "")
                                nm = str(er["name"] or "")
                                expected_label[ex_id] = (sku + " - " + nm) if sku else nm
                            else:
                                expected_need[ex_id] += need

                        scanned_counts = {}
                        scanned_epcs_by_item = {}
                        deductions = []
                        for epc in clean_epcs:
                            ar = asset_by_epc.get(epc)
                            if not ar:
                                conn.execute("ROLLBACK")
                                return self._send_json(200, {"success": False, "error": f"Thẻ {epc} chưa có trong kho."})
                            if str(ar["status"] or "").upper() != "IN_STOCK":
                                conn.execute("ROLLBACK")
                                return self._send_json(200, {"success": False, "error": f"Thẻ {epc} không còn ở trạng thái tồn kho."})
                            it_id = str(ar["item_id"] or "")
                            if not it_id or it_id not in expected_need:
                                conn.execute("ROLLBACK")
                                return self._send_json(200, {"success": False, "error": f"Thẻ {epc} thuộc sản phẩm không nằm trong phiếu đối chiếu."})
                            avail = max(0, int(ar["quantity"] or 0))
                            is_bulk = int(ar["is_bulk"] or 0)
                            take_qty = requested_qty_by_epc.get(epc)
                            if take_qty is None:
                                take_qty = avail if is_bulk == 1 else 1
                            if take_qty <= 0 or take_qty > avail:
                                conn.execute("ROLLBACK")
                                return self._send_json(200, {"success": False, "error": f"Thẻ {epc} chỉ còn {avail} sản phẩm trong kho (yêu cầu xuất {take_qty})."})
                            scanned_counts[it_id] = scanned_counts.get(it_id, 0) + take_qty
                            scanned_epcs_by_item.setdefault(it_id, []).append(epc)
                            deductions.append((ar["id"], is_bulk, avail, take_qty))

                        for ex_id in expected_order:
                            need = expected_need[ex_id]
                            got = scanned_counts.get(ex_id, 0)
                            lbl = expected_label.get(ex_id, ex_id)
                            if got < need:
                                conn.execute("ROLLBACK")
                                return self._send_json(200, {"success": False, "error": f"Chưa đủ số lượng đối chiếu cho {lbl} ({got}/{need})."})
                            if got > need:
                                conn.execute("ROLLBACK")
                                return self._send_json(200, {"success": False, "error": f"Quét thừa số lượng cho {lbl} ({got}/{need})."})

                        for aid, is_bulk, avail, take_qty in deductions:
                            if is_bulk == 1 and avail - take_qty > 0:
                                conn.execute("UPDATE assets SET quantity = quantity - ?, updated_at = ? WHERE id = ? AND status = 'IN_STOCK'", (take_qty, now, aid))
                            else:
                                conn.execute("UPDATE assets SET quantity = 0, status = 'DISPATCHED', updated_at = ? WHERE id = ? AND status = 'IN_STOCK'", (now, aid))
                            dispatched_count += take_qty
                        for ex_id in expected_order:
                            got = scanned_counts.get(ex_id, 0)
                            merged = list(existing_epcs_by_item.get(ex_id, []))
                            for ep in scanned_epcs_by_item.get(ex_id, []):
                                if ep not in merged:
                                    merged.append(ep)
                            conn.execute("UPDATE goods_delivery_items SET picked_quantity = picked_quantity + ?, epcs_json = ? WHERE gdn_id = ? AND item_id = ?", (got, json.dumps(merged), gdn_id, ex_id))
                    else:
                        item_counts = {}
                        scanned_epcs_by_item = {}
                        deductions = []
                        for epc in clean_epcs:
                            ar = asset_by_epc.get(epc)
                            if not ar or str(ar["status"] or "").upper() != "IN_STOCK":
                                continue
                            avail = max(0, int(ar["quantity"] or 0))
                            is_bulk = int(ar["is_bulk"] or 0)
                            take_qty = requested_qty_by_epc.get(epc)
                            if take_qty is None:
                                take_qty = avail if is_bulk == 1 else 1
                            if take_qty <= 0 or take_qty > avail:
                                conn.execute("ROLLBACK")
                                return self._send_json(200, {"success": False, "error": f"Thẻ {epc} chỉ còn {avail} sản phẩm trong kho (yêu cầu xuất {take_qty})."})
                            deductions.append((ar["id"], is_bulk, avail, take_qty, str(ar["item_id"] or ""), epc))
                        for aid, is_bulk, avail, take_qty, it_id, epc in deductions:
                            if is_bulk == 1 and avail - take_qty > 0:
                                conn.execute("UPDATE assets SET quantity = quantity - ?, updated_at = ? WHERE id = ? AND status = 'IN_STOCK'", (take_qty, now, aid))
                            else:
                                conn.execute("UPDATE assets SET quantity = 0, status = 'DISPATCHED', updated_at = ? WHERE id = ? AND status = 'IN_STOCK'", (now, aid))
                            if it_id:
                                item_counts[it_id] = item_counts.get(it_id, 0) + take_qty
                                scanned_epcs_by_item.setdefault(it_id, []).append(epc)
                            dispatched_count += take_qty
                        if dispatched_count <= 0:
                            conn.execute("ROLLBACK")
                            return self._send_json(200, {"success": False, "error": "Không có thẻ RFID hợp lệ đang tồn kho để xuất."})
                        for it_id, qty in item_counts.items():
                            new_epcs = scanned_epcs_by_item.get(it_id, [])
                            if it_id in existing_epcs_by_item:
                                merged = list(existing_epcs_by_item[it_id])
                                for ep in new_epcs:
                                    if ep not in merged:
                                        merged.append(ep)
                                conn.execute("UPDATE goods_delivery_items SET picked_quantity = picked_quantity + ?, epcs_json = ? WHERE gdn_id = ? AND item_id = ?", (qty, json.dumps(merged), gdn_id, it_id))
                            else:
                                conn.execute(
                                    "INSERT INTO goods_delivery_items (id, gdn_id, item_id, quantity, picked_quantity, epcs_json) VALUES (?, ?, ?, ?, ?, ?)",
                                    (str(uuid.uuid4()), gdn_id, it_id, qty, qty, json.dumps(new_epcs))
                                )
                    if dispatched_count <= 0:
                        conn.execute("ROLLBACK")
                        return self._send_json(200, {"success": False, "error": "Không có thẻ RFID nào được xuất."})
                    conn.execute("UPDATE goods_deliveries SET status = 'COMPLETED' WHERE id = ?", (gdn_id,))
                    conn.execute("COMMIT")
                except Exception:
                    try:
                        conn.execute("ROLLBACK")
                    except Exception:
                        pass
                    raise
                return self._send_json(200, {"success": True, "dispatched_epcs": dispatched_count})

            elif path == "/api/v1/pos/checkout":
                items = body.get("items", []) or []
                body_total = float(body.get("total_amount", 0) or 0)
                account_id = str(body.get("account_id") or "").strip()
                salesperson_name = str(body.get("salesperson_name") or "").strip()
                customer_id = str(body.get("customer_id") or "").strip()
                customer_name = str(body.get("customer_name") or "").strip()
                coupon_code = str(body.get("coupon_code") or "").strip().upper()
                now = datetime.datetime.now().isoformat()
                order_id = str(uuid.uuid4())
                order_code = "POS-" + datetime.datetime.now().strftime("%Y%m%d%H%M%S") + "-" + order_id[:4].upper()
                total_items = 0
                subtotal = 0.0
                for it in items:
                    if not isinstance(it, dict):
                        continue
                    q = max(0, int(it.get("quantity", it.get("qty", 1)) or 0))
                    p = max(0.0, float(it.get("unit_price", it.get("price", 0)) or 0))
                    subtotal += q * p
                if subtotal <= 0 and body_total > 0:
                    subtotal = body_total

                discount_amount = 0.0
                vat_percent = max(0.0, min(100.0, float(body.get("vat_percent") or 0)))
                vat_amount = 0.0
                total_amount = subtotal
                applied_coupon_id = None
                applied_coupon_code = ""
                applied_receipt_targets = set()
                applied_receipt_skus = set()

                conn.isolation_level = None
                try:
                    conn.execute("BEGIN IMMEDIATE")
                    if account_id:
                        arow = conn.execute("SELECT full_name FROM accounts WHERE id = ?", (account_id,)).fetchone()
                        if arow:
                            if str(arow["full_name"] or "").strip():
                                salesperson_name = str(arow["full_name"]).strip()
                        else:
                            account_id = ""
                    customer_code = str(body.get("customer_code") or "").strip()
                    if customer_id:
                        crow = conn.execute("SELECT id, code, name FROM customers WHERE id = ? OR UPPER(code) = UPPER(?)", (customer_id, customer_id)).fetchone()
                        if crow:
                            customer_id = crow["id"] or customer_id
                            if not customer_code:
                                customer_code = crow["code"] or ""
                            if not customer_name:
                                customer_name = crow["name"] or ""
                    if not customer_name:
                        customer_name = "Khách lẻ"

                    if coupon_code:
                        crow = conn.execute("""
                            SELECT id, code, discount_type, discount_value, min_order_amount, max_discount_amount,
                                   COALESCE(expires_at, '') AS expires_at, usage_limit, used_count, is_active,
                                   COALESCE(apply_scope, 'ALL') AS apply_scope, COALESCE(target_skus, '[]') AS target_skus,
                                   COALESCE(target_receipts, '[]') AS target_receipts,
                                   COALESCE(target_customers, '[]') AS target_customers
                            FROM coupons WHERE UPPER(code) = ?
                        """, (coupon_code,)).fetchone()
                        cdict = dict(crow) if crow else None
                        epc_receipts, sku_fallback_counts = build_receipt_context_for_coupon(conn, cdict, items)
                        eval_res = evaluate_coupon(cdict, items, None, epc_receipts, sku_fallback_counts, customer_id, customer_code)
                        if not eval_res.get("valid"):
                            conn.execute("ROLLBACK")
                            return self._send_json(200, {"success": False, "error": eval_res.get("error") or "Mã coupon không hợp lệ."})
                        applied_coupon_id = crow["id"]
                        applied_coupon_code = crow["code"]
                        discount_amount = float(eval_res.get("discount_amount") or 0)
                        total_amount = float(eval_res.get("final_amount") if eval_res.get("final_amount") is not None else max(0.0, subtotal - discount_amount))
                        if str(crow["apply_scope"] or "ALL").strip().upper() == "RECEIPTS":
                            applied_receipt_targets = {r.upper() for r in parse_target_skus(crow["target_receipts"])}
                            applied_receipt_skus = {s.upper() for s in parse_target_skus(crow["target_skus"])}

                    for it in items:
                        if not isinstance(it, dict):
                            continue
                        qty = int(it.get("quantity", it.get("qty", 1)) or 1)
                        total_items += qty
                        sku = it.get("sku", "")
                        sold_by_epc = 0
                        for raw_epc in (it.get("epcs") or []):
                            if sold_by_epc >= qty:
                                break
                            epc = str(raw_epc or "").strip().upper()
                            if not epc:
                                continue
                            ex = conn.execute("SELECT id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk FROM assets WHERE rfid_epc = ? AND status = 'IN_STOCK'", (epc,)).fetchone()
                            if ex:
                                avail = max(1, int(ex["quantity"] or 1))
                                is_bulk = int(ex["is_bulk"] or 0)
                                take = min(qty - sold_by_epc, avail) if is_bulk == 1 else 1
                                if is_bulk == 1 and avail - take > 0:
                                    conn.execute("UPDATE assets SET quantity = quantity - ?, updated_at = ? WHERE id = ?", (take, now, ex["id"]))
                                else:
                                    conn.execute("UPDATE assets SET quantity = 0, status = 'SOLD', updated_at = ? WHERE id = ?", (now, ex["id"]))
                                sold_by_epc += take
                        rem = qty - sold_by_epc
                        if rem > 0:
                            asset_rows = conn.execute(
                                "SELECT id, COALESCE(quantity, 1) AS quantity, COALESCE(is_bulk, 0) AS is_bulk, COALESCE(inbound_receipt_id, '') AS inbound_receipt_id, COALESCE(inbound_receipt_code, '') AS inbound_receipt_code FROM assets WHERE status = 'IN_STOCK' AND item_id IN (SELECT id FROM items WHERE sku = ?) ORDER BY created_at ASC",
                                (sku,)
                            ).fetchall()
                            ordered_rows = list(asset_rows)
                            if applied_receipt_targets and (not applied_receipt_skus or str(sku or "").strip().upper() in applied_receipt_skus):
                                ordered_rows.sort(
                                    key=lambda ar: 0 if (str(ar["inbound_receipt_id"] or "").upper() in applied_receipt_targets or str(ar["inbound_receipt_code"] or "").upper() in applied_receipt_targets) else 1
                                )
                            for row in ordered_rows:
                                if rem <= 0:
                                    break
                                avail = max(1, int(row["quantity"] or 1))
                                is_bulk = int(row["is_bulk"] or 0)
                                take = min(rem, avail) if is_bulk == 1 else 1
                                if is_bulk == 1 and avail - take > 0:
                                    conn.execute("UPDATE assets SET quantity = quantity - ?, updated_at = ? WHERE id = ?", (take, now, row["id"]))
                                else:
                                    conn.execute("UPDATE assets SET quantity = 0, status = 'SOLD', updated_at = ? WHERE id = ?", (now, row["id"]))
                                rem -= take

                    if applied_coupon_id:
                        upd = conn.execute("UPDATE coupons SET used_count = used_count + 1 WHERE id = ? AND (usage_limit <= 0 OR used_count < usage_limit)", (applied_coupon_id,))
                        if upd.rowcount == 0:
                            conn.execute("ROLLBACK")
                            return self._send_json(200, {"success": False, "error": "Mã coupon đã hết lượt sử dụng."})

                    after_discount = max(0.0, subtotal - discount_amount)
                    vat_amount = float(int(after_discount * (vat_percent / 100.0) + 0.5)) if vat_percent > 0.0 else 0.0
                    total_amount = after_discount + vat_amount
                    conn.execute("""
                        INSERT INTO sales_orders (id, code, account_id, salesperson_name, customer_id, customer_name, coupon_code, discount_amount, vat_percent, vat_amount, subtotal_amount, total_amount, total_items, payment_method, created_at, items_json)
                        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'CASH', ?, ?)
                    """, (order_id, order_code, account_id or None, salesperson_name, customer_id or None, customer_name, applied_coupon_code or None, discount_amount, vat_percent, vat_amount, subtotal, total_amount, total_items, now, json.dumps(items, ensure_ascii=False)))
                    conn.execute("COMMIT")
                except Exception:
                    try:
                        conn.execute("ROLLBACK")
                    except Exception:
                        pass
                    raise
                return self._send_json(200, {
                    "success": True,
                    "id": order_id,
                    "order_code": order_code,
                    "account_id": account_id,
                    "salesperson_name": salesperson_name,
                    "customer_name": customer_name,
                    "coupon_code": applied_coupon_code,
                    "subtotal_amount": subtotal,
                    "discount_amount": discount_amount,
                    "vat_percent": vat_percent,
                    "vat_amount": vat_amount,
                    "total_amount": total_amount,
                    "total_items": total_items,
                    "created_at": now,
                })

            elif path == "/api/v1/pos/return":
                now = datetime.datetime.now().isoformat()
                reason = str(body.get("reason") or "").strip() or "Khách trả hàng"
                account_id = str(body.get("account_id") or "").strip()
                salesperson_name = str(body.get("salesperson_name") or "").strip()
                items_arr = body.get("items") or []
                total_returned = 0
                total_return_amt = 0.0
                return_summary = []
                return_id = str(uuid.uuid4())
                return_code = "TH-" + datetime.datetime.now().strftime("%Y%m%d%H%M%S") + "-" + return_id[:4].upper()

                conn.isolation_level = None
                try:
                    conn.execute("BEGIN IMMEDIATE")
                    if account_id and not salesperson_name:
                        arow = conn.execute("SELECT full_name FROM accounts WHERE id = ?", (account_id,)).fetchone()
                        if arow and str(arow["full_name"] or "").strip():
                            salesperson_name = str(arow["full_name"]).strip()
                    orders = [dict(r) for r in conn.execute("SELECT id, total_amount, total_items, COALESCE(items_json, '[]') AS items_json FROM sales_orders ORDER BY created_at DESC").fetchall()]
                    for it in items_arr:
                        if not isinstance(it, dict):
                            continue
                        qty = max(1, int(it.get("quantity", it.get("qty", 1)) or 1))
                        sku = str(it.get("sku") or "")
                        item_name = str(it.get("name") or sku)
                        unit_price = float(it.get("unit_price", it.get("price", 0)) or 0)
                        rem_deduct = qty
                        actual_deducted = 0
                        actual_amt_deducted = 0.0
                        for ord_row in orders:
                            if rem_deduct <= 0:
                                break
                            if int(ord_row.get("total_items") or 0) <= 0:
                                continue
                            try:
                                ord_items = json.loads(ord_row.get("items_json") or "[]")
                            except Exception:
                                ord_items = None
                            if not isinstance(ord_items, list) or not ord_items:
                                continue
                            modified = False
                            updated_list = []
                            deducted_in_ord = 0
                            deducted_amt_in_ord = 0.0
                            for oi in ord_items:
                                if not isinstance(oi, dict):
                                    continue
                                oi_sku = str(oi.get("sku") or "")
                                oi_qty = max(0, int(oi.get("quantity", oi.get("qty", 1)) or 0))
                                oi_price = float(oi.get("unit_price", oi.get("price", unit_price)) or unit_price)
                                if rem_deduct > 0 and oi_sku.lower() == sku.lower() and oi_qty > 0:
                                    take = min(rem_deduct, oi_qty)
                                    oi_qty -= take
                                    rem_deduct -= take
                                    deducted_in_ord += take
                                    actual_deducted += take
                                    deducted_amt_in_ord += take * oi_price
                                    modified = True
                                if oi_qty > 0:
                                    oi["quantity"] = oi_qty
                                    updated_list.append(oi)
                            if modified:
                                ord_total_amt = float(ord_row.get("total_amount") or 0)
                                ord_total_items = int(ord_row.get("total_items") or 0)
                                new_total_items = max(0, ord_total_items - deducted_in_ord)
                                new_total_amt = max(0.0, ord_total_amt - deducted_amt_in_ord)
                                actual_amt_deducted += max(0.0, ord_total_amt - new_total_amt)
                                ord_row["total_items"] = new_total_items
                                ord_row["total_amount"] = new_total_amt
                                ord_row["items_json"] = json.dumps(updated_list, ensure_ascii=False)
                                if not updated_list or new_total_items <= 0:
                                    conn.execute("DELETE FROM sales_orders WHERE id = ?", (ord_row["id"],))
                                else:
                                    conn.execute(
                                        "UPDATE sales_orders SET total_amount = ?, total_items = ?, items_json = ? WHERE id = ?",
                                        (new_total_amt, new_total_items, ord_row["items_json"], ord_row["id"])
                                    )
                        if actual_deducted <= 0:
                            continue
                        restored_by_epc = 0
                        for raw_epc in (it.get("epcs") or []):
                            if restored_by_epc >= actual_deducted:
                                break
                            epc = str(raw_epc or "").strip().upper()
                            if not epc:
                                continue
                            ex = conn.execute("SELECT id, status FROM assets WHERE rfid_epc = ?", (epc,)).fetchone()
                            if ex and ex["status"] in ("SOLD", "DISPATCHED"):
                                conn.execute("UPDATE assets SET status = 'IN_STOCK', updated_at = ? WHERE id = ?", (now, ex["id"]))
                                restored_by_epc += 1
                        rem_restore = actual_deducted - restored_by_epc
                        if rem_restore > 0 and sku:
                            sold_rows = conn.execute(
                                "SELECT id FROM assets WHERE status = 'SOLD' AND item_id IN (SELECT id FROM items WHERE sku = ?) ORDER BY updated_at DESC LIMIT ?",
                                (sku, rem_restore)
                            ).fetchall()
                            for sr in sold_rows:
                                conn.execute("UPDATE assets SET status = 'IN_STOCK', updated_at = ? WHERE id = ?", (now, sr["id"]))
                        total_returned += actual_deducted
                        total_return_amt += actual_amt_deducted
                        return_summary.append({
                            "sku": sku,
                            "name": item_name,
                            "quantity": actual_deducted,
                            "unit_price": unit_price,
                            "amount": actual_amt_deducted,
                        })
                    if total_returned <= 0:
                        conn.execute("ROLLBACK")
                        return self._send_json(404, {"error": "No matching sold order to return"})
                    conn.execute(
                        "INSERT INTO sales_returns (id, code, account_id, salesperson_name, reason, total_amount, total_items, items_json, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                        (return_id, return_code, account_id or None, salesperson_name, reason, total_return_amt, total_returned, json.dumps(return_summary, ensure_ascii=False), now)
                    )
                    conn.execute("COMMIT")
                except Exception:
                    try:
                        conn.execute("ROLLBACK")
                    except Exception:
                        pass
                    raise
                return self._send_json(200, {
                    "success": True,
                    "returned_items": total_returned,
                    "return_code": return_code,
                    "reason": reason,
                    "total_amount": total_return_amt,
                })

            elif path == "/api/v1/stocktakes":
                bin_code = str(body.get("bin_code") or "").strip().upper()
                filter_sku = str(body.get("sku") or "").strip()
                raw_epcs = body.get("epcs") or []
                epc_list = []
                epc_seen = set()
                for raw_e in raw_epcs:
                    ce = str(raw_e or "").strip().upper()
                    if ce and ce not in epc_seen:
                        epc_seen.add(ce)
                        epc_list.append(ce)
                if not epc_list and not filter_sku:
                    return self._send_json(400, {"success": False, "error": "Chưa có thẻ RFID nào để lưu phiếu kiểm kê."})

                all_assets = conn.execute("""
                    SELECT a.rfid_epc, i.sku, i.name, b.code AS bin_code
                    FROM assets a
                    LEFT JOIN items i ON a.item_id = i.id
                    LEFT JOIN bins b ON a.bin_id = b.id
                    WHERE a.status = 'IN_STOCK'
                """).fetchall()
                known_by_epc = {str(r["rfid_epc"] or "").strip().upper(): r for r in all_assets if r["rfid_epc"]}

                st_id = str(uuid.uuid4())
                st_code = "KK-" + datetime.datetime.now().strftime("%Y%m%d%H%M%S")
                if conn.execute("SELECT id FROM stocktakes WHERE code = ?", (st_code,)).fetchone():
                    st_code = st_code + "-" + st_id[:4].upper()
                now = datetime.datetime.now().isoformat()
                matched = 0
                misplaced = 0
                unknown = 0
                missing = 0
                total_scanned_accepted = 0

                with conn:
                    for epc in epc_list:
                        status = "UNKNOWN"
                        sku = None
                        name = None
                        recorded_bin = None
                        asset = known_by_epc.get(epc)
                        if asset is not None:
                            sku = asset["sku"]
                            name = asset["name"]
                            recorded_bin = asset["bin_code"]
                            if filter_sku and (sku or "").strip().upper() != filter_sku.upper():
                                continue
                            same_bin = (not bin_code) or ((recorded_bin or "").strip().upper() == bin_code)
                            status = "MATCH" if same_bin else "MISPLACED"
                        elif filter_sku:
                            continue
                        total_scanned_accepted += 1
                        if status == "MATCH":
                            matched += 1
                        elif status == "MISPLACED":
                            misplaced += 1
                        else:
                            unknown += 1
                        conn.execute(
                            "INSERT INTO stocktake_items (id, stocktake_id, epc, status, sku, name, recorded_bin) VALUES (?, ?, ?, ?, ?, ?, ?)",
                            (str(uuid.uuid4()), st_id, epc, status, sku, name, recorded_bin)
                        )
                    for asset in all_assets:
                        a_epc = str(asset["rfid_epc"] or "").strip().upper()
                        if not a_epc or a_epc in epc_seen:
                            continue
                        a_bin = asset["bin_code"]
                        a_sku = asset["sku"]
                        in_bin = (not bin_code) or ((a_bin or "").strip().upper() == bin_code)
                        in_sku = (not filter_sku) or ((a_sku or "").strip().upper() == filter_sku.upper())
                        if in_bin and in_sku:
                            missing += 1
                            conn.execute(
                                "INSERT INTO stocktake_items (id, stocktake_id, epc, status, sku, name, recorded_bin) VALUES (?, ?, ?, 'MISSING', ?, ?, ?)",
                                (str(uuid.uuid4()), st_id, a_epc, a_sku, asset["name"], a_bin)
                            )
                    conn.execute(
                        "INSERT INTO stocktakes (id, code, bin_code, total_scanned, matched, missing, expected_stock, misplaced, unknown, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                        (st_id, st_code, bin_code or None, total_scanned_accepted, matched, missing, matched + missing, misplaced, unknown, now)
                    )
                return self._send_json(200, {
                    "success": True,
                    "id": st_id,
                    "code": st_code,
                    "matched": matched,
                    "missing": missing,
                    "misplaced": misplaced,
                    "unknown": unknown,
                })

            elif path == "/api/v1/stocktake":
                scanned_epcs = body.get("epcs", [])
                clean_epcs = [e.strip().upper() for e in scanned_epcs if e and isinstance(e, str) and e.strip()]
                epc_map = {}
                cur = conn.cursor()
                if clean_epcs:
                    placeholders = ",".join("?" * len(clean_epcs))
                    cur.execute("""
                        SELECT a.rfid_epc, a.status, i.sku, i.name AS item_name, b.code AS bin_code
                        FROM assets a
                        LEFT JOIN items i ON a.item_id = i.id
                        LEFT JOIN bins b ON a.bin_id = b.id
                        WHERE a.rfid_epc IN (""" + placeholders + """)
                    """, clean_epcs)
                    for row in cur.fetchall():
                        epc_map[row["rfid_epc"]] = row

                results = []
                matched_count = 0
                for epc in clean_epcs:
                    if epc in epc_map:
                        row = epc_map[epc]
                        matched_count += 1
                        results.append({
                            "epc": epc,
                            "matched": True,
                            "sku": row["sku"],
                            "name": row["item_name"],
                            "bin": row["bin_code"],
                            "status": row["status"]
                        })
                    else:
                        results.append({
                            "epc": epc,
                            "matched": False,
                            "sku": None,
                            "name": "Chưa gán thông tin",
                            "bin": None,
                            "status": "UNKNOWN"
                        })
                return self._send_json(200, {
                    "total_scanned": len(clean_epcs),
                    "matched": matched_count,
                    "unknown": len(clean_epcs) - matched_count,
                    "items": results
                })

            elif path == "/api/v1/accounts/sync-batch":
                raw_items = body if isinstance(body, list) else (body.get("staff") or body.get("items") or [])
                now = datetime.datetime.now().strftime("%Y-%m-%dT%H:%M:%S")
                existing_rows = conn.execute("SELECT id, username, full_name, external_id FROM accounts").fetchall()
                by_ext = {str(r["external_id"]).strip(): r["id"] for r in existing_rows if r["external_id"]}
                by_user = {str(r["username"]).strip().lower(): r["id"] for r in existing_rows if r["username"]}
                by_name = {str(r["full_name"]).strip().lower(): r["id"] for r in existing_rows if r["full_name"]}
                used_usernames = {str(r["username"]).strip().lower() for r in existing_rows if r["username"]}
                synced = 0
                default_pwd_hash = hash_password("1234")
                with conn:
                    for s in raw_items:
                        if not isinstance(s, dict):
                            continue
                        ext_id = str(s.get("external_id") or "").strip()
                        u_name = str(s.get("username") or "").strip()
                        f_name = str(s.get("full_name") or "").strip()
                        ch = str(s.get("channel") or "").strip().upper()
                        role = str(s.get("role") or "STAFF").strip().upper()
                        if role not in ("ADMIN", "STAFF"):
                            role = "STAFF"
                        if not f_name:
                            f_name = u_name
                        if not f_name:
                            continue
                        matched_id = None
                        if ext_id and ext_id in by_ext:
                            matched_id = by_ext[ext_id]
                        elif u_name and u_name.lower() in by_user:
                            matched_id = by_user[u_name.lower()]
                        elif f_name and f_name.lower() in by_name:
                            matched_id = by_name[f_name.lower()]

                        if matched_id:
                            conn.execute("""
                                UPDATE accounts
                                SET full_name = ?,
                                    external_id = COALESCE(NULLIF(?, ''), external_id),
                                    channel = COALESCE(NULLIF(?, ''), channel)
                                WHERE id = ?
                            """, (f_name, ext_id, ch, matched_id))
                        else:
                            new_id = str(uuid.uuid4())
                            final_uname = u_name
                            if not final_uname or final_uname.lower() in used_usernames:
                                prefix = (ch.lower() + "_") if ch else "staff_"
                                base_slug = u_name or (prefix + ext_id) or (prefix + str(synced + 1))
                                final_uname = base_slug
                                suf = 1
                                while final_uname.lower() in used_usernames:
                                    final_uname = f"{base_slug}_{suf}"
                                    suf += 1
                            used_usernames.add(final_uname.lower())
                            conn.execute("""
                                INSERT INTO accounts (id, username, full_name, role, password_hash, is_active, created_at, external_id, channel)
                                VALUES (?, ?, ?, ?, ?, 1, ?, ?, ?)
                            """, (new_id, final_uname, f_name, role, default_pwd_hash, now, ext_id, ch))
                            matched_id = new_id
                            by_user[final_uname.lower()] = new_id

                        if matched_id:
                            conn.execute("UPDATE sales_orders SET account_id = ? WHERE account_id IS NULL AND (LOWER(salesperson_name) = LOWER(?) OR LOWER(salesperson_name) = LOWER(?))", (matched_id, f_name, u_name))
                            conn.execute("UPDATE sales_returns SET account_id = ? WHERE account_id IS NULL AND (LOWER(salesperson_name) = LOWER(?) OR LOWER(salesperson_name) = LOWER(?))", (matched_id, f_name, u_name))
                            if ext_id:
                                by_ext[ext_id] = matched_id
                            by_name[f_name.lower()] = matched_id
                        synced += 1
                return self._send_json(200, {"success": True, "synced": synced})

            elif path == "/api/v1/sales-orders/sync-batch":
                raw_items = body if isinstance(body, list) else (body.get("items") or [])
                now = datetime.datetime.now().strftime("%Y-%m-%dT%H:%M:%S")
                existing_rows = conn.execute("SELECT id, code FROM sales_orders").fetchall()
                by_code = {str(r["code"]).strip().upper(): r["id"] for r in existing_rows if r["code"]}
                acc_rows = conn.execute("SELECT id, username, full_name FROM accounts").fetchall()
                acc_by_name = {}
                for ar in acc_rows:
                    aid = str(ar["id"] or "").strip()
                    fn = str(ar["full_name"] or "").strip().lower()
                    un = str(ar["username"] or "").strip().lower()
                    if aid:
                        if fn and fn not in acc_by_name:
                            acc_by_name[fn] = aid
                        if un and un not in acc_by_name:
                            acc_by_name[un] = aid
                synced = 0
                with conn:
                    for o in raw_items:
                        if not isinstance(o, dict):
                            continue
                        code = str(o.get("code") or "").strip()
                        if not code:
                            continue
                        cust_name = str(o.get("customer_name") or "Khách lẻ").strip() or "Khách lẻ"
                        seller_name = str(o.get("salesperson_name") or "").strip()
                        acc_id = str(o.get("account_id") or "").strip()
                        if not acc_id and seller_name:
                            acc_id = acc_by_name.get(seller_name.lower(), "")
                        total_amt = float(o.get("total_amount") or 0)
                        discount_amt = float(o.get("discount_amount") or 0)
                        subtotal_amt = float(o.get("subtotal_amount") or (total_amt + discount_amt))
                        total_items = int(o.get("total_items") or 0)
                        pay_method = str(o.get("payment_method") or "CASH").strip() or "CASH"
                        created_at = str(o.get("created_at") or now).strip() or now
                        items_json = str(o.get("items_json") or "").strip()
                        if not items_json and o.get("items") is not None:
                            items_json = json.dumps(o.get("items"), ensure_ascii=False)
                        if not items_json:
                            items_json = "[]"
                        ex_id = by_code.get(code.upper())
                        if ex_id:
                            conn.execute("""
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
                            """, (acc_id or None, seller_name, cust_name, discount_amt, subtotal_amt, total_amt, total_items, pay_method, created_at, items_json, ex_id))
                        else:
                            new_id = str(uuid.uuid4())
                            conn.execute("""
                                INSERT INTO sales_orders (id, code, account_id, salesperson_name, customer_id, customer_name, coupon_code, discount_amount, subtotal_amount, total_amount, total_items, payment_method, created_at, items_json)
                                VALUES (?, ?, ?, ?, NULL, ?, NULL, ?, ?, ?, ?, ?, ?, ?)
                            """, (new_id, code, acc_id or None, seller_name, cust_name, discount_amt, subtotal_amt, total_amt, total_items, pay_method, created_at, items_json))
                            by_code[code.upper()] = new_id
                        synced += 1
                return self._send_json(200, {"success": True, "synced": synced})

            elif path == "/api/v1/sales-returns/sync-batch":
                raw_items = body if isinstance(body, list) else (body.get("items") or [])
                now = datetime.datetime.now().strftime("%Y-%m-%dT%H:%M:%S")
                existing_rows = conn.execute("SELECT id, code FROM sales_returns").fetchall()
                by_code = {str(r["code"]).strip().upper(): r["id"] for r in existing_rows if r["code"]}
                synced = 0
                with conn:
                    for r in raw_items:
                        if not isinstance(r, dict):
                            continue
                        code = str(r.get("code") or "").strip()
                        if not code:
                            continue
                        seller_name = str(r.get("salesperson_name") or "").strip()
                        reason = str(r.get("reason") or "Trả hàng kênh bán").strip() or "Trả hàng kênh bán"
                        total_amt = float(r.get("total_amount") or 0)
                        total_items = int(r.get("total_items") or 0)
                        created_at = str(r.get("created_at") or now).strip() or now
                        items_json = str(r.get("items_json") or "").strip()
                        if not items_json and r.get("items") is not None:
                            items_json = json.dumps(r.get("items"), ensure_ascii=False)
                        if not items_json:
                            items_json = "[]"
                        ex_id = by_code.get(code.upper())
                        if ex_id:
                            conn.execute("""
                                UPDATE sales_returns
                                SET salesperson_name = ?,
                                    reason = ?,
                                    total_amount = ?,
                                    total_items = ?,
                                    items_json = ?,
                                    created_at = ?
                                WHERE id = ?
                            """, (seller_name, reason, total_amt, total_items, items_json, created_at, ex_id))
                        else:
                            new_id = str(uuid.uuid4())
                            conn.execute("""
                                INSERT INTO sales_returns (id, code, account_id, salesperson_name, reason, total_amount, total_items, items_json, created_at)
                                VALUES (?, ?, NULL, ?, ?, ?, ?, ?, ?)
                            """, (new_id, code, seller_name, reason, total_amt, total_items, items_json, created_at))
                            by_code[code.upper()] = new_id
                        synced += 1
                return self._send_json(200, {"success": True, "synced": synced})

            else:
                return self._send_json(404, {"error": "Not found", "path": path})
        except Exception as ex:
            traceback.print_exc()
            return self._send_json(500, {"success": False, "error": str(ex)})
        finally:
            conn.close()

def run_server(port=3000):
    init_db()
    server_address = ("0.0.0.0", port)
    httpd = ThreadingHTTPServer(server_address, WmsHandler)
    httpd.daemon_threads = True
    try:
        httpd.serve_forever()
    except KeyboardInterrupt:
        httpd.server_close()

if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 3000
    run_server(port)


export type NavTab =
  | 'pos'
  | 'catalog'
  | 'inbound'
  | 'outbound'
  | 'stocktake'
  | 'print'
  | 'customers'
  | 'coupons'
  | 'accounts'
  | 'reports'
  | 'sales_reports'
  | 'config';

export interface AccountInfo {
  id: string;
  username: string;
  full_name: string;
  role: string;
  is_active?: number | boolean;
  active?: boolean;
  order_count?: number;
  total_qty?: number;
  total_revenue?: number;
}

export interface WmsItem {
  id: string;
  sku: string;
  name: string;
  barcode?: string;
  unit?: string;
  retail_price?: number;
  selling_price?: number;
  cost_price?: number;
  stock?: number;
  total_stock?: number;
  image_url?: string;
  category?: string;
}

export interface WmsAsset {
  id: string;
  epc?: string;
  rfid_epc?: string;
  sku?: string;
  item_id?: string;
  item_name?: string;
  status?: string;
  warehouse_name?: string;
  bin_code?: string;
  bin_id?: string;
}

export interface WmsSupplier {
  id: string;
  code?: string;
  name: string;
  phone?: string;
  address?: string;
}

export interface WmsWarehouse {
  id: string;
  code?: string;
  name: string;
}

export interface WmsBin {
  id: string;
  code: string;
  name?: string;
  warehouse_id?: string;
  rack_id?: string;
}

export interface InboundOrderItem {
  id?: string;
  order_id?: string;
  item_id?: string;
  sku: string;
  name?: string;
  required_qty: number;
  received_qty?: number;
  expected_epcs?: string[];
  received_epcs?: string[];
}

export interface InboundOrder {
  id: string;
  code: string;
  supplier_id?: string;
  supplier_name?: string;
  notes?: string;
  status?: string;
  total_required?: number;
  total_received?: number;
  created_at?: string;
  items?: InboundOrderItem[];
}

export interface InboundReceiptLine {
  id?: string;
  item_id?: string;
  sku?: string;
  name?: string;
  item_name?: string;
  bin_id?: string;
  bin_code?: string;
  qty?: number;
  quantity?: number;
  unit?: string;
  unit_price?: number;
  epc?: string;
  rfid_epc?: string;
  epcs?: string[];
  epcs_json?: string;
}

export interface InboundReceipt {
  id: string;
  code?: string;
  receipt_code?: string;
  supplier_id?: string;
  supplier_name?: string;
  warehouse_id?: string;
  warehouse_name?: string;
  notes?: string;
  status?: string;
  total_items?: number;
  total_qty?: number;
  total_amount?: number;
  created_at?: string;
  lines?: InboundReceiptLine[];
}

export interface GoodsDeliveryItem {
  id?: string;
  item_id?: string;
  sku?: string;
  name?: string;
  item_name?: string;
  unit?: string;
  quantity?: number;
  dispatched_qty?: number;
  scanned_qty?: number;
  epcs?: string[];
  epcs_json?: string;
}

export interface GoodsDelivery {
  id: string;
  code?: string;
  gdn_code?: string;
  customer_id?: string;
  customer?: string;
  destination?: string;
  reason?: string;
  delivery_mode?: 'COUNT' | 'VERIFY' | string;
  warehouse_name?: string;
  status?: string;
  total_qty?: number;
  dispatched_qty?: number;
  created_at?: string;
  items?: GoodsDeliveryItem[];
  lines?: GoodsDeliveryItem[];
}

export interface StocktakeSession {
  id: string;
  code?: string;
  bin_code?: string;
  warehouse_name?: string;
  status?: string;
  expected_stock?: number;
  total_scanned?: number;
  expected_qty?: number;
  counted_qty?: number;
  matched?: number;
  missing?: number;
  misplaced?: number;
  unknown?: number;
  created_at?: string;
}

export interface StocktakeItemRecord {
  epc: string;
  sku?: string;
  name?: string;
  recorded_bin?: string;
  status?: string;
}

export interface StocktakeDetail extends StocktakeSession {
  items?: StocktakeItemRecord[];
}

export interface WmsCustomer {
  id: string;
  code?: string;
  name: string;
  phone?: string;
  email?: string;
  address?: string;
  notes?: string;
}

export interface WmsCoupon {
  id: string;
  code: string;
  name?: string;
  discount_type?: 'PERCENT' | 'FIXED' | string;
  discount_value?: number;
  min_order_amount?: number;
  max_discount_amount?: number;
  usage_limit?: number;
  used_count?: number;
  expires_at?: string | null;
  is_active?: number | boolean;
  active?: boolean;
  apply_scope?: 'ALL' | 'ITEMS' | 'RECEIPTS' | string;
  receipt_item_scope?: 'ALL' | 'SELECTED' | string;
  target_skus?: string[];
  target_receipts?: string[];
  customer_scope?: 'ALL' | 'CUSTOMERS' | string;
  target_customers?: string[];
}

export interface SalesOrderItem {
  item_id?: string;
  sku?: string;
  name?: string;
  quantity?: number;
  unit_price?: number;
  epcs?: string[];
}

export interface SalesOrder {
  id: string;
  code?: string;
  customer_id?: string;
  customer_name?: string;
  account_id?: string;
  salesperson_name?: string;
  staff_name?: string;
  coupon_code?: string;
  subtotal?: number;
  discount?: number;
  discount_amount?: number;
  vat?: number;
  vat_percent?: number;
  total?: number;
  total_amount?: number;
  payment_method?: string;
  created_at?: string;
  items?: SalesOrderItem[];
}

export interface SalesReturnRecord {
  id: string;
  code?: string;
  reason?: string;
  salesperson_name?: string;
  total_amount?: number;
  created_at?: string;
  items?: SalesOrderItem[];
}

export interface InventoryBalance {
  item_id?: string;
  sku?: string;
  name?: string;
  item_name?: string;
  unit?: string;
  warehouse_name?: string;
  bin_code?: string;
  book_qty?: number;
  actual_qty?: number;
  qty?: number;
  quantity?: number;
  retail_price?: number;
}

export interface InventoryTrendPoint {
  label: string;
  date?: string;
  total?: number;
  book_qty?: number;
  actual_qty?: number;
  value?: number;
}

export interface AppConfig {
  apiUrl: string;
  vatPercent: number;
  storeName: string;
  bankBin: string;
  bankShortName: string;
  bankAccountNo: string;
  bankAccountName: string;
  salesChannel: 'NONE' | 'KIOTVIET' | 'NHANH' | 'HARAVAN' | 'SAPO';
  channelDomain: string;
  channelClientId: string;
  channelSecret: string;
  channelBranch: string;
  rfidReaderPort: string;
  rfidScannerPort: string;
  rfidPowerDbm: number;
  rfidRssiFilter: number;
  rfidBeep: boolean;
}

export type LabelElementKind = 'Text' | 'Barcode' | 'QrCode' | 'Image' | 'Rect' | 'Line';

export interface LabelElement {
  id: string;
  kind: LabelElementKind;
  x: number;
  y: number;
  width: number;
  height: number;
  text: string;
  fontFamily: string;
  fontSize: number;
  bold: boolean;
  italic: boolean;
  underline: boolean;
  wrapText: boolean;
  align: 'Left' | 'Center' | 'Right';
  showHri: boolean;
  borderWidth: number;
  imageDataUrl?: string;
}

export interface RfidEncodeConfig {
  enabled: boolean;
  payloadTemplate: string;
  memoryBank: 'EPC' | 'USER';
  payloadEncoding: 'HEX' | 'ASCII';
  wordOffset: number;
  readWritePositionDots: number;
  voidOnErrorLengthDots: number;
  retryCount: number;
  onErrorAction: 'None' | 'Pause' | 'ErrorMode';
  accessPassword: string;
  lockAfterWrite: boolean;
}

export interface LabelTemplate {
  name: string;
  widthMm: number;
  heightMm: number;
  elements: LabelElement[];
  rfid: RfidEncodeConfig;
}

export type PrinterCommandLanguage = 'ZPL' | 'PPL' | 'EZPL' | 'TSPL';

export interface PrintTransportSettings {
  mode: 'TcpZpl' | 'CupsRawZpl';
  commandLanguage: PrinterCommandLanguage;
  printerName: string;
  tcpHost: string;
  dpi: number;
  verticalOffsetMm: number;
  darkness: number;
  printSpeed: number;
  lastTemplateName: string;
}

export interface PrintDataRow {
  selected: boolean;
  copies: number;
  values: Record<string, string>;
}

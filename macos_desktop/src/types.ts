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
  active?: boolean;
}

export interface WmsItem {
  id: string;
  sku: string;
  name: string;
  barcode?: string;
  unit?: string;
  retail_price?: number;
  cost_price?: number;
  stock?: number;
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
}

export interface InboundReceipt {
  id: string;
  code?: string;
  receipt_code?: string;
  supplier_name?: string;
  warehouse_name?: string;
  status?: string;
  total_qty?: number;
  total_amount?: number;
  created_at?: string;
  lines?: Array<{
    sku?: string;
    name?: string;
    item_name?: string;
    qty?: number;
    quantity?: number;
    unit?: string;
    unit_price?: number;
    epc?: string;
    rfid_epc?: string;
  }>;
}

export interface GoodsDelivery {
  id: string;
  code?: string;
  gdn_code?: string;
  destination?: string;
  warehouse_name?: string;
  status?: string;
  total_qty?: number;
  created_at?: string;
}

export interface StocktakeSession {
  id: string;
  code?: string;
  warehouse_name?: string;
  status?: string;
  expected_qty?: number;
  counted_qty?: number;
  created_at?: string;
}

export interface WmsCustomer {
  id: string;
  name: string;
  phone?: string;
  email?: string;
  address?: string;
  points?: number;
}

export interface WmsCoupon {
  id: string;
  code: string;
  name?: string;
  discount_type?: string;
  discount_value?: number;
  min_order_amount?: number;
  active?: boolean;
}

export interface SalesOrder {
  id: string;
  code?: string;
  customer_name?: string;
  staff_name?: string;
  subtotal?: number;
  discount?: number;
  vat?: number;
  total?: number;
  payment_method?: string;
  created_at?: string;
}

export interface InventoryBalance {
  sku?: string;
  item_name?: string;
  warehouse_name?: string;
  qty?: number;
  quantity?: number;
  unit?: string;
}

export interface AppConfig {
  apiUrl: string;
  vatPercent: number;
  storeName: string;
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

export interface PrintTransportSettings {
  mode: 'TcpZpl' | 'CupsRawZpl';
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

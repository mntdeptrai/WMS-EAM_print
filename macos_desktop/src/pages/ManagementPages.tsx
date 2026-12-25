import {
  FileSpreadsheet,
  Pencil,
  Plus,
  Printer,
  RefreshCw,
  RotateCcw,
  Save,
  Search,
  Trash2,
  X,
} from 'lucide-react';
import { useCallback, useEffect, useMemo, useState } from 'react';
import * as XLSX from 'xlsx';
import {
  api,
  formatDateTime,
  formatMoney,
  formatNumber,
  loadAppConfig,
  saveAppConfig,
} from '../services/api';
import {
  deactivateOnline,
  getCurrentCertificate,
  getLicenseTierInfo,
  getMachineId,
  getMaskedLicenseKey,
  isOfflineGraceMode,
  reverifyOnline,
} from '../services/license';
import {
  applyRfidConfig,
  getRfidStatus,
  listRfidPorts,
  stopRfid,
  subscribeRfidStatus,
  subscribeRfidTag,
  type RfidStatus,
  type SerialPortInfo,
} from '../services/rfid';
import type {
  AccountInfo,
  AppConfig,
  InboundReceipt,
  InventoryBalance,
  InventoryTrendPoint,
  SalesOrder,
  WmsCoupon,
  WmsCustomer,
  WmsItem,
} from '../types';

interface PageProps {
  onNotify: (msg: string, isError?: boolean) => void;
}

interface AccountsPageProps extends PageProps {
  currentAccount?: AccountInfo;
}

const VIETQR_BANKS = [
  { bin: '', shortName: '-- Không chọn --' },
  { bin: '970436', shortName: 'Vietcombank (VCB)' },
  { bin: '970415', shortName: 'VietinBank (CTG)' },
  { bin: '970418', shortName: 'BIDV' },
  { bin: '970405', shortName: 'Agribank' },
  { bin: '970407', shortName: 'Techcombank (TCB)' },
  { bin: '970422', shortName: 'MB Bank (MBB)' },
  { bin: '970416', shortName: 'ACB' },
  { bin: '970432', shortName: 'VPBank' },
  { bin: '970423', shortName: 'TPBank' },
  { bin: '970403', shortName: 'Sacombank' },
  { bin: '970441', shortName: 'VIB' },
  { bin: '970437', shortName: 'HDBank' },
  { bin: '970448', shortName: 'OCB' },
  { bin: '970426', shortName: 'MSB' },
];

function makeCustomerCode(): string {
  const now = new Date();
  const pad = (n: number) => String(n).padStart(2, '0');
  return `KH-${String(now.getFullYear()).slice(-2)}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`;
}

function getOrderTotal(o: SalesOrder): number {
  return Number(o.total_amount ?? o.total ?? 0) || 0;
}

function getOrderDiscount(o: SalesOrder): number {
  return Number(o.discount_amount ?? o.discount ?? 0) || 0;
}

function getOrderStaff(o: SalesOrder): string {
  return o.salesperson_name || o.staff_name || '—';
}

function getOrderItemCount(o: SalesOrder): number {
  if (!Array.isArray(o.items)) return 0;
  return o.items.reduce((s, i) => s + Number(i.quantity || 0), 0);
}

export function CustomersPage({ onNotify }: PageProps) {
  const [rows, setRows] = useState<WmsCustomer[]>([]);
  const [query, setQuery] = useState('');
  const [selectedId, setSelectedId] = useState('');
  const [modal, setModal] = useState<{
    id?: string;
    code: string;
    name: string;
    phone: string;
    address: string;
    notes: string;
  } | null>(null);

  const load = useCallback(async () => {
    try {
      setRows(await api.getCustomers());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được danh sách khách hàng.', true);
    }
  }, [onNotify]);

  useEffect(() => {
    void load();
  }, [load]);

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return rows;
    return rows.filter(
      (c) =>
        (c.code || '').toLowerCase().includes(q) ||
        (c.name || '').toLowerCase().includes(q) ||
        (c.phone || '').toLowerCase().includes(q)
    );
  }, [rows, query]);

  const selected = useMemo(() => rows.find((r) => r.id === selectedId) || null, [rows, selectedId]);
  const withPhone = useMemo(() => rows.filter((r) => (r.phone || '').trim().length > 0).length, [rows]);

  async function handleSave(e: React.FormEvent) {
    e.preventDefault();
    if (!modal) return;
    if (!modal.code.trim() || !modal.name.trim()) {
      onNotify('Vui lòng nhập Mã KH và Tên khách hàng.', true);
      return;
    }
    try {
      const payload = {
        code: modal.code.trim().toUpperCase(),
        name: modal.name.trim(),
        phone: modal.phone.trim(),
        address: modal.address.trim(),
        notes: modal.notes.trim(),
      };
      if (modal.id) {
        await api.updateCustomer(modal.id, payload);
        onNotify('Đã cập nhật khách hàng.');
      } else {
        await api.createCustomer(payload);
        onNotify('Đã thêm khách hàng.');
      }
      setModal(null);
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lưu khách hàng thất bại.', true);
    }
  }

  async function handleDelete() {
    if (!selected) return;
    if (!window.confirm(`Xóa khách hàng "${selected.name}"?`)) return;
    try {
      await api.deleteCustomer(selected.id);
      setSelectedId('');
      onNotify('Đã xóa khách hàng.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Xóa khách hàng thất bại.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26]">Khách hàng</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Quản lý thông tin khách hàng, số điện thoại và địa chỉ giao nhận.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => void load()} className="wms-btn-secondary">
            <RefreshCw className="w-4 h-4" />
            <span>Làm mới</span>
          </button>
          <button
            type="button"
            disabled={!selected}
            onClick={() =>
              selected &&
              setModal({
                id: selected.id,
                code: selected.code || makeCustomerCode(),
                name: selected.name || '',
                phone: selected.phone || '',
                address: selected.address || '',
                notes: selected.notes || '',
              })
            }
            className="wms-btn-secondary"
          >
            <Pencil className="w-4 h-4" />
            <span>Sửa</span>
          </button>
          <button type="button" disabled={!selected} onClick={() => void handleDelete()} className="wms-btn-danger">
            <Trash2 className="w-4 h-4" />
            <span>Xóa</span>
          </button>
          <button
            type="button"
            onClick={() =>
              setModal({ code: makeCustomerCode(), name: '', phone: '', address: '', notes: '' })
            }
            className="wms-btn-primary"
          >
            <Plus className="w-4 h-4" />
            <span>Thêm khách hàng</span>
          </button>
        </div>
      </div>

      <div className="grid grid-cols-2 gap-3.5 max-w-[460px]">
        <div className="wms-stat-strip px-4 py-3">
          <div className="text-[12px] text-[#626B7C]">Tổng khách hàng</div>
          <div className="text-[22px] font-bold mt-0.5">{formatNumber(rows.length)}</div>
        </div>
        <div className="wms-stat-strip px-4 py-3">
          <div className="text-[12px] text-[#626B7C]">Có số điện thoại</div>
          <div className="text-[22px] font-bold text-[#2563EB] mt-0.5">{formatNumber(withPhone)}</div>
        </div>
      </div>

      <div className="relative max-w-[460px]">
        <Search className="w-4 h-4 text-[#626B7C] absolute left-3 top-1/2 -translate-y-1/2" />
        <input
          type="text"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Tìm theo mã KH, tên khách hàng hoặc SĐT"
          className="wms-input w-full pl-9"
        />
      </div>

      <div className="flex-1 min-h-0 wms-card overflow-auto">
        <table className="w-full text-[13px] border-collapse">
          <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
            <tr>
              <th className="py-2.5 px-3 text-left w-[56px]">STT</th>
              <th className="py-2.5 px-3 text-left w-[155px]">Mã KH</th>
              <th className="py-2.5 px-3 text-left">Tên khách hàng</th>
              <th className="py-2.5 px-3 text-left w-[140px]">Số điện thoại</th>
              <th className="py-2.5 px-3 text-left">Địa chỉ</th>
              <th className="py-2.5 px-3 text-left">Ghi chú</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#E5E2D9]">
            {filtered.map((c, idx) => (
              <tr
                key={c.id}
                onClick={() => setSelectedId(c.id)}
                onDoubleClick={() =>
                  setModal({
                    id: c.id,
                    code: c.code || makeCustomerCode(),
                    name: c.name || '',
                    phone: c.phone || '',
                    address: c.address || '',
                    notes: c.notes || '',
                  })
                }
                className={`cursor-pointer ${selectedId === c.id ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
              >
                <td className="py-2.5 px-3 text-[#626B7C]">{idx + 1}</td>
                <td className="py-2.5 px-3 font-mono font-medium">{c.code || '—'}</td>
                <td className="py-2.5 px-3 font-medium">{c.name}</td>
                <td className="py-2.5 px-3">{c.phone || '—'}</td>
                <td className="py-2.5 px-3 text-[#444D5E]">{c.address || '—'}</td>
                <td className="py-2.5 px-3 text-[#626B7C]">{c.notes || '—'}</td>
              </tr>
            ))}
            {filtered.length === 0 && (
              <tr>
                <td colSpan={6} className="py-12 text-center text-[#626B7C]">
                  Chưa có khách hàng nào.
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {modal && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <form onSubmit={handleSave} className="wms-card w-full max-w-[480px] p-6 space-y-3.5">
            <div className="flex items-center justify-between">
              <h3 className="text-[16px] font-bold">{modal.id ? 'Sửa khách hàng' : 'Thêm khách hàng'}</h3>
              <button type="button" onClick={() => setModal(null)} className="cursor-pointer">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Mã KH *</label>
                <input
                  type="text"
                  value={modal.code}
                  onChange={(e) => setModal({ ...modal, code: e.target.value.toUpperCase() })}
                  className="wms-input w-full font-mono uppercase"
                />
              </div>
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Số điện thoại</label>
                <input
                  type="text"
                  value={modal.phone}
                  onChange={(e) => setModal({ ...modal, phone: e.target.value })}
                  className="wms-input w-full"
                />
              </div>
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Tên khách hàng *</label>
              <input
                type="text"
                autoFocus
                value={modal.name}
                onChange={(e) => setModal({ ...modal, name: e.target.value })}
                className="wms-input w-full"
              />
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Địa chỉ</label>
              <input
                type="text"
                value={modal.address}
                onChange={(e) => setModal({ ...modal, address: e.target.value })}
                className="wms-input w-full"
              />
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Ghi chú</label>
              <input
                type="text"
                value={modal.notes}
                onChange={(e) => setModal({ ...modal, notes: e.target.value })}
                className="wms-input w-full"
              />
            </div>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setModal(null)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" className="wms-btn-primary">
                {modal.id ? 'Lưu thay đổi' : 'Lưu khách hàng'}
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}

interface CouponFormState {
  id?: string;
  code: string;
  discountType: 'PERCENT' | 'FIXED';
  discountValue: string;
  maxDiscountAmount: string;
  minOrderAmount: string;
  usageLimit: string;
  hasExpiry: boolean;
  expiresAt: string;
  isActive: boolean;
  applyScope: 'ALL' | 'ITEMS' | 'RECEIPTS';
  targetSkus: string[];
  targetReceipts: string[];
  customerScope: 'ALL' | 'CUSTOMERS';
  targetCustomers: string[];
}

export function CouponsPage({ onNotify }: PageProps) {
  const [rows, setRows] = useState<WmsCoupon[]>([]);
  const [items, setItems] = useState<WmsItem[]>([]);
  const [receipts, setReceipts] = useState<InboundReceipt[]>([]);
  const [customers, setCustomers] = useState<WmsCustomer[]>([]);
  const [query, setQuery] = useState('');
  const [selectedId, setSelectedId] = useState('');
  const [modal, setModal] = useState<CouponFormState | null>(null);

  const load = useCallback(async () => {
    try {
      const [c, it, r, cust] = await Promise.all([
        api.getCoupons(),
        api.getItems().catch(() => [] as WmsItem[]),
        api.getInboundReceipts().catch(() => [] as InboundReceipt[]),
        api.getCustomers().catch(() => [] as WmsCustomer[]),
      ]);
      setRows(c);
      setItems(it);
      setReceipts(r);
      setCustomers(cust);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được coupon.', true);
    }
  }, [onNotify]);

  useEffect(() => {
    void load();
  }, [load]);

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return rows;
    return rows.filter((c) => (c.code || '').toLowerCase().includes(q));
  }, [rows, query]);

  const selected = useMemo(() => rows.find((r) => r.id === selectedId) || null, [rows, selectedId]);

  function isCouponActive(c: WmsCoupon): boolean {
    if (c.is_active === 0 || c.is_active === false || c.active === false) return false;
    if (c.expires_at && new Date(c.expires_at).getTime() < Date.now()) return false;
    if (c.usage_limit && c.usage_limit > 0 && Number(c.used_count || 0) >= c.usage_limit) return false;
    return true;
  }

  const activeCount = useMemo(() => rows.filter(isCouponActive).length, [rows]);

  function openEdit(c: WmsCoupon) {
    setModal({
      id: c.id,
      code: c.code || '',
      discountType: (c.discount_type || 'PERCENT').toUpperCase() === 'FIXED' ? 'FIXED' : 'PERCENT',
      discountValue: String(c.discount_value ?? 0),
      maxDiscountAmount: String(c.max_discount_amount ?? 0),
      minOrderAmount: String(c.min_order_amount ?? 0),
      usageLimit: String(c.usage_limit ?? 0),
      hasExpiry: Boolean(c.expires_at),
      expiresAt: c.expires_at ? c.expires_at.slice(0, 10) : new Date().toISOString().slice(0, 10),
      isActive: c.is_active !== 0 && c.is_active !== false && c.active !== false,
      applyScope:
        c.apply_scope === 'ITEMS' || c.apply_scope === 'RECEIPTS' ? c.apply_scope : 'ALL',
      targetSkus: Array.isArray(c.target_skus) ? c.target_skus : [],
      targetReceipts: Array.isArray(c.target_receipts) ? c.target_receipts : [],
      customerScope: c.customer_scope === 'CUSTOMERS' ? 'CUSTOMERS' : 'ALL',
      targetCustomers: Array.isArray(c.target_customers) ? c.target_customers : [],
    });
  }

  async function handleSave(e: React.FormEvent) {
    e.preventDefault();
    if (!modal) return;
    if (!modal.code.trim()) {
      onNotify('Vui lòng nhập mã coupon.', true);
      return;
    }
    const payload: Record<string, unknown> = {
      code: modal.code.trim().toUpperCase(),
      discount_type: modal.discountType,
      discount_value: Number(modal.discountValue) || 0,
      min_order_amount: Number(modal.minOrderAmount) || 0,
      max_discount_amount: Number(modal.maxDiscountAmount) || 0,
      usage_limit: Number(modal.usageLimit) || 0,
      expires_at: modal.hasExpiry ? modal.expiresAt : null,
      is_active: modal.isActive ? 1 : 0,
      apply_scope: modal.applyScope,
      receipt_item_scope: 'ALL',
      target_skus: modal.applyScope === 'ITEMS' ? modal.targetSkus : [],
      target_receipts: modal.applyScope === 'RECEIPTS' ? modal.targetReceipts : [],
      customer_scope: modal.customerScope,
      target_customers: modal.customerScope === 'CUSTOMERS' ? modal.targetCustomers : [],
    };
    try {
      if (modal.id) {
        await api.updateCoupon(modal.id, payload);
        onNotify('Đã cập nhật coupon.');
      } else {
        await api.createCoupon(payload);
        onNotify('Đã tạo coupon mới.');
      }
      setModal(null);
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lưu coupon thất bại.', true);
    }
  }

  async function handleDelete() {
    if (!selected) return;
    if (!window.confirm(`Xóa coupon "${selected.code}"?`)) return;
    try {
      await api.deleteCoupon(selected.id);
      setSelectedId('');
      onNotify('Đã xóa coupon.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Xóa coupon thất bại.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26]">Coupon</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Quản lý mã khuyến mãi, điều kiện áp dụng theo sản phẩm, phiếu nhập và khách hàng.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => void load()} className="wms-btn-secondary">
            <RefreshCw className="w-4 h-4" />
            <span>Làm mới</span>
          </button>
          <button type="button" disabled={!selected} onClick={() => selected && openEdit(selected)} className="wms-btn-secondary">
            <Pencil className="w-4 h-4" />
            <span>Sửa</span>
          </button>
          <button type="button" disabled={!selected} onClick={() => void handleDelete()} className="wms-btn-danger">
            <Trash2 className="w-4 h-4" />
            <span>Xóa</span>
          </button>
          <button
            type="button"
            onClick={() =>
              setModal({
                code: '',
                discountType: 'PERCENT',
                discountValue: '10',
                maxDiscountAmount: '0',
                minOrderAmount: '0',
                usageLimit: '0',
                hasExpiry: false,
                expiresAt: new Date().toISOString().slice(0, 10),
                isActive: true,
                applyScope: 'ALL',
                targetSkus: [],
                targetReceipts: [],
                customerScope: 'ALL',
                targetCustomers: [],
              })
            }
            className="wms-btn-primary"
          >
            <Plus className="w-4 h-4" />
            <span>Thêm coupon</span>
          </button>
        </div>
      </div>

      <div className="grid grid-cols-3 gap-3.5 max-w-[640px]">
        <div className="wms-stat-strip px-4 py-3">
          <div className="text-[12px] text-[#626B7C]">Tổng mã</div>
          <div className="text-[22px] font-bold mt-0.5">{formatNumber(rows.length)}</div>
        </div>
        <div className="wms-stat-strip px-4 py-3">
          <div className="text-[12px] text-[#626B7C]">Đang hoạt động</div>
          <div className="text-[22px] font-bold text-[#15803D] mt-0.5">{formatNumber(activeCount)}</div>
        </div>
        <div className="wms-stat-strip px-4 py-3">
          <div className="text-[12px] text-[#626B7C]">Hết hạn / Hết lượt</div>
          <div className="text-[22px] font-bold text-[#B91C1C] mt-0.5">
            {formatNumber(rows.length - activeCount)}
          </div>
        </div>
      </div>

      <div className="relative max-w-[460px]">
        <Search className="w-4 h-4 text-[#626B7C] absolute left-3 top-1/2 -translate-y-1/2" />
        <input
          type="text"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Tìm theo mã coupon..."
          className="wms-input w-full pl-9"
        />
      </div>

      <div className="flex-1 min-h-0 wms-card overflow-auto">
        <table className="w-full text-[13px] border-collapse">
          <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
            <tr>
              <th className="py-2.5 px-3 text-left w-[50px]">STT</th>
              <th className="py-2.5 px-3 text-left">Mã coupon</th>
              <th className="py-2.5 px-3 text-left">Mức giảm</th>
              <th className="py-2.5 px-3 text-right">Đơn tối thiểu</th>
              <th className="py-2.5 px-3 text-left">Phạm vi áp dụng</th>
              <th className="py-2.5 px-3 text-right">Lượt dùng</th>
              <th className="py-2.5 px-3 text-left">Hạn sử dụng</th>
              <th className="py-2.5 px-3 text-left">Trạng thái</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#E5E2D9]">
            {filtered.map((c, i) => {
              const active = isCouponActive(c);
              const isPct = (c.discount_type || 'PERCENT').toUpperCase() === 'PERCENT';
              return (
                <tr
                  key={c.id}
                  onClick={() => setSelectedId(c.id)}
                  onDoubleClick={() => openEdit(c)}
                  className={`cursor-pointer ${selectedId === c.id ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                >
                  <td className="py-2.5 px-3 text-[#626B7C]">{i + 1}</td>
                  <td className="py-2.5 px-3 font-mono font-semibold">{c.code}</td>
                  <td className="py-2.5 px-3 font-semibold text-[#2563EB]">
                    {isPct ? `${c.discount_value || 0}%` : formatMoney(c.discount_value)}
                  </td>
                  <td className="py-2.5 px-3 text-right">{formatMoney(c.min_order_amount)}</td>
                  <td className="py-2.5 px-3 text-[#444D5E]">
                    {c.apply_scope === 'ITEMS'
                      ? `${c.target_skus?.length || 0} sản phẩm`
                      : c.apply_scope === 'RECEIPTS'
                        ? `${c.target_receipts?.length || 0} phiếu nhập`
                        : 'Toàn bộ đơn hàng'}
                  </td>
                  <td className="py-2.5 px-3 text-right">
                    {c.used_count || 0} / {c.usage_limit && c.usage_limit > 0 ? c.usage_limit : '∞'}
                  </td>
                  <td className="py-2.5 px-3 text-[#626B7C]">{c.expires_at ? c.expires_at.slice(0, 10) : 'Không hạn'}</td>
                  <td className="py-2.5 px-3">
                    <span
                      className={`px-2 py-0.5 rounded text-[11px] font-semibold ${
                        active ? 'bg-[#E1F4E8] text-[#15803D]' : 'bg-[#FCE9E9] text-[#B91C1C]'
                      }`}
                    >
                      {active ? 'Hoạt động' : 'Tạm dừng / Hết'}
                    </span>
                  </td>
                </tr>
              );
            })}
            {filtered.length === 0 && (
              <tr>
                <td colSpan={8} className="py-12 text-center text-[#626B7C]">
                  Chưa có mã coupon nào.
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {modal && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <form onSubmit={handleSave} className="wms-card w-full max-w-[600px] max-h-[88vh] overflow-auto p-6 space-y-3.5">
            <div className="flex items-center justify-between">
              <h3 className="text-[16px] font-bold">{modal.id ? 'Sửa coupon' : 'Thêm coupon'}</h3>
              <button type="button" onClick={() => setModal(null)} className="cursor-pointer">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="grid grid-cols-3 gap-3">
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Mã coupon *</label>
                <input
                  type="text"
                  autoFocus
                  value={modal.code}
                  onChange={(e) => setModal({ ...modal, code: e.target.value.toUpperCase() })}
                  className="wms-input w-full font-mono uppercase"
                />
              </div>
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Loại giảm giá</label>
                <select
                  value={modal.discountType}
                  onChange={(e) => setModal({ ...modal, discountType: e.target.value as 'PERCENT' | 'FIXED' })}
                  className="wms-input w-full"
                >
                  <option value="PERCENT">Phần trăm (%)</option>
                  <option value="FIXED">Số tiền cố định (VNĐ)</option>
                </select>
              </div>
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Giá trị giảm *</label>
                <input
                  type="number"
                  min={0}
                  value={modal.discountValue}
                  onChange={(e) => setModal({ ...modal, discountValue: e.target.value })}
                  className="wms-input w-full"
                />
              </div>
            </div>

            <div className="grid grid-cols-3 gap-3">
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Giảm tối đa (VNĐ)</label>
                <input
                  type="number"
                  min={0}
                  value={modal.maxDiscountAmount}
                  onChange={(e) => setModal({ ...modal, maxDiscountAmount: e.target.value })}
                  className="wms-input w-full"
                />
              </div>
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Đơn tối thiểu (VNĐ)</label>
                <input
                  type="number"
                  min={0}
                  value={modal.minOrderAmount}
                  onChange={(e) => setModal({ ...modal, minOrderAmount: e.target.value })}
                  className="wms-input w-full"
                />
              </div>
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Giới hạn lượt (0 = ∞)</label>
                <input
                  type="number"
                  min={0}
                  value={modal.usageLimit}
                  onChange={(e) => setModal({ ...modal, usageLimit: e.target.value })}
                  className="wms-input w-full"
                />
              </div>
            </div>

            <div className="flex items-center gap-6">
              <label className="flex items-center gap-2 text-[13px] cursor-pointer">
                <input
                  type="checkbox"
                  checked={modal.isActive}
                  onChange={(e) => setModal({ ...modal, isActive: e.target.checked })}
                />
                <span>Đang kích hoạt sử dụng</span>
              </label>
              <label className="flex items-center gap-2 text-[13px] cursor-pointer">
                <input
                  type="checkbox"
                  checked={modal.hasExpiry}
                  onChange={(e) => setModal({ ...modal, hasExpiry: e.target.checked })}
                />
                <span>Có hạn sử dụng</span>
              </label>
              {modal.hasExpiry && (
                <input
                  type="date"
                  value={modal.expiresAt}
                  onChange={(e) => setModal({ ...modal, expiresAt: e.target.value })}
                  className="wms-input text-[12.5px]"
                />
              )}
            </div>

            <div className="grid grid-cols-2 gap-3 border-t border-[#E5E2D9] pt-3">
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Phạm vi áp dụng</label>
                <select
                  value={modal.applyScope}
                  onChange={(e) => setModal({ ...modal, applyScope: e.target.value as 'ALL' | 'ITEMS' | 'RECEIPTS' })}
                  className="wms-input w-full"
                >
                  <option value="ALL">Toàn bộ đơn hàng</option>
                  <option value="ITEMS">Theo sản phẩm chọn</option>
                  <option value="RECEIPTS">Theo phiếu nhập</option>
                </select>
              </div>
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Khách hàng áp dụng</label>
                <select
                  value={modal.customerScope}
                  onChange={(e) => setModal({ ...modal, customerScope: e.target.value as 'ALL' | 'CUSTOMERS' })}
                  className="wms-input w-full"
                >
                  <option value="ALL">Tất cả khách hàng</option>
                  <option value="CUSTOMERS">Khách hàng chọn</option>
                </select>
              </div>
            </div>

            {modal.applyScope === 'ITEMS' && (
              <div className="max-h-32 overflow-auto border border-[#E5E2D9] rounded-[8px] p-2 space-y-1">
                {items.map((it) => (
                  <label key={it.id} className="flex items-center gap-2 text-[12.5px] cursor-pointer">
                    <input
                      type="checkbox"
                      checked={modal.targetSkus.includes(it.sku)}
                      onChange={(e) =>
                        setModal({
                          ...modal,
                          targetSkus: e.target.checked
                            ? [...modal.targetSkus, it.sku]
                            : modal.targetSkus.filter((s) => s !== it.sku),
                        })
                      }
                    />
                    <span className="font-mono">{it.sku}</span> — <span>{it.name}</span>
                  </label>
                ))}
              </div>
            )}

            {modal.applyScope === 'RECEIPTS' && (
              <div className="max-h-32 overflow-auto border border-[#E5E2D9] rounded-[8px] p-2 space-y-1">
                {receipts.map((r) => {
                  const code = r.code || r.receipt_code || r.id;
                  return (
                    <label key={r.id} className="flex items-center gap-2 text-[12.5px] cursor-pointer">
                      <input
                        type="checkbox"
                        checked={modal.targetReceipts.includes(code)}
                        onChange={(e) =>
                          setModal({
                            ...modal,
                            targetReceipts: e.target.checked
                              ? [...modal.targetReceipts, code]
                              : modal.targetReceipts.filter((x) => x !== code),
                          })
                        }
                      />
                      <span className="font-mono">{code}</span>
                    </label>
                  );
                })}
              </div>
            )}

            {modal.customerScope === 'CUSTOMERS' && (
              <div className="max-h-32 overflow-auto border border-[#E5E2D9] rounded-[8px] p-2 space-y-1">
                {customers.map((c) => (
                  <label key={c.id} className="flex items-center gap-2 text-[12.5px] cursor-pointer">
                    <input
                      type="checkbox"
                      checked={modal.targetCustomers.includes(c.id)}
                      onChange={(e) =>
                        setModal({
                          ...modal,
                          targetCustomers: e.target.checked
                            ? [...modal.targetCustomers, c.id]
                            : modal.targetCustomers.filter((x) => x !== c.id),
                        })
                      }
                    />
                    <span>
                      {c.code ? `${c.code} · ` : ''}
                      {c.name}
                    </span>
                  </label>
                ))}
              </div>
            )}

            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setModal(null)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" className="wms-btn-primary">
                {modal.id ? 'Lưu thay đổi' : 'Tạo coupon'}
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}

export function AccountsPage({ currentAccount, onNotify }: AccountsPageProps) {
  const [rows, setRows] = useState<AccountInfo[]>([]);
  const [orders, setOrders] = useState<SalesOrder[]>([]);
  const [query, setQuery] = useState('');
  const [selectedId, setSelectedId] = useState('');
  const [modal, setModal] = useState<{
    id?: string;
    username: string;
    fullName: string;
    role: 'STAFF' | 'ADMIN';
    isActive: boolean;
    password: string;
  } | null>(null);

  const load = useCallback(async () => {
    try {
      const [accs, ords] = await Promise.all([
        api.getAccounts(),
        api.getSalesOrders().catch(() => [] as SalesOrder[]),
      ]);
      setRows(accs);
      setOrders(ords);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được tài khoản.', true);
    }
  }, [onNotify]);

  useEffect(() => {
    void load();
  }, [load]);

  const statsByAccount = useMemo(() => {
    const map = new Map<string, { orders: number; qty: number; revenue: number }>();
    for (const o of orders) {
      const key = o.account_id || getOrderStaff(o);
      const cur = map.get(key) || { orders: 0, qty: 0, revenue: 0 };
      cur.orders += 1;
      cur.qty += getOrderItemCount(o);
      cur.revenue += getOrderTotal(o);
      map.set(key, cur);
    }
    return map;
  }, [orders]);

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return rows;
    return rows.filter(
      (a) =>
        (a.username || '').toLowerCase().includes(q) ||
        (a.full_name || '').toLowerCase().includes(q)
    );
  }, [rows, query]);

  const selected = useMemo(() => rows.find((r) => r.id === selectedId) || null, [rows, selectedId]);
  const activeCount = useMemo(
    () => rows.filter((a) => a.is_active !== 0 && a.is_active !== false && a.active !== false).length,
    [rows]
  );
  const totalRevenue = useMemo(() => orders.reduce((s, o) => s + getOrderTotal(o), 0), [orders]);

  async function handleSave(e: React.FormEvent) {
    e.preventDefault();
    if (!modal) return;
    if (!modal.id && (modal.username.trim().length < 3 || /\s/.test(modal.username.trim()))) {
      onNotify('Tên đăng nhập tối thiểu 3 ký tự và không chứa khoảng trắng.', true);
      return;
    }
    if (!modal.fullName.trim()) {
      onNotify('Vui lòng nhập họ và tên.', true);
      return;
    }
    if (!modal.id && modal.password.length < 4) {
      onNotify('Mật khẩu tối thiểu 4 ký tự.', true);
      return;
    }
    if (modal.id && modal.password && modal.password.length < 4) {
      onNotify('Mật khẩu mới tối thiểu 4 ký tự.', true);
      return;
    }
    if (modal.id && currentAccount?.id === modal.id && !modal.isActive) {
      onNotify('Không thể tự khóa tài khoản đang đăng nhập.', true);
      return;
    }
    try {
      if (modal.id) {
        await api.updateAccount(modal.id, {
          full_name: modal.fullName.trim(),
          role: modal.role,
          is_active: modal.isActive ? 1 : 0,
          password: modal.password || undefined,
        });
        onNotify('Đã cập nhật tài khoản.');
      } else {
        await api.createAccount({
          username: modal.username.trim(),
          full_name: modal.fullName.trim(),
          role: modal.role,
          password: modal.password,
          is_active: modal.isActive ? 1 : 0,
        });
        onNotify('Đã tạo tài khoản mới.');
      }
      setModal(null);
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lưu tài khoản thất bại.', true);
    }
  }

  async function handleDelete() {
    if (!selected) return;
    if (currentAccount?.id === selected.id) {
      onNotify('Không thể xóa tài khoản đang đăng nhập.', true);
      return;
    }
    if (!window.confirm(`Xóa tài khoản "${selected.username}"?`)) return;
    try {
      await api.deleteAccount(selected.id);
      setSelectedId('');
      onNotify('Đã xóa tài khoản.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Xóa tài khoản thất bại.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26]">Tài khoản</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Quản lý nhân viên bán hàng, phân quyền Admin và theo dõi doanh thu từng tài khoản.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => void load()} className="wms-btn-secondary">
            <RefreshCw className="w-4 h-4" />
            <span>Làm mới</span>
          </button>
          <button
            type="button"
            disabled={!selected}
            onClick={() =>
              selected &&
              setModal({
                id: selected.id,
                username: selected.username,
                fullName: selected.full_name || '',
                role: (selected.role || '').toUpperCase() === 'ADMIN' ? 'ADMIN' : 'STAFF',
                isActive: selected.is_active !== 0 && selected.is_active !== false && selected.active !== false,
                password: '',
              })
            }
            className="wms-btn-secondary"
          >
            <Pencil className="w-4 h-4" />
            <span>Sửa</span>
          </button>
          <button type="button" disabled={!selected} onClick={() => void handleDelete()} className="wms-btn-danger">
            <Trash2 className="w-4 h-4" />
            <span>Xóa</span>
          </button>
          <button
            type="button"
            onClick={() =>
              setModal({ username: '', fullName: '', role: 'STAFF', isActive: true, password: '' })
            }
            className="wms-btn-primary"
          >
            <Plus className="w-4 h-4" />
            <span>Thêm tài khoản</span>
          </button>
        </div>
      </div>

      <div className="grid grid-cols-3 gap-3.5 max-w-[700px]">
        <div className="wms-stat-strip px-4 py-3">
          <div className="text-[12px] text-[#626B7C]">Tổng tài khoản</div>
          <div className="text-[22px] font-bold mt-0.5">{formatNumber(rows.length)}</div>
        </div>
        <div className="wms-stat-strip px-4 py-3">
          <div className="text-[12px] text-[#626B7C]">Đang hoạt động</div>
          <div className="text-[22px] font-bold text-[#15803D] mt-0.5">{formatNumber(activeCount)}</div>
        </div>
        <div className="wms-stat-strip px-4 py-3">
          <div className="text-[12px] text-[#626B7C]">Tổng doanh thu</div>
          <div className="text-[22px] font-bold text-[#2563EB] mt-0.5">{formatMoney(totalRevenue)}</div>
        </div>
      </div>

      <div className="relative max-w-[460px]">
        <Search className="w-4 h-4 text-[#626B7C] absolute left-3 top-1/2 -translate-y-1/2" />
        <input
          type="text"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Tìm theo tên đăng nhập hoặc họ tên..."
          className="wms-input w-full pl-9"
        />
      </div>

      <div className="flex-1 min-h-0 wms-card overflow-auto">
        <table className="w-full text-[13px] border-collapse">
          <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
            <tr>
              <th className="py-2.5 px-3 text-left w-[50px]">STT</th>
              <th className="py-2.5 px-3 text-left">Tên đăng nhập</th>
              <th className="py-2.5 px-3 text-left">Họ và tên</th>
              <th className="py-2.5 px-3 text-left">Vai trò</th>
              <th className="py-2.5 px-3 text-left">Trạng thái</th>
              <th className="py-2.5 px-3 text-right">Số đơn</th>
              <th className="py-2.5 px-3 text-right">SL bán</th>
              <th className="py-2.5 px-3 text-right">Doanh thu VNĐ</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#E5E2D9]">
            {filtered.map((a, i) => {
              const isActive = a.is_active !== 0 && a.is_active !== false && a.active !== false;
              const st = statsByAccount.get(a.id) || statsByAccount.get(a.full_name) || {
                orders: a.order_count || 0,
                qty: a.total_qty || 0,
                revenue: a.total_revenue || 0,
              };
              return (
                <tr
                  key={a.id}
                  onClick={() => setSelectedId(a.id)}
                  onDoubleClick={() =>
                    setModal({
                      id: a.id,
                      username: a.username,
                      fullName: a.full_name || '',
                      role: (a.role || '').toUpperCase() === 'ADMIN' ? 'ADMIN' : 'STAFF',
                      isActive,
                      password: '',
                    })
                  }
                  className={`cursor-pointer ${selectedId === a.id ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                >
                  <td className="py-2.5 px-3 text-[#626B7C]">{i + 1}</td>
                  <td className="py-2.5 px-3 font-mono font-medium">{a.username}</td>
                  <td className="py-2.5 px-3 font-medium">{a.full_name}</td>
                  <td className="py-2.5 px-3">
                    {(a.role || '').toUpperCase() === 'ADMIN' ? 'Admin' : 'Staff'}
                  </td>
                  <td className="py-2.5 px-3">
                    <span
                      className={`px-2 py-0.5 rounded text-[11px] font-semibold ${
                        isActive ? 'bg-[#E1F4E8] text-[#15803D]' : 'bg-[#FCE9E9] text-[#B91C1C]'
                      }`}
                    >
                      {isActive ? 'Hoạt động' : 'Tạm khóa'}
                    </span>
                  </td>
                  <td className="py-2.5 px-3 text-right">{formatNumber(st.orders)}</td>
                  <td className="py-2.5 px-3 text-right">{formatNumber(st.qty)}</td>
                  <td className="py-2.5 px-3 text-right font-semibold text-[#2563EB]">
                    {formatMoney(st.revenue)}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      {modal && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <form onSubmit={handleSave} className="wms-card w-full max-w-[440px] p-6 space-y-3.5">
            <div className="flex items-center justify-between">
              <h3 className="text-[16px] font-bold">{modal.id ? 'Sửa tài khoản' : 'Thêm tài khoản'}</h3>
              <button type="button" onClick={() => setModal(null)} className="cursor-pointer">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Tên đăng nhập *</label>
              <input
                type="text"
                disabled={Boolean(modal.id)}
                value={modal.username}
                onChange={(e) => setModal({ ...modal, username: e.target.value })}
                className="wms-input w-full font-mono disabled:bg-[#FAF9F5]"
              />
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Họ và tên *</label>
              <input
                type="text"
                autoFocus={Boolean(modal.id)}
                value={modal.fullName}
                onChange={(e) => setModal({ ...modal, fullName: e.target.value })}
                className="wms-input w-full"
              />
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Vai trò</label>
              <select
                value={modal.role}
                onChange={(e) => setModal({ ...modal, role: e.target.value as 'STAFF' | 'ADMIN' })}
                className="wms-input w-full"
              >
                <option value="STAFF">Nhân viên (STAFF)</option>
                <option value="ADMIN">Quản trị viên (ADMIN)</option>
              </select>
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">
                {modal.id ? 'Mật khẩu mới (để trống nếu giữ nguyên)' : 'Mật khẩu *'}
              </label>
              <input
                type="password"
                value={modal.password}
                onChange={(e) => setModal({ ...modal, password: e.target.value })}
                className="wms-input w-full"
              />
            </div>
            <label className="flex items-center gap-2 text-[13px] cursor-pointer">
              <input
                type="checkbox"
                checked={modal.isActive}
                onChange={(e) => setModal({ ...modal, isActive: e.target.checked })}
              />
              <span>Đang kích hoạt (cho phép đăng nhập)</span>
            </label>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setModal(null)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" className="wms-btn-primary">
                {modal.id ? 'Lưu thay đổi' : 'Tạo tài khoản'}
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}

export function InventoryReportPage({ onNotify }: PageProps) {
  const [balances, setBalances] = useState<InventoryBalance[]>([]);
  const [items, setItems] = useState<WmsItem[]>([]);
  const [trend, setTrend] = useState<InventoryTrendPoint[]>([]);
  const [viewMode, setViewMode] = useState<'chart' | 'table'>('chart');
  const [stockFilter, setStockFilter] = useState<'all' | 'in' | 'out'>('all');
  const [trendMode, setTrendMode] = useState<'7d' | '30d' | '6m'>('7d');
  const [search, setSearch] = useState('');

  const load = useCallback(async () => {
    try {
      const [bal, its, tr] = await Promise.all([
        api.getInventoryBalances(),
        api.getItems().catch(() => [] as WmsItem[]),
        api.getInventoryTrend(trendMode),
      ]);
      setBalances(bal);
      setItems(its);
      setTrend(tr);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được báo cáo tồn kho.', true);
    }
  }, [onNotify, trendMode]);

  useEffect(() => {
    void load();
  }, [load]);

  const normalizedRows = useMemo(() => {
    return balances.map((b) => {
      const book = Number(b.book_qty ?? b.qty ?? b.quantity ?? 0);
      const actual = Number(b.actual_qty ?? b.qty ?? b.quantity ?? 0);
      return {
        sku: b.sku || '—',
        name: b.item_name || b.name || '—',
        bin: b.bin_code || b.warehouse_name || '—',
        unit: b.unit || 'Cái',
        book,
        actual,
        diff: actual - book,
        price: Number(b.retail_price || 0),
      };
    });
  }, [balances]);

  const filteredRows = useMemo(() => {
    const q = search.trim().toLowerCase();
    return normalizedRows.filter((r) => {
      if (stockFilter === 'in' && r.actual <= 0) return false;
      if (stockFilter === 'out' && r.actual > 0) return false;
      if (q && !r.sku.toLowerCase().includes(q) && !r.name.toLowerCase().includes(q) && !r.bin.toLowerCase().includes(q)) {
        return false;
      }
      return true;
    });
  }, [normalizedRows, stockFilter, search]);

  const totalBook = useMemo(() => normalizedRows.reduce((s, r) => s + r.book, 0), [normalizedRows]);
  const totalActual = useMemo(() => normalizedRows.reduce((s, r) => s + r.actual, 0), [normalizedRows]);
  const inStockSkus = useMemo(() => new Set(normalizedRows.filter((r) => r.actual > 0).map((r) => r.sku)).size, [normalizedRows]);
  const activeBins = useMemo(() => new Set(normalizedRows.filter((r) => r.actual > 0 && r.bin !== '—').map((r) => r.bin)).size, [normalizedRows]);

  const topProducts = useMemo(() => {
    const map = new Map<string, { sku: string; name: string; book: number; actual: number }>();
    for (const r of normalizedRows) {
      const cur = map.get(r.sku) || { sku: r.sku, name: r.name, book: 0, actual: 0 };
      cur.book += r.book;
      cur.actual += r.actual;
      map.set(r.sku, cur);
    }
    return Array.from(map.values())
      .sort((a, b) => b.actual - a.actual)
      .slice(0, 8);
  }, [normalizedRows]);

  const outOfStockItems = useMemo(() => {
    const stockBySku = new Map<string, number>();
    for (const r of normalizedRows) {
      stockBySku.set(r.sku.toUpperCase(), (stockBySku.get(r.sku.toUpperCase()) || 0) + r.actual);
    }
    return items.filter((it) => (stockBySku.get((it.sku || '').toUpperCase()) || 0) <= 0);
  }, [items, normalizedRows]);

  function handleExportExcel() {
    const data = filteredRows.map((r, i) => ({
      STT: i + 1,
      'Vị trí ô cất': r.bin,
      'Mã SKU': r.sku,
      'Tên sản phẩm': r.name,
      'ĐVT': r.unit,
      'Tồn sổ sách': r.book,
      'Tồn thực tế': r.actual,
      'Chênh lệch': r.diff,
      'Đơn giá': r.price,
      'Thành tiền': r.actual * r.price,
    }));
    const ws = XLSX.utils.json_to_sheet(data);
    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, 'TonKho');
    XLSX.writeFile(wb, 'Bao_Cao_Ton_Kho.xlsx');
    onNotify('Đã xuất file Bao_Cao_Ton_Kho.xlsx.');
  }

  const maxTrendVal = Math.max(1, ...trend.map((t) => Number(t.actual_qty ?? t.total ?? t.value ?? 0)));
  const maxTopVal = Math.max(1, ...topProducts.map((p) => p.actual));

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26]">Báo cáo tồn kho</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Theo dõi tồn kho sổ sách, tồn kho thực tế từng ô cất và cảnh báo hết hàng.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" onClick={handleExportExcel} className="wms-btn-secondary">
            <FileSpreadsheet className="w-4 h-4" />
            <span>Xuất Excel</span>
          </button>
          <button type="button" onClick={() => void load()} className="wms-btn-secondary">
            <RefreshCw className="w-4 h-4" />
            <span>Làm mới</span>
          </button>
        </div>
      </div>

      <div className="flex-1 min-h-0 flex gap-4">
        <div className="w-[260px] shrink-0 wms-card p-4 space-y-5 overflow-auto">
          <div>
            <div className="text-[11px] font-bold uppercase tracking-wider text-[#626B7C] mb-2">
              Chế độ xem
            </div>
            <div className="grid grid-cols-2 gap-1.5">
              <button
                type="button"
                onClick={() => setViewMode('chart')}
                className={viewMode === 'chart' ? 'wms-btn-primary text-[12.5px] py-1.5' : 'wms-btn-secondary text-[12.5px] py-1.5'}
              >
                Biểu đồ
              </button>
              <button
                type="button"
                onClick={() => setViewMode('table')}
                className={viewMode === 'table' ? 'wms-btn-primary text-[12.5px] py-1.5' : 'wms-btn-secondary text-[12.5px] py-1.5'}
              >
                Báo cáo
              </button>
            </div>
          </div>

          <div>
            <div className="text-[11px] font-bold uppercase tracking-wider text-[#626B7C] mb-2">
              Trạng thái tồn kho
            </div>
            <div className="space-y-1.5">
              {[
                { id: 'all', label: 'Tất cả sản phẩm' },
                { id: 'in', label: 'Còn hàng' },
                { id: 'out', label: 'Hết hàng' },
              ].map((opt) => (
                <button
                  key={opt.id}
                  type="button"
                  onClick={() => setStockFilter(opt.id as 'all' | 'in' | 'out')}
                  className={`w-full text-left px-3 py-2 rounded-[8px] text-[13px] cursor-pointer ${
                    stockFilter === opt.id
                      ? 'bg-[#161B26] text-white font-medium'
                      : 'hover:bg-[#FAF9F5] text-[#161B26]'
                  }`}
                >
                  {opt.label}
                </button>
              ))}
            </div>
          </div>

          <div>
            <div className="text-[11px] font-bold uppercase tracking-wider text-[#626B7C] mb-2">
              Tìm kiếm
            </div>
            <input
              type="text"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="SKU, tên SP, ô cất..."
              className="wms-input w-full text-[12.5px]"
            />
          </div>
        </div>

        <div className="flex-1 min-w-0 flex flex-col gap-4 overflow-auto">
          <div className="grid grid-cols-4 gap-3">
            <div className="wms-stat-strip px-4 py-3">
              <div className="text-[12px] text-[#626B7C]">Tồn Kho Sổ Sách</div>
              <div className="text-[22px] font-bold mt-0.5">{formatNumber(totalBook)}</div>
            </div>
            <div className="wms-stat-strip px-4 py-3">
              <div className="text-[12px] text-[#626B7C]">Tồn Kho Thực Tế</div>
              <div className="text-[22px] font-bold text-[#2563EB] mt-0.5">{formatNumber(totalActual)}</div>
            </div>
            <div className="wms-stat-strip px-4 py-3">
              <div className="text-[12px] text-[#626B7C]">Mã SKU Có Hàng</div>
              <div className="text-[22px] font-bold text-[#15803D] mt-0.5">
                {inStockSkus} / {items.length || normalizedRows.length}
              </div>
            </div>
            <div className="wms-stat-strip px-4 py-3">
              <div className="text-[12px] text-[#626B7C]">Ô Cất Đang Chứa Hàng</div>
              <div className="text-[22px] font-bold mt-0.5">{activeBins} ô</div>
            </div>
          </div>

          {viewMode === 'chart' ? (
            <div className="space-y-4">
              <div className="wms-card p-4 space-y-3">
                <div className="flex items-center justify-between">
                  <div className="text-[14.5px] font-bold">Biến động tổng tồn kho theo thời gian</div>
                  <div className="flex gap-1.5">
                    {(
                      [
                        ['7d', '7 ngày'],
                        ['30d', '30 ngày'],
                        ['6m', 'Theo tháng'],
                      ] as const
                    ).map(([m, label]) => (
                      <button
                        key={m}
                        type="button"
                        onClick={() => setTrendMode(m)}
                        className={trendMode === m ? 'wms-btn-primary text-[12px] py-1 px-2.5' : 'wms-btn-secondary text-[12px] py-1 px-2.5'}
                      >
                        {label}
                      </button>
                    ))}
                  </div>
                </div>
                {trend.length > 0 ? (
                  <div className="h-[180px] flex items-end gap-2 pt-4">
                    {trend.map((pt, i) => {
                      const val = Number(pt.actual_qty ?? pt.total ?? pt.value ?? 0);
                      const pct = Math.max(4, Math.round((val / maxTrendVal) * 100));
                      return (
                        <div key={i} className="flex-1 flex flex-col items-center gap-1 min-w-0">
                          <div className="text-[11px] font-semibold text-[#444D5E]">{formatNumber(val)}</div>
                          <div className="w-full bg-[#E8EFFE] rounded-t-[6px] flex items-end h-[125px]">
                            <div
                              style={{ height: `${pct}%` }}
                              className="w-full bg-[#2563EB] rounded-t-[6px]"
                            />
                          </div>
                          <div className="text-[10.5px] text-[#626B7C] truncate w-full text-center">
                            {pt.label || pt.date || ''}
                          </div>
                        </div>
                      );
                    })}
                  </div>
                ) : (
                  <div className="py-10 text-center text-[13px] text-[#626B7C]">
                    Chưa có dữ liệu biến động tồn kho cho khoảng thời gian này.
                  </div>
                )}
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div className="wms-card p-4 space-y-3">
                  <div className="text-[14.5px] font-bold">Top sản phẩm có lượng tồn cao nhất</div>
                  <div className="space-y-2.5">
                    {topProducts.map((p) => (
                      <div key={p.sku} className="space-y-1">
                        <div className="flex justify-between text-[12.5px]">
                          <span className="truncate font-medium">
                            {p.sku} · {p.name}
                          </span>
                          <span className="font-semibold shrink-0 ml-2">{formatNumber(p.actual)}</span>
                        </div>
                        <div className="h-2 bg-[#FAF9F5] rounded-full overflow-hidden border border-[#E5E2D9]">
                          <div
                            style={{ width: `${Math.max(4, Math.round((p.actual / maxTopVal) * 100))}%` }}
                            className="h-full bg-[#2563EB] rounded-full"
                          />
                        </div>
                      </div>
                    ))}
                    {topProducts.length === 0 && (
                      <div className="py-8 text-center text-[12.5px] text-[#626B7C]">Chưa có dữ liệu tồn kho.</div>
                    )}
                  </div>
                </div>

                <div className="wms-card p-4 flex flex-col gap-3">
                  <div className="text-[14.5px] font-bold">Tình trạng danh mục & Cảnh báo</div>
                  <div className="flex gap-2">
                    <span className="px-3 py-1 rounded-full bg-[#E1F4E8] text-[#15803D] text-[12px] font-semibold">
                      Còn hàng: {inStockSkus}
                    </span>
                    <span className="px-3 py-1 rounded-full bg-[#FCE9E9] text-[#B91C1C] text-[12px] font-semibold">
                      Hết hàng: {outOfStockItems.length}
                    </span>
                  </div>
                  <div className="flex-1 max-h-[200px] overflow-auto divide-y divide-[#E5E2D9] border border-[#E5E2D9] rounded-[8px]">
                    {outOfStockItems.slice(0, 20).map((it) => (
                      <div key={it.id} className="px-3 py-1.5 text-[12.5px] flex justify-between">
                        <span className="truncate">
                          <span className="font-mono font-medium">{it.sku}</span> · {it.name}
                        </span>
                        <span className="text-[#B91C1C] font-semibold shrink-0 ml-2">Hết hàng</span>
                      </div>
                    ))}
                    {outOfStockItems.length === 0 && (
                      <div className="p-4 text-center text-[12.5px] text-[#15803D]">
                        Tất cả sản phẩm đều còn hàng.
                      </div>
                    )}
                  </div>
                </div>
              </div>
            </div>
          ) : (
            <div className="flex-1 min-h-0 wms-card overflow-auto">
              <table className="w-full text-[13px] border-collapse">
                <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
                  <tr>
                    <th className="py-2.5 px-3 text-left w-[50px]">STT</th>
                    <th className="py-2.5 px-3 text-left">Mã SKU</th>
                    <th className="py-2.5 px-3 text-left">Tên sản phẩm</th>
                    <th className="py-2.5 px-3 text-left">Vị trí ô cất</th>
                    <th className="py-2.5 px-3 text-right">Tồn sổ sách</th>
                    <th className="py-2.5 px-3 text-right">Tồn thực tế</th>
                    <th className="py-2.5 px-3 text-right">Chênh lệch</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E5E2D9]">
                  {filteredRows.map((r, i) => (
                    <tr key={`${r.sku}-${r.bin}-${i}`} className="hover:bg-[#FAF9F5]">
                      <td className="py-2 px-3 text-[#626B7C]">{i + 1}</td>
                      <td className="py-2 px-3 font-mono font-medium">{r.sku}</td>
                      <td className="py-2 px-3">{r.name}</td>
                      <td className="py-2 px-3 font-mono text-[#626B7C]">{r.bin}</td>
                      <td className="py-2 px-3 text-right">{formatNumber(r.book)}</td>
                      <td className="py-2 px-3 text-right font-semibold">{formatNumber(r.actual)}</td>
                      <td className="py-2 px-3 text-right">
                        <span
                          className={`px-2 py-0.5 rounded text-[11px] font-semibold ${
                            r.actual <= 0 || r.diff < 0
                              ? 'bg-[#FCE9E9] text-[#B91C1C]'
                              : 'bg-[#E1F4E8] text-[#15803D]'
                          }`}
                        >
                          {r.diff === 0 ? (r.actual <= 0 ? 'Hết hàng' : 'Khớp') : r.diff > 0 ? `+${r.diff}` : r.diff}
                        </span>
                      </td>
                    </tr>
                  ))}
                  {filteredRows.length === 0 && (
                    <tr>
                      <td colSpan={7} className="py-12 text-center text-[#626B7C]">
                        Không có dữ liệu tồn kho phù hợp.
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}

export function SalesReportPage({ onNotify }: PageProps) {
  const [orders, setOrders] = useState<SalesOrder[]>([]);
  const [accounts, setAccounts] = useState<AccountInfo[]>([]);
  const [viewMode, setViewMode] = useState<'chart' | 'table'>('chart');
  const [staffFilter, setStaffFilter] = useState('');
  const [datePreset, setDatePreset] = useState<'all' | 'today' | 'yesterday' | '7d' | 'month' | 'year' | 'custom'>('all');
  const [startDate, setStartDate] = useState('');
  const [endDate, setEndDate] = useState('');
  const [topProductMetric, setTopProductMetric] = useState<'revenue' | 'qty'>('revenue');
  const [selectedOrderId, setSelectedOrderId] = useState('');
  const [billModalOrder, setBillModalOrder] = useState<SalesOrder | null>(null);

  const load = useCallback(async () => {
    try {
      const [ords, accs] = await Promise.all([
        api.getSalesOrders(),
        api.getAccounts().catch(() => [] as AccountInfo[]),
      ]);
      setOrders(ords);
      setAccounts(accs);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được báo cáo doanh số.', true);
    }
  }, [onNotify]);

  useEffect(() => {
    void load();
  }, [load]);

  const filteredOrders = useMemo(() => {
    const now = new Date();
    const startOfToday = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
    return orders.filter((o) => {
      if (staffFilter && o.account_id !== staffFilter && getOrderStaff(o) !== staffFilter) return false;
      const t = o.created_at ? new Date(o.created_at).getTime() : 0;
      if (datePreset === 'today' && t < startOfToday) return false;
      if (datePreset === 'yesterday') {
        const yest = startOfToday - 86400000;
        if (t < yest || t >= startOfToday) return false;
      }
      if (datePreset === '7d' && t < startOfToday - 6 * 86400000) return false;
      if (datePreset === 'month') {
        const mStart = new Date(now.getFullYear(), now.getMonth(), 1).getTime();
        if (t < mStart) return false;
      }
      if (datePreset === 'year') {
        const yStart = new Date(now.getFullYear(), 0, 1).getTime();
        if (t < yStart) return false;
      }
      if (datePreset === 'custom') {
        if (startDate && t < new Date(`${startDate}T00:00:00`).getTime()) return false;
        if (endDate && t > new Date(`${endDate}T23:59:59`).getTime()) return false;
      }
      return true;
    });
  }, [orders, staffFilter, datePreset, startDate, endDate]);

  const todaySummary = useMemo(() => {
    const now = new Date();
    const startOfToday = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
    const todayOrders = orders.filter((o) => o.created_at && new Date(o.created_at).getTime() >= startOfToday);
    return {
      count: todayOrders.length,
      revenue: todayOrders.reduce((s, o) => s + getOrderTotal(o), 0),
    };
  }, [orders]);

  const totalRevenue = useMemo(() => filteredOrders.reduce((s, o) => s + getOrderTotal(o), 0), [filteredOrders]);
  const totalSoldQty = useMemo(() => filteredOrders.reduce((s, o) => s + getOrderItemCount(o), 0), [filteredOrders]);
  const avgPerOrder = filteredOrders.length > 0 ? totalRevenue / filteredOrders.length : 0;

  const dailyTrend = useMemo(() => {
    const map = new Map<string, number>();
    for (const o of filteredOrders) {
      const key = o.created_at ? o.created_at.slice(0, 10) : 'Khác';
      map.set(key, (map.get(key) || 0) + getOrderTotal(o));
    }
    return Array.from(map.entries())
      .sort((a, b) => a[0].localeCompare(b[0]))
      .slice(-14);
  }, [filteredOrders]);

  const topProducts = useMemo(() => {
    const map = new Map<string, { name: string; revenue: number; qty: number }>();
    for (const o of filteredOrders) {
      for (const it of o.items || []) {
        const key = it.sku || it.name || 'Khác';
        const cur = map.get(key) || { name: it.name || key, revenue: 0, qty: 0 };
        const q = Number(it.quantity || 0);
        cur.qty += q;
        cur.revenue += q * Number(it.unit_price || 0);
        map.set(key, cur);
      }
    }
    return Array.from(map.values())
      .sort((a, b) => (topProductMetric === 'revenue' ? b.revenue - a.revenue : b.qty - a.qty))
      .slice(0, 10);
  }, [filteredOrders, topProductMetric]);

  const topCustomers = useMemo(() => {
    const map = new Map<string, { name: string; total: number; count: number }>();
    for (const o of filteredOrders) {
      const name = o.customer_name || 'Khách lẻ';
      const cur = map.get(name) || { name, total: 0, count: 0 };
      cur.total += getOrderTotal(o);
      cur.count += 1;
      map.set(name, cur);
    }
    return Array.from(map.values())
      .sort((a, b) => b.total - a.total)
      .slice(0, 10);
  }, [filteredOrders]);

  const staffBreakdown = useMemo(() => {
    const map = new Map<string, { name: string; orders: number; qty: number; discount: number; revenue: number }>();
    for (const o of filteredOrders) {
      const name = getOrderStaff(o);
      const cur = map.get(name) || { name, orders: 0, qty: 0, discount: 0, revenue: 0 };
      cur.orders += 1;
      cur.qty += getOrderItemCount(o);
      cur.discount += getOrderDiscount(o);
      cur.revenue += getOrderTotal(o);
      map.set(name, cur);
    }
    return Array.from(map.values()).sort((a, b) => b.revenue - a.revenue);
  }, [filteredOrders]);

  const selectedOrder = useMemo(
    () => filteredOrders.find((o) => o.id === selectedOrderId) || null,
    [filteredOrders, selectedOrderId]
  );

  const maxDaily = Math.max(1, ...dailyTrend.map(([, v]) => v));

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26]">Báo cáo doanh số</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Tổng quan doanh thu thuần, top sản phẩm bán chạy, hiệu suất nhân viên và lịch sử hóa đơn.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button
            type="button"
            disabled={!selectedOrder}
            onClick={() => selectedOrder && setBillModalOrder(selectedOrder)}
            className="wms-btn-secondary"
          >
            <Printer className="w-4 h-4" />
            <span>Xem & In Bill</span>
          </button>
          <button type="button" onClick={() => void load()} className="wms-btn-secondary">
            <RefreshCw className="w-4 h-4" />
            <span>Làm mới</span>
          </button>
        </div>
      </div>

      <div className="flex-1 min-h-0 flex gap-4">
        <div className="w-[260px] shrink-0 wms-card p-4 space-y-5 overflow-auto">
          <div>
            <div className="text-[11px] font-bold uppercase tracking-wider text-[#626B7C] mb-2">Chế độ xem</div>
            <div className="grid grid-cols-2 gap-1.5">
              <button
                type="button"
                onClick={() => setViewMode('chart')}
                className={viewMode === 'chart' ? 'wms-btn-primary text-[12.5px] py-1.5' : 'wms-btn-secondary text-[12.5px] py-1.5'}
              >
                Biểu đồ
              </button>
              <button
                type="button"
                onClick={() => setViewMode('table')}
                className={viewMode === 'table' ? 'wms-btn-primary text-[12.5px] py-1.5' : 'wms-btn-secondary text-[12.5px] py-1.5'}
              >
                Báo cáo
              </button>
            </div>
          </div>

          <div>
            <div className="text-[11px] font-bold uppercase tracking-wider text-[#626B7C] mb-2">
              Nhân viên bán hàng
            </div>
            <select
              value={staffFilter}
              onChange={(e) => setStaffFilter(e.target.value)}
              className="wms-input w-full text-[13px]"
            >
              <option value="">Tất cả nhân viên</option>
              {accounts.map((a) => (
                <option key={a.id} value={a.id}>
                  {a.full_name || a.username}
                </option>
              ))}
            </select>
          </div>

          <div>
            <div className="text-[11px] font-bold uppercase tracking-wider text-[#626B7C] mb-2">
              Khoảng thời gian
            </div>
            <div className="space-y-1">
              {(
                [
                  ['all', 'Toàn thời gian'],
                  ['today', 'Hôm nay'],
                  ['yesterday', 'Hôm qua'],
                  ['7d', '7 ngày qua'],
                  ['month', 'Tháng này'],
                  ['year', 'Năm nay'],
                  ['custom', 'Tùy chọn ngày'],
                ] as const
              ).map(([id, label]) => (
                <button
                  key={id}
                  type="button"
                  onClick={() => setDatePreset(id)}
                  className={`w-full text-left px-3 py-1.5 rounded-[8px] text-[13px] cursor-pointer ${
                    datePreset === id ? 'bg-[#161B26] text-white font-medium' : 'hover:bg-[#FAF9F5]'
                  }`}
                >
                  {label}
                </button>
              ))}
            </div>
            {datePreset === 'custom' && (
              <div className="mt-2.5 space-y-2">
                <input
                  type="date"
                  value={startDate}
                  onChange={(e) => setStartDate(e.target.value)}
                  className="wms-input w-full text-[12px]"
                />
                <input
                  type="date"
                  value={endDate}
                  onChange={(e) => setEndDate(e.target.value)}
                  className="wms-input w-full text-[12px]"
                />
              </div>
            )}
          </div>
        </div>

        <div className="flex-1 min-w-0 flex flex-col gap-4 overflow-auto">
          <div className="wms-card px-4 py-3 bg-[#FAF9F5] flex items-center justify-between">
            <div className="text-[13px] font-semibold text-[#444D5E]">
              Kết quả bán hàng hôm nay: <span className="text-[#161B26]">{todaySummary.count} đơn</span>
            </div>
            <div className="text-[16px] font-bold text-[#2563EB]">{formatMoney(todaySummary.revenue)}</div>
          </div>

          <div className="grid grid-cols-4 gap-3">
            <div className="wms-stat-strip px-4 py-3">
              <div className="text-[12px] text-[#626B7C]">Doanh Thu Thuần</div>
              <div className="text-[20px] font-bold text-[#2563EB] mt-0.5">{formatMoney(totalRevenue)}</div>
            </div>
            <div className="wms-stat-strip px-4 py-3">
              <div className="text-[12px] text-[#626B7C]">Số Lượng Đơn</div>
              <div className="text-[20px] font-bold mt-0.5">{formatNumber(filteredOrders.length)}</div>
            </div>
            <div className="wms-stat-strip px-4 py-3">
              <div className="text-[12px] text-[#626B7C]">Số Lượng Hàng Bán Ra</div>
              <div className="text-[20px] font-bold mt-0.5">{formatNumber(totalSoldQty)}</div>
            </div>
            <div className="wms-stat-strip px-4 py-3">
              <div className="text-[12px] text-[#626B7C]">Doanh Thu TB / Đơn</div>
              <div className="text-[20px] font-bold text-[#15803D] mt-0.5">{formatMoney(avgPerOrder)}</div>
            </div>
          </div>

          {viewMode === 'chart' ? (
            <div className="space-y-4">
              <div className="wms-card p-4 space-y-3">
                <div className="flex items-center justify-between">
                  <div className="text-[14.5px] font-bold">Doanh thu thuần theo ngày</div>
                  <span className="px-2.5 py-1 rounded-full bg-[#E8EFFE] text-[#2563EB] text-[12px] font-semibold">
                    {formatMoney(totalRevenue)}
                  </span>
                </div>
                {dailyTrend.length > 0 ? (
                  <div className="h-[170px] flex items-end gap-2 pt-3">
                    {dailyTrend.map(([day, val]) => (
                      <div key={day} className="flex-1 flex flex-col items-center gap-1 min-w-0">
                        <div className="text-[10.5px] text-[#444D5E] font-medium truncate w-full text-center">
                          {Math.round(val / 1000)}k
                        </div>
                        <div className="w-full h-[115px] bg-[#E8EFFE] rounded-t-[6px] flex items-end">
                          <div
                            style={{ height: `${Math.max(4, Math.round((val / maxDaily) * 100))}%` }}
                            className="w-full bg-[#2563EB] rounded-t-[6px]"
                          />
                        </div>
                        <div className="text-[10px] text-[#626B7C] truncate w-full text-center">{day.slice(5)}</div>
                      </div>
                    ))}
                  </div>
                ) : (
                  <div className="py-10 text-center text-[13px] text-[#626B7C]">Chưa có dữ liệu đơn hàng.</div>
                )}
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div className="wms-card p-4 space-y-2.5">
                  <div className="flex items-center justify-between">
                    <div className="text-[14px] font-bold">Top 10 hàng bán chạy</div>
                    <select
                      value={topProductMetric}
                      onChange={(e) => setTopProductMetric(e.target.value as 'revenue' | 'qty')}
                      className="wms-input text-[12px] py-1"
                    >
                      <option value="revenue">Theo doanh thu</option>
                      <option value="qty">Theo số lượng</option>
                    </select>
                  </div>
                  <div className="space-y-1.5">
                    {topProducts.map((p, i) => (
                      <div key={p.name} className="flex justify-between text-[12.5px]">
                        <span className="truncate">
                          {i + 1}. {p.name}
                        </span>
                        <span className="font-semibold text-[#2563EB] shrink-0 ml-2">
                          {topProductMetric === 'revenue' ? formatMoney(p.revenue) : `${p.qty} SP`}
                        </span>
                      </div>
                    ))}
                    {topProducts.length === 0 && (
                      <div className="py-6 text-center text-[12.5px] text-[#626B7C]">Chưa có dữ liệu.</div>
                    )}
                  </div>
                </div>

                <div className="wms-card p-4 space-y-2.5">
                  <div className="text-[14px] font-bold">Top 10 khách mua nhiều nhất</div>
                  <div className="space-y-1.5">
                    {topCustomers.map((c, i) => (
                      <div key={c.name} className="flex justify-between text-[12.5px]">
                        <span className="truncate">
                          {i + 1}. {c.name} ({c.count} đơn)
                        </span>
                        <span className="font-semibold text-[#15803D] shrink-0 ml-2">{formatMoney(c.total)}</span>
                      </div>
                    ))}
                    {topCustomers.length === 0 && (
                      <div className="py-6 text-center text-[12.5px] text-[#626B7C]">Chưa có dữ liệu.</div>
                    )}
                  </div>
                </div>
              </div>

              <div className="wms-card overflow-auto">
                <div className="px-4 py-2.5 border-b border-[#E5E2D9] bg-[#FAF9F5] text-[13px] font-bold text-[#444D5E]">
                  THỐNG KÊ DOANH SỐ TỪNG NHÂN VIÊN
                </div>
                <table className="w-full text-[12.5px] border-collapse">
                  <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9]">
                    <tr>
                      <th className="py-2 px-3 text-left w-[48px]">STT</th>
                      <th className="py-2 px-3 text-left">Nhân viên</th>
                      <th className="py-2 px-3 text-right">Số đơn</th>
                      <th className="py-2 px-3 text-right">SL bán</th>
                      <th className="py-2 px-3 text-right">Giảm giá</th>
                      <th className="py-2 px-3 text-right">Doanh thu VNĐ</th>
                      <th className="py-2 px-3 text-right">Tỷ trọng</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[#E5E2D9]">
                    {staffBreakdown.map((st, idx) => (
                      <tr key={st.name} className="hover:bg-[#FAF9F5]">
                        <td className="py-2 px-3 text-[#626B7C]">{idx + 1}</td>
                        <td className="py-2 px-3 font-medium">{st.name}</td>
                        <td className="py-2 px-3 text-right">{st.orders}</td>
                        <td className="py-2 px-3 text-right">{st.qty}</td>
                        <td className="py-2 px-3 text-right text-[#15803D]">{formatMoney(st.discount)}</td>
                        <td className="py-2 px-3 text-right font-semibold text-[#2563EB]">{formatMoney(st.revenue)}</td>
                        <td className="py-2 px-3 text-right text-[#626B7C]">
                          {totalRevenue > 0 ? `${Math.round((st.revenue / totalRevenue) * 100)}%` : '0%'}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          ) : (
            <div className="flex-1 min-h-0 wms-card overflow-auto">
              <table className="w-full text-[13px] border-collapse">
                <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
                  <tr>
                    <th className="py-2.5 px-3 text-left w-[48px]">STT</th>
                    <th className="py-2.5 px-3 text-left">Mã đơn hàng</th>
                    <th className="py-2.5 px-3 text-left">Khách hàng</th>
                    <th className="py-2.5 px-3 text-left">Người bán</th>
                    <th className="py-2.5 px-3 text-left">Thời gian tạo</th>
                    <th className="py-2.5 px-3 text-right">SL</th>
                    <th className="py-2.5 px-3 text-left">Coupon / Giảm giá</th>
                    <th className="py-2.5 px-3 text-right">Tổng tiền VNĐ</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E5E2D9]">
                  {filteredOrders.map((o, idx) => (
                    <tr
                      key={o.id}
                      onClick={() => setSelectedOrderId(o.id)}
                      onDoubleClick={() => setBillModalOrder(o)}
                      className={`cursor-pointer ${selectedOrderId === o.id ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                    >
                      <td className="py-2 px-3 text-[#626B7C]">{idx + 1}</td>
                      <td className="py-2 px-3 font-mono font-medium">{o.code || o.id}</td>
                      <td className="py-2 px-3">{o.customer_name || 'Khách lẻ'}</td>
                      <td className="py-2 px-3">{getOrderStaff(o)}</td>
                      <td className="py-2 px-3 text-[#626B7C]">{formatDateTime(o.created_at)}</td>
                      <td className="py-2 px-3 text-right">{getOrderItemCount(o)}</td>
                      <td className="py-2 px-3 text-[#15803D]">
                        {o.coupon_code ? `${o.coupon_code} (-${formatMoney(getOrderDiscount(o))})` : '—'}
                      </td>
                      <td className="py-2 px-3 text-right font-semibold text-[#2563EB]">
                        {formatMoney(getOrderTotal(o))}
                      </td>
                    </tr>
                  ))}
                  {filteredOrders.length === 0 && (
                    <tr>
                      <td colSpan={8} className="py-12 text-center text-[#626B7C]">
                        Chưa có đơn hàng nào.
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>

      {billModalOrder && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <div className="wms-card w-full max-w-[460px] overflow-hidden">
            <div className="px-5 py-3.5 border-b border-[#E5E2D9] flex items-center justify-between">
              <div className="font-bold text-[15px]">Hóa đơn {billModalOrder.code || billModalOrder.id}</div>
              <button type="button" onClick={() => setBillModalOrder(null)} className="cursor-pointer">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="p-5 wms-printable space-y-3 text-[12.5px]">
              <div className="text-center border-b border-dashed border-[#D0CCC0] pb-2">
                <div className="text-[16px] font-bold">HÓA ĐƠN BÁN HÀNG</div>
                <div className="text-[11.5px] text-[#626B7C]">{formatDateTime(billModalOrder.created_at)}</div>
              </div>
              <div className="space-y-1">
                <div className="flex justify-between">
                  <span className="text-[#626B7C]">Khách hàng:</span>
                  <span>{billModalOrder.customer_name || 'Khách lẻ'}</span>
                </div>
                <div className="flex justify-between">
                  <span className="text-[#626B7C]">Nhân viên:</span>
                  <span>{getOrderStaff(billModalOrder)}</span>
                </div>
              </div>
              <table className="w-full text-[12px] border-t border-b border-dashed border-[#D0CCC0]">
                <tbody>
                  {(billModalOrder.items || []).map((it, i) => (
                    <tr key={i}>
                      <td className="py-1">{it.name || it.sku}</td>
                      <td className="py-1 text-right">×{it.quantity}</td>
                      <td className="py-1 text-right font-medium">
                        {formatMoney(Number(it.unit_price || 0) * Number(it.quantity || 0))}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <div className="flex justify-between text-[15px] font-bold">
                <span>TỔNG THANH TOÁN</span>
                <span>{formatMoney(getOrderTotal(billModalOrder))}</span>
              </div>
            </div>
            <div className="px-5 py-3 border-t border-[#E5E2D9] flex justify-end gap-2">
              <button type="button" onClick={() => setBillModalOrder(null)} className="wms-btn-secondary">
                Đóng
              </button>
              <button type="button" onClick={() => window.print()} className="wms-btn-primary">
                <Printer className="w-4 h-4" />
                <span>In hóa đơn</span>
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

interface ConfigPageProps extends PageProps {
  onLicenseCleared?: (reason: string) => void;
  onLicenseUpdated?: () => void;
}

export function ConfigPage({ onNotify, onLicenseCleared, onLicenseUpdated }: ConfigPageProps) {
  const [tab, setTab] = useState<'device' | 'channel' | 'vietqr' | 'server'>('device');
  const [cfg, setCfg] = useState<AppConfig>(() => loadAppConfig());
  const [testing, setTesting] = useState(false);
  const [ports, setPorts] = useState<SerialPortInfo[]>([]);
  const [rfidStatus, setRfidStatus] = useState<RfidStatus | null>(null);
  const [recentTags, setRecentTags] = useState<Array<{ epc: string; rssi: number; source: string }>>([]);
  const [machineId, setMachineId] = useState('');
  const [licBusy, setLicBusy] = useState(false);
  const [, setLicTick] = useState(0);

  const refreshPorts = useCallback(async () => {
    const [p, st, mid] = await Promise.all([listRfidPorts(), getRfidStatus(), getMachineId()]);
    setPorts(p);
    if (st) setRfidStatus(st);
    setMachineId(mid);
  }, []);

  async function handleReverifyLicense() {
    setLicBusy(true);
    try {
      const res = await reverifyOnline();
      setLicTick((n) => n + 1);
      onNotify(res.message, !res.ok);
      if (res.revoked) {
        onLicenseCleared?.(res.message);
      } else if (res.ok) {
        onLicenseUpdated?.();
      }
    } finally {
      setLicBusy(false);
    }
  }

  async function handleDeactivateLicense() {
    if (!window.confirm('Hủy kích hoạt bản quyền trên máy Mac này và giải phóng slot?')) return;
    setLicBusy(true);
    try {
      const res = await deactivateOnline();
      onNotify(res.message);
      onLicenseCleared?.('Bản quyền trên máy đã được hủy. Vui lòng kích hoạt lại.');
    } finally {
      setLicBusy(false);
    }
  }

  useEffect(() => {
    void refreshPorts();
    const unsubStatus = subscribeRfidStatus((st) => setRfidStatus(st));
    const unsubTag = subscribeRfidTag((ev) => {
      setRecentTags((prev) => [ev, ...prev.filter((x) => x.epc !== ev.epc)].slice(0, 8));
    });
    return () => {
      unsubStatus();
      unsubTag();
    };
  }, [refreshPorts]);

  async function handleSave() {
    saveAppConfig(cfg);
    const st = await applyRfidConfig(cfg);
    if (st) setRfidStatus(st);
    onNotify('Đã lưu và áp dụng cấu hình.');
  }

  function handleUndo() {
    setCfg(loadAppConfig());
    onNotify('Đã hoàn tác về cấu hình đã lưu.');
  }

  async function handleReconnectRfid() {
    saveAppConfig(cfg);
    const st = await applyRfidConfig(cfg);
    if (st) {
      setRfidStatus(st);
      onNotify(st.message || 'Đã cập nhật kết nối RFID.');
    }
  }

  async function handleStopRfid() {
    const st = await stopRfid();
    if (st) {
      setRfidStatus(st);
      onNotify('Đã ngắt kết nối thiết bị RFID.');
    }
  }

  async function handlePing() {
    setTesting(true);
    try {
      await api.ping(cfg.apiUrl);
      onNotify('Kết nối máy chủ dữ liệu thành công.');
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không thể kết nối máy chủ.', true);
    } finally {
      setTesting(false);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26]">Cấu hình</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Thiết lập thiết bị RFID (Serial COM), kênh bán hàng, VietQR, thuế VAT và máy chủ dữ liệu.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" onClick={handleUndo} className="wms-btn-secondary">
            <RotateCcw className="w-4 h-4" />
            <span>Hoàn tác</span>
          </button>
          <button type="button" onClick={() => void handleSave()} className="wms-btn-primary">
            <Save className="w-4 h-4" />
            <span>Lưu cấu hình</span>
          </button>
        </div>
      </div>

      <div className="flex gap-2">
        {(
          [
            ['device', 'Thiết bị RFID'],
            ['channel', 'Tích hợp bán hàng'],
            ['vietqr', 'VietQR & Hóa đơn'],
            ['server', 'Máy chủ dữ liệu'],
          ] as const
        ).map(([id, label]) => (
          <button
            key={id}
            type="button"
            onClick={() => setTab(id)}
            className={tab === id ? 'wms-btn-primary' : 'wms-btn-secondary'}
          >
            {label}
          </button>
        ))}
      </div>

      <div className="flex-1 min-h-0 overflow-auto">
        {tab === 'server' && (
          <div className="wms-card p-6 max-w-[680px] space-y-4">
            <div className="text-[15px] font-bold">Máy chủ dữ liệu (API Base URL)</div>
            <div className="flex gap-2">
              <input
                type="text"
                value={cfg.apiUrl}
                onChange={(e) => setCfg({ ...cfg, apiUrl: e.target.value })}
                className="wms-input flex-1 font-mono text-[13px]"
                placeholder="http://221.132.21.178:8088/api/v1"
              />
              <button type="button" disabled={testing} onClick={() => void handlePing()} className="wms-btn-secondary shrink-0">
                {testing ? 'Đang kiểm tra...' : 'Kiểm tra kết nối'}
              </button>
            </div>
            <div>
              <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Tên cửa hàng hiển thị trên hóa đơn</label>
              <input
                type="text"
                value={cfg.storeName}
                onChange={(e) => setCfg({ ...cfg, storeName: e.target.value })}
                className="wms-input w-full"
              />
            </div>
          </div>
        )}

        {tab === 'vietqr' && (
          <div className="grid grid-cols-12 gap-4 max-w-[920px]">
            <div className="col-span-7 wms-card p-6 space-y-4">
              <div className="text-[15px] font-bold">Tài khoản nhận chuyển khoản VietQR & Thuế VAT</div>
              <div>
                <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Thuế suất VAT (%)</label>
                <input
                  type="number"
                  min={0}
                  max={100}
                  step={0.5}
                  value={cfg.vatPercent}
                  onChange={(e) => setCfg({ ...cfg, vatPercent: Math.max(0, Math.min(100, Number(e.target.value) || 0)) })}
                  className="wms-input w-[160px]"
                />
              </div>
              <div>
                <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Ngân hàng thụ hưởng</label>
                <select
                  value={cfg.bankBin}
                  onChange={(e) => {
                    const bank = VIETQR_BANKS.find((b) => b.bin === e.target.value);
                    setCfg({ ...cfg, bankBin: e.target.value, bankShortName: bank?.shortName || '' });
                  }}
                  className="wms-input w-full"
                >
                  {VIETQR_BANKS.map((b) => (
                    <option key={b.bin} value={b.bin}>
                      {b.shortName}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Số tài khoản ngân hàng</label>
                <input
                  type="text"
                  value={cfg.bankAccountNo}
                  onChange={(e) => setCfg({ ...cfg, bankAccountNo: e.target.value })}
                  className="wms-input w-full font-mono"
                />
              </div>
              <div>
                <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Tên chủ tài khoản</label>
                <input
                  type="text"
                  value={cfg.bankAccountName}
                  onChange={(e) => setCfg({ ...cfg, bankAccountName: e.target.value.toUpperCase() })}
                  className="wms-input w-full uppercase"
                />
              </div>
            </div>

            <div className="col-span-5 wms-card p-6 flex flex-col items-center justify-center text-center space-y-3">
              <div className="text-[14px] font-bold">Xem trước mã VietQR</div>
              {cfg.bankBin && cfg.bankAccountNo ? (
                <img
                  src={`https://img.vietqr.io/image/${encodeURIComponent(cfg.bankBin)}-${encodeURIComponent(cfg.bankAccountNo)}-compact2.png?amount=100000&addInfo=WMS-TEST&accountName=${encodeURIComponent(cfg.bankAccountName || '')}`}
                  alt="VietQR Sample"
                  className="w-[220px] h-[220px] object-contain border border-[#E5E2D9] rounded-[10px]"
                />
              ) : (
                <div className="text-[12.5px] text-[#626B7C] py-12">
                  Chọn ngân hàng và nhập số tài khoản để xem mã QR mẫu.
                </div>
              )}
            </div>
          </div>
        )}

        {tab === 'channel' && (
          <div className="wms-card p-6 max-w-[680px] space-y-4">
            <div className="text-[15px] font-bold">Tích hợp kênh bán hàng</div>
            <div>
              <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Chế độ kênh bán hàng</label>
              <select
                value={cfg.salesChannel}
                onChange={(e) => setCfg({ ...cfg, salesChannel: e.target.value as AppConfig['salesChannel'] })}
                className="wms-input w-full"
              >
                <option value="NONE">Không kết nối (Độc lập)</option>
                <option value="KIOTVIET">KiotViet</option>
                <option value="NHANH">Nhanh.vn</option>
                <option value="HARAVAN">Haravan</option>
                <option value="SAPO">Sapo</option>
              </select>
            </div>
            {cfg.salesChannel !== 'NONE' && (
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Retailer / Domain</label>
                  <input
                    type="text"
                    value={cfg.channelDomain}
                    onChange={(e) => setCfg({ ...cfg, channelDomain: e.target.value })}
                    className="wms-input w-full"
                  />
                </div>
                <div>
                  <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Client ID / App ID</label>
                  <input
                    type="text"
                    value={cfg.channelClientId}
                    onChange={(e) => setCfg({ ...cfg, channelClientId: e.target.value })}
                    className="wms-input w-full"
                  />
                </div>
                <div>
                  <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Secret / Access Token</label>
                  <input
                    type="password"
                    value={cfg.channelSecret}
                    onChange={(e) => setCfg({ ...cfg, channelSecret: e.target.value })}
                    className="wms-input w-full"
                  />
                </div>
                <div>
                  <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Chi nhánh / Kho mặc định</label>
                  <input
                    type="text"
                    value={cfg.channelBranch}
                    onChange={(e) => setCfg({ ...cfg, channelBranch: e.target.value })}
                    className="wms-input w-full"
                  />
                </div>
              </div>
            )}
          </div>
        )}

        {tab === 'device' && (
          <div className="grid grid-cols-12 gap-4 max-w-[980px]">
            <div className="col-span-7 wms-card p-6 space-y-4">
              <div className="flex items-center justify-between">
                <div className="text-[15px] font-bold text-[#161B26]">Thiết bị RFID (Serial COM)</div>
                <button type="button" onClick={() => void refreshPorts()} className="wms-btn-secondary text-[12px] py-1 px-2.5">
                  <RefreshCw className="w-3.5 h-3.5" />
                  <span>Quét cổng</span>
                </button>
              </div>

              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">
                    Cổng bàn đọc RFID (Chainway COM)
                  </label>
                  <select
                    value={cfg.rfidReaderPort}
                    onChange={(e) => setCfg({ ...cfg, rfidReaderPort: e.target.value })}
                    className="wms-input w-full text-[12.5px]"
                  >
                    <option value="AUTO">Tự động dò (AUTO)</option>
                    <option value="NONE">Không sử dụng (NONE)</option>
                    {ports.map((p) => (
                      <option key={p.port_name} value={p.port_name}>
                        {p.port_name} — {p.description}
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">
                    Cổng máy cầm tay (Virtual COM)
                  </label>
                  <select
                    value={cfg.rfidScannerPort}
                    onChange={(e) => setCfg({ ...cfg, rfidScannerPort: e.target.value })}
                    className="wms-input w-full text-[12.5px]"
                  >
                    <option value="AUTO">Tự động dò (AUTO)</option>
                    <option value="NONE">Không sử dụng (NONE)</option>
                    {ports.map((p) => (
                      <option key={p.port_name} value={p.port_name}>
                        {p.port_name} — {p.description}
                      </option>
                    ))}
                  </select>
                </div>
              </div>

              <div>
                <div className="flex justify-between text-[12.5px] font-semibold text-[#444D5E] mb-1">
                  <span>Công suất phát</span>
                  <span className="text-[#2563EB]">{cfg.rfidPowerDbm} dBm</span>
                </div>
                <input
                  type="range"
                  min={5}
                  max={30}
                  value={cfg.rfidPowerDbm}
                  onChange={(e) => setCfg({ ...cfg, rfidPowerDbm: Number(e.target.value) })}
                  className="w-full"
                />
              </div>

              <div>
                <div className="flex justify-between text-[12.5px] font-semibold text-[#444D5E] mb-1">
                  <span>Bộ lọc RSSI (0 = tắt lọc)</span>
                  <span className="text-[#2563EB]">{cfg.rfidRssiFilter} dBm</span>
                </div>
                <input
                  type="range"
                  min={0}
                  max={100}
                  value={cfg.rfidRssiFilter}
                  onChange={(e) => setCfg({ ...cfg, rfidRssiFilter: Number(e.target.value) })}
                  className="w-full"
                />
              </div>

              <label className="flex items-center gap-2 text-[13px] cursor-pointer">
                <input
                  type="checkbox"
                  checked={cfg.rfidBeep}
                  onChange={(e) => setCfg({ ...cfg, rfidBeep: e.target.checked })}
                />
                <span>Âm báo quét thẻ (Beep)</span>
              </label>

              <div className="flex gap-2 pt-1">
                <button type="button" onClick={() => void handleReconnectRfid()} className="wms-btn-primary">
                  Kết nối / Áp dụng ngay
                </button>
                <button type="button" onClick={() => void handleStopRfid()} className="wms-btn-danger">
                  Ngắt kết nối
                </button>
              </div>
            </div>

            <div className="col-span-5 wms-card p-6 space-y-4">
              <div className="text-[15px] font-bold text-[#161B26]">Trạng thái kết nối</div>
              <div className="space-y-2 text-[13px]">
                <div className="flex items-center justify-between">
                  <span className="text-[#444D5E]">Bàn đọc RFID:</span>
                  <span
                    className={`px-2 py-0.5 rounded text-[11.5px] font-semibold ${
                      rfidStatus?.reader_connected
                        ? 'bg-[#E1F4E8] text-[#15803D]'
                        : 'bg-[#FAF9F5] text-[#626B7C] border border-[#E5E2D9]'
                    }`}
                  >
                    {rfidStatus?.reader_connected ? rfidStatus.reader_port : 'Chưa kết nối'}
                  </span>
                </div>
                <div className="flex items-center justify-between">
                  <span className="text-[#444D5E]">Máy cầm tay COM:</span>
                  <span
                    className={`px-2 py-0.5 rounded text-[11.5px] font-semibold ${
                      rfidStatus?.scanner_connected
                        ? 'bg-[#E1F4E8] text-[#15803D]'
                        : 'bg-[#FAF9F5] text-[#626B7C] border border-[#E5E2D9]'
                    }`}
                  >
                    {rfidStatus?.scanner_connected ? rfidStatus.scanner_port : 'Chưa kết nối'}
                  </span>
                </div>
                {rfidStatus?.message && (
                  <div className="text-[12px] text-[#626B7C] pt-1">{rfidStatus.message}</div>
                )}
              </div>

              <div className="border-t border-[#E5E2D9] pt-3 space-y-2">
                <div className="text-[12.5px] font-semibold text-[#444D5E]">
                  Kiểm tra quét thẻ trực tiếp ({recentTags.length})
                </div>
                <div className="max-h-[180px] overflow-auto bg-[#FAF9F5] border border-[#E5E2D9] rounded-[8px] p-2 font-mono text-[11.5px] space-y-1">
                  {recentTags.map((t) => (
                    <div key={t.epc} className="flex justify-between bg-white px-2 py-1 rounded border border-[#E5E2D9]">
                      <span>{t.epc}</span>
                      <span className="text-[#626B7C]">{t.rssi !== 0 ? `${t.rssi} dBm` : t.source}</span>
                    </div>
                  ))}
                  {recentTags.length === 0 && (
                    <div className="text-[#626B7C] font-sans text-[12px] p-2">
                      Đặt thẻ RFID lên bàn đọc để kiểm tra tín hiệu.
                    </div>
                  )}
                </div>
              </div>

              <div className="border-t border-[#E5E2D9] pt-3 space-y-2.5">
                <div className="text-[14px] font-bold text-[#161B26]">Bản quyền ứng dụng</div>
                {(() => {
                  const cert = getCurrentCertificate();
                  const tierInfo = getLicenseTierInfo(cert);
                  return (
                    <div className="text-[12.5px] text-[#444D5E] space-y-1 bg-[#FAF9F5] border border-[#E5E2D9] rounded-[8px] p-3">
                      <div>
                        Gói bản quyền: <strong className="text-[#C2410C]">{tierInfo.packageName}</strong>
                      </div>
                      <div>
                        Khách hàng: <strong>{cert?.customerName || '—'}</strong> · Key:{' '}
                        <span className="font-mono">{getMaskedLicenseKey(cert)}</span>
                      </div>
                      <div>
                        Mã máy: <span className="font-mono font-semibold">{machineId || '—'}</span>
                      </div>
                      <div>
                        Hạn dùng: <strong>{cert?.expiresAt || '—'}</strong> ·{' '}
                        <span className={isOfflineGraceMode() ? 'text-[#A64907]' : 'text-[#15803D]'}>
                          {isOfflineGraceMode() ? 'Offline tạm thời' : 'Đã xác thực online'}
                        </span>
                      </div>
                    </div>
                  );
                })()}
                <div className="flex gap-2">
                  <button
                    type="button"
                    disabled={licBusy}
                    onClick={() => void handleReverifyLicense()}
                    className="wms-btn-secondary flex-1 text-[12px]"
                  >
                    Xác thực online
                  </button>
                  <button
                    type="button"
                    disabled={licBusy}
                    onClick={() => void handleDeactivateLicense()}
                    className="wms-btn-danger flex-1 text-[12px]"
                  >
                    Đổi key / Hủy kích hoạt
                  </button>
                </div>
              </div>
            </div>
          </div>
        )}
      </div>
    </div>
  );
}

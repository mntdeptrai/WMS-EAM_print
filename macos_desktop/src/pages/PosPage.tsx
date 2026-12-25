import {
  Check,
  History,
  Plus,
  Printer,
  Receipt,
  RefreshCw,
  RotateCcw,
  Search,
  Trash2,
  X,
} from 'lucide-react';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  api,
  formatDateTime,
  formatMoney,
  getItemPrice,
  loadAppConfig,
} from '../services/api';
import { subscribeRfidTag } from '../services/rfid';
import type {
  AccountInfo,
  SalesReturnRecord,
  WmsAsset,
  WmsCustomer,
  WmsItem,
} from '../types';

interface PosPageProps {
  account: AccountInfo;
  onNotify: (msg: string, isError?: boolean) => void;
}

interface CartLine {
  item: WmsItem;
  qty: number;
  unitPrice: number;
  epcs: string[];
}

interface BillPreviewState {
  code: string;
  createdAt: string;
  isDraft: boolean;
  confirmCheckout: boolean;
  customerName: string;
  salespersonName: string;
  couponCode: string;
  items: CartLine[];
  subtotal: number;
  discount: number;
  vatPercent: number;
  vatAmount: number;
  total: number;
}

function buildCustomerCode(): string {
  const now = new Date();
  const pad = (n: number) => String(n).padStart(2, '0');
  return `KH-${String(now.getFullYear()).slice(-2)}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`;
}

export function PosPage({ account, onNotify }: PosPageProps) {
  const [mode, setMode] = useState<'pos' | 'return'>('pos');
  const [items, setItems] = useState<WmsItem[]>([]);
  const [assets, setAssets] = useState<WmsAsset[]>([]);
  const [customers, setCustomers] = useState<WmsCustomer[]>([]);
  const [scanQuery, setScanQuery] = useState('');
  const [showPicker, setShowPicker] = useState(false);

  const [cart, setCart] = useState<CartLine[]>([]);
  const [selectedSku, setSelectedSku] = useState<string>('');
  const [customerId, setCustomerId] = useState('');
  const [customerSearch, setCustomerSearch] = useState('');
  const [showCustomerDropdown, setShowCustomerDropdown] = useState(false);
  const [paymentMethod, setPaymentMethod] = useState('CASH');

  const [couponInput, setCouponInput] = useState('');
  const [appliedCoupon, setAppliedCoupon] = useState('');
  const [discountAmount, setDiscountAmount] = useState(0);
  const [couponInfo, setCouponInfo] = useState<{ text: string; tone: 'ok' | 'err' | 'muted' } | null>(null);
  const [manualCouponOverride, setManualCouponOverride] = useState(false);

  const [editQtyLine, setEditQtyLine] = useState<{ sku: string; name: string; qty: string } | null>(null);
  const [showAddCustomer, setShowAddCustomer] = useState(false);
  const [newCustomer, setNewCustomer] = useState({ code: buildCustomerCode(), name: '', phone: '', address: '', notes: '' });
  const [billPreview, setBillPreview] = useState<BillPreviewState | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const [returnCart, setReturnCart] = useState<CartLine[]>([]);
  const [selectedReturnSku, setSelectedReturnSku] = useState('');
  const [returnScanQuery, setReturnScanQuery] = useState('');
  const [returnReason, setReturnReason] = useState('');
  const [showReturnReasonModal, setShowReturnReasonModal] = useState(false);
  const [showReturnHistory, setShowReturnHistory] = useState(false);
  const [returnHistory, setReturnHistory] = useState<SalesReturnRecord[]>([]);

  const scanInputRef = useRef<HTMLInputElement | null>(null);
  const cfg = loadAppConfig();

  const loadSeqRef = useRef(0);

  const loadData = useCallback(async () => {
    const seq = ++loadSeqRef.current;
    try {
      const [its, assts, custs] = await Promise.all([
        api.getItems(),
        api.getAssets().catch(() => [] as WmsAsset[]),
        api.getCustomers().catch(() => [] as WmsCustomer[]),
      ]);
      if (seq !== loadSeqRef.current) return;
      setItems(its);
      setAssets(assts);
      setCustomers(custs);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được dữ liệu bán hàng.', true);
    }
  }, [onNotify]);

  useEffect(() => {
    void loadData();
  }, [loadData]);

  const rfidHandlerRef = useRef<(epc: string) => void>(() => {});
  rfidHandlerRef.current = (epc: string) => {
    if (submitting || billPreview !== null || showReturnReasonModal) return;
    handleScanSubmit(epc, mode === 'return');
  };

  useEffect(() => {
    return subscribeRfidTag((ev) => {
      rfidHandlerRef.current(ev.epc);
    });
  }, []);

  const stockBySku = useMemo(() => {
    const map = new Map<string, number>();
    for (const a of assets) {
      if ((a.status || '').toUpperCase() === 'IN_STOCK' && a.sku) {
        const key = a.sku.toUpperCase();
        map.set(key, (map.get(key) || 0) + 1);
      }
    }
    return map;
  }, [assets]);

  function getAvailableStock(item: WmsItem): number {
    const fromAssets = stockBySku.get((item.sku || '').toUpperCase()) || 0;
    const fromItem = Number(item.total_stock ?? item.stock ?? 0) || 0;
    return Math.max(fromAssets, fromItem);
  }

  const filteredItems = useMemo(() => {
    const q = scanQuery.trim().toLowerCase();
    if (!q) return items.slice(0, 12);
    return items
      .filter(
        (it) =>
          (it.name || '').toLowerCase().includes(q) ||
          (it.sku || '').toLowerCase().includes(q) ||
          (it.barcode || '').toLowerCase().includes(q)
      )
      .slice(0, 15);
  }, [items, scanQuery]);

  const filteredReturnItems = useMemo(() => {
    const q = returnScanQuery.trim().toLowerCase();
    if (!q) return items.slice(0, 10);
    return items
      .filter(
        (it) =>
          (it.name || '').toLowerCase().includes(q) ||
          (it.sku || '').toLowerCase().includes(q) ||
          (it.barcode || '').toLowerCase().includes(q)
      )
      .slice(0, 12);
  }, [items, returnScanQuery]);

  const filteredCustomers = useMemo(() => {
    const q = customerSearch.trim().toLowerCase();
    if (!q) return customers;
    return customers.filter(
      (c) =>
        (c.name || '').toLowerCase().includes(q) ||
        (c.code || '').toLowerCase().includes(q) ||
        (c.phone || '').toLowerCase().includes(q)
    );
  }, [customers, customerSearch]);

  const selectedCustomer = useMemo(
    () => customers.find((c) => c.id === customerId) || null,
    [customers, customerId]
  );

  function addItemToCart(item: WmsItem, epc?: string) {
    const price = getItemPrice(item);
    setCart((prev) => {
      const idx = prev.findIndex((c) => c.item.id === item.id || c.item.sku === item.sku);
      if (idx >= 0) {
        const cur = prev[idx];
        if (epc && cur.epcs.includes(epc)) return prev;
        const copy = [...prev];
        copy[idx] = {
          ...cur,
          qty: cur.qty + 1,
          epcs: epc ? [...cur.epcs, epc] : cur.epcs,
        };
        return copy;
      }
      return [...prev, { item, qty: 1, unitPrice: price, epcs: epc ? [epc] : [] }];
    });
    setSelectedSku(item.sku);
  }

  function addItemToReturn(item: WmsItem, epc?: string) {
    const price = getItemPrice(item);
    setReturnCart((prev) => {
      const idx = prev.findIndex((c) => c.item.id === item.id || c.item.sku === item.sku);
      if (idx >= 0) {
        const cur = prev[idx];
        const copy = [...prev];
        copy[idx] = {
          ...cur,
          qty: cur.qty + 1,
          epcs: epc && !cur.epcs.includes(epc) ? [...cur.epcs, epc] : cur.epcs,
        };
        return copy;
      }
      return [...prev, { item, qty: 1, unitPrice: price, epcs: epc ? [epc] : [] }];
    });
    setSelectedReturnSku(item.sku);
  }

  function handleScanSubmit(raw: string, isReturn = false) {
    const q = raw.trim();
    if (!q) return;
    const upper = q.toUpperCase();
    const asset = assets.find(
      (a) => (a.epc || a.rfid_epc || '').toUpperCase() === upper
    );
    if (asset) {
      const matched = items.find(
        (it) => it.id === asset.item_id || (it.sku || '').toUpperCase() === (asset.sku || '').toUpperCase()
      );
      if (matched) {
        if (isReturn) addItemToReturn(matched, upper);
        else addItemToCart(matched, upper);
        if (isReturn) setReturnScanQuery('');
        else setScanQuery('');
        setShowPicker(false);
        return;
      }
    }

    const exact = items.find(
      (it) =>
        (it.sku || '').toUpperCase() === upper ||
        (it.barcode || '').toUpperCase() === upper
    );
    if (exact) {
      if (isReturn) addItemToReturn(exact);
      else addItemToCart(exact);
      if (isReturn) setReturnScanQuery('');
      else setScanQuery('');
      setShowPicker(false);
      return;
    }

    const first = (isReturn ? filteredReturnItems : filteredItems)[0];
    if (first) {
      if (isReturn) addItemToReturn(first);
      else addItemToCart(first);
      if (isReturn) setReturnScanQuery('');
      else setScanQuery('');
      setShowPicker(false);
      return;
    }

    onNotify(`Không tìm thấy sản phẩm hoặc thẻ "${q}".`, true);
  }

  const totalQty = cart.reduce((sum, l) => sum + l.qty, 0);
  const subtotal = cart.reduce((sum, l) => sum + l.unitPrice * l.qty, 0);
  const afterDiscount = Math.max(0, subtotal - discountAmount);
  const vatPercent = Math.max(0, Number(cfg.vatPercent || 0));
  const vatAmount = vatPercent > 0 ? Math.round((afterDiscount * vatPercent) / 100) : 0;
  const total = afterDiscount + vatAmount;

  const couponPayloadItems = useMemo(
    () =>
      cart.map((c) => ({
        item_id: c.item.id,
        sku: c.item.sku,
        name: c.item.name,
        quantity: c.qty,
        unit_price: c.unitPrice,
        epcs: c.epcs,
      })),
    [cart]
  );

  useEffect(() => {
    let cancelled = false;
    if (cart.length === 0) {
      setDiscountAmount(0);
      setAppliedCoupon('');
      setCouponInfo(null);
      setManualCouponOverride(false);
      return;
    }

    async function syncCoupon() {
      try {
        if (manualCouponOverride && appliedCoupon) {
          const res = await api.validateCoupon({
            code: appliedCoupon,
            items: couponPayloadItems,
            customer_id: customerId || undefined,
          });
          if (cancelled) return;
          if (res.valid) {
            setDiscountAmount(Number(res.discount_amount || 0));
            setCouponInfo({
              text: `Đang áp dụng ${res.code || appliedCoupon}: -${formatMoney(res.discount_amount)}`,
              tone: 'ok',
            });
          } else {
            setDiscountAmount(0);
            setCouponInfo({ text: res.error || 'Mã giảm giá không còn hợp lệ.', tone: 'err' });
          }
        } else if (!manualCouponOverride) {
          const res = await api.getBestCoupon({
            items: couponPayloadItems,
            customer_id: customerId || undefined,
          });
          if (cancelled) return;
          if (res.found && res.code && Number(res.discount_amount || 0) > 0) {
            setAppliedCoupon(res.code);
            setCouponInput(res.code);
            setDiscountAmount(Number(res.discount_amount || 0));
            setCouponInfo({
              text: `Tự động áp dụng ${res.code}: -${formatMoney(res.discount_amount)}`,
              tone: 'ok',
            });
          } else {
            setAppliedCoupon('');
            setDiscountAmount(0);
            setCouponInfo(null);
          }
        }
      } catch {
      }
    }

    void syncCoupon();
    return () => {
      cancelled = true;
    };
  }, [cart.length, couponPayloadItems, customerId, manualCouponOverride, appliedCoupon]);

  async function handleApplyCoupon() {
    const code = couponInput.trim().toUpperCase();
    if (!code) {
      setAppliedCoupon('');
      setDiscountAmount(0);
      setManualCouponOverride(true);
      setCouponInfo(null);
      return;
    }
    if (cart.length === 0) {
      onNotify('Giỏ hàng đang trống.', true);
      return;
    }
    try {
      const res = await api.validateCoupon({
        code,
        items: couponPayloadItems,
        customer_id: customerId || undefined,
      });
      if (res.valid) {
        setAppliedCoupon(res.code || code);
        setCouponInput(res.code || code);
        setDiscountAmount(Number(res.discount_amount || 0));
        setManualCouponOverride(true);
        setCouponInfo({
          text: `Đã áp dụng ${res.code || code}: -${formatMoney(res.discount_amount)}`,
          tone: 'ok',
        });
      } else {
        setAppliedCoupon('');
        setDiscountAmount(0);
        setManualCouponOverride(true);
        setCouponInfo({ text: res.error || 'Mã coupon không hợp lệ.', tone: 'err' });
      }
    } catch (err) {
      setCouponInfo({
        text: err instanceof Error ? err.message : 'Không kiểm tra được mã coupon.',
        tone: 'err',
      });
    }
  }

  function handleClearCoupon() {
    setCouponInput('');
    setAppliedCoupon('');
    setDiscountAmount(0);
    setManualCouponOverride(true);
    setCouponInfo({ text: 'Đã gỡ mã giảm giá.', tone: 'muted' });
  }

  function handleRemoveSelected() {
    if (!selectedSku) return;
    setCart((prev) => prev.filter((c) => c.item.sku !== selectedSku));
    setSelectedSku('');
  }

  function handleClearCart() {
    setCart([]);
    setSelectedSku('');
    setCouponInput('');
    setAppliedCoupon('');
    setDiscountAmount(0);
    setManualCouponOverride(false);
    setCouponInfo(null);
  }

  function openBillPreview(confirmCheckout: boolean) {
    if (cart.length === 0) {
      onNotify('Giỏ hàng đang trống.', true);
      return;
    }
    const now = new Date();
    const pad = (n: number) => String(n).padStart(2, '0');
    const draftCode = `HD-${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`;
    setBillPreview({
      code: draftCode,
      createdAt: formatDateTime(now.toISOString()),
      isDraft: true,
      confirmCheckout,
      customerName: selectedCustomer ? selectedCustomer.name : 'Khách lẻ',
      salespersonName: account.full_name || account.username,
      couponCode: appliedCoupon,
      items: cart,
      subtotal,
      discount: discountAmount,
      vatPercent,
      vatAmount,
      total,
    });
  }

  async function handleConfirmCheckout() {
    if (!billPreview) return;
    setSubmitting(true);
    try {
      const res = await api.posCheckout({
        items: billPreview.items.map((l) => ({
          item_id: l.item.id,
          sku: l.item.sku,
          name: l.item.name,
          quantity: l.qty,
          unit_price: l.unitPrice,
          epcs: l.epcs,
        })),
        total_amount: billPreview.total,
        customer_id: customerId,
        customer_name: billPreview.customerName,
        coupon_code: billPreview.couponCode,
        account_id: account.id,
        salesperson_name: account.full_name || account.username,
        vat_percent: billPreview.vatPercent,
        payment_method: paymentMethod,
      });
      const soldEpcSet = new Set(
        billPreview.items.flatMap((l) => l.epcs.map((e) => e.trim().toUpperCase())),
      );
      if (soldEpcSet.size > 0) {
        loadSeqRef.current += 1;
        setAssets((prev) =>
          prev.map((a) => {
            const epc = (a.epc || a.rfid_epc || '').trim().toUpperCase();
            return soldEpcSet.has(epc) ? { ...a, status: 'SOLD' } : a;
          }),
        );
      }
      const finalCode = String(res?.code ?? res?.order_code ?? billPreview.code);
      onNotify(`Thanh toán thành công hóa đơn ${finalCode}.`);
      setBillPreview({
        ...billPreview,
        code: finalCode,
        isDraft: false,
        confirmCheckout: false,
      });
      handleClearCart();
      void loadData();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Thanh toán thất bại.', true);
    } finally {
      setSubmitting(false);
    }
  }

  async function handleSaveQuickCustomer(e: React.FormEvent) {
    e.preventDefault();
    if (!newCustomer.code.trim() || !newCustomer.name.trim()) {
      onNotify('Vui lòng nhập Mã KH và Tên khách hàng.', true);
      return;
    }
    try {
      const res = await api.createCustomer({
        code: newCustomer.code.trim().toUpperCase(),
        name: newCustomer.name.trim(),
        phone: newCustomer.phone.trim(),
        address: newCustomer.address.trim(),
        notes: newCustomer.notes.trim(),
      });
      const updated = await api.getCustomers();
      setCustomers(updated);
      const createdId =
        (res && typeof res === 'object' && 'id' in res ? String(res.id) : '') ||
        updated.find((c) => c.code === newCustomer.code.trim().toUpperCase())?.id ||
        '';
      if (createdId) setCustomerId(createdId);
      setShowAddCustomer(false);
      setNewCustomer({ code: buildCustomerCode(), name: '', phone: '', address: '', notes: '' });
      onNotify('Đã thêm khách hàng mới.');
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không thêm được khách hàng.', true);
    }
  }

  async function openReturnHistory() {
    try {
      const rows = await api.getSalesReturns();
      setReturnHistory(rows);
      setShowReturnHistory(true);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được lịch sử hoàn hàng.', true);
    }
  }

  async function handleConfirmReturn() {
    if (returnCart.length === 0) return;
    setSubmitting(true);
    try {
      const totalReturn = returnCart.reduce((s, l) => s + l.unitPrice * l.qty, 0);
      await api.posReturn({
        items: returnCart.map((l) => ({
          item_id: l.item.id,
          sku: l.item.sku,
          name: l.item.name,
          quantity: l.qty,
          unit_price: l.unitPrice,
          epcs: l.epcs,
        })),
        total_amount: totalReturn,
        reason: returnReason.trim() || 'Khách trả hàng',
        account_id: account.id,
        salesperson_name: account.full_name || account.username,
      });
      const returnedEpcSet = new Set(
        returnCart.flatMap((l) => l.epcs.map((e) => e.trim().toUpperCase())),
      );
      if (returnedEpcSet.size > 0) {
        loadSeqRef.current += 1;
        setAssets((prev) =>
          prev.map((a) => {
            const epc = (a.epc || a.rfid_epc || '').trim().toUpperCase();
            return returnedEpcSet.has(epc) ? { ...a, status: 'IN_STOCK' } : a;
          }),
        );
      }
      onNotify('Đã xác nhận hoàn hàng thành công.');
      setReturnCart([]);
      setSelectedReturnSku('');
      setReturnReason('');
      setShowReturnReasonModal(false);
      void loadData();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Hoàn hàng thất bại.', true);
    } finally {
      setSubmitting(false);
    }
  }

  if (mode === 'return') {
    const totalReturnQty = returnCart.reduce((s, l) => s + l.qty, 0);
    const totalReturnMoney = returnCart.reduce((s, l) => s + l.unitPrice * l.qty, 0);

    return (
      <div className="h-full flex flex-col gap-4">
        <div className="flex items-start justify-between gap-4">
          <div>
            <h1 className="text-[22px] font-bold text-[#161B26] leading-tight">Hoàn hàng</h1>
            <p className="text-[13px] text-[#626B7C] mt-0.5">
              Quét mã sản phẩm hoặc thẻ RFID để tạo phiếu hoàn trả về kho.
            </p>
          </div>
          <div className="flex items-center gap-2">
            <button type="button" onClick={openReturnHistory} className="wms-btn-secondary">
              <History className="w-4 h-4" />
              <span>Lịch sử hoàn</span>
            </button>
            <button type="button" onClick={() => setMode('pos')} className="wms-btn-primary">
              <span>Quay lại bán hàng</span>
            </button>
          </div>
        </div>

        <div className="flex-1 min-h-0 flex gap-5">
          <div className="flex-1 min-w-0 wms-card flex flex-col overflow-hidden">
            <div className="p-3.5 border-b border-[#E5E2D9] relative">
              <div className="flex gap-2">
                <div className="relative flex-1">
                  <Search className="w-4 h-4 text-[#626B7C] absolute left-3 top-1/2 -translate-y-1/2" />
                  <input
                    type="text"
                    value={returnScanQuery}
                    onChange={(e) => setReturnScanQuery(e.target.value)}
                    onKeyDown={(e) => {
                      if (e.key === 'Enter') {
                        e.preventDefault();
                        handleScanSubmit(returnScanQuery, true);
                      }
                    }}
                    placeholder="Quét mã vạch, nhập SKU hoặc tìm sản phẩm hoàn..."
                    className="wms-input w-full pl-9"
                  />
                </div>
                <button
                  type="button"
                  onClick={() => handleScanSubmit(returnScanQuery, true)}
                  className="wms-btn-primary"
                >
                  <Plus className="w-4 h-4" />
                  <span>Thêm</span>
                </button>
              </div>
              {returnScanQuery.trim() && filteredReturnItems.length > 0 && (
                <div className="mt-2 max-h-48 overflow-auto border border-[#E5E2D9] rounded-[9px] bg-white divide-y divide-[#E5E2D9]">
                  {filteredReturnItems.map((it) => (
                    <button
                      key={it.id}
                      type="button"
                      onClick={() => {
                        addItemToReturn(it);
                        setReturnScanQuery('');
                      }}
                      className="w-full px-3 py-2 text-left hover:bg-[#FAF9F5] flex items-center justify-between text-[13px] cursor-pointer"
                    >
                      <span>
                        <strong className="text-[#161B26]">{it.sku}</strong> — {it.name}
                      </span>
                      <span className="font-semibold text-[#2563EB]">{formatMoney(getItemPrice(it))}</span>
                    </button>
                  ))}
                </div>
              )}
            </div>

            <div className="flex-1 overflow-auto">
              <table className="w-full text-[13px] border-collapse">
                <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
                  <tr>
                    <th className="py-2.5 px-3 text-left w-[56px]">STT</th>
                    <th className="py-2.5 px-3 text-left w-[150px]">Mã SKU</th>
                    <th className="py-2.5 px-3 text-left">Tên sản phẩm</th>
                    <th className="py-2.5 px-3 text-right w-[90px]">SL hoàn</th>
                    <th className="py-2.5 px-3 text-right w-[130px]">Đơn giá</th>
                    <th className="py-2.5 px-3 text-right w-[145px]">Tiền hoàn trả</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E5E2D9]">
                  {returnCart.map((line, i) => (
                    <tr
                      key={line.item.sku}
                      onClick={() => setSelectedReturnSku(line.item.sku)}
                      className={`cursor-pointer ${
                        selectedReturnSku === line.item.sku ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'
                      }`}
                    >
                      <td className="py-2.5 px-3 text-[#626B7C]">{i + 1}</td>
                      <td className="py-2.5 px-3 font-mono font-medium">{line.item.sku}</td>
                      <td className="py-2.5 px-3 font-medium">{line.item.name}</td>
                      <td className="py-2.5 px-3 text-right font-semibold">{line.qty}</td>
                      <td className="py-2.5 px-3 text-right">{formatMoney(line.unitPrice)}</td>
                      <td className="py-2.5 px-3 text-right font-semibold text-[#B91C1C]">
                        {formatMoney(line.unitPrice * line.qty)}
                      </td>
                    </tr>
                  ))}
                  {returnCart.length === 0 && (
                    <tr>
                      <td colSpan={6} className="py-16 text-center text-[#626B7C]">
                        Chưa có sản phẩm nào trong phiếu hoàn hàng.
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          <div className="w-[380px] shrink-0 wms-card p-5 flex flex-col justify-between">
            <div className="space-y-4">
              <div className="text-[16px] font-semibold text-[#161B26]">Phiếu hoàn hàng</div>
              <div className="border-t border-[#E5E2D9] pt-3 space-y-2.5 text-[13.5px]">
                <div className="flex justify-between">
                  <span className="text-[#444D5E]">Nhân viên xử lý</span>
                  <span className="font-medium">{account.full_name || account.username}</span>
                </div>
                <div className="flex justify-between">
                  <span className="text-[#444D5E]">Số lượng hoàn</span>
                  <span className="font-semibold">{totalReturnQty}</span>
                </div>
              </div>
              <div className="border-t border-[#E5E2D9] pt-3 flex items-baseline justify-between">
                <span className="text-[14px] font-semibold text-[#161B26]">Tổng tiền hoàn trả</span>
                <span className="text-[22px] font-bold text-[#B91C1C]">
                  {formatMoney(totalReturnMoney)}
                </span>
              </div>
            </div>

            <div className="space-y-2.5">
              <button
                type="button"
                disabled={returnCart.length === 0}
                onClick={() => setShowReturnReasonModal(true)}
                className="wms-btn-primary w-full h-[46px]"
              >
                <Check className="w-4 h-4" />
                <span>Xác nhận hoàn hàng</span>
              </button>
              <button
                type="button"
                disabled={!selectedReturnSku}
                onClick={() => {
                  setReturnCart((prev) => prev.filter((l) => l.item.sku !== selectedReturnSku));
                  setSelectedReturnSku('');
                }}
                className="wms-btn-danger w-full h-[40px]"
              >
                <Trash2 className="w-4 h-4" />
                <span>Xóa dòng đã chọn</span>
              </button>
              <button
                type="button"
                onClick={() => {
                  setReturnCart([]);
                  setSelectedReturnSku('');
                }}
                className="wms-btn-secondary w-full h-[40px]"
              >
                <span>Làm mới danh sách</span>
              </button>
            </div>
          </div>
        </div>

        {showReturnReasonModal && (
          <div className="fixed inset-0 z-50 bg-black/40 flex items-center justify-center p-4">
            <div className="wms-card w-full max-w-[420px] p-6 space-y-4">
              <div className="flex items-center justify-between">
                <h3 className="text-[16px] font-bold text-[#161B26]">Xác nhận hoàn hàng</h3>
                <button type="button" onClick={() => setShowReturnReasonModal(false)} className="cursor-pointer text-[#626B7C]">
                  <X className="w-4 h-4" />
                </button>
              </div>
              <div>
                <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">
                  Lý do hoàn hàng
                </label>
                <input
                  type="text"
                  autoFocus
                  value={returnReason}
                  onChange={(e) => setReturnReason(e.target.value)}
                  placeholder="Ví dụ: Đổi size, lỗi sản phẩm..."
                  className="wms-input w-full"
                />
              </div>
              <div className="flex justify-end gap-2">
                <button type="button" onClick={() => setShowReturnReasonModal(false)} className="wms-btn-secondary">
                  Hủy
                </button>
                <button type="button" disabled={submitting} onClick={handleConfirmReturn} className="wms-btn-primary">
                  {submitting ? 'Đang xử lý...' : 'Xác nhận hoàn'}
                </button>
              </div>
            </div>
          </div>
        )}

        {showReturnHistory && (
          <div className="fixed inset-0 z-50 bg-black/40 flex items-center justify-center p-4">
            <div className="wms-card w-full max-w-[760px] max-h-[80vh] flex flex-col overflow-hidden">
              <div className="px-5 py-4 border-b border-[#E5E2D9] flex items-center justify-between">
                <h3 className="text-[16px] font-bold text-[#161B26]">Lịch sử hoàn hàng</h3>
                <button type="button" onClick={() => setShowReturnHistory(false)} className="cursor-pointer text-[#626B7C]">
                  <X className="w-4 h-4" />
                </button>
              </div>
              <div className="flex-1 overflow-auto">
                <table className="w-full text-[13px] border-collapse">
                  <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0">
                    <tr>
                      <th className="py-2.5 px-3 text-left">Mã phiếu</th>
                      <th className="py-2.5 px-3 text-left">Thời gian</th>
                      <th className="py-2.5 px-3 text-left">Nhân viên</th>
                      <th className="py-2.5 px-3 text-left">Lý do</th>
                      <th className="py-2.5 px-3 text-right">Tổng tiền</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[#E5E2D9]">
                    {returnHistory.map((r) => (
                      <tr key={r.id}>
                        <td className="py-2.5 px-3 font-mono font-medium">{r.code || r.id}</td>
                        <td className="py-2.5 px-3 text-[#626B7C]">{formatDateTime(r.created_at)}</td>
                        <td className="py-2.5 px-3">{r.salesperson_name || '—'}</td>
                        <td className="py-2.5 px-3">{r.reason || '—'}</td>
                        <td className="py-2.5 px-3 text-right font-semibold text-[#B91C1C]">
                          {formatMoney(r.total_amount)}
                        </td>
                      </tr>
                    ))}
                    {returnHistory.length === 0 && (
                      <tr>
                        <td colSpan={5} className="py-10 text-center text-[#626B7C]">
                          Chưa có phiếu hoàn hàng nào.
                        </td>
                      </tr>
                    )}
                  </tbody>
                </table>
              </div>
            </div>
          </div>
        )}
      </div>
    );
  }

  return (
    <div
      className="h-full flex flex-col gap-4"
      onKeyDown={(e) => {
        if (e.key === 'Delete' && selectedSku && document.activeElement?.tagName !== 'INPUT') {
          handleRemoveSelected();
        }
      }}
    >
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26] leading-tight">Bán hàng</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Quét thẻ RFID, mã vạch hoặc tìm sản phẩm để thêm vào giỏ hàng.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => void loadData()} className="wms-btn-secondary">
            <RefreshCw className="w-4 h-4" />
            <span>Làm mới</span>
          </button>
          <button
            type="button"
            onClick={() => {
              if (cart.length > 0 && !window.confirm('Chuyển sang Hoàn hàng? Giỏ hàng hiện tại vẫn được giữ nguyên.')) {
                return;
              }
              setMode('return');
            }}
            className="wms-btn-secondary"
          >
            <RotateCcw className="w-4 h-4" />
            <span>Hoàn hàng</span>
          </button>
        </div>
      </div>

      <div className="flex-1 min-h-0 flex gap-5">
        <div className="flex-1 min-w-0 wms-card flex flex-col overflow-hidden">
          <div className="p-3.5 border-b border-[#E5E2D9] relative">
            <div className="flex gap-2">
              <div className="relative flex-1">
                <Search className="w-4 h-4 text-[#626B7C] absolute left-3 top-1/2 -translate-y-1/2" />
                <input
                  ref={scanInputRef}
                  type="text"
                  value={scanQuery}
                  onFocus={() => setShowPicker(true)}
                  onChange={(e) => {
                    setScanQuery(e.target.value);
                    setShowPicker(true);
                  }}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter') {
                      e.preventDefault();
                      handleScanSubmit(scanQuery, false);
                    } else if (e.key === 'Escape') {
                      setShowPicker(false);
                    }
                  }}
                  placeholder="Quét mã vạch / EPC hoặc tìm theo mã SKU, tên sản phẩm..."
                  className="wms-input w-full pl-9"
                />
              </div>
              <button
                type="button"
                onClick={() => handleScanSubmit(scanQuery, false)}
                className="wms-btn-primary shrink-0"
              >
                <Plus className="w-4 h-4" />
                <span>Thêm vào giỏ</span>
              </button>
            </div>

            {showPicker && filteredItems.length > 0 && (
              <div className="absolute left-3.5 right-3.5 top-[58px] z-20 max-h-64 overflow-auto bg-white border border-[#D0CCC0] rounded-[10px] shadow-lg divide-y divide-[#E5E2D9]">
                <div className="px-3 py-1.5 bg-[#FAF9F5] flex items-center justify-between text-[11.5px] text-[#626B7C]">
                  <span>Chọn nhanh sản phẩm ({filteredItems.length})</span>
                  <button type="button" onClick={() => setShowPicker(false)} className="cursor-pointer hover:text-[#161B26]">
                    Đóng
                  </button>
                </div>
                {filteredItems.map((it) => (
                  <button
                    key={it.id}
                    type="button"
                    onClick={() => {
                      addItemToCart(it);
                      setScanQuery('');
                      setShowPicker(false);
                      scanInputRef.current?.focus();
                    }}
                    className="w-full px-3 py-2 text-left hover:bg-[#E8EFFE]/60 flex items-center justify-between gap-3 text-[13px] cursor-pointer"
                  >
                    <div className="min-w-0">
                      <span className="font-mono font-semibold text-[#161B26]">{it.sku}</span>
                      <span className="mx-2 text-[#D0CCC0]">·</span>
                      <span className="text-[#161B26]">{it.name}</span>
                    </div>
                    <div className="shrink-0 flex items-center gap-3">
                      <span className="text-[12px] text-[#626B7C]">
                        Tồn: {getAvailableStock(it)} {it.unit || 'Cái'}
                      </span>
                      <span className="font-semibold text-[#2563EB]">{formatMoney(getItemPrice(it))}</span>
                    </div>
                  </button>
                ))}
              </div>
            )}
          </div>

          <div className="flex-1 overflow-auto">
            <table className="w-full text-[13px] border-collapse">
              <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
                <tr>
                  <th className="py-2.5 px-3 text-left w-[56px]">STT</th>
                  <th className="py-2.5 px-3 text-left w-[155px]">Mã SKU</th>
                  <th className="py-2.5 px-3 text-left">Tên sản phẩm</th>
                  <th className="py-2.5 px-3 text-right w-[86px]">SL</th>
                  <th className="py-2.5 px-3 text-right w-[135px]">Đơn giá</th>
                  <th className="py-2.5 px-3 text-right w-[150px]">Thành tiền</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E5E2D9]">
                {cart.map((line, idx) => {
                  const isSel = selectedSku === line.item.sku;
                  return (
                    <tr
                      key={line.item.sku}
                      onClick={() => setSelectedSku(line.item.sku)}
                      onDoubleClick={() =>
                        setEditQtyLine({
                          sku: line.item.sku,
                          name: line.item.name,
                          qty: String(line.qty),
                        })
                      }
                      className={`cursor-pointer ${isSel ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                    >
                      <td className="py-2.5 px-3 text-[#626B7C]">{idx + 1}</td>
                      <td className="py-2.5 px-3 font-mono font-medium text-[#161B26]">{line.item.sku}</td>
                      <td className="py-2.5 px-3 font-medium text-[#161B26]">
                        {line.item.name}
                        {line.epcs.length > 0 && (
                          <span className="ml-2 text-[11px] text-[#2563EB] bg-[#E8EFFE] px-1.5 py-0.5 rounded">
                            {line.epcs.length} RFID
                          </span>
                        )}
                      </td>
                      <td className="py-2.5 px-3 text-right font-semibold">{line.qty}</td>
                      <td className="py-2.5 px-3 text-right">{formatMoney(line.unitPrice)}</td>
                      <td className="py-2.5 px-3 text-right font-semibold text-[#161B26]">
                        {formatMoney(line.unitPrice * line.qty)}
                      </td>
                    </tr>
                  );
                })}
                {cart.length === 0 && (
                  <tr>
                    <td colSpan={6} className="py-20 text-center text-[#626B7C]">
                      Giỏ hàng đang trống. Quét mã hoặc chọn sản phẩm ở ô tìm kiếm phía trên (nháy đúp dòng để sửa số lượng).
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        </div>

        <div className="w-[400px] shrink-0 wms-card p-5 flex flex-col overflow-y-auto">
          <div className="text-[16px] font-semibold text-[#161B26] mb-3.5">Đơn hàng</div>

          <div className="space-y-3.5 flex-1">
            <div className="flex items-center justify-between text-[13px] py-1">
              <span className="text-[#444D5E]">Nhân viên bán</span>
              <span className="font-semibold text-[#161B26]">{account.full_name || account.username}</span>
            </div>

            <div className="relative">
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Khách hàng</label>
              <div className="flex gap-1.5">
                <input
                  type="text"
                  value={
                    showCustomerDropdown
                      ? customerSearch
                      : selectedCustomer
                        ? `${selectedCustomer.code ? `${selectedCustomer.code} · ` : ''}${selectedCustomer.name}${selectedCustomer.phone ? ` (${selectedCustomer.phone})` : ''}`
                        : 'Khách lẻ'
                  }
                  onFocus={() => {
                    setCustomerSearch('');
                    setShowCustomerDropdown(true);
                  }}
                  onChange={(e) => {
                    setCustomerSearch(e.target.value);
                    setShowCustomerDropdown(true);
                  }}
                  placeholder="Khách lẻ · Tìm tên, SĐT"
                  className="wms-input flex-1 text-[13px]"
                />
                <button
                  type="button"
                  title="Thêm khách hàng mới"
                  onClick={() => {
                    setNewCustomer({ code: buildCustomerCode(), name: '', phone: '', address: '', notes: '' });
                    setShowAddCustomer(true);
                  }}
                  className="wms-btn-secondary px-2.5 shrink-0"
                >
                  <Plus className="w-4 h-4" />
                </button>
              </div>
              {showCustomerDropdown && (
                <div className="absolute left-0 right-10 top-[62px] z-20 max-h-48 overflow-auto bg-white border border-[#D0CCC0] rounded-[9px] shadow-lg divide-y divide-[#E5E2D9]">
                  <button
                    type="button"
                    onClick={() => {
                      setCustomerId('');
                      setShowCustomerDropdown(false);
                    }}
                    className="w-full px-3 py-2 text-left text-[13px] hover:bg-[#FAF9F5] font-medium cursor-pointer"
                  >
                    Khách lẻ
                  </button>
                  {filteredCustomers.map((c) => (
                    <button
                      key={c.id}
                      type="button"
                      onClick={() => {
                        setCustomerId(c.id);
                        setShowCustomerDropdown(false);
                      }}
                      className="w-full px-3 py-2 text-left text-[12.5px] hover:bg-[#FAF9F5] cursor-pointer"
                    >
                      <div className="font-medium text-[#161B26]">
                        {c.code ? `${c.code} · ` : ''}
                        {c.name}
                      </div>
                      {c.phone && <div className="text-[11.5px] text-[#626B7C]">{c.phone}</div>}
                    </button>
                  ))}
                </div>
              )}
            </div>

            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">
                Phương thức thanh toán
              </label>
              <select
                value={paymentMethod}
                onChange={(e) => setPaymentMethod(e.target.value)}
                className="wms-input w-full text-[13px]"
              >
                <option value="CASH">Tiền mặt</option>
                <option value="TRANSFER">Chuyển khoản / VietQR</option>
                <option value="CARD">Thẻ</option>
              </select>
            </div>

            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">
                Mã giảm giá (Coupon)
              </label>
              <div className="flex gap-1.5">
                <input
                  type="text"
                  value={couponInput}
                  onChange={(e) => setCouponInput(e.target.value.toUpperCase())}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter') {
                      e.preventDefault();
                      void handleApplyCoupon();
                    }
                  }}
                  placeholder="Nhập mã coupon"
                  className="wms-input flex-1 text-[13px] uppercase font-mono"
                />
                {appliedCoupon ? (
                  <button type="button" onClick={handleClearCoupon} className="wms-btn-secondary px-3 shrink-0">
                    Bỏ mã
                  </button>
                ) : (
                  <button type="button" onClick={() => void handleApplyCoupon()} className="wms-btn-secondary px-3 shrink-0">
                    Áp dụng
                  </button>
                )}
              </div>
              {couponInfo && (
                <div
                  className={`text-[12px] mt-1 font-medium ${
                    couponInfo.tone === 'ok'
                      ? 'text-[#15803D]'
                      : couponInfo.tone === 'err'
                        ? 'text-[#B91C1C]'
                        : 'text-[#626B7C]'
                  }`}
                >
                  {couponInfo.text}
                </div>
              )}
            </div>

            <div className="border-t border-[#E5E2D9] pt-3 space-y-2 text-[13.5px]">
              <div className="flex justify-between">
                <span className="text-[#444D5E]">Số lượng</span>
                <span className="font-semibold">{totalQty}</span>
              </div>
              <div className="flex justify-between">
                <span className="text-[#444D5E]">Tạm tính</span>
                <span className="font-medium">{formatMoney(subtotal)}</span>
              </div>
              <div className="flex justify-between">
                <span className="text-[#444D5E]">Giảm giá</span>
                <span className={discountAmount > 0 ? 'font-semibold text-[#15803D]' : 'text-[#626B7C]'}>
                  {discountAmount > 0 ? `-${formatMoney(discountAmount)}` : '0 đ'}
                </span>
              </div>
              {vatPercent > 0 && (
                <div className="flex justify-between">
                  <span className="text-[#444D5E]">Thuế VAT ({vatPercent}%)</span>
                  <span className="font-medium">+{formatMoney(vatAmount)}</span>
                </div>
              )}
            </div>

            <div className="border-t border-[#E5E2D9] pt-3 flex items-baseline justify-between">
              <span className="text-[14px] font-semibold text-[#161B26]">Tổng thanh toán</span>
              <span className="text-[24px] font-bold text-[#161B26]">{formatMoney(total)}</span>
            </div>
          </div>

          <div className="pt-4 space-y-2">
            <button
              type="button"
              disabled={cart.length === 0}
              onClick={() => openBillPreview(true)}
              className="wms-btn-primary w-full h-[46px] text-[14px]"
            >
              <Check className="w-4 h-4" />
              <span>Thanh toán</span>
            </button>
            <button
              type="button"
              disabled={cart.length === 0}
              onClick={() => openBillPreview(false)}
              className="wms-btn-secondary w-full h-[40px]"
            >
              <Receipt className="w-4 h-4" />
              <span>Xem trước bill</span>
            </button>
            <button
              type="button"
              disabled={!selectedSku}
              onClick={handleRemoveSelected}
              className="wms-btn-danger w-full h-[40px]"
            >
              <Trash2 className="w-4 h-4" />
              <span>Xóa dòng đã chọn</span>
            </button>
            <button
              type="button"
              disabled={cart.length === 0}
              onClick={handleClearCart}
              className="wms-btn-secondary w-full h-[40px]"
            >
              <span>Làm mới giỏ hàng</span>
            </button>
          </div>
        </div>
      </div>

      {editQtyLine && (
        <div className="fixed inset-0 z-50 bg-black/40 flex items-center justify-center p-4">
          <form
            onSubmit={(e) => {
              e.preventDefault();
              const parsed = Math.floor(Number(editQtyLine.qty));
              if (!Number.isFinite(parsed) || parsed <= 0) {
                onNotify('Số lượng phải lớn hơn 0.', true);
                return;
              }
              setCart((prev) =>
                prev.map((c) => (c.item.sku === editQtyLine.sku ? { ...c, qty: parsed } : c))
              );
              setEditQtyLine(null);
            }}
            className="wms-card w-full max-w-[360px] p-5 space-y-4"
          >
            <div className="text-[15px] font-bold text-[#161B26]">Sửa số lượng</div>
            <div className="text-[13px] text-[#444D5E]">
              {editQtyLine.sku} — {editQtyLine.name}
            </div>
            <input
              type="number"
              min={1}
              autoFocus
              value={editQtyLine.qty}
              onChange={(e) => setEditQtyLine({ ...editQtyLine, qty: e.target.value })}
              className="wms-input w-full"
            />
            <div className="flex justify-end gap-2">
              <button type="button" onClick={() => setEditQtyLine(null)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" className="wms-btn-primary">
                Cập nhật
              </button>
            </div>
          </form>
        </div>
      )}

      {showAddCustomer && (
        <div className="fixed inset-0 z-50 bg-black/40 flex items-center justify-center p-4">
          <form onSubmit={handleSaveQuickCustomer} className="wms-card w-full max-w-[460px] p-6 space-y-3.5">
            <div className="flex items-center justify-between">
              <h3 className="text-[16px] font-bold text-[#161B26]">Thêm khách hàng</h3>
              <button type="button" onClick={() => setShowAddCustomer(false)} className="cursor-pointer text-[#626B7C]">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Mã KH *</label>
                <input
                  type="text"
                  value={newCustomer.code}
                  onChange={(e) => setNewCustomer({ ...newCustomer, code: e.target.value.toUpperCase() })}
                  className="wms-input w-full uppercase font-mono"
                />
              </div>
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Số điện thoại</label>
                <input
                  type="text"
                  value={newCustomer.phone}
                  onChange={(e) => setNewCustomer({ ...newCustomer, phone: e.target.value })}
                  className="wms-input w-full"
                />
              </div>
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Tên khách hàng *</label>
              <input
                type="text"
                autoFocus
                value={newCustomer.name}
                onChange={(e) => setNewCustomer({ ...newCustomer, name: e.target.value })}
                className="wms-input w-full"
              />
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Địa chỉ</label>
              <input
                type="text"
                value={newCustomer.address}
                onChange={(e) => setNewCustomer({ ...newCustomer, address: e.target.value })}
                className="wms-input w-full"
              />
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Ghi chú</label>
              <input
                type="text"
                value={newCustomer.notes}
                onChange={(e) => setNewCustomer({ ...newCustomer, notes: e.target.value })}
                className="wms-input w-full"
              />
            </div>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setShowAddCustomer(false)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" className="wms-btn-primary">
                Lưu khách hàng
              </button>
            </div>
          </form>
        </div>
      )}

      {billPreview && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <div className="wms-card max-h-[90vh] flex flex-col overflow-hidden bg-[#FAF9F5]">
            <div className="px-5 py-3.5 bg-white border-b border-[#E5E2D9] flex items-center justify-between">
              <div className="text-[15px] font-bold text-[#161B26]">
                {billPreview.confirmCheckout ? 'Xác nhận thanh toán' : 'Hóa đơn bán hàng'}
              </div>
              <button type="button" onClick={() => setBillPreview(null)} className="cursor-pointer text-[#626B7C]">
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="p-5 overflow-auto flex flex-col md:flex-row gap-5 items-start">
              <div className="wms-printable w-[420px] bg-white border border-[#E5E2D9] rounded-[10px] p-5 text-[12.5px] space-y-3">
                <div className="text-center border-b border-dashed border-[#D0CCC0] pb-3">
                  <div className="text-[16px] font-bold text-[#161B26]">HÓA ĐƠN BÁN HÀNG</div>
                  <div className="text-[11px] font-semibold text-[#626B7C] mt-0.5">
                    {billPreview.isDraft
                      ? 'BẢN XEM TRƯỚC (CHƯA THANH TOÁN)'
                      : `${cfg.storeName || 'WMS & EAM'} · PHIẾU THANH TOÁN`}
                  </div>
                </div>

                <div className="space-y-1 text-[12px]">
                  <div className="flex justify-between">
                    <span className="text-[#626B7C]">Mã hóa đơn:</span>
                    <span className="font-mono font-semibold">{billPreview.code}</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-[#626B7C]">Thời gian:</span>
                    <span>{billPreview.createdAt}</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-[#626B7C]">Nhân viên:</span>
                    <span>{billPreview.salespersonName}</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-[#626B7C]">Khách hàng:</span>
                    <span>{billPreview.customerName}</span>
                  </div>
                  {billPreview.couponCode && (
                    <div className="flex justify-between">
                      <span className="text-[#626B7C]">Coupon:</span>
                      <span className="font-mono font-semibold text-[#15803D]">{billPreview.couponCode}</span>
                    </div>
                  )}
                </div>

                <table className="w-full text-[12px] border-t border-b border-dashed border-[#D0CCC0]">
                  <thead>
                    <tr className="text-[#444D5E]">
                      <th className="py-1.5 text-left">Sản phẩm</th>
                      <th className="py-1.5 text-right w-10">SL</th>
                      <th className="py-1.5 text-right w-20">Đ.giá</th>
                      <th className="py-1.5 text-right w-24">T.tiền</th>
                    </tr>
                  </thead>
                  <tbody>
                    {billPreview.items.map((l) => (
                      <tr key={l.item.sku}>
                        <td className="py-1 pr-2">{l.item.name}</td>
                        <td className="py-1 text-right">{l.qty}</td>
                        <td className="py-1 text-right">{Math.round(l.unitPrice).toLocaleString('vi-VN')}</td>
                        <td className="py-1 text-right font-medium">
                          {Math.round(l.unitPrice * l.qty).toLocaleString('vi-VN')}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>

                <div className="space-y-1 text-[12.5px]">
                  <div className="flex justify-between">
                    <span className="text-[#444D5E]">Tổng số lượng</span>
                    <span>{billPreview.items.reduce((s, l) => s + l.qty, 0)}</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-[#444D5E]">Tạm tính</span>
                    <span>{formatMoney(billPreview.subtotal)}</span>
                  </div>
                  {billPreview.discount > 0 && (
                    <div className="flex justify-between text-[#15803D]">
                      <span>Giảm giá</span>
                      <span>-{formatMoney(billPreview.discount)}</span>
                    </div>
                  )}
                  {billPreview.vatPercent > 0 && (
                    <div className="flex justify-between">
                      <span className="text-[#444D5E]">Thuế VAT ({billPreview.vatPercent}%)</span>
                      <span>+{formatMoney(billPreview.vatAmount)}</span>
                    </div>
                  )}
                  <div className="flex justify-between text-[15px] font-bold text-[#161B26] pt-1.5 border-t border-dashed border-[#D0CCC0]">
                    <span>TỔNG THANH TOÁN</span>
                    <span>{formatMoney(billPreview.total)}</span>
                  </div>
                </div>

                <div className="text-center text-[11.5px] text-[#626B7C] pt-2">
                  Cảm ơn quý khách và hẹn gặp lại!
                </div>
              </div>

              {billPreview.confirmCheckout && billPreview.total > 0 && (
                <div className="w-[260px] bg-white border border-[#E5E2D9] rounded-[10px] p-4 space-y-3 text-center">
                  <div className="text-[13.5px] font-semibold text-[#161B26]">Chuyển khoản VietQR</div>
                  {cfg.bankBin && cfg.bankAccountNo ? (
                    <>
                      <img
                        src={`https://img.vietqr.io/image/${encodeURIComponent(cfg.bankBin)}-${encodeURIComponent(cfg.bankAccountNo)}-compact2.png?amount=${Math.round(billPreview.total)}&addInfo=${encodeURIComponent(billPreview.code)}&accountName=${encodeURIComponent(cfg.bankAccountName || '')}`}
                        alt="VietQR"
                        className="w-[220px] h-[220px] mx-auto object-contain rounded-[8px] border border-[#E5E2D9]"
                      />
                      <div className="text-[12px] text-[#444D5E] space-y-0.5">
                        <div className="font-semibold text-[#161B26]">{cfg.bankAccountName || cfg.bankShortName}</div>
                        <div className="font-mono">STK: {cfg.bankAccountNo}</div>
                        <div className="font-bold text-[#2563EB]">{formatMoney(billPreview.total)}</div>
                      </div>
                    </>
                  ) : (
                    <div className="text-[12px] text-[#626B7C] py-8">
                      Chưa cấu hình tài khoản ngân hàng VietQR trong mục Cấu hình.
                    </div>
                  )}
                </div>
              )}
            </div>

            <div className="px-5 py-3.5 bg-white border-t border-[#E5E2D9] flex items-center justify-end gap-2">
              <button type="button" onClick={() => window.print()} className="wms-btn-secondary">
                <Printer className="w-4 h-4" />
                <span>{billPreview.isDraft ? 'In tạm tính' : 'In hóa đơn'}</span>
              </button>
              <button type="button" onClick={() => setBillPreview(null)} className="wms-btn-secondary">
                {billPreview.confirmCheckout ? 'Quay lại' : 'Đóng'}
              </button>
              {billPreview.confirmCheckout && (
                <button
                  type="button"
                  disabled={submitting}
                  onClick={handleConfirmCheckout}
                  className="wms-btn-primary"
                >
                  <Check className="w-4 h-4" />
                  <span>{submitting ? 'Đang thanh toán...' : 'Xác nhận thanh toán'}</span>
                </button>
              )}
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

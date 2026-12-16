import { useEffect, useMemo, useState } from 'react';
import { api, loadAppConfig } from '../services/api';
import type { AccountInfo, WmsCustomer, WmsItem } from '../types';

interface CartLine {
  item: WmsItem;
  qty: number;
}

interface PosPageProps {
  account: AccountInfo;
  onNotify: (msg: string, isError?: boolean) => void;
}

export function PosPage({ account, onNotify }: PosPageProps) {
  const [items, setItems] = useState<WmsItem[]>([]);
  const [customers, setCustomers] = useState<WmsCustomer[]>([]);
  const [search, setSearch] = useState('');
  const [cart, setCart] = useState<CartLine[]>([]);
  const [selectedCustomerId, setSelectedCustomerId] = useState('');
  const [paymentMethod, setPaymentMethod] = useState('CASH');
  const [loading, setLoading] = useState(false);

  async function loadData() {
    setLoading(true);
    try {
      const [it, cu] = await Promise.all([api.getItems(), api.getCustomers()]);
      setItems(it);
      setCustomers(cu);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được dữ liệu bán hàng.', true);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void loadData();
  }, []);

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return items;
    return items.filter(
      (i) =>
        (i.sku ?? '').toLowerCase().includes(q) ||
        (i.name ?? '').toLowerCase().includes(q) ||
        (i.barcode ?? '').toLowerCase().includes(q),
    );
  }, [items, search]);

  function addToCart(item: WmsItem) {
    setCart((prev) => {
      const idx = prev.findIndex((c) => c.item.id === item.id);
      if (idx >= 0) {
        const next = [...prev];
        next[idx] = { ...next[idx], qty: next[idx].qty + 1 };
        return next;
      }
      return [...prev, { item, qty: 1 }];
    });
  }

  function updateQty(id: string, delta: number) {
    setCart((prev) =>
      prev
        .map((c) => (c.item.id === id ? { ...c, qty: c.qty + delta } : c))
        .filter((c) => c.qty > 0),
    );
  }

  const subtotal = cart.reduce((acc, l) => acc + (l.item.retail_price ?? 0) * l.qty, 0);
  const vatRate = loadAppConfig().vatPercent / 100;
  const vat = Math.round(subtotal * vatRate);
  const total = subtotal + vat;

  async function handleCheckout() {
    if (cart.length === 0) return;
    try {
      await api.posCheckout({
        staff_id: account.id,
        staff_name: account.full_name || account.username,
        customer_id: selectedCustomerId || null,
        payment_method: paymentMethod,
        subtotal,
        vat,
        total,
        items: cart.map((c) => ({
          item_id: c.item.id,
          sku: c.item.sku,
          name: c.item.name,
          quantity: c.qty,
          unit_price: c.item.retail_price ?? 0,
        })),
      });
      setCart([]);
      onNotify('Thanh toán đơn hàng thành công.');
      void loadData();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Thanh toán thất bại.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <h1 className="text-xl font-bold text-[#111827]">Bán hàng (POS)</h1>
        <button
          type="button"
          onClick={() => void loadData()}
          className="px-3.5 py-1.5 text-xs font-medium rounded-xl bg-white border border-[#E5E7EB] hover:bg-[#F9FAFB] cursor-pointer"
        >
          Làm mới
        </button>
      </div>

      <div className="flex-1 min-h-0 grid grid-cols-12 gap-4">
        <div className="col-span-7 bg-white border border-[#E6E4DD] rounded-2xl p-4 flex flex-col min-h-0">
          <input
            type="text"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Tìm theo tên, SKU hoặc quét mã vạch..."
            className="w-full px-3.5 py-2 text-sm rounded-xl border border-[#D1D5DB] mb-3 focus:outline-none focus:border-[#2563EB]"
          />
          <div className="flex-1 overflow-auto">
            {loading ? (
              <div className="text-sm text-[#6B7280] p-4">Đang tải danh mục...</div>
            ) : filtered.length === 0 ? (
              <div className="text-sm text-[#6B7280] p-4">Chưa có sản phẩm nào.</div>
            ) : (
              <div className="grid grid-cols-2 gap-2.5">
                {filtered.map((item) => (
                  <button
                    key={item.id}
                    type="button"
                    onClick={() => addToCart(item)}
                    className="text-left p-3 rounded-xl border border-[#ECEAE3] hover:border-[#2563EB] hover:bg-[#EFF6FF]/40 transition-colors cursor-pointer"
                  >
                    <div className="text-xs font-mono text-[#6B7280]">{item.sku}</div>
                    <div className="text-sm font-semibold text-[#111827] truncate mt-0.5">
                      {item.name}
                    </div>
                    <div className="flex items-center justify-between mt-2">
                      <span className="text-sm font-bold text-[#2563EB]">
                        {(item.retail_price ?? 0).toLocaleString('vi-VN')} đ
                      </span>
                      <span className="text-xs text-[#6B7280]">
                        Tồn: {item.stock ?? 0} {item.unit || ''}
                      </span>
                    </div>
                  </button>
                ))}
              </div>
            )}
          </div>
        </div>

        <div className="col-span-5 bg-white border border-[#E6E4DD] rounded-2xl p-4 flex flex-col min-h-0">
          <div className="text-sm font-semibold text-[#111827] mb-3">Giỏ hàng</div>

          <div className="grid grid-cols-2 gap-2 mb-3">
            <select
              value={selectedCustomerId}
              onChange={(e) => setSelectedCustomerId(e.target.value)}
              className="px-3 py-2 text-xs rounded-xl border border-[#D1D5DB]"
            >
              <option value="">Khách lẻ</option>
              {customers.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name} {c.phone ? `(${c.phone})` : ''}
                </option>
              ))}
            </select>

            <select
              value={paymentMethod}
              onChange={(e) => setPaymentMethod(e.target.value)}
              className="px-3 py-2 text-xs rounded-xl border border-[#D1D5DB]"
            >
              <option value="CASH">Tiền mặt</option>
              <option value="TRANSFER">Chuyển khoản QR</option>
              <option value="CARD">Thẻ</option>
            </select>
          </div>

          <div className="flex-1 overflow-auto divide-y divide-[#F3F4F6]">
            {cart.length === 0 ? (
              <div className="text-sm text-[#9CA3AF] py-10 text-center">
                Chọn sản phẩm bên trái để thêm vào đơn
              </div>
            ) : (
              cart.map((line) => (
                <div key={line.item.id} className="py-2.5 flex items-center justify-between gap-2">
                  <div className="min-w-0">
                    <div className="text-sm font-medium text-[#111827] truncate">
                      {line.item.name}
                    </div>
                    <div className="text-xs text-[#6B7280]">
                      {(line.item.retail_price ?? 0).toLocaleString('vi-VN')} đ
                    </div>
                  </div>
                  <div className="flex items-center gap-1.5 shrink-0">
                    <button
                      type="button"
                      onClick={() => updateQty(line.item.id, -1)}
                      className="w-7 h-7 rounded-lg border border-[#E5E7EB] text-sm font-bold cursor-pointer"
                    >
                      -
                    </button>
                    <span className="w-7 text-center text-sm font-semibold">{line.qty}</span>
                    <button
                      type="button"
                      onClick={() => updateQty(line.item.id, 1)}
                      className="w-7 h-7 rounded-lg border border-[#E5E7EB] text-sm font-bold cursor-pointer"
                    >
                      +
                    </button>
                  </div>
                </div>
              ))
            )}
          </div>

          <div className="border-t border-[#ECEAE3] pt-3 mt-3 space-y-1.5 text-sm">
            <div className="flex justify-between text-[#4B5563]">
              <span>Tạm tính</span>
              <span>{subtotal.toLocaleString('vi-VN')} đ</span>
            </div>
            <div className="flex justify-between text-[#4B5563]">
              <span>VAT ({loadAppConfig().vatPercent}%)</span>
              <span>{vat.toLocaleString('vi-VN')} đ</span>
            </div>
            <div className="flex justify-between text-base font-bold text-[#111827] pt-1">
              <span>Tổng cộng</span>
              <span className="text-[#2563EB]">{total.toLocaleString('vi-VN')} đ</span>
            </div>
            <button
              type="button"
              disabled={cart.length === 0}
              onClick={() => void handleCheckout()}
              className="w-full mt-2 py-2.5 rounded-xl bg-[#2563EB] hover:bg-[#1D4ED8] text-white font-semibold text-sm disabled:opacity-50 cursor-pointer"
            >
              Thanh toán đơn hàng
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}

import { useEffect, useState } from 'react';
import { api, loadAppConfig, saveAppConfig } from '../services/api';
import type {
  AccountInfo,
  InventoryBalance,
  SalesOrder,
  WmsCoupon,
  WmsCustomer,
} from '../types';

interface NotifyProps {
  onNotify: (msg: string, isError?: boolean) => void;
}

export function CustomersPage({ onNotify }: NotifyProps) {
  const [rows, setRows] = useState<WmsCustomer[]>([]);
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [address, setAddress] = useState('');

  async function load() {
    try {
      setRows(await api.getCustomers());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải khách hàng.', true);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  async function handleAdd(e: React.FormEvent) {
    e.preventDefault();
    if (!name.trim()) return;
    try {
      await api.createCustomer({ name: name.trim(), phone: phone.trim(), address: address.trim() });
      setName('');
      setPhone('');
      setAddress('');
      onNotify('Đã thêm khách hàng.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi thêm khách hàng.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <h1 className="text-xl font-bold text-[#111827]">Khách hàng</h1>
      <form onSubmit={(e) => void handleAdd(e)} className="bg-white border border-[#E6E4DD] rounded-2xl p-4 grid grid-cols-12 gap-2.5 items-end">
        <div className="col-span-4">
          <label className="block text-xs text-[#6B7280] mb-1">Tên khách hàng</label>
          <input value={name} onChange={(e) => setName(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-3">
          <label className="block text-xs text-[#6B7280] mb-1">Số điện thoại</label>
          <input value={phone} onChange={(e) => setPhone(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-3">
          <label className="block text-xs text-[#6B7280] mb-1">Địa chỉ</label>
          <input value={address} onChange={(e) => setAddress(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-2">
          <button type="submit" className="w-full py-2 rounded-xl bg-[#2563EB] text-white text-sm font-semibold cursor-pointer">+ Thêm</button>
        </div>
      </form>
      <div className="flex-1 min-h-0 bg-white border border-[#E6E4DD] rounded-2xl p-4 overflow-auto">
        <table className="w-full text-sm border-collapse">
          <thead>
            <tr className="border-b border-[#E5E7EB] text-left text-xs text-[#6B7280]">
              <th className="py-2 px-3">Tên khách hàng</th>
              <th className="py-2 px-3">Điện thoại</th>
              <th className="py-2 px-3">Địa chỉ</th>
              <th className="py-2 px-3 text-right">Điểm</th>
              <th className="py-2 px-3 text-right">Thao tác</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#F3F4F6]">
            {rows.length === 0 ? (
              <tr><td colSpan={5} className="py-6 text-center text-[#9CA3AF]">Chưa có khách hàng.</td></tr>
            ) : (
              rows.map((c) => (
                <tr key={c.id}>
                  <td className="py-2.5 px-3 font-medium">{c.name}</td>
                  <td className="py-2.5 px-3">{c.phone || '-'}</td>
                  <td className="py-2.5 px-3">{c.address || '-'}</td>
                  <td className="py-2.5 px-3 text-right">{c.points ?? 0}</td>
                  <td className="py-2.5 px-3 text-right">
                    <button
                      type="button"
                      onClick={() => void api.deleteCustomer(c.id).then(load)}
                      className="text-xs text-[#B91C1C] hover:underline cursor-pointer"
                    >
                      Xóa
                    </button>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export function CouponsPage({ onNotify }: NotifyProps) {
  const [rows, setRows] = useState<WmsCoupon[]>([]);
  const [code, setCode] = useState('');
  const [value, setValue] = useState('10');

  async function load() {
    try {
      setRows(await api.getCoupons());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải coupon.', true);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  async function handleAdd(e: React.FormEvent) {
    e.preventDefault();
    if (!code.trim()) return;
    try {
      await api.createCoupon({ code: code.trim().toUpperCase(), discount_type: 'PERCENT', discount_value: Number(value) || 0, active: true });
      setCode('');
      onNotify('Đã tạo mã khuyến mãi.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tạo coupon.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <h1 className="text-xl font-bold text-[#111827]">Coupon / Khuyến mãi</h1>
      <form onSubmit={(e) => void handleAdd(e)} className="bg-white border border-[#E6E4DD] rounded-2xl p-4 grid grid-cols-12 gap-2.5 items-end">
        <div className="col-span-5">
          <label className="block text-xs text-[#6B7280] mb-1">Mã Coupon</label>
          <input value={code} onChange={(e) => setCode(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-4">
          <label className="block text-xs text-[#6B7280] mb-1">Giảm (%)</label>
          <input type="number" value={value} onChange={(e) => setValue(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-3">
          <button type="submit" className="w-full py-2 rounded-xl bg-[#2563EB] text-white text-sm font-semibold cursor-pointer">+ Tạo mã</button>
        </div>
      </form>
      <div className="flex-1 min-h-0 bg-white border border-[#E6E4DD] rounded-2xl p-4 overflow-auto">
        <table className="w-full text-sm border-collapse">
          <thead>
            <tr className="border-b border-[#E5E7EB] text-left text-xs text-[#6B7280]">
              <th className="py-2 px-3">Mã</th>
              <th className="py-2 px-3">Loại</th>
              <th className="py-2 px-3 text-right">Giá trị</th>
              <th className="py-2 px-3 text-right">Thao tác</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#F3F4F6]">
            {rows.length === 0 ? (
              <tr><td colSpan={4} className="py-6 text-center text-[#9CA3AF]">Chưa có mã khuyến mãi.</td></tr>
            ) : (
              rows.map((c) => (
                <tr key={c.id}>
                  <td className="py-2.5 px-3 font-mono font-semibold">{c.code}</td>
                  <td className="py-2.5 px-3">{c.discount_type || 'PERCENT'}</td>
                  <td className="py-2.5 px-3 text-right">{c.discount_value ?? 0}</td>
                  <td className="py-2.5 px-3 text-right">
                    <button
                      type="button"
                      onClick={() => void api.deleteCoupon(c.id).then(load)}
                      className="text-xs text-[#B91C1C] hover:underline cursor-pointer"
                    >
                      Xóa
                    </button>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export function AccountsPage({ onNotify }: NotifyProps) {
  const [rows, setRows] = useState<AccountInfo[]>([]);
  const [username, setUsername] = useState('');
  const [fullName, setFullName] = useState('');
  const [password, setPassword] = useState('');
  const [role, setRole] = useState('staff');

  async function load() {
    try {
      setRows(await api.getAccounts());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải tài khoản.', true);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  async function handleAdd(e: React.FormEvent) {
    e.preventDefault();
    if (!username.trim() || !password) return;
    try {
      await api.createAccount({ username: username.trim(), full_name: fullName.trim() || username.trim(), password, role });
      setUsername('');
      setFullName('');
      setPassword('');
      onNotify('Đã tạo tài khoản.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tạo tài khoản.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <h1 className="text-xl font-bold text-[#111827]">Tài khoản nhân viên</h1>
      <form onSubmit={(e) => void handleAdd(e)} className="bg-white border border-[#E6E4DD] rounded-2xl p-4 grid grid-cols-12 gap-2.5 items-end">
        <div className="col-span-3">
          <label className="block text-xs text-[#6B7280] mb-1">Username</label>
          <input value={username} onChange={(e) => setUsername(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-3">
          <label className="block text-xs text-[#6B7280] mb-1">Họ tên</label>
          <input value={fullName} onChange={(e) => setFullName(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-2">
          <label className="block text-xs text-[#6B7280] mb-1">Mật khẩu</label>
          <input type="password" value={password} onChange={(e) => setPassword(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-2">
          <label className="block text-xs text-[#6B7280] mb-1">Vai trò</label>
          <select value={role} onChange={(e) => setRole(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]">
            <option value="staff">Nhân viên</option>
            <option value="admin">Quản trị viên</option>
          </select>
        </div>
        <div className="col-span-2">
          <button type="submit" className="w-full py-2 rounded-xl bg-[#2563EB] text-white text-sm font-semibold cursor-pointer">+ Tạo</button>
        </div>
      </form>
      <div className="flex-1 min-h-0 bg-white border border-[#E6E4DD] rounded-2xl p-4 overflow-auto">
        <table className="w-full text-sm border-collapse">
          <thead>
            <tr className="border-b border-[#E5E7EB] text-left text-xs text-[#6B7280]">
              <th className="py-2 px-3">Username</th>
              <th className="py-2 px-3">Họ tên</th>
              <th className="py-2 px-3">Vai trò</th>
              <th className="py-2 px-3 text-right">Thao tác</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#F3F4F6]">
            {rows.map((a) => (
              <tr key={a.id}>
                <td className="py-2.5 px-3 font-mono text-xs">{a.username}</td>
                <td className="py-2.5 px-3 font-medium">{a.full_name}</td>
                <td className="py-2.5 px-3">{a.role}</td>
                <td className="py-2.5 px-3 text-right">
                  <button
                    type="button"
                    onClick={() => void api.deleteAccount(a.id).then(load)}
                    className="text-xs text-[#B91C1C] hover:underline cursor-pointer"
                  >
                    Xóa
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export function InventoryReportPage({ onNotify }: NotifyProps) {
  const [balances, setBalances] = useState<InventoryBalance[]>([]);

  async function load() {
    try {
      setBalances(await api.getInventoryBalances());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải báo cáo tồn kho.', true);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  const totalQty = balances.reduce((s, b) => s + (b.qty ?? b.quantity ?? 0), 0);

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <h1 className="text-xl font-bold text-[#111827]">Báo cáo tồn kho</h1>
        <button type="button" onClick={() => void load()} className="px-3.5 py-1.5 text-xs font-medium rounded-xl bg-white border border-[#E5E7EB] cursor-pointer">Làm mới</button>
      </div>
      <div className="grid grid-cols-3 gap-4">
        <div className="bg-white border border-[#E6E4DD] rounded-2xl p-4">
          <div className="text-xs text-[#6B7280]">Số dòng tồn</div>
          <div className="text-2xl font-bold text-[#111827] mt-1">{balances.length}</div>
        </div>
        <div className="bg-white border border-[#E6E4DD] rounded-2xl p-4">
          <div className="text-xs text-[#6B7280]">Tổng số lượng tồn</div>
          <div className="text-2xl font-bold text-[#2563EB] mt-1">{totalQty.toLocaleString('vi-VN')}</div>
        </div>
        <div className="bg-white border border-[#E6E4DD] rounded-2xl p-4">
          <div className="text-xs text-[#6B7280]">Nền tảng</div>
          <div className="text-lg font-semibold text-[#111827] mt-1">macOS Native (Tauri v2)</div>
        </div>
      </div>
      <div className="flex-1 min-h-0 bg-white border border-[#E6E4DD] rounded-2xl p-4 overflow-auto">
        <table className="w-full text-sm border-collapse">
          <thead>
            <tr className="border-b border-[#E5E7EB] text-left text-xs text-[#6B7280]">
              <th className="py-2 px-3">SKU</th>
              <th className="py-2 px-3">Tên sản phẩm</th>
              <th className="py-2 px-3">Kho</th>
              <th className="py-2 px-3 text-right">Số lượng</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#F3F4F6]">
            {balances.length === 0 ? (
              <tr><td colSpan={4} className="py-6 text-center text-[#9CA3AF]">Chưa có dữ liệu tồn kho.</td></tr>
            ) : (
              balances.map((b, idx) => (
                <tr key={idx}>
                  <td className="py-2.5 px-3 font-mono text-xs">{b.sku || '-'}</td>
                  <td className="py-2.5 px-3 font-medium">{b.item_name || '-'}</td>
                  <td className="py-2.5 px-3">{b.warehouse_name || '-'}</td>
                  <td className="py-2.5 px-3 text-right font-semibold">{b.qty ?? b.quantity ?? 0}</td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export function SalesReportPage({ onNotify }: NotifyProps) {
  const [orders, setOrders] = useState<SalesOrder[]>([]);

  async function load() {
    try {
      setOrders(await api.getSalesOrders());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải báo cáo doanh số.', true);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  const totalRevenue = orders.reduce((s, o) => s + (o.total ?? 0), 0);

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <h1 className="text-xl font-bold text-[#111827]">Báo cáo doanh số</h1>
        <button type="button" onClick={() => void load()} className="px-3.5 py-1.5 text-xs font-medium rounded-xl bg-white border border-[#E5E7EB] cursor-pointer">Làm mới</button>
      </div>
      <div className="grid grid-cols-2 gap-4">
        <div className="bg-white border border-[#E6E4DD] rounded-2xl p-4">
          <div className="text-xs text-[#6B7280]">Tổng đơn hàng</div>
          <div className="text-2xl font-bold text-[#111827] mt-1">{orders.length}</div>
        </div>
        <div className="bg-white border border-[#E6E4DD] rounded-2xl p-4">
          <div className="text-xs text-[#6B7280]">Tổng doanh thu</div>
          <div className="text-2xl font-bold text-[#15803D] mt-1">{totalRevenue.toLocaleString('vi-VN')} đ</div>
        </div>
      </div>
      <div className="flex-1 min-h-0 bg-white border border-[#E6E4DD] rounded-2xl p-4 overflow-auto">
        <table className="w-full text-sm border-collapse">
          <thead>
            <tr className="border-b border-[#E5E7EB] text-left text-xs text-[#6B7280]">
              <th className="py-2 px-3">Mã đơn</th>
              <th className="py-2 px-3">Khách hàng</th>
              <th className="py-2 px-3">Nhân viên</th>
              <th className="py-2 px-3">Thanh toán</th>
              <th className="py-2 px-3 text-right">Tổng tiền</th>
              <th className="py-2 px-3">Thời gian</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#F3F4F6]">
            {orders.length === 0 ? (
              <tr><td colSpan={6} className="py-6 text-center text-[#9CA3AF]">Chưa có hóa đơn bán hàng.</td></tr>
            ) : (
              orders.map((o) => (
                <tr key={o.id}>
                  <td className="py-2.5 px-3 font-mono text-xs">{o.code || o.id}</td>
                  <td className="py-2.5 px-3">{o.customer_name || 'Khách lẻ'}</td>
                  <td className="py-2.5 px-3">{o.staff_name || '-'}</td>
                  <td className="py-2.5 px-3">{o.payment_method || '-'}</td>
                  <td className="py-2.5 px-3 text-right font-semibold">{(o.total ?? 0).toLocaleString('vi-VN')} đ</td>
                  <td className="py-2.5 px-3 text-xs text-[#6B7280]">{o.created_at || '-'}</td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export function ConfigPage({ onNotify }: NotifyProps) {
  const [cfg, setCfg] = useState(() => loadAppConfig());

  function handleSave(e: React.FormEvent) {
    e.preventDefault();
    saveAppConfig(cfg);
    onNotify('Đã lưu cấu hình hệ thống.');
  }

  return (
    <div className="h-full flex flex-col gap-4 max-w-2xl">
      <h1 className="text-xl font-bold text-[#111827]">Cấu hình hệ thống (macOS)</h1>
      <form onSubmit={handleSave} className="bg-white border border-[#E6E4DD] rounded-2xl p-6 space-y-4">
        <div>
          <label className="block text-xs font-medium text-[#4B5563] mb-1">Địa chỉ máy chủ API</label>
          <input
            value={cfg.apiUrl}
            onChange={(e) => setCfg({ ...cfg, apiUrl: e.target.value })}
            className="w-full px-3.5 py-2 text-sm rounded-xl border border-[#D1D5DB]"
          />
        </div>
        <div>
          <label className="block text-xs font-medium text-[#4B5563] mb-1">Thuế VAT (%)</label>
          <input
            type="number"
            min={0}
            max={30}
            value={cfg.vatPercent}
            onChange={(e) => setCfg({ ...cfg, vatPercent: Number(e.target.value) || 0 })}
            className="w-32 px-3.5 py-2 text-sm rounded-xl border border-[#D1D5DB]"
          />
        </div>
        <div>
          <label className="block text-xs font-medium text-[#4B5563] mb-1">Tên cửa hàng / Kho</label>
          <input
            value={cfg.storeName}
            onChange={(e) => setCfg({ ...cfg, storeName: e.target.value })}
            className="w-full px-3.5 py-2 text-sm rounded-xl border border-[#D1D5DB]"
          />
        </div>
        <button type="submit" className="px-5 py-2.5 rounded-xl bg-[#2563EB] hover:bg-[#1D4ED8] text-white text-sm font-semibold cursor-pointer">
          Lưu cấu hình
        </button>
      </form>
    </div>
  );
}

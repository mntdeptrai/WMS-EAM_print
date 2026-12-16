import { useEffect, useState } from 'react';
import { api } from '../services/api';
import type { GoodsDelivery, InboundReceipt, StocktakeSession } from '../types';

interface NotifyProps {
  onNotify: (msg: string, isError?: boolean) => void;
}

export function InboundPage({ onNotify }: NotifyProps) {
  const [receipts, setReceipts] = useState<InboundReceipt[]>([]);
  const [loading, setLoading] = useState(false);

  async function load() {
    setLoading(true);
    try {
      setReceipts(await api.getInboundReceipts());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải phiếu nhập kho.', true);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  async function handleDelete(id: string) {
    try {
      await api.deleteInboundReceipt(id);
      onNotify('Đã xóa phiếu nhập kho.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không xóa được phiếu nhập.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <h1 className="text-xl font-bold text-[#111827]">Nhập kho</h1>
        <button
          type="button"
          onClick={() => void load()}
          className="px-3.5 py-1.5 text-xs font-medium rounded-xl bg-white border border-[#E5E7EB] hover:bg-[#F9FAFB] cursor-pointer"
        >
          Làm mới
        </button>
      </div>
      <div className="flex-1 min-h-0 bg-white border border-[#E6E4DD] rounded-2xl p-4 overflow-auto">
        <table className="w-full text-sm border-collapse">
          <thead>
            <tr className="border-b border-[#E5E7EB] text-left text-xs text-[#6B7280]">
              <th className="py-2 px-3">Mã phiếu</th>
              <th className="py-2 px-3">Nhà cung cấp</th>
              <th className="py-2 px-3">Kho</th>
              <th className="py-2 px-3">Trạng thái</th>
              <th className="py-2 px-3 text-right">Tổng SL</th>
              <th className="py-2 px-3">Ngày tạo</th>
              <th className="py-2 px-3 text-right">Thao tác</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#F3F4F6]">
            {loading ? (
              <tr><td colSpan={7} className="py-6 text-center text-[#6B7280]">Đang tải...</td></tr>
            ) : receipts.length === 0 ? (
              <tr><td colSpan={7} className="py-6 text-center text-[#9CA3AF]">Chưa có phiếu nhập kho nào.</td></tr>
            ) : (
              receipts.map((r) => (
                <tr key={r.id} className="hover:bg-[#F9FAFB]">
                  <td className="py-2.5 px-3 font-mono text-xs">{r.code || r.receipt_code || r.id}</td>
                  <td className="py-2.5 px-3">{r.supplier_name || '-'}</td>
                  <td className="py-2.5 px-3">{r.warehouse_name || '-'}</td>
                  <td className="py-2.5 px-3">{r.status || '-'}</td>
                  <td className="py-2.5 px-3 text-right font-semibold">{r.total_qty ?? r.lines?.length ?? 0}</td>
                  <td className="py-2.5 px-3 text-xs text-[#6B7280]">{r.created_at || '-'}</td>
                  <td className="py-2.5 px-3 text-right">
                    <button
                      type="button"
                      onClick={() => void handleDelete(r.id)}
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

export function OutboundPage({ onNotify }: NotifyProps) {
  const [deliveries, setDeliveries] = useState<GoodsDelivery[]>([]);
  const [loading, setLoading] = useState(false);

  async function load() {
    setLoading(true);
    try {
      setDeliveries(await api.getGoodsDeliveries());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải phiếu xuất điều chuyển.', true);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  async function handleDelete(id: string) {
    try {
      await api.deleteGoodsDelivery(id);
      onNotify('Đã xóa phiếu xuất.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không xóa được phiếu xuất.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <h1 className="text-xl font-bold text-[#111827]">Xuất điều chuyển</h1>
        <button
          type="button"
          onClick={() => void load()}
          className="px-3.5 py-1.5 text-xs font-medium rounded-xl bg-white border border-[#E5E7EB] hover:bg-[#F9FAFB] cursor-pointer"
        >
          Làm mới
        </button>
      </div>
      <div className="flex-1 min-h-0 bg-white border border-[#E6E4DD] rounded-2xl p-4 overflow-auto">
        <table className="w-full text-sm border-collapse">
          <thead>
            <tr className="border-b border-[#E5E7EB] text-left text-xs text-[#6B7280]">
              <th className="py-2 px-3">Mã phiếu</th>
              <th className="py-2 px-3">Đích đến</th>
              <th className="py-2 px-3">Kho xuất</th>
              <th className="py-2 px-3">Trạng thái</th>
              <th className="py-2 px-3 text-right">Tổng SL</th>
              <th className="py-2 px-3">Ngày tạo</th>
              <th className="py-2 px-3 text-right">Thao tác</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#F3F4F6]">
            {loading ? (
              <tr><td colSpan={7} className="py-6 text-center text-[#6B7280]">Đang tải...</td></tr>
            ) : deliveries.length === 0 ? (
              <tr><td colSpan={7} className="py-6 text-center text-[#9CA3AF]">Chưa có phiếu xuất điều chuyển.</td></tr>
            ) : (
              deliveries.map((g) => (
                <tr key={g.id} className="hover:bg-[#F9FAFB]">
                  <td className="py-2.5 px-3 font-mono text-xs">{g.code || g.gdn_code || g.id}</td>
                  <td className="py-2.5 px-3">{g.destination || '-'}</td>
                  <td className="py-2.5 px-3">{g.warehouse_name || '-'}</td>
                  <td className="py-2.5 px-3">{g.status || '-'}</td>
                  <td className="py-2.5 px-3 text-right font-semibold">{g.total_qty ?? 0}</td>
                  <td className="py-2.5 px-3 text-xs text-[#6B7280]">{g.created_at || '-'}</td>
                  <td className="py-2.5 px-3 text-right">
                    <button
                      type="button"
                      onClick={() => void handleDelete(g.id)}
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

export function StocktakePage({ onNotify }: NotifyProps) {
  const [sessions, setSessions] = useState<StocktakeSession[]>([]);
  const [loading, setLoading] = useState(false);

  async function load() {
    setLoading(true);
    try {
      setSessions(await api.getStocktakes());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải phiếu kiểm kê.', true);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  async function handleDelete(id: string) {
    try {
      await api.deleteStocktake(id);
      onNotify('Đã xóa phiếu kiểm kê.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không xóa được phiếu kiểm kê.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <h1 className="text-xl font-bold text-[#111827]">Phiếu kiểm kê</h1>
        <button
          type="button"
          onClick={() => void load()}
          className="px-3.5 py-1.5 text-xs font-medium rounded-xl bg-white border border-[#E5E7EB] hover:bg-[#F9FAFB] cursor-pointer"
        >
          Làm mới
        </button>
      </div>
      <div className="flex-1 min-h-0 bg-white border border-[#E6E4DD] rounded-2xl p-4 overflow-auto">
        <table className="w-full text-sm border-collapse">
          <thead>
            <tr className="border-b border-[#E5E7EB] text-left text-xs text-[#6B7280]">
              <th className="py-2 px-3">Mã phiếu</th>
              <th className="py-2 px-3">Kho</th>
              <th className="py-2 px-3">Trạng thái</th>
              <th className="py-2 px-3 text-right">Dự kiến</th>
              <th className="py-2 px-3 text-right">Thực tế</th>
              <th className="py-2 px-3">Ngày tạo</th>
              <th className="py-2 px-3 text-right">Thao tác</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#F3F4F6]">
            {loading ? (
              <tr><td colSpan={7} className="py-6 text-center text-[#6B7280]">Đang tải...</td></tr>
            ) : sessions.length === 0 ? (
              <tr><td colSpan={7} className="py-6 text-center text-[#9CA3AF]">Chưa có phiếu kiểm kê.</td></tr>
            ) : (
              sessions.map((s) => (
                <tr key={s.id} className="hover:bg-[#F9FAFB]">
                  <td className="py-2.5 px-3 font-mono text-xs">{s.code || s.id}</td>
                  <td className="py-2.5 px-3">{s.warehouse_name || '-'}</td>
                  <td className="py-2.5 px-3">{s.status || '-'}</td>
                  <td className="py-2.5 px-3 text-right">{s.expected_qty ?? 0}</td>
                  <td className="py-2.5 px-3 text-right font-semibold">{s.counted_qty ?? 0}</td>
                  <td className="py-2.5 px-3 text-xs text-[#6B7280]">{s.created_at || '-'}</td>
                  <td className="py-2.5 px-3 text-right">
                    <button
                      type="button"
                      onClick={() => void handleDelete(s.id)}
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

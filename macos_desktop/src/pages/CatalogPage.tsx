import { useEffect, useMemo, useState } from 'react';
import * as XLSX from 'xlsx';
import { api } from '../services/api';
import type { WmsItem } from '../types';

interface CatalogPageProps {
  onNotify: (msg: string, isError?: boolean) => void;
}

export function CatalogPage({ onNotify }: CatalogPageProps) {
  const [items, setItems] = useState<WmsItem[]>([]);
  const [search, setSearch] = useState('');
  const [loading, setLoading] = useState(false);
  const [sku, setSku] = useState('');
  const [name, setName] = useState('');
  const [unit, setUnit] = useState('Cái');
  const [price, setPrice] = useState('0');

  async function loadItems() {
    setLoading(true);
    try {
      setItems(await api.getItems());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải danh mục.', true);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void loadItems();
  }, []);

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return items;
    return items.filter(
      (i) =>
        (i.sku ?? '').toLowerCase().includes(q) ||
        (i.name ?? '').toLowerCase().includes(q),
    );
  }, [items, search]);

  async function handleAdd(e: React.FormEvent) {
    e.preventDefault();
    if (!sku.trim() || !name.trim()) {
      onNotify('Nhập đủ Mã SKU và Tên sản phẩm.', true);
      return;
    }
    try {
      await api.createItem({
        sku: sku.trim(),
        name: name.trim(),
        unit: unit.trim() || 'Cái',
        retail_price: Number(price) || 0,
      });
      setSku('');
      setName('');
      setPrice('0');
      onNotify('Đã thêm sản phẩm mới.');
      await loadItems();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không thêm được sản phẩm.', true);
    }
  }

  async function handleDelete(id: string) {
    try {
      await api.deleteItem(id);
      onNotify('Đã xóa sản phẩm.');
      await loadItems();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không xóa được sản phẩm.', true);
    }
  }

  async function handleImportExcel(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    try {
      const buf = await file.arrayBuffer();
      const wb = XLSX.read(buf, { type: 'array' });
      const sheet = wb.Sheets[wb.SheetNames[0]];
      const rows = XLSX.utils.sheet_to_json<Record<string, unknown>>(sheet);
      const mapped = rows
        .map((r) => ({
          sku: String(r.sku ?? r.SKU ?? r['Mã SP'] ?? '').trim(),
          name: String(r.name ?? r['Tên SP'] ?? r['Tên sản phẩm'] ?? '').trim(),
          unit: String(r.unit ?? r['ĐVT'] ?? 'Cái').trim(),
          retail_price: Number(r.retail_price ?? r['Giá bán'] ?? r['Giá'] ?? 0) || 0,
        }))
        .filter((x) => x.sku && x.name);
      if (mapped.length === 0) {
        onNotify('Không đọc được dòng sản phẩm hợp lệ trong tệp Excel.', true);
        return;
      }
      await api.batchCreateItems(mapped);
      onNotify(`Đã nhập ${mapped.length} sản phẩm từ Excel.`);
      await loadItems();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi nhập Excel.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-center justify-between gap-3">
        <h1 className="text-xl font-bold text-[#111827]">Danh mục sản phẩm</h1>
        <div className="flex items-center gap-2">
          <label className="px-3.5 py-1.5 text-xs font-medium rounded-xl bg-white border border-[#E5E7EB] hover:bg-[#F9FAFB] cursor-pointer">
            Nhập Excel / CSV
            <input type="file" accept=".xlsx,.xls,.csv" className="hidden" onChange={(e) => void handleImportExcel(e)} />
          </label>
          <button
            type="button"
            onClick={() => void loadItems()}
            className="px-3.5 py-1.5 text-xs font-medium rounded-xl bg-white border border-[#E5E7EB] hover:bg-[#F9FAFB] cursor-pointer"
          >
            Làm mới
          </button>
        </div>
      </div>

      <form
        onSubmit={(e) => void handleAdd(e)}
        className="bg-white border border-[#E6E4DD] rounded-2xl p-4 grid grid-cols-12 gap-2.5 items-end"
      >
        <div className="col-span-2">
          <label className="block text-xs text-[#6B7280] mb-1">SKU</label>
          <input value={sku} onChange={(e) => setSku(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-5">
          <label className="block text-xs text-[#6B7280] mb-1">Tên sản phẩm</label>
          <input value={name} onChange={(e) => setName(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-2">
          <label className="block text-xs text-[#6B7280] mb-1">Giá bán</label>
          <input type="number" value={price} onChange={(e) => setPrice(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-1">
          <label className="block text-xs text-[#6B7280] mb-1">ĐVT</label>
          <input value={unit} onChange={(e) => setUnit(e.target.value)} className="w-full px-3 py-1.5 text-sm rounded-xl border border-[#D1D5DB]" />
        </div>
        <div className="col-span-2">
          <button type="submit" className="w-full py-2 rounded-xl bg-[#2563EB] hover:bg-[#1D4ED8] text-white text-sm font-semibold cursor-pointer">
            + Thêm SP
          </button>
        </div>
      </form>

      <div className="flex-1 min-h-0 bg-white border border-[#E6E4DD] rounded-2xl p-4 flex flex-col">
        <input
          type="text"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          placeholder="Tìm theo SKU hoặc tên sản phẩm..."
          className="w-full max-w-md px-3.5 py-1.5 text-sm rounded-xl border border-[#D1D5DB] mb-3"
        />
        <div className="flex-1 overflow-auto">
          <table className="w-full text-sm border-collapse">
            <thead>
              <tr className="border-b border-[#E5E7EB] text-left text-xs text-[#6B7280]">
                <th className="py-2 px-3">SKU</th>
                <th className="py-2 px-3">Tên sản phẩm</th>
                <th className="py-2 px-3">ĐVT</th>
                <th className="py-2 px-3 text-right">Giá bán</th>
                <th className="py-2 px-3 text-right">Tồn kho</th>
                <th className="py-2 px-3 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#F3F4F6]">
              {loading ? (
                <tr><td colSpan={6} className="py-6 text-center text-[#6B7280]">Đang tải...</td></tr>
              ) : filtered.length === 0 ? (
                <tr><td colSpan={6} className="py-6 text-center text-[#9CA3AF]">Không có dữ liệu sản phẩm.</td></tr>
              ) : (
                filtered.map((item) => (
                  <tr key={item.id} className="hover:bg-[#F9FAFB]">
                    <td className="py-2.5 px-3 font-mono text-xs">{item.sku}</td>
                    <td className="py-2.5 px-3 font-medium">{item.name}</td>
                    <td className="py-2.5 px-3">{item.unit || 'Cái'}</td>
                    <td className="py-2.5 px-3 text-right font-semibold">{(item.retail_price ?? 0).toLocaleString('vi-VN')}</td>
                    <td className="py-2.5 px-3 text-right">{item.stock ?? 0}</td>
                    <td className="py-2.5 px-3 text-right">
                      <button
                        type="button"
                        onClick={() => void handleDelete(item.id)}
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
    </div>
  );
}

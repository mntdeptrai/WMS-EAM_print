import {
  Download,
  FileSpreadsheet,
  Image as ImageIcon,
  Pencil,
  Plus,
  RefreshCw,
  Search,
  Trash2,
  X,
} from 'lucide-react';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import * as XLSX from 'xlsx';
import { api, formatMoney, getItemPrice } from '../services/api';
import type { WmsItem } from '../types';

interface CatalogPageProps {
  onNotify: (msg: string, isError?: boolean) => void;
}

interface ProductFormState {
  id?: string;
  sku: string;
  name: string;
  unit: string;
  retailPrice: string;
  imageUrl: string;
}

export function CatalogPage({ onNotify }: CatalogPageProps) {
  const [items, setItems] = useState<WmsItem[]>([]);
  const [query, setQuery] = useState('');
  const [selectedId, setSelectedId] = useState('');
  const [modalForm, setModalForm] = useState<ProductFormState | null>(null);
  const [saving, setSaving] = useState(false);
  const [importPreview, setImportPreview] = useState<Array<Partial<WmsItem>> | null>(null);
  const [importing, setImporting] = useState(false);

  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const imageInputRef = useRef<HTMLInputElement | null>(null);

  const load = useCallback(async () => {
    try {
      setItems(await api.getItems());
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được danh mục sản phẩm.', true);
    }
  }, [onNotify]);

  useEffect(() => {
    void load();
  }, [load]);

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return items;
    return items.filter(
      (i) =>
        (i.sku || '').toLowerCase().includes(q) ||
        (i.name || '').toLowerCase().includes(q)
    );
  }, [items, query]);

  const selectedItem = useMemo(
    () => items.find((i) => i.id === selectedId) || null,
    [items, selectedId]
  );

  function openAddModal() {
    setModalForm({
      sku: '',
      name: '',
      unit: 'Cái',
      retailPrice: '0',
      imageUrl: '',
    });
  }

  function openEditModal(item: WmsItem) {
    setModalForm({
      id: item.id,
      sku: item.sku || '',
      name: item.name || '',
      unit: item.unit || 'Cái',
      retailPrice: String(getItemPrice(item)),
      imageUrl: item.image_url || '',
    });
  }

  async function handleSaveProduct(e: React.FormEvent) {
    e.preventDefault();
    if (!modalForm) return;
    const sku = modalForm.sku.trim();
    const name = modalForm.name.trim();
    if (!sku || !name) {
      onNotify('Vui lòng nhập Mã SKU và Tên sản phẩm.', true);
      return;
    }
    setSaving(true);
    try {
      const payload: Partial<WmsItem> = {
        sku,
        barcode: sku,
        name,
        unit: modalForm.unit.trim() || 'Cái',
        retail_price: Number(modalForm.retailPrice) || 0,
        image_url: modalForm.imageUrl.trim(),
      };
      if (modalForm.id) {
        await api.updateItem(modalForm.id, payload);
        onNotify('Đã cập nhật sản phẩm.');
      } else {
        await api.createItem(payload);
        onNotify('Đã thêm sản phẩm mới.');
      }
      setModalForm(null);
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lưu sản phẩm thất bại.', true);
    } finally {
      setSaving(false);
    }
  }

  async function handleDeleteSelected() {
    if (!selectedItem) return;
    if (!window.confirm(`Xóa sản phẩm "${selectedItem.sku} — ${selectedItem.name}"?`)) return;
    try {
      await api.deleteItem(selectedItem.id);
      setSelectedId('');
      onNotify('Đã xóa sản phẩm.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Xóa sản phẩm thất bại.', true);
    }
  }

  function handleDownloadTemplate() {
    const sample = [
      {
        SKU: 'AO-POLO-01',
        'Tên sản phẩm': 'Áo Polo Nam Cotton',
        'Đơn vị tính': 'Cái',
        'Giá bán': 250000,
      },
      {
        SKU: 'QUAN-JEAN-01',
        'Tên sản phẩm': 'Quần Jean Slimfit',
        'Đơn vị tính': 'Cái',
        'Giá bán': 350000,
      },
    ];
    const ws = XLSX.utils.json_to_sheet(sample);
    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, 'SanPham');
    XLSX.writeFile(wb, 'Mau_Nhap_San_Pham.xlsx');
    onNotify('Đã tải file mẫu Mau_Nhap_San_Pham.xlsx.');
  }

  async function handlePickExcel(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    if (!file) return;
    try {
      const data = await file.arrayBuffer();
      const wb = XLSX.read(data, { type: 'array' });
      const sheet = wb.Sheets[wb.SheetNames[0]];
      const rows = XLSX.utils.sheet_to_json<Record<string, unknown>>(sheet, { defval: '' });
      const parsed: Array<Partial<WmsItem>> = rows
        .map((r) => {
          const sku = String(r.sku ?? r.SKU ?? r['Mã SKU'] ?? '').trim();
          const name = String(r.name ?? r['Tên sản phẩm'] ?? r['Ten SP'] ?? '').trim();
          const unit = String(r.unit ?? r['Đơn vị tính'] ?? r['ĐVT'] ?? 'Cái').trim() || 'Cái';
          const price = Number(r.retail_price ?? r['Giá bán'] ?? r['Giá'] ?? 0) || 0;
          const imageUrl = String(r.image_url ?? r['Ảnh'] ?? '').trim();
          return { sku, barcode: sku, name, unit, retail_price: price, image_url: imageUrl };
        })
        .filter((x) => x.sku && x.name);

      if (parsed.length === 0) {
        onNotify('File Excel không có dòng sản phẩm hợp lệ (cần cột SKU và Tên sản phẩm).', true);
      } else {
        setImportPreview(parsed);
      }
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Đọc file Excel thất bại.', true);
    } finally {
      e.target.value = '';
    }
  }

  async function handleConfirmImport() {
    if (!importPreview || importPreview.length === 0) return;
    setImporting(true);
    try {
      await api.batchCreateItems(importPreview);
      onNotify(`Đã nhập ${importPreview.length} sản phẩm thành công.`);
      setImportPreview(null);
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Nhập Excel thất bại.', true);
    } finally {
      setImporting(false);
    }
  }

  function handlePickImageFile(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    if (!file || !modalForm) return;
    const reader = new FileReader();
    reader.onload = () => {
      if (typeof reader.result === 'string') {
        setModalForm((prev) => (prev ? { ...prev, imageUrl: reader.result as string } : prev));
      }
    };
    reader.readAsDataURL(file);
    e.target.value = '';
  }

  return (
    <div
      className="h-full flex flex-col gap-4"
      onKeyDown={(e) => {
        if (e.key === 'Delete' && selectedItem && !modalForm && document.activeElement?.tagName !== 'INPUT') {
          void handleDeleteSelected();
        }
      }}
    >
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26] leading-tight">Danh mục sản phẩm</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Quản lý mã SKU, tên sản phẩm, đơn vị tính và giá bán.
          </p>
        </div>
        <div className="flex items-center gap-2 flex-wrap justify-end">
          <button type="button" onClick={() => void load()} className="wms-btn-secondary">
            <RefreshCw className="w-4 h-4" />
            <span>Làm mới</span>
          </button>
          <button type="button" onClick={() => fileInputRef.current?.click()} className="wms-btn-secondary">
            <FileSpreadsheet className="w-4 h-4" />
            <span>Nhập Excel</span>
          </button>
          <button
            type="button"
            disabled={!selectedItem}
            onClick={() => selectedItem && openEditModal(selectedItem)}
            className="wms-btn-secondary"
          >
            <Pencil className="w-4 h-4" />
            <span>Sửa</span>
          </button>
          <button
            type="button"
            disabled={!selectedItem}
            onClick={() => void handleDeleteSelected()}
            className="wms-btn-danger"
          >
            <Trash2 className="w-4 h-4" />
            <span>Xóa</span>
          </button>
          <button type="button" onClick={openAddModal} className="wms-btn-primary">
            <Plus className="w-4 h-4" />
            <span>Thêm sản phẩm</span>
          </button>
          <input
            ref={fileInputRef}
            type="file"
            accept=".xlsx,.xls,.csv"
            className="hidden"
            onChange={handlePickExcel}
          />
        </div>
      </div>

      <div className="flex items-center justify-between gap-3">
        <div className="relative w-full max-w-[500px]">
          <Search className="w-4 h-4 text-[#626B7C] absolute left-3 top-1/2 -translate-y-1/2" />
          <input
            type="text"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="Tìm theo mã SKU hoặc tên sản phẩm"
            className="wms-input w-full pl-9"
          />
        </div>
        <button type="button" onClick={handleDownloadTemplate} className="wms-btn-secondary shrink-0">
          <Download className="w-4 h-4" />
          <span>Tải mẫu Excel</span>
        </button>
      </div>

      <div className="flex-1 min-h-0 wms-card overflow-auto">
        <table className="w-full text-[13px] border-collapse">
          <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
            <tr>
              <th className="py-2.5 px-3 text-left w-[58px]">STT</th>
              <th className="py-2.5 px-3 text-left w-[64px]">Ảnh</th>
              <th className="py-2.5 px-3 text-left w-[170px]">Mã SKU</th>
              <th className="py-2.5 px-3 text-left">Tên sản phẩm</th>
              <th className="py-2.5 px-3 text-left w-[120px]">Đơn vị tính</th>
              <th className="py-2.5 px-3 text-right w-[150px]">Giá bán</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[#E5E2D9]">
            {filtered.map((item, idx) => {
              const isSel = selectedId === item.id;
              return (
                <tr
                  key={item.id}
                  onClick={() => setSelectedId(item.id)}
                  onDoubleClick={() => openEditModal(item)}
                  className={`cursor-pointer ${isSel ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                >
                  <td className="py-2 px-3 text-[#626B7C]">{idx + 1}</td>
                  <td className="py-2 px-3">
                    {item.image_url ? (
                      <img
                        src={item.image_url}
                        alt={item.name}
                        className="w-9 h-9 rounded-[7px] object-cover border border-[#E5E2D9] bg-white"
                      />
                    ) : (
                      <div className="w-9 h-9 rounded-[7px] border border-[#E5E2D9] bg-[#FAF9F5] flex items-center justify-center text-[#9CA3AF]">
                        <ImageIcon className="w-4 h-4" />
                      </div>
                    )}
                  </td>
                  <td className="py-2 px-3 font-mono font-medium text-[#161B26]">{item.sku}</td>
                  <td className="py-2 px-3 font-medium text-[#161B26]">{item.name}</td>
                  <td className="py-2 px-3 text-[#444D5E]">{item.unit || 'Cái'}</td>
                  <td className="py-2 px-3 text-right font-semibold text-[#161B26]">
                    {formatMoney(getItemPrice(item))}
                  </td>
                </tr>
              );
            })}
            {filtered.length === 0 && (
              <tr>
                <td colSpan={6} className="py-16 text-center text-[#626B7C]">
                  Chưa có sản phẩm nào trong danh mục.
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {modalForm && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <form onSubmit={handleSaveProduct} className="wms-card w-full max-w-[540px] p-6 space-y-4">
            <div className="flex items-center justify-between">
              <h3 className="text-[17px] font-bold text-[#161B26]">
                {modalForm.id ? 'Sửa sản phẩm' : 'Thêm sản phẩm'}
              </h3>
              <button type="button" onClick={() => setModalForm(null)} className="cursor-pointer text-[#626B7C]">
                <X className="w-4 h-4" />
              </button>
            </div>

            <div>
              <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Mã SKU *</label>
              <input
                type="text"
                autoFocus
                value={modalForm.sku}
                onChange={(e) => setModalForm({ ...modalForm, sku: e.target.value })}
                placeholder="Ví dụ: AO-POLO-01"
                className="wms-input w-full font-mono"
              />
            </div>

            <div>
              <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Tên sản phẩm *</label>
              <input
                type="text"
                value={modalForm.name}
                onChange={(e) => setModalForm({ ...modalForm, name: e.target.value })}
                placeholder="Tên hiển thị trên hóa đơn và tem nhãn"
                className="wms-input w-full"
              />
            </div>

            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Giá bán VNĐ</label>
                <input
                  type="number"
                  min={0}
                  value={modalForm.retailPrice}
                  onChange={(e) => setModalForm({ ...modalForm, retailPrice: e.target.value })}
                  placeholder="0"
                  className="wms-input w-full"
                />
              </div>
              <div>
                <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">Đơn vị tính</label>
                <input
                  type="text"
                  value={modalForm.unit}
                  onChange={(e) => setModalForm({ ...modalForm, unit: e.target.value })}
                  placeholder="Cái, Bộ, Chiếc, Hộp..."
                  className="wms-input w-full"
                />
              </div>
            </div>

            <div>
              <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">
                Ảnh sản phẩm
              </label>
              <div className="flex items-center gap-2.5">
                {modalForm.imageUrl ? (
                  <img
                    src={modalForm.imageUrl}
                    alt="Preview"
                    className="w-11 h-11 rounded-[8px] object-cover border border-[#E5E2D9] shrink-0"
                  />
                ) : (
                  <div className="w-11 h-11 rounded-[8px] border border-[#E5E2D9] bg-[#FAF9F5] flex items-center justify-center text-[#9CA3AF] shrink-0">
                    <ImageIcon className="w-5 h-5" />
                  </div>
                )}
                <input
                  type="text"
                  value={modalForm.imageUrl}
                  onChange={(e) => setModalForm({ ...modalForm, imageUrl: e.target.value })}
                  placeholder="Link ảnh https://... hoặc bấm Chọn ảnh..."
                  className="wms-input flex-1 text-[12.5px]"
                />
                <button
                  type="button"
                  onClick={() => imageInputRef.current?.click()}
                  className="wms-btn-secondary shrink-0 text-[12.5px]"
                >
                  Chọn ảnh...
                </button>
                <input
                  ref={imageInputRef}
                  type="file"
                  accept="image/*"
                  className="hidden"
                  onChange={handlePickImageFile}
                />
              </div>
            </div>

            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setModalForm(null)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" disabled={saving} className="wms-btn-primary">
                {saving ? 'Đang lưu...' : modalForm.id ? 'Lưu thay đổi' : 'Lưu sản phẩm'}
              </button>
            </div>
          </form>
        </div>
      )}

      {importPreview && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <div className="wms-card w-full max-w-[820px] max-h-[82vh] flex flex-col overflow-hidden">
            <div className="px-5 py-4 border-b border-[#E5E2D9] flex items-center justify-between">
              <h3 className="text-[16px] font-bold text-[#161B26]">
                Xem trước dữ liệu nhập Excel ({importPreview.length} sản phẩm)
              </h3>
              <button type="button" onClick={() => setImportPreview(null)} className="cursor-pointer text-[#626B7C]">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="flex-1 overflow-auto">
              <table className="w-full text-[13px] border-collapse">
                <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0">
                  <tr>
                    <th className="py-2 px-3 text-left w-[56px]">STT</th>
                    <th className="py-2 px-3 text-left w-[150px]">Mã SKU</th>
                    <th className="py-2 px-3 text-left">Tên sản phẩm</th>
                    <th className="py-2 px-3 text-left w-[110px]">Đơn vị tính</th>
                    <th className="py-2 px-3 text-right w-[130px]">Giá bán</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E5E2D9]">
                  {importPreview.map((r, i) => (
                    <tr key={`${r.sku}-${i}`}>
                      <td className="py-2 px-3 text-[#626B7C]">{i + 1}</td>
                      <td className="py-2 px-3 font-mono">{r.sku}</td>
                      <td className="py-2 px-3">{r.name}</td>
                      <td className="py-2 px-3">{r.unit}</td>
                      <td className="py-2 px-3 text-right font-medium">{formatMoney(r.retail_price)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="px-5 py-3.5 border-t border-[#E5E2D9] flex justify-end gap-2 bg-white">
              <button type="button" onClick={() => setImportPreview(null)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="button" disabled={importing} onClick={handleConfirmImport} className="wms-btn-primary">
                {importing ? 'Đang nhập...' : `Xác nhận nhập ${importPreview.length} sản phẩm`}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

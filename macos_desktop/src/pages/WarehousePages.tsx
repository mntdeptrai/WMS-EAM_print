import {
  Check,
  FileSpreadsheet,
  History,
  Plus,
  Printer,
  RefreshCw,
  Search,
  Trash2,
  X,
} from 'lucide-react';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import * as XLSX from 'xlsx';
import { api, formatDateTime, formatNumber } from '../services/api';
import { subscribeRfidTag } from '../services/rfid';
import type {
  GoodsDelivery,
  InboundOrder,
  InboundReceipt,
  InboundReceiptLine,
  StocktakeDetail,
  StocktakeItemRecord,
  StocktakeSession,
  WmsAsset,
  WmsBin,
  WmsCustomer,
  WmsItem,
  WmsSupplier,
  WmsWarehouse,
} from '../types';

interface PageProps {
  onNotify: (msg: string, isError?: boolean) => void;
}

interface DraftInboundLine {
  key: string;
  item: WmsItem;
  binId: string;
  binCode: string;
  epcs: Array<{ epc: string; quantity: number }>;
}

const OUTBOUND_REASONS = [
  'Xuất điều chuyển',
  'Xuất chuyển kho nội bộ',
  'Xuất cho chi nhánh / đại lý',
  'Xuất trả nhà cung cấp',
  'Xuất bảo hành / sửa chữa',
  'Xuất mẫu / trưng bày',
  'Xuất hủy / hỏng',
  'Lý do khác...',
];

function makeReceiptCode(prefix: string): string {
  const now = new Date();
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${prefix}-${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`;
}

function parseEpcsJson(line?: { epcs?: string[]; epcs_json?: string; epc?: string; rfid_epc?: string }): string[] {
  if (!line) return [];
  if (Array.isArray(line.epcs) && line.epcs.length > 0) return line.epcs;
  if (line.epcs_json) {
    try {
      const parsed = JSON.parse(line.epcs_json);
      if (Array.isArray(parsed)) {
        return parsed.map((v) => (typeof v === 'string' ? v : String(v?.epc ?? ''))).filter(Boolean);
      }
    } catch {
    }
  }
  const single = line.epc || line.rfid_epc;
  return single ? [single] : [];
}

export function InboundPage({ onNotify }: PageProps) {
  const [subTab, setSubTab] = useState<'create' | 'po' | 'history'>('create');
  const [inboundOrders, setInboundOrders] = useState<InboundOrder[]>([]);
  const [selectedPoId, setSelectedPoId] = useState('');
  const poFileInputRef = useRef<HTMLInputElement | null>(null);
  const [receipts, setReceipts] = useState<InboundReceipt[]>([]);
  const [items, setItems] = useState<WmsItem[]>([]);
  const [suppliers, setSuppliers] = useState<WmsSupplier[]>([]);
  const [warehouses, setWarehouses] = useState<WmsWarehouse[]>([]);
  const [bins, setBins] = useState<WmsBin[]>([]);

  const [code, setCode] = useState(() => makeReceiptCode('PN'));
  const [notes, setNotes] = useState('');
  const [supplierId, setSupplierId] = useState('');
  const [binId, setBinId] = useState('');
  const [itemId, setItemId] = useState('');
  const [draftLines, setDraftLines] = useState<DraftInboundLine[]>([]);
  const [selectedLineKey, setSelectedLineKey] = useState('');
  const [epcInput, setEpcInput] = useState('');
  const [epcQty, setEpcQty] = useState('1');
  const [submitting, setSubmitting] = useState(false);

  const [showAddSupplier, setShowAddSupplier] = useState(false);
  const [newSupplier, setNewSupplier] = useState({ code: '', name: '', phone: '', address: '' });
  const [showAddBin, setShowAddBin] = useState(false);
  const [newBin, setNewBin] = useState({ code: '', name: '' });

  const [historyQuery, setHistoryQuery] = useState('');
  const [selectedReceiptId, setSelectedReceiptId] = useState('');
  const [selectedHistoryLineIdx, setSelectedHistoryLineIdx] = useState(0);
  const [printReceipt, setPrintReceipt] = useState<InboundReceipt | null>(null);

  const loadAll = useCallback(async () => {
    try {
      const [r, po, it, sup, wh, b] = await Promise.all([
        api.getInboundReceipts().catch(() => [] as InboundReceipt[]),
        api.getInboundOrders().catch(() => [] as InboundOrder[]),
        api.getItems().catch(() => [] as WmsItem[]),
        api.getSuppliers().catch(() => [] as WmsSupplier[]),
        api.getWarehouses().catch(() => [] as WmsWarehouse[]),
        api.getBins().catch(() => [] as WmsBin[]),
      ]);
      setReceipts(r);
      setInboundOrders(po);
      setItems(it);
      setSuppliers(sup);
      setWarehouses(wh);
      setBins(b);
      if (r.length > 0 && !selectedReceiptId) setSelectedReceiptId(r[0].id);
      if (po.length > 0 && !selectedPoId) setSelectedPoId(po[0].id);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được dữ liệu nhập kho.', true);
    }
  }, [onNotify, selectedReceiptId, selectedPoId]);

  const handleImportPoFile = async (file: File) => {
    try {
      const buf = await file.arrayBuffer();
      const wb = XLSX.read(buf, { type: 'array' });
      const firstSheet = wb.SheetNames[0];
      if (!firstSheet) {
        onNotify('File Excel/CSV không có dữ liệu.', true);
        return;
      }
      const rows = XLSX.utils.sheet_to_json<unknown[]>(wb.Sheets[firstSheet], { header: 1, defval: '' });
      if (rows.length === 0) {
        onNotify('File rỗng.', true);
        return;
      }
      const norm = (v: unknown) =>
        String(v ?? '')
          .trim()
          .toLowerCase()
          .normalize('NFD')
          .replace(/[\u0300-\u036f]/g, '')
          .replace(/đ/g, 'd')
          .replace(/[^a-z0-9]/g, '');

      const headers = (rows[0] || []).map(norm);
      let poCol = -1;
      let skuCol = -1;
      let nameCol = -1;
      let qtyCol = -1;
      let epcCol = -1;
      let supplierCol = -1;
      let hasHeader = false;
      headers.forEach((h, i) => {
        if (!h) return;
        if (h === 'po' || h.includes('mapo') || h.includes('madon') || h.includes('pono') || h.includes('orderno')) {
          poCol = i;
          hasHeader = true;
        } else if (h === 'sku' || h.includes('masp') || h.includes('masanpham') || h.includes('mahang') || h.includes('barcode') || h.includes('itemcode')) {
          skuCol = i;
          hasHeader = true;
        } else if (h.includes('tensp') || h.includes('tensanpham') || h.includes('tenhang') || h === 'name' || h.includes('productname')) {
          nameCol = i;
          hasHeader = true;
        } else if (h === 'sl' || h === 'qty' || h.includes('soluong') || h.includes('quantity') || h.includes('required')) {
          qtyCol = i;
          hasHeader = true;
        } else if (h === 'epc' || h.includes('rfid') || h.includes('maepc') || h === 'serial') {
          epcCol = i;
          hasHeader = true;
        } else if (h.includes('ncc') || h.includes('nhacungcap') || h.includes('supplier') || h.includes('vendor')) {
          supplierCol = i;
          hasHeader = true;
        }
      });

      const startRow = hasHeader ? 1 : 0;
      if (skuCol < 0) skuCol = 0;
      if (nameCol < 0 && headers.length > 1 && qtyCol !== 1) nameCol = 1;
      if (qtyCol < 0 && headers.length > 2) qtyCol = 2;

      let detectedPo = '';
      let detectedSup = '';
      const merged = new Map<string, { sku: string; name: string; required_qty: number; expected_epcs: string[] }>();
      for (let r = startRow; r < rows.length; r++) {
        const row = rows[r] || [];
        if (poCol >= 0 && !detectedPo) {
          const pv = String(row[poCol] ?? '').trim();
          if (pv) detectedPo = pv.toUpperCase();
        }
        if (supplierCol >= 0 && !detectedSup) {
          const sv = String(row[supplierCol] ?? '').trim();
          if (sv) detectedSup = sv;
        }
        const sku = String(row[skuCol] ?? '').trim();
        if (!sku) continue;
        const name = nameCol >= 0 ? String(row[nameCol] ?? '').trim() : '';
        const epc = epcCol >= 0 ? String(row[epcCol] ?? '').replace(/\s+/g, '').trim().toUpperCase() : '';
        const rawQty = qtyCol >= 0 ? Number(String(row[qtyCol] ?? '').replace(/[,\s]/g, '')) : 1;
        const qty = Number.isFinite(rawQty) && rawQty > 0 ? Math.round(rawQty) : 1;
        const key = sku.toUpperCase();
        const cur = merged.get(key);
        if (!cur) {
          merged.set(key, { sku, name, required_qty: qty, expected_epcs: epc ? [epc] : [] });
        } else {
          cur.required_qty += qty;
          if (!cur.name && name) cur.name = name;
          if (epc && !cur.expected_epcs.includes(epc)) cur.expected_epcs.push(epc);
        }
      }

      const poItems = Array.from(merged.values());
      if (poItems.length === 0) {
        onNotify('Không tìm thấy dòng sản phẩm hợp lệ (thiếu cột SKU).', true);
        return;
      }

      const defaultCode = detectedPo || `PO-${new Date().toISOString().slice(0, 19).replace(/[-:T]/g, '').slice(0, 14)}`;
      const res = (await api.createInboundOrder({
        code: defaultCode,
        supplier_name: detectedSup,
        notes: `Import PO từ file ${file.name}`,
        items: poItems,
      })) as { success?: boolean; code?: string; total_required?: number; error?: string };

      if (res?.success === false) {
        onNotify(res.error || 'Import đơn PO thất bại.', true);
        return;
      }
      onNotify(`Đã import đơn ${res?.code || defaultCode} (${res?.total_required || poItems.length} SP) — PDA đã thấy đơn này!`);
      setSubTab('po');
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi đọc file PO.', true);
    }
  };

  useEffect(() => {
    void loadAll();
  }, [loadAll]);

  const activeDraftLine = useMemo(
    () => draftLines.find((l) => l.key === selectedLineKey) || null,
    [draftLines, selectedLineKey]
  );

  const recentInboundEpcsRef = useRef<Map<string, number>>(new Map());
  const inboundRfidRef = useRef<(epc: string) => void>(() => {});
  inboundRfidRef.current = (raw: string) => {
    if (submitting || subTab !== 'create' || !activeDraftLine) return;
    const epc = raw.trim().toUpperCase();
    if (!epc) return;
    const now = Date.now();
    const recentTs = recentInboundEpcsRef.current.get(epc);
    if (recentTs && now - recentTs < 8000) return;
    setDraftLines((prev) =>
      prev.map((l) => {
        if (l.key !== activeDraftLine.key) return l;
        if (l.epcs.some((e) => e.epc === epc)) return l;
        return { ...l, epcs: [...l.epcs, { epc, quantity: 1 }] };
      })
    );
  };

  useEffect(() => {
    return subscribeRfidTag((ev) => {
      inboundRfidRef.current(ev.epc);
    });
  }, []);

  function handleAddDraftLine() {
    const item = items.find((i) => i.id === itemId);
    if (!item) {
      onNotify('Vui lòng chọn sản phẩm nhập kho.', true);
      return;
    }
    const bin = bins.find((b) => b.id === binId);
    const key = `${item.id}_${bin?.id || 'none'}_${Date.now()}`;
    const line: DraftInboundLine = {
      key,
      item,
      binId: bin?.id || '',
      binCode: bin?.code || '',
      epcs: [],
    };
    setDraftLines((prev) => [...prev, line]);
    setSelectedLineKey(key);
  }

  function handleAddEpcToLine() {
    if (!activeDraftLine) {
      onNotify('Vui lòng chọn một dòng sản phẩm trước.', true);
      return;
    }
    const raw = epcInput.trim().toUpperCase();
    if (!raw) return;
    const qty = Math.max(1, Math.floor(Number(epcQty) || 1));
    setDraftLines((prev) =>
      prev.map((l) => {
        if (l.key !== activeDraftLine.key) return l;
        if (l.epcs.some((e) => e.epc === raw)) return l;
        return { ...l, epcs: [...l.epcs, { epc: raw, quantity: qty }] };
      })
    );
    setEpcInput('');
    setEpcQty('1');
  }

  async function handleSubmitInbound() {
    if (draftLines.length === 0) {
      onNotify('Phiếu nhập chưa có dòng sản phẩm nào.', true);
      return;
    }
    const sup = suppliers.find((s) => s.id === supplierId);
    const defaultWh = warehouses[0]?.id || '';
    setSubmitting(true);
    try {
      await api.createInboundReceipt({
        code: code.trim().toUpperCase() || makeReceiptCode('PN'),
        supplier_id: sup?.id || '',
        supplier_name: sup?.name || '',
        notes: notes.trim(),
        warehouse_id: defaultWh,
        lines: draftLines.map((l) => ({
          item_id: l.item.id,
          sku: l.item.sku,
          bin_id: l.binId,
          bin_code: l.binCode,
          warehouse_id: defaultWh,
          epcs: l.epcs.map((e) => e.epc),
          epc_items: l.epcs.map((e) => ({
            epc: e.epc,
            quantity: e.quantity,
            is_bulk: e.quantity > 1,
          })),
        })),
      });
      const committedAt = Date.now();
      for (const l of draftLines) {
        for (const e of l.epcs) {
          recentInboundEpcsRef.current.set(e.epc.trim().toUpperCase(), committedAt);
        }
      }
      onNotify('Đã tạo phiếu nhập kho thành công.');
      setCode(makeReceiptCode('PN'));
      setNotes('');
      setDraftLines([]);
      setSelectedLineKey('');
      await loadAll();
      setSubTab('history');
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Tạo phiếu nhập kho thất bại.', true);
    } finally {
      setSubmitting(false);
    }
  }

  async function handleQuickAddSupplier(e: React.FormEvent) {
    e.preventDefault();
    if (!newSupplier.name.trim()) return;
    try {
      await api.createSupplier({
        code: newSupplier.code.trim().toUpperCase() || `NCC-${Date.now().toString().slice(-4)}`,
        name: newSupplier.name.trim(),
        phone: newSupplier.phone.trim(),
        address: newSupplier.address.trim(),
      });
      const updated = await api.getSuppliers();
      setSuppliers(updated);
      const found = updated.find((s) => s.name === newSupplier.name.trim());
      if (found) setSupplierId(found.id);
      setShowAddSupplier(false);
      setNewSupplier({ code: '', name: '', phone: '', address: '' });
      onNotify('Đã thêm nhà cung cấp.');
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Thêm nhà cung cấp thất bại.', true);
    }
  }

  async function handleQuickAddBin(e: React.FormEvent) {
    e.preventDefault();
    if (!newBin.code.trim()) return;
    try {
      await api.createBin({
        warehouse_id: warehouses[0]?.id || '',
        code: newBin.code.trim().toUpperCase(),
        name: newBin.name.trim() || newBin.code.trim().toUpperCase(),
      });
      const updated = await api.getBins();
      setBins(updated);
      const found = updated.find((b) => b.code === newBin.code.trim().toUpperCase());
      if (found) setBinId(found.id);
      setShowAddBin(false);
      setNewBin({ code: '', name: '' });
      onNotify('Đã thêm vị trí ô cất.');
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Thêm ô cất thất bại.', true);
    }
  }

  const filteredReceipts = useMemo(() => {
    const q = historyQuery.trim().toLowerCase();
    if (!q) return receipts;
    return receipts.filter(
      (r) =>
        (r.code || r.receipt_code || '').toLowerCase().includes(q) ||
        (r.supplier_name || '').toLowerCase().includes(q) ||
        (r.notes || '').toLowerCase().includes(q) ||
        (r.lines || []).some((l) => (l.sku || '').toLowerCase().includes(q))
    );
  }, [receipts, historyQuery]);

  const selectedReceipt = useMemo(
    () => filteredReceipts.find((r) => r.id === selectedReceiptId) || filteredReceipts[0] || null,
    [filteredReceipts, selectedReceiptId]
  );

  const totalHistoryLines = useMemo(
    () => receipts.reduce((s, r) => s + (r.lines?.length || 0), 0),
    [receipts]
  );
  const totalHistoryTags = useMemo(
    () => receipts.reduce((s, r) => s + Number(r.total_items ?? r.total_qty ?? 0), 0),
    [receipts]
  );

  async function handleDeleteReceipt() {
    if (!selectedReceipt) return;
    if (!window.confirm(`Xóa phiếu nhập "${selectedReceipt.code || selectedReceipt.receipt_code || selectedReceipt.id}"?`)) {
      return;
    }
    try {
      await api.deleteInboundReceipt(selectedReceipt.id);
      onNotify('Đã xóa phiếu nhập kho.');
      setSelectedReceiptId('');
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Xóa phiếu thất bại.', true);
    }
  }

  if (subTab === 'po') {
    const activePo = inboundOrders.find((o) => o.id === selectedPoId) || inboundOrders[0] || null;
    return (
      <div className="h-full flex flex-col gap-4">
        <input
          ref={poFileInputRef}
          type="file"
          accept=".xlsx,.xls,.csv"
          className="hidden"
          onChange={(e) => {
            const f = e.target.files?.[0];
            e.target.value = '';
            if (f) void handleImportPoFile(f);
          }}
        />
        <div className="flex items-start justify-between gap-4">
          <div>
            <h1 className="text-[22px] font-bold text-[#161B26]">Đơn nhập kho theo PO</h1>
            <p className="text-[13px] text-[#626B7C] mt-0.5">
              Import đơn PO từ Excel/CSV trên máy tính để tay cầm PDA tự động nhìn thấy và quét đối chiếu nhập kho.
            </p>
          </div>
          <div className="flex items-center gap-2">
            <button type="button" onClick={() => poFileInputRef.current?.click()} className="wms-btn-primary">
              <FileSpreadsheet className="w-4 h-4" />
              <span>Import đơn PO (Excel/CSV)</span>
            </button>
            <button type="button" onClick={() => void loadAll()} className="wms-btn-secondary">
              <RefreshCw className="w-4 h-4" />
              <span>Làm mới</span>
            </button>
            <button type="button" onClick={() => setSubTab('create')} className="wms-btn-secondary">
              <Plus className="w-4 h-4" />
              <span>Nhập tự do</span>
            </button>
          </div>
        </div>

        <div className="flex-1 min-h-0 grid grid-cols-12 gap-4">
          <div className="col-span-5 wms-card overflow-auto">
            {inboundOrders.length === 0 ? (
              <div className="p-8 text-center text-[13px] text-[#626B7C]">
                Chưa có đơn PO nào. Bấm <strong>Import đơn PO (Excel/CSV)</strong> để tạo đơn cho PDA.
              </div>
            ) : (
              <div className="divide-y divide-[#E7EBF2]">
                {inboundOrders.map((po) => {
                  const st = (po.status || 'PENDING').toUpperCase();
                  const isDone = st === 'COMPLETED';
                  const selected = activePo?.id === po.id;
                  return (
                    <div
                      key={po.id}
                      onClick={() => setSelectedPoId(po.id)}
                      className={`p-3 cursor-pointer flex items-center justify-between gap-2 ${selected ? 'bg-[#EEF4FF]' : 'hover:bg-[#F7F9FC]'}`}
                    >
                      <div className="min-w-0">
                        <div className="font-mono font-bold text-[13px] text-[#161B26] truncate">{po.code}</div>
                        <div className="text-[12px] text-[#626B7C] truncate">
                          {po.supplier_name || 'Không có NCC'} · {formatDateTime(po.created_at)}
                        </div>
                      </div>
                      <div className="flex items-center gap-2 shrink-0">
                        <span className={`px-2 py-0.5 rounded text-[11px] font-bold ${isDone ? 'bg-emerald-50 text-emerald-700' : 'bg-blue-50 text-blue-700'}`}>
                          {po.total_received || 0}/{po.total_required || 0} SP
                        </span>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </div>

          <div className="col-span-7 wms-card p-4 flex flex-col gap-3 overflow-auto">
            {!activePo ? (
              <div className="text-[13px] text-[#626B7C]">Chọn một đơn PO để xem chi tiết.</div>
            ) : (
              <>
                <div className="flex items-center justify-between border-b border-[#E7EBF2] pb-2">
                  <div>
                    <div className="font-mono text-[15px] font-bold text-[#161B26]">{activePo.code}</div>
                    <div className="text-[12px] text-[#626B7C]">
                      NCC: {activePo.supplier_name || '-'} · Tiến độ: {activePo.total_received || 0}/{activePo.total_required || 0} SP
                    </div>
                  </div>
                  <button
                    type="button"
                    onClick={async () => {
                      if (!window.confirm(`Xóa đơn PO ${activePo.code}?`)) return;
                      await api.deleteInboundOrder(activePo.id);
                      onNotify(`Đã xóa đơn PO ${activePo.code}`);
                      setSelectedPoId('');
                      await loadAll();
                    }}
                    className="wms-btn-danger"
                  >
                    <Trash2 className="w-4 h-4" />
                    <span>Xóa PO</span>
                  </button>
                </div>
                <table className="w-full text-[13px]">
                  <thead>
                    <tr className="text-left text-[#626B7C] border-b border-[#E7EBF2]">
                      <th className="py-1.5">SKU</th>
                      <th className="py-1.5">Tên sản phẩm</th>
                      <th className="py-1.5 text-right">Đã nhập / Cần nhập</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[#F0F2F7]">
                    {(activePo.items || []).map((it, i) => (
                      <tr key={it.id || i}>
                        <td className="py-2 font-mono font-semibold">{it.sku}</td>
                        <td className="py-2">{it.name || it.sku}</td>
                        <td className="py-2 text-right font-bold">
                          {it.received_qty || 0} / {it.required_qty}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </>
            )}
          </div>
        </div>
      </div>
    );
  }

  if (subTab === 'history') {
    const selectedLine: InboundReceiptLine | undefined = selectedReceipt?.lines?.[selectedHistoryLineIdx];
    const selectedLineEpcs = parseEpcsJson(selectedLine);

    return (
      <div className="h-full flex flex-col gap-4">
        <div className="flex items-start justify-between gap-4">
          <div>
            <h1 className="text-[22px] font-bold text-[#161B26]">Chi tiết phiếu nhập</h1>
            <p className="text-[13px] text-[#626B7C] mt-0.5">
              Tra cứu lịch sử phiếu nhập kho, dòng sản phẩm và danh sách thẻ RFID.
            </p>
          </div>
          <div className="flex items-center gap-2">
            <button
              type="button"
              disabled={!selectedReceipt}
              onClick={() => selectedReceipt && setPrintReceipt(selectedReceipt)}
              className="wms-btn-secondary"
            >
              <Printer className="w-4 h-4" />
              <span>Xem & In phiếu</span>
            </button>
            <button
              type="button"
              disabled={!selectedReceipt}
              onClick={() => void handleDeleteReceipt()}
              className="wms-btn-danger"
            >
              <Trash2 className="w-4 h-4" />
              <span>Xóa phiếu</span>
            </button>
            <button type="button" onClick={() => void loadAll()} className="wms-btn-secondary">
              <RefreshCw className="w-4 h-4" />
              <span>Làm mới</span>
            </button>
            <button type="button" onClick={() => setSubTab('create')} className="wms-btn-primary">
              <Plus className="w-4 h-4" />
              <span>Tạo phiếu nhập</span>
            </button>
          </div>
        </div>

        <div className="grid grid-cols-3 gap-3.5">
          <div className="wms-stat-strip px-4 py-3">
            <div className="text-[12px] text-[#626B7C]">Tổng phiếu</div>
            <div className="text-[22px] font-bold text-[#161B26] mt-0.5">{formatNumber(receipts.length)}</div>
          </div>
          <div className="wms-stat-strip px-4 py-3">
            <div className="text-[12px] text-[#626B7C]">Tổng dòng SP</div>
            <div className="text-[22px] font-bold text-[#161B26] mt-0.5">{formatNumber(totalHistoryLines)}</div>
          </div>
          <div className="wms-stat-strip px-4 py-3">
            <div className="text-[12px] text-[#626B7C]">Tổng thẻ RFID</div>
            <div className="text-[22px] font-bold text-[#2563EB] mt-0.5">{formatNumber(totalHistoryTags)}</div>
          </div>
        </div>

        <div className="flex-1 min-h-0 grid grid-cols-2 gap-4">
          <div className="wms-card flex flex-col overflow-hidden">
            <div className="p-3 border-b border-[#E5E2D9] relative">
              <Search className="w-4 h-4 text-[#626B7C] absolute left-6 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={historyQuery}
                onChange={(e) => setHistoryQuery(e.target.value)}
                placeholder="Tìm theo mã phiếu, nhà cung cấp, SKU, ghi chú..."
                className="wms-input w-full pl-9 text-[13px]"
              />
            </div>
            <div className="flex-1 overflow-auto">
              <table className="w-full text-[12.5px] border-collapse">
                <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
                  <tr>
                    <th className="py-2.5 px-3 text-left">Mã phiếu nhập</th>
                    <th className="py-2.5 px-3 text-left">Thời gian</th>
                    <th className="py-2.5 px-3 text-left">Nhà cung cấp</th>
                    <th className="py-2.5 px-3 text-right">Số lượng</th>
                    <th className="py-2.5 px-3 text-left">Ghi chú</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E5E2D9]">
                  {filteredReceipts.map((r) => (
                    <tr
                      key={r.id}
                      onClick={() => {
                        setSelectedReceiptId(r.id);
                        setSelectedHistoryLineIdx(0);
                      }}
                      className={`cursor-pointer ${
                        selectedReceipt?.id === r.id ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'
                      }`}
                    >
                      <td className="py-2 px-3 font-mono font-medium">{r.code || r.receipt_code || r.id}</td>
                      <td className="py-2 px-3 text-[#626B7C]">{formatDateTime(r.created_at)}</td>
                      <td className="py-2 px-3">{r.supplier_name || '—'}</td>
                      <td className="py-2 px-3 text-right font-semibold">
                        {formatNumber(r.total_items ?? r.total_qty ?? 0)}
                      </td>
                      <td className="py-2 px-3 text-[#626B7C] truncate max-w-[140px]">{r.notes || '—'}</td>
                    </tr>
                  ))}
                  {filteredReceipts.length === 0 && (
                    <tr>
                      <td colSpan={5} className="py-12 text-center text-[#626B7C]">
                        Chưa có phiếu nhập kho nào.
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          <div className="wms-card flex flex-col overflow-hidden">
            <div className="px-4 py-3 border-b border-[#E5E2D9] bg-[#FAF9F5]">
              <div className="text-[14.5px] font-bold text-[#161B26]">
                {selectedReceipt
                  ? `Phiếu ${selectedReceipt.code || selectedReceipt.receipt_code || selectedReceipt.id}`
                  : 'Chọn phiếu nhập để xem chi tiết'}
              </div>
              {selectedReceipt && (
                <div className="text-[12px] text-[#626B7C] mt-0.5">
                  {formatDateTime(selectedReceipt.created_at)} · NCC: {selectedReceipt.supplier_name || '—'}
                </div>
              )}
            </div>
            <div className="flex-1 min-h-0 overflow-auto border-b border-[#E5E2D9]">
              <table className="w-full text-[12.5px] border-collapse">
                <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
                  <tr>
                    <th className="py-2 px-3 text-left w-[48px]">STT</th>
                    <th className="py-2 px-3 text-left">Mã SKU</th>
                    <th className="py-2 px-3 text-left">Sản phẩm</th>
                    <th className="py-2 px-3 text-left">Ô cất</th>
                    <th className="py-2 px-3 text-right">Số lượng</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E5E2D9]">
                  {(selectedReceipt?.lines || []).map((l, idx) => (
                    <tr
                      key={`${l.sku}-${idx}`}
                      onClick={() => setSelectedHistoryLineIdx(idx)}
                      className={`cursor-pointer ${
                        selectedHistoryLineIdx === idx ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'
                      }`}
                    >
                      <td className="py-2 px-3 text-[#626B7C]">{idx + 1}</td>
                      <td className="py-2 px-3 font-mono">{l.sku || '—'}</td>
                      <td className="py-2 px-3">{l.name || l.item_name || '—'}</td>
                      <td className="py-2 px-3 font-mono text-[#626B7C]">{l.bin_code || '—'}</td>
                      <td className="py-2 px-3 text-right font-semibold">
                        {formatNumber(l.quantity ?? l.qty ?? parseEpcsJson(l).length)}
                      </td>
                    </tr>
                  ))}
                  {(!selectedReceipt || (selectedReceipt.lines || []).length === 0) && (
                    <tr>
                      <td colSpan={5} className="py-8 text-center text-[#626B7C]">
                        Không có dòng sản phẩm.
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
            <div className="h-[170px] flex flex-col p-3 bg-[#FAF9F5]">
              <div className="text-[12px] font-semibold text-[#444D5E] mb-1.5">
                Danh sách thẻ RFID dòng đang chọn ({selectedLineEpcs.length})
              </div>
              <div className="flex-1 overflow-auto bg-white border border-[#E5E2D9] rounded-[8px] p-2 font-mono text-[11.5px] space-y-1">
                {selectedLineEpcs.map((epc) => (
                  <div key={epc} className="px-2 py-0.5 rounded bg-[#FAF9F5] text-[#161B26]">
                    {epc}
                  </div>
                ))}
                {selectedLineEpcs.length === 0 && (
                  <div className="text-[#626B7C] font-sans text-[12px] p-2">Không có thẻ RFID ghi nhận.</div>
                )}
              </div>
            </div>
          </div>
        </div>

        {printReceipt && (
          <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
            <div className="wms-card w-full max-w-[680px] max-h-[88vh] flex flex-col overflow-hidden">
              <div className="px-5 py-3.5 border-b border-[#E5E2D9] flex items-center justify-between">
                <div className="font-bold text-[15px]">Xem & In phiếu nhập kho</div>
                <button type="button" onClick={() => setPrintReceipt(null)} className="cursor-pointer text-[#626B7C]">
                  <X className="w-4 h-4" />
                </button>
              </div>
              <div className="p-6 overflow-auto wms-printable space-y-4">
                <div className="text-center border-b border-[#E5E2D9] pb-3">
                  <div className="text-[18px] font-bold">PHIẾU NHẬP KHO</div>
                  <div className="text-[12.5px] text-[#626B7C] mt-0.5">
                    Mã phiếu: {printReceipt.code || printReceipt.receipt_code || printReceipt.id} ·{' '}
                    {formatDateTime(printReceipt.created_at)}
                  </div>
                </div>
                <div className="text-[13px] space-y-1">
                  <div>
                    <strong>Nhà cung cấp:</strong> {printReceipt.supplier_name || '—'}
                  </div>
                  <div>
                    <strong>Ghi chú:</strong> {printReceipt.notes || '—'}
                  </div>
                </div>
                <table className="w-full text-[12.5px] border border-[#E5E2D9] border-collapse">
                  <thead className="bg-[#FAF9F5]">
                    <tr>
                      <th className="border border-[#E5E2D9] py-2 px-2 text-left">STT</th>
                      <th className="border border-[#E5E2D9] py-2 px-2 text-left">Mã SKU</th>
                      <th className="border border-[#E5E2D9] py-2 px-2 text-left">Tên sản phẩm</th>
                      <th className="border border-[#E5E2D9] py-2 px-2 text-left">Ô cất</th>
                      <th className="border border-[#E5E2D9] py-2 px-2 text-right">SL</th>
                    </tr>
                  </thead>
                  <tbody>
                    {(printReceipt.lines || []).map((l, idx) => (
                      <tr key={idx}>
                        <td className="border border-[#E5E2D9] py-1.5 px-2">{idx + 1}</td>
                        <td className="border border-[#E5E2D9] py-1.5 px-2 font-mono">{l.sku}</td>
                        <td className="border border-[#E5E2D9] py-1.5 px-2">{l.name || l.item_name}</td>
                        <td className="border border-[#E5E2D9] py-1.5 px-2 font-mono">{l.bin_code || '—'}</td>
                        <td className="border border-[#E5E2D9] py-1.5 px-2 text-right font-semibold">
                          {l.quantity ?? l.qty ?? parseEpcsJson(l).length}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="px-5 py-3 border-t border-[#E5E2D9] flex justify-end gap-2">
                <button type="button" onClick={() => setPrintReceipt(null)} className="wms-btn-secondary">
                  Đóng
                </button>
                <button type="button" onClick={() => window.print()} className="wms-btn-primary">
                  <Printer className="w-4 h-4" />
                  <span>In phiếu</span>
                </button>
              </div>
            </div>
          </div>
        )}
      </div>
    );
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26]">Nhập kho</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Tạo phiếu nhập mới, phân bổ ô cất và gán danh sách thẻ RFID cho từng dòng hàng.
          </p>
        </div>
        <input
          ref={poFileInputRef}
          type="file"
          accept=".xlsx,.xls,.csv"
          className="hidden"
          onChange={(e) => {
            const f = e.target.files?.[0];
            e.target.value = '';
            if (f) void handleImportPoFile(f);
          }}
        />
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => poFileInputRef.current?.click()} className="wms-btn-primary">
            <FileSpreadsheet className="w-4 h-4" />
            <span>Import đơn PO</span>
          </button>
          <button type="button" onClick={() => setSubTab('po')} className="wms-btn-secondary">
            <span>Đơn PO ({inboundOrders.length})</span>
          </button>
          <button type="button" onClick={() => setSubTab('history')} className="wms-btn-secondary">
            <History className="w-4 h-4" />
            <span>Chi tiết phiếu nhập ({receipts.length})</span>
          </button>
          <button type="button" onClick={() => void loadAll()} className="wms-btn-secondary">
            <RefreshCw className="w-4 h-4" />
            <span>Làm mới</span>
          </button>
        </div>
      </div>

      <div className="flex-1 min-h-0 grid grid-cols-12 gap-4">
        <div className="col-span-6 wms-card p-4 flex flex-col gap-3 overflow-hidden">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Mã phiếu nhập</label>
              <input
                type="text"
                value={code}
                onChange={(e) => setCode(e.target.value.toUpperCase())}
                className="wms-input w-full font-mono uppercase text-[13px]"
              />
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Ghi chú</label>
              <input
                type="text"
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
                placeholder="Ghi chú phiếu nhập..."
                className="wms-input w-full text-[13px]"
              />
            </div>
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Nhà cung cấp</label>
              <div className="flex gap-1.5">
                <select
                  value={supplierId}
                  onChange={(e) => setSupplierId(e.target.value)}
                  className="wms-input flex-1 text-[13px]"
                >
                  <option value="">-- Chọn nhà cung cấp --</option>
                  {suppliers.map((s) => (
                    <option key={s.id} value={s.id}>
                      {s.code ? `${s.code} · ` : ''}
                      {s.name}
                    </option>
                  ))}
                </select>
                <button
                  type="button"
                  onClick={() => setShowAddSupplier(true)}
                  className="wms-btn-secondary px-2.5 shrink-0"
                  title="Thêm nhà cung cấp"
                >
                  <Plus className="w-4 h-4" />
                </button>
              </div>
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Vị trí ô cất</label>
              <div className="flex gap-1.5">
                <select
                  value={binId}
                  onChange={(e) => setBinId(e.target.value)}
                  className="wms-input flex-1 text-[13px]"
                >
                  <option value="">-- Chọn ô cất --</option>
                  {bins.map((b) => (
                    <option key={b.id} value={b.id}>
                      {b.code} {b.name && b.name !== b.code ? `· ${b.name}` : ''}
                    </option>
                  ))}
                </select>
                <button
                  type="button"
                  onClick={() => setShowAddBin(true)}
                  className="wms-btn-secondary px-2.5 shrink-0"
                  title="Thêm ô cất"
                >
                  <Plus className="w-4 h-4" />
                </button>
              </div>
            </div>
          </div>

          <div className="flex gap-2 items-end">
            <div className="flex-1">
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Sản phẩm nhập kho</label>
              <select
                value={itemId}
                onChange={(e) => setItemId(e.target.value)}
                className="wms-input w-full text-[13px]"
              >
                <option value="">-- Chọn sản phẩm --</option>
                {items.map((i) => (
                  <option key={i.id} value={i.id}>
                    {i.sku} · {i.name}
                  </option>
                ))}
              </select>
            </div>
            <button type="button" onClick={handleAddDraftLine} className="wms-btn-secondary shrink-0">
              <Plus className="w-4 h-4" />
              <span>Thêm dòng</span>
            </button>
            <button
              type="button"
              disabled={!selectedLineKey}
              onClick={() => {
                setDraftLines((prev) => prev.filter((l) => l.key !== selectedLineKey));
                setSelectedLineKey('');
              }}
              className="wms-btn-danger shrink-0"
            >
              <Trash2 className="w-4 h-4" />
            </button>
          </div>

          <div className="flex-1 min-h-0 border border-[#E5E2D9] rounded-[9px] overflow-auto">
            <table className="w-full text-[12.5px] border-collapse">
              <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
                <tr>
                  <th className="py-2 px-2.5 text-left w-[44px]">STT</th>
                  <th className="py-2 px-2.5 text-left">Mã SKU</th>
                  <th className="py-2 px-2.5 text-left">Sản phẩm</th>
                  <th className="py-2 px-2.5 text-left">Ô cất</th>
                  <th className="py-2 px-2.5 text-right">SL</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E5E2D9]">
                {draftLines.map((l, i) => {
                  const qty = l.epcs.reduce((s, e) => s + e.quantity, 0);
                  return (
                    <tr
                      key={l.key}
                      onClick={() => setSelectedLineKey(l.key)}
                      className={`cursor-pointer ${selectedLineKey === l.key ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                    >
                      <td className="py-2 px-2.5 text-[#626B7C]">{i + 1}</td>
                      <td className="py-2 px-2.5 font-mono">{l.item.sku}</td>
                      <td className="py-2 px-2.5 font-medium">{l.item.name}</td>
                      <td className="py-2 px-2.5 font-mono text-[#626B7C]">{l.binCode || '—'}</td>
                      <td className="py-2 px-2.5 text-right font-semibold">{qty}</td>
                    </tr>
                  );
                })}
                {draftLines.length === 0 && (
                  <tr>
                    <td colSpan={5} className="py-10 text-center text-[#626B7C]">
                      Chọn sản phẩm và bấm "Thêm dòng" để bắt đầu phiếu nhập.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>

          <button
            type="button"
            disabled={submitting || draftLines.length === 0}
            onClick={handleSubmitInbound}
            className="wms-btn-primary w-full h-[44px]"
          >
            <Check className="w-4 h-4" />
            <span>{submitting ? 'Đang nhập kho...' : 'Nhập kho'}</span>
          </button>
        </div>

        <div className="col-span-6 wms-card p-4 flex flex-col gap-3 overflow-hidden">
          <div>
            <div className="text-[15px] font-bold text-[#161B26]">
              Thẻ RFID dòng đang chọn · {activeDraftLine ? activeDraftLine.epcs.length : 0}
            </div>
            <div className="text-[12.5px] text-[#626B7C] mt-0.5">
              {activeDraftLine
                ? `${activeDraftLine.item.sku} — ${activeDraftLine.item.name}`
                : 'Chọn một dòng sản phẩm ở bên trái để thêm hoặc quét mã EPC.'}
            </div>
          </div>

          <div className="flex gap-2">
            <input
              type="text"
              disabled={!activeDraftLine}
              value={epcInput}
              onChange={(e) => setEpcInput(e.target.value.toUpperCase())}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  e.preventDefault();
                  handleAddEpcToLine();
                }
              }}
              placeholder="Quét hoặc nhập mã EPC (24 ký tự HEX)..."
              className="wms-input flex-1 font-mono uppercase text-[13px]"
            />
            <input
              type="number"
              min={1}
              disabled={!activeDraftLine}
              value={epcQty}
              onChange={(e) => setEpcQty(e.target.value)}
              className="wms-input w-[76px] text-center text-[13px]"
              title="Số lượng trên thẻ"
            />
            <button
              type="button"
              disabled={!activeDraftLine}
              onClick={handleAddEpcToLine}
              className="wms-btn-primary shrink-0"
            >
              Thêm thẻ
            </button>
          </div>

          <div className="flex-1 min-h-0 border border-[#E5E2D9] rounded-[9px] bg-[#FAF9F5] overflow-auto p-2.5 space-y-1.5">
            {activeDraftLine?.epcs.map((e, i) => (
              <div
                key={e.epc}
                className="flex items-center justify-between bg-white border border-[#E5E2D9] rounded-[7px] px-3 py-1.5 text-[12.5px]"
              >
                <div className="font-mono">
                  <span className="text-[#626B7C] mr-2">{i + 1}.</span>
                  <span>{e.epc}</span>
                  {e.quantity > 1 && (
                    <span className="ml-2 text-[11px] bg-[#E8EFFE] text-[#2563EB] px-1.5 py-0.5 rounded font-sans font-semibold">
                      Thùng ×{e.quantity}
                    </span>
                  )}
                </div>
                <button
                  type="button"
                  onClick={() =>
                    setDraftLines((prev) =>
                      prev.map((l) =>
                        l.key === activeDraftLine.key
                          ? { ...l, epcs: l.epcs.filter((x) => x.epc !== e.epc) }
                          : l
                      )
                    )
                  }
                  className="text-[#B91C1C] cursor-pointer text-[12px]"
                >
                  Xóa
                </button>
              </div>
            ))}
            {(!activeDraftLine || activeDraftLine.epcs.length === 0) && (
              <div className="py-12 text-center text-[12.5px] text-[#626B7C]">
                Chưa có thẻ RFID nào cho dòng này.
              </div>
            )}
          </div>

          <div className="flex gap-2">
            <button
              type="button"
              disabled={!activeDraftLine || activeDraftLine.epcs.length === 0}
              onClick={() =>
                activeDraftLine &&
                setDraftLines((prev) =>
                  prev.map((l) => (l.key === activeDraftLine.key ? { ...l, epcs: [] } : l))
                )
              }
              className="wms-btn-danger flex-1"
            >
              Xóa thẻ dòng này
            </button>
            <button
              type="button"
              onClick={() => {
                setCode(makeReceiptCode('PN'));
                setNotes('');
                setDraftLines([]);
                setSelectedLineKey('');
              }}
              className="wms-btn-secondary flex-1"
            >
              Làm mới phiếu
            </button>
          </div>
        </div>
      </div>

      {showAddSupplier && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <form onSubmit={handleQuickAddSupplier} className="wms-card w-full max-w-[420px] p-5 space-y-3">
            <div className="flex items-center justify-between">
              <h3 className="font-bold text-[15px]">Thêm nhà cung cấp</h3>
              <button type="button" onClick={() => setShowAddSupplier(false)} className="cursor-pointer">
                <X className="w-4 h-4" />
              </button>
            </div>
            <input
              type="text"
              value={newSupplier.code}
              onChange={(e) => setNewSupplier({ ...newSupplier, code: e.target.value.toUpperCase() })}
              placeholder="Mã NCC (tự sinh nếu trống)"
              className="wms-input w-full font-mono"
            />
            <input
              type="text"
              autoFocus
              value={newSupplier.name}
              onChange={(e) => setNewSupplier({ ...newSupplier, name: e.target.value })}
              placeholder="Tên nhà cung cấp *"
              className="wms-input w-full"
            />
            <input
              type="text"
              value={newSupplier.phone}
              onChange={(e) => setNewSupplier({ ...newSupplier, phone: e.target.value })}
              placeholder="Số điện thoại"
              className="wms-input w-full"
            />
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setShowAddSupplier(false)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" className="wms-btn-primary">
                Lưu
              </button>
            </div>
          </form>
        </div>
      )}

      {showAddBin && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <form onSubmit={handleQuickAddBin} className="wms-card w-full max-w-[380px] p-5 space-y-3">
            <div className="flex items-center justify-between">
              <h3 className="font-bold text-[15px]">Thêm vị trí ô cất</h3>
              <button type="button" onClick={() => setShowAddBin(false)} className="cursor-pointer">
                <X className="w-4 h-4" />
              </button>
            </div>
            <input
              type="text"
              autoFocus
              value={newBin.code}
              onChange={(e) => setNewBin({ ...newBin, code: e.target.value.toUpperCase() })}
              placeholder="Mã ô cất * (VD: A1-01)"
              className="wms-input w-full font-mono uppercase"
            />
            <input
              type="text"
              value={newBin.name}
              onChange={(e) => setNewBin({ ...newBin, name: e.target.value })}
              placeholder="Tên mô tả ô cất"
              className="wms-input w-full"
            />
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setShowAddBin(false)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" className="wms-btn-primary">
                Lưu
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}

export function OutboundPage({ onNotify }: PageProps) {
  const [subTab, setSubTab] = useState<'dispatch' | 'history'>('dispatch');
  const [rows, setRows] = useState<GoodsDelivery[]>([]);
  const [items, setItems] = useState<WmsItem[]>([]);
  const [assets, setAssets] = useState<WmsAsset[]>([]);
  const [customers, setCustomers] = useState<WmsCustomer[]>([]);
  const [selectedId, setSelectedId] = useState('');

  const [scanInput, setScanInput] = useState('');
  const [scannedEntries, setScannedEntries] = useState<Array<{ epc: string; sku: string; name: string; quantity: number }>>([]);
  const [dispatching, setDispatching] = useState(false);

  const [showCreateModal, setShowCreateModal] = useState(false);
  const [newCode, setNewCode] = useState(() => makeReceiptCode('PX'));
  const [deliveryMode, setDeliveryMode] = useState<'COUNT' | 'VERIFY'>('COUNT');
  const [customerId, setCustomerId] = useState('');
  const [customDestination, setCustomDestination] = useState('');
  const [reason, setReason] = useState(OUTBOUND_REASONS[0]);
  const [customReason, setCustomReason] = useState('');
  const [targetItemId, setTargetItemId] = useState('');
  const [targetQty, setTargetQty] = useState('1');
  const [targetItems, setTargetItems] = useState<Array<{ item: WmsItem; quantity: number }>>([]);

  const [historyQuery, setHistoryQuery] = useState('');
  const [selectedHistoryLineIdx, setSelectedHistoryLineIdx] = useState(0);

  const loadAll = useCallback(async () => {
    try {
      const [gdn, it, assts, custs] = await Promise.all([
        api.getGoodsDeliveries().catch(() => [] as GoodsDelivery[]),
        api.getItems().catch(() => [] as WmsItem[]),
        api.getAssets().catch(() => [] as WmsAsset[]),
        api.getCustomers().catch(() => [] as WmsCustomer[]),
      ]);
      setRows(gdn);
      setItems(it);
      setAssets(assts);
      setCustomers(custs);
      if (gdn.length > 0 && !selectedId) setSelectedId(gdn[0].id);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được dữ liệu xuất điều chuyển.', true);
    }
  }, [onNotify, selectedId]);

  useEffect(() => {
    void loadAll();
  }, [loadAll]);

  const selectedGdn = useMemo(
    () => rows.find((r) => r.id === selectedId) || rows[0] || null,
    [rows, selectedId]
  );

  const outboundRfidRef = useRef<(epc: string) => void>(() => {});
  outboundRfidRef.current = (raw: string) => {
    if (subTab !== 'dispatch' || !selectedGdn || (selectedGdn.status || '').toUpperCase() === 'COMPLETED') return;
    const epc = raw.trim().toUpperCase();
    if (!epc) return;
    setScannedEntries((prev) => {
      if (prev.some((e) => e.epc === epc)) return prev;
      const asset = assets.find((a) => (a.epc || a.rfid_epc || '').toUpperCase() === epc);
      const matchedItem = asset
        ? items.find((i) => i.id === asset.item_id || (i.sku || '').toUpperCase() === (asset.sku || '').toUpperCase())
        : items.find((i) => (i.sku || '').toUpperCase() === epc || (i.barcode || '').toUpperCase() === epc);
      return [
        ...prev,
        {
          epc,
          sku: matchedItem?.sku || asset?.sku || 'UNKNOWN',
          name: matchedItem?.name || asset?.item_name || 'Chưa đăng ký',
          quantity: 1,
        },
      ];
    });
  };

  useEffect(() => {
    return subscribeRfidTag((ev) => {
      outboundRfidRef.current(ev.epc);
    });
  }, []);

  function handleAddScan() {
    const raw = scanInput.trim().toUpperCase();
    if (!raw) return;
    if (scannedEntries.some((e) => e.epc === raw)) {
      setScanInput('');
      return;
    }
    const asset = assets.find((a) => (a.epc || a.rfid_epc || '').toUpperCase() === raw);
    const matchedItem = asset
      ? items.find((i) => i.id === asset.item_id || (i.sku || '').toUpperCase() === (asset.sku || '').toUpperCase())
      : items.find((i) => (i.sku || '').toUpperCase() === raw || (i.barcode || '').toUpperCase() === raw);

    setScannedEntries((prev) => [
      ...prev,
      {
        epc: raw,
        sku: matchedItem?.sku || asset?.sku || 'UNKNOWN',
        name: matchedItem?.name || asset?.item_name || 'Chưa đăng ký',
        quantity: 1,
      },
    ]);
    setScanInput('');
  }

  const groupedScan = useMemo(() => {
    const map = new Map<string, { sku: string; name: string; scanned: number; expected: number; epcs: string[] }>();
    const gdnItems = selectedGdn?.items || selectedGdn?.lines || [];
    for (const gi of gdnItems) {
      const sku = (gi.sku || '').toUpperCase();
      if (!sku) continue;
      map.set(sku, {
        sku: gi.sku || sku,
        name: gi.name || gi.item_name || sku,
        scanned: 0,
        expected: Number(gi.quantity || 0),
        epcs: [],
      });
    }
    for (const s of scannedEntries) {
      const key = s.sku.toUpperCase();
      const cur = map.get(key) || { sku: s.sku, name: s.name, scanned: 0, expected: 0, epcs: [] };
      cur.scanned += s.quantity;
      cur.epcs.push(s.epc);
      map.set(key, cur);
    }
    return Array.from(map.values());
  }, [selectedGdn, scannedEntries]);

  async function handleConfirmDispatch() {
    if (!selectedGdn) return;
    if (scannedEntries.length === 0) {
      onNotify('Chưa quét thẻ nào để xuất kho.', true);
      return;
    }
    setDispatching(true);
    try {
      await api.dispatchGoodsDelivery(selectedGdn.id, {
        scannedEpcs: scannedEntries.map((e) => e.epc),
        scannedItems: scannedEntries.map((e) => ({ epc: e.epc, quantity: e.quantity })),
      });
      onNotify('Đã xác nhận xuất điều chuyển.');
      setScannedEntries([]);
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Xác nhận xuất thất bại.', true);
    } finally {
      setDispatching(false);
    }
  }

  async function handleCreateGdn(e: React.FormEvent) {
    e.preventDefault();
    const cust = customers.find((c) => c.id === customerId);
    const destName = cust ? cust.name : customDestination.trim();
    if (!destName) {
      onNotify('Vui lòng chọn đối tác hoặc nhập nơi nhận.', true);
      return;
    }
    if (deliveryMode === 'VERIFY' && targetItems.length === 0) {
      onNotify('Chế độ Theo danh sách cần ít nhất 1 sản phẩm.', true);
      return;
    }
    try {
      await api.createGoodsDelivery({
        code: newCode.trim().toUpperCase() || makeReceiptCode('PX'),
        customer_id: cust?.id || '',
        customer: destName,
        reason: reason === 'Lý do khác...' ? customReason.trim() || 'Xuất điều chuyển' : reason,
        delivery_mode: deliveryMode,
        items: deliveryMode === 'VERIFY' ? targetItems.map((t) => ({ item_id: t.item.id, quantity: t.quantity })) : [],
      });
      onNotify('Đã tạo phiếu xuất điều chuyển.');
      setShowCreateModal(false);
      setNewCode(makeReceiptCode('PX'));
      setTargetItems([]);
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Tạo phiếu xuất thất bại.', true);
    }
  }

  async function handleDeleteSelected() {
    if (!selectedGdn) return;
    if (!window.confirm(`Xóa phiếu xuất "${selectedGdn.code || selectedGdn.gdn_code || selectedGdn.id}"?`)) return;
    try {
      await api.deleteGoodsDelivery(selectedGdn.id);
      setSelectedId('');
      onNotify('Đã xóa phiếu xuất.');
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Xóa phiếu thất bại.', true);
    }
  }

  function handleExportExcel() {
    const data = rows.map((r, i) => ({
      STT: i + 1,
      'Mã phiếu xuất': r.code || r.gdn_code || r.id,
      'Thời gian': formatDateTime(r.created_at),
      'Đơn vị nhận': r.customer || r.destination || '',
      'Lý do': r.reason || '',
      'Hình thức': r.delivery_mode === 'VERIFY' ? 'Theo danh sách' : 'Xuất tự do',
      'Trạng thái': r.status || '',
      'Tổng SL': r.dispatched_qty ?? r.total_qty ?? 0,
    }));
    const ws = XLSX.utils.json_to_sheet(data);
    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, 'PhieuXuat');
    XLSX.writeFile(wb, 'Lich_Su_Phieu_Xuat.xlsx');
    onNotify('Đã xuất file Lich_Su_Phieu_Xuat.xlsx.');
  }

  if (subTab === 'history') {
    const filtered = rows.filter((r) => {
      const q = historyQuery.trim().toLowerCase();
      if (!q) return true;
      return (
        (r.code || r.gdn_code || '').toLowerCase().includes(q) ||
        (r.customer || r.destination || '').toLowerCase().includes(q) ||
        (r.reason || '').toLowerCase().includes(q)
      );
    });
    const active = filtered.find((r) => r.id === selectedId) || filtered[0] || null;
    const activeLines = active?.items || active?.lines || [];
    const activeLine = activeLines[selectedHistoryLineIdx];
    const lineEpcs = parseEpcsJson(activeLine);
    const completedCount = rows.filter((r) => (r.status || '').toUpperCase() === 'COMPLETED').length;
    const totalDispatched = rows.reduce((s, r) => s + Number(r.dispatched_qty ?? r.total_qty ?? 0), 0);

    return (
      <div className="h-full flex flex-col gap-4">
        <div className="flex items-start justify-between gap-4">
          <div>
            <h1 className="text-[22px] font-bold text-[#161B26]">Chi tiết phiếu xuất</h1>
            <p className="text-[13px] text-[#626B7C] mt-0.5">Lịch sử xuất điều chuyển và danh sách thẻ đã xuất.</p>
          </div>
          <div className="flex items-center gap-2">
            <button type="button" onClick={handleExportExcel} className="wms-btn-secondary">
              <FileSpreadsheet className="w-4 h-4" />
              <span>Xuất Excel</span>
            </button>
            <button type="button" disabled={!active} onClick={() => void handleDeleteSelected()} className="wms-btn-danger">
              <Trash2 className="w-4 h-4" />
              <span>Xóa phiếu</span>
            </button>
            <button type="button" onClick={() => void loadAll()} className="wms-btn-secondary">
              <RefreshCw className="w-4 h-4" />
              <span>Làm mới</span>
            </button>
            <button type="button" onClick={() => setSubTab('dispatch')} className="wms-btn-primary">
              <span>Quét xuất kho</span>
            </button>
          </div>
        </div>

        <div className="grid grid-cols-3 gap-3.5">
          <div className="wms-stat-strip px-4 py-3">
            <div className="text-[12px] text-[#626B7C]">Tổng phiếu</div>
            <div className="text-[22px] font-bold mt-0.5">{formatNumber(rows.length)}</div>
          </div>
          <div className="wms-stat-strip px-4 py-3">
            <div className="text-[12px] text-[#626B7C]">Đã xuất kho</div>
            <div className="text-[22px] font-bold text-[#15803D] mt-0.5">{formatNumber(completedCount)}</div>
          </div>
          <div className="wms-stat-strip px-4 py-3">
            <div className="text-[12px] text-[#626B7C]">Tổng SL đã xuất</div>
            <div className="text-[22px] font-bold text-[#2563EB] mt-0.5">{formatNumber(totalDispatched)}</div>
          </div>
        </div>

        <div className="flex-1 min-h-0 grid grid-cols-2 gap-4">
          <div className="wms-card flex flex-col overflow-hidden">
            <div className="p-3 border-b border-[#E5E2D9] relative">
              <Search className="w-4 h-4 text-[#626B7C] absolute left-6 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={historyQuery}
                onChange={(e) => setHistoryQuery(e.target.value)}
                placeholder="Tìm mã phiếu xuất, đơn vị nhận..."
                className="wms-input w-full pl-9 text-[13px]"
              />
            </div>
            <div className="flex-1 overflow-auto">
              <table className="w-full text-[12.5px] border-collapse">
                <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0">
                  <tr>
                    <th className="py-2 px-3 text-left">Mã phiếu xuất</th>
                    <th className="py-2 px-3 text-left">Thời gian</th>
                    <th className="py-2 px-3 text-left">Đơn vị nhận</th>
                    <th className="py-2 px-3 text-right">SL</th>
                    <th className="py-2 px-3 text-left">Trạng thái</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E5E2D9]">
                  {filtered.map((r) => (
                    <tr
                      key={r.id}
                      onClick={() => {
                        setSelectedId(r.id);
                        setSelectedHistoryLineIdx(0);
                      }}
                      className={`cursor-pointer ${active?.id === r.id ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                    >
                      <td className="py-2 px-3 font-mono font-medium">{r.code || r.gdn_code || r.id}</td>
                      <td className="py-2 px-3 text-[#626B7C]">{formatDateTime(r.created_at)}</td>
                      <td className="py-2 px-3">{r.customer || r.destination || '—'}</td>
                      <td className="py-2 px-3 text-right font-semibold">{r.dispatched_qty ?? r.total_qty ?? 0}</td>
                      <td className="py-2 px-3">
                        <span
                          className={`px-2 py-0.5 rounded text-[11px] font-semibold ${
                            (r.status || '').toUpperCase() === 'COMPLETED'
                              ? 'bg-[#E1F4E8] text-[#15803D]'
                              : 'bg-[#FDF0DD] text-[#A64907]'
                          }`}
                        >
                          {(r.status || '').toUpperCase() === 'COMPLETED' ? 'Đã xuất kho' : 'Chờ xuất'}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>

          <div className="wms-card flex flex-col overflow-hidden">
            <div className="px-4 py-3 border-b border-[#E5E2D9] bg-[#FAF9F5] font-bold text-[14px]">
              {active ? `Chi tiết ${active.code || active.gdn_code}` : 'Chọn phiếu xuất'}
            </div>
            <div className="flex-1 overflow-auto border-b border-[#E5E2D9]">
              <table className="w-full text-[12.5px] border-collapse">
                <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0">
                  <tr>
                    <th className="py-2 px-3 text-left">STT</th>
                    <th className="py-2 px-3 text-left">Mã SKU</th>
                    <th className="py-2 px-3 text-left">Sản phẩm</th>
                    <th className="py-2 px-3 text-right">SL cần</th>
                    <th className="py-2 px-3 text-right">Đã xuất</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E5E2D9]">
                  {activeLines.map((l, idx) => (
                    <tr
                      key={idx}
                      onClick={() => setSelectedHistoryLineIdx(idx)}
                      className={`cursor-pointer ${selectedHistoryLineIdx === idx ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                    >
                      <td className="py-2 px-3 text-[#626B7C]">{idx + 1}</td>
                      <td className="py-2 px-3 font-mono">{l.sku || '—'}</td>
                      <td className="py-2 px-3">{l.name || l.item_name || '—'}</td>
                      <td className="py-2 px-3 text-right">{l.quantity ?? 0}</td>
                      <td className="py-2 px-3 text-right font-semibold">{l.dispatched_qty ?? l.scanned_qty ?? lineEpcs.length}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="h-[160px] p-3 bg-[#FAF9F5] flex flex-col">
              <div className="text-[12px] font-semibold text-[#444D5E] mb-1">Thẻ RFID đã xuất ({lineEpcs.length})</div>
              <div className="flex-1 overflow-auto bg-white border border-[#E5E2D9] rounded-[8px] p-2 font-mono text-[11.5px] space-y-1">
                {lineEpcs.map((e) => (
                  <div key={e} className="px-2 py-0.5 bg-[#FAF9F5] rounded">
                    {e}
                  </div>
                ))}
                {lineEpcs.length === 0 && <div className="text-[#626B7C] font-sans text-[12px]">Không có thẻ RFID.</div>}
              </div>
            </div>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26]">Xuất điều chuyển</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Tạo phiếu xuất kho và quét thẻ RFID / mã vạch để xác nhận điều chuyển.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" onClick={() => setSubTab('history')} className="wms-btn-secondary">
            <History className="w-4 h-4" />
            <span>Chi tiết phiếu xuất</span>
          </button>
          <button type="button" disabled={!selectedGdn} onClick={() => void handleDeleteSelected()} className="wms-btn-danger">
            <Trash2 className="w-4 h-4" />
            <span>Xóa phiếu</span>
          </button>
          <button
            type="button"
            onClick={() => {
              setNewCode(makeReceiptCode('PX'));
              setShowCreateModal(true);
            }}
            className="wms-btn-primary"
          >
            <Plus className="w-4 h-4" />
            <span>Tạo phiếu điều chuyển</span>
          </button>
        </div>
      </div>

      <div className="flex-1 min-h-0 grid grid-cols-2 gap-4">
        <div className="wms-card overflow-auto">
          <table className="w-full text-[12.5px] border-collapse">
            <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0 text-[#444D5E]">
              <tr>
                <th className="py-2.5 px-3 text-left">Mã phiếu xuất</th>
                <th className="py-2.5 px-3 text-left">Hình thức</th>
                <th className="py-2.5 px-3 text-left">Đơn vị nhận</th>
                <th className="py-2.5 px-3 text-left">Lý do</th>
                <th className="py-2.5 px-3 text-left">Trạng thái</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E5E2D9]">
              {rows.map((r) => (
                <tr
                  key={r.id}
                  onClick={() => {
                    setSelectedId(r.id);
                    setScannedEntries([]);
                  }}
                  className={`cursor-pointer ${selectedGdn?.id === r.id ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                >
                  <td className="py-2 px-3 font-mono font-medium">{r.code || r.gdn_code || r.id}</td>
                  <td className="py-2 px-3">{r.delivery_mode === 'VERIFY' ? 'Theo danh sách' : 'Xuất tự do'}</td>
                  <td className="py-2 px-3 font-medium">{r.customer || r.destination || '—'}</td>
                  <td className="py-2 px-3 text-[#626B7C]">{r.reason || '—'}</td>
                  <td className="py-2 px-3">
                    <span
                      className={`px-2 py-0.5 rounded text-[11px] font-semibold ${
                        (r.status || '').toUpperCase() === 'COMPLETED'
                          ? 'bg-[#E1F4E8] text-[#15803D]'
                          : 'bg-[#FDF0DD] text-[#A64907]'
                      }`}
                    >
                      {(r.status || '').toUpperCase() === 'COMPLETED' ? 'Đã xuất kho' : 'Chờ xuất'}
                    </span>
                  </td>
                </tr>
              ))}
              {rows.length === 0 && (
                <tr>
                  <td colSpan={5} className="py-12 text-center text-[#626B7C]">
                    Chưa có phiếu xuất điều chuyển nào.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>

        <div className="wms-card p-4 flex flex-col gap-3 overflow-hidden">
          <div>
            <div className="text-[15px] font-bold text-[#161B26]">
              {selectedGdn ? `Quét xuất: ${selectedGdn.code || selectedGdn.gdn_code}` : 'Chọn phiếu xuất bên trái'}
            </div>
            {selectedGdn && (
              <div className="text-[12.5px] text-[#626B7C] mt-0.5">
                Đơn vị nhận: {selectedGdn.customer || selectedGdn.destination || '—'} · Đã quét {scannedEntries.length} thẻ
              </div>
            )}
          </div>

          <div className="flex gap-2">
            <input
              type="text"
              disabled={!selectedGdn || (selectedGdn.status || '').toUpperCase() === 'COMPLETED'}
              value={scanInput}
              onChange={(e) => setScanInput(e.target.value.toUpperCase())}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  e.preventDefault();
                  handleAddScan();
                }
              }}
              placeholder="Quét thẻ RFID hoặc nhập mã SKU..."
              className="wms-input flex-1 font-mono uppercase text-[13px]"
            />
            <button
              type="button"
              disabled={!selectedGdn || (selectedGdn.status || '').toUpperCase() === 'COMPLETED'}
              onClick={handleAddScan}
              className="wms-btn-secondary shrink-0"
            >
              Thêm
            </button>
          </div>

          <div className="flex-1 min-h-0 border border-[#E5E2D9] rounded-[9px] overflow-auto">
            <table className="w-full text-[12.5px] border-collapse">
              <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0">
                <tr>
                  <th className="py-2 px-2.5 text-left">STT</th>
                  <th className="py-2 px-2.5 text-left">Mã SKU</th>
                  <th className="py-2 px-2.5 text-left">Sản phẩm</th>
                  <th className="py-2 px-2.5 text-right">Số lượng</th>
                  <th className="py-2 px-2.5 text-left">Trạng thái</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E5E2D9]">
                {groupedScan.map((g, i) => {
                  const isVerify = selectedGdn?.delivery_mode === 'VERIFY';
                  let badge = { label: 'OK', cls: 'bg-[#E1F4E8] text-[#15803D]' };
                  if (g.sku === 'UNKNOWN') badge = { label: 'CHƯA ĐK', cls: 'bg-[#FCE9E9] text-[#B91C1C]' };
                  else if (isVerify && g.expected === 0) badge = { label: 'SAI MÃ', cls: 'bg-[#FCE9E9] text-[#B91C1C]' };
                  else if (isVerify && g.scanned < g.expected) badge = { label: `THIẾU ${g.expected - g.scanned}`, cls: 'bg-[#FDF0DD] text-[#A64907]' };
                  else if (isVerify && g.scanned > g.expected) badge = { label: `DƯ ${g.scanned - g.expected}`, cls: 'bg-[#FCE9E9] text-[#B91C1C]' };
                  return (
                    <tr key={g.sku}>
                      <td className="py-2 px-2.5 text-[#626B7C]">{i + 1}</td>
                      <td className="py-2 px-2.5 font-mono">{g.sku}</td>
                      <td className="py-2 px-2.5">{g.name}</td>
                      <td className="py-2 px-2.5 text-right font-semibold">
                        {isVerify ? `${g.scanned} / ${g.expected}` : g.scanned}
                      </td>
                      <td className="py-2 px-2.5">
                        <span className={`px-2 py-0.5 rounded text-[11px] font-semibold ${badge.cls}`}>{badge.label}</span>
                      </td>
                    </tr>
                  );
                })}
                {groupedScan.length === 0 && (
                  <tr>
                    <td colSpan={5} className="py-10 text-center text-[#626B7C]">
                      Chưa có dữ liệu quét xuất kho.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>

          <div className="flex gap-2">
            <button type="button" onClick={() => setScannedEntries([])} className="wms-btn-secondary flex-1">
              Làm mới lượt quét
            </button>
            <button
              type="button"
              disabled={!selectedGdn || dispatching || scannedEntries.length === 0}
              onClick={handleConfirmDispatch}
              className="wms-btn-primary flex-1"
            >
              <Check className="w-4 h-4" />
              <span>{dispatching ? 'Đang xuất...' : 'Xác nhận xuất điều chuyển'}</span>
            </button>
          </div>
        </div>
      </div>

      {showCreateModal && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <form onSubmit={handleCreateGdn} className="wms-card w-full max-w-[560px] max-h-[88vh] overflow-auto p-6 space-y-3.5">
            <div className="flex items-center justify-between">
              <h3 className="text-[16px] font-bold">Tạo phiếu xuất điều chuyển</h3>
              <button type="button" onClick={() => setShowCreateModal(false)} className="cursor-pointer">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Mã phiếu xuất</label>
                <input
                  type="text"
                  value={newCode}
                  onChange={(e) => setNewCode(e.target.value.toUpperCase())}
                  className="wms-input w-full font-mono uppercase"
                />
              </div>
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Hình thức xuất *</label>
                <select
                  value={deliveryMode}
                  onChange={(e) => setDeliveryMode(e.target.value as 'COUNT' | 'VERIFY')}
                  className="wms-input w-full"
                >
                  <option value="COUNT">Xuất tự do</option>
                  <option value="VERIFY">Theo danh sách</option>
                </select>
              </div>
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Đối tác / khách có sẵn</label>
                <select value={customerId} onChange={(e) => setCustomerId(e.target.value)} className="wms-input w-full">
                  <option value="">-- Nơi nhận khác --</option>
                  {customers.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Hoặc nhập nơi nhận</label>
                <input
                  type="text"
                  disabled={Boolean(customerId)}
                  value={customDestination}
                  onChange={(e) => setCustomDestination(e.target.value)}
                  placeholder="Kho chi nhánh B..."
                  className="wms-input w-full"
                />
              </div>
            </div>
            <div>
              <label className="block text-[12px] font-semibold text-[#444D5E] mb-1">Lý do điều chuyển</label>
              <select value={reason} onChange={(e) => setReason(e.target.value)} className="wms-input w-full">
                {OUTBOUND_REASONS.map((r) => (
                  <option key={r} value={r}>
                    {r}
                  </option>
                ))}
              </select>
              {reason === 'Lý do khác...' && (
                <input
                  type="text"
                  value={customReason}
                  onChange={(e) => setCustomReason(e.target.value)}
                  placeholder="Nhập lý do..."
                  className="wms-input w-full mt-2"
                />
              )}
            </div>

            {deliveryMode === 'VERIFY' && (
              <div className="space-y-2 border-t border-[#E5E2D9] pt-3">
                <div className="flex gap-2">
                  <select value={targetItemId} onChange={(e) => setTargetItemId(e.target.value)} className="wms-input flex-1 text-[13px]">
                    <option value="">-- Chọn sản phẩm cần xuất --</option>
                    {items.map((i) => (
                      <option key={i.id} value={i.id}>
                        {i.sku} · {i.name}
                      </option>
                    ))}
                  </select>
                  <input
                    type="number"
                    min={1}
                    value={targetQty}
                    onChange={(e) => setTargetQty(e.target.value)}
                    className="wms-input w-[76px]"
                  />
                  <button
                    type="button"
                    onClick={() => {
                      const item = items.find((i) => i.id === targetItemId);
                      if (!item) return;
                      const qty = Math.max(1, Math.floor(Number(targetQty) || 1));
                      setTargetItems((prev) => {
                        const idx = prev.findIndex((x) => x.item.id === item.id);
                        if (idx >= 0) {
                          const c = [...prev];
                          c[idx] = { item, quantity: c[idx].quantity + qty };
                          return c;
                        }
                        return [...prev, { item, quantity: qty }];
                      });
                    }}
                    className="wms-btn-secondary shrink-0"
                  >
                    + Thêm
                  </button>
                </div>
                <div className="max-h-36 overflow-auto border border-[#E5E2D9] rounded-[8px]">
                  <table className="w-full text-[12px]">
                    <tbody className="divide-y divide-[#E5E2D9]">
                      {targetItems.map((t) => (
                        <tr key={t.item.id}>
                          <td className="py-1.5 px-2.5 font-mono">{t.item.sku}</td>
                          <td className="py-1.5 px-2.5">{t.item.name}</td>
                          <td className="py-1.5 px-2.5 text-right font-semibold">{t.quantity}</td>
                          <td className="py-1.5 px-2.5 text-right">
                            <button
                              type="button"
                              onClick={() => setTargetItems((prev) => prev.filter((x) => x.item.id !== t.item.id))}
                              className="text-[#B91C1C] cursor-pointer"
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
            )}

            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setShowCreateModal(false)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" className="wms-btn-primary">
                Tạo phiếu
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}

export function StocktakePage({ onNotify }: PageProps) {
  const [sessions, setSessions] = useState<StocktakeSession[]>([]);
  const [selectedId, setSelectedId] = useState('');
  const [detail, setDetail] = useState<StocktakeDetail | null>(null);
  const [epcModalGroup, setEpcModalGroup] = useState<{ title: string; rows: StocktakeItemRecord[] } | null>(null);

  const load = useCallback(async () => {
    try {
      const list = await api.getStocktakes();
      setSessions(list);
      if (list.length > 0 && !selectedId) {
        setSelectedId(list[0].id);
      }
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không tải được phiếu kiểm kê.', true);
    }
  }, [onNotify, selectedId]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    if (!selectedId) {
      setDetail(null);
      return;
    }
    let cancelled = false;
    api
      .getStocktakeDetail(selectedId)
      .then((d) => {
        if (!cancelled) setDetail(d);
      })
      .catch(() => {
        if (!cancelled) setDetail(null);
      });
    return () => {
      cancelled = true;
    };
  }, [selectedId]);

  const totals = useMemo(() => {
    return sessions.reduce(
      (acc, s) => ({
        scanned: acc.scanned + Number(s.total_scanned ?? s.counted_qty ?? 0),
        matched: acc.matched + Number(s.matched ?? 0),
        missing: acc.missing + Number(s.missing ?? 0),
        misplaced: acc.misplaced + Number(s.misplaced ?? 0),
        unknown: acc.unknown + Number(s.unknown ?? 0),
      }),
      { scanned: 0, matched: 0, missing: 0, misplaced: 0, unknown: 0 }
    );
  }, [sessions]);

  const groupedItems = useMemo(() => {
    const map = new Map<string, { sku: string; name: string; expected: number; scanned: number; status: string; rows: StocktakeItemRecord[] }>();
    for (const it of detail?.items || []) {
      const key = it.sku || 'UNKNOWN';
      const cur = map.get(key) || {
        sku: key,
        name: it.name || (key === 'UNKNOWN' ? 'Chưa đăng ký' : key),
        expected: 0,
        scanned: 0,
        status: 'OK',
        rows: [],
      };
      const st = (it.status || '').toUpperCase();
      if (st === 'MATCHED' || st === 'OK') {
        cur.expected += 1;
        cur.scanned += 1;
      } else if (st === 'MISSING') {
        cur.expected += 1;
        cur.status = 'MISSING';
      } else if (st === 'MISPLACED') {
        cur.scanned += 1;
        if (cur.status === 'OK') cur.status = 'MISPLACED';
      } else {
        cur.scanned += 1;
        cur.status = 'UNKNOWN';
      }
      cur.rows.push(it);
      map.set(key, cur);
    }
    return Array.from(map.values());
  }, [detail]);

  async function handleDelete() {
    if (!selectedId) return;
    if (!window.confirm('Xóa phiếu kiểm kê đang chọn?')) return;
    try {
      await api.deleteStocktake(selectedId);
      setSelectedId('');
      setDetail(null);
      onNotify('Đã xóa phiếu kiểm kê.');
      await load();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Xóa phiếu thất bại.', true);
    }
  }

  return (
    <div className="h-full flex flex-col gap-4">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h1 className="text-[22px] font-bold text-[#161B26]">Phiếu kiểm kê</h1>
          <p className="text-[13px] text-[#626B7C] mt-0.5">
            Đối chiếu dữ liệu kiểm kê từ PDA, phát hiện thiếu hàng, lệch ô kệ và thẻ chưa đăng ký.
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button type="button" disabled={!selectedId} onClick={() => void handleDelete()} className="wms-btn-danger">
            <Trash2 className="w-4 h-4" />
            <span>Xóa phiếu</span>
          </button>
          <button type="button" onClick={() => void load()} className="wms-btn-secondary">
            <RefreshCw className="w-4 h-4" />
            <span>Làm mới</span>
          </button>
        </div>
      </div>

      <div className="grid grid-cols-6 gap-3">
        <div className="wms-stat-strip px-3.5 py-2.5">
          <div className="text-[11.5px] text-[#626B7C]">Số phiếu</div>
          <div className="text-[20px] font-bold mt-0.5">{formatNumber(sessions.length)}</div>
        </div>
        <div className="wms-stat-strip px-3.5 py-2.5">
          <div className="text-[11.5px] text-[#626B7C]">Tổng thẻ đã quét</div>
          <div className="text-[20px] font-bold text-[#2563EB] mt-0.5">{formatNumber(totals.scanned)}</div>
        </div>
        <div className="wms-stat-strip px-3.5 py-2.5">
          <div className="text-[11.5px] text-[#626B7C]">Khớp</div>
          <div className="text-[20px] font-bold text-[#15803D] mt-0.5">{formatNumber(totals.matched)}</div>
        </div>
        <div className="wms-stat-strip px-3.5 py-2.5">
          <div className="text-[11.5px] text-[#626B7C]">Thiếu (Chưa quét)</div>
          <div className="text-[20px] font-bold text-[#B91C1C] mt-0.5">{formatNumber(totals.missing)}</div>
        </div>
        <div className="wms-stat-strip px-3.5 py-2.5">
          <div className="text-[11.5px] text-[#626B7C]">Lệch ô kệ</div>
          <div className="text-[20px] font-bold text-[#A64907] mt-0.5">{formatNumber(totals.misplaced)}</div>
        </div>
        <div className="wms-stat-strip px-3.5 py-2.5">
          <div className="text-[11.5px] text-[#626B7C]">Chưa đăng ký</div>
          <div className="text-[20px] font-bold text-[#626B7C] mt-0.5">{formatNumber(totals.unknown)}</div>
        </div>
      </div>

      <div className="flex-1 min-h-0 grid grid-cols-2 gap-4">
        <div className="wms-card overflow-auto">
          <table className="w-full text-[12.5px] border-collapse">
            <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0">
              <tr>
                <th className="py-2.5 px-3 text-left">Mã phiếu</th>
                <th className="py-2.5 px-3 text-left">Thời gian</th>
                <th className="py-2.5 px-3 text-left">Ô kệ</th>
                <th className="py-2.5 px-3 text-right">Quét / Tồn</th>
                <th className="py-2.5 px-3 text-left">Kết quả</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E5E2D9]">
              {sessions.map((s) => {
                const miss = Number(s.missing || 0);
                const misp = Number(s.misplaced || 0);
                const unk = Number(s.unknown || 0);
                const ok = miss === 0 && misp === 0 && unk === 0;
                return (
                  <tr
                    key={s.id}
                    onClick={() => setSelectedId(s.id)}
                    className={`cursor-pointer ${selectedId === s.id ? 'bg-[#E8EFFE]' : 'hover:bg-[#FAF9F5]'}`}
                  >
                    <td className="py-2 px-3 font-mono font-medium">{s.code || s.id}</td>
                    <td className="py-2 px-3 text-[#626B7C]">{formatDateTime(s.created_at)}</td>
                    <td className="py-2 px-3 font-mono">{s.bin_code || 'Tất cả'}</td>
                    <td className="py-2 px-3 text-right font-semibold">
                      {s.total_scanned ?? s.counted_qty ?? 0} / {s.expected_stock ?? s.expected_qty ?? 0}
                    </td>
                    <td className="py-2 px-3">
                      <span
                        className={`px-2 py-0.5 rounded text-[11px] font-semibold ${
                          ok ? 'bg-[#E1F4E8] text-[#15803D]' : 'bg-[#FCE9E9] text-[#B91C1C]'
                        }`}
                      >
                        {ok ? 'Khớp đủ' : `Thiếu ${miss} · Lệch ${misp} · Chưa ĐK ${unk}`}
                      </span>
                    </td>
                  </tr>
                );
              })}
              {sessions.length === 0 && (
                <tr>
                  <td colSpan={5} className="py-12 text-center text-[#626B7C]">
                    Chưa có phiếu kiểm kê nào.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>

        <div className="wms-card flex flex-col overflow-hidden">
          <div className="px-4 py-3 border-b border-[#E5E2D9] bg-[#FAF9F5]">
            <div className="text-[14.5px] font-bold">
              {detail ? `Phiếu ${detail.code || detail.id}` : 'Chọn phiếu kiểm kê bên trái'}
            </div>
            {detail && (
              <div className="text-[12px] text-[#626B7C] mt-0.5">
                {formatDateTime(detail.created_at)} · Ô {detail.bin_code || 'Tất cả ô kệ'} · Tồn{' '}
                {detail.expected_stock ?? 0} · Đã quét {detail.total_scanned ?? 0} · Khớp {detail.matched ?? 0}
              </div>
            )}
          </div>
          <div className="flex-1 overflow-auto">
            <table className="w-full text-[12.5px] border-collapse">
              <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0">
                <tr>
                  <th className="py-2 px-3 text-left w-[44px]">STT</th>
                  <th className="py-2 px-3 text-left">Sản phẩm</th>
                  <th className="py-2 px-3 text-right">Tồn kho</th>
                  <th className="py-2 px-3 text-right">Đã quét</th>
                  <th className="py-2 px-3 text-left">Kết quả</th>
                  <th className="py-2 px-3 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E5E2D9]">
                {groupedItems.map((g, idx) => (
                  <tr
                    key={g.sku}
                    onDoubleClick={() => setEpcModalGroup({ title: `${g.sku} · ${g.name}`, rows: g.rows })}
                    className="hover:bg-[#FAF9F5]"
                  >
                    <td className="py-2 px-3 text-[#626B7C]">{idx + 1}</td>
                    <td className="py-2 px-3">
                      <span className="font-mono font-medium">{g.sku}</span> · {g.name}
                    </td>
                    <td className="py-2 px-3 text-right">{g.expected}</td>
                    <td className="py-2 px-3 text-right font-semibold">{g.scanned}</td>
                    <td className="py-2 px-3">
                      <span
                        className={`px-2 py-0.5 rounded text-[11px] font-semibold ${
                          g.status === 'OK'
                            ? 'bg-[#E1F4E8] text-[#15803D]'
                            : g.status === 'MISPLACED'
                              ? 'bg-[#FDF0DD] text-[#A64907]'
                              : 'bg-[#FCE9E9] text-[#B91C1C]'
                        }`}
                      >
                        {g.status === 'OK'
                          ? 'Đủ'
                          : g.status === 'MISSING'
                            ? 'Thiếu'
                            : g.status === 'MISPLACED'
                              ? 'Lệch ô'
                              : 'Chưa ĐK'}
                      </span>
                    </td>
                    <td className="py-2 px-3 text-right">
                      <button
                        type="button"
                        onClick={() => setEpcModalGroup({ title: `${g.sku} · ${g.name}`, rows: g.rows })}
                        className="text-[#2563EB] hover:underline font-medium cursor-pointer"
                      >
                        Xem chi tiết
                      </button>
                    </td>
                  </tr>
                ))}
                {groupedItems.length === 0 && (
                  <tr>
                    <td colSpan={6} className="py-12 text-center text-[#626B7C]">
                      Không có dữ liệu chi tiết.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        </div>
      </div>

      {epcModalGroup && (
        <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
          <div className="wms-card w-full max-w-[660px] max-h-[80vh] flex flex-col overflow-hidden">
            <div className="px-5 py-3.5 border-b border-[#E5E2D9] flex items-center justify-between">
              <div className="font-bold text-[15px]">Chi tiết thẻ RFID — {epcModalGroup.title}</div>
              <button type="button" onClick={() => setEpcModalGroup(null)} className="cursor-pointer">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="flex-1 overflow-auto">
              <table className="w-full text-[12.5px] border-collapse">
                <thead className="bg-[#FAF9F5] border-b border-[#E5E2D9] sticky top-0">
                  <tr>
                    <th className="py-2 px-3 text-left">STT</th>
                    <th className="py-2 px-3 text-left">Mã thẻ RFID</th>
                    <th className="py-2 px-3 text-left">Ô ghi nhận</th>
                    <th className="py-2 px-3 text-left">Kết quả</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E5E2D9]">
                  {epcModalGroup.rows.map((r, i) => (
                    <tr key={`${r.epc}-${i}`}>
                      <td className="py-2 px-3 text-[#626B7C]">{i + 1}</td>
                      <td className="py-2 px-3 font-mono">{r.epc}</td>
                      <td className="py-2 px-3 font-mono">{r.recorded_bin || '—'}</td>
                      <td className="py-2 px-3 font-semibold">{r.status || '—'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

import { useEffect, useMemo, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import * as XLSX from 'xlsx';
import { LabelCanvas } from '../components/LabelCanvas';
import { api } from '../services/api';
import {
  buildBatchRawBase64,
  buildBatchZpl,
  defaultPrintSettings,
  generateAutoEpc24,
  loadPrintSettings,
  loadTemplates,
  parseImportedTemplate,
  renderTemplateToCanvas,
  savePrintSettings,
  saveTemplates,
  serializeTemplateXml,
} from '../services/labelEngine';
import type {
  InboundReceipt,
  LabelElement,
  LabelElementKind,
  LabelTemplate,
  PrintDataRow,
  PrintTransportSettings,
  WmsItem,
} from '../types';

interface PrintPageProps {
  onNotify: (msg: string, isError?: boolean) => void;
}

const FONT_FAMILIES = [
  'Arial',
  'Helvetica Neue',
  'SF Pro Text',
  'Tahoma',
  'Times New Roman',
  'Courier New',
  'Menlo',
  'Verdana',
];

export function PrintPage({ onNotify }: PrintPageProps) {
  const [screen, setScreen] = useState<0 | 1 | 2>(0);
  const [sourceMode, setSourceMode] = useState<'DB' | 'FILE' | 'NEW'>('DB');
  const [dbSource, setDbSource] = useState<'items' | 'assets' | 'inbound'>('items');

  const [templates, setTemplates] = useState<LabelTemplate[]>([]);
  const [activeTemplateName, setActiveTemplateName] = useState('');
  const [selectedElId, setSelectedElId] = useState<string | null>(null);

  const [settings, setSettings] = useState<PrintTransportSettings>(() => defaultPrintSettings());
  const [cupsPrinters, setCupsPrinters] = useState<string[]>([]);
  const [connStatus, setConnStatus] = useState("Nhấn 'Kết nối' để kết nối máy in trước khi in.");
  const [connOk, setConnOk] = useState<boolean | null>(null);

  const [columns, setColumns] = useState<string[]>(['sku', 'name', 'retail_price', 'unit', 'rfid_epc']);
  const [rows, setRows] = useState<PrintDataRow[]>([]);
  const [search, setSearch] = useState('');
  const [previewRowIdx, setPreviewRowIdx] = useState(0);

  const [catalogCache, setCatalogCache] = useState<WmsItem[]>([]);
  const [inboundReceipts, setInboundReceipts] = useState<InboundReceipt[]>([]);
  const [selectedReceiptId, setSelectedReceiptId] = useState('');
  const [fileStatus, setFileStatus] = useState('Chưa chọn tệp dữ liệu');
  const [printing, setPrinting] = useState(false);
  const [saveAsModal, setSaveAsModal] = useState<string | null>(null);
  const epcSeedRef = useRef<number>(0);

  const [newSku, setNewSku] = useState('');
  const [newName, setNewName] = useState('');
  const [newPrice, setNewPrice] = useState('0');
  const [newUnit, setNewUnit] = useState('Cái');
  const [newPrefix, setNewPrefix] = useState('E280');
  const [newCount, setNewCount] = useState(5);

  const [zplPreview, setZplPreview] = useState<string | null>(null);
  const [insertToken, setInsertToken] = useState('{{name}}');

  const currentTemplate = useMemo(
    () => templates.find((t) => t.name === activeTemplateName) ?? templates[0] ?? null,
    [templates, activeTemplateName],
  );

  const selectedElement = useMemo(
    () => currentTemplate?.elements.find((e) => e.id === selectedElId) ?? null,
    [currentTemplate, selectedElId],
  );

  useEffect(() => {
    void (async () => {
      const [tpls, cfg] = await Promise.all([loadTemplates(), loadPrintSettings()]);
      setTemplates(tpls);
      setSettings(cfg);
      const initialName = tpls.some((t) => t.name === cfg.lastTemplateName)
        ? cfg.lastTemplateName
        : tpls[0]?.name ?? '';
      setActiveTemplateName(initialName);
      try {
        setCupsPrinters(await invoke<string[]>('list_cups_printers'));
      } catch {
      }
      await loadDbData('items');
    })();
  }, []);

  async function loadDbData(kind: 'items' | 'assets' | 'inbound') {
    try {
      if (kind === 'items') {
        const items = await api.getItems();
        setCatalogCache(items);
        setColumns(['sku', 'name', 'retail_price', 'unit', 'barcode']);
        setRows(
          items.map((it) => ({
            selected: false,
            copies: 1,
            values: {
              sku: it.sku ?? '',
              barcode: it.barcode || it.sku || '',
              name: it.name ?? '',
              retail_price: String(it.retail_price ?? 0),
              unit: it.unit || 'Cái',
              rfid_epc: '',
            },
          })),
        );
      } else if (kind === 'assets') {
        const assets = await api.getAssets();
        setColumns(['rfid_epc', 'sku', 'name', 'status']);
        setRows(
          assets.map((a) => ({
            selected: false,
            copies: 1,
            values: {
              rfid_epc: a.rfid_epc || a.epc || '',
              sku: a.sku || '',
              name: a.item_name || '',
              status: a.status || '',
            },
          })),
        );
      } else {
        const receipts = await api.getInboundReceipts();
        setInboundReceipts(receipts);
        const targetId = selectedReceiptId && receipts.some((r) => r.id === selectedReceiptId)
          ? selectedReceiptId
          : receipts[0]?.id ?? '';
        setSelectedReceiptId(targetId);
        applyInboundReceiptRows(receipts, targetId);
      }
      setPreviewRowIdx(0);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi tải dữ liệu DB.', true);
    }
  }

  function applyInboundReceiptRows(receipts: InboundReceipt[], receiptId: string) {
    const target = receipts.find((r) => r.id === receiptId);
    const mapped: PrintDataRow[] = [];
    if (target) {
      for (const ln of target.lines ?? []) {
        mapped.push({
          selected: false,
          copies: Math.max(1, ln.qty ?? ln.quantity ?? 1),
          values: {
            receipt_code: target.code || target.receipt_code || target.id,
            sku: ln.sku || '',
            name: ln.name || ln.item_name || '',
            unit: ln.unit || 'Cái',
            retail_price: String(ln.unit_price ?? 0),
            rfid_epc: ln.rfid_epc || ln.epc || '',
          },
        });
      }
    }
    setColumns(['receipt_code', 'sku', 'name', 'unit', 'rfid_epc']);
    setRows(mapped);
    setPreviewRowIdx(0);
  }

  async function handleFileUpload(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    try {
      const buf = await file.arrayBuffer();
      const wb = XLSX.read(buf, { type: 'array' });
      const sheet = wb.Sheets[wb.SheetNames[0]];
      const jsonRows = XLSX.utils.sheet_to_json<Record<string, unknown>>(sheet, { defval: '' });
      if (jsonRows.length === 0) {
        onNotify('Tệp không có dữ liệu.', true);
        return;
      }
      const cols = Object.keys(jsonRows[0]);
      setColumns(cols);
      setRows(
        jsonRows.map((r) => {
          const vals: Record<string, string> = {};
          for (const k of cols) vals[k] = String(r[k] ?? '');
          return { selected: true, copies: 1, values: vals };
        }),
      );
      setPreviewRowIdx(0);
      setFileStatus(`${file.name} (${jsonRows.length} dòng, ${cols.length} cột)`);
      onNotify(`Đã nạp ${jsonRows.length} dòng từ ${file.name}.`);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Không đọc được tệp.', true);
    }
  }

  async function handleGenerateNewTags() {
    if (!newSku.trim() && !newName.trim()) {
      onNotify('Nhập ít nhất SKU hoặc Tên sản phẩm.', true);
      return;
    }
    const skuVal = newSku.trim() || 'SKU-NEW';
    const nameVal = newName.trim() || skuVal;
    const nowTs = Date.now();
    const ts = nowTs <= epcSeedRef.current ? epcSeedRef.current + 1 : nowTs;
    epcSeedRef.current = ts;
    const generated: PrintDataRow[] = [];
    for (let i = 0; i < newCount; i++) {
      const epc = await generateAutoEpc24(newPrefix, ts, i + 1);
      generated.push({
        selected: true,
        copies: 1,
        values: {
          sku: skuVal,
          barcode: skuVal,
          name: nameVal,
          retail_price: newPrice.trim() || '0',
          unit: newUnit.trim() || 'Cái',
          rfid_epc: epc,
        },
      });
    }
    setColumns(['sku', 'name', 'retail_price', 'unit', 'rfid_epc']);
    setRows((prev) => (sourceMode === 'NEW' ? [...prev, ...generated] : generated));
    onNotify(`Đã sinh ${newCount} tem mới với mã EPC 24-HEX (số thứ tự ở 4 ký tự cuối).`);
  }

  const filteredRows = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return rows.map((r, i) => ({ row: r, idx: i }));
    return rows
      .map((r, i) => ({ row: r, idx: i }))
      .filter(({ row }) => Object.values(row.values).some((v) => v.toLowerCase().includes(q)));
  }, [rows, search]);

  const previewRecord = rows[previewRowIdx]?.values ?? rows[0]?.values ?? {};

  function updateCurrentTemplate(updater: (tpl: LabelTemplate) => LabelTemplate) {
    if (!currentTemplate) return;
    setTemplates((prev) =>
      prev.map((t) => (t.name === currentTemplate.name ? updater(t) : t)),
    );
  }

  function updatePaperSize(widthMm: number, heightMm: number) {
    updateCurrentTemplate((tpl) => ({
      ...tpl,
      widthMm,
      heightMm,
      elements: tpl.elements.map((el) => {
        const w = Math.min(el.width, Math.max(3, widthMm));
        const h = Math.min(el.height, Math.max(2, heightMm));
        const x = Math.max(0, Math.min(el.x, widthMm - w));
        const y = Math.max(0, Math.min(el.y, heightMm - h));
        return { ...el, x, y, width: w, height: h };
      }),
    }));
  }

  function addElement(kind: LabelElementKind) {
    if (!currentTemplate) return;
    const id = `el_${Date.now().toString(36)}`;
    const el: LabelElement = {
      id,
      kind,
      x: 2,
      y: 2,
      width:
        kind === 'QrCode'
          ? 14
          : kind === 'Image'
            ? 12
            : kind === 'Rect'
              ? Math.min(30, currentTemplate.widthMm - 4)
              : Math.min(40, currentTemplate.widthMm - 4),
      height:
        kind === 'QrCode'
          ? 14
          : kind === 'Image' || kind === 'Rect'
            ? 12
            : kind === 'Barcode'
              ? 11
              : kind === 'Line'
                ? 2
                : 6,
      text: kind === 'Barcode' ? '{{sku}}' : kind === 'QrCode' ? '{{sku}}' : '{{name}}',
      fontFamily: 'Arial',
      fontSize: 8.5,
      bold: false,
      italic: false,
      underline: false,
      wrapText: false,
      align: 'Left',
      showHri: true,
      borderWidth: 0.4,
    };
    updateCurrentTemplate((tpl) => ({ ...tpl, elements: [...tpl.elements, el] }));
    setSelectedElId(id);
  }

  async function handleSaveTemplate(saveAs: boolean, customName?: string) {
    if (!currentTemplate) return;
    if (saveAs && !customName) {
      setSaveAsModal(`${currentTemplate.name} (bản sao)`);
      return;
    }
    let nextList = [...templates];
    let targetName = currentTemplate.name;
    if (saveAs && customName?.trim()) {
      targetName = customName.trim();
      const copy: LabelTemplate = { ...currentTemplate, name: targetName };
      nextList = [...nextList.filter((t) => t.name !== targetName), copy];
      setTemplates(nextList);
      setActiveTemplateName(targetName);
      setSaveAsModal(null);
    }
    await saveTemplates(nextList);
    const nextCfg = { ...settings, lastTemplateName: targetName };
    setSettings(nextCfg);
    await savePrintSettings(nextCfg);
    onNotify(`Đã lưu mẫu tem: ${targetName}`);
  }

  async function handleDeleteTemplate() {
    if (!currentTemplate || templates.length <= 1) {
      onNotify('Cần giữ lại ít nhất 1 mẫu tem.', true);
      return;
    }
    if (!window.confirm(`Xóa mẫu tem "${currentTemplate.name}"?`)) return;
    const next = templates.filter((t) => t.name !== currentTemplate.name);
    setTemplates(next);
    setActiveTemplateName(next[0].name);
    await saveTemplates(next);
    onNotify('Đã xóa mẫu tem.');
  }

  async function handleExportTemplate(format: 'wmslabel' | 'xml' | 'json' | 'zpl' | 'png') {
    if (!currentTemplate) return;
    try {
      let blob: Blob;
      const ext = format;
      if (format === 'xml') {
        blob = new Blob([serializeTemplateXml(currentTemplate)], { type: 'application/xml;charset=utf-8' });
      } else if (format === 'zpl') {
        const zpl = await buildBatchZpl(currentTemplate, [{ record: previewRecord, copies: 1, index: 0 }], settings);
        blob = new Blob([zpl], { type: 'text/plain;charset=ascii' });
      } else if (format === 'png') {
        const canvas = await renderTemplateToCanvas(currentTemplate, previewRecord, 0, settings.dpi || 300);
        const pngBlob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/png'));
        if (!pngBlob) throw new Error('Không tạo được ảnh PNG.');
        blob = pngBlob;
      } else {
        blob = new Blob([JSON.stringify(currentTemplate, null, 2)], { type: 'application/json;charset=utf-8' });
      }
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `${currentTemplate.name}.${ext}`;
      a.click();
      URL.revokeObjectURL(url);
      onNotify(`Đã xuất mẫu tem (.${ext}).`);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi xuất mẫu.', true);
    }
  }

  async function handleImportTemplate(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    try {
      const raw = await file.text();
      const imported = parseImportedTemplate(raw, file.name, settings.dpi);
      let finalTemplate = imported;
      if (templates.some((t) => t.name === imported.name)) {
        if (!window.confirm(`Mẫu "${imported.name}" đã tồn tại. Bấm OK để ghi đè, Cancel để lưu thành tên mới.`)) {
          finalTemplate = { ...imported, name: `${imported.name} (import)` };
        }
      }
      const next = [...templates.filter((t) => t.name !== finalTemplate.name), finalTemplate];
      setTemplates(next);
      setActiveTemplateName(finalTemplate.name);
      await saveTemplates(next);
      onNotify(`Đã nhập mẫu tem: ${finalTemplate.name}`);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Lỗi nhập mẫu tem.', true);
    }
  }

  function updateSettings(patch: Partial<PrintTransportSettings>) {
    setSettings((prev) => {
      const next = { ...prev, ...patch };
      void savePrintSettings(next);
      return next;
    });
  }

  async function handleConnectPrinter() {
    setConnOk(null);
    setConnStatus('Đang kết nối...');
    try {
      if (settings.mode === 'TcpZpl') {
        const msg = await invoke<string>('test_tcp_printer', {
          host: settings.tcpHost,
          commandLanguage: settings.commandLanguage || 'ZPL',
        });
        setConnOk(true);
        setConnStatus(msg);
        onNotify(msg);
      } else {
        const list = await invoke<string[]>('list_cups_printers');
        setCupsPrinters(list);
        if (!settings.printerName || !list.includes(settings.printerName)) {
          throw new Error('Máy in CUPS chưa sẵn sàng hoặc chưa chọn.');
        }
        const msg = `Máy in macOS (CUPS) '${settings.printerName}' đã sẵn sàng.`;
        setConnOk(true);
        setConnStatus(msg);
        onNotify(msg);
      }
    } catch (err) {
      const msg = err instanceof Error ? err.message : String(err);
      setConnOk(false);
      setConnStatus(msg);
      onNotify(`Kết nối thất bại: ${msg}`, true);
    }
  }

  async function executePrint(singleTest: boolean) {
    if (!currentTemplate) return;
    const jobs = singleTest
      ? [{ record: previewRecord, copies: 1, index: previewRowIdx }]
      : rows
          .map((r, i) => ({ record: r.values, copies: r.copies, index: i, selected: r.selected }))
          .filter((x) => x.selected);
    if (jobs.length === 0) {
      onNotify('Chưa chọn dòng dữ liệu nào để in.', true);
      return;
    }
    setPrinting(true);
    try {
      const dataBase64 = await buildBatchRawBase64(currentTemplate, jobs, settings);
      const msg =
        settings.mode === 'TcpZpl'
          ? await invoke<string>('send_raw_tcp', { host: settings.tcpHost, dataBase64 })
          : await invoke<string>('send_raw_cups', { printerName: settings.printerName, dataBase64 });
      onNotify(msg);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : String(err), true);
    } finally {
      setPrinting(false);
    }
  }

  async function openZplPreview() {
    if (!currentTemplate) return;
    try {
      const zpl = await buildBatchZpl(
        currentTemplate,
        [{ record: previewRecord, copies: 1, index: previewRowIdx }],
        settings,
      );
      setZplPreview(zpl);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : String(err), true);
    }
  }

  const selectedCount = rows.filter((r) => r.selected).length;
  const totalCopies = rows.filter((r) => r.selected).reduce((s, r) => s + Math.max(1, r.copies), 0);

  return (
    <div className="h-full flex flex-col gap-3">
      <div className="flex items-center justify-between gap-3">
        <h1 className="text-xl font-bold text-[#111827]">In tem & Mã vạch</h1>
        <div className="flex items-center gap-2">
          {[
            { idx: 0 as const, label: '1. Dữ liệu & In' },
            { idx: 1 as const, label: '2. Thiết kế mẫu tem' },
            { idx: 2 as const, label: '3. Máy in & RFID' },
          ].map((tab) => (
            <button
              key={tab.idx}
              type="button"
              onClick={() => setScreen(tab.idx)}
              className={`px-4 py-2 rounded-xl text-xs font-semibold transition-colors cursor-pointer ${
                screen === tab.idx
                  ? 'bg-[#2563EB] text-white'
                  : 'bg-white border border-[#E5E7EB] text-[#374151] hover:bg-[#F9FAFB]'
              }`}
            >
              {tab.label}
            </button>
          ))}
        </div>
      </div>

      {screen === 0 && currentTemplate && (
        <div className="flex-1 min-h-0 grid grid-cols-12 gap-4">
          <div className="col-span-8 bg-white border border-[#E6E4DD] rounded-2xl p-4 flex flex-col gap-3 min-h-0">
            <div className="flex items-center justify-between gap-2 flex-wrap">
              <div className="flex items-center gap-2">
                {(['DB', 'FILE', 'NEW'] as const).map((m) => (
                  <button
                    key={m}
                    type="button"
                    onClick={() => {
                      setSourceMode(m);
                      if (m === 'DB') {
                        void loadDbData(dbSource);
                      } else if (m === 'FILE') {
                        setRows([]);
                        setFileStatus('Chưa chọn tệp dữ liệu');
                      } else {
                        setColumns(['sku', 'name', 'retail_price', 'unit', 'rfid_epc']);
                        setRows([]);
                      }
                    }}
                    className={`px-3.5 py-1.5 rounded-xl text-xs font-semibold cursor-pointer ${
                      sourceMode === m
                        ? 'bg-[#2563EB] text-white'
                        : 'bg-white border border-[#D0CCC0] text-[#161B26]'
                    }`}
                  >
                    {m === 'DB' ? 'In theo DB' : m === 'FILE' ? 'In theo File' : '+ In tem mới'}
                  </button>
                ))}
              </div>
              <div className="text-xs font-semibold text-[#2563EB]">
                Đã chọn: {selectedCount} dòng ({totalCopies} tem)
              </div>
            </div>

            {sourceMode === 'DB' && (
              <div className="flex items-center gap-2 flex-wrap">
                <select
                  value={dbSource}
                  onChange={(e) => {
                    const v = e.target.value as 'items' | 'assets' | 'inbound';
                    setDbSource(v);
                    void loadDbData(v);
                  }}
                  className="px-3 py-1.5 text-xs rounded-xl border border-[#D0CCC0]"
                >
                  <option value="items">Danh mục sản phẩm</option>
                  <option value="assets">Tài sản / RFID EPC</option>
                  <option value="inbound">Phiếu nhập kho</option>
                </select>
                {dbSource === 'inbound' && (
                  <select
                    value={selectedReceiptId}
                    onChange={(e) => {
                      setSelectedReceiptId(e.target.value);
                      applyInboundReceiptRows(inboundReceipts, e.target.value);
                    }}
                    className="px-3 py-1.5 text-xs rounded-xl border border-[#D0CCC0] max-w-[260px]"
                  >
                    {inboundReceipts.map((r) => (
                      <option key={r.id} value={r.id}>
                        {r.code || r.receipt_code || r.id} {r.supplier_name ? `· ${r.supplier_name}` : ''}
                      </option>
                    ))}
                  </select>
                )}
                <button
                  type="button"
                  onClick={() => void loadDbData(dbSource)}
                  className="px-3 py-1.5 text-xs rounded-xl border border-[#D0CCC0] bg-[#FAF9F5] cursor-pointer"
                >
                  Tải lại
                </button>
              </div>
            )}

            {sourceMode === 'FILE' && (
              <div className="flex items-center gap-3">
                <label className="px-3.5 py-1.5 text-xs font-semibold rounded-xl bg-[#2563EB] text-white cursor-pointer shrink-0">
                  Chọn file CSV / Excel
                  <input type="file" accept=".xlsx,.xls,.csv" className="hidden" onChange={(e) => void handleFileUpload(e)} />
                </label>
                <span className="text-xs text-[#626B7C] truncate">{fileStatus}</span>
              </div>
            )}

            {sourceMode === 'NEW' && (
              <div className="grid grid-cols-12 gap-2 items-end bg-[#F9FAFB] p-3 rounded-xl border border-[#ECEAE3]">
                <div className="col-span-4">
                  <label className="block text-[11px] text-[#6B7280] mb-0.5">Chọn SP từ DB</label>
                  <select
                    onChange={(e) => {
                      const found = catalogCache.find((i) => i.id === e.target.value);
                      if (found) {
                        setNewSku(found.sku);
                        setNewName(found.name);
                        setNewPrice(String(found.retail_price ?? 0));
                        setNewUnit(found.unit || 'Cái');
                      }
                    }}
                    className="w-full px-2.5 py-1.5 text-xs rounded-lg border border-[#D1D5DB] bg-white"
                  >
                    <option value="">-- Nhập thủ công --</option>
                    {catalogCache.map((i) => (
                      <option key={i.id} value={i.id}>{i.sku} - {i.name}</option>
                    ))}
                  </select>
                </div>
                <div className="col-span-2">
                  <label className="block text-[11px] text-[#6B7280] mb-0.5">Tiền tố EPC</label>
                  <input maxLength={12} value={newPrefix} onChange={(e) => setNewPrefix(e.target.value.toUpperCase())} className="w-full px-2.5 py-1.5 text-xs rounded-lg border border-[#D0CCC0] bg-white font-mono" />
                </div>
                <div className="col-span-2">
                  <label className="block text-[11px] text-[#6B7280] mb-0.5">SL tem</label>
                  <input type="number" min={1} max={500} value={newCount} onChange={(e) => setNewCount(Math.max(1, Number(e.target.value) || 1))} className="w-full px-2.5 py-1.5 text-xs rounded-lg border border-[#D1D5DB] bg-white" />
                </div>
                <div className="col-span-4">
                  <label className="block text-[11px] text-[#6B7280] mb-0.5">SKU / Tên SP</label>
                  <div className="flex gap-1.5">
                    <input value={newSku} onChange={(e) => setNewSku(e.target.value)} placeholder="SKU" className="w-1/3 px-2 py-1.5 text-xs rounded-lg border border-[#D1D5DB] bg-white" />
                    <input value={newName} onChange={(e) => setNewName(e.target.value)} placeholder="Tên SP" className="w-2/3 px-2 py-1.5 text-xs rounded-lg border border-[#D1D5DB] bg-white" />
                  </div>
                </div>
                <div className="col-span-3">
                  <label className="block text-[11px] text-[#6B7280] mb-0.5">Giá</label>
                  <input value={newPrice} onChange={(e) => setNewPrice(e.target.value)} className="w-full px-2.5 py-1.5 text-xs rounded-lg border border-[#D1D5DB] bg-white" />
                </div>
                <div className="col-span-2">
                  <label className="block text-[11px] text-[#6B7280] mb-0.5">ĐVT</label>
                  <input value={newUnit} onChange={(e) => setNewUnit(e.target.value)} className="w-full px-2.5 py-1.5 text-xs rounded-lg border border-[#D1D5DB] bg-white" />
                </div>
                <div className="col-span-5">
                  <button
                    type="button"
                    onClick={() => void handleGenerateNewTags()}
                    className="w-full py-1.5 rounded-lg bg-[#2563EB] text-white text-xs font-semibold cursor-pointer"
                  >
                    + Sinh danh sách tem
                  </button>
                </div>
                <div className="col-span-2">
                  <button
                    type="button"
                    onClick={() => setRows([])}
                    className="w-full py-1.5 rounded-lg border border-[#D1D5DB] bg-white text-xs cursor-pointer"
                  >
                    Xóa DS
                  </button>
                </div>
              </div>
            )}

            <div className="flex items-center gap-2">
              <input
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Tìm nhanh..."
                className="flex-1 px-3 py-1.5 text-xs rounded-xl border border-[#D1D5DB]"
              />
              <button
                type="button"
                onClick={() => {
                  const visibleSet = new Set(filteredRows.map((x) => x.idx));
                  setRows((prev) => prev.map((r, i) => (visibleSet.has(i) ? { ...r, selected: true } : r)));
                }}
                className="px-3 py-1.5 text-xs rounded-xl border border-[#D0CCC0] cursor-pointer"
              >
                Chọn tất cả
              </button>
              <button
                type="button"
                onClick={() => {
                  const visibleSet = new Set(filteredRows.map((x) => x.idx));
                  setRows((prev) => prev.map((r, i) => (visibleSet.has(i) ? { ...r, selected: false } : r)));
                }}
                className="px-3 py-1.5 text-xs rounded-xl border border-[#D0CCC0] cursor-pointer"
              >
                Bỏ chọn
              </button>
            </div>

            <div className="flex-1 overflow-auto border border-[#ECEAE3] rounded-xl">
              <table className="w-full text-xs border-collapse">
                <thead className="bg-[#F9FAFB] sticky top-0">
                  <tr className="border-b border-[#E5E7EB] text-left text-[#6B7280]">
                    <th className="py-2 px-2 w-8">In</th>
                    <th className="py-2 px-2 w-14">SL</th>
                    {columns.map((c) => (
                      <th key={c} className="py-2 px-2">{c}</th>
                    ))}
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#F3F4F6]">
                  {filteredRows.map(({ row, idx }) => (
                    <tr
                      key={idx}
                      onClick={() => setPreviewRowIdx(idx)}
                      className={`cursor-pointer ${previewRowIdx === idx ? 'bg-[#EFF6FF]' : 'hover:bg-[#F9FAFB]'}`}
                    >
                      <td className="py-1.5 px-2">
                        <input
                          type="checkbox"
                          checked={row.selected}
                          onChange={(e) =>
                            setRows((prev) =>
                              prev.map((item, i) => (i === idx ? { ...item, selected: e.target.checked } : item)),
                            )
                          }
                        />
                      </td>
                      <td className="py-1.5 px-2">
                        <input
                          type="number"
                          min={1}
                          value={row.copies}
                          onChange={(e) =>
                            setRows((prev) =>
                              prev.map((item, i) =>
                                i === idx ? { ...item, copies: Math.max(1, Number(e.target.value) || 1) } : item,
                              ),
                            )
                          }
                          className="w-12 px-1.5 py-0.5 border border-[#D1D5DB] rounded"
                        />
                      </td>
                      {columns.map((c) => (
                        <td key={c} className="py-1.5 px-2 font-mono">{row.values[c] ?? ''}</td>
                      ))}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>

          <div className="col-span-4 bg-white border border-[#E6E4DD] rounded-2xl p-4 flex flex-col gap-3 min-h-0">
            <div className="flex items-center gap-2">
              <span className="text-xs text-[#6B7280] shrink-0">Mẫu tem:</span>
              <select
                value={currentTemplate.name}
                onChange={(e) => {
                  setActiveTemplateName(e.target.value);
                  updateSettings({ lastTemplateName: e.target.value });
                }}
                className="flex-1 px-2.5 py-1.5 text-xs rounded-xl border border-[#D0CCC0]"
              >
                {templates.map((t) => (
                  <option key={t.name} value={t.name}>{t.name}</option>
                ))}
              </select>
              <button
                type="button"
                onClick={() => setScreen(1)}
                className="px-2.5 py-1.5 text-xs rounded-xl border border-[#E5E7EB] cursor-pointer"
              >
                Sửa mẫu
              </button>
            </div>

            <div className="flex-1 min-h-0">
              <LabelCanvas
                template={currentTemplate}
                record={previewRecord}
                recordIndex={previewRowIdx}
                interactive={false}
                selectedId={null}
              />
            </div>

            <div className="bg-[#F9FAFB] border border-[#ECEAE3] rounded-xl p-2.5 text-xs text-[#4B5563] flex items-center justify-between gap-2">
              <div className="min-w-0 truncate">
                <div>
                  {settings.mode === 'TcpZpl'
                    ? `Mạng TCP (${settings.commandLanguage || 'ZPL'}): ${settings.tcpHost}`
                    : `macOS CUPS (${settings.commandLanguage || 'ZPL'}): ${settings.printerName || '(chưa chọn)'}`}
                </div>
                <div className="text-[11px] text-[#6B7280]">
                  {settings.dpi} DPI · Mực: {settings.darkness} · Tốc độ: {settings.printSpeed} ips · RFID:{' '}
                  {currentTemplate.rfid.enabled ? `Bật (${currentTemplate.rfid.memoryBank})` : 'Tắt'}
                </div>
              </div>
              <button
                type="button"
                onClick={() => setScreen(2)}
                className="px-2.5 py-1 text-xs rounded-lg border border-[#D1D5DB] bg-white shrink-0 cursor-pointer"
              >
                Cấu hình
              </button>
            </div>

            <div className="space-y-2">
              <button
                type="button"
                disabled={printing}
                onClick={() => void executePrint(false)}
                className="w-full py-2.5 rounded-xl bg-[#2563EB] hover:bg-[#1D4ED8] disabled:opacity-55 text-white text-sm font-semibold cursor-pointer"
              >
                {printing
                  ? 'Đang gửi lệnh in...'
                  : totalCopies > 0
                    ? `In hàng loạt (${totalCopies} tem)`
                    : 'In hàng loạt'}
              </button>
              <div className="grid grid-cols-2 gap-2">
                <button
                  type="button"
                  disabled={printing}
                  onClick={() => void executePrint(true)}
                  className="py-2 rounded-xl border border-[#D0CCC0] text-xs font-semibold cursor-pointer disabled:opacity-55"
                >
                  In thử 1 tem
                </button>
                <button
                  type="button"
                  disabled={printing}
                  onClick={() => void openZplPreview()}
                  className="py-2 rounded-xl border border-[#D0CCC0] text-xs font-semibold cursor-pointer disabled:opacity-55"
                >
                  Xem mã ZPL
                </button>
              </div>
            </div>
          </div>
        </div>
      )}

      {screen === 1 && currentTemplate && (
        <div className="flex-1 min-h-0 grid grid-cols-12 gap-4">
          <div className="col-span-8 bg-white border border-[#E6E4DD] rounded-2xl p-4 flex flex-col gap-2.5 min-h-0">
            <div className="flex items-center gap-2 flex-wrap">
              <select
                value={currentTemplate.name}
                onChange={(e) => {
                  setActiveTemplateName(e.target.value);
                  setSelectedElId(null);
                }}
                className="px-2.5 py-1.5 text-xs rounded-xl border border-[#D1D5DB]"
              >
                {templates.map((t) => (
                  <option key={t.name} value={t.name}>{t.name}</option>
                ))}
              </select>
              <button type="button" onClick={() => void handleSaveTemplate(false)} className="px-3 py-1.5 text-xs rounded-xl bg-[#2563EB] text-white font-semibold cursor-pointer">Lưu mẫu</button>
              <button type="button" onClick={() => void handleSaveTemplate(true)} className="px-3 py-1.5 text-xs rounded-xl border border-[#D1D5DB] cursor-pointer">Lưu mới</button>
              <label className="px-3 py-1.5 text-xs rounded-xl border border-[#D1D5DB] cursor-pointer">
                Nhập mẫu
                <input type="file" accept=".wmslabel,.xml,.json,.zpl,.prn" className="hidden" onChange={(e) => void handleImportTemplate(e)} />
              </label>
              <select
                defaultValue=""
                onChange={(e) => {
                  if (e.target.value) {
                    void handleExportTemplate(e.target.value as 'wmslabel' | 'xml' | 'json' | 'zpl' | 'png');
                    e.target.value = '';
                  }
                }}
                className="px-2.5 py-1.5 text-xs rounded-xl border border-[#D1D5DB]"
              >
                <option value="">Xuất mẫu...</option>
                <option value="wmslabel">Mẫu WMS (.wmslabel)</option>
                <option value="xml">XML (.xml)</option>
                <option value="json">JSON (.json)</option>
                <option value="zpl">Mã ZPL (.zpl)</option>
                <option value="png">Ảnh PNG (.png)</option>
              </select>
              <button type="button" onClick={() => void handleDeleteTemplate()} className="px-3 py-1.5 text-xs rounded-xl border border-[#FCA5A5] text-[#B91C1C] cursor-pointer">Xóa mẫu</button>

              <div className="flex items-center gap-1.5 ml-auto text-xs">
                <span className="text-[#6B7280]">Rộng:</span>
                <input
                  type="number"
                  min={15}
                  max={200}
                  step={0.5}
                  value={currentTemplate.widthMm}
                  onChange={(e) => updatePaperSize(Math.max(15, Number(e.target.value) || 50), currentTemplate.heightMm)}
                  className="w-16 px-2 py-1 border border-[#D1D5DB] rounded-lg"
                />
                <span className="text-[#6B7280]">Cao:</span>
                <input
                  type="number"
                  min={10}
                  max={200}
                  step={0.5}
                  value={currentTemplate.heightMm}
                  onChange={(e) => updatePaperSize(currentTemplate.widthMm, Math.max(10, Number(e.target.value) || 30))}
                  className="w-16 px-2 py-1 border border-[#D1D5DB] rounded-lg"
                />
              </div>
            </div>

            <div className="flex items-center gap-1.5 flex-wrap">
              {(
                [
                  ['Text', '+ Chữ'],
                  ['Barcode', '+ Mã vạch'],
                  ['QrCode', '+ QR Code'],
                  ['Image', '+ Logo / Ảnh'],
                  ['Rect', '+ Khung'],
                  ['Line', '+ Đường kẻ'],
                ] as const
              ).map(([kind, label]) => (
                <button
                  key={kind}
                  type="button"
                  onClick={() => addElement(kind)}
                  className="px-2.5 py-1 text-xs rounded-lg border border-[#E5E7EB] bg-[#F9FAFB] hover:bg-[#F3F4F6] cursor-pointer"
                >
                  {label}
                </button>
              ))}
              {selectedElement && (
                <button
                  type="button"
                  onClick={() => {
                    updateCurrentTemplate((tpl) => ({
                      ...tpl,
                      elements: tpl.elements.filter((e) => e.id !== selectedElement.id),
                    }));
                    setSelectedElId(null);
                  }}
                  className="px-2.5 py-1 text-xs rounded-lg border border-[#FCA5A5] text-[#B91C1C] ml-auto cursor-pointer"
                >
                  Xóa đối tượng
                </button>
              )}
            </div>

            <div className="flex-1 min-h-0">
              <LabelCanvas
                template={currentTemplate}
                record={previewRecord}
                recordIndex={previewRowIdx}
                interactive={true}
                selectedId={selectedElId}
                onSelect={setSelectedElId}
                onChangeElement={(updated) =>
                  updateCurrentTemplate((tpl) => ({
                    ...tpl,
                    elements: tpl.elements.map((e) => (e.id === updated.id ? updated : e)),
                  }))
                }
                onDeleteElement={(id) => {
                  updateCurrentTemplate((tpl) => ({
                    ...tpl,
                    elements: tpl.elements.filter((e) => e.id !== id),
                  }));
                  setSelectedElId(null);
                }}
              />
            </div>
          </div>

          <div className="col-span-4 bg-white border border-[#E6E4DD] rounded-2xl p-4 overflow-auto">
            <div className="text-sm font-bold text-[#111827] mb-3">Thuộc tính đối tượng</div>
            {!selectedElement ? (
              <div className="text-xs text-[#6B7280]">
                Nhấp vào đối tượng trên tem để chỉnh sửa vị trí, cỡ chữ, font chữ, in đậm/nghiêng hoặc chèn biến.
              </div>
            ) : (
              <div className="space-y-3 text-xs">
                <div className="font-semibold text-[#2563EB]">Loại: {selectedElement.kind}</div>
                <div>
                  <label className="block text-[#6B7280] mb-1">Nội dung / Biến</label>
                  <input
                    value={selectedElement.text}
                    onChange={(e) =>
                      updateCurrentTemplate((tpl) => ({
                        ...tpl,
                        elements: tpl.elements.map((el) =>
                          el.id === selectedElement.id ? { ...el, text: e.target.value } : el,
                        ),
                      }))
                    }
                    className="w-full px-2.5 py-1.5 rounded-lg border border-[#D1D5DB]"
                  />
                  <div className="flex gap-1.5 mt-1.5">
                    <select
                      value={insertToken}
                      onChange={(e) => setInsertToken(e.target.value)}
                      className="flex-1 px-2 py-1 rounded-lg border border-[#D0CCC0]"
                    >
                      {Array.from(
                        new Set([
                          ...columns.map((c) => `{{${c}}}`),
                          '{{name}}',
                          '{{sku}}',
                          '{{retail_price}}',
                          '{{unit}}',
                          '{{rfid_epc}}',
                          '{{date}}',
                          '{{time}}',
                          '{{index}}',
                        ])
                      ).map((tok) => (
                        <option key={tok} value={tok}>{tok}</option>
                      ))}
                    </select>
                    <button
                      type="button"
                      onClick={() =>
                        updateCurrentTemplate((tpl) => ({
                          ...tpl,
                          elements: tpl.elements.map((el) =>
                            el.id === selectedElement.id ? { ...el, text: el.text + insertToken } : el,
                          ),
                        }))
                      }
                      className="px-2.5 py-1 rounded-lg border border-[#D1D5DB] cursor-pointer"
                    >
                      Chèn biến
                    </button>
                  </div>
                </div>

                <div className="grid grid-cols-2 gap-2">
                  {(
                    [
                      ['x', 'X (mm)'],
                      ['y', 'Y (mm)'],
                      ['width', 'Rộng (mm)'],
                      ['height', 'Cao (mm)'],
                    ] as const
                  ).map(([field, label]) => (
                    <div key={field}>
                      <label className="block text-[#6B7280] mb-0.5">{label}</label>
                      <input
                        type="number"
                        step={0.5}
                        value={selectedElement[field]}
                        onChange={(e) =>
                          updateCurrentTemplate((tpl) => ({
                            ...tpl,
                            elements: tpl.elements.map((el) =>
                              el.id === selectedElement.id ? { ...el, [field]: Number(e.target.value) || 0 } : el,
                            ),
                          }))
                        }
                        className="w-full px-2 py-1 rounded-lg border border-[#D1D5DB]"
                      />
                    </div>
                  ))}
                </div>

                {(selectedElement.kind === 'Text' || selectedElement.kind === 'Barcode') && (
                  <>
                    <div>
                      <label className="block text-[#6B7280] mb-1">Font chữ</label>
                      <select
                        value={selectedElement.fontFamily}
                        onChange={(e) =>
                          updateCurrentTemplate((tpl) => ({
                            ...tpl,
                            elements: tpl.elements.map((el) =>
                              el.id === selectedElement.id ? { ...el, fontFamily: e.target.value } : el,
                            ),
                          }))
                        }
                        className="w-full px-2.5 py-1.5 rounded-lg border border-[#D1D5DB]"
                      >
                        {FONT_FAMILIES.map((f) => (
                          <option key={f} value={f}>{f}</option>
                        ))}
                      </select>
                    </div>

                    <div className="grid grid-cols-2 gap-2">
                      <div>
                        <label className="block text-[#6B7280] mb-0.5">Cỡ chữ (pt)</label>
                        <input
                          type="number"
                          min={4}
                          max={72}
                          step={0.5}
                          value={selectedElement.fontSize}
                          onChange={(e) =>
                            updateCurrentTemplate((tpl) => ({
                              ...tpl,
                              elements: tpl.elements.map((el) =>
                                el.id === selectedElement.id ? { ...el, fontSize: Number(e.target.value) || 8.5 } : el,
                              ),
                            }))
                          }
                          className="w-full px-2 py-1 rounded-lg border border-[#D1D5DB]"
                        />
                      </div>
                      <div>
                        <label className="block text-[#6B7280] mb-0.5">Căn lề</label>
                        <select
                          disabled={selectedElement.kind === 'Barcode'}
                          value={selectedElement.align}
                          onChange={(e) =>
                            updateCurrentTemplate((tpl) => ({
                              ...tpl,
                              elements: tpl.elements.map((el) =>
                                el.id === selectedElement.id ? { ...el, align: e.target.value as LabelElement['align'] } : el,
                              ),
                            }))
                          }
                          className="w-full px-2 py-1 rounded-lg border border-[#D0CCC0] disabled:opacity-50"
                        >
                          <option value="Left">Left</option>
                          <option value="Center">Center</option>
                          <option value="Right">Right</option>
                        </select>
                      </div>
                    </div>

                    <div className="flex flex-wrap gap-3 pt-1">
                      {(
                        [
                          ['bold', 'In đậm'],
                          ['italic', 'In nghiêng'],
                          ['underline', 'Gạch chân'],
                          ['wrapText', 'Xuống dòng'],
                        ] as const
                      )
                        .filter(([prop]) => selectedElement.kind === 'Text' || prop === 'bold' || prop === 'italic')
                        .map(([prop, lbl]) => (
                        <label key={prop} className="flex items-center gap-1.5 cursor-pointer">
                          <input
                            type="checkbox"
                            checked={selectedElement[prop]}
                            onChange={(e) =>
                              updateCurrentTemplate((tpl) => ({
                                ...tpl,
                                elements: tpl.elements.map((el) =>
                                  el.id === selectedElement.id ? { ...el, [prop]: e.target.checked } : el,
                                ),
                              }))
                            }
                          />
                          <span>{lbl}</span>
                        </label>
                      ))}
                    </div>
                  </>
                )}

                {selectedElement.kind === 'Barcode' && (
                  <label className="flex items-center gap-1.5 cursor-pointer">
                    <input
                      type="checkbox"
                      checked={selectedElement.showHri}
                      onChange={(e) =>
                        updateCurrentTemplate((tpl) => ({
                          ...tpl,
                          elements: tpl.elements.map((el) =>
                            el.id === selectedElement.id ? { ...el, showHri: e.target.checked } : el,
                          ),
                        }))
                      }
                    />
                    <span>Hiện chữ dưới mã vạch (HRI)</span>
                  </label>
                )}

                {selectedElement.kind === 'Image' && (
                  <label className="inline-block px-3 py-1.5 rounded-lg border border-[#D1D5DB] cursor-pointer">
                    Chọn tệp ảnh / Logo...
                    <input
                      type="file"
                      accept="image/*"
                      className="hidden"
                      onChange={(e) => {
                        const f = e.target.files?.[0];
                        if (!f) return;
                        const reader = new FileReader();
                        reader.onload = () => {
                          updateCurrentTemplate((tpl) => ({
                            ...tpl,
                            elements: tpl.elements.map((el) =>
                              el.id === selectedElement.id ? { ...el, imageDataUrl: String(reader.result || '') } : el,
                            ),
                          }));
                        };
                        reader.readAsDataURL(f);
                      }}
                    />
                  </label>
                )}
              </div>
            )}
          </div>
        </div>
      )}

      {screen === 2 && currentTemplate && (
        <div className="flex-1 min-h-0 grid grid-cols-12 gap-4">
          <div className="col-span-6 bg-white border border-[#E6E4DD] rounded-2xl p-5 space-y-4 overflow-auto">
            <h2 className="text-base font-bold text-[#111827]">Kết nối máy in (macOS)</h2>

            <div>
              <label className="block text-xs text-[#6B7280] mb-1">Chế độ máy in</label>
              <select
                value={settings.mode}
                onChange={(e) => updateSettings({ mode: e.target.value as 'TcpZpl' | 'CupsRawZpl' })}
                className="w-full px-3 py-2 text-sm rounded-xl border border-[#D0CCC0]"
              >
                <option value="TcpZpl">In Mạng TCP/IP (tự dò cổng)</option>
                <option value="CupsRawZpl">In USB / macOS CUPS (RAW)</option>
              </select>
            </div>

            <div>
              <label className="block text-xs text-[#6B7280] mb-1">Dòng máy in / Ngôn ngữ lệnh</label>
              <select
                value={settings.commandLanguage || 'ZPL'}
                onChange={(e) =>
                  updateSettings({
                    commandLanguage: e.target.value as PrintTransportSettings['commandLanguage'],
                  })
                }
                className="w-full px-3 py-2 text-sm rounded-xl border border-[#D0CCC0]"
              >
                <option value="ZPL">Zebra / ZPL (ZT411, ZD, RFID)</option>
                <option value="PPL">POSTEK / PPL (T300s, GX3r, ZR)</option>
                <option value="EZPL">Godex / EZPL (GX420i Pro, G500)</option>
                <option value="TSPL">TSC / Xprinter / TSPL</option>
              </select>
            </div>

            {settings.mode === 'TcpZpl' ? (
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">
                  Địa chỉ IP máy in (cổng tự dò tự động)
                </label>
                <input
                  value={settings.tcpHost}
                  onChange={(e) => updateSettings({ tcpHost: e.target.value })}
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
                  placeholder="192.168.1.78"
                />
              </div>
            ) : (
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Máy in macOS (CUPS)</label>
                <div className="flex gap-2">
                  <select
                    value={settings.printerName}
                    onChange={(e) => updateSettings({ printerName: e.target.value })}
                    className="flex-1 px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
                  >
                    <option value="">-- Chọn máy in --</option>
                    {cupsPrinters.map((p) => (
                      <option key={p} value={p}>{p}</option>
                    ))}
                  </select>
                  <button
                    type="button"
                    onClick={() => void invoke<string[]>('list_cups_printers').then(setCupsPrinters)}
                    className="px-3 py-2 text-xs rounded-xl border border-[#D1D5DB] cursor-pointer"
                  >
                    Làm mới
                  </button>
                </div>
              </div>
            )}

            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Độ phân giải (DPI)</label>
                <select
                  value={settings.dpi}
                  onChange={(e) => updateSettings({ dpi: Number(e.target.value) || 300 })}
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
                >
                  <option value={203}>203 DPI</option>
                  <option value={300}>300 DPI</option>
                  <option value={600}>600 DPI</option>
                </select>
              </div>
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Lệch dọc (mm)</label>
                <input
                  type="number"
                  step={0.5}
                  min={-20}
                  max={20}
                  value={settings.verticalOffsetMm}
                  onChange={(e) => updateSettings({ verticalOffsetMm: Number(e.target.value) || 0 })}
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
                />
              </div>
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Độ đậm mực (1-30)</label>
                <input
                  type="number"
                  min={1}
                  max={30}
                  value={settings.darkness}
                  onChange={(e) => updateSettings({ darkness: Math.max(1, Math.min(30, Number(e.target.value) || 15)) })}
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
                />
              </div>
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Tốc độ in (ips)</label>
                <input
                  type="number"
                  min={1}
                  max={14}
                  value={settings.printSpeed}
                  onChange={(e) => updateSettings({ printSpeed: Math.max(1, Math.min(14, Number(e.target.value) || 4)) })}
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
                />
              </div>
            </div>

            <button
              type="button"
              onClick={() => void handleConnectPrinter()}
              className="px-6 py-2.5 rounded-xl bg-[#2563EB] hover:bg-[#1D4ED8] text-white text-sm font-semibold cursor-pointer"
            >
              Kết nối
            </button>

            <div
              className={`text-xs ${
                connOk === true ? 'text-[#15803D]' : connOk === false ? 'text-[#B91C1C]' : 'text-[#6B7280]'
              }`}
            >
              {connStatus}
            </div>
          </div>

          <div className="col-span-6 bg-white border border-[#E6E4DD] rounded-2xl p-5 space-y-4 overflow-auto">
            <h2 className="text-base font-bold text-[#111827]">Ghi chip RFID (ZPL ^RFW)</h2>

            <label className="flex items-center gap-2 text-sm font-semibold cursor-pointer">
              <input
                type="checkbox"
                checked={currentTemplate.rfid.enabled}
                onChange={(e) =>
                  updateCurrentTemplate((tpl) => ({
                    ...tpl,
                    rfid: { ...tpl.rfid, enabled: e.target.checked },
                  }))
                }
              />
              <span>Bật ghi chip RFID tự động khi in ZPL</span>
            </label>

            <div>
              <label className="block text-xs text-[#6B7280] mb-1">Trường dữ liệu RFID</label>
              <input
                value={currentTemplate.rfid.payloadTemplate}
                onChange={(e) =>
                  updateCurrentTemplate((tpl) => ({
                    ...tpl,
                    rfid: { ...tpl.rfid, payloadTemplate: e.target.value },
                  }))
                }
                className="w-full px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
              />
            </div>

            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Memory Bank</label>
                <select
                  value={currentTemplate.rfid.memoryBank}
                  onChange={(e) =>
                    updateCurrentTemplate((tpl) => ({
                      ...tpl,
                      rfid: { ...tpl.rfid, memoryBank: e.target.value as 'EPC' | 'USER' },
                    }))
                  }
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
                >
                  <option value="EPC">EPC</option>
                  <option value="USER">USER</option>
                </select>
              </div>
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Định dạng</label>
                <select
                  value={currentTemplate.rfid.payloadEncoding}
                  onChange={(e) =>
                    updateCurrentTemplate((tpl) => ({
                      ...tpl,
                      rfid: { ...tpl.rfid, payloadEncoding: e.target.value as 'HEX' | 'ASCII' },
                    }))
                  }
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
                >
                  <option value="HEX">HEX</option>
                  <option value="ASCII">ASCII</option>
                </select>
              </div>
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Số lần thử lại</label>
                <input
                  type="number"
                  min={1}
                  max={10}
                  value={currentTemplate.rfid.retryCount}
                  onChange={(e) =>
                    updateCurrentTemplate((tpl) => ({
                      ...tpl,
                      rfid: { ...tpl.rfid, retryCount: Math.max(1, Math.min(10, Number(e.target.value) || 3)) },
                    }))
                  }
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D1D5DB]"
                />
              </div>
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Khi lỗi RFID</label>
                <select
                  value={currentTemplate.rfid.onErrorAction}
                  onChange={(e) =>
                    updateCurrentTemplate((tpl) => ({
                      ...tpl,
                      rfid: { ...tpl.rfid, onErrorAction: e.target.value as 'None' | 'Pause' | 'ErrorMode' },
                    }))
                  }
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D0CCC0]"
                >
                  <option value="None">None</option>
                  <option value="Pause">Pause</option>
                  <option value="ErrorMode">ErrorMode</option>
                </select>
              </div>
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Word Offset (0-64)</label>
                <input
                  type="number"
                  min={0}
                  max={64}
                  value={currentTemplate.rfid.wordOffset}
                  onChange={(e) =>
                    updateCurrentTemplate((tpl) => ({
                      ...tpl,
                      rfid: { ...tpl.rfid, wordOffset: Math.max(0, Math.min(64, Number(e.target.value) || 0)) },
                    }))
                  }
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D0CCC0]"
                />
              </div>
              <div>
                <label className="block text-xs text-[#6B7280] mb-1">Access Password</label>
                <input
                  type="text"
                  maxLength={8}
                  value={currentTemplate.rfid.accessPassword}
                  onChange={(e) =>
                    updateCurrentTemplate((tpl) => ({
                      ...tpl,
                      rfid: { ...tpl.rfid, accessPassword: e.target.value.toUpperCase() },
                    }))
                  }
                  placeholder="8 ký tự HEX"
                  className="w-full px-3 py-2 text-sm rounded-xl border border-[#D0CCC0] font-mono uppercase"
                />
              </div>
            </div>

            <label className="flex items-center gap-2 text-sm cursor-pointer">
              <input
                type="checkbox"
                checked={currentTemplate.rfid.lockAfterWrite}
                onChange={(e) =>
                  updateCurrentTemplate((tpl) => ({
                    ...tpl,
                    rfid: { ...tpl.rfid, lockAfterWrite: e.target.checked },
                  }))
                }
              />
              <span>Khóa chip sau khi ghi</span>
            </label>
          </div>
        </div>
      )}

      {saveAsModal !== null && (
        <div className="fixed inset-0 bg-black/40 flex items-center justify-center p-6 z-50">
          <form
            onSubmit={(e) => {
              e.preventDefault();
              void handleSaveTemplate(true, saveAsModal);
            }}
            className="wms-card w-full max-w-[380px] p-5 space-y-3"
          >
            <div className="text-sm font-bold text-[#161B26]">Lưu thành mẫu tem mới</div>
            <input
              type="text"
              autoFocus
              value={saveAsModal}
              onChange={(e) => setSaveAsModal(e.target.value)}
              className="wms-input w-full"
            />
            <div className="flex justify-end gap-2">
              <button type="button" onClick={() => setSaveAsModal(null)} className="wms-btn-secondary">
                Hủy
              </button>
              <button type="submit" className="wms-btn-primary">
                Lưu mẫu
              </button>
            </div>
          </form>
        </div>
      )}

      {zplPreview !== null && (
        <div className="fixed inset-0 bg-black/40 flex items-center justify-center p-6 z-50">
          <div className="bg-white rounded-2xl w-full max-w-2xl p-5 flex flex-col gap-3 max-h-[80vh]">
            <div className="flex items-center justify-between">
              <div className="text-sm font-bold">Xem mã ZPL (1 tem mẫu)</div>
              <div className="flex gap-2">
                <button
                  type="button"
                  onClick={() => {
                    void navigator.clipboard?.writeText(zplPreview);
                    onNotify('Đã sao chép mã ZPL vào clipboard.');
                  }}
                  className="px-3 py-1 text-xs rounded-lg bg-[#2563EB] text-white font-semibold cursor-pointer"
                >
                  Copy ZPL
                </button>
                <button
                  type="button"
                  onClick={() => setZplPreview(null)}
                  className="px-3 py-1 text-xs rounded-lg border border-[#D0CCC0] cursor-pointer"
                >
                  Đóng
                </button>
              </div>
            </div>
            <textarea
              readOnly
              value={zplPreview}
              className="flex-1 min-h-[340px] font-mono text-xs p-3 rounded-xl border border-[#E5E7EB] bg-[#F9FAFB]"
            />
          </div>
        </div>
      )}
    </div>
  );
}

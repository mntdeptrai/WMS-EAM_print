import { invoke } from '@tauri-apps/api/core';
import QRCode from 'qrcode';
import type { LabelElement, LabelTemplate, PrintTransportSettings } from '../types';

export function resolveTemplateSync(
  template: string,
  record: Record<string, string>,
  index: number,
): string {
  if (!template) return '';
  const lower: Record<string, string> = {};
  for (const [k, v] of Object.entries(record)) {
    lower[k.toLowerCase()] = v ?? '';
  }
  const now = new Date();
  const dateStr = now.toLocaleDateString('vi-VN');
  const timeStr = now.toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' });

  const lookup = (raw: string): string => {
    const key = raw.trim().replace(/^@+/, '').trim().toLowerCase();
    if (key === 'date') return dateStr;
    if (key === 'time') return timeStr;
    if (key === 'index') return String(index + 1);
    if (lower[key]) return lower[key];
    if (key === 'barcode' && lower.sku) return lower.sku;
    return '';
  };

  if (template.startsWith('@') && !template.includes('{{')) {
    return lookup(template);
  }
  return template.replace(/\{\{([^}]+)\}\}/g, (_, k: string) => lookup(k));
}

export function createBuiltInTemplates(): LabelTemplate[] {
  return [
    {
      name: 'Tem sản phẩm 50x30mm',
      widthMm: 50,
      heightMm: 30,
      rfid: {
        enabled: false,
        payloadTemplate: '{{rfid_epc}}',
        memoryBank: 'EPC',
        payloadEncoding: 'HEX',
        wordOffset: 0,
        readWritePositionDots: 0,
        voidOnErrorLengthDots: 0,
        retryCount: 3,
        onErrorAction: 'None',
        accessPassword: '',
        lockAfterWrite: false,
      },
      elements: [
        { id: 't1', kind: 'Text', x: 2, y: 1.5, width: 46, height: 6.5, text: '{{name}}', fontFamily: 'Arial', fontSize: 8.5, bold: true, italic: false, underline: false, wrapText: false, align: 'Center', showHri: true, borderWidth: 0.4 },
        { id: 'b1', kind: 'Barcode', x: 3, y: 8.5, width: 44, height: 12.5, text: '{{sku}}', fontFamily: 'Arial', fontSize: 7.5, bold: false, italic: false, underline: false, wrapText: false, align: 'Center', showHri: true, borderWidth: 0.4 },
        { id: 't2', kind: 'Text', x: 2, y: 22, width: 24, height: 5.5, text: 'ĐVT: {{unit}}', fontFamily: 'Arial', fontSize: 7.5, bold: false, italic: false, underline: false, wrapText: false, align: 'Left', showHri: true, borderWidth: 0.4 },
        { id: 't3', kind: 'Text', x: 26, y: 22, width: 22, height: 5.5, text: '{{retail_price}} đ', fontFamily: 'Arial', fontSize: 8.5, bold: true, italic: false, underline: false, wrapText: false, align: 'Right', showHri: true, borderWidth: 0.4 },
      ],
    },
    {
      name: 'Tem RFID EPC 70x30mm',
      widthMm: 70,
      heightMm: 30,
      rfid: {
        enabled: true,
        payloadTemplate: '{{rfid_epc}}',
        memoryBank: 'EPC',
        payloadEncoding: 'HEX',
        wordOffset: 0,
        readWritePositionDots: 0,
        voidOnErrorLengthDots: 0,
        retryCount: 3,
        onErrorAction: 'None',
        accessPassword: '',
        lockAfterWrite: false,
      },
      elements: [
        { id: 'r1', kind: 'Text', x: 2.5, y: 1.5, width: 47, height: 6, text: '{{name}}', fontFamily: 'Arial', fontSize: 9, bold: true, italic: false, underline: false, wrapText: false, align: 'Left', showHri: true, borderWidth: 0.4 },
        { id: 'r2', kind: 'Text', x: 2.5, y: 8, width: 47, height: 5, text: 'SKU: {{sku}}', fontFamily: 'Arial', fontSize: 8, bold: false, italic: false, underline: false, wrapText: false, align: 'Left', showHri: true, borderWidth: 0.4 },
        { id: 'r3', kind: 'Barcode', x: 2.5, y: 13.5, width: 47, height: 10.5, text: '{{sku}}', fontFamily: 'Arial', fontSize: 7, bold: false, italic: false, underline: false, wrapText: false, align: 'Left', showHri: false, borderWidth: 0.4 },
        { id: 'r4', kind: 'Text', x: 2.5, y: 24.5, width: 65, height: 4, text: 'EPC: {{rfid_epc}}', fontFamily: 'Arial', fontSize: 6.5, bold: false, italic: false, underline: false, wrapText: false, align: 'Left', showHri: true, borderWidth: 0.4 },
        { id: 'r5', kind: 'QrCode', x: 51.5, y: 2, width: 16.5, height: 16.5, text: '{{rfid_epc}}', fontFamily: 'Arial', fontSize: 8, bold: false, italic: false, underline: false, wrapText: false, align: 'Center', showHri: false, borderWidth: 0.4 },
        { id: 'r6', kind: 'Text', x: 51.5, y: 19, width: 16.5, height: 4.5, text: 'RFID UHF', fontFamily: 'Arial', fontSize: 6.5, bold: true, italic: false, underline: false, wrapText: false, align: 'Center', showHri: true, borderWidth: 0.4 },
      ],
    },
    {
      name: 'Tem giá bán 40x25mm',
      widthMm: 40,
      heightMm: 25,
      rfid: {
        enabled: false,
        payloadTemplate: '{{rfid_epc}}',
        memoryBank: 'EPC',
        payloadEncoding: 'HEX',
        wordOffset: 0,
        readWritePositionDots: 0,
        voidOnErrorLengthDots: 0,
        retryCount: 3,
        onErrorAction: 'None',
        accessPassword: '',
        lockAfterWrite: false,
      },
      elements: [
        { id: 'p1', kind: 'Text', x: 2, y: 1.5, width: 36, height: 5.5, text: '{{name}}', fontFamily: 'Arial', fontSize: 8, bold: true, italic: false, underline: false, wrapText: false, align: 'Center', showHri: true, borderWidth: 0.4 },
        { id: 'p2', kind: 'Barcode', x: 3, y: 7.5, width: 34, height: 10, text: '{{sku}}', fontFamily: 'Arial', fontSize: 6.5, bold: false, italic: false, underline: false, wrapText: false, align: 'Center', showHri: true, borderWidth: 0.4 },
        { id: 'p3', kind: 'Text', x: 2, y: 18.5, width: 36, height: 5, text: '{{retail_price}} đ', fontFamily: 'Arial', fontSize: 9.5, bold: true, italic: false, underline: false, wrapText: false, align: 'Center', showHri: true, borderWidth: 0.4 },
      ],
    },
  ];
}

export function defaultPrintSettings(): PrintTransportSettings {
  return {
    mode: 'TcpZpl',
    commandLanguage: 'ZPL',
    printerName: '',
    tcpHost: '192.168.1.100',
    dpi: 300,
    verticalOffsetMm: 0,
    darkness: 15,
    printSpeed: 4,
    lastTemplateName: '',
  };
}

export async function loadPrintSettings(): Promise<PrintTransportSettings> {
  try {
    const raw = await invoke<string | null>('read_store_file', { filename: 'print_settings' });
    if (raw) {
      return { ...defaultPrintSettings(), ...(JSON.parse(raw) as Partial<PrintTransportSettings>) };
    }
  } catch {
    const local = localStorage.getItem('wms_macos_print_settings');
    if (local) {
      return { ...defaultPrintSettings(), ...(JSON.parse(local) as Partial<PrintTransportSettings>) };
    }
  }
  return defaultPrintSettings();
}

export async function savePrintSettings(cfg: PrintTransportSettings): Promise<void> {
  const json = JSON.stringify(cfg);
  localStorage.setItem('wms_macos_print_settings', json);
  try {
    await invoke('write_store_file', { filename: 'print_settings', content: json });
  } catch {
  }
}

export async function loadTemplates(): Promise<LabelTemplate[]> {
  try {
    const raw = await invoke<string | null>('read_store_file', { filename: 'label_templates' });
    if (raw) {
      const parsed = JSON.parse(raw) as LabelTemplate[];
      if (Array.isArray(parsed) && parsed.length > 0) return parsed;
    }
  } catch {
    const local = localStorage.getItem('wms_macos_templates');
    if (local) {
      const parsed = JSON.parse(local) as LabelTemplate[];
      if (Array.isArray(parsed) && parsed.length > 0) return parsed;
    }
  }
  const builtIn = createBuiltInTemplates();
  await saveTemplates(builtIn);
  return builtIn;
}

export async function saveTemplates(list: LabelTemplate[]): Promise<void> {
  const json = JSON.stringify(list);
  localStorage.setItem('wms_macos_templates', json);
  try {
    await invoke('write_store_file', { filename: 'label_templates', content: json });
  } catch {
  }
}

export async function encodeCode128Bits(text: string): Promise<string> {
  if (!text) return '';
  try {
    return await invoke<string>('encode_code128', { text });
  } catch {
    return '';
  }
}

export async function generateAutoEpc24(prefix: string, epochMs: number, seq: number): Promise<string> {
  try {
    return await invoke<string>('generate_auto_epc24', { prefix, epochMs, seq });
  } catch {
    const p = (prefix.replace(/[^0-9A-Fa-f]/g, '').toUpperCase().slice(0, 12) || 'E280');
    const seqPart = String(seq).padStart(4, '0').slice(-4);
    const timeHex = (epochMs & 0xffffffffffff).toString(16).toUpperCase().padStart(12, '0');
    const body = (p + timeHex).slice(0, 20).padEnd(20, '0');
    return body + seqPart;
  }
}

export async function renderTemplateToCanvas(
  template: LabelTemplate,
  record: Record<string, string>,
  recordIndex: number,
  dpi: number,
): Promise<HTMLCanvasElement> {
  const mmToPx = (mm: number) => (mm * dpi) / 25.4;
  const wPx = Math.max(16, Math.round(mmToPx(template.widthMm)));
  const hPx = Math.max(16, Math.round(mmToPx(template.heightMm)));

  const canvas = document.createElement('canvas');
  canvas.width = wPx;
  canvas.height = hPx;
  const ctx = canvas.getContext('2d');
  if (!ctx) return canvas;

  ctx.fillStyle = '#FFFFFF';
  ctx.fillRect(0, 0, wPx, hPx);

  for (const el of template.elements) {
    const x = mmToPx(el.x);
    const y = mmToPx(el.y);
    const w = Math.max(2, mmToPx(el.width));
    const h = Math.max(2, mmToPx(el.height));
    const text = resolveTemplateSync(el.text, record, recordIndex);

    if (el.kind === 'Text') {
      const fontPx = Math.max(6, (el.fontSize > 2 ? el.fontSize : 8.5) * (dpi / 72));
      const stylePrefix = `${el.italic ? 'italic ' : ''}${el.bold ? 'bold ' : ''}`;
      ctx.font = `${stylePrefix}${fontPx}px "${el.fontFamily || 'Arial'}", sans-serif`;
      ctx.fillStyle = '#000000';
      ctx.textBaseline = 'middle';
      ctx.textAlign = el.align === 'Center' ? 'center' : el.align === 'Right' ? 'right' : 'left';
      const drawX = el.align === 'Center' ? x + w / 2 : el.align === 'Right' ? x + w : x;
      ctx.save();
      ctx.beginPath();
      ctx.rect(x, y, w, h);
      ctx.clip();
      if (el.wrapText) {
        const words = text.split(/\s+/);
        const lines: string[] = [];
        let cur = '';
        for (const word of words) {
          const test = cur ? `${cur} ${word}` : word;
          if (ctx.measureText(test).width > w && cur) {
            lines.push(cur);
            cur = word;
          } else {
            cur = test;
          }
        }
        if (cur) lines.push(cur);
        const lh = fontPx * 1.15;
        const startY = y + h / 2 - ((lines.length - 1) * lh) / 2;
        lines.forEach((ln, idx) => {
          const ly = startY + idx * lh;
          ctx.fillText(ln, drawX, ly);
          if (el.underline && ln) {
            const tw = Math.min(w, ctx.measureText(ln).width);
            const ux = el.align === 'Center' ? drawX - tw / 2 : el.align === 'Right' ? drawX - tw : drawX;
            ctx.fillRect(ux, ly + fontPx * 0.45, tw, Math.max(1, fontPx * 0.08));
          }
        });
      } else {
        ctx.fillText(text, drawX, y + h / 2);
        if (el.underline && text) {
          const tw = Math.min(w, ctx.measureText(text).width);
          const ux = el.align === 'Center' ? drawX - tw / 2 : el.align === 'Right' ? drawX - tw : drawX;
          ctx.fillRect(ux, y + h / 2 + fontPx * 0.45, tw, Math.max(1, fontPx * 0.08));
        }
      }
      ctx.restore();
    } else if (el.kind === 'Barcode' && text) {
      const bits = await encodeCode128Bits(text);
      if (bits.length > 0) {
        const fontPx = Math.max(6, (el.fontSize > 2 ? el.fontSize : 7) * (dpi / 72));
        const hriH = el.showHri ? Math.min(h * 0.35, fontPx * 1.35) : 0;
        const barH = Math.max(4, h - hriH);
        const modW = w / bits.length;
        ctx.fillStyle = '#000000';
        for (let i = 0; i < bits.length; i++) {
          if (bits[i] === '1') {
            ctx.fillRect(x + i * modW, y, Math.max(1, modW), barH);
          }
        }
        if (el.showHri && hriH > 2) {
          ctx.font = `${el.italic ? 'italic ' : ''}${el.bold ? 'bold ' : ''}${fontPx}px "${el.fontFamily || 'Arial'}", sans-serif`;
          ctx.textAlign = 'center';
          ctx.textBaseline = 'middle';
          ctx.fillText(text, x + w / 2, y + barH + hriH / 2);
        }
      }
    } else if (el.kind === 'QrCode' && text) {
      const side = Math.max(16, Math.round(Math.min(w, h)));
      const qrCanvas = document.createElement('canvas');
      await QRCode.toCanvas(qrCanvas, text, { width: side, margin: 0, errorCorrectionLevel: 'M' });
      ctx.drawImage(qrCanvas, x + (w - side) / 2, y + (h - side) / 2, side, side);
    } else if (el.kind === 'Image' && el.imageDataUrl) {
      await new Promise<void>((resolve) => {
        const img = new Image();
        img.onload = () => {
          const scale = Math.min(w / Math.max(1, img.naturalWidth), h / Math.max(1, img.naturalHeight));
          const dw = img.naturalWidth * scale;
          const dh = img.naturalHeight * scale;
          ctx.drawImage(img, x + (w - dw) / 2, y + (h - dh) / 2, dw, dh);
          resolve();
        };
        img.onerror = () => resolve();
        img.src = el.imageDataUrl!;
      });
    } else if (el.kind === 'Rect') {
      ctx.strokeStyle = '#000000';
      ctx.lineWidth = Math.max(1, mmToPx(el.borderWidth || 0.4));
      ctx.strokeRect(x, y, w, h);
    } else if (el.kind === 'Line') {
      ctx.strokeStyle = '#000000';
      ctx.lineWidth = Math.max(1, mmToPx(el.borderWidth || 0.4));
      ctx.beginPath();
      ctx.moveTo(x, y + h / 2);
      ctx.lineTo(x + w, y + h / 2);
      ctx.stroke();
    }
  }
  return canvas;
}

function uint8ToBase64(bytes: Uint8Array): string {
  let binary = '';
  const chunk = 0x8000;
  for (let i = 0; i < bytes.length; i += chunk) {
    binary += String.fromCharCode(...bytes.subarray(i, i + chunk));
  }
  return btoa(binary);
}

export async function buildBatchZpl(
  template: LabelTemplate,
  jobs: Array<{ record: Record<string, string>; copies: number; index: number }>,
  settings: PrintTransportSettings,
): Promise<string> {
  const dpi = settings.dpi > 0 ? settings.dpi : 300;
  const widthDots = Math.max(16, Math.round((template.widthMm * dpi) / 25.4));
  const heightDots = Math.max(16, Math.round((template.heightMm * dpi) / 25.4));
  const offsetYDots = Math.round((settings.verticalOffsetMm * dpi) / 25.4);

  const chunks: string[] = [];
  for (const job of jobs) {
    const copies = Math.max(1, job.copies);
    const repeat = template.rfid.enabled ? copies : 1;
    const pq = template.rfid.enabled ? 1 : copies;

    for (let r = 0; r < repeat; r++) {
      let rfidZpl = '';
      if (template.rfid.enabled) {
        const payload = resolveTemplateSync(template.rfid.payloadTemplate, job.record, job.index);
        rfidZpl = await invoke<string>('build_rfid_zpl', {
          configJson: JSON.stringify({
            enabled: template.rfid.enabled,
            memory_bank: template.rfid.memoryBank,
            payload_encoding: template.rfid.payloadEncoding,
            word_offset: template.rfid.wordOffset,
            read_write_position_dots: template.rfid.readWritePositionDots,
            void_on_error_length_dots: template.rfid.voidOnErrorLengthDots,
            retry_count: template.rfid.retryCount,
            on_error_action: template.rfid.onErrorAction,
            access_password: template.rfid.accessPassword,
            lock_after_write: template.rfid.lockAfterWrite,
          }),
          rawPayload: payload,
        });
      }

      const canvas = await renderTemplateToCanvas(template, job.record, job.index, dpi);
      const ctx = canvas.getContext('2d');
      const imgData = ctx ? ctx.getImageData(0, 0, canvas.width, canvas.height) : null;
      const rgbaBase64 = imgData ? uint8ToBase64(new Uint8Array(imgData.data.buffer)) : '';

      const zpl = await invoke<string>('build_zpl_from_rgba', {
        widthDots,
        heightDots,
        offsetYDots,
        copies: pq,
        darkness: chunks.length === 0 ? settings.darkness : 0,
        printSpeed: settings.printSpeed,
        rgbaBase64,
        bmpW: canvas.width,
        bmpH: canvas.height,
        rfidZpl,
      });
      chunks.push(zpl);
    }
  }
  return chunks.join('');
}

function canvasToMonoBytes(canvas: HTMLCanvasElement, zeroIsBlack: boolean): { bytes: Uint8Array; bytesPerRow: number; height: number } {
  const width = canvas.width;
  const height = canvas.height;
  const bytesPerRow = Math.ceil(width / 8);
  const out = new Uint8Array(bytesPerRow * height);
  if (zeroIsBlack) out.fill(0xff);
  const ctx = canvas.getContext('2d');
  if (!ctx) return { bytes: out, bytesPerRow, height };
  const rgba = ctx.getImageData(0, 0, width, height).data;
  for (let y = 0; y < height; y++) {
    const outRow = y * bytesPerRow;
    for (let x = 0; x < width; x++) {
      const idx = (y * width + x) * 4;
      const lum = (rgba[idx] * 30 + rgba[idx + 1] * 59 + rgba[idx + 2] * 11) / 100;
      const isBlack = rgba[idx + 3] >= 128 && lum < 170;
      if (isBlack) {
        const mask = 0x80 >> (x & 7);
        if (zeroIsBlack) out[outRow + (x >> 3)] &= ~mask;
        else out[outRow + (x >> 3)] |= mask;
      }
    }
  }
  return { bytes: out, bytesPerRow, height };
}

function concatBytes(parts: Uint8Array[]): Uint8Array {
  let total = 0;
  for (const p of parts) total += p.length;
  const merged = new Uint8Array(total);
  let offset = 0;
  for (const p of parts) {
    merged.set(p, offset);
    offset += p.length;
  }
  return merged;
}

export async function buildBatchRawBase64(
  template: LabelTemplate,
  jobs: Array<{ record: Record<string, string>; copies: number; index: number }>,
  settings: PrintTransportSettings,
): Promise<string> {
  const lang = settings.commandLanguage || 'ZPL';
  if (lang === 'ZPL') {
    const zpl = await buildBatchZpl(template, jobs, settings);
    return uint8ToBase64(new TextEncoder().encode(zpl));
  }

  const dpi = settings.dpi > 0 ? settings.dpi : 300;
  const enc = new TextEncoder();
  const parts: Uint8Array[] = [];
  const offsetY = Math.max(0, Math.round((settings.verticalOffsetMm * dpi) / 25.4));

  for (const job of jobs) {
    const copies = Math.max(1, job.copies);
    const canvas = await renderTemplateToCanvas(template, job.record, job.index, dpi);

    if (lang === 'PPL') {
      const widthDots = Math.max(16, Math.round((template.widthMm * dpi) / 25.4));
      const heightDots = Math.max(16, Math.round((template.heightMm * dpi) / 25.4));
      const gapDots = Math.max(8, Math.round((2 * dpi) / 25.4));
      const hVal = Math.max(1, Math.min(20, Math.round((settings.darkness * 20) / 30)));
      const sVal = Math.max(1, Math.min(8, settings.printSpeed));
      const mono = canvasToMonoBytes(canvas, true);
      parts.push(
        enc.encode(
          `I8,1,001\r\nN\r\nZT\r\nq${widthDots}\r\nQ${heightDots},${gapDots}\r\nH${hVal}\r\nS${sVal}\r\nGW0,${offsetY},${mono.bytesPerRow},${mono.height}`,
        ),
      );
      parts.push(mono.bytes);
      parts.push(enc.encode(`\r\nW${copies}\r\n`));
    } else if (lang === 'EZPL') {
      const wMm = Math.max(15, Math.round(template.widthMm));
      const hMm = Math.max(10, Math.round(template.heightMm));
      const hVal = Math.max(1, Math.min(19, Math.round((settings.darkness * 19) / 30)));
      const sVal = Math.max(2, Math.min(8, settings.printSpeed));
      const mono = canvasToMonoBytes(canvas, false);
      parts.push(
        enc.encode(
          `^Q${hMm},3\r\n^W${wMm}\r\n^H${hVal}\r\n^S${sVal}\r\n^P${copies}\r\n^L\r\nQ0,${offsetY},${mono.bytesPerRow},${mono.height}\r\n`,
        ),
      );
      parts.push(mono.bytes);
      parts.push(enc.encode(`\r\nE\r\n`));
    } else {
      const dVal = Math.max(1, Math.min(15, Math.round((settings.darkness * 15) / 30)));
      const sVal = Math.max(1, Math.min(14, settings.printSpeed));
      const mono = canvasToMonoBytes(canvas, true);
      parts.push(
        enc.encode(
          `SIZE ${template.widthMm} mm,${template.heightMm} mm\r\nGAP 2 mm,0 mm\r\nDENSITY ${dVal}\r\nSPEED ${sVal}\r\nDIRECTION 1\r\nCLS\r\nBITMAP 0,${offsetY},${mono.bytesPerRow},${mono.height},0,`,
        ),
      );
      parts.push(mono.bytes);
      parts.push(enc.encode(`\r\nPRINT ${copies},1\r\n`));
    }
  }

  return uint8ToBase64(concatBytes(parts));
}

export function serializeTemplateXml(tpl: LabelTemplate): string {
  const esc = (s: string) =>
    s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
  const els = tpl.elements
    .map(
      (e) =>
        `    <LabelElement><Id>${esc(e.id)}</Id><Kind>${esc(e.kind)}</Kind><X>${e.x}</X><Y>${e.y}</Y><Width>${e.width}</Width><Height>${e.height}</Height><Text>${esc(e.text)}</Text><FontFamily>${esc(e.fontFamily)}</FontFamily><FontSize>${e.fontSize}</FontSize><Bold>${e.bold}</Bold><Italic>${e.italic}</Italic><Underline>${e.underline}</Underline><WrapText>${e.wrapText}</WrapText><Align>${esc(e.align)}</Align><ShowHri>${e.showHri}</ShowHri><BorderWidth>${e.borderWidth}</BorderWidth></LabelElement>`,
    )
    .join('\n');
  return `<?xml version="1.0" encoding="utf-8"?>\n<LabelTemplate>\n  <Name>${esc(tpl.name)}</Name>\n  <WidthMm>${tpl.widthMm}</WidthMm>\n  <HeightMm>${tpl.heightMm}</HeightMm>\n  <Elements>\n${els}\n  </Elements>\n  <Rfid><Enabled>${tpl.rfid.enabled}</Enabled><PayloadTemplate>${esc(tpl.rfid.payloadTemplate)}</PayloadTemplate><MemoryBank>${esc(tpl.rfid.memoryBank)}</MemoryBank><PayloadEncoding>${esc(tpl.rfid.payloadEncoding)}</PayloadEncoding><WordOffset>${tpl.rfid.wordOffset}</WordOffset><ReadWritePositionDots>${tpl.rfid.readWritePositionDots}</ReadWritePositionDots><VoidOnErrorLengthDots>${tpl.rfid.voidOnErrorLengthDots}</VoidOnErrorLengthDots><RetryCount>${tpl.rfid.retryCount}</RetryCount><OnErrorAction>${esc(tpl.rfid.onErrorAction)}</OnErrorAction><AccessPassword>${esc(tpl.rfid.accessPassword)}</AccessPassword><LockAfterWrite>${tpl.rfid.lockAfterWrite}</LockAfterWrite></Rfid>\n</LabelTemplate>`;
}

export function parseImportedTemplate(raw: string, filename: string, dpi: number): LabelTemplate {
  const trimmed = raw.trim();
  const baseName = filename.replace(/\.[^.]+$/, '') || 'Mau_import';

  if (trimmed.startsWith('<')) {
    const doc = new DOMParser().parseFromString(trimmed, 'application/xml');
    const get = (parent: Element | Document, tag: string, fallback = '') =>
      parent.getElementsByTagName(tag)[0]?.textContent?.trim() ?? fallback;
    const elements: LabelElement[] = [];
    const nodes = doc.getElementsByTagName('LabelElement');
    for (let i = 0; i < nodes.length; i++) {
      const n = nodes[i];
      elements.push({
        id: get(n, 'Id', `el_${i}`),
        kind: (get(n, 'Kind', 'Text') as LabelElement['kind']),
        x: Number(get(n, 'X', '2')) || 0,
        y: Number(get(n, 'Y', '2')) || 0,
        width: Math.max(2, Number(get(n, 'Width', '20')) || 20),
        height: Math.max(2, Number(get(n, 'Height', '6')) || 6),
        text: get(n, 'Text', ''),
        fontFamily: get(n, 'FontFamily', 'Arial'),
        fontSize: Number(get(n, 'FontSize', '8.5')) || 8.5,
        bold: get(n, 'Bold', 'false') === 'true',
        italic: get(n, 'Italic', 'false') === 'true',
        underline: get(n, 'Underline', 'false') === 'true',
        wrapText: get(n, 'WrapText', 'false') === 'true',
        align: (get(n, 'Align', 'Left') as LabelElement['align']),
        showHri: get(n, 'ShowHri', 'true') === 'true',
        borderWidth: Number(get(n, 'BorderWidth', '0.4')) || 0.4,
      });
    }
    return {
      name: get(doc, 'Name', baseName),
      widthMm: Math.max(15, Number(get(doc, 'WidthMm', '50')) || 50),
      heightMm: Math.max(10, Number(get(doc, 'HeightMm', '30')) || 30),
      elements,
      rfid: {
        enabled: get(doc, 'Enabled', 'false') === 'true',
        payloadTemplate: get(doc, 'PayloadTemplate', '{{rfid_epc}}'),
        memoryBank: get(doc, 'MemoryBank', 'EPC') === 'USER' ? 'USER' : 'EPC',
        payloadEncoding: get(doc, 'PayloadEncoding', 'HEX') === 'ASCII' ? 'ASCII' : 'HEX',
        wordOffset: Number(get(doc, 'WordOffset', '0')) || 0,
        readWritePositionDots: Number(get(doc, 'ReadWritePositionDots', '0')) || 0,
        voidOnErrorLengthDots: Number(get(doc, 'VoidOnErrorLengthDots', '0')) || 0,
        retryCount: Number(get(doc, 'RetryCount', '3')) || 3,
        onErrorAction: (get(doc, 'OnErrorAction', 'None') as LabelTemplate['rfid']['onErrorAction']),
        accessPassword: get(doc, 'AccessPassword', ''),
        lockAfterWrite: get(doc, 'LockAfterWrite', 'false') === 'true',
      },
    };
  }

  if (trimmed.toUpperCase().includes('^XA')) {
    const dotsPerMm = (dpi > 0 ? dpi : 203) / 25.4;
    const pwMatch = trimmed.match(/\^PW(\d+)/i);
    const llMatch = trimmed.match(/\^LL(\d+)/i);
    const widthMm = pwMatch ? Math.max(15, Math.round((Number(pwMatch[1]) / dotsPerMm) * 10) / 10) : 50;
    const heightMm = llMatch ? Math.max(10, Math.round((Number(llMatch[1]) / dotsPerMm) * 10) / 10) : 30;
    const rfidMatch = trimmed.match(/\^RFW[^\^]*\^FD([^\^]*)\^FS/i);
    const elements: LabelElement[] = [];
    const fieldRe = /\^FO(\d+),(\d+)([\s\S]*?)\^FS/gi;
    let m: RegExpExecArray | null;
    let idx = 0;
    while ((m = fieldRe.exec(trimmed)) !== null) {
      const x = Math.round((Number(m[1]) / dotsPerMm) * 10) / 10;
      const y = Math.round((Number(m[2]) / dotsPerMm) * 10) / 10;
      const body = m[3];
      const gb = body.match(/\^GB(\d+),(\d+),(\d+)/i);
      if (gb) {
        const gw = Math.max(2, Math.round((Number(gb[1]) / dotsPerMm) * 10) / 10);
        const gh = Math.max(0.5, Math.round((Number(gb[2]) / dotsPerMm) * 10) / 10);
        const gt = Math.max(0.2, Math.round((Number(gb[3]) / dotsPerMm) * 10) / 10);
        const isLine = gh <= Math.max(1.5, gt * 1.5);
        elements.push({
          id: `zpl_${idx++}`,
          kind: isLine ? 'Line' : 'Rect',
          x,
          y,
          width: gw,
          height: isLine ? Math.max(1, gh) : Math.max(2, gh),
          text: '',
          fontFamily: 'Arial',
          fontSize: 8.5,
          bold: false,
          italic: false,
          underline: false,
          wrapText: false,
          align: 'Left',
          showHri: false,
          borderWidth: gt,
        });
        continue;
      }
      const fd = body.match(/\^FD([\s\S]*)/i);
      if (!fd) continue;
      const txt = fd[1].trim();
      const isBar = /\^B[C3]/i.test(body);
      const isQr = /\^BQ/i.test(body);
      const fontMatch = body.match(/\^A[0-9A-Z][NRI]?,(\d+)/i);
      const barMatch = body.match(/\^B[C3][NRI]?,(\d+)/i);
      const parsedFontPt = fontMatch ? Math.max(4, Math.min(72, Math.round((Number(fontMatch[1]) / dotsPerMm) * 2.835 * 2) / 2)) : 8.5;
      const parsedBarH = barMatch ? Math.max(4, Math.round((Number(barMatch[1]) / dotsPerMm) * 10) / 10) : 10;
      elements.push({
        id: `zpl_${idx++}`,
        kind: isBar ? 'Barcode' : isQr ? 'QrCode' : 'Text',
        x,
        y,
        width: isQr ? 16 : Math.max(12, widthMm - x - 2),
        height: isQr ? 16 : isBar ? parsedBarH : Math.max(4, parsedFontPt * 0.55),
        text: isQr && txt.length > 3 && txt[2] === ',' ? txt.slice(3) : txt,
        fontFamily: 'Arial',
        fontSize: parsedFontPt,
        bold: false,
        italic: false,
        underline: false,
        wrapText: false,
        align: 'Left',
        showHri: true,
        borderWidth: 0.4,
      });
    }
    return {
      name: baseName,
      widthMm,
      heightMm,
      elements,
      rfid: {
        enabled: Boolean(rfidMatch),
        payloadTemplate: rfidMatch?.[1]?.trim() || '{{rfid_epc}}',
        memoryBank: 'EPC',
        payloadEncoding: 'HEX',
        wordOffset: 0,
        readWritePositionDots: 0,
        voidOnErrorLengthDots: 0,
        retryCount: 3,
        onErrorAction: 'None',
        accessPassword: '',
        lockAfterWrite: false,
      },
    };
  }

  const parsed = JSON.parse(trimmed) as Record<string, unknown>;
  const rawEls = (parsed.elements ?? parsed.Elements) as Array<Record<string, unknown>> | undefined;
  if (!Array.isArray(rawEls)) {
    throw new Error('Tệp không đúng định dạng mẫu tem.');
  }
  const elements: LabelElement[] = rawEls.map((e, i) => ({
    id: String(e.id ?? e.Id ?? `el_${i}`),
    kind: String(e.kind ?? e.Kind ?? 'Text') as LabelElement['kind'],
    x: Number(e.x ?? e.X ?? 2) || 0,
    y: Number(e.y ?? e.Y ?? 2) || 0,
    width: Math.max(2, Number(e.width ?? e.Width ?? 20) || 20),
    height: Math.max(2, Number(e.height ?? e.Height ?? 6) || 6),
    text: String(e.text ?? e.Text ?? ''),
    fontFamily: String(e.fontFamily ?? e.FontFamily ?? 'Arial'),
    fontSize: Number(e.fontSize ?? e.FontSize ?? 8.5) || 8.5,
    bold: Boolean(e.bold ?? e.Bold),
    italic: Boolean(e.italic ?? e.Italic),
    underline: Boolean(e.underline ?? e.Underline),
    wrapText: Boolean(e.wrapText ?? e.WrapText),
    align: (String(e.align ?? e.Align ?? 'Left') as LabelElement['align']),
    showHri: e.showHri !== undefined ? Boolean(e.showHri) : e.ShowHri !== undefined ? Boolean(e.ShowHri) : true,
    borderWidth: Number(e.borderWidth ?? e.BorderWidth ?? 0.4) || 0.4,
    imageDataUrl: typeof e.imageDataUrl === 'string' ? e.imageDataUrl : undefined,
  }));
  const rf = (parsed.rfid ?? parsed.Rfid ?? {}) as Record<string, unknown>;
  return {
    name: String(parsed.name ?? parsed.Name ?? baseName).trim() || baseName,
    widthMm: Math.max(15, Number(parsed.widthMm ?? parsed.WidthMm ?? 50) || 50),
    heightMm: Math.max(10, Number(parsed.heightMm ?? parsed.HeightMm ?? 30) || 30),
    elements,
    rfid: {
      enabled: Boolean(rf.enabled ?? rf.Enabled),
      payloadTemplate: String(rf.payloadTemplate ?? rf.PayloadTemplate ?? '{{rfid_epc}}'),
      memoryBank: String(rf.memoryBank ?? rf.MemoryBank ?? 'EPC') === 'USER' ? 'USER' : 'EPC',
      payloadEncoding: String(rf.payloadEncoding ?? rf.PayloadEncoding ?? 'HEX') === 'ASCII' ? 'ASCII' : 'HEX',
      wordOffset: Number(rf.wordOffset ?? rf.WordOffset ?? 0) || 0,
      readWritePositionDots: Number(rf.readWritePositionDots ?? rf.ReadWritePositionDots ?? 0) || 0,
      voidOnErrorLengthDots: Number(rf.voidOnErrorLengthDots ?? rf.VoidOnErrorLengthDots ?? 0) || 0,
      retryCount: Number(rf.retryCount ?? rf.RetryCount ?? 3) || 3,
      onErrorAction: (String(rf.onErrorAction ?? rf.OnErrorAction ?? 'None') as LabelTemplate['rfid']['onErrorAction']),
      accessPassword: String(rf.accessPassword ?? rf.AccessPassword ?? ''),
      lockAfterWrite: Boolean(rf.lockAfterWrite ?? rf.LockAfterWrite),
    },
  };
}

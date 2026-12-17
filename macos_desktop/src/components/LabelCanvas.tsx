import { useEffect, useRef, useState } from 'react';
import QRCode from 'qrcode';
import { encodeCode128Bits, resolveTemplateSync } from '../services/labelEngine';
import type { LabelElement, LabelTemplate } from '../types';

interface LabelCanvasProps {
  template: LabelTemplate;
  record: Record<string, string>;
  recordIndex: number;
  interactive: boolean;
  selectedId: string | null;
  onSelect?: (id: string | null) => void;
  onChangeElement?: (updated: LabelElement) => void;
  onDeleteElement?: (id: string) => void;
}

type DragMode = 'move' | 'se' | 's' | 'e' | 'w';

function roundHalf(v: number): number {
  return Math.round(v * 2) / 2;
}

function BarcodePreview({ text, width, height, el, pxPerMm }: { text: string; width: number; height: number; el: LabelElement; pxPerMm: number }) {
  const [bits, setBits] = useState('');
  useEffect(() => {
    let alive = true;
    void encodeCode128Bits(text).then((b) => {
      if (alive) setBits(b);
    });
    return () => {
      alive = false;
    };
  }, [text]);

  if (!bits) return null;
  const fontPx = Math.max(5, (el.fontSize > 2 ? el.fontSize : 7) * ((pxPerMm * 25.4) / 72));
  const hriH = el.showHri ? Math.min(height * 0.35, fontPx * 1.35) : 0;
  const barH = Math.max(4, height - hriH);
  const modW = width / bits.length;

  const rects: Array<{ x: number; w: number }> = [];
  let i = 0;
  while (i < bits.length) {
    if (bits[i] !== '1') {
      i++;
      continue;
    }
    const start = i;
    while (i < bits.length && bits[i] === '1') i++;
    rects.push({ x: start * modW, w: Math.max(0.8, (i - start) * modW) });
  }

  return (
    <svg width={width} height={height} className="block overflow-hidden">
      {rects.map((r, idx) => (
        <rect key={idx} x={r.x} y={0} width={r.w} height={barH} fill="#000" />
      ))}
      {el.showHri && hriH > 2 && (
        <text
          x={width / 2}
          y={barH + hriH * 0.72}
          textAnchor="middle"
          fontSize={fontPx}
          fontFamily={el.fontFamily || 'Arial'}
          fontWeight={el.bold ? 'bold' : 'normal'}
          fontStyle={el.italic ? 'italic' : 'normal'}
          fill="#000"
        >
          {text}
        </text>
      )}
    </svg>
  );
}

function QrPreview({ text, width, height }: { text: string; width: number; height: number }) {
  const [src, setSrc] = useState('');
  useEffect(() => {
    let alive = true;
    if (!text) {
      setSrc('');
      return;
    }
    void QRCode.toDataURL(text, { margin: 0, width: Math.max(64, Math.round(Math.min(width, height) * 2)) })
      .then((url) => {
        if (alive) setSrc(url);
      })
      .catch(() => {
        if (alive) setSrc('');
      });
    return () => {
      alive = false;
    };
  }, [text, width, height]);

  if (!src) return null;
  const side = Math.min(width, height);
  return (
    <div className="w-full h-full flex items-center justify-center">
      <img src={src} alt="QR" style={{ width: side, height: side }} draggable={false} />
    </div>
  );
}

export function LabelCanvas({
  template,
  record,
  recordIndex,
  interactive,
  selectedId,
  onSelect,
  onChangeElement,
  onDeleteElement,
}: LabelCanvasProps) {
  const hostRef = useRef<HTMLDivElement>(null);
  const [boxSize, setBoxSize] = useState({ w: 600, h: 360 });
  const dragRef = useRef<{
    mode: DragMode;
    el: LabelElement;
    startX: number;
    startY: number;
  } | null>(null);

  useEffect(() => {
    const node = hostRef.current;
    if (!node) return;
    const ro = new ResizeObserver((entries) => {
      const r = entries[0]?.contentRect;
      if (r) setBoxSize({ w: r.width, h: r.height });
    });
    ro.observe(node);
    return () => ro.disconnect();
  }, []);

  const availW = Math.max(120, boxSize.w - 40);
  const availH = Math.max(100, boxSize.h - 48);
  const pxPerMm = Math.max(1.5, Math.min(14, Math.min(availW / Math.max(10, template.widthMm), availH / Math.max(10, template.heightMm))));
  const paperW = template.widthMm * pxPerMm;
  const paperH = template.heightMm * pxPerMm;

  function startDrag(e: React.PointerEvent, el: LabelElement, mode: DragMode) {
    if (!interactive) return;
    e.stopPropagation();
    hostRef.current?.focus();
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
    onSelect?.(el.id);
    dragRef.current = { mode, el: { ...el }, startX: e.clientX, startY: e.clientY };
  }

  function handlePointerMove(e: React.PointerEvent) {
    const d = dragRef.current;
    if (!d || !onChangeElement) return;
    const dxMm = (e.clientX - d.startX) / pxPerMm;
    const dyMm = (e.clientY - d.startY) / pxPerMm;
    const next = { ...d.el };

    if (d.mode === 'move') {
      next.x = Math.max(0, Math.min(Math.max(0, template.widthMm - next.width), roundHalf(d.el.x + dxMm)));
      next.y = Math.max(0, Math.min(Math.max(0, template.heightMm - next.height), roundHalf(d.el.y + dyMm)));
    } else if (d.mode === 'se') {
      next.width = Math.max(3, Math.min(template.widthMm - next.x, roundHalf(d.el.width + dxMm)));
      next.height = Math.max(2, Math.min(template.heightMm - next.y, roundHalf(d.el.height + dyMm)));
    } else if (d.mode === 's') {
      next.height = Math.max(2, Math.min(template.heightMm - next.y, roundHalf(d.el.height + dyMm)));
    } else if (d.mode === 'e') {
      next.width = Math.max(3, Math.min(template.widthMm - next.x, roundHalf(d.el.width + dxMm)));
    } else if (d.mode === 'w') {
      const rightEdge = Math.min(template.widthMm, d.el.x + d.el.width);
      const nx = Math.max(0, Math.min(rightEdge - 3, roundHalf(d.el.x + dxMm)));
      next.x = nx;
      next.width = Math.max(3, roundHalf(rightEdge - nx));
    }
    onChangeElement(next);
  }

  function handlePointerUp() {
    dragRef.current = null;
  }

  function handleKeyDown(e: React.KeyboardEvent) {
    if (!interactive || !selectedId) return;
    const el = template.elements.find((item) => item.id === selectedId);
    if (!el) return;
    const step = e.shiftKey ? 2 : 0.5;
    if (e.key === 'ArrowLeft') {
      e.preventDefault();
      onChangeElement?.({ ...el, x: Math.max(0, roundHalf(el.x - step)) });
    } else if (e.key === 'ArrowRight') {
      e.preventDefault();
      onChangeElement?.({ ...el, x: Math.min(Math.max(0, template.widthMm - el.width), roundHalf(el.x + step)) });
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      onChangeElement?.({ ...el, y: Math.max(0, roundHalf(el.y - step)) });
    } else if (e.key === 'ArrowDown') {
      e.preventDefault();
      onChangeElement?.({ ...el, y: Math.min(Math.max(0, template.heightMm - el.height), roundHalf(el.y + step)) });
    } else if (e.key === 'Delete' || e.key === 'Backspace') {
      e.preventDefault();
      onDeleteElement?.(el.id);
    }
  }

  return (
    <div
      ref={hostRef}
      tabIndex={interactive ? 0 : -1}
      onKeyDown={handleKeyDown}
      onPointerMove={handlePointerMove}
      onPointerUp={handlePointerUp}
      onPointerDown={() => interactive && onSelect?.(null)}
      className="w-full h-full bg-[#F1F5F9] rounded-xl flex flex-col items-center justify-center relative overflow-hidden outline-none"
    >
      <div
        className="relative bg-white border border-[#94A3B8] overflow-hidden"
        style={{
          width: paperW,
          height: paperH,
          backgroundImage:
            'linear-gradient(to right, #ECF0F5 1px, transparent 1px), linear-gradient(to bottom, #ECF0F5 1px, transparent 1px)',
          backgroundSize: `${5 * pxPerMm}px ${5 * pxPerMm}px`,
        }}
      >
        {template.elements.map((el) => {
          const left = el.x * pxPerMm;
          const top = el.y * pxPerMm;
          const w = Math.max(4, el.width * pxPerMm);
          const h = Math.max(4, el.height * pxPerMm);
          const isSel = interactive && el.id === selectedId;
          const resolved = resolveTemplateSync(el.text, record, recordIndex) || el.text;
          const fontPx = Math.max(5, (el.fontSize > 2 ? el.fontSize : 8.5) * ((pxPerMm * 25.4) / 72));
          const visR = Math.min(w, paperW - left - 5);
          const visB = Math.min(h, paperH - top - 5);

          return (
            <div
              key={el.id}
              onPointerDown={(e) => startDrag(e, el, 'move')}
              style={{
                position: 'absolute',
                left,
                top,
                width: w,
                height: h,
                cursor: interactive ? 'move' : 'default',
              }}
              className={
                isSel
                  ? 'outline-[1.5px] outline-dashed outline-[#2563EB]'
                  : interactive
                    ? 'outline-[1px] outline-dashed outline-[#64748B]/30'
                    : ''
              }
            >
              {el.kind === 'Text' && (
                <div
                  className="w-full h-full flex items-center overflow-hidden"
                  style={{
                    fontFamily: el.fontFamily || 'Arial',
                    fontSize: fontPx,
                    fontWeight: el.bold ? 700 : 400,
                    fontStyle: el.italic ? 'italic' : 'normal',
                    textDecoration: el.underline ? 'underline' : 'none',
                    whiteSpace: el.wrapText ? 'normal' : 'nowrap',
                    justifyContent:
                      el.align === 'Center' ? 'center' : el.align === 'Right' ? 'flex-end' : 'flex-start',
                    textAlign: el.align === 'Center' ? 'center' : el.align === 'Right' ? 'right' : 'left',
                    color: '#000',
                    lineHeight: 1.15,
                  }}
                >
                  {resolved}
                </div>
              )}

              {el.kind === 'Barcode' && (
                <BarcodePreview text={resolved} width={w} height={h} el={el} pxPerMm={pxPerMm} />
              )}

              {el.kind === 'QrCode' && <QrPreview text={resolved} width={w} height={h} />}

              {el.kind === 'Image' &&
                (el.imageDataUrl ? (
                  <img src={el.imageDataUrl} alt="" className="w-full h-full object-contain" draggable={false} />
                ) : (
                  <div className="w-full h-full border border-dashed border-[#94A3B8] text-[10px] text-[#64748B] flex items-center justify-center">
                    Logo
                  </div>
                ))}

              {el.kind === 'Rect' && (
                <div
                  className="w-full h-full"
                  style={{ border: `${Math.max(1, (el.borderWidth || 0.4) * pxPerMm)}px solid #000` }}
                />
              )}

              {el.kind === 'Line' && (
                <div className="w-full h-full flex items-center">
                  <div
                    className="w-full bg-black"
                    style={{ height: Math.max(1, (el.borderWidth || 0.4) * pxPerMm) }}
                  />
                </div>
              )}

              {isSel && (
                <>
                  <div
                    onPointerDown={(e) => startDrag(e, el, 'se')}
                    style={{ left: visR - 4, top: visB - 4 }}
                    className="absolute w-2.5 h-2.5 bg-[#2563EB] border border-white cursor-nwse-resize"
                  />
                  <div
                    onPointerDown={(e) => startDrag(e, el, 's')}
                    style={{ left: Math.max(4, visR / 2) - 4, top: visB - 4 }}
                    className="absolute w-2.5 h-2.5 bg-[#2563EB] border border-white cursor-ns-resize"
                  />
                  <div
                    onPointerDown={(e) => startDrag(e, el, 'e')}
                    style={{ left: visR - 4, top: Math.max(4, visB / 2) - 4 }}
                    className="absolute w-2.5 h-2.5 bg-[#2563EB] border border-white cursor-ew-resize"
                  />
                  <div
                    onPointerDown={(e) => startDrag(e, el, 'w')}
                    style={{ left: -4, top: Math.max(4, visB / 2) - 4 }}
                    className="absolute w-2.5 h-2.5 bg-[#2563EB] border border-white cursor-ew-resize"
                  />
                </>
              )}
            </div>
          );
        })}
      </div>

      <div className="mt-2 text-[11px] text-[#64748B]">
        Vector 60 FPS · {template.widthMm} × {template.heightMm} mm
        {template.rfid.enabled ? ` · RFID: ${template.rfid.memoryBank} (${template.rfid.payloadEncoding})` : ''}
      </div>
    </div>
  );
}

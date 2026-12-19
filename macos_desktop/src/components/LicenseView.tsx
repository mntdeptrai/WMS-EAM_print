import { Check, Copy, ShieldCheck } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import {
  activateByMachineOnline,
  activateOnline,
  getMachineId,
  waitForMachineActivationOnline,
} from '../services/license';

interface LicenseViewProps {
  reason: string;
  onActivated: () => void;
}

export function LicenseView({ reason, onActivated }: LicenseViewProps) {
  const [machineId, setMachineId] = useState('Đang tạo mã thiết bị...');
  const [copied, setCopied] = useState(false);
  const [licenseKey, setLicenseKey] = useState('');
  const [busy, setBusy] = useState(false);
  const [statusMsg, setStatusMsg] = useState('Đang chờ cấp quyền...');
  const [statusIsError, setStatusIsError] = useState(false);

  const activatedRef = useRef(false);
  const lastAutoKeyRef = useRef('');

  useEffect(() => {
    let alive = true;
    void getMachineId().then((id) => {
      if (alive) setMachineId(id);
    });

    async function pollLoop() {
      while (alive && !activatedRef.current) {
        const res = await waitForMachineActivationOnline(10000);
        if (!alive || activatedRef.current) break;
        if (res.ok) {
          activatedRef.current = true;
          onActivated();
          break;
        }
        if (!res.pending) {
          await new Promise((r) => window.setTimeout(r, 4000));
        }
      }
    }

    void pollLoop();
    return () => {
      alive = false;
    };
  }, [onActivated]);

  async function doActivate(overrideKey?: string) {
    if (busy || activatedRef.current) return;
    const keyVal = (overrideKey ?? licenseKey).trim();
    setBusy(true);
    setStatusIsError(false);
    setStatusMsg('Đang kiểm tra bản quyền trực tuyến...');
    try {
      const res = keyVal
        ? await activateOnline(keyVal)
        : await activateByMachineOnline();
      if (res.ok) {
        activatedRef.current = true;
        onActivated();
      } else {
        setStatusIsError(true);
        setStatusMsg(res.message);
      }
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    const trimmed = licenseKey.trim();
    if (!trimmed) {
      lastAutoKeyRef.current = '';
      return;
    }
    if (trimmed.length < 12 || trimmed.toUpperCase() === lastAutoKeyRef.current) {
      return;
    }
    const timer = window.setTimeout(() => {
      lastAutoKeyRef.current = trimmed.toUpperCase();
      void doActivate(trimmed);
    }, 650);
    return () => window.clearTimeout(timer);
  }, [licenseKey]);

  function handleCopy() {
    if (!machineId || machineId.startsWith('Đang')) return;
    void navigator.clipboard?.writeText(machineId);
    setCopied(true);
    window.setTimeout(() => setCopied(false), 2000);
  }

  return (
    <div className="h-full w-full flex items-center justify-center bg-[#F6F4EE] p-6">
      <form
        onSubmit={(e) => {
          e.preventDefault();
          void doActivate();
        }}
        className="w-full max-w-[480px] wms-card p-8 space-y-5"
      >
        <div className="flex items-center gap-3.5">
          <div className="w-[54px] h-[54px] shrink-0 rounded-[13px] border border-[#E5E2D9] bg-white p-[3px] flex items-center justify-center overflow-hidden">
            <img
              src="/logo.png"
              alt="WMS & EAM"
              className="w-full h-full object-contain rounded-[10px]"
            />
          </div>
          <div>
            <div className="text-[12px] font-semibold text-[#C2410C]">WMS & EAM</div>
            <h1 className="text-[20px] font-bold text-[#161B26] leading-tight mt-0.5">
              Kích hoạt bản quyền
            </h1>
          </div>
        </div>

        <p className="text-[13px] text-[#444D5E] leading-relaxed">
          Kích hoạt trực tuyến bằng mã thiết bị hoặc nhập License Key để sử dụng phần mềm.
        </p>

        {reason && (
          <div className="text-[12.5px] text-[#A64907] bg-[#FDF0DD] border border-[#F3D4A3] rounded-[9px] px-3.5 py-2.5">
            {reason}
          </div>
        )}

        <div className="space-y-3.5">
          <div>
            <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">
              Mã thiết bị
            </label>
            <div className="flex gap-2">
              <input
                type="text"
                readOnly
                value={machineId}
                className="wms-input flex-1 font-mono font-semibold text-[#161B26] bg-[#FAF9F5]"
              />
              <button
                type="button"
                onClick={handleCopy}
                className="wms-btn-secondary shrink-0 px-3"
              >
                {copied ? <Check className="w-4 h-4 text-[#15803D]" /> : <Copy className="w-4 h-4" />}
                <span>{copied ? 'Đã chép' : 'Sao chép'}</span>
              </button>
            </div>
          </div>

          <div>
            <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">
              License Key (tùy chọn)
            </label>
            <input
              type="text"
              autoFocus
              disabled={busy}
              value={licenseKey}
              onChange={(e) => setLicenseKey(e.target.value.toUpperCase())}
              placeholder="Nhập key nếu có"
              className="wms-input w-full font-mono uppercase"
            />
          </div>

          {statusMsg && (
            <div
              className={`text-[12.5px] font-medium flex items-center gap-1.5 ${
                statusIsError ? 'text-[#B91C1C]' : 'text-[#2563EB]'
              }`}
            >
              <ShieldCheck className="w-4 h-4 shrink-0" />
              <span>{statusMsg}</span>
            </div>
          )}
        </div>

        <button
          type="submit"
          disabled={busy}
          className="wms-btn-primary w-full h-[44px] text-[14px]"
        >
          <Check className="w-4 h-4" />
          <span>{busy ? 'Đang kiểm tra...' : 'Kích hoạt online'}</span>
        </button>
      </form>
    </div>
  );
}

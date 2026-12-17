import { SlidersHorizontal } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { api, loadAppConfig, saveAppConfig } from '../services/api';
import type { AccountInfo } from '../types';

interface LoginViewProps {
  onSuccess: (acc: AccountInfo) => void;
}

export function LoginView({ onSuccess }: LoginViewProps) {
  const [setupMode, setSetupMode] = useState(false);
  const [checkingServer, setCheckingServer] = useState(true);
  const [username, setUsername] = useState('');
  const [fullName, setFullName] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [apiUrl, setApiUrl] = useState(() => loadAppConfig().apiUrl);
  const [showServer, setShowServer] = useState(false);
  const [testingServer, setTestingServer] = useState(false);
  const [serverMsg, setServerMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');

  const fullNameRef = useRef<HTMLInputElement | null>(null);
  const passwordRef = useRef<HTMLInputElement | null>(null);
  const confirmRef = useRef<HTMLInputElement | null>(null);

  async function checkHasAnyAccount(targetUrl?: string) {
    setCheckingServer(true);
    try {
      const hasAny = await api.hasAnyAccount(targetUrl);
      setSetupMode(!hasAny);
    } catch {
      setSetupMode(false);
    } finally {
      setCheckingServer(false);
    }
  }

  useEffect(() => {
    void checkHasAnyAccount();
  }, []);

  async function handleTestServer() {
    const clean = apiUrl.trim();
    if (!clean) {
      setServerMsg({ ok: false, text: 'Vui lòng nhập địa chỉ máy chủ API.' });
      return;
    }
    setTestingServer(true);
    setServerMsg(null);
    try {
      await api.ping(clean);
      const cfg = loadAppConfig();
      saveAppConfig({ ...cfg, apiUrl: clean });
      setServerMsg({ ok: true, text: 'Kết nối máy chủ thành công.' });
      await checkHasAnyAccount(clean);
    } catch (err) {
      setServerMsg({
        ok: false,
        text: err instanceof Error ? err.message : 'Không thể kết nối máy chủ.',
      });
    } finally {
      setTestingServer(false);
    }
  }

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    const u = username.trim();
    if (setupMode) {
      if (u.length < 3 || /\s/.test(u)) {
        setError('Tên đăng nhập tối thiểu 3 ký tự và không có khoảng trắng.');
        return;
      }
      if (!fullName.trim()) {
        setError('Vui lòng nhập họ và tên.');
        return;
      }
      if (password.length < 4) {
        setError('Mật khẩu tối thiểu 4 ký tự.');
        return;
      }
      if (password !== confirmPassword) {
        setError('Mật khẩu xác nhận không khớp.');
        return;
      }
    } else if (!u || !password) {
      setError('Vui lòng nhập tên đăng nhập và mật khẩu.');
      return;
    }

    setError('');
    setLoading(true);
    try {
      const cfg = loadAppConfig();
      saveAppConfig({ ...cfg, apiUrl: apiUrl.trim() || cfg.apiUrl });
      const acc = setupMode
        ? await api.setupAdmin(u, fullName.trim(), password)
        : await api.login(u, password);
      onSuccess(acc);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Đăng nhập thất bại.');
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="h-full w-full flex items-center justify-center bg-[#F6F4EE] p-6">
      <form
        onSubmit={handleSubmit}
        className="w-full max-w-[440px] bg-white border border-[#E5E2D9] rounded-[12px] p-8 space-y-5"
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
              {setupMode ? 'Thiết lập Quản trị viên đầu tiên' : 'Đăng nhập hệ thống'}
            </h1>
          </div>
        </div>

        <p className="text-[13px] text-[#444D5E] leading-relaxed">
          {setupMode
            ? 'Chưa có tài khoản nào trong hệ thống. Tạo tài khoản Admin để bắt đầu theo dõi doanh số.'
            : 'Đăng nhập tài khoản nhân viên để tự động ghi nhận doanh thu và hóa đơn.'}
        </p>

        <div>
          <button
            type="button"
            onClick={() => setShowServer((v) => !v)}
            className="wms-btn-secondary w-full justify-center text-[12.5px]"
          >
            <SlidersHorizontal className="w-4 h-4" />
            <span>Cài đặt máy chủ dữ liệu</span>
          </button>

          {showServer && (
            <div className="mt-2.5 p-3 rounded-[9px] bg-[#FAF9F5] border border-[#E5E2D9] space-y-2">
              <label className="block text-[12px] font-medium text-[#444D5E]">
                Địa chỉ API Base URL
              </label>
              <div className="flex gap-2">
                <input
                  type="text"
                  value={apiUrl}
                  onChange={(e) => setApiUrl(e.target.value)}
                  className="wms-input flex-1 text-[12.5px]"
                  placeholder="http://221.132.21.178:8088/api/v1"
                />
                <button
                  type="button"
                  onClick={handleTestServer}
                  disabled={testingServer}
                  className="wms-btn-secondary text-[12px] px-3 shrink-0"
                >
                  {testingServer ? 'Đang thử...' : 'Kiểm tra kết nối'}
                </button>
              </div>
              {serverMsg && (
                <div
                  className={`text-[12px] font-medium ${
                    serverMsg.ok ? 'text-[#15803D]' : 'text-[#B91C1C]'
                  }`}
                >
                  {serverMsg.text}
                </div>
              )}
            </div>
          )}
        </div>

        <div className="space-y-3">
          <div>
            <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">
              Tên đăng nhập *
            </label>
            <input
              type="text"
              autoFocus
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  e.preventDefault();
                  if (setupMode) fullNameRef.current?.focus();
                  else passwordRef.current?.focus();
                }
              }}
              className="wms-input w-full"
              placeholder="Ví dụ: admin, nhanvien01..."
            />
          </div>

          {setupMode && (
            <div>
              <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">
                Họ và tên *
              </label>
              <input
                ref={fullNameRef}
                type="text"
                value={fullName}
                onChange={(e) => setFullName(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter') {
                    e.preventDefault();
                    passwordRef.current?.focus();
                  }
                }}
                className="wms-input w-full"
                placeholder="Nguyễn Văn A"
              />
            </div>
          )}

          <div>
            <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">
              Mật khẩu *
            </label>
            <input
              ref={passwordRef}
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter' && setupMode) {
                  e.preventDefault();
                  confirmRef.current?.focus();
                }
              }}
              className="wms-input w-full"
              placeholder="Nhập mật khẩu"
            />
          </div>

          {setupMode && (
            <div>
              <label className="block text-[12.5px] font-semibold text-[#444D5E] mb-1">
                Xác nhận mật khẩu *
              </label>
              <input
                ref={confirmRef}
                type="password"
                value={confirmPassword}
                onChange={(e) => setConfirmPassword(e.target.value)}
                className="wms-input w-full"
                placeholder="Nhập lại mật khẩu"
              />
            </div>
          )}
        </div>

        {error && (
          <div className="text-[12.5px] text-[#B91C1C] bg-[#FCE9E9] border border-[#F7CACA] rounded-[9px] px-3 py-2">
            {error}
          </div>
        )}

        <button
          type="submit"
          disabled={loading || checkingServer}
          className="wms-btn-primary w-full h-[44px] text-[14px]"
        >
          {loading
            ? 'Đang xử lý...'
            : setupMode
              ? 'Tạo & Bắt đầu'
              : 'Đăng nhập'}
        </button>
      </form>
    </div>
  );
}

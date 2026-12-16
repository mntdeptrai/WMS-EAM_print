import { useState } from 'react';
import { api, loadAppConfig, saveAppConfig } from '../services/api';
import type { AccountInfo } from '../types';

interface LoginViewProps {
  onSuccess: (acc: AccountInfo) => void;
}

export function LoginView({ onSuccess }: LoginViewProps) {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [apiUrl, setApiUrl] = useState(() => loadAppConfig().apiUrl);
  const [showServer, setShowServer] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!username.trim() || !password) {
      setError('Vui lòng nhập tên đăng nhập và mật khẩu.');
      return;
    }
    setError('');
    setLoading(true);
    try {
      const cfg = loadAppConfig();
      saveAppConfig({ ...cfg, apiUrl: apiUrl.trim() || cfg.apiUrl });
      const acc = await api.login(username.trim(), password);
      onSuccess(acc);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Đăng nhập thất bại.');
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="h-full w-full flex items-center justify-center bg-[#F6F5F1] p-6">
      <form
        onSubmit={handleSubmit}
        className="w-full max-w-[420px] bg-white border border-[#E6E4DD] rounded-2xl p-8 space-y-5"
      >
        <div>
          <div className="text-xs font-semibold uppercase tracking-wider text-[#B45309]">
            WMS & EAM · macOS
          </div>
          <h1 className="text-2xl font-bold text-[#111827] mt-1">Đăng nhập hệ thống</h1>
          <p className="text-sm text-[#6B7280] mt-1">
            Kết nối trực tiếp máy chủ kho hàng và in tem RFID.
          </p>
        </div>

        <div className="space-y-3">
          <div>
            <label className="block text-xs font-medium text-[#4B5563] mb-1">
              Tên đăng nhập *
            </label>
            <input
              type="text"
              autoFocus
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              className="w-full px-3.5 py-2.5 text-sm rounded-xl border border-[#D1D5DB] focus:outline-none focus:border-[#2563EB]"
              placeholder="admin"
            />
          </div>

          <div>
            <label className="block text-xs font-medium text-[#4B5563] mb-1">
              Mật khẩu *
            </label>
            <input
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              className="w-full px-3.5 py-2.5 text-sm rounded-xl border border-[#D1D5DB] focus:outline-none focus:border-[#2563EB]"
              placeholder="••••"
            />
          </div>

          <div>
            <button
              type="button"
              onClick={() => setShowServer((v) => !v)}
              className="text-xs font-medium text-[#2563EB] hover:underline cursor-pointer"
            >
              {showServer ? 'Ẩn cấu hình máy chủ' : 'Cấu hình địa chỉ máy chủ API'}
            </button>
            {showServer && (
              <input
                type="text"
                value={apiUrl}
                onChange={(e) => setApiUrl(e.target.value)}
                className="mt-2 w-full px-3 py-2 text-xs rounded-xl border border-[#D1D5DB] focus:outline-none focus:border-[#2563EB]"
                placeholder="http://221.132.21.178:8088/api/v1"
              />
            )}
          </div>
        </div>

        {error && (
          <div className="text-xs text-[#B91C1C] bg-[#FEF2F2] border border-[#FECACA] rounded-xl px-3 py-2">
            {error}
          </div>
        )}

        <button
          type="submit"
          disabled={loading}
          className="w-full py-2.5 rounded-xl bg-[#2563EB] hover:bg-[#1D4ED8] text-white text-sm font-semibold transition-colors disabled:opacity-60 cursor-pointer"
        >
          {loading ? 'Đang đăng nhập...' : 'Đăng nhập'}
        </button>
      </form>
    </div>
  );
}

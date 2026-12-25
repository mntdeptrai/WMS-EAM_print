import { useCallback, useEffect, useState } from 'react';
import { LicenseView } from './components/LicenseView';
import { LoginView } from './components/LoginView';
import { Sidebar } from './components/Sidebar';
import { CatalogPage } from './pages/CatalogPage';
import {
  AccountsPage,
  ConfigPage,
  CouponsPage,
  CustomersPage,
  InventoryReportPage,
  SalesReportPage,
} from './pages/ManagementPages';
import { PosPage } from './pages/PosPage';
import { PrintPage } from './pages/PrintPage';
import { InboundPage, OutboundPage, StocktakePage } from './pages/WarehousePages';
import { loadAppConfig } from './services/api';
import { reverifyOnline, validateLicenseOnStartup } from './services/license';
import { applyRfidConfig, stopRfid } from './services/rfid';
import { checkMacosUpdate, type AppUpdateInfo } from './services/updater';
import type { AccountInfo, NavTab } from './types';

interface ToastState {
  msg: string;
  isError: boolean;
}

export function App() {
  const [licenseState, setLicenseState] = useState<'checking' | 'valid' | 'invalid'>('checking');
  const [licenseReason, setLicenseReason] = useState('');
  const [account, setAccount] = useState<AccountInfo | null>(null);
  const [activeTab, setActiveTab] = useState<NavTab>('pos');
  const [toast, setToast] = useState<ToastState | null>(null);
  const [updateInfo, setUpdateInfo] = useState<AppUpdateInfo | null>(null);

  const notify = useCallback((msg: string, isError = false) => {
    setToast({ msg, isError });
    window.setTimeout(() => {
      setToast((cur) => (cur?.msg === msg ? null : cur));
    }, 3500);
  }, []);

  useEffect(() => {
    let alive = true;
    void validateLicenseOnStartup().then((res) => {
      if (!alive) return;
      if (res.ok) {
        setLicenseState('valid');
        setLicenseReason('');
      } else {
        setLicenseState('invalid');
        setLicenseReason(res.reason);
      }
    });
    void checkMacosUpdate().then((info) => {
      if (alive && info) setUpdateInfo(info);
    });
    return () => {
      alive = false;
    };
  }, []);

  useEffect(() => {
    if (licenseState !== 'valid') return;
    const timer = window.setInterval(() => {
      void reverifyOnline().then((res) => {
        if (!res.ok && res.revoked) {
          setAccount(null);
          setActiveTab('pos');
          setLicenseReason(res.message);
          setLicenseState('invalid');
        }
      });
    }, 15 * 60 * 1000);
    return () => {
      window.clearInterval(timer);
    };
  }, [licenseState]);

  useEffect(() => {
    if (!account) return;
    void applyRfidConfig(loadAppConfig());
    return () => {
      void stopRfid();
    };
  }, [account]);

  if (licenseState === 'checking') {
    return (
      <div className="h-screen w-screen flex items-center justify-center bg-[#F6F4EE] text-[#444D5E] text-[14px]">
        Đang kiểm tra bản quyền ứng dụng...
      </div>
    );
  }

  if (licenseState === 'invalid') {
    return (
      <LicenseView
        reason={licenseReason}
        onActivated={() => {
          setLicenseState('valid');
          setLicenseReason('');
        }}
      />
    );
  }

  if (!account) {
    return <LoginView onSuccess={(acc) => setAccount(acc)} />;
  }

  return (
    <div className="h-screen w-screen flex overflow-hidden bg-[#F6F4EE] text-[#161B26]">
      <Sidebar
        active={activeTab}
        account={account}
        onSelect={setActiveTab}
        onLogout={() => {
          setAccount(null);
          setActiveTab('pos');
        }}
      />

      <main className="flex-1 min-w-0 h-full px-9 pt-[30px] pb-7 overflow-hidden relative">
        {activeTab === 'pos' && <PosPage account={account} onNotify={notify} />}
        {activeTab === 'catalog' && <CatalogPage onNotify={notify} />}
        {activeTab === 'inbound' && <InboundPage onNotify={notify} />}
        {activeTab === 'outbound' && <OutboundPage onNotify={notify} />}
        {activeTab === 'stocktake' && <StocktakePage onNotify={notify} />}
        {activeTab === 'print' && <PrintPage onNotify={notify} />}
        {activeTab === 'customers' && <CustomersPage onNotify={notify} />}
        {activeTab === 'coupons' && <CouponsPage onNotify={notify} />}
        {activeTab === 'accounts' && <AccountsPage currentAccount={account} onNotify={notify} />}
        {activeTab === 'reports' && <InventoryReportPage onNotify={notify} />}
        {activeTab === 'sales_reports' && <SalesReportPage onNotify={notify} />}
        {activeTab === 'config' && (
          <ConfigPage
            onNotify={notify}
            onLicenseCleared={(reason) => {
              setAccount(null);
              setActiveTab('pos');
              setLicenseReason(reason);
              setLicenseState('invalid');
            }}
          />
        )}

        {updateInfo && (
          <div className="fixed bottom-6 left-6 z-50 flex items-center gap-3 px-4 py-2.5 rounded-[12px] bg-[#1D4ED8] text-white text-[13px] shadow-lg">
            <span>
              Có bản cập nhật mới <strong>{updateInfo.tagName}</strong> (hiện tại v{updateInfo.currentVersion})
            </span>
            <a
              href={updateInfo.downloadUrl}
              target="_blank"
              rel="noreferrer"
              className="px-2.5 py-1 rounded-[8px] bg-white text-[#1D4ED8] font-semibold hover:bg-blue-50"
            >
              Tải & Cập nhật
            </a>
            <button
              type="button"
              onClick={() => setUpdateInfo(null)}
              className="text-white/80 hover:text-white px-1"
            >
              ✕
            </button>
          </div>
        )}

        {toast && (
          <div
            className={`fixed bottom-6 right-6 z-50 px-4 py-2.5 rounded-[12px] text-[13px] font-medium text-white shadow-lg ${
              toast.isError ? 'bg-[#B91C1C]' : 'bg-[#161B26]'
            }`}
          >
            {toast.msg}
          </div>
        )}
      </main>
    </div>
  );
}

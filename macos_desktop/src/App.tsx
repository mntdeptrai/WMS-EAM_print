import { useCallback, useEffect, useState } from 'react';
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
import { applyRfidConfig, stopRfid } from './services/rfid';
import type { AccountInfo, NavTab } from './types';

interface ToastState {
  msg: string;
  isError: boolean;
}

export function App() {
  const [account, setAccount] = useState<AccountInfo | null>(null);
  const [activeTab, setActiveTab] = useState<NavTab>('pos');
  const [toast, setToast] = useState<ToastState | null>(null);

  const notify = useCallback((msg: string, isError = false) => {
    setToast({ msg, isError });
    window.setTimeout(() => {
      setToast((cur) => (cur?.msg === msg ? null : cur));
    }, 3500);
  }, []);

  useEffect(() => {
    if (!account) return;
    void applyRfidConfig(loadAppConfig());
    return () => {
      void stopRfid();
    };
  }, [account]);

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
        {activeTab === 'config' && <ConfigPage onNotify={notify} />}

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

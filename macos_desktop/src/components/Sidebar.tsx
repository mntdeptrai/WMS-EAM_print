import {
  ArrowDownToLine,
  ArrowUpFromLine,
  BarChart3,
  ClipboardCheck,
  Package,
  Printer,
  Settings,
  ShoppingBag,
  Tag,
  TrendingUp,
  UserCheck,
  Users,
} from 'lucide-react';
import type { AccountInfo, NavTab } from '../types';

interface SidebarProps {
  active: NavTab;
  account: AccountInfo;
  onSelect: (tab: NavTab) => void;
  onLogout: () => void;
}

const NAV_ITEMS: Array<{ id: NavTab; label: string; icon: typeof ShoppingBag; adminOnly?: boolean }> = [
  { id: 'pos', label: 'Bán hàng', icon: ShoppingBag },
  { id: 'catalog', label: 'Danh mục sản phẩm', icon: Package },
  { id: 'inbound', label: 'Nhập kho', icon: ArrowDownToLine },
  { id: 'outbound', label: 'Xuất điều chuyển', icon: ArrowUpFromLine },
  { id: 'stocktake', label: 'Phiếu kiểm kê', icon: ClipboardCheck },
  { id: 'print', label: 'In tem', icon: Printer },
  { id: 'customers', label: 'Khách hàng', icon: Users },
  { id: 'coupons', label: 'Coupon', icon: Tag },
  { id: 'accounts', label: 'Tài khoản', icon: UserCheck, adminOnly: true },
  { id: 'reports', label: 'Báo cáo tồn kho', icon: BarChart3, adminOnly: true },
  { id: 'sales_reports', label: 'Báo cáo doanh số', icon: TrendingUp, adminOnly: true },
];

export function Sidebar({ active, account, onSelect, onLogout }: SidebarProps) {
  const isAdmin =
    !account.role ||
    account.role.toLowerCase().includes('admin') ||
    account.role.toLowerCase().includes('quản trị');

  return (
    <aside className="w-[248px] shrink-0 bg-white border-r border-[#E6E4DD] flex flex-col justify-between h-full">
      <div className="p-4">
        <div className="flex items-center gap-3 px-2 py-2 mb-4">
          <div className="w-9 h-9 rounded-xl bg-[#1D4ED8]/10 text-[#1D4ED8] flex items-center justify-center font-bold text-sm">
            W
          </div>
          <div>
            <div className="text-[15px] font-semibold text-[#111827] leading-tight">Kho hàng</div>
            <div className="text-[11px] font-semibold tracking-wider text-[#B45309] uppercase">
              WMS & EAM · macOS
            </div>
          </div>
        </div>

        <nav className="space-y-1">
          {NAV_ITEMS.filter((item) => !item.adminOnly || isAdmin).map((item) => {
            const Icon = item.icon;
            const isActive = active === item.id;
            return (
              <button
                key={item.id}
                type="button"
                onClick={() => onSelect(item.id)}
                className={`w-full flex items-center gap-3 px-3 py-2.5 rounded-xl text-[13.5px] font-medium transition-colors cursor-pointer ${
                  isActive
                    ? 'bg-[#111827] text-white'
                    : 'text-[#374151] hover:bg-[#F3F2EE] hover:text-[#111827]'
                }`}
              >
                <Icon className="w-4 h-4 shrink-0" />
                <span className="truncate">{item.label}</span>
              </button>
            );
          })}
        </nav>
      </div>

      <div className="p-4 border-t border-[#ECEAE3] space-y-2">
        <div className="flex items-center justify-between gap-2 px-2 py-1.5">
          <div className="min-w-0">
            <div className="text-[13px] font-semibold text-[#111827] truncate">
              {account.full_name || account.username}
            </div>
            <div className="text-[11px] text-[#6B7280] truncate">{account.role || 'Nhân viên'}</div>
          </div>
          <button
            type="button"
            onClick={onLogout}
            className="px-2.5 py-1 text-[12px] font-medium rounded-lg border border-[#E5E7EB] text-[#374151] hover:bg-[#F3F4F6] cursor-pointer shrink-0"
          >
            Đăng xuất
          </button>
        </div>

        {isAdmin && (
          <button
            type="button"
            onClick={() => onSelect('config')}
            className={`w-full flex items-center gap-3 px-3 py-2 rounded-xl text-[13px] font-medium transition-colors cursor-pointer ${
              active === 'config'
                ? 'bg-[#111827] text-white'
                : 'text-[#4B5563] hover:bg-[#F3F2EE]'
            }`}
          >
            <Settings className="w-4 h-4" />
            <span>Cấu hình</span>
          </button>
        )}
      </div>
    </aside>
  );
}

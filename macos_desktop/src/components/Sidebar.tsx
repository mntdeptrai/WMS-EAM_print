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
  brandSubtitle: string;
  hasPos: boolean;
  hasPrint: boolean;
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

export function Sidebar({ active, account, brandSubtitle, hasPos, hasPrint, onSelect, onLogout }: SidebarProps) {
  const roleUpper = (account.role || '').toUpperCase();
  const isAdmin = !roleUpper || roleUpper === 'ADMIN' || roleUpper.includes('QUẢN TRỊ');
  const roleLabel = isAdmin ? 'Quản trị viên (Admin)' : (hasPos ? 'Nhân viên bán hàng' : 'Nhân viên kho');

  const visibleItems = NAV_ITEMS.filter((item) => {
    if (item.adminOnly && !isAdmin) return false;
    if (item.id === 'pos' && !hasPos) return false;
    if (item.id === 'print' && !hasPrint) return false;
    return true;
  });

  return (
    <aside className="w-[264px] shrink-0 bg-white border-r border-[#E5E2D9] flex flex-col justify-between h-full select-none">
      <div className="flex-1 overflow-y-auto">
        <div className="h-[112px] px-[18px] flex items-center gap-3">
          <div className="w-[54px] h-[54px] shrink-0 rounded-[13px] border border-[#E5E2D9] bg-white p-[3px] flex items-center justify-center overflow-hidden">
            <img
              src="/logo.png"
              alt={brandSubtitle}
              className="w-full h-full object-contain rounded-[10px]"
            />
          </div>
          <div className="min-w-0">
            <div className="text-[20px] font-bold text-[#161B26] leading-tight truncate">Kho hàng</div>
            <div className="text-[12.5px] font-semibold text-[#C2410C] mt-0.5 truncate">{brandSubtitle}</div>
          </div>
        </div>

        <nav className="px-3 pb-2 space-y-[2px]">
          {visibleItems.map((item) => {
            const Icon = item.icon;
            const isActive = active === item.id;
            return (
              <button
                key={item.id}
                type="button"
                onClick={() => onSelect(item.id)}
                className={`w-full h-[44px] flex items-center gap-3 px-3 rounded-[9px] text-[13.5px] font-medium transition-colors cursor-pointer ${
                  isActive
                    ? 'bg-[#161B26] text-white'
                    : 'text-[#161B26] hover:bg-[#F5F5F7]'
                }`}
              >
                <Icon className="w-[17px] h-[17px] shrink-0" />
                <span className="truncate">{item.label}</span>
              </button>
            );
          })}
        </nav>
      </div>

      <div className="px-3 pb-3">
        <div className="border-t border-[#E5E2D9] pt-3 pb-2 px-1 flex items-center justify-between gap-2">
          <div className="min-w-0">
            <div className="text-[13.5px] font-semibold text-[#161B26] truncate">
              {account.full_name || account.username}
            </div>
            <div className="text-[11.5px] text-[#626B7C] truncate mt-0.5">{roleLabel}</div>
          </div>
          <button
            type="button"
            onClick={onLogout}
            className="px-2.5 py-1.5 text-[12px] font-medium rounded-[8px] border border-[#D0CCC0] bg-white text-[#161B26] hover:bg-[#FAF9F5] cursor-pointer shrink-0"
          >
            Đăng xuất
          </button>
        </div>

        {isAdmin && (
          <button
            type="button"
            onClick={() => onSelect('config')}
            className={`w-full h-[44px] flex items-center gap-3 px-3 rounded-[9px] text-[13.5px] font-medium transition-colors cursor-pointer ${
              active === 'config'
                ? 'bg-[#161B26] text-white'
                : 'text-[#161B26] hover:bg-[#F5F5F7]'
            }`}
          >
            <Settings className="w-[17px] h-[17px] shrink-0" />
            <span>Cấu hình</span>
          </button>
        )}
      </div>
    </aside>
  );
}

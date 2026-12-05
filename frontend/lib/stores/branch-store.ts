import { create } from "zustand";
import { persist } from "zustand/middleware";

/**
 * Chi nhánh đang làm việc (active branch) của user hiện tại trên trình duyệt này.
 * - `viewAll === true` nghĩa là "Tất cả chi nhánh" (chỉ xem và duyệt; chỉ dùng được khi
 *   user có quyền xem toàn tenant — cross_view/super admin). Khi đó `activeBranchId === null`
 *   và interceptor gửi `X-Branch-Id: all` (Figma 741-564 / 741-596).
 * - `activeBranchId === null` và `viewAll === false` nghĩa là CHƯA chọn → BranchSwitcher
 *   tự chọn chi nhánh mặc định.
 * - Đổi chi nhánh KHÔNG cần đăng nhập lại: chỉ cần gửi header `X-Branch-Id` khác
 *   (theo quyết định Q10) — xem interceptor trong `lib/api/client.ts`.
 */
interface BranchState {
  activeBranchId: number | null;
  activeBranchName: string | null;
  viewAll: boolean;
}

interface BranchActions {
  /** `id === null` → chuyển sang chế độ "Tất cả chi nhánh". */
  setActiveBranch: (id: number | null, name: string | null) => void;
  clearActiveBranch: () => void;
}

export const useBranchStore = create<BranchState & BranchActions>()(
  persist(
    (set) => ({
      activeBranchId: null,
      activeBranchName: null,
      viewAll: false,

      setActiveBranch: (id, name) =>
        set({ activeBranchId: id, activeBranchName: id === null ? null : name, viewAll: id === null }),

      clearActiveBranch: () => set({ activeBranchId: null, activeBranchName: null, viewAll: false }),
    }),
    {
      // Key localStorage — dùng trực tiếp bởi request interceptor của apiClient.
      name: "prodiab.activeBranchId",
    }
  )
);

/** Giá trị header `X-Branch-Id` tương ứng trạng thái đã lưu (null = không gửi header). */
export function branchHeaderFromState(
  state: Partial<BranchState> | null | undefined
): string | null {
  if (!state) return null;
  if (state.viewAll) return "all";
  const id = state.activeBranchId;
  return id !== null && id !== undefined ? String(id) : null;
}

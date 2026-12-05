import { create } from "zustand";

/**
 * Hộp thoại "Chọn chi nhánh để tiếp tục" (Figma 741-596).
 * Mở khi backend trả 409 BRANCH_REQUIRED: đang ở chế độ "Tất cả chi nhánh" (chỉ xem và duyệt)
 * mà cố thực hiện thao tác ghi.
 */
interface BranchRequiredState {
  open: boolean;
  show: () => void;
  hide: () => void;
}

export const useBranchRequiredStore = create<BranchRequiredState>((set) => ({
  open: false,
  show: () => set({ open: true }),
  hide: () => set({ open: false }),
}));

import { create } from "zustand";
import { persist } from "zustand/middleware";
import type { UserProfile } from "@/lib/api/types";
import { useBranchStore } from "@/lib/stores/branch-store";

/**
 * Review r1 M2: chi nhánh đang chọn (kể cả "Tất cả chi nhánh") lưu trong localStorage theo trình duyệt,
 * không theo user. Đổi phiên (đăng nhập / đăng xuất) phải xoá để user sau trên cùng máy không bị
 * gửi `X-Branch-Id: all` (→ 403 mọi API) hoặc chi nhánh của người trước.
 */
function resetBranchSelection() {
  try {
    useBranchStore.getState().clearActiveBranch();
  } catch {
    // ignore
  }
}

interface AuthState {
  user: UserProfile | null;
  accessToken: string | null;
  refreshToken: string | null;
  isAuthenticated: boolean;
  permissions: string[];
  roles: string[];
}

interface AuthActions {
  setAuth: (
    user: UserProfile,
    accessToken: string,
    refreshToken: string,
    permissions?: string[],
    roles?: string[]
  ) => void;
  clearAuth: () => void;
  updateTokens: (accessToken: string, refreshToken: string) => void;
  /**
   * Lưu tạm token thiết lập 2FA (aud="mfa-setup") để apiClient tự đính kèm khi
   * gọi me/2fa/setup + me/2fa/enable. KHÔNG set isAuthenticated → user vẫn CHƯA
   * đăng nhập, không truy cập được dashboard / API nghiệp vụ.
   */
  setMfaSetupToken: (accessToken: string) => void;
}

export const useAuthStore = create<AuthState & AuthActions>()(
  persist(
    (set) => ({
      user: null,
      accessToken: null,
      refreshToken: null,
      isAuthenticated: false,
      permissions: [],
      roles: [],

      setAuth: (user, accessToken, refreshToken, permissions = [], roles = []) => {
        // Phiên mới: đặt lại mốc thao tác cuối dùng chung các tab (lib/auth/session.ts)
        try {
          localStorage.setItem("his-last-activity", String(Date.now()));
        } catch {
          // ignore
        }
        resetBranchSelection();
        set({ user, accessToken, refreshToken, isAuthenticated: true, permissions, roles });
      },

      clearAuth: () => {
        resetBranchSelection();
        set({
          user: null,
          accessToken: null,
          refreshToken: null,
          isAuthenticated: false,
          permissions: [],
          roles: [],
        });
      },

      updateTokens: (accessToken, refreshToken) =>
        set({ accessToken, refreshToken }),

      setMfaSetupToken: (accessToken) =>
        set({
          accessToken,
          refreshToken: null,
          user: null,
          isAuthenticated: false,
          permissions: [],
          roles: [],
        }),
    }),
    {
      name: "auth-store",
      partialize: (state) => ({
        user: state.user,
        accessToken: state.accessToken,
        refreshToken: state.refreshToken,
        isAuthenticated: state.isAuthenticated,
        permissions: state.permissions,
        roles: state.roles,
      }),
    }
  )
);

import axios, { AxiosError, InternalAxiosRequestConfig } from "axios";
import { branchHeaderFromState } from "@/lib/stores/branch-store";

// Base URL cho API.
// - Neu NEXT_PUBLIC_API_BASE_URL duoc set tuong minh (khi non-empty) -> dung gia tri do.
// - Nguoc lai o PRODUCTION -> "" (relative same-origin): browser goi thang /api/v1 tren cung
//   domain dang phuc vu app (nginx proxy /api -> backend). Nho vay KHONG con phu thuoc build-arg
//   NEXT_PUBLIC_API_BASE_URL / APP_PUBLIC_URL, va KHONG bao gio roi ve localhost:5000 khi build
//   thieu bien (day la nguyen nhan su co login truoc day).
// - O DEV (next dev) -> "http://localhost:5000" de goi backend .NET chay local.
const _explicitApiBase = process.env.NEXT_PUBLIC_API_BASE_URL;
export const API_BASE_URL =
  _explicitApiBase && _explicitApiBase.length > 0
    ? _explicitApiBase
    : process.env.NODE_ENV === "production"
      ? ""
      : "http://localhost:5000";

export const apiClient = axios.create({
  baseURL: `${API_BASE_URL}/api/v1`,
  headers: {
    "Content-Type": "application/json",
  },
  timeout: 30000,
});

// Request interceptor: inject access token + chi nhánh đang làm việc
apiClient.interceptors.request.use(
  (config: InternalAxiosRequestConfig) => {
    // Read token from store at request time (avoid circular import)
    if (typeof window !== "undefined") {
      const raw = localStorage.getItem("auth-store");
      if (raw) {
        try {
          const parsed = JSON.parse(raw);
          const token = parsed?.state?.accessToken;
          if (token) {
            config.headers.Authorization = `Bearer ${token}`;
          }
        } catch {
          // ignore parse error
        }
      }

      // Gắn header X-Branch-Id theo chi nhánh đang chọn (Zustand store persist
      // key "prodiab.activeBranchId" — xem lib/stores/branch-store.ts).
      // Đổi chi nhánh KHÔNG cần đăng nhập lại (quyết định Q10): chỉ cần đổi
      // header này, backend BranchScopeMiddleware tự set lại context mỗi request.
      const branchRaw = localStorage.getItem("prodiab.activeBranchId");
      if (branchRaw) {
        try {
          const parsedBranch = JSON.parse(branchRaw);
          // "Tất cả chi nhánh" → gửi `X-Branch-Id: all` để backend chặn ghi (409 BRANCH_REQUIRED)
          const branchHeader = branchHeaderFromState(parsedBranch?.state);
          if (branchHeader) {
            config.headers["X-Branch-Id"] = branchHeader;
          }
        } catch {
          // ignore parse error
        }
      }
    }
    return config;
  },
  (error) => Promise.reject(error)
);

// Response interceptor: 401 → refresh → retry
apiClient.interceptors.response.use(
  (response) => response,
  async (error: AxiosError) => {
    const originalRequest = error.config as InternalAxiosRequestConfig & {
      _retry?: boolean;
    };

    // 409 BRANCH_REQUIRED: ghi khi đang ở "Tất cả chi nhánh" → mở hộp thoại chọn chi nhánh (Figma 741-596)
    if (
      error.response?.status === 409 &&
      (error.response.data as { error?: { code?: string } } | undefined)?.error?.code === "BRANCH_REQUIRED" &&
      typeof window !== "undefined"
    ) {
      const { useBranchRequiredStore } = await import("@/lib/stores/branch-required-store");
      useBranchRequiredStore.getState().show();
      return Promise.reject(error);
    }

    // Review r1 M2: đang gửi `X-Branch-Id: all` mà bị 403 BRANCH_ACCESS_DENIED (không/không còn quyền
    // branch.cross_view) → xoá lựa chọn "Tất cả chi nhánh" để các request sau không bị 403 hàng loạt.
    if (
      error.response?.status === 403 &&
      (error.response.data as { error?: { code?: string } } | undefined)?.error?.code === "BRANCH_ACCESS_DENIED" &&
      String(originalRequest?.headers?.["X-Branch-Id"] ?? "") === "all" &&
      typeof window !== "undefined"
    ) {
      const { useBranchStore } = await import("@/lib/stores/branch-store");
      useBranchStore.getState().clearActiveBranch();
      return Promise.reject(error);
    }

    if (error.response?.status !== 401 || originalRequest._retry) {
      return Promise.reject(error);
    }

    // Gia hạn qua lõi phiên chung (khoá giữa các tab, dùng lại token tab khác vừa gia hạn,
    // lỗi mạng KHÔNG đăng xuất). Xem lib/auth/session.ts.
    // Các API đăng nhập/gia hạn tự xử lý 401 của chúng (sai mật khẩu, mã 2FA sai...)
    if ((originalRequest.url ?? "").startsWith("/auth/")) {
      return Promise.reject(error);
    }
    // Chưa đăng nhập thì không có phiên để gia hạn
    const { readStoredAuth } = await import("@/lib/auth/session");
    if (!readStoredAuth()?.refreshToken) {
      return Promise.reject(error);
    }

    originalRequest._retry = true;
    const sentToken = String(originalRequest.headers?.Authorization ?? "").replace(/^Bearer\s+/, "") || null;
    try {
      const { refreshSession } = await import("@/lib/auth/session");
      const newToken = await refreshSession(sentToken);
      originalRequest.headers.Authorization = `Bearer ${newToken}`;
      return apiClient(originalRequest);
    } catch (refreshError) {
      const mod = await import("@/lib/auth/session");
      if (refreshError instanceof mod.SessionRejectedError) {
        await mod.logoutWithReason("UNAUTHORIZED", `${originalRequest.url ?? ""} status=${refreshError.status ?? ""}`);
      }
      return Promise.reject(error);
    }
  }
);

export default apiClient;

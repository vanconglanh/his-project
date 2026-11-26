"use client";

/**
 * Lõi phiên làm việc dùng chung cho mọi tab HIS.
 *
 * Vấn đề cũ: mỗi tab tự gia hạn token và tự đếm thời gian chờ. Backend xoay (rotate) refresh token
 * mỗi lần gia hạn nên tab gia hạn sau dùng mã cũ đã bị thu hồi → 401 → đăng xuất mọi tab. Tab để yên
 * cũng tự đăng xuất dù tab khác đang làm. Mất mạng lúc gia hạn bị coi như phiên hỏng → đăng xuất.
 *
 * Cách làm mới:
 * - Gia hạn chạy dưới khoá Web Locks ("his-auth-refresh") giữa các tab. Vào khoá thì đọc lại token mới
 *   nhất trong localStorage: nếu tab khác vừa gia hạn xong thì dùng luôn, không gọi API nữa. Không có
 *   "tab giữ việc gia hạn" cố định nên đóng tab nào cũng không ảnh hưởng.
 * - Phân loại lỗi: máy chủ từ chối phiên (400/401/403) → đăng xuất; lỗi mạng/5xx → báo mất kết nối
 *   và thử lại, KHÔNG đăng xuất.
 * - Thời điểm thao tác cuối lưu ở localStorage ("his-last-activity") → thao tác ở tab nào cũng tính
 *   cho mọi tab.
 * - Mọi lần đăng xuất đi qua logoutWithReason() để ghi nhật ký lý do lên máy chủ.
 */

import axios, { AxiosError } from "axios";
import { API_BASE_URL } from "@/lib/api/client";
import { useAuthStore } from "@/lib/stores/auth-store";

export const IDLE_LIMIT_MS = 60 * 60 * 1000; // 60 phút không thao tác → đăng xuất
export const WARNING_LEAD_MS = 5 * 60 * 1000; // cảnh báo từ phút 55, đếm ngược 5 phút
export const ACTIVITY_KEY = "his-last-activity";
const AUTH_KEY = "auth-store";
const LOCK_NAME = "his-auth-refresh";

export type LogoutReason =
  | "IDLE_TIMEOUT"
  | "USER_LOGOUT"
  | "REFRESH_FAILED"
  | "UNAUTHORIZED"
  | "OTHER_TAB"
  | "SSO"
  | "OTHER";

export class SessionRejectedError extends Error {
  constructor(public status?: number, public code?: string) {
    super("SESSION_REJECTED");
  }
}
export class SessionNetworkError extends Error {
  constructor(public status?: number) {
    super("SESSION_NETWORK");
  }
}

// ---------- token đọc thẳng từ localStorage (nguồn chung của các tab) ----------
interface StoredAuth {
  accessToken: string | null;
  refreshToken: string | null;
  isAuthenticated: boolean;
  user?: { id?: string; tenantId?: number } | null;
}

export function readStoredAuth(): StoredAuth | null {
  if (typeof window === "undefined") return null;
  try {
    const raw = localStorage.getItem(AUTH_KEY);
    return raw ? (JSON.parse(raw)?.state as StoredAuth) : null;
  } catch {
    return null;
  }
}

export function tokenExpMs(token: string | null | undefined): number | null {
  if (!token) return null;
  try {
    const b64 = token.split(".")[1].replace(/-/g, "+").replace(/_/g, "/");
    const payload = JSON.parse(atob(b64));
    return typeof payload.exp === "number" ? payload.exp * 1000 : null;
  } catch {
    return null;
  }
}

// ---------- thao tác cuối dùng chung các tab ----------
export function readLastActivity(): number {
  try {
    const v = Number(localStorage.getItem(ACTIVITY_KEY));
    return Number.isFinite(v) && v > 0 ? v : 0;
  } catch {
    return 0;
  }
}

export function markActivity(at: number = Date.now()) {
  try {
    if (at > readLastActivity()) localStorage.setItem(ACTIVITY_KEY, String(at));
  } catch {
    // localStorage bị chặn → vẫn chạy theo bộ đếm trong tab
  }
}

// ---------- trạng thái kết nối (để hiện thông báo "mất kết nối") ----------
type ConnListener = (offline: boolean) => void;
const connListeners = new Set<ConnListener>();
let offline = false;
export function onConnectionChange(fn: ConnListener) {
  connListeners.add(fn);
  fn(offline);
  return () => {
    connListeners.delete(fn);
  };
}
function setOffline(v: boolean) {
  if (offline === v) return;
  offline = v;
  connListeners.forEach((fn) => fn(v));
}

// ---------- gia hạn dùng khoá giữa các tab ----------
async function withRefreshLock<T>(fn: () => Promise<T>): Promise<T> {
  const locks = typeof navigator !== "undefined" ? (navigator as Navigator & { locks?: LockManager }).locks : undefined;
  if (locks?.request) return locks.request(LOCK_NAME, fn) as Promise<T>;
  return fn(); // trình duyệt cũ: không khoá được, vẫn có kiểm tra "tab khác đã gia hạn"
}

let inflight: Promise<string> | null = null;

/**
 * Gia hạn phiên, trả access token còn hiệu lực. `staleToken` là token phía gọi đang dùng:
 * nếu trong localStorage đã có token khác còn hạn > 60s (tab khác vừa gia hạn) thì dùng luôn.
 */
export function refreshSession(staleToken?: string | null): Promise<string> {
  if (inflight) return inflight;
  inflight = withRefreshLock(async () => {
    const stored = readStoredAuth();
    if (!stored?.refreshToken || !stored.isAuthenticated) throw new SessionRejectedError(401, "NO_REFRESH_TOKEN");

    const exp = tokenExpMs(stored.accessToken);
    const fresh = exp !== null && exp - Date.now() > 60_000;
    if (fresh && stored.accessToken && stored.accessToken !== staleToken) {
      syncStoreFromStorage();
      return stored.accessToken;
    }

    try {
      const { data } = await axios.post(
        `${API_BASE_URL}/api/v1/auth/refresh`,
        { refresh_token: stored.refreshToken },
        { timeout: 15000, headers: { "Content-Type": "application/json" } }
      );
      const payload = data?.data ?? data;
      const accessToken: string = payload.accessToken;
      const refreshToken: string = payload.refreshToken;
      if (!accessToken || !refreshToken) throw new SessionNetworkError(200);
      useAuthStore.getState().updateTokens(accessToken, refreshToken); // persist → localStorage → các tab khác
      setOffline(false);
      try {
        await fetch("/session/set-cookie", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ accessToken, expiresIn: payload.expiresIn }),
        });
      } catch {
        // cookie dùng cho middleware điều hướng; lỗi tạm sẽ được ghi lại ở lần gia hạn sau
      }
      return accessToken;
    } catch (e) {
      if (e instanceof SessionNetworkError) {
        setOffline(true);
        throw e;
      }
      const err = e as AxiosError<{ error?: { code?: string } }>;
      const status = err.response?.status;
      if (status === 400 || status === 401 || status === 403) {
        // Một tab khác có thể vừa xoay token đúng lúc (trình duyệt không hỗ trợ khoá): đọc lại lần nữa
        const again = readStoredAuth();
        if (again?.refreshToken && again.refreshToken !== stored.refreshToken && again.accessToken) {
          syncStoreFromStorage();
          return again.accessToken;
        }
        throw new SessionRejectedError(status, err.response?.data?.error?.code);
      }
      setOffline(true);
      throw new SessionNetworkError(status);
    }
  }).finally(() => {
    inflight = null;
  });
  return inflight;
}

/** Nạp lại zustand store từ localStorage (khi tab khác vừa đổi token / đăng xuất). */
export function syncStoreFromStorage() {
  const persistApi = (useAuthStore as unknown as { persist?: { rehydrate: () => Promise<void> | void } }).persist;
  try {
    void persistApi?.rehydrate();
  } catch {
    // ignore
  }
}

// ---------- đăng xuất có ghi lý do ----------
let loggingOut = false;

export async function reportLogout(reason: LogoutReason, detail?: string) {
  const stored = readStoredAuth();
  const body = JSON.stringify({
    reason,
    detail: detail?.slice(0, 500),
    page_path: typeof window !== "undefined" ? window.location.pathname : undefined,
    user_id: stored?.user?.id,
    tenant_id: stored?.user?.tenantId,
  });
  const headers: Record<string, string> = { "Content-Type": "application/json" };
  if (stored?.accessToken) headers.Authorization = `Bearer ${stored.accessToken}`;
  try {
    await fetch(`${API_BASE_URL}/api/v1/auth/session-events`, { method: "POST", headers, body, keepalive: true });
  } catch {
    // nhật ký không được chặn việc đăng xuất
  }
}

/**
 * Đăng xuất toàn bộ (mọi tab) + ghi lý do. Gọi cho mọi trường hợp đăng xuất tự động.
 * (Người dùng bấm Đăng xuất đi qua useAuth().logout, cũng gọi reportLogout("USER_LOGOUT").)
 */
export async function logoutWithReason(reason: LogoutReason, detail?: string) {
  if (loggingOut) return;
  loggingOut = true;
  await reportLogout(reason, detail);
  try {
    localStorage.setItem("his-logout-reason", reason);
  } catch {
    // ignore
  }
  useAuthStore.getState().clearAuth();
  try {
    await fetch("/session/clear-cookie", { method: "POST" });
  } catch {
    // ignore
  }
  window.location.href = "/login";
}

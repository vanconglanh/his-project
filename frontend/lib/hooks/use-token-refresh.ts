"use client";

/**
 * Gia hạn token chủ động (trước khi hết hạn 2 phút) — chạy ở mọi tab nhưng phối hợp qua
 * lib/auth/session.ts: khoá giữa các tab + dùng lại token tab khác vừa gia hạn.
 * - Máy chủ từ chối phiên → đăng xuất (ghi lý do REFRESH_FAILED).
 * - Mất mạng / máy chủ lỗi tạm → thử lại (15s, 30s, 60s...), không đăng xuất.
 * - Tab khác đổi token / đăng xuất → tab này nạp lại theo (sự kiện storage).
 */

import { useEffect, useRef } from "react";
import { useAuthStore } from "@/lib/stores/auth-store";
import {
  logoutWithReason,
  refreshSession,
  SessionRejectedError,
  syncStoreFromStorage,
  tokenExpMs,
} from "@/lib/auth/session";

const REFRESH_BEFORE_EXPIRY_MS = 2 * 60 * 1000;
const RETRY_STEPS_MS = [15_000, 30_000, 60_000];

export function useTokenRefresh() {
  const timerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const retryRef = useRef(0);
  const accessToken = useAuthStore((s) => s.accessToken);
  const isAuthenticated = useAuthStore((s) => s.isAuthenticated);

  // Đồng bộ giữa các tab
  useEffect(() => {
    const onStorage = (e: StorageEvent) => {
      if (e.key !== "auth-store") return;
      let stillAuthed = false;
      try {
        stillAuthed = !!(e.newValue && JSON.parse(e.newValue)?.state?.isAuthenticated);
      } catch {
        stillAuthed = false;
      }
      if (!stillAuthed) {
        // Tab khác đã đăng xuất (và đã ghi lý do) → tab này về trang đăng nhập theo
        useAuthStore.getState().clearAuth();
        window.location.href = "/login";
        return;
      }
      syncStoreFromStorage();
    };
    window.addEventListener("storage", onStorage);
    return () => window.removeEventListener("storage", onStorage);
  }, []);

  useEffect(() => {
    if (!isAuthenticated || !accessToken) return;
    const exp = tokenExpMs(accessToken);
    if (!exp) return;

    const schedule = (ms: number) => {
      if (timerRef.current) clearTimeout(timerRef.current);
      timerRef.current = setTimeout(run, Math.max(ms, 0));
    };

    const run = async () => {
      try {
        await refreshSession(accessToken); // thành công → accessToken đổi → effect chạy lại, tự đặt lịch mới
        retryRef.current = 0;
      } catch (e) {
        if (e instanceof SessionRejectedError) {
          await logoutWithReason("REFRESH_FAILED", `status=${e.status ?? ""} code=${e.code ?? ""}`);
          return;
        }
        const wait = RETRY_STEPS_MS[Math.min(retryRef.current, RETRY_STEPS_MS.length - 1)];
        retryRef.current += 1;
        schedule(wait);
      }
    };

    schedule(exp - Date.now() - REFRESH_BEFORE_EXPIRY_MS);

    // Máy vừa thức dậy / có mạng lại: timer có thể đã trễ → kiểm tra ngay
    const wake = () => {
      if (document.visibilityState === "visible" && exp - Date.now() < REFRESH_BEFORE_EXPIRY_MS) schedule(0);
    };
    document.addEventListener("visibilitychange", wake);
    window.addEventListener("online", wake);

    return () => {
      if (timerRef.current) clearTimeout(timerRef.current);
      document.removeEventListener("visibilitychange", wake);
      window.removeEventListener("online", wake);
    };
  }, [accessToken, isAuthenticated]);
}

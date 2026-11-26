"use client";

/**
 * Hết phiên do không thao tác (idle) — dùng chung cho mọi tab HIS.
 * - Thời điểm thao tác cuối lưu ở localStorage (lib/auth/session.ts) → thao tác ở bất kỳ tab nào
 *   cũng tính lại thời gian cho tất cả các tab.
 * - Tính theo giờ thực từ thao tác cuối (không theo bộ đếm), nên máy sleep rồi mở lại:
 *   < 55' dùng tiếp; 55'–60' hiện đếm ngược phần còn lại; ≥ 60' đăng xuất.
 * - Từ phút 55: hộp thoại đếm ngược 5', âm báo, đổi tiêu đề tab.
 * - Đăng xuất do hết thời gian chờ ghi lý do IDLE_TIMEOUT.
 * - Hiện thông báo khi mất kết nối lúc gia hạn (vẫn giữ phiên, tự thử lại).
 */

import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslations } from "next-intl";
import { WifiOff } from "lucide-react";
import { useAuthStore } from "@/lib/stores/auth-store";
import {
  AlertDialog,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Button } from "@/components/ui/button";
import {
  IDLE_LIMIT_MS,
  WARNING_LEAD_MS,
  logoutWithReason,
  markActivity,
  onConnectionChange,
  readLastActivity,
  refreshSession,
  SessionRejectedError,
} from "@/lib/auth/session";
import { useAuth } from "@/lib/hooks/use-auth";

const ACTIVITY_THROTTLE_MS = 5 * 1000;
const ACTIVITY_EVENTS = ["mousemove", "mousedown", "keydown", "scroll", "touchstart"] as const;

function beep() {
  try {
    const Ctx = window.AudioContext || (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
    const ctx = new Ctx();
    [0, 0.35].forEach((offset) => {
      const osc = ctx.createOscillator();
      const gain = ctx.createGain();
      osc.frequency.value = 880;
      gain.gain.setValueAtTime(0.15, ctx.currentTime + offset);
      gain.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + offset + 0.25);
      osc.connect(gain).connect(ctx.destination);
      osc.start(ctx.currentTime + offset);
      osc.stop(ctx.currentTime + offset + 0.26);
    });
    setTimeout(() => void ctx.close(), 1000);
  } catch {
    // trình duyệt chặn âm thanh khi chưa có tương tác → bỏ qua
  }
}

export function SessionExpiryWarning() {
  const t = useTranslations("Auth.sessionExpiry");
  const isAuthenticated = useAuthStore((s) => s.isAuthenticated);
  const { logout: userLogout } = useAuth();

  const [open, setOpen] = useState(false);
  const [secondsLeft, setSecondsLeft] = useState(Math.floor(WARNING_LEAD_MS / 1000));
  const [extending, setExtending] = useState(false);
  const [offline, setOffline] = useState(false);

  const lastLocalRef = useRef<number>(0);
  const openRef = useRef(false);
  const originalTitleRef = useRef<string | null>(null);

  const restoreTitle = useCallback(() => {
    if (originalTitleRef.current !== null) {
      document.title = originalTitleRef.current;
      originalTitleRef.current = null;
    }
  }, []);

  const closeWarning = useCallback(() => {
    openRef.current = false;
    setOpen(false);
    restoreTitle();
  }, [restoreTitle]);

  const extend = useCallback(async () => {
    setExtending(true);
    markActivity(Date.now());
    closeWarning();
    try {
      await refreshSession();
    } catch (e) {
      if (e instanceof SessionRejectedError) {
        await logoutWithReason("REFRESH_FAILED", `extend status=${e.status ?? ""}`);
      }
      // lỗi mạng: phiên vẫn giữ, bộ gia hạn ngầm sẽ thử lại
    } finally {
      setExtending(false);
    }
  }, [closeWarning]);

  // Trạng thái mất kết nối khi gia hạn
  useEffect(() => onConnectionChange(setOffline), []);

  // Ghi nhận thao tác (throttle 5s) vào mốc chung
  useEffect(() => {
    if (!isAuthenticated) return;
    // Mốc được đặt lại lúc đăng nhập (use-auth). Ở đây KHÔNG đặt lại khi mở/tải lại tab, để tab mở
    // lại sau khi máy sleep quá 60' vẫn bị đăng xuất đúng quy tắc. Chỉ khởi tạo nếu chưa từng có mốc.
    if (!readLastActivity()) markActivity(Date.now());

    const onActivity = () => {
      if (openRef.current) return; // đang cảnh báo: phải bấm "Tiếp tục làm việc"
      const now = Date.now();
      if (now - lastLocalRef.current < ACTIVITY_THROTTLE_MS) return;
      lastLocalRef.current = now;
      markActivity(now);
    };
    ACTIVITY_EVENTS.forEach((e) => window.addEventListener(e, onActivity, { passive: true }));
    return () => ACTIVITY_EVENTS.forEach((e) => window.removeEventListener(e, onActivity));
  }, [isAuthenticated]);

  // Ticker 1s theo giờ thực
  useEffect(() => {
    if (!isAuthenticated) return;
    const tick = () => {
      const last = readLastActivity() || Date.now();
      const deadline = last + IDLE_LIMIT_MS;
      const remain = deadline - Date.now();

      if (remain <= 0) {
        void logoutWithReason("IDLE_TIMEOUT", `idle_ms=${Date.now() - last}`);
        return;
      }
      if (remain <= WARNING_LEAD_MS) {
        const secs = Math.ceil(remain / 1000);
        setSecondsLeft(secs);
        if (!openRef.current) {
          openRef.current = true;
          setOpen(true);
          originalTitleRef.current = document.title;
          beep();
        }
        const mm = String(Math.floor(secs / 60)).padStart(2, "0");
        const ss = String(secs % 60).padStart(2, "0");
        document.title = `⚠ Sắp hết phiên ${mm}:${ss}`;
      } else if (openRef.current) {
        // Có thao tác ở tab khác → đóng cảnh báo ở tab này
        closeWarning();
      }
    };
    tick();
    const id = setInterval(tick, 1000);
    const onVisible = () => document.visibilityState === "visible" && tick();
    document.addEventListener("visibilitychange", onVisible);
    return () => {
      clearInterval(id);
      document.removeEventListener("visibilitychange", onVisible);
      restoreTitle();
    };
  }, [isAuthenticated, closeWarning, restoreTitle]);

  if (!isAuthenticated) return null;

  const mm = String(Math.floor(secondsLeft / 60)).padStart(2, "0");
  const ss = String(secondsLeft % 60).padStart(2, "0");

  return (
    <>
      {offline && (
        <div
          role="status"
          className="fixed bottom-4 left-1/2 z-[60] flex -translate-x-1/2 items-center gap-2 rounded-md border border-amber-300 bg-amber-50 px-4 py-2 text-sm text-amber-900 shadow"
        >
          <WifiOff className="h-4 w-4" />
          {t("offline")}
        </div>
      )}
      {/* Không cho đóng bằng click ngoài/Esc: user phải chọn một trong hai nút */}
      <AlertDialog open={open} onOpenChange={() => {}}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("title")}</AlertDialogTitle>
            <AlertDialogDescription>{t("message")}</AlertDialogDescription>
          </AlertDialogHeader>
          <p className="text-center text-lg font-semibold tabular-nums" role="timer" aria-live="polite">
            {t("countdown", { seconds: `${mm}:${ss}` })}
          </p>
          <AlertDialogFooter>
            <Button variant="outline" className="min-h-11" onClick={() => void userLogout()}>
              {t("logoutButton")}
            </Button>
            <Button className="min-h-11" disabled={extending} onClick={() => void extend()}>
              {t("extendButton")}
            </Button>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  );
}

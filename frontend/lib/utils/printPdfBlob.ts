/**
 * BUG FIX (QC print-button audit 2026-09-02): API dùng JWT lưu trong
 * localStorage ("auth-store"), gắn vào request qua Axios interceptor
 * (xem lib/api/client.ts) — KHÔNG dùng cookie session. fetch() trần với
 * chỉ `credentials: "include"` không gửi header Authorization -> mọi
 * endpoint PDF trả 401. Đọc token trực tiếp từ localStorage tại đây,
 * tương tự cách apiClient interceptor làm, để gắn Bearer header.
 */
export function getAuthHeader(): Record<string, string> {
  if (typeof window === "undefined") return {};
  try {
    const raw = localStorage.getItem("auth-store");
    if (!raw) return {};
    const parsed = JSON.parse(raw);
    const token = parsed?.state?.accessToken;
    return token ? { Authorization: `Bearer ${token}` } : {};
  } catch {
    return {};
  }
}

/**
 * Helper in PDF từ blob server-side (ADR-0001).
 * Nhận URL endpoint trả application/pdf,
 * fetch blob, nhúng vào <iframe> ẩn, trigger window.print().
 *
 * `method`: mặc định GET; truyền "POST" cho các endpoint backend khai báo
 * [HttpPost] (vd receipts/print) — trước đây luôn gọi GET nên trả 405.
 */
export async function printPdfBlob(url: string, method: "GET" | "POST" = "GET"): Promise<void> {
  try {
    const resp = await fetch(url, {
      method,
      credentials: "include",
      headers: getAuthHeader(),
    });
    if (!resp.ok) {
      throw new Error(`Lỗi tải PDF: ${resp.status}`);
    }
    await printBlob(await resp.blob());
  } catch (err) {
    // Fallback: mở tab mới để user in thủ công
    window.open(url, "_blank");
    console.warn("[printPdfBlob] Fallback to window.open:", err);
  }
}

/** Lỗi nghiệp vụ trả về từ endpoint PDF (vd 422 thiếu trường bắt buộc). */
export class PdfApiError extends Error {
  constructor(
    public status: number,
    public code: string | undefined,
    message: string,
    public details?: Record<string, unknown>,
  ) {
    super(message);
  }
}

/**
 * Như printPdfBlob nhưng KHÔNG fallback mở tab: lỗi API (4xx/5xx) ném PdfApiError
 * kèm code/message/details để màn gọi hiển thị rõ (vd danh sách trường thiếu).
 */
export async function printPdfBlobChecked(url: string): Promise<void> {
  await printBlob(await fetchPdfBlobChecked(url));
}

/** Tải PDF, lỗi API ném PdfApiError. */
export async function fetchPdfBlobChecked(url: string): Promise<Blob> {
  const resp = await fetch(url, { credentials: "include", headers: getAuthHeader() });
  if (!resp.ok) {
    let code: string | undefined;
    let message = `Lỗi tải PDF: ${resp.status}`;
    let details: Record<string, unknown> | undefined;
    try {
      const body = await resp.json();
      code = body?.error?.code;
      message = body?.error?.message ?? message;
      details = body?.error?.details ?? undefined;
    } catch {
      /* body không phải JSON */
    }
    throw new PdfApiError(resp.status, code, message, details);
  }
  return resp.blob();
}

async function printBlob(blob: Blob): Promise<void> {
  {
    const objectUrl = URL.createObjectURL(blob);

    const iframe = document.createElement("iframe");
    iframe.style.position = "fixed";
    iframe.style.top = "-9999px";
    iframe.style.left = "-9999px";
    iframe.style.width = "1px";
    iframe.style.height = "1px";
    iframe.src = objectUrl;

    // HIS-008#6: chi resolve SAU KHI hop thoai in dong (window lay lai focus, toi da 2 phut)
    // de caller in nhieu phieu tuan tu - truoc day resolve ngay nen 2 lenh in de nhau.
    await new Promise<void>((resolve) => {
      let done = false;
      const finish = () => {
        if (done) return;
        done = true;
        window.removeEventListener("focus", onFocus);
        setTimeout(resolve, 300);
      };
      const onFocus = () => finish();
      setTimeout(finish, 120000);
      iframe.onload = () => {
        try {
          iframe.contentWindow?.print();
        } catch {
          finish();
          return;
        }
        // Dang ky sau khi goi print(): focus quay ve trang chinh khi hop thoai dong.
        setTimeout(() => window.addEventListener("focus", onFocus), 500);
      };
      document.body.appendChild(iframe);
    });
    setTimeout(() => {
      iframe.remove();
      URL.revokeObjectURL(objectUrl);
    }, 3000);
  }
}

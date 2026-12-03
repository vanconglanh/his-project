"use client";

import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { cn } from "@/lib/utils";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { useAuthStore } from "@/lib/stores/auth-store";
import { apiErrorMessage, decideApproval, getApproval, type ApprovalLog } from "@/lib/api/warehouse-docs";
import { listWarehouseConfig } from "@/lib/api/warehouse-config";

export const selectCls =
  "h-9 w-full rounded-md border border-input bg-transparent px-2 text-sm outline-none focus-visible:ring-2 focus-visible:ring-ring/50";

export const fmtNum = (n: number | null | undefined) => (n == null ? "—" : Number(n).toLocaleString("vi-VN"));
export const fmtMoney = (n: number | null | undefined) => (n == null ? "—" : `${Number(n).toLocaleString("vi-VN")}đ`);
export const fmtDate = (s: string | null | undefined) => (s ? new Date(s).toLocaleDateString("vi-VN") : "—");
export const fmtDateTime = (s: string | null | undefined) =>
  s ? new Date(s).toLocaleString("vi-VN", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" }) : "—";

const STATUS_TONE: Record<string, string> = {
  DRAFT: "bg-muted text-foreground",
  PENDING: "bg-amber-100 text-amber-800",
  PENDING_APPROVAL: "bg-amber-100 text-amber-800",
  SUBMITTED: "bg-blue-100 text-blue-800",
  APPROVED: "bg-emerald-100 text-emerald-800",
  SENT: "bg-blue-100 text-blue-800",
  PARTIAL: "bg-sky-100 text-sky-800",
  IN_TRANSIT: "bg-sky-100 text-sky-800",
  RECEIVED: "bg-emerald-100 text-emerald-800",
  FULFILLED: "bg-emerald-100 text-emerald-800",
  REJECTED: "bg-red-100 text-red-800",
  CANCELLED: "bg-zinc-200 text-zinc-700",
};

export function StatusPill({ status, label }: { status: string; label?: string }) {
  return (
    <span className={cn("inline-flex rounded-full px-2 py-0.5 text-xs font-medium", STATUS_TONE[status] ?? "bg-muted")}>
      {label ?? status}
    </span>
  );
}

/** Thanh tiến trình trạng thái phiếu (Dự thảo → Chờ duyệt → ...). */
export function StatusSteps({ steps, current }: { steps: Array<{ key: string; label: string; sub?: string | null }>; current: string }) {
  const idx = Math.max(0, steps.findIndex((s) => s.key === current));
  return (
    <ol className="flex flex-wrap items-center gap-2 text-sm">
      {steps.map((s, i) => (
        <li key={s.key} className="flex items-center gap-2">
          <div className={cn("rounded-md border px-3 py-1.5", i < idx && "border-emerald-300 bg-emerald-50", i === idx && "border-primary bg-primary/10 font-medium")}>
            <div>{s.label}</div>
            {s.sub && <div className="text-xs text-muted-foreground">{s.sub}</div>}
          </div>
          {i < steps.length - 1 && <span className="text-muted-foreground">→</span>}
        </li>
      ))}
    </ol>
  );
}

const ACTION_LABEL: Record<string, string> = {
  SUBMIT: "Gửi duyệt",
  APPROVE: "Duyệt",
  OVERRIDE_APPROVE: "Duyệt thay",
  REJECT: "Từ chối",
  RECALL: "Thu hồi về Dự thảo",
  MARK_SENT: "Đánh dấu Đã gửi NCC",
  CANCEL: "Hủy",
  RECEIVE: "Xác nhận nhận hàng",
};

export function HistoryList({ history }: { history: ApprovalLog[] }) {
  if (!history.length) return <p className="text-sm text-muted-foreground">Chưa có thao tác.</p>;
  return (
    <ul className="space-y-1 text-sm">
      {history.map((h, i) => (
        <li key={i} className="flex flex-wrap gap-x-2">
          <span className="text-muted-foreground">{fmtDateTime(h.created_at)}</span>
          <span className="font-medium">{ACTION_LABEL[h.action] ?? h.action}</span>
          <span>· {h.actor_name ?? "—"}</span>
          {h.reason && <span className="text-red-700">· Lý do: {h.reason}</span>}
        </li>
      ))}
    </ul>
  );
}

export function Section({ title, children, className }: { title: string; children: React.ReactNode; className?: string }) {
  return (
    <section className={cn("rounded-lg border bg-card p-4 space-y-3", className)}>
      <h2 className="font-semibold">{title}</h2>
      {children}
    </section>
  );
}

const QUICK_REASONS = ["Sai lệch số lượng", "Thiếu hóa đơn", "Sai đơn giá", "Khác"];

/**
 * Hộp thoại duyệt (Figma 01.3): Từ chối (lý do bắt buộc) / Duyệt có tác động tồn (tích đã đối chiếu) / Duyệt thay.
 * Server vẫn kiểm: người lập không tự duyệt, phiếu phải đang Chờ duyệt.
 */
export function ApprovalDialog({
  requestId,
  mode,
  onClose,
  onDone,
}: {
  requestId: string | null;
  mode: "approve" | "reject" | "override";
  onClose: () => void;
  onDone?: () => void;
}) {
  const qc = useQueryClient();
  const [reason, setReason] = useState("");
  const [quick, setQuick] = useState<string | null>(null);
  const [confirmed, setConfirmed] = useState(false);
  const { data } = useQuery({ queryKey: ["kho-approval", requestId], queryFn: () => getApproval(requestId!), enabled: !!requestId });
  const req = data?.request;

  const mut = useMutation({
    mutationFn: () =>
      decideApproval(requestId!, mode, {
        reason: mode === "reject" ? [quick && quick !== "Khác" ? quick : null, reason.trim()].filter(Boolean).join(": ") : undefined,
        confirmed,
      }),
    onSuccess: () => {
      toast.success(mode === "reject" ? "Đã từ chối, phiếu về Dự thảo" : "Đã duyệt phiếu");
      qc.invalidateQueries();
      setReason(""); setQuick(null); setConfirmed(false);
      onDone?.();
      onClose();
    },
    onError: (e) => toast.error(apiErrorMessage(e)),
  });

  const title = mode === "reject" ? `Từ chối ${req?.doc_no ?? ""}` : mode === "override" ? `Duyệt thay ${req?.doc_no ?? ""}` : `Duyệt ${req?.doc_no ?? ""}?`;
  const canSubmit = mode === "reject" ? reason.trim().length >= 3 : confirmed;

  return (
    <Dialog open={!!requestId} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>
            {mode === "reject"
              ? `Lý do được gửi cho người lập (${req?.maker_name ?? "—"}). Phiếu quay về Dự thảo và tồn kho không đổi.`
              : mode === "override"
                ? "Dành cho quản lý hệ thống khi phiếu chờ kế toán quá 1 ngày. Bạn sẽ được ghi nhận là người duyệt."
                : "Kiểm tra tác động tồn trước khi duyệt. Phiếu đã duyệt không sửa được."}
          </DialogDescription>
        </DialogHeader>

        {mode === "override" && req && (
          <p className="rounded-md bg-amber-50 p-2 text-sm text-amber-900">Chờ kế toán {req.waiting} chưa phản hồi.</p>
        )}

        {mode === "reject" ? (
          <div className="space-y-2">
            <div className="flex flex-wrap gap-2">
              {QUICK_REASONS.map((q) => (
                <Button key={q} type="button" size="sm" variant={quick === q ? "default" : "outline"} onClick={() => setQuick(q)}>
                  {q}
                </Button>
              ))}
            </div>
            <label className="text-sm font-medium">Ghi chú (bắt buộc)</label>
            <Textarea value={reason} onChange={(e) => setReason(e.target.value)} rows={3} placeholder="Nêu rõ cần sửa gì…" />
          </div>
        ) : (
          <div className="space-y-2">
            {data && data.impact.length > 0 ? (
              <div className="rounded-md border">
                {data.impact.map((l, i) => (
                  <div key={i} className="flex justify-between border-b px-3 py-1.5 text-sm last:border-b-0">
                    <span>
                      {l.drug_name ?? l.drug_id}
                      {l.lot_no ? ` · lô ${l.lot_no}` : ""} <span className="text-muted-foreground">({l.warehouse_code})</span>
                    </span>
                    <span className={cn("font-medium", l.quantity < 0 ? "text-red-700" : "text-emerald-700")}>
                      {l.quantity > 0 ? "+" : ""}
                      {fmtNum(l.quantity)} {l.unit ?? ""}
                    </span>
                  </div>
                ))}
                <div className="flex justify-between bg-muted/50 px-3 py-1.5 text-sm font-semibold">
                  <span>Tổng tác động tồn (ĐV dùng)</span>
                  <span>{data.impact_total > 0 ? "+" : ""}{fmtNum(data.impact_total)}</span>
                </div>
              </div>
            ) : (
              <p className="text-sm text-muted-foreground">Phiếu này không làm thay đổi tồn kho khi duyệt.</p>
            )}
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" checked={confirmed} onChange={(e) => setConfirmed(e.target.checked)} />
              Tôi đã đối chiếu phiếu với hóa đơn / chứng từ
            </label>
          </div>
        )}

        <DialogFooter>
          <Button variant="outline" onClick={onClose}>Hủy</Button>
          <Button
            variant={mode === "reject" ? "destructive" : "default"}
            disabled={!canSubmit || mut.isPending}
            onClick={() => mut.mutate()}
          >
            {mode === "reject" ? "Từ chối" : mode === "override" ? "Duyệt thay" : "Duyệt"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

/** Nút Duyệt / Từ chối / Duyệt thay hiện trên trang chi tiết phiếu khi có yêu cầu Chờ duyệt. */
export function ApprovalActions({ pendingApprovalId, isMine }: { pendingApprovalId: string | null; isMine: boolean }) {
  const [mode, setMode] = useState<"approve" | "reject" | "override" | null>(null);
  const { has } = usePermissions();
  const canApprove = has("warehouse.approve");
  const canOverride = has("warehouse.approve_override");
  const { data } = useQuery({
    queryKey: ["kho-approval", pendingApprovalId],
    queryFn: () => getApproval(pendingApprovalId!),
    enabled: !!pendingApprovalId,
  });
  if (!pendingApprovalId || (!canApprove && !canOverride)) return null;
  if (isMine || data?.request.is_mine)
    return <p className="text-sm text-muted-foreground">Phiếu do chính bạn lập: người lập không tự duyệt phiếu của mình.</p>;
  return (
    <div className="flex flex-wrap gap-2">
      {canApprove && <Button size="sm" variant="destructive" onClick={() => setMode("reject")}>Từ chối</Button>}
      {canApprove && <Button size="sm" onClick={() => setMode("approve")}>Duyệt</Button>}
      {canOverride && data?.request.can_override && <Button size="sm" variant="outline" onClick={() => setMode("override")}>Duyệt thay</Button>}
      <ApprovalDialog requestId={mode ? pendingApprovalId : null} mode={mode ?? "approve"} onClose={() => setMode(null)} />
    </div>
  );
}

/** Người đang đăng nhập có phải người lập phiếu (so khớp id, không phân biệt hoa thường). */
export function useIsMe(makerId: string | null | undefined) {
  const uid = useAuthStore((s) => s.user?.id);
  return uid != null && !!makerId && String(uid).toLowerCase() === makerId.toLowerCase();
}

/** Danh sách kho (Cấu hình kho): kho tổng + kho chi nhánh. */
export function useWarehouseList() {
  return useQuery({ queryKey: ["kho-warehouses"], queryFn: () => listWarehouseConfig(), staleTime: 5 * 60_000 });
}

/** "33 hộp 10 viên (1.000 viên)" — tồn theo quy cách kèm số theo đơn vị dùng. */
export function fmtPack(qty: number, packUnit: string | null | undefined, factor: number, unit: string | null | undefined) {
  if (!packUnit || factor <= 1) return `${fmtNum(qty)} ${unit ?? ""}`.trim();
  const packs = Math.floor(qty / factor);
  const rest = qty - packs * factor;
  const main = packs > 0 ? `${packs} ${packUnit.toLowerCase()}${rest > 0 ? ` ${fmtNum(rest)} ${unit ?? ""}` : ""}` : `${fmtNum(rest)} ${unit ?? ""}`;
  return packs > 0 ? `${main} (${fmtNum(qty)} ${unit ?? ""})` : main;
}

"use client";

import { useState } from "react";
import Link from "next/link";
import { useQuery } from "@tanstack/react-query";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { listApprovals, DOC_TYPE_LABEL, type ApprovalItem } from "@/lib/api/warehouse-docs";
import { ApprovalDialog, StatusPill, fmtDateTime, selectCls } from "@/components/domain/kho/KhoShared";

const STATUS_LABEL: Record<string, string> = { PENDING: "Chờ duyệt", APPROVED: "Đã duyệt", REJECTED: "Từ chối", CANCELLED: "Thu hồi" };

export function docHref(a: Pick<ApprovalItem, "doc_type" | "doc_id">) {
  switch (a.doc_type) {
    case "PO": return `/pharmacy/purchase-orders/${a.doc_id}`;
    case "GRN": return `/pharmacy/grn/${a.doc_id}`;
    case "TRANSFER": return `/pharmacy/stock-transfers/${a.doc_id}`;
    default: return `/pharmacy/stocktakes/${a.doc_id}`;
  }
}

export function ApprovalQueueClient() {
  const { has } = usePermissions();
  const [docType, setDocType] = useState("");
  const [status, setStatus] = useState("PENDING");
  const [dialog, setDialog] = useState<{ id: string; mode: "approve" | "reject" | "override" } | null>(null);
  const { data, isLoading } = useQuery({
    queryKey: ["kho-approvals", docType, status],
    queryFn: () => listApprovals({ doc_type: docType || undefined, status }),
  });
  const items = data?.data ?? [];
  const canApprove = has("warehouse.approve");
  const canOverride = has("warehouse.approve_override");

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap gap-2">
        <select className={selectCls + " w-56"} value={docType} onChange={(e) => setDocType(e.target.value)}>
          <option value="">Loại phiếu: Tất cả</option>
          {Object.entries(DOC_TYPE_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </select>
        <select className={selectCls + " w-48"} value={status} onChange={(e) => setStatus(e.target.value)}>
          {Object.entries(STATUS_LABEL).map(([k, v]) => <option key={k} value={k}>Trạng thái: {v}</option>)}
          <option value="ALL">Trạng thái: Tất cả</option>
        </select>
        <span className="self-center text-sm text-muted-foreground">{items.length} phiếu</span>
      </div>

      {isLoading ? (
        <Skeleton className="h-48 w-full" />
      ) : items.length === 0 ? (
        <div className="rounded-lg border border-dashed py-12 text-center text-sm text-muted-foreground">Không có phiếu nào.</div>
      ) : (
        <div className="rounded-md border overflow-x-auto">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Loại phiếu</TableHead>
                <TableHead>Số phiếu</TableHead>
                <TableHead>Kho</TableHead>
                <TableHead>Người lập</TableHead>
                <TableHead>{status === "PENDING" ? "Thời gian chờ" : "Gửi duyệt"}</TableHead>
                <TableHead>Trạng thái</TableHead>
                <TableHead className="text-right">Thao tác</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {items.map((a) => (
                <TableRow key={a.id}>
                  <TableCell>{a.doc_type_label}</TableCell>
                  <TableCell className="font-mono">
                    <Link className="hover:underline" href={docHref(a)}>{a.doc_no ?? "—"}</Link>
                  </TableCell>
                  <TableCell>{a.warehouse_label ?? "—"}</TableCell>
                  <TableCell>{a.is_mine ? "Bạn" : a.maker_name ?? "—"}</TableCell>
                  <TableCell className={a.is_overdue ? "font-medium text-red-700" : ""}>
                    {a.status === "PENDING" ? a.waiting : fmtDateTime(a.submitted_at)}
                    {a.is_overdue && " · quá 1 ngày"}
                  </TableCell>
                  <TableCell>
                    <StatusPill status={a.status} label={STATUS_LABEL[a.status] ?? a.status} />
                    {a.is_override && <span className="ml-1 text-xs text-muted-foreground">(duyệt thay)</span>}
                    {a.reject_reason && <div className="text-xs text-red-700">{a.reject_reason}</div>}
                  </TableCell>
                  <TableCell className="text-right">
                    {a.status === "PENDING" && a.is_mine && <span className="text-xs text-muted-foreground">Của bạn</span>}
                    {a.status === "PENDING" && !a.is_mine && (
                      <div className="flex justify-end gap-1">
                        {canApprove && <Button size="sm" variant="outline" onClick={() => setDialog({ id: a.id, mode: "reject" })}>Từ chối</Button>}
                        {canApprove && <Button size="sm" onClick={() => setDialog({ id: a.id, mode: "approve" })}>Duyệt</Button>}
                        {canOverride && a.can_override && (
                          <Button size="sm" variant="secondary" onClick={() => setDialog({ id: a.id, mode: "override" })}>Duyệt thay</Button>
                        )}
                      </div>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}
      <p className="text-xs text-muted-foreground">
        Phiếu do chính bạn lập không có nút Duyệt: người lập không tự duyệt phiếu của mình. Phiếu chờ quá 1 ngày được quản lý hệ thống duyệt thay.
      </p>
      <ApprovalDialog requestId={dialog?.id ?? null} mode={dialog?.mode ?? "approve"} onClose={() => setDialog(null)} />
    </div>
  );
}

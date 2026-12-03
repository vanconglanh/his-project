"use client";

import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle, DialogDescription } from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { Textarea } from "@/components/ui/textarea";
import { StockLabelBadge } from "@/components/domain/StockLabelBadge";
import {
  getEncounterInvoicePreview,
  setEncounterRxCharge,
  type EncounterInvoiceLine,
  type InvoiceGroup,
} from "@/lib/api/billing";
import { getErrorMessage } from "@/lib/utils/errors";
import { formatCurrency } from "@/lib/utils/format";
import { cn } from "@/lib/utils";

interface Props {
  encounterId: string;
  patientName: string;
  open: boolean;
  onClose: () => void;
  /** Gọi luồng tạo hoá đơn hiện có (POST /billings). */
  onCreate: () => void;
  creating?: boolean;
}

const GROUPS: Array<{ key: InvoiceGroup; label: string }> = [
  { key: "PHI_KHAM", label: "Phí khám" },
  { key: "CHI_DINH", label: "Chỉ định" },
  { key: "THUOC", label: "Thuốc" },
  { key: "TPCN", label: "TPCN" },
];

type Pending = { itemIds?: string[]; group?: string; title: string };

/**
 * K-404/K-405: hoá đơn gộp 4 nhóm Phí khám, Chỉ định, Thuốc, TPCN.
 * Thuốc/TPCN: Không thu / Thu lại theo dòng hoặc cả nhóm (bắt buộc lý do). Tổng chỉ tính dòng đang thu.
 * Dòng của đơn chưa phát hiện "Chờ phát", chưa vào hoá đơn (giữ thứ tự phát rồi mới thu).
 */
export function EncounterInvoiceDialog({ encounterId, patientName, open, onClose, onCreate, creating }: Props) {
  const qc = useQueryClient();
  const key = ["billing", "invoice-preview", encounterId] as const;
  const { data, isLoading, isError } = useQuery({ queryKey: key, queryFn: () => getEncounterInvoicePreview(encounterId), enabled: open });
  const [pending, setPending] = useState<Pending | null>(null);
  const [reason, setReason] = useState("");

  const mutate = useMutation({
    mutationFn: (body: { item_ids?: string[]; group?: string; charge: boolean; reason?: string }) => setEncounterRxCharge(encounterId, body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: key });
      void qc.invalidateQueries({ queryKey: ["billing"] });
      void qc.invalidateQueries({ queryKey: ["billings", "pending-encounters"] });
      void qc.invalidateQueries({ queryKey: ["dispense"] });
    },
    onError: (e) => toast.error(getErrorMessage(e, "Cập nhật thất bại, vui lòng thử lại")),
  });

  const confirmNoCharge = () => {
    if (!pending || !reason.trim()) return;
    mutate.mutate({ item_ids: pending.itemIds, group: pending.group, charge: false, reason: reason.trim() }, {
      onSuccess: () => { setPending(null); setReason(""); },
    });
  };

  const lines = data?.lines ?? [];
  const totals = data?.totals;

  return (
    <Dialog open={open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="sm:max-w-4xl">
        <DialogHeader>
          <DialogTitle>Lập hoá đơn — {patientName}</DialogTitle>
          <DialogDescription>
            Gộp Phí khám, Chỉ định, Thuốc, TPCN. Tổng chỉ tính các dòng đang thu; dòng Không thu không trừ kho và không phát.
          </DialogDescription>
        </DialogHeader>

        {isLoading ? (
          <p className="text-sm text-muted-foreground">Đang tải...</p>
        ) : isError ? (
          <p className="text-sm text-destructive">Không tải được chi tiết hoá đơn.</p>
        ) : lines.length === 0 ? (
          <p className="text-sm text-muted-foreground">Lượt khám chưa có khoản nào cần thu.</p>
        ) : (
          <div className="max-h-[60vh] space-y-4 overflow-y-auto" data-testid="encounter-invoice">
            {GROUPS.map(({ key: g, label }) => {
              const gl = lines.filter((l) => l.group === g);
              if (gl.length === 0) return null;
              const gt = totals?.groups.find((x) => x.group === g);
              const rxGroup = g === "THUOC" || g === "TPCN";
              const billable = gl.filter((l) => !l.awaiting_dispense);
              return (
                <section key={g} className="rounded-md border" data-testid={`invoice-group-${g}`}>
                  <header className="flex items-center justify-between gap-2 border-b bg-muted/40 px-3 py-2 text-sm">
                    <span className="font-medium">
                      {label} <span className="text-muted-foreground">· {formatCurrency(gt?.charged_total ?? 0)}</span>
                    </span>
                    {rxGroup && (
                      <span className="flex gap-2">
                        {gl.some((l) => !l.charged) && (
                          <Button size="sm" variant="ghost" disabled={mutate.isPending} onClick={() => mutate.mutate({ group: g, charge: true })}>
                            Thu lại cả nhóm
                          </Button>
                        )}
                        {gl.some((l) => l.charged && l.prescription_status !== "DISPENSED") && (
                          <Button size="sm" variant="outline" disabled={mutate.isPending}
                            onClick={() => setPending({ group: g, title: `Không thu cả nhóm ${label}` })}>
                            Không thu cả nhóm
                          </Button>
                        )}
                      </span>
                    )}
                  </header>
                  <table className="w-full text-sm">
                    <thead className="text-xs text-muted-foreground">
                      <tr>
                        <th className="px-3 py-1 text-left">Tên</th>
                        {rxGroup && <th className="text-left">Kho</th>}
                        <th className="text-right">SL</th>
                        <th className="text-right">Đơn giá</th>
                        <th className="text-right">Thành tiền</th>
                        <th className="px-3 text-right" />
                      </tr>
                    </thead>
                    <tbody>
                      {gl.map((l: EncounterInvoiceLine) => (
                        <tr key={l.id} className={cn("border-t", (!l.charged || l.awaiting_dispense) && "text-muted-foreground")}>
                          <td className="px-3 py-1.5">
                            <span className={cn(!l.charged && "line-through")}>{l.name}</span>
                            {l.awaiting_dispense && l.charged && (
                              <Badge variant="outline" className="ml-2 text-xs">Chờ phát</Badge>
                            )}
                            {!l.charged && <p className="text-xs">Không thu: {l.no_charge_reason}</p>}
                          </td>
                          {rxGroup && (
                            <td>{l.stock_label ? <StockLabelBadge label={l.stock_label} qty={l.stock_on_hand ?? null} /> : null}</td>
                          )}
                          <td className="text-right">{l.quantity} {l.unit ?? ""}</td>
                          <td className="text-right">{formatCurrency(l.unit_price)}</td>
                          <td className="text-right">{formatCurrency(l.amount)}</td>
                          <td className="px-3 text-right">
                            {rxGroup && (l.charged ? (
                              <Button size="sm" variant="ghost" disabled={mutate.isPending || l.prescription_status === "DISPENSED"}
                                title={l.prescription_status === "DISPENSED" ? "Đơn đã phát thuốc" : undefined}
                                onClick={() => setPending({ itemIds: [l.id], title: `Không thu: ${l.name}` })}>
                                Không thu
                              </Button>
                            ) : (
                              <Button size="sm" variant="ghost" disabled={mutate.isPending} onClick={() => mutate.mutate({ item_ids: [l.id], charge: true })}>
                                Thu lại
                              </Button>
                            ))}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                  {rxGroup && billable.length < gl.length && (
                    <p className="border-t px-3 py-1.5 text-xs text-muted-foreground">
                      Dòng &quot;Chờ phát&quot; vào hoá đơn sau khi dược sĩ phát thuốc.
                    </p>
                  )}
                </section>
              );
            })}
            <div className="flex flex-wrap justify-end gap-6 text-sm">
              {(totals?.no_charge_total ?? 0) > 0 && (
                <span className="text-muted-foreground">Không thu: {formatCurrency(totals!.no_charge_total)}</span>
              )}
              {(data?.awaiting_dispense_total ?? 0) > 0 && (
                <span className="text-muted-foreground">Chờ phát: {formatCurrency(data!.awaiting_dispense_total)}</span>
              )}
              <span className="font-semibold" data-testid="invoice-grand-total">Tổng thu: {formatCurrency(totals?.grand_total ?? 0)}</span>
            </div>
          </div>
        )}

        <DialogFooter>
          <Button variant="outline" onClick={onClose}>Đóng</Button>
          <Button disabled={creating || isLoading || !!data?.billing} onClick={onCreate}>
            {data?.billing ? "Đã có hoá đơn" : "Lập hoá đơn"}
          </Button>
        </DialogFooter>
      </DialogContent>

      <Dialog open={!!pending} onOpenChange={(o) => { if (!o) { setPending(null); setReason(""); } }}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>{pending?.title}</DialogTitle>
            <DialogDescription>
              {pending?.group ? "Tất cả dòng đang thu (chưa phát) trong nhóm sẽ chuyển sang Không thu." : "Dòng này sẽ không tính tiền, không trừ kho và không phát."}
            </DialogDescription>
          </DialogHeader>
          <Textarea aria-label="Lý do Không thu" placeholder="Nhập lý do (bắt buộc)" value={reason} maxLength={255} onChange={(e) => setReason(e.target.value)} />
          <DialogFooter>
            <Button variant="outline" onClick={() => { setPending(null); setReason(""); }}>Huỷ</Button>
            <Button disabled={!reason.trim() || mutate.isPending} onClick={confirmNoCharge}>Xác nhận Không thu</Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </Dialog>
  );
}

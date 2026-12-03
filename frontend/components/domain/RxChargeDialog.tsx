"use client";

import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle, DialogDescription } from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { StockLabelBadge } from "@/components/domain/StockLabelBadge";
import { getEncounterRxCharges, setEncounterRxCharge, type RxChargeLine } from "@/lib/api/billing";
import { getErrorMessage } from "@/lib/utils/errors";
import { formatCurrency } from "@/lib/utils/format";
import { cn } from "@/lib/utils";

interface Props {
  encounterId: string;
  patientName: string;
  open: boolean;
  onClose: () => void;
}

type Pending = { itemIds?: string[]; group?: string; title: string };

/**
 * K-404/K-405: mục Thuốc/TPCN của hoá đơn theo lượt khám.
 * Dòng Hết hàng / Ngoài kho mặc định Không thu; Không thu theo dòng hoặc cả nhóm (bắt buộc lý do), Thu lại.
 * Tổng chỉ tính dòng đang thu. Dòng Không thu không trừ kho và không vào hàng chờ phát.
 * Chỉ định của bác sĩ không bị sửa — chỉ đổi tình trạng thu.
 */
export function RxChargeDialog({ encounterId, patientName, open, onClose }: Props) {
  const qc = useQueryClient();
  const key = ["billing", "rx-charges", encounterId] as const;
  const { data, isLoading } = useQuery({ queryKey: key, queryFn: () => getEncounterRxCharges(encounterId), enabled: open });
  const [pending, setPending] = useState<Pending | null>(null);
  const [reason, setReason] = useState("");

  const mutate = useMutation({
    mutationFn: (body: { item_ids?: string[]; group?: string; charge: boolean; reason?: string }) => setEncounterRxCharge(encounterId, body),
    onSuccess: (res) => {
      qc.setQueryData(key, res);
      void qc.invalidateQueries({ queryKey: ["billing"] });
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
  const groups = (data?.totals.groups ?? []).filter((g) => g.group === "THUOC" || g.group === "TPCN");

  return (
    <Dialog open={open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="sm:max-w-3xl">
        <DialogHeader>
          <DialogTitle>Thuốc / TPCN trên hoá đơn — {patientName}</DialogTitle>
          <DialogDescription>Tổng chỉ tính các dòng đang thu. Dòng Không thu không trừ kho và không vào hàng chờ phát thuốc.</DialogDescription>
        </DialogHeader>

        {isLoading ? (
          <p className="text-sm text-muted-foreground">Đang tải...</p>
        ) : lines.length === 0 ? (
          <p className="text-sm text-muted-foreground">Lượt khám chưa có thuốc hoặc TPCN.</p>
        ) : (
          <div className="max-h-[60vh] space-y-4 overflow-y-auto">
            {groups.map((g) => {
              const gl = lines.filter((l) => l.group === g.group);
              return (
                <section key={g.group} className="rounded-md border" data-testid={`rx-charge-group-${g.group}`}>
                  <header className="flex items-center justify-between gap-2 border-b bg-muted/40 px-3 py-2 text-sm">
                    <span className="font-medium">{g.label} <span className="text-muted-foreground">· {formatCurrency(g.charged_total)}</span></span>
                    <span className="flex gap-2">
                      {g.no_charge_count > 0 && (
                        <Button size="sm" variant="ghost" disabled={mutate.isPending} onClick={() => mutate.mutate({ group: g.group, charge: true })}>Thu lại cả nhóm</Button>
                      )}
                      {g.charged_count > 0 && (
                        <Button size="sm" variant="outline" disabled={mutate.isPending} onClick={() => setPending({ group: g.group, title: `Không thu cả nhóm ${g.label}` })}>Không thu cả nhóm</Button>
                      )}
                    </span>
                  </header>
                  <table className="w-full text-sm">
                    <thead className="text-xs text-muted-foreground">
                      <tr><th className="px-3 py-1 text-left">Tên</th><th className="text-left">Kho</th><th className="text-right">SL</th><th className="text-right">Thành tiền</th><th className="px-3 text-right" /></tr>
                    </thead>
                    <tbody>
                      {gl.map((l: RxChargeLine) => (
                        <tr key={l.prescription_item_id} className={cn("border-t", !l.charged && "text-muted-foreground")}>
                          <td className="px-3 py-1.5">
                            <span className={cn(!l.charged && "line-through")}>{l.name}</span>
                            {!l.charged && <p className="text-xs">Không thu: {l.no_charge_reason}</p>}
                          </td>
                          <td><StockLabelBadge label={l.stock_label} qty={l.stock_on_hand} /></td>
                          <td className="text-right">{l.quantity} {l.unit}</td>
                          <td className="text-right">{formatCurrency(l.amount)}</td>
                          <td className="px-3 text-right">
                            {l.charged ? (
                              <Button size="sm" variant="ghost" disabled={mutate.isPending || l.prescription_status === "DISPENSED"}
                                onClick={() => setPending({ itemIds: [l.prescription_item_id], title: `Không thu: ${l.name}` })}>Không thu</Button>
                            ) : (
                              <Button size="sm" variant="ghost" disabled={mutate.isPending} onClick={() => mutate.mutate({ item_ids: [l.prescription_item_id], charge: true })}>Thu lại</Button>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </section>
              );
            })}
            <div className="flex justify-end gap-6 text-sm">
              {(data?.totals.no_charge_total ?? 0) > 0 && <span className="text-muted-foreground">Không thu: {formatCurrency(data!.totals.no_charge_total)}</span>}
              <span className="font-semibold">Tổng thu thuốc/TPCN: {formatCurrency(data?.totals.grand_total ?? 0)}</span>
            </div>
          </div>
        )}

        <DialogFooter>
          <Button variant="outline" onClick={onClose}>Đóng</Button>
        </DialogFooter>
      </DialogContent>

      {/* Hộp thoại bắt buộc lý do Không thu (theo dòng hoặc cả nhóm) */}
      <Dialog open={!!pending} onOpenChange={(o) => { if (!o) { setPending(null); setReason(""); } }}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>{pending?.title}</DialogTitle>
            <DialogDescription>{pending?.group ? "Tất cả dòng đang thu trong nhóm sẽ chuyển sang Không thu." : "Dòng này sẽ không tính tiền, không trừ kho và không phát."}</DialogDescription>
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

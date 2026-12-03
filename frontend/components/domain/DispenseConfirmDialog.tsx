"use client";

import { useState } from "react";
import { Sheet, SheetContent, SheetHeader, SheetTitle, SheetFooter } from "@/components/ui/sheet";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
import { usePrescription } from "@/lib/hooks/use-prescriptions";
import { useDispensePrescription, useDispenseBatchOptions } from "@/lib/hooks/use-pharmacy-dispensing";
import { DispenseLotPicker, initialPicks, lineError, toBatchPicks } from "@/components/domain/DispenseLotPicker";
import { useWarehouses } from "@/lib/hooks/use-pharmacy-warehouse";
import { printDispenseReceipt } from "@/lib/api/pharmacy-dispensing";
import type { DispenseQueueItem } from "@/lib/api/pharmacy-dispensing";
import type { DispenseRequest } from "@/lib/api/pharmacy-dispensing";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Printer } from "lucide-react";

interface Props {
  open: boolean;
  onClose: () => void;
  item: DispenseQueueItem;
  /** BM-82: che do xem chi tiet don (read-only) khi bam vao the o hang cho. */
  viewOnly?: boolean;
}

export function DispenseConfirmDialog({ open, onClose, item, viewOnly = false }: Props) {
  const { data: prescription } = usePrescription(item.prescription_id);
  const { data: warehouses } = useWarehouses();
  const dispense = useDispensePrescription();

  const [warehouseId, setWarehouseId] = useState("");
  const [note, setNote] = useState("");
  const [lastDispenseId, setLastDispenseId] = useState<string | null>(null);
  // K-406: lô theo từng dòng, mặc định theo gợi ý hết hạn sớm nhất của server
  const { data: options } = useDispenseBatchOptions(item.prescription_id, open && !viewOnly);
  const [edited, setEdited] = useState<Record<string, Record<string, number>> | null>(null);
  const lines = options?.lines ?? [];
  const picks = edited ?? initialPicks(lines);
  const hasError = lines.some((l) => lineError(l, picks[l.prescription_item_id]) !== null);

  async function handleDispense() {
    if (!options || !warehouseId || hasError) return;

    const body: DispenseRequest = {
      warehouse_id: warehouseId,
      note: note || undefined,
      items: lines
        .filter((l) => l.charge_status !== "NO_CHARGE" && !l.off_catalog)
        .map((l) => ({
          prescription_item_id: l.prescription_item_id,
          batch_picks: toBatchPicks(l, picks[l.prescription_item_id]).map((p) => ({ batch_no: p.batch_no, quantity: p.quantity })),
        })),
    };

    const result = await dispense.mutateAsync({ prescriptionId: item.prescription_id, body });
    setLastDispenseId(result.id);
  }

  function handleClose() {
    setWarehouseId("");
    setNote("");
    setLastDispenseId(null);
    setEdited(null);
    onClose();
  }

  return (
    <Sheet open={open} onOpenChange={handleClose}>
      <SheetContent className="w-full sm:max-w-lg overflow-y-auto px-6 pb-6">
        <SheetHeader className="px-0">
          <SheetTitle>
            {viewOnly ? "Chi tiết đơn thuốc" : "Phát thuốc"} — {item.patient_name}
          </SheetTitle>
        </SheetHeader>

        {/* BM-82: che do xem - hien thong tin don + danh sach thuoc, khong co thao tac phat */}
        {viewOnly ? (
          <div className="space-y-4">
            <div className="rounded-md border divide-y text-sm">
              <div className="flex justify-between px-3 py-2">
                <span className="text-muted-foreground">Mã bệnh nhân</span>
                <span className="font-mono">{item.patient_code || "—"}</span>
              </div>
              <div className="flex justify-between px-3 py-2">
                <span className="text-muted-foreground">Bác sĩ kê đơn</span>
                <span>{item.doctor_name || "—"}</span>
              </div>
              <div className="flex justify-between px-3 py-2">
                <span className="text-muted-foreground">Số thuốc</span>
                <span>{item.items_count}</span>
              </div>
            </div>
            {prescription?.items && prescription.items.length > 0 ? (
              <div className="space-y-2">
                <p className="text-sm font-medium">Danh sách thuốc:</p>
                <div className="rounded-md border divide-y">
                  {prescription.items.map((it) => (
                    <div key={it.id} className="flex items-center justify-between px-3 py-2 text-sm">
                      <div>
                        <span className="font-medium">{it.drug_name}</span>
                        <span className="text-muted-foreground ml-2">{it.dosage} · {it.frequency}</span>
                      </div>
                      <Badge variant="outline">{it.quantity} {it.unit}</Badge>
                    </div>
                  ))}
                </div>
              </div>
            ) : (
              <p className="text-sm text-muted-foreground">Đang tải danh sách thuốc...</p>
            )}
            <div className="flex justify-end pt-2">
              <Button onClick={handleClose}>Đóng</Button>
            </div>
          </div>
        ) : lastDispenseId ? (
          <div className="space-y-4">
            <div className="flex items-center gap-2 text-status-done bg-status-done/10 rounded-md p-3 border border-status-done/20">
              <p className="text-sm font-medium">Phát thuốc thành công!</p>
            </div>
            <div className="flex justify-between gap-2">
              <Button
                variant="outline"
                onClick={() => printDispenseReceipt(lastDispenseId)}
              >
                <Printer className="h-4 w-4 mr-2" />
                In phiếu phát
              </Button>
              <Button onClick={handleClose}>Đóng</Button>
            </div>
          </div>
        ) : (
          <div className="space-y-4">
            {/* K-406: chọn lô mỗi dòng (kho chi nhánh đang chọn) */}
            {!options ? (
              <p className="text-sm text-muted-foreground">Đang tải lô tồn kho...</p>
            ) : (
              <div className="space-y-2">
                <p className="text-sm font-medium">Chọn lô phát (gợi ý lô hết hạn sớm nhất):</p>
                <DispenseLotPicker lines={lines} picks={picks}
                  onChange={(itemId, stockId, qty) => setEdited({ ...picks, [itemId]: { ...picks[itemId], [stockId]: qty } })} />
              </div>
            )}

            {/* Warehouse select */}
            <div className="space-y-1">
              <Label htmlFor="warehouse">Kho phát thuốc</Label>
              <Select
                items={Object.fromEntries((warehouses ?? []).map((w) => [w.id, w.name]))}
                value={warehouseId}
                onValueChange={(v) => setWarehouseId(v ?? "")}
              >
                <SelectTrigger id="warehouse">
                  <SelectValue placeholder="-- Chọn kho --" />
                </SelectTrigger>
                <SelectContent>
                  {warehouses?.map((w) => (
                    <SelectItem key={w.id} value={w.id}>
                      {w.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1">
              <Label htmlFor="note">Ghi chú</Label>
              <Input
                id="note"
                value={note}
                onChange={(e) => setNote(e.target.value)}
                placeholder="Ghi chú thêm..."
              />
            </div>

          </div>
        )}
        {!viewOnly && !lastDispenseId && (
          <SheetFooter className="flex-row justify-end gap-2 p-0 -mx-6 -mb-6 mt-4 px-6 pb-6 pt-4 border-t bg-muted/50">
            <Button variant="outline" onClick={handleClose}>Huỷ</Button>
            <Button
              onClick={handleDispense}
              disabled={!warehouseId || !options || hasError || dispense.isPending}
            >
              {dispense.isPending ? "Đang phát..." : "Xác nhận phát thuốc"}
            </Button>
          </SheetFooter>
        )}
      </SheetContent>
    </Sheet>
  );
}

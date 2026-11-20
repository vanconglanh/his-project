"use client";

// HIS-014 (bo sung): thu ngan giam gia / mien phi theo DONG va theo NHOM danh muc tren hoa don nhap.
// Moi dieu chinh bat buoc ly do, backend ghi audit log; tong hoa don / phieu in / bao cao tinh tu line_total.

import { useMemo, useState } from "react";
import { toast } from "sonner";
import { Percent } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { useAdjustBillingItem, useDiscountBillingGroup } from "@/lib/hooks/use-billing";
import type { BillingDiscountGroup, BillingItem } from "@/lib/api/billing";
import { formatCurrency } from "@/lib/utils/format";

export const GROUP_LABELS: Record<BillingDiscountGroup, string> = {
  EXAM: "Khám bệnh",
  SERVICE: "Dịch vụ / thủ thuật",
  LAB: "Xét nghiệm",
  RAD: "Chẩn đoán hình ảnh",
  DRUG: "Thuốc",
};

export function groupOf(item: BillingItem): BillingDiscountGroup {
  if (item.is_exam_fee) return "EXAM";
  const t = String(item.type ?? "").toUpperCase();
  return (["SERVICE", "LAB", "RAD", "DRUG"].includes(t) ? t : "SERVICE") as BillingDiscountGroup;
}

export function lineGross(item: BillingItem): number {
  return (item.quantity ?? 0) * (item.unit_price ?? 0);
}

export function lineDiscount(item: BillingItem): number {
  return Math.max(0, Math.round(lineGross(item) - (item.line_total ?? 0)));
}

function errorMessage(err: unknown, fallback: string): string {
  const e = (err as { response?: { data?: { error?: { code?: string; message?: string } } } })?.response?.data?.error;
  if (e?.code === "PERMISSION_DENIED") return "Bạn không có quyền giảm giá / miễn phí trên hoá đơn";
  return e?.message || fallback;
}

type LineMode = "PERCENT" | "AMOUNT" | "FREE" | "RESET";
const LINE_MODES: Record<LineMode, string> = {
  PERCENT: "Giảm theo %",
  AMOUNT: "Giảm theo số tiền",
  FREE: "Miễn phí dòng này",
  RESET: "Bỏ giảm giá",
};

export function LineDiscountDialog({
  billingId,
  item,
  onClose,
}: {
  billingId: string;
  item: BillingItem | null;
  onClose: () => void;
}) {
  const adjust = useAdjustBillingItem();
  const [mode, setMode] = useState<LineMode>("FREE");
  const [value, setValue] = useState("");
  const [reason, setReason] = useState("");

  async function submit() {
    if (!item) return;
    if (!reason.trim()) {
      toast.error("Vui lòng nhập lý do");
      return;
    }
    try {
      await adjust.mutateAsync({
        id: billingId,
        itemId: item.id,
        body: { mode, value: mode === "PERCENT" || mode === "AMOUNT" ? Number(value || 0) : null, reason: reason.trim() },
      });
      toast.success(mode === "FREE" ? "Đã miễn phí dòng" : mode === "RESET" ? "Đã bỏ giảm giá" : "Đã giảm giá dòng");
      setValue("");
      setReason("");
      onClose();
    } catch (err) {
      toast.error(errorMessage(err, "Giảm giá thất bại, vui lòng thử lại"));
    }
  }

  return (
    <Dialog open={!!item} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="sm:max-w-md" data-testid="line-discount-dialog">
        <DialogHeader>
          <DialogTitle>Giảm giá / miễn phí</DialogTitle>
          <DialogDescription>
            {item?.name} — giá gốc {item ? formatCurrency(lineGross(item)) : ""}
          </DialogDescription>
        </DialogHeader>
        <div className="space-y-3">
          <div className="space-y-1">
            <Label>Hình thức</Label>
            <Select items={LINE_MODES} value={mode} onValueChange={(v) => v && setMode(v as LineMode)}>
              <SelectTrigger className="w-full" data-testid="line-discount-mode">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {Object.entries(LINE_MODES).map(([v, l]) => (
                  <SelectItem key={v} value={v}>{l}</SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
          {(mode === "PERCENT" || mode === "AMOUNT") && (
            <div className="space-y-1">
              <Label htmlFor="line-discount-value">{mode === "PERCENT" ? "Phần trăm giảm (%)" : "Số tiền giảm (đ)"}</Label>
              <Input
                id="line-discount-value"
                type="number"
                min={0}
                max={mode === "PERCENT" ? 100 : undefined}
                value={value}
                onChange={(e) => setValue(e.target.value)}
              />
            </div>
          )}
          <div className="space-y-1">
            <Label htmlFor="line-discount-reason">
              Lý do <span className="text-destructive">*</span>
            </Label>
            <Textarea
              id="line-discount-reason"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder="VD: Bác sĩ chỉ định miễn phí, khách quen, sai sót dịch vụ..."
              rows={2}
            />
          </div>
        </div>
        <DialogFooter>
          <Button variant="outline" onClick={onClose}>Huỷ</Button>
          <Button onClick={submit} disabled={adjust.isPending} data-testid="line-discount-submit">
            {adjust.isPending ? "Đang lưu..." : "Áp dụng"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

export function GroupDiscountCard({ billingId, items }: { billingId: string; items: BillingItem[] }) {
  const discount = useDiscountBillingGroup();
  const present = useMemo(() => {
    const m = new Map<BillingDiscountGroup, number>();
    for (const it of items) m.set(groupOf(it), (m.get(groupOf(it)) ?? 0) + lineGross(it));
    return m;
  }, [items]);
  const groupItems = Object.fromEntries(
    [...present.entries()].map(([g, total]) => [g, `${GROUP_LABELS[g]} (${formatCurrency(total)})`])
  ) as Record<string, string>;
  const [group, setGroup] = useState<string>("");
  const [mode, setMode] = useState<"PERCENT" | "AMOUNT">("PERCENT");
  const [value, setValue] = useState("");
  const [reason, setReason] = useState("");
  const selectedGroup = group || [...present.keys()][0] || "";

  async function submit() {
    if (!selectedGroup) return;
    if (!reason.trim()) {
      toast.error("Vui lòng nhập lý do giảm giá");
      return;
    }
    try {
      await discount.mutateAsync({
        id: billingId,
        body: {
          group: selectedGroup as BillingDiscountGroup,
          mode,
          value: Number(value || 0),
          reason: reason.trim(),
        },
      });
      toast.success(`Đã giảm giá nhóm ${GROUP_LABELS[selectedGroup as BillingDiscountGroup]}`);
      setValue("");
      setReason("");
    } catch (err) {
      toast.error(errorMessage(err, "Giảm giá theo nhóm thất bại"));
    }
  }

  if (present.size === 0) return null;

  return (
    <Card data-testid="group-discount-card">
      <CardHeader>
        <CardTitle className="flex items-center gap-2 text-base">
          <Percent className="h-4 w-4" /> Giảm giá theo nhóm
        </CardTitle>
      </CardHeader>
      <CardContent className="space-y-3 text-sm">
        <Select items={groupItems} value={selectedGroup} onValueChange={(v) => v && setGroup(v)}>
          <SelectTrigger className="w-full" aria-label="Nhóm danh mục" data-testid="group-discount-group">
            <SelectValue placeholder="Chọn nhóm" />
          </SelectTrigger>
          <SelectContent>
            {Object.entries(groupItems).map(([v, l]) => (
              <SelectItem key={v} value={v}>{l}</SelectItem>
            ))}
          </SelectContent>
        </Select>
        <div className="flex gap-2">
          <Select
            items={{ PERCENT: "%", AMOUNT: "Số tiền" }}
            value={mode}
            onValueChange={(v) => v && setMode(v as "PERCENT" | "AMOUNT")}
          >
            <SelectTrigger className="w-28" aria-label="Kiểu giảm">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="PERCENT">%</SelectItem>
              <SelectItem value="AMOUNT">Số tiền</SelectItem>
            </SelectContent>
          </Select>
          <Input
            type="number"
            min={0}
            value={value}
            onChange={(e) => setValue(e.target.value)}
            placeholder={mode === "PERCENT" ? "VD: 10" : "VD: 50000"}
            aria-label="Giá trị giảm"
            data-testid="group-discount-value"
          />
        </div>
        <Input
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          placeholder="Lý do (bắt buộc)"
          aria-label="Lý do giảm giá nhóm"
          data-testid="group-discount-reason"
        />
        <p className="text-xs text-muted-foreground">
          Giảm theo số tiền được chia cho các dòng trong nhóm theo tỷ lệ giá. Áp dụng lại sẽ thay mức giảm cũ của nhóm.
        </p>
        <Button className="w-full" onClick={submit} disabled={discount.isPending || !value} data-testid="group-discount-submit">
          {discount.isPending ? "Đang áp dụng..." : "Áp dụng giảm giá nhóm"}
        </Button>
      </CardContent>
    </Card>
  );
}

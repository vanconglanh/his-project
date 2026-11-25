"use client";

import { AlertCircle, CheckCircle2, Loader2, XCircle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";

export interface FinishCheck {
  level: "ok" | "block" | "warn";
  title: string;
  desc?: string;
  action?: { label: string; onClick: () => void };
}

interface Props {
  open: boolean;
  onOpenChange: (v: boolean) => void;
  checks: FinishCheck[];
  isSigned: boolean;
  isLoading: boolean;
  onConfirm: () => void;
}

const ICON = {
  ok: <CheckCircle2 className="h-5 w-5 shrink-0 text-[#23C559]" aria-label="Đủ" />,
  block: <XCircle className="h-5 w-5 shrink-0 text-[#AF0000]" aria-label="Thiếu" />,
  warn: <AlertCircle className="h-5 w-5 shrink-0 text-amber-500" aria-label="Cảnh báo" />,
};

/** Kiểm tra nhanh rồi ký số và kết thúc khám. Còn mục thiếu bắt buộc thì không cho kết thúc. */
export function FinishEncounterDialog({ open, onOpenChange, checks, isSigned, isLoading, onConfirm }: Props) {
  const blocked = checks.some((c) => c.level === "block");
  return (
    <Dialog open={open} onOpenChange={(v) => !isLoading && onOpenChange(v)}>
      <DialogContent className="sm:max-w-lg" data-testid="finish-dialog">
        <DialogHeader>
          <DialogTitle className="font-extrabold text-primary [font-family:var(--font-nunito)]">Kết thúc khám</DialogTitle>
          <DialogDescription>
            {isSigned ? "Bệnh án đã ký số." : "Kiểm tra nhanh trước khi ký số bệnh án."} Sau khi kết thúc, bệnh án khoá và chỉ sửa được bằng bản đính chính.
          </DialogDescription>
        </DialogHeader>
        <ul className="space-y-2">
          {checks.map((c) => (
            <li key={c.title} className="flex items-center gap-3 rounded-[10px] border px-3 py-2.5">
              {ICON[c.level]}
              <div className="min-w-0 text-sm">
                <p className="font-medium">{c.title}</p>
                {(c.desc || c.action) && (
                  <p className="text-xs text-muted-foreground">
                    {c.desc}{" "}
                    {c.action && <button type="button" className="text-primary underline" onClick={c.action.onClick}>{c.action.label}</button>}
                  </p>
                )}
              </div>
            </li>
          ))}
        </ul>
        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)} disabled={isLoading}>Quay lại chỉnh</Button>
          <Button onClick={onConfirm} disabled={blocked || isLoading} data-testid="finish-confirm">
            {isLoading && <Loader2 className="mr-1.5 h-4 w-4 animate-spin" aria-hidden="true" />}
            {isSigned ? "Kết thúc khám" : "Kết thúc & ký số"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

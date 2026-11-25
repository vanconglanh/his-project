"use client";

import { useState } from "react";
import { Loader2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";

export interface DialogChoice {
  label: string;
  variant?: "default" | "outline" | "danger";
  onClick: () => void | Promise<void>;
}

interface Props {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description: string;
  choices: DialogChoice[];
}

/** Hộp thoại Huỷ + các lựa chọn (kiểu Figma: tiêu đề Nunito, nút Xoá đỏ #AF0000). */
export function ConfirmChoiceDialog({ open, onOpenChange, title, description, choices }: Props) {
  const [busy, setBusy] = useState<string | null>(null);
  return (
    <Dialog open={open} onOpenChange={(o) => !busy && onOpenChange(o)}>
      <DialogContent className="rounded-2xl sm:max-w-lg" data-testid="confirm-choice-dialog">
        <DialogHeader>
          <DialogTitle className="text-lg font-extrabold text-primary [font-family:var(--font-nunito)]">{title}</DialogTitle>
          <DialogDescription>{description}</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <Button variant="outline" disabled={!!busy} onClick={() => onOpenChange(false)}>Huỷ</Button>
          {choices.map((c) => (
            <Button
              key={c.label}
              disabled={!!busy}
              variant={c.variant === "outline" ? "outline" : "default"}
              className={c.variant === "danger" ? "bg-[#AF0000] text-white hover:bg-[#8f0000]" : undefined}
              onClick={async () => {
                setBusy(c.label);
                try {
                  await c.onClick();
                } finally {
                  setBusy(null);
                }
              }}
            >
              {busy === c.label && <Loader2 className="mr-1.5 h-4 w-4 animate-spin" aria-hidden="true" />}
              {c.label}
            </Button>
          ))}
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

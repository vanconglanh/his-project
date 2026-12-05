"use client";

import { useState } from "react";
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogDescription,
  DialogFooter,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { useBranches } from "@/lib/hooks/use-branches";
import { useBranchStore } from "@/lib/stores/branch-store";
import { useBranchRequiredStore } from "@/lib/stores/branch-required-store";

/** Hộp thoại chặn ghi khi chưa chọn chi nhánh cụ thể (Figma 741-596). Mount 1 lần trong layout dashboard. */
export function BranchRequiredDialog() {
  const open = useBranchRequiredStore((s) => s.open);
  const hide = useBranchRequiredStore((s) => s.hide);
  const setActiveBranch = useBranchStore((s) => s.setActiveBranch);
  const [choice, setChoice] = useState("");
  const { data } = useBranches();
  const branches = (data?.data ?? []).filter((b) => b.status === "ACTIVE" || b.is_active);

  const confirm = () => {
    const b = branches.find((x) => String(x.id) === choice);
    if (!b) return;
    setActiveBranch(b.id, b.name);
    setChoice("");
    hide();
    // Nạp lại để mọi màn lấy dữ liệu theo chi nhánh vừa chọn
    if (typeof window !== "undefined") window.location.reload();
  };

  return (
    <Dialog open={open} onOpenChange={(o) => !o && hide()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Chọn chi nhánh để tiếp tục</DialogTitle>
          <DialogDescription>
            Đang xem Tất cả chi nhánh (chỉ xem và duyệt). Chọn một chi nhánh cụ thể để thực hiện thao tác ghi.
          </DialogDescription>
        </DialogHeader>
        <div className="space-y-1">
          <Label htmlFor="branch-required-select">Chi nhánh</Label>
          <select
            id="branch-required-select"
            value={choice}
            onChange={(e) => setChoice(e.target.value)}
            className="h-9 w-full rounded-md border bg-background px-3 text-sm"
          >
            <option value="">Chọn chi nhánh…</option>
            {branches.map((b) => (
              <option key={b.id} value={String(b.id)}>
                {b.code} · {b.name}
              </option>
            ))}
          </select>
        </div>
        <DialogFooter>
          <Button variant="outline" onClick={hide}>
            Hủy
          </Button>
          <Button onClick={confirm} disabled={!choice}>
            Tiếp tục
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

"use client";

import Link from "next/link";
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogDescription,
  DialogFooter,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { Loader2 } from "lucide-react";
import { cn } from "@/lib/utils";
import { useBranchLifecycleCheck, useChangeBranchLifecycle } from "@/lib/hooks/use-branch-admin";
import type { LifecycleAction } from "@/lib/api/branch-admin";
import type { BranchResponse } from "@/lib/api/branches";

interface Props {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  branch: BranchResponse | null;
  action: LifecycleAction;
}

/** Link "Xem" theo khoá điều kiện (href lấy từ lib/config/nav-items.ts). */
const ITEM_LINKS: Record<string, string> = {
  open_shifts: "/cashier",
  stock: "/pharmacy",
  transfers: "/pharmacy/stock-transfers",
  draft_invoices: "/cashier",
  debts: "/cashier/debts",
  appointments: "/reception",
};

const TEXT: Record<LifecycleAction, { blocked: string; ok: string; confirm: string; destructive: boolean }> = {
  close: { blocked: "Chưa đóng được chi nhánh", ok: "Đóng chi nhánh", confirm: "Đóng chi nhánh", destructive: true },
  suspend: { blocked: "Chưa tạm ngưng được chi nhánh", ok: "Tạm ngưng chi nhánh", confirm: "Tạm ngưng", destructive: false },
  reopen: { blocked: "Chưa mở lại được chi nhánh", ok: "Mở lại chi nhánh", confirm: "Mở lại", destructive: false },
};

export function BranchLifecycleDialog({ open, onOpenChange, branch, action }: Props) {
  const { data, isLoading, isError } = useBranchLifecycleCheck(branch?.id, action, open);
  const mutation = useChangeBranchLifecycle();
  const canProceed = !!data?.can_proceed;
  const t = TEXT[action];
  const code = branch?.code ?? "";

  const handleConfirm = async () => {
    if (!branch) return;
    await mutation.mutateAsync({ id: branch.id, action });
    onOpenChange(false);
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{canProceed || isLoading ? `${t.ok} ${code}` : `${t.blocked} ${code}`}</DialogTitle>
          <DialogDescription>
            {canProceed
              ? action === "close"
                ? "Chi nhánh đã đóng không mở lại được. Dữ liệu không bị xoá."
                : "Mọi điều kiện đã đạt."
              : "Xử lý các mục chưa đạt rồi thử lại."}
          </DialogDescription>
        </DialogHeader>

        {isLoading ? (
          <div className="space-y-2">
            {Array.from({ length: 4 }).map((_, i) => (
              <Skeleton key={i} className="h-10 w-full" />
            ))}
          </div>
        ) : isError || !data ? (
          <p className="text-sm text-destructive">Không kiểm tra được điều kiện. Vui lòng thử lại.</p>
        ) : (
          <ul className="space-y-2">
            {data.items.map((it) => (
              <li key={it.key} className="flex items-center justify-between gap-3 rounded-md border p-3 text-sm">
                <div>
                  <p className="font-medium">{it.label}</p>
                  <p className="text-xs text-muted-foreground">{it.detail}</p>
                </div>
                <div className="flex items-center gap-2">
                  <span
                    className={cn(
                      "rounded-full border px-2 py-0.5 text-xs",
                      it.passed
                        ? "border-green-300 bg-green-50 text-green-800"
                        : "border-red-300 bg-red-50 text-red-800"
                    )}
                  >
                    {it.passed ? "Đạt" : "Chưa đạt"}
                  </span>
                  {!it.passed && ITEM_LINKS[it.key] && (
                    <Link href={ITEM_LINKS[it.key]} className="text-xs text-primary underline">
                      Xem
                    </Link>
                  )}
                </div>
              </li>
            ))}
          </ul>
        )}

        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)} disabled={mutation.isPending}>
            Hủy
          </Button>
          <Button
            variant={t.destructive ? "destructive" : "default"}
            disabled={!canProceed || mutation.isPending}
            onClick={handleConfirm}
          >
            {mutation.isPending && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
            {t.confirm}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

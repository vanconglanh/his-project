"use client";

import { useState } from "react";
import { Printer } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { apiErrorMessage, printKhoDoc, type KhoPrintKind } from "@/lib/api/warehouse-docs";

/** Nút In phiếu kho: tải PDF (có tiêu đề phòng khám) và mở tab mới để in. */
export function PrintDocButton({
  kind, id, label = "In phiếu", size, onPrinted,
}: {
  kind: KhoPrintKind;
  id: string;
  label?: string;
  size?: "sm" | "default";
  onPrinted?: () => void;
}) {
  const [busy, setBusy] = useState(false);
  return (
    <Button
      variant="outline"
      size={size}
      disabled={busy}
      onClick={async () => {
        setBusy(true);
        try {
          await printKhoDoc(kind, id);
          onPrinted?.();
        } catch (e) {
          toast.error(apiErrorMessage(e, "Không in được phiếu"));
        } finally {
          setBusy(false);
        }
      }}
    >
      <Printer className="mr-1 h-4 w-4" />
      {busy ? "Đang tạo PDF…" : label}
    </Button>
  );
}

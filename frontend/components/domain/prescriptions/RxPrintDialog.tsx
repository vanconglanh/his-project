"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { Download, Loader2, Printer } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import apiClient from "@/lib/api/client";
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";
import { formatVnTime } from "@/lib/utils/encounter-format";
import { getErrorMessage } from "@/lib/utils/errors";
import { fetchPdfBlobChecked } from "@/lib/utils/printPdfBlob";

interface Props {
  encounterId: string;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

/** HIS-042: xem trước đúng file PDF đơn thuốc A4 rồi In hoặc tải PDF. */
export function RxPrintDialog({ encounterId, open, onOpenChange }: Props) {
  const { data, isLoading } = usePrescriptions({ encounter_id: encounterId, page_size: 50 });
  const list = useMemo(
    () => (data?.data ?? []).filter((p) => p.status !== "CANCELLED" && p.items.length > 0).sort((a, b) => a.created_at.localeCompare(b.created_at)),
    [data],
  );
  const [choice, setChoice] = useState("");
  const selected = list.find((p) => p.id === choice) ?? list.at(-1);
  const [pdf, setPdf] = useState<{ url?: string; error?: string; loading: boolean }>({ loading: false });
  const iframe = useRef<HTMLIFrameElement>(null);
  const key = selected ? `${selected.id}:${selected.row_version ?? 0}` : "";

  useEffect(() => {
    if (!open || !key) return;
    let off = false;
    let url: string | undefined;
    setPdf({ loading: true });
    fetchPdfBlobChecked(`${apiClient.defaults.baseURL}/prescriptions/${key.split(":")[0]}/pdf`)
      .then((b) => {
        if (off) return;
        url = URL.createObjectURL(b);
        setPdf({ url, loading: false });
      })
      .catch((e) => !off && setPdf({ error: getErrorMessage(e, "Không tải được bản xem trước đơn thuốc"), loading: false }));
    return () => {
      off = true;
      if (url) URL.revokeObjectURL(url);
    };
  }, [open, key]);

  function print() {
    try {
      iframe.current?.contentWindow?.focus();
      iframe.current?.contentWindow?.print();
    } catch {
      if (pdf.url) window.open(pdf.url, "_blank");
    }
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[94vh] overflow-y-auto sm:max-w-4xl" data-testid="rx-print-dialog">
        <DialogHeader>
          <DialogTitle>In đơn thuốc</DialogTitle>
          <DialogDescription>Xem trước rồi bấm In hoặc tải PDF. Bản in lấy từ toa đã lưu.</DialogDescription>
        </DialogHeader>
        {list.length > 1 && (
          <label className="flex items-center gap-2 text-sm">
            Toa
            <select className="min-h-10 rounded-[10px] border bg-card px-3 text-sm" value={selected?.id} onChange={(e) => setChoice(e.target.value)} data-testid="rx-print-select">
              {list.map((p, i) => <option key={p.id} value={p.id}>{`Toa ${p.prescription_no || i + 1} · ${formatVnTime(p.created_at)}`}</option>)}
            </select>
          </label>
        )}
        <div className="flex h-[68vh] items-center justify-center rounded-md border bg-muted/30 text-sm text-muted-foreground">
          {isLoading || pdf.loading ? <><Loader2 className="mr-2 h-4 w-4 animate-spin" aria-hidden="true" />Đang tạo bản xem trước…</>
            : !selected ? "Lượt khám chưa có đơn thuốc đã lưu."
            : pdf.error ? pdf.error
            : pdf.url ? <iframe ref={iframe} src={pdf.url} title="Xem trước đơn thuốc" className="h-full w-full rounded-md" data-testid="rx-print-preview" /> : null}
        </div>
        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)}>Đóng</Button>
          {pdf.url && selected && (
            <a href={pdf.url} download={`don-thuoc-${selected.prescription_no || selected.id.slice(0, 8)}.pdf`}
              className="inline-flex h-9 items-center gap-1.5 rounded-lg border px-3 text-sm font-medium hover:bg-accent">
              <Download className="h-4 w-4" aria-hidden="true" />Tải PDF
            </a>
          )}
          <Button onClick={print} disabled={!pdf.url || pdf.loading} data-testid="rx-print-submit"><Printer className="mr-1 h-4 w-4" aria-hidden="true" />In</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

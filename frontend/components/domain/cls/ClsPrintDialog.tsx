"use client";

// HIS-008#6: hop thoai "In phiếu chỉ định": chon dot + loai chi dinh (mac dinh chon het),
// xem truoc DUNG file PDF se in (1 phieu gop moi loai), roi bam In 1 lan.

import { useEffect, useMemo, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Download, Loader2, Printer } from "lucide-react";
import { toast } from "sonner";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { fetchClsSlipPdf, getClsSlipItems, type ClsSlipItem } from "@/lib/api/cls-orders";
import type { ClsRound } from "@/lib/api/cls-rounds";

interface Props {
  encounterId: string;
  rounds: ClsRound[];
  /** Dot duoc chon san (bam "In phiếu" tren 1 dot). Rong = chon tat ca dot. */
  initialRoundIds: string[];
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

export function ClsPrintDialog({ encounterId, rounds, initialRoundIds, open, onOpenChange }: Props) {
  const [roundIds, setRoundIds] = useState<string[]>(initialRoundIds);
  const [unchecked, setUnchecked] = useState<Set<string>>(new Set());
  const [pdfUrl, setPdfUrl] = useState<string | null>(null);
  const [loadingPdf, setLoadingPdf] = useState(false);
  const iframeRef = useRef<HTMLIFrameElement>(null);

  // Mo lai hop thoai -> reset ve mac dinh (dot vua bam, chon het loai).
  useEffect(() => {
    if (open) {
      setRoundIds(initialRoundIds.length ? initialRoundIds : rounds.map((r) => r.id));
      setUnchecked(new Set());
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  // Chọn hết đợt (hoặc lượt khám không có đợt): không lọc, để in cả chỉ định cũ chưa gom đợt
  const all = roundIds.length === rounds.length;
  const sendIds = all ? [] : roundIds;

  const { data: items, isLoading } = useQuery({
    queryKey: ["cls-slip-items", encounterId, [...sendIds].sort().join(",")],
    queryFn: () => getClsSlipItems(encounterId, sendIds),
    enabled: open && (all || roundIds.length > 0),
    staleTime: 0,
  });

  const groups = useMemo(() => {
    const map = new Map<string, { label: string; items: ClsSlipItem[] }>();
    for (const it of items ?? []) {
      const g = map.get(it.group) ?? { label: it.group_label, items: [] };
      g.items.push(it);
      map.set(it.group, g);
    }
    return [...map.entries()].map(([key, v]) => ({ key, ...v }));
  }, [items]);

  const selectedGroups = groups.filter((g) => !unchecked.has(g.key)).map((g) => g.key);
  const selectedCount = groups.filter((g) => !unchecked.has(g.key)).reduce((s, g) => s + g.items.length, 0);
  const selectionKey = `${items?.map((i) => i.id).join(",") ?? ""}|${[...sendIds].sort().join(",")}|${selectedGroups.join(",")}`;

  // Xem truoc: tai lai PDF moi khi doi lua chon.
  useEffect(() => {
    if (!open || selectedGroups.length === 0 || (!all && roundIds.length === 0)) {
      setPdfUrl(null);
      return;
    }
    let cancelled = false;
    let url: string | null = null;
    setLoadingPdf(true);
    fetchClsSlipPdf(encounterId, sendIds, selectedGroups)
      .then((blob) => {
        if (cancelled) return;
        url = URL.createObjectURL(blob);
        setPdfUrl(url);
      })
      .catch(() => !cancelled && toast.error("Không tải được bản xem trước phiếu chỉ định"))
      .finally(() => !cancelled && setLoadingPdf(false));
    return () => {
      cancelled = true;
      if (url) URL.revokeObjectURL(url);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, selectionKey, encounterId]);

  function toggleRound(id: string, checked: boolean) {
    setRoundIds((prev) => (checked ? [...new Set([...prev, id])] : prev.filter((x) => x !== id)));
  }

  function toggleGroup(key: string, checked: boolean) {
    setUnchecked((prev) => {
      const next = new Set(prev);
      if (checked) next.delete(key);
      else next.add(key);
      return next;
    });
  }

  function handlePrint() {
    const win = iframeRef.current?.contentWindow;
    try {
      win?.focus();
      win?.print();
    } catch {
      if (pdfUrl) window.open(pdfUrl, "_blank");
    }
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-5xl max-h-[92vh] overflow-y-auto" data-testid="cls-print-dialog">
        <DialogHeader>
          <DialogTitle>In phiếu chỉ định</DialogTitle>
          <DialogDescription>
            Chọn đợt và loại chỉ định cần in (mặc định in tất cả), xem trước rồi bấm In.
          </DialogDescription>
        </DialogHeader>

        <div className="grid gap-4 md:grid-cols-[280px_minmax(0,1fr)]">
          <div className="space-y-4">
            {rounds.length > 1 && (
              <div className="space-y-2">
                <p className="text-sm font-semibold">Đợt chỉ định</p>
                {rounds.map((r) => (
                  <label key={r.id} className="flex items-center gap-2 text-sm">
                    <Checkbox
                      checked={roundIds.includes(r.id)}
                      onCheckedChange={(v) => toggleRound(r.id, !!v)}
                    />
                    Đợt #{r.round_no}
                    <span className="text-xs text-muted-foreground">
                      ({r.lab_orders.length + r.rad_orders.length} dịch vụ)
                    </span>
                  </label>
                ))}
              </div>
            )}

            <div className="space-y-2">
              <p className="text-sm font-semibold">Loại chỉ định</p>
              {isLoading ? (
                <Loader2 className="h-4 w-4 animate-spin" aria-label="Đang tải" />
              ) : groups.length === 0 ? (
                <p className="text-sm text-muted-foreground">Không có chỉ định nào.</p>
              ) : (
                groups.map((g) => (
                  <div key={g.key} className="rounded-md border p-2">
                    <label className="flex items-center gap-2 text-sm font-medium">
                      <Checkbox
                        checked={!unchecked.has(g.key)}
                        onCheckedChange={(v) => toggleGroup(g.key, !!v)}
                        data-testid={`cls-print-group-${g.key}`}
                      />
                      {g.label}
                      <span className="ml-auto text-xs text-muted-foreground">{g.items.length}</span>
                    </label>
                    <ul className="mt-1 space-y-0.5 pl-6 text-xs text-muted-foreground">
                      {g.items.map((it) => (
                        <li key={it.id}>
                          {it.name}
                          {roundIds.length > 1 && it.round_no ? ` · đợt ${it.round_no}` : ""}
                        </li>
                      ))}
                    </ul>
                  </div>
                ))
              )}
              <p className="text-xs text-muted-foreground">
                Sẽ in <span className="font-semibold text-foreground">{selectedCount}</span> chỉ định trên 1 phiếu.
              </p>
            </div>
          </div>

          <div className="min-h-[60vh] rounded-md border bg-muted/30">
            {loadingPdf ? (
              <div className="flex h-[60vh] items-center justify-center gap-2 text-sm text-muted-foreground">
                <Loader2 className="h-4 w-4 animate-spin" /> Đang tạo bản xem trước...
              </div>
            ) : pdfUrl ? (
              <iframe
                ref={iframeRef}
                src={pdfUrl}
                title="Xem trước phiếu chỉ định"
                className="h-[60vh] w-full rounded-md"
                data-testid="cls-print-preview"
              />
            ) : (
              <div className="flex h-[60vh] items-center justify-center text-sm text-muted-foreground">
                Chọn ít nhất một loại chỉ định để xem trước.
              </div>
            )}
          </div>
        </div>

        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)}>
            Đóng
          </Button>
          {pdfUrl && !loadingPdf && (
            <a href={pdfUrl} download="phieu-chi-dinh.pdf" className="inline-flex h-9 items-center gap-1.5 rounded-lg border px-3 text-sm font-medium hover:bg-accent">
              <Download className="h-4 w-4" aria-hidden="true" />
              Tải PDF
            </a>
          )}
          <Button onClick={handlePrint} disabled={!pdfUrl || loadingPdf} data-testid="cls-print-submit">
            <Printer className="mr-1 h-4 w-4" />
            In phiếu
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

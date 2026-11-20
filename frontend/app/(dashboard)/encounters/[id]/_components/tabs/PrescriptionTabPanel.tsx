"use client";

import Link from "next/link";
import { History } from "lucide-react";
import { PrescriptionForm, splitCancelNote } from "@/components/domain/PrescriptionForm";
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";

interface Props {
  encounterId: string;
  patientId: string;
}

const isCancelledStatus = (s?: string | null) => String(s ?? "").toUpperCase().startsWith("CANCEL");

export function PrescriptionTabPanel({ encounterId, patientId }: Props) {
  // HIS-015: uu tien don con hieu luc (khong bi huy) - sau khi huy va ke don moi thi tab phai
  // mo don moi, khong quay lai don da huy; neu chi con don da huy thi coi nhu chua co don
  // (hien nut Ke don moi) thay vi mo lai don da huy.
  // Ban cu lay page_size=1 -> data[0] la don da huy -> bac si bi ket (khong co nut ke don moi).
  const { data } = usePrescriptions({ encounter_id: encounterId, page_size: 50 });
  const all = data?.data ?? [];
  const existingId = all.find((p) => !isCancelledStatus(p.status))?.id;
  const cancelled = all.filter((p) => isCancelledStatus(p.status));

  return (
    <div className="space-y-4">
      <PrescriptionForm
        encounterId={encounterId}
        patientId={patientId}
        existingPrescriptionId={existingId}
        hasCancelledHistory={cancelled.length > 0}
      />

      {cancelled.length > 0 && (
        // Lich su don da huy: van xem duoc, mac dinh thu gon.
        <details className="rounded-md border bg-muted/30 px-3 py-2" data-testid="cancelled-prescriptions">
          <summary className="cursor-pointer select-none text-sm font-medium text-muted-foreground flex items-center gap-1">
            <History className="h-4 w-4" />
            Đơn thuốc đã hủy ({cancelled.length})
          </summary>
          <ul className="mt-2 space-y-1.5">
            {cancelled.map((p) => {
              const { cancelReason } = splitCancelNote(p.note);
              const at = p.created_at ? new Date(p.created_at).toLocaleString("vi-VN") : "";
              return (
                <li key={p.id} className="text-xs flex flex-wrap items-center gap-x-2">
                  <Link href={`/prescriptions/${p.id}`} className="font-medium text-primary hover:underline">
                    Đơn #{p.id.slice(0, 8)}
                  </Link>
                  {at && <span className="text-muted-foreground">{at}</span>}
                  <span className="text-destructive">Đã hủy{cancelReason ? ` — ${cancelReason}` : ""}</span>
                </li>
              );
            })}
          </ul>
        </details>
      )}
    </div>
  );
}

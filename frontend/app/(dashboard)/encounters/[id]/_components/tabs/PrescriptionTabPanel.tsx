"use client";

import { PrescriptionForm } from "@/components/domain/PrescriptionForm";
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";

interface Props {
  encounterId: string;
  patientId: string;
}

export function PrescriptionTabPanel({ encounterId, patientId }: Props) {
  // HIS-015: uu tien don con hieu luc (khong bi huy) - sau khi huy va ke don moi thi tab phai
  // mo don moi, khong quay lai don da huy; neu chi con don da huy thi coi nhu chua co don
  // (hien nut Ke don moi) thay vi mo lai don da huy.
  const { data } = usePrescriptions({ encounter_id: encounterId, page_size: 20 });
  const existingId = data?.data?.find(
    (p) => !String(p.status ?? "").toUpperCase().startsWith("CANCEL")
  )?.id;
  return (
    <PrescriptionForm
      encounterId={encounterId}
      patientId={patientId}
      existingPrescriptionId={existingId}
    />
  );
}

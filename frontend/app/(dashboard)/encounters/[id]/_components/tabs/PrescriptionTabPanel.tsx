"use client";

import { PrescriptionForm } from "@/components/domain/PrescriptionForm";
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";

interface Props {
  encounterId: string;
  patientId: string;
}

export function PrescriptionTabPanel({ encounterId, patientId }: Props) {
  // HIS-015: uu tien don con hieu luc (khong CANCELLED) - sau khi huy va ke don moi thi
  // tab phai mo don moi, khong quay lai don da huy.
  const { data } = usePrescriptions({ encounter_id: encounterId, page_size: 20 });
  const list = data?.data ?? [];
  const existingId = (list.find((p) => p.status !== "CANCELLED") ?? list[0])?.id;
  return (
    <PrescriptionForm
      encounterId={encounterId}
      patientId={patientId}
      existingPrescriptionId={existingId}
    />
  );
}

"use client";

import { PrescriptionForm } from "@/components/domain/PrescriptionForm";
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";

interface Props {
  encounterId: string;
  patientId: string;
}

export function PrescriptionTabPanel({ encounterId, patientId }: Props) {
  // HIS-015: bo qua don da huy -> sau khi Huy don bac si ke duoc don moi.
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

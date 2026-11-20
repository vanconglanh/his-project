"use client";

import { useMemo } from "react";
import { cn } from "@/lib/utils";
import { useVitalSigns } from "@/lib/hooks/use-vital-signs";
import { mergeVitals } from "@/lib/utils/vital-merge";
import { PatientIdentityCard } from "@/components/domain/PatientIdentityCard";
import { VitalSignsSummaryCard } from "@/components/domain/VitalSignsSummaryCard";
import { AllergyAlertCard } from "@/components/domain/AllergyAlertCard";
import { MedicalHistoryCard } from "@/components/domain/MedicalHistoryCard";
import { PatientVisitHistoryCard } from "@/components/domain/PatientVisitHistoryCard";
import { usePatient, useAllergies } from "@/lib/hooks/use-patients";
import { usePermissions } from "@/lib/hooks/use-permissions";
import type { EncounterDetailResponse } from "@/lib/api/types";

export interface EncounterPatientSidebarProps {
  encounter: EncounterDetailResponse;
  variant?: "desktop" | "drawer";
  onOpenVitalDrawer: () => void;
  onOpenVitalForm: () => void;
  onOpenTimeline: () => void;
  onNavigateHistoryTab: () => void;
  canEdit: boolean;
}

export function EncounterPatientSidebar({
  encounter,
  variant = "desktop",
  onOpenVitalDrawer,
  onOpenVitalForm,
  onOpenTimeline,
  onNavigateHistoryTab,
  canEdit,
}: EncounterPatientSidebarProps) {
  const patientId = encounter.patient_id;
  const { data: patient } = usePatient(patientId);
  const { data: allergies, isLoading: allergiesLoading } = useAllergies(patientId);
  // BM-61: Lễ tân (le_tan) không được xem sinh hiệu và chẩn đoán lâm sàng
  const { has, roles } = usePermissions();
  const isLeTan = roles.some((r) => r === "le_tan" || r.toLowerCase().includes("letan") || r.toLowerCase().includes("le tan"));
  const canViewClinical = !isLeTan || has("encounter.clinical_view");

  // HIS-003: hien 1 bo sinh hieu hien hanh = gia tri moi nhat cua TUNG chi so (gop tat ca lan
  // nhap/sua), khong chi lan nhap cuoi cung (lan cuoi co the chi sua 1-2 chi so).
  const { data: vitalList } = useVitalSigns(canViewClinical ? encounter.id : "");
  const merged = useMemo(() => {
    const fallback: object[] = [
      ...((encounter.vital_signs ?? []) as object[]),
      ...(encounter.vital_signs_latest ? [encounter.vital_signs_latest as object] : []),
    ];
    return mergeVitals(vitalList ?? fallback);
  }, [vitalList, encounter.vital_signs, encounter.vital_signs_latest]);

  return (
    <div className={cn("space-y-4", variant === "drawer" && "pt-2")}>
      <PatientIdentityCard
        fullName={patient?.full_name ?? encounter.patient_summary?.full_name ?? "Bệnh nhân"}
        patientCode={patient?.code}
        gender={patient?.gender ?? encounter.patient_summary?.gender}
        dob={patient?.date_of_birth}
        yearOfBirth={encounter.patient_summary?.year_of_birth}
        avatarUrl={patient?.avatar_url}
        phone={patient?.phone ?? encounter.patient_summary?.phone}
        bhytCardNo={patient?.bhyt_card_no}
        bhytValidTo={patient?.bhyt_valid_to}
        doctorName={encounter.doctor_name}
        roomName={encounter.room_name}
        reasonForVisit={encounter.reason_for_visit}
      />

      {/* BM-61: ẩn sinh hiệu với lễ tân không có quyền xem lâm sàng */}
      {canViewClinical && (
        <VitalSignsSummaryCard
          merged={merged}
          onViewHistory={onOpenVitalDrawer}
          onAddNew={canEdit ? onOpenVitalForm : undefined}
        />
      )}

      <AllergyAlertCard
        allergies={allergies}
        isLoading={allergiesLoading}
        onViewDetail={onNavigateHistoryTab}
      />

      <MedicalHistoryCard
        summary={patient?.allergies_summary}
        bloodType={patient?.blood_type}
        onViewDetail={onNavigateHistoryTab}
      />

      <PatientVisitHistoryCard
        patientId={patientId}
        currentEncounterId={encounter.id}
        onViewTimeline={onOpenTimeline}
      />
    </div>
  );
}

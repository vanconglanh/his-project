"use client";

import { useProvinces, useWardsByProvince } from "@/lib/hooks/use-catalog";
import { useCodeItems } from "@/lib/hooks/use-codes";
import { useEmr } from "@/lib/hooks/use-emr";
import { useEmergencyContacts, usePatient } from "@/lib/hooks/use-patients";
import { CUSTOMER_SOURCE_LABELS } from "@/lib/constants/code-labels";
import { formatDateTime, formatDob } from "@/lib/utils/format";
import type { EncounterDetailResponse } from "@/lib/api/types";

/** Thông tin hành chính chỉ xem của màn khám (nguồn: hồ sơ bệnh nhân). */
export function usePatientAdminInfo(encounter: EncounterDetailResponse) {
  const { data: patient } = usePatient(encounter.patient_id);
  const { data: contacts } = useEmergencyContacts(encounter.patient_id);
  const { data: emr } = useEmr(encounter.id);
  const types = useCodeItems("PATIENT_TYPE");
  const sources = useCodeItems("CUSTOMER_SOURCE", CUSTOMER_SOURCE_LABELS);
  const { data: provinces } = useProvinces();
  const province = provinces?.find((p) => p.code === patient?.address?.province_code);
  const { data: wards } = useWardsByProvince(province?.code);
  // Cùng quy tắc bản in: giữ nguyên ô nhập, chỉ nối đơn vị hành chính chưa có
  const address = [wards?.find((w) => w.code === patient?.address?.ward_code)?.name_with_type, province?.name_with_type].reduce<string>(
    (line, u) => (!u || line.toLowerCase().includes(u.toLowerCase()) ? line : line ? `${line}, ${u}` : u),
    patient?.address?.street ?? "",
  );
  const relative = contacts?.[0] ?? patient?.guardians?.[0];
  const gender = patient?.gender ?? encounter.patient_summary?.gender;

  let age = "";
  if (patient?.date_of_birth) {
    const d = new Date(patient.date_of_birth);
    const now = new Date();
    let years = now.getFullYear() - d.getFullYear();
    if (!patient.dob_year_only && (now.getMonth() < d.getMonth() || (now.getMonth() === d.getMonth() && now.getDate() < d.getDate()))) years -= 1;
    if (Number.isFinite(years)) age = `${years} tuổi`;
  }

  const referralDx = emr?.structured_values?.chan_doan_noi_gioi_thieu;
  const more: [string, string | null | undefined][] = [
    ["Người nhà báo tin", relative?.full_name],
    ["SĐT người nhà", relative?.phone],
    ["Đến khám lúc", formatDateTime(encounter.started_at ?? encounter.created_at)],
    ["Nơi giới thiệu", patient?.customer_source ? (sources[patient.customer_source] ?? patient.customer_source) : "Tự đến"],
  ];
  if (typeof referralDx === "string" && referralDx.trim()) more.push(["Chẩn đoán nơi giới thiệu", referralDx]);

  return {
    name: patient?.full_name ?? encounter.patient_summary?.full_name ?? "Bệnh nhân",
    gender,
    genderText: gender === "MALE" ? "Nam" : gender === "FEMALE" ? "Nữ" : "",
    dob: patient?.date_of_birth ? formatDob(patient.date_of_birth, patient.dob_year_only) : "",
    age,
    ethnicity: patient?.ethnicity,
    nationality: patient?.nationality === "VN" ? "Việt Nam" : patient?.nationality,
    phone: patient?.phone ?? encounter.patient_summary?.phone,
    address,
    patientType: patient?.patient_type ? (types[patient.patient_type] ?? patient.patient_type) : "",
    receptionNote: patient?.reception_note,
    more,
  };
}

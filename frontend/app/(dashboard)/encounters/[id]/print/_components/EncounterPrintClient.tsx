"use client";

import { useEncounter } from "@/lib/hooks/use-encounters";
import { useEmr } from "@/lib/hooks/use-emr";
import { OUTPATIENT_TEMPLATE_ID } from "../../_components/tabs/Bv01Section";
import { useQuery } from "@tanstack/react-query";
import { getClinicLetterhead } from "@/lib/api/tenant-letterhead";
import { ClinicPrintHeader } from "@/components/domain/ClinicPrintHeader";
import apiClient from "@/lib/api/client";
import { Skeleton } from "@/components/ui/skeleton";
import { Button } from "@/components/ui/button";
import { format } from "date-fns";
import { vi } from "date-fns/locale";
import { Printer, ArrowLeft } from "lucide-react";
import Link from "next/link";
import { toast } from "sonner";
import { useState } from "react";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";

const ENCOUNTER_TYPE_LABELS: Record<string, string> = {
  FIRST_VISIT: "Khám mới",
  FOLLOW_UP: "Tái khám",
  EMERGENCY: "Cấp cứu",
  CONSULTATION: "Hội chẩn",
};

const DIAGNOSIS_TYPE_LABELS: Record<string, string> = {
  PRIMARY: "Chính",
  SECONDARY: "Kèm theo",
};

interface Props {
  encounterId: string;
}

export default function EncounterPrintClient({ encounterId }: Props) {
  const { data: encounter, isLoading } = useEncounter(encounterId);
  const { data: emr } = useEmr(encounterId);
  const canPrint = emr?.template_id === OUTPATIENT_TEMPLATE_ID;
  const [missingFields, setMissingFields] = useState<string[] | null>(null);
  const [printing, setPrinting] = useState(false);

  // In Bệnh án ngoại trú (MS 15/BV-01) từ PDF backend. Thiếu trường bắt buộc -> 422, hiện rõ từng trường.
  const printOutpatientRecord = async () => {
    const { printPdfBlobChecked, PdfApiError } = await import("@/lib/utils/printPdfBlob");
    const url = `${apiClient.defaults.baseURL}/encounters/${encounterId}/emr/pdf`;
    setPrinting(true);
    try {
      await printPdfBlobChecked(url);
    } catch (err) {
      if (err instanceof PdfApiError && err.code === "PRINT_REQUIRED_FIELDS_MISSING") {
        const fields = (err.details?.missing_fields as string[] | undefined) ?? [];
        setMissingFields(fields.length ? fields : [err.message]);
      } else {
        toast.error(err instanceof Error ? err.message : "Tải bệnh án PDF thất bại");
      }
    } finally {
      setPrinting(false);
    }
  };
  // Letterhead chuẩn diaB (logo/tên/địa chỉ phòng khám) — GET /tenants/me/letterhead
  const { data: letterhead } = useQuery({
    queryKey: ["tenant", "letterhead"],
    queryFn: getClinicLetterhead,
    staleTime: 300_000,
  });

  if (isLoading) {
    return (
      <div className="p-6 space-y-4">
        <Skeleton className="h-8 w-64" />
        <Skeleton className="h-4 w-full" />
        <Skeleton className="h-4 w-3/4" />
        <Skeleton className="h-40 w-full" />
      </div>
    );
  }

  if (!encounter) {
    return (
      <div className="p-6 text-center">
        <p className="text-muted-foreground">Không tìm thấy lượt khám</p>
        <Link href="/encounters">
          <Button variant="outline" className="mt-4 gap-2">
            <ArrowLeft className="h-4 w-4" />
            Quay lại
          </Button>
        </Link>
      </div>
    );
  }

  const patient = encounter.patient_summary;
  const vital = encounter.vital_signs_latest as Record<string, number> | null | undefined;

  return (
    <>
      {/* Print controls — hidden when printing */}
      <div className="print:hidden flex items-center gap-3 px-6 py-4 border-b bg-background sticky top-0 z-10">
        <Link href={`/encounters/${encounterId}`}>
          <Button variant="outline" size="sm" className="gap-2">
            <ArrowLeft className="h-4 w-4" />
            Quay lại
          </Button>
        </Link>
        <Button size="sm" className="gap-2" disabled={printing || !canPrint} onClick={printOutpatientRecord}>
          <Printer className="h-4 w-4" />
          {printing ? "Đang tạo bản in..." : "In bệnh án ngoại trú"}
        </Button>
        {!canPrint && (
          <span className="text-sm text-muted-foreground">
            Chỉ in được bệnh án đã lưu bằng mẫu Bệnh án ngoại trú (TT32).
          </span>
        )}
      </div>

      {/* A4 print content */}
      <div className="print-page mx-auto max-w-[794px] bg-white text-sm leading-relaxed print:max-w-none">
        {/* Letterhead chuẩn diaB (logo + thông tin phòng khám, đồng bộ header PDF backend) */}
        <ClinicPrintHeader
          letterhead={letterhead}
          meta={<p>Mã lượt khám: {encounter.id}</p>}
        />

        <div className="p-[15mm] pt-6 print:p-0 print:pt-6">
          <div className="text-center mb-6">
            <h1 className="text-xl font-bold uppercase tracking-wide">
              PHIẾU KHÁM BỆNH
            </h1>
          </div>

          <hr className="border-gray-300 mb-5" />

        {/* Patient info */}
        <section className="mb-5">
          <h2 className="text-sm font-semibold uppercase tracking-wide text-gray-600 mb-2">
            Thông tin bệnh nhân
          </h2>
          <div className="grid grid-cols-2 gap-x-8 gap-y-1">
            <InfoRow label="Họ và tên" value={patient?.full_name} />
            <InfoRow label="Năm sinh" value={patient?.year_of_birth?.toString()} />
            <InfoRow label="Giới tính" value={patient?.gender} />
            <InfoRow label="Điện thoại" value={patient?.phone} />
          </div>
        </section>

        {/* Encounter info */}
        <section className="mb-5">
          <h2 className="text-sm font-semibold uppercase tracking-wide text-gray-600 mb-2">
            Thông tin lượt khám
          </h2>
          <div className="grid grid-cols-2 gap-x-8 gap-y-1">
            <InfoRow
              label="Ngày khám"
              value={
                encounter.started_at
                  ? format(new Date(encounter.started_at), "HH:mm, dd/MM/yyyy", { locale: vi })
                  : "—"
              }
            />
            <InfoRow label="Bác sĩ khám" value={encounter.doctor_name ?? "Chưa phân công"} />
            <InfoRow label="Phòng khám" value={encounter.room_name ?? "—"} />
            <InfoRow
              label="Loại khám"
              value={ENCOUNTER_TYPE_LABELS[encounter.encounter_type] ?? encounter.encounter_type}
            />
            <InfoRow label="Lý do khám" value={encounter.reason_for_visit} />
            {encounter.chief_complaint && (
              <InfoRow label="Lý do chính" value={encounter.chief_complaint} />
            )}
          </div>
        </section>

        {/* Vital signs */}
        {vital && Object.keys(vital).length > 0 && (
          <section className="mb-5">
            <h2 className="text-sm font-semibold uppercase tracking-wide text-gray-600 mb-2">
              Sinh hiệu
            </h2>
            <div className="grid grid-cols-3 gap-x-8 gap-y-1">
              {vital.heart_rate_bpm != null && (
                <InfoRow label="Mạch" value={`${vital.heart_rate_bpm} lần/phút`} />
              )}
              {vital.bp_systolic != null && vital.bp_diastolic != null && (
                <InfoRow label="Huyết áp" value={`${vital.bp_systolic}/${vital.bp_diastolic} mmHg`} />
              )}
              {vital.temperature_c != null && (
                <InfoRow label="Nhiệt độ" value={`${vital.temperature_c} °C`} />
              )}
              {vital.weight_kg != null && (
                <InfoRow label="Cân nặng" value={`${vital.weight_kg} kg`} />
              )}
              {vital.height_cm != null && (
                <InfoRow label="Chiều cao" value={`${vital.height_cm} cm`} />
              )}
              {vital.spo2_percent != null && (
                <InfoRow label="SpO2" value={`${vital.spo2_percent}%`} />
              )}
            </div>
          </section>
        )}

        {/* Diagnoses */}
        {encounter.diagnoses && encounter.diagnoses.length > 0 && (
          <section className="mb-5">
            <h2 className="text-sm font-semibold uppercase tracking-wide text-gray-600 mb-2">
              Chẩn đoán
            </h2>
            <table className="w-full text-sm border-collapse">
              <thead>
                <tr className="border-b border-gray-200">
                  <th className="text-left py-1 pr-4 font-medium text-gray-600 w-24">Loại</th>
                  <th className="text-left py-1 pr-4 font-medium text-gray-600 w-24">Mã ICD-10</th>
                  <th className="text-left py-1 font-medium text-gray-600">Tên bệnh</th>
                </tr>
              </thead>
              <tbody>
                {encounter.diagnoses.map((d) => (
                  <tr key={d.id} className="border-b border-gray-100">
                    <td className="py-1 pr-4 text-gray-600">
                      {DIAGNOSIS_TYPE_LABELS[d.type] ?? d.type}
                    </td>
                    <td className="py-1 pr-4 font-mono">{d.icd10_code}</td>
                    <td className="py-1">{d.name}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        )}

          {/* Footer */}
          <div className="mt-10 pt-4 border-t border-gray-200">
            <div className="flex justify-end">
              <div className="text-center">
                <p className="text-xs text-gray-500">
                  In lúc {format(new Date(), "HH:mm, dd/MM/yyyy", { locale: vi })}
                </p>
                <p className="text-xs text-gray-400 mt-1">diaB — Hệ thống quản lý phòng khám</p>
              </div>
            </div>
          </div>
        </div>
      </div>

      <style>{`
        @media print {
          @page { size: A4 portrait; margin: 15mm; }
          body { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        }
      `}</style>
      <Dialog open={missingFields !== null} onOpenChange={(o) => !o && setMissingFields(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Chưa thể in bệnh án</DialogTitle>
            <DialogDescription>
              Hồ sơ bệnh nhân còn thiếu các trường bắt buộc dưới đây. Vui lòng bổ sung rồi in lại.
            </DialogDescription>
          </DialogHeader>
          <ul className="list-disc pl-5 text-sm space-y-1">
            {missingFields?.map((f) => (
              <li key={f} className="font-medium text-destructive">{f}</li>
            ))}
          </ul>
          {missingFields?.some((f) => f.startsWith("Giới tính")) && (
            <p className="text-xs text-muted-foreground">
              Bệnh án theo mẫu MS 15/BV-01 chỉ có ô Nam / Nữ: hãy chọn Nam hoặc Nữ trong hồ sơ bệnh nhân.
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setMissingFields(null)}>Đóng</Button>
            <Link href={`/patients/${encounter.patient_id}/edit`}>
              <Button>Mở hồ sơ bệnh nhân</Button>
            </Link>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}

function InfoRow({ label, value }: { label: string; value?: string | null }) {
  return (
    <div className="flex gap-2 py-0.5">
      <span className="text-gray-500 min-w-[110px] flex-shrink-0">{label}:</span>
      <span className="font-medium whitespace-pre-wrap">{value ?? "—"}</span>
    </div>
  );
}

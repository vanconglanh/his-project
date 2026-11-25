"use client";

import { Check, ClipboardList, FileText, FlaskConical, Pill } from "lucide-react";
import { AllergyAlertCard } from "@/components/domain/AllergyAlertCard";
import { PatientVisitHistoryCard } from "@/components/domain/PatientVisitHistoryCard";
import { useEmr } from "@/lib/hooks/use-emr";
import { useEncounterCls } from "@/lib/hooks/use-encounter-cls";
import { usePatientAdminInfo } from "@/lib/hooks/use-patient-admin-info";
import { useAllergies } from "@/lib/hooks/use-patients";
import { useFollowUp } from "@/lib/hooks/use-follow-up";
import { dateVn, weekdayVn } from "@/lib/utils/follow-up";
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";
import { useEmrFormStore } from "@/lib/stores/emr-form-store";
import { checkOutpatient, parseIcdLine } from "@/lib/utils/emr-outpatient";
import { formatVnDate, formatVnTime } from "@/lib/utils/encounter-format";
import { icdLines } from "@/lib/utils/icd-lines";
import { prescribedTreatment } from "@/lib/utils/prescribed-treatment";
import { cn } from "@/lib/utils";
import type { EncounterDetailResponse } from "@/lib/api/types";

interface Props {
  encounter: EncounterDetailResponse;
  canViewClinical: boolean;
  /** Mục lục bệnh án chỉ hiện ở tab Bệnh án */
  showToc: boolean;
  onGoSection: (sectionId: string) => void;
  onViewAllergies: () => void;
  onOpenTimeline: () => void;
}

export function EncounterLeftColumn({ encounter, canViewClinical, showToc, onGoSection, onViewAllergies, onOpenTimeline }: Props) {
  const admin = usePatientAdminInfo(encounter);
  const { data: allergies, isLoading } = useAllergies(encounter.patient_id);
  return (
    <div className="space-y-4 rounded-2xl bg-muted/40 p-3 [font-family:var(--font-roboto),var(--font-sans)]">
      {admin.receptionNote?.trim() && (
        <div className="rounded-xl border border-amber-300 bg-amber-50 p-3 text-sm text-amber-950 dark:border-amber-800 dark:bg-amber-950 dark:text-amber-100" data-testid="enc-reception-note">
          <p className="mb-1 flex items-center gap-1.5 text-[13px] font-semibold"><FileText className="h-4 w-4" aria-hidden="true" />Ghi chú gửi bệnh</p>
          <p className="whitespace-pre-line break-words">{admin.receptionNote}</p>
        </div>
      )}
      {/* Không có trong thiết kế nhưng là cảnh báo an toàn: chỉ hiện khi bệnh nhân có dị ứng */}
      {!!allergies?.length && <AllergyAlertCard allergies={allergies} isLoading={isLoading} onViewDetail={onViewAllergies} />}
      {canViewClinical && <VisitSummaryCard encounter={encounter} />}
      <PatientVisitHistoryCard patientId={encounter.patient_id} currentEncounterId={encounter.id} onViewTimeline={onOpenTimeline} />
      {canViewClinical && showToc && <RecordToc encounter={encounter} onGo={onGoSection} />}
    </div>
  );
}

/** Tóm tắt lần lưu gần nhất của lượt khám đang mở; chưa lưu lần nào thì không hiện. */
function VisitSummaryCard({ encounter }: { encounter: EncounterDetailResponse }) {
  const { data: emr } = useEmr(encounter.id);
  const { data: rx } = usePrescriptions({ encounter_id: encounter.id, page_size: 50 });
  const cls = useEncounterCls(encounter.id);
  const { data: followUp } = useFollowUp(encounter.id);
  if (!emr) return null;
  const v = emr.structured_values ?? {};
  const str = (k: string) => (typeof v[k] === "string" ? (v[k] as string) : "");
  const main = str("chan_doan_ra_vien_icd");
  const dx = [
    ...(main ? [{ code: main, name: str("chan_doan_ra_vien_ten"), kind: "chính" }] : []),
    ...icdLines(v.chan_doan_ra_vien_phu).map(parseIcdLine).map((l) => ({ ...l, kind: "phụ" })),
  ];
  const frozen = emr.signed_at ? v.don_thuoc_luc_ky : undefined;
  const drugs = (typeof frozen === "string" ? frozen : prescribedTreatment(rx?.data ?? [])).split("\n").filter(Boolean);
  return (
    <div className="space-y-2 rounded-xl border bg-card p-3 text-sm" data-testid="enc-visit-summary">
      <div>
        <p className="flex items-center gap-1.5 text-[13px] font-semibold text-primary"><ClipboardList className="h-4 w-4" aria-hidden="true" />Tóm tắt lần khám</p>
        {emr.updated_at && <p className="text-xs text-muted-foreground">Lưu gần nhất {formatVnTime(emr.updated_at)} · {formatVnDate(emr.updated_at)}</p>}
      </div>
      {dx.length > 0 && <Group title="CHẨN ĐOÁN (ICD)">{dx.map((d, i) => (
        <li key={i} className="flex gap-2">{d.code && <span className="h-fit shrink-0 rounded bg-primary/10 px-1.5 text-xs text-primary [font-family:var(--font-viga)]">{d.code}</span>}<span>{d.name} ({d.kind})</span></li>
      ))}</Group>}
      {cls.orders.length > 0 && <Group title="CHỈ ĐỊNH">{cls.orders.map((o) => <li key={o.id} className="flex gap-2"><FlaskConical className="mt-0.5 h-3.5 w-3.5 shrink-0 text-primary" aria-hidden="true" />{o.name}</li>)}</Group>}
      {drugs.length > 0 && <Group title="THUỐC ĐÃ XỬ TRÍ">{drugs.map((d) => <li key={d} className="flex gap-2"><Pill className="mt-0.5 h-3.5 w-3.5 shrink-0 text-primary" aria-hidden="true" />{d}</li>)}</Group>}
      {followUp?.saved && followUp.is_enabled && <Group title="TÁI KHÁM"><li>{dateVn(followUp.follow_up_date)} · {weekdayVn(followUp.follow_up_date)}</li></Group>}
    </div>
  );
}

function Group({ title, children }: { title: string; children: React.ReactNode }) {
  return <div><p className="mb-1 text-[11px] font-semibold text-muted-foreground">{title}</p><ul className="space-y-1">{children}</ul></div>;
}

function RecordToc({ encounter, onGo }: { encounter: EncounterDetailResponse; onGo: (id: string) => void }) {
  const live = useEmrFormStore((s) => s.live[encounter.id]);
  if (!live?.isOutpatient) return null;
  const c = checkOutpatient(live.values, encounter.diagnoses.some((d) => d.type === "PRIMARY"));
  const hasChief = !!live.chiefComplaint.trim();
  const items: { id: string; label: string; state: "ok" | "miss" | "none"; sub?: string }[] = [
    { id: "top", label: "I. Hành chính", sub: "Cố định ở đầu trang", state: "ok" },
    { id: "emr-sec-ly-do", label: "II. Lý do đến khám", state: hasChief ? "ok" : "miss" },
    { id: "emr-sec-iii", label: "III. Hỏi bệnh", state: c.missingHistory ? "miss" : "ok" },
    { id: "emr-sec-iv", label: "IV. Khám bệnh", state: c.missingMainDiagnosis ? "miss" : "ok" },
    { id: "emr-sec-v", label: "V. Tổng kết ra viện", state: "none" },
  ];
  return (
    <nav aria-label="Mục bệnh án" className="space-y-1" data-testid="enc-toc">
      <p className="px-2 text-xs font-semibold text-muted-foreground">MỤC BỆNH ÁN · THEO PHIẾU IN</p>
      {items.map((it) => (
        <button key={it.id} type="button" onClick={() => onGo(it.id)} className="flex min-h-10 w-full items-center gap-2 rounded-lg border border-transparent px-3 py-1.5 text-left text-sm hover:border-border hover:bg-card">
          <span className="flex-1">{it.label}{it.sub && <span className="block text-[11px] text-muted-foreground">{it.sub}</span>}</span>
          <span
            aria-label={it.state === "ok" ? "Đủ" : it.state === "miss" ? "Thiếu trường bắt buộc" : "Không bắt buộc"}
            className={cn("flex h-5 w-5 shrink-0 items-center justify-center rounded-full text-xs font-bold",
              it.state === "ok" && "bg-[#23C559] text-white", it.state === "miss" && "border border-[#F86F6F] bg-[#FFE9E9] text-[#AF0000]",
              it.state === "none" && "border border-dashed border-[#BFC6C6]")}
          >
            {it.state === "ok" ? <Check className="h-3 w-3" aria-hidden="true" /> : it.state === "miss" ? "!" : null}
          </span>
        </button>
      ))}
    </nav>
  );
}

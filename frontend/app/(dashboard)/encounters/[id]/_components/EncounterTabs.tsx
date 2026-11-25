"use client";

import {
  CalendarClock,
  ClipboardCheck,
  FileText,
  FlaskConical,
  HeartPulse,
  Paperclip,
  Pill,
  Stethoscope,
} from "lucide-react";
import { useState } from "react";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { cn } from "@/lib/utils";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { EncounterSaveAllButton } from "@/components/domain/EncounterToolbar";
import { isNursingRole } from "@/lib/utils/roles";
import { EmrTabPanel } from "./tabs/EmrTabPanel";
import { HistoryTabPanel } from "./tabs/HistoryTabPanel";
import { ClsOrderTabPanel } from "./tabs/ClsOrderTabPanel";
import { ClsResultTabPanel } from "./tabs/ClsResultTabPanel";
import { DiagnosisTabPanel } from "./tabs/DiagnosisTabPanel";
import { PrescriptionTabPanel } from "./tabs/PrescriptionTabPanel";
import { FollowUpTabPanel } from "./tabs/FollowUpTabPanel";
import { FileTabPanel } from "./tabs/FileTabPanel";
import type { DiagnosisType, EncounterDetailResponse, Icd10Response } from "@/lib/api/types";

// Thứ tự theo thiết kế; Tiền sử và Chẩn đoán chưa có trong thiết kế nhưng chức năng chưa có chỗ khác nên để cuối
export const ENCOUNTER_TAB_VALUES = [
  "emr",
  "cls-orders",
  "prescription",
  "cls-results",
  "followup",
  "files",
  "diagnosis",
  "history",
] as const;

export type EncounterTabValue = (typeof ENCOUNTER_TAB_VALUES)[number];

export function isEncounterTabValue(v: string | null): v is EncounterTabValue {
  return !!v && (ENCOUNTER_TAB_VALUES as readonly string[]).includes(v);
}

// BM-05 (Lark Bug-Feedback): role Dieu duong/KTV tren man "Kham benh" CHI duoc thay 3 tab
// nghiep vu cua ho (tao/xem chi dinh CLS + tep tin) - cac tab con lai (Benh an, Tien su,
// Chan doan, Don thuoc, Tai kham) thuoc pham vi Bac si nen an hoan toan.
export const NURSING_VISIBLE_TABS: readonly EncounterTabValue[] = ["cls-orders", "cls-results", "files"];

const TAB_META: Record<
  EncounterTabValue,
  { icon: React.ElementType; long: string; short: string }
> = {
  emr: { icon: FileText, long: "Bệnh án", short: "Bệnh án" },
  history: { icon: HeartPulse, long: "Tiền sử", short: "Tiền sử" },
  // BM-11 (Lark Bug-Feedback): doi ten tab "Can lam sang" -> "Chi dinh" de phan
  // anh dung pham vi (tab nay dung de tao/quan ly dot CHI DINH XN/CDHA, khong
  // phai xem ket qua lam sang) - tab "Ket qua CLS" ben canh moi la noi xem KQ.
  "cls-orders": { icon: FlaskConical, long: "Chỉ định", short: "Chỉ định" },
  "cls-results": { icon: ClipboardCheck, long: "Kết quả CLS", short: "Kết quả" },
  diagnosis: { icon: Stethoscope, long: "Chẩn đoán", short: "Chẩn đoán" },
  prescription: { icon: Pill, long: "Xử trí thuốc", short: "Xử trí thuốc" },
  followup: { icon: CalendarClock, long: "Tái khám", short: "Tái khám" },
  files: { icon: Paperclip, long: "Tập tin", short: "Tập tin" },
};

const TRIGGER_CLASS =
  "min-h-[44px] gap-2 rounded-none border-b-2 border-transparent px-4 " +
  "data-[state=active]:border-primary data-[state=active]:text-primary " +
  "data-[state=active]:bg-transparent data-[state=active]:shadow-none " +
  "focus-visible:ring-2 focus-visible:ring-[color:var(--focus-ring)]";

export interface TabBadge {
  text: string;
  tone: "gray" | "brand" | "amber";
}

const BADGE_TONE: Record<TabBadge["tone"], string> = {
  gray: "bg-[#EAEDEE] text-slate-700 dark:bg-slate-700 dark:text-slate-100",
  brand: "bg-primary text-primary-foreground",
  amber: "border border-amber-300 bg-amber-50 text-amber-900 dark:bg-amber-950 dark:text-amber-200",
};

export interface EncounterTabsProps {
  encounter: EncounterDetailResponse;
  value: EncounterTabValue;
  onValueChange: (v: EncounterTabValue) => void;
  canEdit: boolean;
  counters?: Partial<Record<EncounterTabValue, TabBadge[]>>;
  onAddDiagnosis: (item: Icd10Response, type: DiagnosisType) => void;
  onDeleteDiagnosis: (id: string) => void;
}

export function EncounterTabs({
  encounter,
  value,
  onValueChange,
  canEdit,
  counters,
  onAddDiagnosis,
  onDeleteDiagnosis,
}: EncounterTabsProps) {
  const { roles } = usePermissions();
  const isNursing = isNursingRole(roles);
  const visibleTabValues = isNursing ? NURSING_VISIBLE_TABS : ENCOUNTER_TAB_VALUES;

  // HIS-006: KHONG unmount tab khi chuyen tab (truoc day Radix unmount TabsContent khong active
  // -> mat sach du lieu dang nhap). Tab chi mount lan dau khi duoc mo (tranh tai het API luc vao
  // trang), sau do giu nguyen va chi an bang CSS.
  const [visited, setVisited] = useState<ReadonlySet<EncounterTabValue>>(
    // Tab Bệnh án luôn nạp: mục lục và hộp thoại Kết thúc khám đọc nội dung đang nhập
    () => new Set<EncounterTabValue>(isNursing ? [value] : [value, "emr"]),
  );
  if (!visited.has(value)) setVisited(new Set(visited).add(value));
  const keep = (tab: EncounterTabValue) =>
    visited.has(tab) ? ({ forceMount: true as const, className: "data-[state=inactive]:hidden" }) : {};

  return (
    <Tabs value={value} onValueChange={(v) => onValueChange(v as EncounterTabValue)}>
      <TabsList
        className={cn(
          "sticky top-[6.9rem] z-10 flex h-auto w-full justify-start gap-1 overflow-x-auto rounded-none",
          "border-b border-border bg-card/95 p-0 backdrop-blur"
        )}
        data-tour="enc-tabs"
      >
        {visibleTabValues.map((tab) => {
          const meta = TAB_META[tab];
          const Icon = meta.icon;
          const badges = counters?.[tab] ?? [];
          return (
            <TabsTrigger key={tab} value={tab} className={TRIGGER_CLASS}>
              <Icon className="h-4 w-4" aria-hidden="true" />
              <span className="hidden xl:inline">{meta.long}</span>
              <span className="xl:hidden">{meta.short}</span>
              {badges.map((b) => (
                <span key={b.text} className={cn("rounded-full px-2 text-xs font-medium tabular-nums", BADGE_TONE[b.tone])}>
                  {b.text}
                </span>
              ))}
            </TabsTrigger>
          );
        })}
      </TabsList>

      <div className="min-h-[520px] pt-4">
        {(value === "prescription" || value === "diagnosis" || value === "history") && canEdit && (
          <div className="mb-3 flex justify-end">
            <EncounterSaveAllButton encounterId={encounter.id} canEdit={canEdit} />
          </div>
        )}
        <TabsContent value="emr" {...keep("emr")}>
          <EmrTabPanel encounterId={encounter.id} canEdit={canEdit} onGoTab={onValueChange} />
        </TabsContent>

        <TabsContent value="history" {...keep("history")}>
          <HistoryTabPanel
            encounterId={encounter.id}
            patientId={encounter.patient_id}
            canEdit={canEdit}
          />
        </TabsContent>

        <TabsContent value="cls-orders" {...keep("cls-orders")}>
          <ClsOrderTabPanel encounterId={encounter.id} canEdit={canEdit} />
        </TabsContent>

        <TabsContent value="cls-results" {...keep("cls-results")}>
          <ClsResultTabPanel encounterId={encounter.id} />
        </TabsContent>

        <TabsContent value="diagnosis" {...keep("diagnosis")}>
          <DiagnosisTabPanel
            encounterId={encounter.id}
            diagnoses={encounter.diagnoses}
            canEdit={canEdit}
            onAddSingle={onAddDiagnosis}
            onDelete={onDeleteDiagnosis}
          />
        </TabsContent>

        <TabsContent value="prescription" {...keep("prescription")}>
          <PrescriptionTabPanel encounterId={encounter.id} patientId={encounter.patient_id} />
        </TabsContent>

        <TabsContent value="followup" {...keep("followup")}>
          <FollowUpTabPanel
            patientId={encounter.patient_id}
            patientName={encounter.patient_summary?.full_name ?? ""}
            doctorId={encounter.doctor_id}
            canEdit={canEdit}
          />
        </TabsContent>

        <TabsContent value="files" {...keep("files")}>
          <FileTabPanel patientId={encounter.patient_id} encounterId={encounter.id} />
        </TabsContent>
      </div>
    </Tabs>
  );
}

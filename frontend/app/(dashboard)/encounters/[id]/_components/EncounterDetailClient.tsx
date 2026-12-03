"use client";

import { EncounterUnpaidBadge } from "@/components/domain/EncounterUnpaidBadge";
import { useCallback, useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { AlertTriangle, ArrowLeft, ShieldAlert } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import {
  Sheet,
  SheetContent,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { EncounterAlertBanner } from "@/components/domain/EncounterAlertBanner";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { useAuthStore } from "@/lib/stores/auth-store";
import { EncounterLockBanner } from "@/components/domain/EncounterLockBanner";
import { EncounterToolbar } from "@/components/domain/EncounterToolbar";
import { EncounterTimeline } from "@/components/domain/EncounterTimeline";
import { EncounterAmendDialog } from "@/components/domain/EncounterAmendDialog";
import { EmrSignDialog } from "@/components/domain/EmrSignDialog";
import { EncounterFixedSection } from "@/components/domain/EncounterFixedSection";
import { EncounterLeftColumn } from "@/components/domain/EncounterLeftColumn";
import { FinishEncounterDialog, type FinishCheck } from "@/components/domain/FinishEncounterDialog";
import { VitalSignsHistoryDrawer } from "@/components/domain/VitalSignsHistoryDrawer";
import { VitalSignsForm } from "@/components/domain/VitalSignsForm";
import { InBodyImportPanel } from "@/components/domain/InBodyImportPanel";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import {
  EncounterTabs,
  isEncounterTabValue,
  NURSING_VISIBLE_TABS,
  type EncounterTabValue,
  type TabBadge,
} from "./EncounterTabs";
import { isNursingRole } from "@/lib/utils/roles";
import {
  useAddDiagnosis,
  useCloseEncounter,
  useCreateEncounterAddendum,
  useDeleteDiagnosis,
  useEncounter,
  useEncounterLockState,
  useStartEncounter,
} from "@/lib/hooks/use-encounters";
import { useEmr, useSignEmr } from "@/lib/hooks/use-emr";
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";
import { useCreateVitalSigns, useVitalSigns } from "@/lib/hooks/use-vital-signs";
import { mergeVitals, mergedToFormDefaults } from "@/lib/utils/vital-merge";
import type { VitalSignsRequest } from "@/lib/api/types";
import { useEncounterCls } from "@/lib/hooks/use-encounter-cls";
import { useInlineVitals } from "@/lib/hooks/use-inline-vitals";
import { saveEmrNow, useEmrFormStore } from "@/lib/stores/emr-form-store";
import { checkOutpatient, recordHasIcd } from "@/lib/utils/emr-outpatient";
import {
  useReassignTicket,
  useReceptionQueue,
  useResumeTicket,
  useWaitClsTicket,
} from "@/lib/hooks/use-reception";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { ClsPrintDialog } from "@/components/domain/cls/ClsPrintDialog";
import { RxPrintDialog } from "@/components/domain/prescriptions/RxPrintDialog";
import { useClsRounds } from "@/lib/hooks/use-cls-rounds";
import { useFollowUp } from "@/lib/hooks/use-follow-up";
import { ConfirmChoiceDialog } from "@/components/domain/ConfirmChoiceDialog";
import { dirtySavers, MANUAL_SAVE_KEYS } from "@/lib/stores/encounter-draft-store";
import { toast } from "sonner";
import { OUTPATIENT_TEMPLATE_ID } from "./tabs/Bv01Section";
import type { DiagnosisType, Icd10Response } from "@/lib/api/types";

function readSeen(key: string): ReadonlySet<string> {
  if (typeof window === "undefined") return new Set();
  try {
    return new Set(JSON.parse(localStorage.getItem(key) ?? "[]") as string[]);
  } catch {
    return new Set();
  }
}

interface Props {
  encounterId: string;
}

export function EncounterDetailClient({ encounterId }: Props) {
  const router = useRouter();
  const pathname = usePathname();
  const searchParams = useSearchParams();
  const { has, roles, isSuperAdmin } = usePermissions();
  const currentUserId = useAuthStore((s) => s.user?.id);
  // BM-05: Dieu duong/KTV chi duoc vao 3 tab nghiep vu cua ho tren man Kham benh -
  // mac dinh vao thang "Chi dinh" (cls-orders) thay vi "Benh an" (emr, thuoc pham vi Bac si).
  const isNursing = isNursingRole(roles);

  const { data: encounter, isLoading, error: encounterError } = useEncounter(encounterId);
  const { data: emrForPrint } = useEmr(encounterId);
  // Toa đã lưu nhưng chưa ký số: thuốc vẫn vào bệnh án, chỉ nhắc ký toa
  const { data: prescriptionList } = usePrescriptions({ encounter_id: encounterId, page_size: 50 });
  const draftRxCount = (prescriptionList?.data ?? []).filter((p) => p.status === "DRAFT" && p.items.length > 0).length;
  const { data: lockState } = useEncounterLockState(encounterId);
  const cls = useEncounterCls(encounterId);
  const { data: followUp } = useFollowUp(encounterId);
  const live = useEmrFormStore((s) => s.live[encounterId]);
  const setShowErrors = useEmrFormStore((s) => s.setShowErrors);
  const { data: queue } = useReceptionQueue();

  const startEncounter = useStartEncounter(encounterId);
  const closeEncounter = useCloseEncounter(encounterId);
  const addDiagnosis = useAddDiagnosis(encounterId);
  const deleteDiagnosis = useDeleteDiagnosis(encounterId);
  const createAddendum = useCreateEncounterAddendum(encounterId);
  const signEmr = useSignEmr(encounterId);
  const createVital = useCreateVitalSigns(encounterId);
  const reassignTicket = useReassignTicket();
  const waitClsTicket = useWaitClsTicket();
  const resumeTicket = useResumeTicket();

  const [sheetOpen, setSheetOpen] = useState(false);
  const [finishOpen, setFinishOpen] = useState(false);
  const [printing, setPrinting] = useState<"cls" | "rx" | null>(null);
  const { data: clsRounds } = useClsRounds(encounterId);
  const [unsaved, setUnsaved] = useState<{ kind: "print" | "finish"; labels: string[]; run: () => void } | null>(null);
  const [finishing, setFinishing] = useState(false);
  const [timelineOpen, setTimelineOpen] = useState(false);
  const [vitalDrawerOpen, setVitalDrawerOpen] = useState(false);
  const [vitalFormOpen, setVitalFormOpen] = useState(false);
  // HIS-003: "Ghi sinh hieu" prefill gia tri lan do gan nhat cua luot kham (CO/dieu duong
  // da nhap) de bac si bo sung/sua - luu thanh 1 lan do MOI (BE chi cho nguoi nhap sua
  // ban ghi cua chinh ho), giu nguyen ban ghi goc cua CO.
  // HIS-003 (feedback 2): prefill = BO SINH HIEU HIEN HANH (gia tri moi nhat cua tung chi so,
  // gop moi lan nhap), "Ghi sinh hiệu" la sua/bo sung vao bo nay.
  const { data: vitalList } = useVitalSigns(encounterId);
  const vitalDefaults = useMemo<Partial<VitalSignsRequest> | undefined>(() => {
    if (!vitalList || vitalList.length === 0) return undefined;
    return mergedToFormDefaults(mergeVitals(vitalList));
  }, [vitalList]);

  const handleVitalSubmit = useCallback(
    async (data: VitalSignsRequest) => {
      await createVital.mutateAsync(data);
      setVitalFormOpen(false);
    },
    [createVital]
  );
  const [signDialogOpen, setSignDialogOpen] = useState(false);
  const [amendDialogOpen, setAmendDialogOpen] = useState(false);

  const tabParam = searchParams.get("tab");
  const requestedTab: EncounterTabValue = isEncounterTabValue(tabParam) ? tabParam : "emr";
  // BM-05: neu Dieu duong/KTV co ?tab= tro toi tab khong thuoc pham vi (vd go tay URL),
  // ep ve tab dau tien duoc phep thay vi de lot vao tab an.
  // Mẫu khác TT32 không có ô chọn ICD nên còn tab Chẩn đoán; bệnh án TT32 đã ký từ trước mà chưa có mã nào cũng cần lối nhập
  const hasPrimary = !!encounter?.diagnoses.some((d) => d.type === "PRIMARY");
  const showDiagnosis =
    !!live && (!!emrForPrint || !!live.templateId) &&
    (!live.isOutpatient || (!!emrForPrint?.signed_at && !hasPrimary && !recordHasIcd(live.values)));
  const activeTab: EncounterTabValue =
    isNursing && !(NURSING_VISIBLE_TABS as readonly string[]).includes(requestedTab)
      ? NURSING_VISIBLE_TABS[0]
      : requestedTab === "diagnosis" && !showDiagnosis ? "emr" : requestedTab;

  // Deep-link tab: dùng replace để KHÔNG tạo history entry rác
  const handleTabChange = useCallback(
    (v: EncounterTabValue) => {
      // Rời tab lưu thủ công: tự lưu, không hỏi. Lưu lỗi thì dữ liệu vẫn còn trong tab.
      for (const s of dirtySavers(encounterId, [...MANUAL_SAVE_KEYS, "followup"])) {
        const fail = () => toast.error(`Chưa lưu được tab ${s.label}. Vui lòng kiểm tra lại.`);
        s.save().then((ok) => { if (!ok) fail(); }).catch(fail);
      }
      router.replace(`${pathname}?tab=${v}`, { scroll: false });
    },
    [encounterId, pathname, router]
  );

  /** Vé tiếp đón tương ứng (BE chưa gắn ticket_id vào encounter → dò theo bệnh nhân trong hàng đợi hôm nay) */
  const ticket = useMemo(() => {
    if (!encounter) return undefined;
    return (queue ?? []).find(
      (t) =>
        t.patient_id === encounter.patient_id &&
        !["DONE", "CANCELLED", "SKIPPED"].includes(t.status)
    );
  }, [queue, encounter]);

  const isDone = encounter?.status === "DONE";
  const isLocked = lockState?.is_locked ?? isDone;
  // BM-57: bac si chi duoc sua benh an ca cua chinh minh; admin sua duoc moi ca.
  // Ca chua gan bac si (doctor_id rong) van cho sua (chua co chu ca).
  const isOtherDoctorCase =
    !!encounter?.doctor_id &&
    !!currentUserId &&
    String(encounter.doctor_id) !== String(currentUserId) &&
    !isSuperAdmin;
  const canEdit =
    encounter?.status === "IN_PROGRESS" && !isLocked && !isOtherDoctorCase;

  // BM-61: lễ tân không xem sinh hiệu và nội dung lâm sàng
  const isLeTan = roles.some((r) => r === "le_tan" || r.toLowerCase().includes("letan") || r.toLowerCase().includes("le tan"));
  const canViewClinical = !isLeTan || has("encounter.clinical_view");
  const vitalFallback = useMemo<object[]>(
    () => [...((encounter?.vital_signs ?? []) as object[]), ...(encounter?.vital_signs_latest ? [encounter.vital_signs_latest as object] : [])],
    [encounter?.vital_signs, encounter?.vital_signs_latest],
  );
  const inlineVitals = useInlineVitals(encounterId, vitalFallback, canViewClinical);

  // Kết quả CLS bác sĩ chưa mở xem: ghi nhớ theo người dùng trên máy đang dùng
  const seenKey = `cls-seen:${currentUserId ?? ""}:${encounterId}`;
  const [seen, setSeen] = useState<ReadonlySet<string>>(() => readSeen(seenKey));
  const resultKey = cls.resultIds.join(",");
  useEffect(() => {
    if (activeTab !== "cls-results" || !resultKey) return;
    const next = new Set([...readSeen(seenKey), ...resultKey.split(",")]);
    try {
      localStorage.setItem(seenKey, JSON.stringify([...next]));
    } catch {
      /* trình duyệt chặn lưu: chỉ mất ghi nhớ đã xem */
    }
    setSeen(next);
  }, [activeTab, resultKey, seenKey]);

  const counters = useMemo<Partial<Record<EncounterTabValue, TabBadge[]>>>(() => {
    const gray = (n: number): TabBadge[] => (n > 0 ? [{ text: String(n), tone: "gray" }] : []);
    const fresh = cls.resultIds.filter((id) => !seen.has(id)).length;
    const drugs = (prescriptionList?.data ?? [])
      .filter((p) => !String(p.status).toUpperCase().startsWith("CANCEL"))
      .reduce((n, p) => n + p.items.length, 0);
    return {
      "cls-orders": gray(cls.orders.length),
      prescription: gray(drugs),
      "cls-results": [
        ...(fresh > 0 ? [{ text: `${fresh} mới`, tone: "brand" as const }] : []),
        ...(cls.pending.count > 0 ? [{ text: `Chờ ${cls.pending.count}`, tone: "amber" as const }] : []),
      ],
      followup: gray(followUp?.saved && followUp.is_enabled ? 1 : 0),
    };
  }, [cls, seen, prescriptionList, followUp]);

  const goSection = useCallback((id: string) => {
    if (activeTab !== "emr") handleTabChange("emr");
    setTimeout(() => {
      if (id === "top") document.querySelector("main")?.scrollTo({ top: 0, behavior: "smooth" });
      else document.getElementById(id)?.scrollIntoView({ behavior: "smooth", block: "start" });
    }, 150);
  }, [activeTab, handleTabChange]);

  const handleAddDiagnosis = useCallback(
    (item: Icd10Response, type: DiagnosisType) => {
      addDiagnosis.mutate({ icd10_code: item.code, type, note: undefined });
    },
    [addDiagnosis]
  );

  if (isLoading) {
    return (
      <div className="space-y-4 p-4">
        <Skeleton className="h-14 w-full" />
        <div className="grid grid-cols-12 gap-4">
          <div className="col-span-12 space-y-4 lg:col-span-4 xl:col-span-3">
            {[1, 2, 3, 4].map((i) => (
              <Skeleton key={i} className="h-28 w-full" />
            ))}
          </div>
          <Skeleton className="col-span-12 h-[520px] lg:col-span-8 xl:col-span-9" />
        </div>
      </div>
    );
  }

  // HIS-002: luot kham da phan cho bac si khac -> backend tra 403, hien thong bao than thien.
  const encounterStatus = (encounterError as { response?: { status?: number } } | null)?.response?.status;
  if (!encounter && encounterStatus === 403) {
    return (
      <div className="flex flex-col items-center gap-4 py-20 text-center" data-testid="encounter-forbidden">
        <ShieldAlert className="h-12 w-12 text-amber-500" aria-hidden="true" />
        <div className="space-y-1">
          <p className="text-lg font-semibold">Lượt khám này đã được phân cho bác sĩ khác</p>
          <p className="text-sm text-muted-foreground">
            Bạn chỉ xem được lượt khám của mình hoặc bệnh nhân đang chờ chưa phân bác sĩ.
            Nếu cần hỗ trợ ca này, vui lòng liên hệ quản trị viên hoặc bác sĩ phụ trách.
          </p>
        </div>
        <Link href="/encounters">
          <Button>Về danh sách khám bệnh</Button>
        </Link>
      </div>
    );
  }

  if (!encounter) {
    return (
      <div className="flex flex-col items-center gap-4 py-20">
        <AlertTriangle className="h-12 w-12 text-muted-foreground" aria-hidden="true" />
        <p className="text-muted-foreground">Không tải được thông tin lượt khám</p>
        <div className="flex gap-2">
          <Button variant="outline" onClick={() => router.refresh()}>
            Thử lại
          </Button>
          <Link href="/encounters">
            <Button variant="outline">Quay lại danh sách</Button>
          </Link>
        </div>
      </div>
    );
  }

  const patientName = encounter.patient_summary?.full_name ?? "Bệnh nhân";
  const isWaitingCls = ticket?.status === "WAITING_CLS";

  // Kiểm tra trước khi kết thúc khám
  const isOutpatientRecord = live ? live.isOutpatient : emrForPrint?.template_id === OUTPATIENT_TEMPLATE_ID;
  const recordValues = live?.values ?? emrForPrint?.structured_values ?? {};
  const primaries = encounter.diagnoses.filter((d) => d.type === "PRIMARY");
  const isEmrSigned = encounter.has_emr_signed || !!emrForPrint?.signed_at;
  const hasChief = !!(live ? live.chiefComplaint : encounter.chief_complaint || encounter.reason_for_visit || "").trim();
  const closeThenGo = (id: string) => {
    setFinishOpen(false);
    goSection(id);
  };
  const checks: FinishCheck[] = [];
  if (!hasChief) checks.push({ level: "block", title: "Thiếu: Lý do đến khám", desc: "Nhập lý do đến khám", action: live?.isOutpatient && !isEmrSigned ? { label: "Điền ngay", onClick: () => closeThenGo("emr-sec-ly-do") } : undefined });
  if (isOutpatientRecord) {
    const c = checkOutpatient(recordValues, primaries.length > 0);
    if (c.missingHistory) checks.push({ level: "block", title: "Thiếu: Quá trình bệnh lý", desc: "Nhập quá trình bệnh lý" });
    if (c.missingMainDiagnosis && !(isEmrSigned && recordHasIcd(recordValues))) checks.push({ level: "block", title: "Thiếu: Chẩn đoán chính", desc: "Chọn chẩn đoán chính kèm mã ICD" });
    if (checks.length === 0) checks.push({ level: "ok", title: "Đủ các mục bắt buộc để in bệnh án" });
    if (c.summaryEmpty && !isEmrSigned)
      checks.push({ level: "warn", title: "Chưa điền Tổng kết ra viện", desc: "Không chặn · vẫn kết thúc khám được.", action: { label: "Điền ngay", onClick: () => closeThenGo("emr-sec-v") } });
  } else {
    if (!emrForPrint && !live) checks.push({ level: "block", title: "Thiếu: Bệnh án", desc: "Chưa có bệnh án để ký số" });
    if (primaries.length === 0) checks.push({ level: "block", title: "Thiếu: Chẩn đoán chính", desc: "Thêm chẩn đoán chính ở tab Chẩn đoán" });
    if (checks.length === 0) checks.push({ level: "ok", title: "Đủ các mục bắt buộc" });
  }
  if (primaries.length > 1 && !(isOutpatientRecord && recordHasIcd(recordValues))) checks.push({ level: "block", title: `Đang có ${primaries.length} chẩn đoán chính`, desc: isOutpatientRecord ? "Chọn chẩn đoán chính trong bệnh án" : "Chỉ giữ đúng 1 ở tab Chẩn đoán" });
  if (draftRxCount > 0 && !isEmrSigned)
    checks.push({ level: "warn", title: `Còn ${draftRxCount} toa chưa ký số`, desc: "Thuốc vẫn vào bệnh án. Toa chưa ký thì chưa gửi được Đơn thuốc quốc gia và chưa cấp phát." });
  if (cls.pending.count > 0) checks.push({ level: "warn", title: `Đang chờ ${cls.pending.count} kết quả cận lâm sàng`, desc: "Không chặn kết thúc khám." });

  // In / Kết thúc khám khi tab lưu thủ công còn thay đổi: hỏi Huỷ / Không lưu / Lưu và tiếp tục
  const openTab = (url: string) => {
    window.open(url, "_blank");
  };
  const guardUnsaved = (kind: "print" | "finish", run: () => void) => {
    const labels = dirtySavers(encounterId, MANUAL_SAVE_KEYS).map((s) => s.label);
    if (labels.length === 0) run();
    else setUnsaved({ kind, labels, run });
  };
  const saveThenRun = async () => {
    if (!unsaved) return;
    for (const s of dirtySavers(encounterId, MANUAL_SAVE_KEYS)) {
      const ok = await s.save().catch(() => false);
      if (!ok) {
        toast.error(`Chưa lưu được tab ${s.label}. Vui lòng kiểm tra lại.`);
        setUnsaved(null);
        return;
      }
    }
    unsaved.run();
    setUnsaved(null);
  };

  const confirmFinish = async () => {
    if (isEmrSigned) {
      if (!(await saveEmrNow(encounterId))) return;
      closeEncounter.mutate(undefined, { onSuccess: () => setFinishOpen(false) });
      return;
    }
    setFinishing(true);
    try {
      // Lưu bản mới nhất trước khi ký; lưu lỗi thì không ký
      if (await saveEmrNow(encounterId)) {
        setFinishOpen(false);
        setSignDialogOpen(true);
      }
    } finally {
      setFinishing(false);
    }
  };

  return (
    <div className="space-y-4">
      <div className="flex items-center gap-2 text-sm text-muted-foreground">
        <Link href="/encounters" className="flex items-center gap-1 hover:text-foreground">
          <ArrowLeft className="h-4 w-4" aria-hidden="true" />
          Khám bệnh
        </Link>
        <span>/</span>
        <span className="font-medium text-foreground">{patientName}</span>
        <EncounterUnpaidBadge encounterId={encounter.id} />
      </div>

      <EncounterToolbar
        encounterId={encounter.id}
        status={encounter.status}
        patientName={patientName}
        roomId={encounter.room_id}
        roomName={encounter.room_name}
        isWaitingCls={isWaitingCls}
        hasTicket={!!ticket}
        canEdit={!!canEdit}
        isPending={
          startEncounter.isPending ||
          closeEncounter.isPending ||
          reassignTicket.isPending ||
          waitClsTicket.isPending ||
          resumeTicket.isPending
        }
        onStart={() => startEncounter.mutate()}
        onWaitForCls={() => {
          if (ticket) waitClsTicket.mutate({ ticketId: ticket.id });
        }}
        onResume={() => {
          if (ticket) resumeTicket.mutate({ ticketId: ticket.id });
        }}
        onFinish={() => {
          guardUnsaved("finish", () => {
            setShowErrors(encounterId, true);
            setFinishOpen(true);
          });
        }}
        onTransferRoom={(roomId) => {
          if (ticket)
            reassignTicket.mutate({
              ticketId: ticket.id,
              body: { room_id: roomId, reason: "Bác sĩ chuyển phòng từ màn khám bệnh" },
            });
        }}
        canPrintEncounter={emrForPrint?.template_id === OUTPATIENT_TEMPLATE_ID && !!emrForPrint?.signed_at}
        onPrintEncounter={() => guardUnsaved("print", () => openTab(`/encounters/${encounterId}/print`))}
        onPrintCls={() => guardUnsaved("print", () => setPrinting("cls"))}
        onPrintRx={() => guardUnsaved("print", () => setPrinting("rx"))}
      />

      {isLocked && (
        <EncounterLockBanner
          finishedAt={lockState?.finished_at ?? encounter.finished_at}
          closedByName={lockState?.locked_by_name}
          amendmentCount={lockState?.amendment_count}
          canAmend={lockState?.can_amend ?? has("encounter.amend")}
          onAmend={() => setAmendDialogOpen(true)}
        />
      )}

      {encounter.alert_over_12h && encounter.started_at && (
        <EncounterAlertBanner
          hoursOpen={(Date.now() - new Date(encounter.started_at).getTime()) / 3_600_000}
          startedAt={encounter.started_at}
        />
      )}

      {/* BM-57: canh bao khi mo ca cua bac si khac - benh an bi khoa chi doc */}
      {isOtherDoctorCase && encounter.status === "IN_PROGRESS" && (
        <Alert className="border-amber-300 bg-amber-50 text-amber-900 dark:border-amber-900 dark:bg-amber-950/40 dark:text-amber-200 [&>svg]:text-amber-600">
          <AlertTriangle className="h-4 w-4" />
          <AlertTitle>Lượt khám của bác sĩ khác</AlertTitle>
          <AlertDescription>
            Đây là lượt khám do bác sĩ khác phụ trách. Bạn chỉ được xem, không thể
            chỉnh sửa bệnh án hay chỉ định. Vui lòng liên hệ bác sĩ phụ trách hoặc
            quản trị viên nếu cần thay đổi.
          </AlertDescription>
        </Alert>
      )}

      <div className="lg:grid lg:grid-cols-[300px_minmax(0,1fr)] lg:gap-5">
        <aside className="hidden lg:block">
          <div className="sticky top-12 max-h-[calc(100vh-9rem)] overflow-y-auto pr-1">
            <EncounterLeftColumn
              encounter={encounter}
              showToc={activeTab === "emr"}
              canViewClinical={canViewClinical}
              onGoSection={goSection}
              onViewAllergies={() => router.push(`/patients/${encounter.patient_id}`)}
              onOpenTimeline={() => setTimelineOpen(true)}
            />
          </div>
        </aside>

        <section className="min-w-0 space-y-3">
          <EncounterFixedSection
            encounter={encounter}
            vitals={inlineVitals}
            canViewClinical={canViewClinical}
            canEditVitals={!!canEdit}
            onOpenVitalHistory={() => setVitalDrawerOpen(true)}
            onOpenVitalImport={() => setVitalFormOpen(true)}
          />
          <Button variant="outline" size="sm" className="lg:hidden" onClick={() => setSheetOpen(true)}>
            Ghi chú, tóm tắt và lịch sử khám
          </Button>
          <EncounterTabs
            encounter={encounter}
            value={activeTab}
            onValueChange={handleTabChange}
            canEdit={!!canEdit}
            showDiagnosis={showDiagnosis}
            counters={counters}
            onAddDiagnosis={handleAddDiagnosis}
            onDeleteDiagnosis={(id) => deleteDiagnosis.mutate(id)}
          />
        </section>
      </div>

      {/* Cột trái — drawer cho tablet dọc */}
      <Sheet open={sheetOpen} onOpenChange={setSheetOpen}>
        <SheetContent side="right" className="overflow-y-auto px-6 pb-6 sm:max-w-xl">
          <SheetHeader>
            <SheetTitle>Thông tin lượt khám</SheetTitle>
          </SheetHeader>
          <EncounterLeftColumn
            encounter={encounter}
            showToc={activeTab === "emr"}
            canViewClinical={canViewClinical}
            onGoSection={(id) => {
              setSheetOpen(false);
              goSection(id);
            }}
            onViewAllergies={() => router.push(`/patients/${encounter.patient_id}`)}
            onOpenTimeline={() => setTimelineOpen(true)}
          />
        </SheetContent>
      </Sheet>

      {/* Timeline lượt khám — tra cứu, không chiếm 1 tab ngang */}
      <Sheet open={timelineOpen} onOpenChange={setTimelineOpen}>
        <SheetContent side="right" className="overflow-y-auto px-6 pb-6 sm:max-w-xl">
          <SheetHeader>
            <SheetTitle>Diễn biến lượt khám</SheetTitle>
          </SheetHeader>
          <div className="mt-4">
            <EncounterTimeline encounterId={encounterId} />
          </div>
        </SheetContent>
      </Sheet>

      <VitalSignsHistoryDrawer
        encounterId={encounterId}
        open={vitalDrawerOpen}
        onClose={() => setVitalDrawerOpen(false)}
      />

      {/* Ghi sinh hiệu — form nhập mới cho bệnh nhân đang khám */}
      <Sheet open={vitalFormOpen} onOpenChange={setVitalFormOpen}>
        <SheetContent side="right" className="overflow-y-auto px-6 pb-6 sm:max-w-xl">
          <SheetHeader>
            <SheetTitle>Ghi sinh hiệu</SheetTitle>
          </SheetHeader>
          <div className="mt-4">
            {vitalFormOpen && (
              <Tabs defaultValue="manual">
                <TabsList>
                  <TabsTrigger value="manual">Nhập tay</TabsTrigger>
                  <TabsTrigger value="inbody">Nhập từ máy InBody (PDF)</TabsTrigger>
                </TabsList>
                <TabsContent value="manual" className="mt-4">
                  <VitalSignsForm
                    defaultValues={vitalDefaults}
                    onSubmit={handleVitalSubmit}
                    isLoading={createVital.isPending}
                  />
                </TabsContent>
                <TabsContent value="inbody" className="mt-4">
                  {encounter && (
                    <InBodyImportPanel
                      patientId={encounter.patient_id}
                      encounterId={encounterId}
                      onSaved={() => setVitalFormOpen(false)}
                    />
                  )}
                </TabsContent>
              </Tabs>
            )}
          </div>
        </SheetContent>
      </Sheet>

      <ClsPrintDialog
        encounterId={encounterId}
        rounds={clsRounds?.rounds ?? []}
        initialRoundIds={[]}
        open={printing === "cls"}
        onOpenChange={(o) => !o && setPrinting(null)}
      />
      <RxPrintDialog encounterId={encounterId} open={printing === "rx"} onOpenChange={(o) => !o && setPrinting(null)} />

      <ConfirmChoiceDialog
        open={!!unsaved}
        onOpenChange={(o) => !o && setUnsaved(null)}
        title="Còn thay đổi chưa lưu"
        description={`Tab ${unsaved?.labels.join(", ") ?? ""} còn thay đổi chưa lưu. Lưu trước khi ${unsaved?.kind === "print" ? "in" : "kết thúc khám"}?`}
        choices={[
          {
            label: "Không lưu",
            variant: "outline",
            onClick: () => {
              // Kết thúc khám: bỏ thay đổi để không bị lưu nhầm về sau. In: giữ thay đổi trên màn hình, in bản đã lưu.
              if (unsaved?.kind === "finish") dirtySavers(encounterId, MANUAL_SAVE_KEYS).forEach((s) => s.discard());
              unsaved?.run();
              setUnsaved(null);
            },
          },
          { label: unsaved?.kind === "print" ? "Lưu và in" : "Lưu và kết thúc", onClick: saveThenRun },
        ]}
      />

      <FinishEncounterDialog
        open={finishOpen}
        onOpenChange={setFinishOpen}
        checks={checks}
        isSigned={isEmrSigned}
        isLoading={finishing || closeEncounter.isPending}
        onConfirm={confirmFinish}
      />

      <EmrSignDialog
        open={signDialogOpen}
        onClose={() => setSignDialogOpen(false)}
        isLoading={signEmr.isPending}
        warning={
          draftRxCount > 0 && emrForPrint?.template_id === OUTPATIENT_TEMPLATE_ID
            ? `Còn ${draftRxCount} toa chưa ký số. Thuốc đã lưu vẫn vào mục "Đã xử trí", nhưng toa chưa ký thì chưa gửi được Đơn thuốc quốc gia và chưa cấp phát.`
            : undefined
        }
        onSign={(sigData, certId) => {
          signEmr.mutate(
            { signature_data: sigData, certificate_id: certId },
            {
              onSuccess: () => {
                setSignDialogOpen(false);
                closeEncounter.mutate();
              },
            }
          );
        }}
      />

      <EncounterAmendDialog
        open={amendDialogOpen}
        onOpenChange={setAmendDialogOpen}
        isPending={createAddendum.isPending}
        onSubmit={(body) =>
          createAddendum.mutate(body, { onSuccess: () => setAmendDialogOpen(false) })
        }
      />
    </div>
  );
}

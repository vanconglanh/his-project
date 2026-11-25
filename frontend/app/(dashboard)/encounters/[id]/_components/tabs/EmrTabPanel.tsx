"use client";

import { useCallback, useEffect, useMemo, useState, useRef } from "react";
import { CheckCircle, Eye, Loader2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import apiClient from "@/lib/api/client";
import { updateEncounter } from "@/lib/api/encounters";
import { OutpatientRecordForm } from "@/components/emr/OutpatientRecordForm";
import { useEncounter } from "@/lib/hooks/use-encounters";
import { useEncounterCls } from "@/lib/hooks/use-encounter-cls";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { registerEmrSave, useEmrFormStore } from "@/lib/stores/emr-form-store";
import { withClsSummary } from "@/lib/utils/emr-outpatient";
import { getErrorMessage } from "@/lib/utils/errors";
import { fetchPdfBlobChecked } from "@/lib/utils/printPdfBlob";
import { Bv01Section, OUTPATIENT_TEMPLATE_ID, hasBv01Leftover } from "./Bv01Section";
import { EmrEditor } from "@/components/domain/EmrEditor";
import { EmrTemplateSelector } from "@/components/domain/EmrTemplateSelector";
import { DynamicFormRenderer, validateRequiredFields } from "@/components/emr/DynamicFormRenderer";
import { HisStatusBadge } from "@/components/ui/status-badge";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { useEmr, useEmrTemplates } from "@/lib/hooks/use-emr";
import { useFollowUp } from "@/lib/hooks/use-follow-up";
import { withFollowUpLine } from "@/lib/utils/follow-up";
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";
import { prescribedTreatment } from "@/lib/utils/prescribed-treatment";
import { useEncounterSaver } from "@/lib/stores/encounter-draft-store";
import { formatVnTime } from "@/lib/utils/encounter-format";
import type { EmrFormSchema, EmrTemplateResponse } from "@/lib/api/types";

interface Props {
  encounterId: string;
  canEdit: boolean;
  onGoTab: (tab: "cls-orders" | "cls-results" | "prescription") => void;
}

/** UTC -> ngày giờ Việt Nam (yyyy-MM-dd) */
function vnDate(iso?: string | null): string | undefined {
  if (!iso) return undefined;
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? undefined : d.toLocaleDateString("en-CA", { timeZone: "Asia/Ho_Chi_Minh" });
}

export function EmrTabPanel({ encounterId, canEdit, onGoTab }: Props) {
  const { isSuperAdmin } = usePermissions();
  const { data: encounter, refetch: refetchEncounter } = useEncounter(encounterId);
  const cls = useEncounterCls(encounterId);
  const { data: emr } = useEmr(encounterId);
  const { data: templates } = useEmrTemplates();
  const [selectedTemplateId, setSelectedTemplateId] = useState<string | undefined>();
  const [lastSaved, setLastSaved] = useState<Date | null>(null);

  // Bác sĩ chọn mẫu mới trong phiên khám này -> nạp structured_json của
  // chính mẫu đó (KHÔNG dùng schema_snapshot cũ). Nếu chưa chọn mẫu nào
  // trong phiên này thì dùng schema_snapshot đã lưu trên bệnh án hiện hành.
  // BM-35 (tiep, Lark Bug-Feedback): truoc day schema cua mau MOI chon lay tu 1 API fetch rieng
  // (useEmrTemplate) chay bat dong bo - co 1 khoang thoi gian ngan sau khi chon mau nhung TRUOC
  // khi fetch xong, activeSchema con null nen EmrEditor tam thoi nap templateContent (rich-text
  // lap tieu de) lam initialContent; sau khi schema ve, initialContent doi thanh undefined nhung
  // useEffect cua EmrEditor chi goi setContent khi initialContent truthy nen noi dung lap khong
  // bao gio duoc xoa - roi bi autosave luu de vao content_json. Object tra ve tu danh sach mau
  // (EmrTemplateSelector) da co san structured_json, KHONG can fetch lai - dung truc tiep de
  // loai bo hoan toan khoang ho dong bo nay.
  const [pickedTemplateThisSession, setPickedTemplateThisSession] = useState(false);
  // BM-64: chỉ hiện lỗi required sau khi bác sĩ cố save/sign lần đầu
  const [showRequiredErrors, setShowRequiredErrors] = useState(false);
  const [selectedTemplateSchema, setSelectedTemplateSchema] = useState<EmrFormSchema | null>(null);
  const [structuredValues, setStructuredValues] = useState<Record<string, unknown>>({});

  const isSigned = !!emr?.signed_at;
  const activeTemplateId = pickedTemplateThisSession && !isSigned ? selectedTemplateId : emr?.template_id ?? undefined;
  const isOutpatient = activeTemplateId === OUTPATIENT_TEMPLATE_ID;

  // Nạp lại giá trị đã lưu (structured_values) khi mở tab / dữ liệu EMR về,
  // miễn là bác sĩ chưa tự chọn mẫu khác trong phiên hiện tại.
  // BUG-01/BUG-02: CHỈ hydrate MỘT LẦN cho mỗi encounter (khi dữ liệu EMR lần đầu
  // về), KHÔNG hydrate lại trên mọi thay đổi của emr. Nếu hydrate lại mỗi lần
  // useEmr refetch (sau khi lưu, hoặc refocus cửa sổ) thì các giá trị bác sĩ đang
  // nhập dở (chưa lưu) sẽ bị ghi đè bằng dữ liệu server -> mất dữ liệu.
  const hydratedEncounterRef = useRef<string | null>(null);
  useEffect(() => {
    if (pickedTemplateThisSession) return;
    if (emr === undefined) return; // chưa có dữ liệu EMR
    if (hydratedEncounterRef.current === encounterId) return; // đã hydrate encounter này
    setStructuredValues(emr?.structured_values ?? {});
    hydratedEncounterRef.current = encounterId;
  }, [emr, encounterId, pickedTemplateThisSession]);

  // UX-01: khi đổi mẫu mà form hiện tại ĐÃ CÓ dữ liệu -> hỏi xác nhận trước khi
  // thay (tránh âm thầm mất/ẩn dữ liệu đã nhập của mẫu hiện tại).
  const [pendingTemplate, setPendingTemplate] = useState<EmrTemplateResponse | null>(null);

  const applyTemplate = useCallback((template: EmrTemplateResponse) => {
    setSelectedTemplateId(template.id);
    setSelectedTemplateSchema(template.structured_json ?? null);
    setPickedTemplateThisSession(true);
    // Chỉ giữ ô mà mẫu mới cũng có (không giữ ngầm ô của mẫu cũ)
    const keep = new Set((template.structured_json ?? []).map((f) => f.key));
    if (template.id === OUTPATIENT_TEMPLATE_ID) ["chan_doan_ra_vien_icd", "chan_doan_ra_vien_ten"].forEach((k) => keep.add(k));
    setStructuredValues((prev) => Object.fromEntries(Object.entries(prev).filter(([k]) => keep.has(k))));
    setShowRequiredErrors(false); // reset lỗi khi chọn mẫu mới
  }, []);

  // Lượt khám chưa có bệnh án: hiện sẵn mẫu Bệnh án ngoại trú. Không đánh dấu "đã sửa" nên chỉ mở xem thì không tạo bệnh án.
  const defaultTemplate = templates?.find((t) => t.id === OUTPATIENT_TEMPLATE_ID);
  useEffect(() => {
    if (emr === null && canEdit && !pickedTemplateThisSession && defaultTemplate) applyTemplate(defaultTemplate);
  }, [emr, canEdit, pickedTemplateThisSession, defaultTemplate, applyTemplate]);

  const handleTemplateSelect = useCallback((template: EmrTemplateResponse) => {
    const hasData = Object.values(structuredValues).some((v) =>
      Array.isArray(v) ? v.length > 0 : v !== undefined && v !== null && v !== "" && v !== false
    );
    if (hasData) {
      setPendingTemplate(template); // mở hộp thoại xác nhận
    } else {
      applyTemplate(template);
    }
  }, [structuredValues, applyTemplate]);

  // HIS-006: dang ky voi nut "Lưu" chung tren header; dirty = co sua chua luu.
  const [dirty, setDirty] = useState(false);
  const editorSaveRef = useRef<(() => Promise<boolean>) | null>(null);
  const autoSaveRef = useRef<(() => Promise<void>) | null>(null);
  // Giá trị gửi lưu = ô đang nhập + tóm tắt CLS tự lấy (chỉ mẫu ngoại trú)
  const saveValues = useMemo(
    () => (isOutpatient ? withClsSummary(structuredValues, cls.loadedBadges) : structuredValues),
    [isOutpatient, structuredValues, cls.loadedBadges],
  );
  const latestValuesRef = useRef(saveValues);
  useEffect(() => {
    latestValuesRef.current = saveValues;
  }, [saveValues]);

  // Lý do đến khám nằm ở lượt khám (bản in đọc từ đó), lưu cùng lúc với bệnh án
  const savedChief = encounter?.chief_complaint || encounter?.reason_for_visit || "";
  const [chiefDraft, setChiefDraft] = useState<string | null>(null);
  const chief = chiefDraft ?? savedChief;
  const saveChief = useCallback(async (): Promise<boolean> => {
    const next = chiefDraft?.trim();
    if (!next || next === savedChief) return true;
    try {
      await updateEncounter(encounterId, { chief_complaint: next });
      await refetchEncounter();
      setChiefDraft((d) => (d?.trim() === next ? null : d));
      return true;
    } catch (err) {
      toast.error(getErrorMessage(err) || "Chưa lưu được Lý do đến khám");
      return false;
    }
  }, [chiefDraft, savedChief, encounterId, refetchEncounter]);
  const handleSaved = useCallback((d: Date, sent?: Record<string, unknown>) => {
    setLastSaved(d);
    // Bác sĩ gõ tiếp trong lúc đang lưu thì vẫn còn phần chưa lưu
    if (sent === undefined || sent === latestValuesRef.current) setDirty(false);
  }, []);
  // Bệnh án tự lưu, không có nút Lưu: mẫu ngoại trú 5 giây sau lần sửa cuối, mẫu khác giữ 30 giây
  useEffect(() => {
    if (!dirty || !canEdit || isSigned) return;
    const t = setTimeout(() => {
      saveChief().then((ok) => (ok ? autoSaveRef.current?.() : undefined)).catch(() => undefined);
    }, isOutpatient ? 5_000 : 30_000);
    return () => clearTimeout(t);
  }, [dirty, canEdit, isSigned, isOutpatient, saveValues, chiefDraft, saveChief]);

  // Đã ký: lý do đến khám thuộc lượt khám (không nằm trong nội dung ký) nên lưu riêng
  useEffect(() => {
    if (!isSigned || !canEdit || chiefDraft === null) return;
    const t = setTimeout(() => { saveChief().catch(() => undefined); }, 2_000);
    return () => clearTimeout(t);
  }, [isSigned, canEdit, chiefDraft, saveChief]);

  const saveNow = useCallback(
    async () => (await saveChief()) && (editorSaveRef.current ? editorSaveRef.current() : true),
    [saveChief],
  );
  // Kết thúc khám lưu bản mới nhất rồi mới ký
  useEffect(
    () => registerEmrSave(encounterId, () => (canEdit ? (isSigned ? saveChief() : saveNow()) : Promise.resolve(true))),
    [encounterId, canEdit, isSigned, saveNow, saveChief],
  );
  const setLive = useEmrFormStore((s) => s.setLive);
  const showErrors = useEmrFormStore((s) => !!s.showErrors[encounterId]);
  useEffect(() => {
    setLive(encounterId, { isOutpatient, templateId: activeTemplateId, values: structuredValues, chiefComplaint: chief });
  }, [encounterId, isOutpatient, activeTemplateId, structuredValues, chief, setLive]);
  useEffect(() => () => setLive(encounterId, undefined), [encounterId, setLive]);
  useEncounterSaver(
    encounterId,
    "emr",
    dirty && canEdit && !isSigned,
    saveNow,
    "Bệnh án",
  );

  const handleFieldChange = useCallback((key: string, value: unknown) => {
    setStructuredValues((prev) => ({ ...prev, [key]: value }));
    setDirty(true);
  }, []);

  // Bệnh án đã ký / đã lưu trước đó: LUÔN render theo schema_snapshot của
  // chính bản ghi đó, không đọc lại structured_json hiện tại của template
  // (§5.8.2 — nguyên tắc bắt buộc, tránh sai lệch nội dung sau khi ký).
  const activeSchema = useMemo(() => {
    if (pickedTemplateThisSession && !isSigned) {
      return selectedTemplateSchema;
    }
    return emr?.schema_snapshot ?? null;
  }, [pickedTemplateThisSession, isSigned, selectedTemplateSchema, emr?.schema_snapshot]);

  const showBv01 = !isOutpatient && hasBv01Leftover(structuredValues, activeSchema);

  // Mục "Đã xử trí" của mẫu ngoại trú: thuốc chỉ hiển thị, lấy từ các toa đã lưu; đã ký bệnh án thì hiện bản chốt lúc ký
  const { data: prescriptions, isError: rxError } = usePrescriptions({ encounter_id: encounterId, page_size: 50 });
  const frozenRx = isSigned ? emr?.structured_values?.don_thuoc_luc_ky : undefined;
  const drugText = typeof frozenRx === "string" ? frozenRx : prescribedTreatment(prescriptions?.data ?? []);

  // Hẹn tái khám đã lưu: ghi một dòng vào đầu ô Hướng điều trị (bác sĩ sửa dòng này thì không ghi đè)
  const { data: followUp } = useFollowUp(encounterId, isOutpatient);
  useEffect(() => {
    if (!isOutpatient || !canEdit || isSigned || emr === undefined) return;
    if (emr !== null && hydratedEncounterRef.current !== encounterId) return;
    const next = withFollowUpLine(structuredValues, followUp);
    if (!next) return;
    setStructuredValues(next);
    setDirty(true);
  }, [isOutpatient, canEdit, isSigned, emr, encounterId, structuredValues, followUp]);

  const primary = encounter?.diagnoses?.find((d) => d.type === "PRIMARY");
  const [previewing, setPreviewing] = useState(false);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const closePreview = () => {
    if (previewUrl) URL.revokeObjectURL(previewUrl);
    setPreviewUrl(null);
  };
  const openPreview = async () => {
    setPreviewing(true);
    try {
      if (canEdit && !isSigned && !(await saveNow())) throw new Error("Chưa lưu được bệnh án");
      const blob = await fetchPdfBlobChecked(`${apiClient.defaults.baseURL}/encounters/${encounterId}/emr/pdf?preview=true`);
      setPreviewUrl(URL.createObjectURL(blob));
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Không xem trước được bản in");
    } finally {
      setPreviewing(false);
    }
  };

  // BM-64: validate trường required trước khi lưu; chỉ validate khi có schema
  const handleBeforeSave = useCallback((): boolean => {
    if (!activeSchema || activeSchema.length === 0) return true;
    // Mẫu Bệnh án ngoại trú: ô bắt buộc chỉ chặn khi ký (backend), lưu nháp vẫn được; số ngoài ngưỡng vẫn chặn
    const schema = isOutpatient ? activeSchema.map((f) => ({ ...f, required: false })) : activeSchema;
    const missing = validateRequiredFields(schema, structuredValues);
    if (missing.length > 0) {
      setShowRequiredErrors(true);
      return false;
    }
    return true;
  }, [activeSchema, structuredValues, isOutpatient]);

  const showLegacyNotice = isSigned && !emr?.schema_snapshot;

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-2">
        {canEdit && !isSigned && (
          <div data-tour="enc-emr-template">
            <EmrTemplateSelector
              onSelect={handleTemplateSelect}
              currentName={isOutpatient ? "Bệnh án ngoại trú" : templates?.find((t) => t.id === activeTemplateId)?.name}
            />
          </div>
        )}
        {isSigned && (
          <HisStatusBadge variant="done">
            {emr?.signed_by_name ? `Đã ký số — ${emr.signed_by_name}` : "Đã ký số"}
          </HisStatusBadge>
        )}
        {!isSigned && (
          <span className="ml-auto flex items-center gap-1.5 text-xs text-muted-foreground" data-testid="emr-saved-at">
            {dirty ? "Có thay đổi, sẽ tự lưu" : lastSaved ? <><CheckCircle className="h-3.5 w-3.5 text-[#23C559]" aria-hidden="true" />{`Đã lưu lúc ${formatVnTime(lastSaved.toISOString())}`}</> : emr ? null : "Chưa lưu"}
          </span>
        )}
        {isOutpatient && (
          <Button type="button" variant="outline" className={isSigned ? "ml-auto gap-1.5" : "gap-1.5"} onClick={openPreview} disabled={previewing}>
            {previewing ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" /> : <Eye className="h-4 w-4" aria-hidden="true" />}
            Xem trước bản in
          </Button>
        )}
      </div>

      {isSigned && (
        <p className="flex items-center gap-1.5 text-xs text-[color:var(--status-done)]">
          <CheckCircle className="h-3.5 w-3.5" aria-hidden="true" />
          Bệnh án đã ký số, nội dung không thể chỉnh sửa.
        </p>
      )}

      {showLegacyNotice && (
        <p className="text-xs italic text-muted-foreground">
          Bệnh án tạo trước 30/08/2026 — không có dữ liệu biểu mẫu có cấu trúc.
        </p>
      )}

      {isOutpatient && (
        <OutpatientRecordForm
          values={structuredValues}
          onValues={(next) => {
            setStructuredValues(next);
            setDirty(true);
          }}
          chiefComplaint={chief}
          onChiefComplaint={(x) => {
            setChiefDraft(x);
            if (!isSigned) setDirty(true);
          }}
          readOnly={isSigned || !canEdit}
          chiefReadOnly={!canEdit || (isSigned && !!savedChief.trim())}
          isAdmin={isSuperAdmin}
          signed={isSigned}
          showErrors={(showErrors || showRequiredErrors) && !isSigned}
          drugText={drugText}
          drugError={rxError}
          cls={isSigned ? [] : cls.badges}
          clsPending={isSigned ? { count: 0, names: [] } : cls.pending}
          hasClsOrder={cls.orders.length > 0}
          fallbackMain={primary ? `${primary.icd10_code} – ${primary.name}` : undefined}
          defaultFrom={vnDate(encounter?.started_at ?? encounter?.created_at)}
          defaultTo={vnDate(encounter?.finished_at)}
          onGoTab={onGoTab}
        />
      )}

      {!isOutpatient && activeSchema && activeSchema.length > 0 && (
        <div className="rounded-lg border bg-card p-4">
          <h3 className="mb-3 text-sm font-semibold">Thông tin biểu mẫu có cấu trúc</h3>
          <DynamicFormRenderer
            schema={activeSchema}
            values={structuredValues}
            onChange={handleFieldChange}
            readOnly={isSigned || !canEdit}
            showRequiredErrors={showRequiredErrors}
          />
        </div>
      )}

      {canEdit && !isSigned && !isOutpatient && (!activeSchema || activeSchema.length === 0) && (
        <p className="rounded-lg border border-dashed p-4 text-sm text-muted-foreground">
          {pickedTemplateThisSession
            ? "Mẫu này chưa có ô biểu mẫu. Hãy chọn mẫu bệnh án khác để ghi bệnh án."
            : "Bệnh án chưa có biểu mẫu. Hãy chọn mẫu ở nút “Mẫu bệnh án” để ghi bệnh án."}
        </p>
      )}

      {showBv01 && (
        <Bv01Section
          encounterId={encounterId}
          activeSchema={activeSchema}
          values={structuredValues}
          onChange={handleFieldChange}
          readOnly={isSigned || !canEdit}
        />
      )}

      <EmrEditor
        encounterId={encounterId}
        // Ô ghi nội dung tự do đã bỏ: chỉ giữ nội dung đã lưu của bệnh án, không nạp nội dung mẫu
        initialContent={emr?.content_json}
        isSigned={isSigned || !canEdit}
        // Luot kham moi (Cho kham) chua ai ky: chi doc vi !canEdit, KHONG duoc bao "da ky so"
        signedBanner={isSigned}
        onSaved={handleSaved}
        onBeforeSave={handleBeforeSave}
        saveRef={editorSaveRef}
        autoSaveRef={autoSaveRef}
        legacyOnly
        templateId={selectedTemplateId}
        structuredValues={activeSchema || Object.keys(saveValues).length > 0 ? saveValues : undefined}
      />

      {/* Xem trên màn hình, không có nút in (in thật chỉ sau khi ký, ở nút In) */}
      <Dialog open={!!previewUrl} onOpenChange={(v) => { if (!v) closePreview(); }}>
        <DialogContent className="flex h-[92vh] flex-col sm:max-w-5xl" data-testid="emr-preview">
          <DialogHeader>
            <DialogTitle>Xem trước bản in</DialogTitle>
            <DialogDescription>
              {isSigned ? "Bệnh án đã ký số. Muốn in, dùng nút In ở thanh trên." : "Bệnh án CHƯA KÝ SỐ, chỉ để xem, không có giá trị. Ký số xong mới in được."}
            </DialogDescription>
          </DialogHeader>
          {previewUrl && <iframe title="Xem trước bản in" src={`${previewUrl}#toolbar=0&navpanes=0`} className="min-h-0 w-full flex-1 rounded border" />}
        </DialogContent>
      </Dialog>

      {/* UX-01: xác nhận trước khi đổi mẫu khi form đã có dữ liệu */}
      <AlertDialog open={!!pendingTemplate} onOpenChange={(open) => { if (!open) setPendingTemplate(null); }}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Đổi mẫu bệnh án?</AlertDialogTitle>
            <AlertDialogDescription>
              Đổi mẫu sẽ ẩn toàn bộ dữ liệu đã nhập của mẫu hiện tại khỏi biểu mẫu
              (dữ liệu chỉ thực sự mất khi bạn lưu lại). Bạn có chắc muốn đổi sang
              {pendingTemplate ? ` “${pendingTemplate.name}”` : " mẫu khác"}?
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Huỷ</AlertDialogCancel>
            <AlertDialogAction
              onClick={() => {
                if (pendingTemplate) applyTemplate(pendingTemplate);
                setPendingTemplate(null);
              }}
            >
              Đổi mẫu
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}

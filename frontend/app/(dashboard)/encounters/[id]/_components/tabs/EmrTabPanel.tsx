"use client";

import { useCallback, useEffect, useMemo, useState, useRef } from "react";
import { CheckCircle } from "lucide-react";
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
import { usePrescriptions } from "@/lib/hooks/use-prescriptions";
import { prescribedTreatment } from "@/lib/utils/prescribed-treatment";
import { useEncounterSaver } from "@/lib/stores/encounter-draft-store";
import { formatVnTime } from "@/lib/utils/encounter-format";
import type { EmrFormSchema, EmrTemplateResponse } from "@/lib/api/types";

/** Ô chẩn đoán của mẫu ngoại trú: chọn từ danh mục ICD-10, không gõ tay */
const ICD_FIELDS: Record<string, string> = {
  chan_doan_ban_dau: "4. Chẩn đoán ban đầu (ICD-10)",
  chan_doan_ra_vien_phu: "Chẩn đoán phụ khi ra viện (ICD-10)",
};

interface Props {
  encounterId: string;
  canEdit: boolean;
}

export function EmrTabPanel({ encounterId, canEdit }: Props) {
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
  const latestValuesRef = useRef(structuredValues);
  useEffect(() => {
    latestValuesRef.current = structuredValues;
  }, [structuredValues]);
  const handleSaved = useCallback((d: Date, sent?: Record<string, unknown>) => {
    setLastSaved(d);
    // Bác sĩ gõ tiếp trong lúc đang lưu thì vẫn còn phần chưa lưu
    if (sent === undefined || sent === latestValuesRef.current) setDirty(false);
  }, []);
  // Tự lưu 30 giây sau lần sửa cuối (trước đây chỉ chạy khi gõ ô nội dung tự do, nay đã bỏ)
  useEffect(() => {
    if (!dirty || !canEdit || isSigned) return;
    const t = setTimeout(() => {
      autoSaveRef.current?.().catch(() => undefined);
    }, 30_000);
    return () => clearTimeout(t);
  }, [dirty, canEdit, isSigned, structuredValues]);
  useEncounterSaver(
    encounterId,
    "emr",
    dirty && canEdit && !isSigned,
    async () => (editorSaveRef.current ? editorSaveRef.current() : true),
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

  const activeTemplateId = pickedTemplateThisSession && !isSigned ? selectedTemplateId : emr?.template_id ?? undefined;
  const isOutpatient = activeTemplateId === OUTPATIENT_TEMPLATE_ID;
  const showBv01 = isOutpatient || hasBv01Leftover(structuredValues, activeSchema);

  // Mục 5 "Đã xử trí" của mẫu ngoại trú: chỉ hiển thị, lấy từ đơn thuốc đã ký; không ghi vào structured_values
  const { data: prescriptions, isError: rxError } = usePrescriptions({ encounter_id: encounterId, page_size: 50 });
  const displaySchema = useMemo(
    () => (!isOutpatient ? activeSchema : activeSchema?.map((f) => {
      if (ICD_FIELDS[f.key]) return { ...f, label: ICD_FIELDS[f.key], icdPicker: f.type === "textarea" };
      if (f.key !== "da_xu_ly") return f;
      return {
        ...f,
        label: "5. Đã xử trí (thuốc, chăm sóc)",
        readOnly: true,
        placeholder: rxError ? "Không tải được đơn thuốc." : "Chưa có đơn thuốc đã ký. Muốn sửa, vào tab Đơn thuốc.",
      };
    }) ?? null),
    [isOutpatient, activeSchema, rxError],
  );
  const displayValues = useMemo(() => {
    if (!isOutpatient) return structuredValues;
    const typed = typeof structuredValues.da_xu_ly === "string" ? structuredValues.da_xu_ly.trim() : "";
    // Đã ký: hiện bản đơn thuốc chốt lúc ký; chưa ký: theo đơn hiện tại
    const frozen = isSigned ? emr?.structured_values?.don_thuoc_luc_ky : undefined;
    const rx = typeof frozen === "string" ? frozen : prescribedTreatment(prescriptions?.data ?? []);
    return { ...structuredValues, da_xu_ly: [rx, typed].filter(Boolean).join("\n") };
  }, [isOutpatient, structuredValues, prescriptions, isSigned, emr?.structured_values]);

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
            <EmrTemplateSelector onSelect={handleTemplateSelect} />
          </div>
        )}
        {isSigned && (
          <HisStatusBadge variant="done">
            {emr?.signed_by_name ? `Đã ký số — ${emr.signed_by_name}` : "Đã ký số"}
          </HisStatusBadge>
        )}
        {!isSigned && (
          <span className="ml-auto text-xs text-muted-foreground">
            {lastSaved ? `Đã lưu lúc ${formatVnTime(lastSaved.toISOString())}` : "Chưa lưu"}
          </span>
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

      {activeSchema && activeSchema.length > 0 && (
        <div className="rounded-lg border bg-card p-4">
          <h3 className="mb-3 text-sm font-semibold">Thông tin biểu mẫu có cấu trúc</h3>
          <DynamicFormRenderer
            schema={displaySchema ?? activeSchema}
            values={displayValues}
            onChange={handleFieldChange}
            readOnly={isSigned || !canEdit}
            showRequiredErrors={showRequiredErrors}
          />
        </div>
      )}

      {canEdit && !isSigned && (!activeSchema || activeSchema.length === 0) && (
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
        structuredValues={activeSchema || Object.keys(structuredValues).length > 0 ? structuredValues : undefined}
      />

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

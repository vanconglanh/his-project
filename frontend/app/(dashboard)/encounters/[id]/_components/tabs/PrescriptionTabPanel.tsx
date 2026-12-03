"use client";

import { useMemo, useRef, useState } from "react";
import Link from "next/link";
import { useQuery } from "@tanstack/react-query";
import { toast } from "sonner";
import { AlertTriangle, History, PenTool, Pill, XCircle } from "lucide-react";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { ConfirmChoiceDialog } from "@/components/domain/ConfirmChoiceDialog";
import { ConfirmDialog } from "@/components/domain/ConfirmDialog";
import { DdiWarningPanel } from "@/components/domain/DdiWarningPanel";
import { SignPrescriptionWizard } from "@/components/domain/SignPrescriptionWizard";
import { CdssAlertBanner } from "@/components/domain/prescriptions/CdssAlertBanner";
import { RxInfoCard } from "@/components/domain/prescriptions/RxInfoCard";
import { RxTable } from "@/components/domain/prescriptions/RxTable";
import { getCodeBatch } from "@/lib/api/codes";
import { getDrug } from "@/lib/api/drugs";
import { listPrescriptions, type PrescriptionResponse, type PrescriptionTemplate } from "@/lib/api/prescriptions";
import { useEncounterLockState } from "@/lib/hooks/use-encounters";
import { useActiveMedications, useAllergies } from "@/lib/hooks/use-patients";
import { useCancelPrescription, useDdiCheck, usePrescriptions, usePrescriptionTemplates, useSavePrescription } from "@/lib/hooks/use-prescriptions";
import { useEncounterSaver } from "@/lib/stores/encounter-draft-store";
import { splitCancelNote } from "@/lib/utils/cancel-note";
import { saveEmrNow } from "@/lib/stores/emr-form-store";
import { formatVnTime } from "@/lib/utils/encounter-format";
import { getErrorMessage } from "@/lib/utils/errors";
import { draftFrom, draftKey, emptyDraft, mergeRows, patchRow, rowFromDrug, rowFromItem, rowKey, rowOffCatalog, rowToItem, signBlocker, type RxDraft, type RxRow } from "@/lib/utils/rx-draft";

interface Props {
  encounterId: string;
  patientId: string;
}

const NEW = "new";
const STATUS_LABELS: Record<string, string> = {
  DRAFT: "Nháp", SIGNED: "Đã ký", SUBMITTED_DTQG: "Đã gửi ĐTQG", DISPENSED: "Đã phát", PARTIAL_DISPENSED: "Đã phát một phần",
};
const FALLBACK = {
  HINT_LOI_DAN_BS: ["Tái khám nếu đau tăng hoặc có phản ứng với thuốc", "Uống thuốc đúng giờ, đủ liều", "Theo dõi đường huyết tại nhà"],
  HINT_CACH_DUNG: ["Uống sau ăn", "Uống sau ăn no", "Uống trước ăn", "Uống trong bữa ăn", "Tiêm dưới da", "Bôi ngoài da"],
};

export function PrescriptionTabPanel({ encounterId, patientId }: Props) {
  const { data, isSuccess } = usePrescriptions({ encounter_id: encounterId, page_size: 50 });
  const { data: lock } = useEncounterLockState(encounterId);
  const { data: allergies } = useAllergies(patientId);
  const { data: activeMeds } = useActiveMedications(patientId);
  const { data: hints } = useQuery({ queryKey: ["codes", "rx-hints"], queryFn: () => getCodeBatch(Object.keys(FALLBACK)), staleTime: 30 * 60_000 });
  const hint = (k: keyof typeof FALLBACK) => (hints?.[k]?.length ? hints[k].map((i) => i.name) : FALLBACK[k]);
  const tpl = usePrescriptionTemplates();

  // HIS-015: đơn đã huỷ không chọn để sửa, chỉ xem ở lịch sử; còn toàn đơn huỷ thì mở toa trống
  const { active, cancelled } = useMemo(() => {
    const all = data?.data ?? [];
    return {
      active: all.filter((p) => p.status !== "CANCELLED").sort((a, b) => a.created_at.localeCompare(b.created_at)),
      cancelled: all.filter((p) => p.status === "CANCELLED"),
    };
  }, [data]);

  const [choice, setChoice] = useState<string | null>(null);
  // K-403: loại toa đang mở mới (toa thuốc / toa TPCN riêng)
  const [newKind, setNewKind] = useState<"THUOC" | "TPCN">("THUOC");
  const selectedId = choice && (choice === NEW || active.some((p) => p.id === choice)) ? choice : (active.at(-1)?.id ?? NEW);
  const current = active.find((p) => p.id === selectedId);

  // Bản đã lưu đang đối chiếu. Dữ liệu mới từ server chỉ nạp khi không có thay đổi chưa lưu.
  const [base, setBase] = useState<{ id: string; version: number; key: string }>({ id: "", version: -1, key: "" });
  const [draft, setDraft] = useState<RxDraft>(emptyDraft);
  const [savedAt, setSavedAt] = useState<string | null>(null);
  const load = (id: string, p: PrescriptionResponse | undefined) => {
    const d = p ? draftFrom(p) : emptyDraft();
    setDraft(d);
    setBase({ id, version: p?.row_version ?? 0, key: draftKey(d) });
    setSavedAt(p ? formatVnTime(p.updated_at) : null);
  };
  const dirty = base.id !== "" && draftKey(draft) !== base.key;
  if (isSuccess && (selectedId !== base.id ? !dirty || selectedId !== NEW : !dirty && (current?.row_version ?? 0) > base.version)) load(selectedId, current);

  const locked = !!lock?.is_locked;
  const editable = isSuccess && !locked && (!current || current.status === "DRAFT");
  const patch = (p: Partial<RxDraft>) => setDraft((d) => ({ ...d, ...p }));

  const saveRx = useSavePrescription();
  const savingRef = useRef<Promise<PrescriptionResponse | null> | null>(null);
  const doSave = (): Promise<PrescriptionResponse | null> => {
    // Bấm Lưu liên tiếp hoặc vừa bấm vừa chuyển tab: dùng chung một lần gọi, không tạo hai toa
    if (savingRef.current) return savingRef.current;
    const sent = draftKey(draft);
    // Giữ nguyên toa mới đang mở khi danh sách tải lại giữa chừng
    if (!current) setChoice(NEW);
    const run = (async () => {
      if (draft.rows.some((r) => !r.drugId && !r.name.trim())) {
        toast.error("Có dòng thuốc ngoài danh mục chưa nhập tên thuốc");
        return null;
      }
      // Chẩn đoán vừa chọn ở tab Bệnh án có thể chưa tự lưu: lưu bệnh án trước, backend kiểm có chẩn đoán
      await saveEmrNow(encounterId).catch(() => false);
      try {
        const saved = await saveRx.mutateAsync({
          id: current?.id,
          body: {
            encounter_id: encounterId, note: draft.note.trim() || null, allergy_note: draft.allergy.trim() || null,
            default_days: Math.trunc(Number(draft.days)) || null, row_version: current ? base.version : null,
            items: draft.rows.map((r) => rowToItem(r, draft.days)),
            rx_kind: current ? undefined : newKind,
          },
        });
        const next = draftFrom(saved);
        setBase({ id: saved.id, version: saved.row_version, key: draftKey(next) });
        setChoice(saved.id);
        setSavedAt(formatVnTime(new Date().toISOString()));
        // Gõ tiếp trong lúc đang lưu thì giữ phần vừa gõ
        setDraft((d) => (draftKey(d) === sent ? next : d));
        saved.warnings?.forEach((w) => toast.warning(w));
        return saved;
      } catch (e) {
        toast.error(getErrorMessage(e, "Lưu toa thuốc thất bại, vui lòng thử lại"));
        return null;
      }
    })();
    savingRef.current = run;
    void run.finally(() => { savingRef.current = null; });
    return run;
  };
  const discard = () => load(selectedId, current);
  useEncounterSaver(encounterId, "prescription", dirty && editable, async () => (await doSave()) !== null, "Xử trí thuốc", discard);

  const { data: ddi } = useDdiCheck(current?.id ?? "");
  const [cdssBlocking, setCdssBlocking] = useState(false);
  const cdssItems = useMemo(
    () => draft.rows.map((r) => (r.drugId ? { drug_id: r.drugId } : { ingredient: r.name.trim() || undefined })),
    [draft.rows],
  );
  const cancelRx = useCancelPrescription(current?.id ?? "");
  const [cancelOpen, setCancelOpen] = useState(false);
  const [signing, setSigning] = useState<PrescriptionResponse | null>(null);
  const [askNew, setAskNew] = useState(false);
  const [copying, setCopying] = useState(false);

  const label = (p: PrescriptionResponse, i: number) => `${p.rx_kind === "TPCN" ? "Toa TPCN" : "Toa"} ${p.prescription_no || i + 1} · ${formatVnTime(p.created_at)}`;
  const options = [...active.map((p, i) => ({ id: p.id, label: label(p, i) })), ...(selectedId === NEW ? [{ id: NEW, label: newKind === "TPCN" ? "Toa TPCN mới" : "Toa mới" }] : [])];
  const rxKind: "THUOC" | "TPCN" = current ? (current.rx_kind ?? "THUOC") : newKind;
  const currentLabel = options.find((o) => o.id === selectedId)?.label.split(" · ")[0] ?? "Toa";

  const openNew = (kind: "THUOC" | "TPCN" = "THUOC") => {
    setNewKind(kind);
    setChoice(NEW);
    load(NEW, undefined);
    setAskNew(false);
  };
  const addRows = (rows: RxRow[]) => {
    const m = mergeRows(draft.rows, rows);
    patch({ rows: m.rows });
    if (m.skipped) toast.info(`Bỏ qua ${m.skipped} thuốc đã có trong bảng`);
  };
  const applyTemplate = async (t: PrescriptionTemplate) => {
    const rows = await Promise.all(t.items.map(async (i): Promise<RxRow | null> => {
      const dose = {
        morning: String(i.morning_dose ?? 0), noon: String(i.noon_dose ?? 0), afternoon: String(i.afternoon_dose ?? 0), evening: String(i.evening_dose ?? 0),
        usage: i.cach_dung ?? "", days: String(i.duration_days), qty: String(i.quantity), manual: !!i.is_manual_quantity, route: i.route ?? "", instructions: i.instructions ?? "",
      };
      if (!i.drug_id) return { ...rowOffCatalog(i.drug_name ?? "", draft.days), ...dose, doseUnit: i.dose_unit ?? "", unit: i.unit ?? "" };
      try {
        const r = rowFromDrug(await getDrug(i.drug_id), draft.days);
        return { ...r, ...dose, doseUnit: i.dose_unit || r.doseUnit };
      } catch {
        return null;
      }
    }));
    const ok = rows.filter((r): r is RxRow => r !== null);
    if (ok.length < rows.length) toast.warning(`${rows.length - ok.length} thuốc trong toa mẫu không còn trong danh mục`);
    addRows(ok);
  };
  const copyLatest = async () => {
    setCopying(true);
    try {
      const res = await listPrescriptions({ patient_id: patientId, page_size: 50 });
      const last = res.data.find((p) => p.id !== current?.id && p.status !== "CANCELLED" && p.items.length > 0);
      if (!last) toast.info("Bệnh nhân chưa có toa thuốc nào trước đó");
      else addRows(last.items.map((i) => ({ ...rowFromItem(i), key: rowKey() })));
    } catch (e) {
      toast.error(getErrorMessage(e, "Không tải được toa gần nhất"));
    } finally {
      setCopying(false);
    }
  };

  const blocker = dirty ? null : signBlocker(current);
  const blockMsg = blocker ?? (ddi?.has_contraindicated ? "Có tương tác thuốc chống chỉ định, không thể ký đơn" : cdssBlocking ? "Còn cảnh báo lâm sàng nghiêm trọng chưa được xử lý hoặc bỏ qua" : null);
  const startSign = async () => {
    const p = dirty ? await doSave() : current;
    if (!p) return;
    const reason = signBlocker(p);
    if (reason) toast.error(reason);
    else setSigning(p);
  };
  const canCancel = !!current && !locked && (current.status === "DRAFT" || current.status === "SIGNED");

  return (
    <div className="space-y-4">
      {allergies && allergies.length > 0 && (
        <Alert className="border-red-600 bg-red-50 dark:border-red-800 dark:bg-red-950/40">
          <AlertTriangle className="h-4 w-4 text-red-700" />
          <AlertDescription className="text-red-800 dark:text-red-200"><span className="font-medium">Dị ứng: </span>{allergies.map((a) => a.allergen).join(", ")}</AlertDescription>
        </Alert>
      )}

      <RxInfoCard
        editable={editable} templates={tpl.list} onApplyTemplate={(t) => void applyTemplate(t)}
        onCreateTemplate={async (name) => {
          if (draft.rows.length === 0) {
            toast.error("Thêm thuốc vào bảng trước khi lưu toa mẫu");
            return false;
          }
          return tpl.create(name, draft.rows.map((r) => rowToItem(r, draft.days)));
        }}
        onDeleteTemplate={tpl.remove}
        days={draft.days}
        // Dòng đang theo TG dùng chung thì đổi theo; dòng bác sĩ đã đặt riêng giữ nguyên
        onDays={(v) => patch({ days: v, rows: draft.rows.map((r) => (r.days === draft.days ? { ...r, days: v } : r)).map((r) => (r.manual || r.days !== v ? r : requantify(r))) })}
        options={options} selected={selectedId}
        onSelect={async (id) => {
          if (id === selectedId) return;
          if (dirty && editable && !(await doSave())) return;
          setChoice(id);
        }}
        allergy={draft.allergy} onAllergy={(v) => patch({ allergy: v })} note={draft.note} onNote={(v) => patch({ note: v })} noteHints={hint("HINT_LOI_DAN_BS")}
        dirty={dirty && editable} saving={saveRx.isPending} savedAt={savedAt} onSave={() => void doSave()}
      />

      {ddi && ddi.warnings.length > 0 && <DdiWarningPanel warnings={ddi.warnings} hasContraindicated={ddi.has_contraindicated} />}
      {draft.rows.length > 0 && (
        <CdssAlertBanner key={`cdss-${current?.id ?? NEW}`} items={cdssItems} patientId={patientId} encounterId={encounterId} prescriptionId={current?.id} onBlockingChange={setCdssBlocking} />
      )}

      {!locked && (
        <div className="flex items-center justify-end gap-2 text-xs text-muted-foreground" data-testid="rx-kind-bar">
          {rxKind === "TPCN" && <span className="rounded-full border border-amber-300 bg-amber-50 px-2 py-0.5 font-medium text-amber-800">Toa TPCN — chỉ kê thực phẩm chức năng</span>}
          {!(selectedId === NEW && newKind === "TPCN") && (
            <Button variant="outline" size="sm" data-testid="rx-new-tpcn" disabled={dirty && editable}
              title={dirty && editable ? "Lưu toa đang sửa trước khi mở toa TPCN" : undefined}
              onClick={() => openNew("TPCN")}>+ Toa TPCN</Button>
          )}
        </div>
      )}

      <RxTable
        key={`rx-${selectedId}-${rxKind}`} rows={draft.rows} days={draft.days} editable={editable} usages={hint("HINT_CACH_DUNG")} onRows={(rows) => patch({ rows })}
        rxKind={rxKind}
        onNewRx={locked || (selectedId === NEW && !dirty && newKind === "THUOC") ? undefined : () => (dirty && editable ? setAskNew(true) : openNew())}
        onCopyLatest={() => void copyLatest()} copying={copying}
        footer={current && (
          <div className="mt-3 flex flex-wrap items-center gap-2 border-t pt-3 text-xs text-muted-foreground" data-testid="rx-footer">
            <span>Trạng thái: <b className="font-medium text-foreground">{STATUS_LABELS[current.status] ?? current.status}</b></span>
            {current.dtqg_code && <span>· ĐTQG: {current.dtqg_code}</span>}
            {current.status === "DRAFT" && blockMsg && <span>· {blockMsg}</span>}
            <span className="ml-auto flex gap-2">
              {canCancel && <Button variant="ghost" size="sm" className="text-destructive hover:text-destructive" onClick={() => setCancelOpen(true)}><XCircle className="mr-1 h-4 w-4" aria-hidden="true" />Hủy đơn</Button>}
              {current.status === "DRAFT" && !locked && <Button variant="outline" size="sm" disabled={!!blockMsg || saveRx.isPending} onClick={() => void startSign()}><PenTool className="mr-1 h-4 w-4" aria-hidden="true" />Ký số & gửi ĐTQG</Button>}
            </span>
          </div>
        )}
      />

      {activeMeds && activeMeds.length > 0 && (
        <details className="rounded-xl border bg-card px-4 py-2 text-sm" data-testid="rx-active-meds">
          <summary className="flex cursor-pointer select-none items-center gap-1.5 text-[13px] font-medium text-muted-foreground"><Pill className="h-4 w-4" aria-hidden="true" />Thuốc đang dùng khác ({activeMeds.length})</summary>
          <ul className="mt-2 space-y-1 text-xs">
            {activeMeds.map((m) => (
              <li key={m.prescription_item_id}><b className="font-medium">{m.drug_name}{m.strength ? ` (${m.strength})` : ""}</b> · {m.dosage_summary} · kê ngày {new Date(m.prescribed_at).toLocaleDateString("vi-VN")}</li>
            ))}
          </ul>
        </details>
      )}

      {cancelled.length > 0 && (
        <details className="rounded-xl border bg-muted/30 px-4 py-2" data-testid="cancelled-prescriptions">
          <summary className="flex cursor-pointer select-none items-center gap-1 text-[13px] font-medium text-muted-foreground"><History className="h-4 w-4" aria-hidden="true" />Đơn thuốc đã hủy ({cancelled.length})</summary>
          <ul className="mt-2 space-y-1.5">
            {cancelled.map((p) => {
              const { cancelReason } = splitCancelNote(p.note);
              return (
                <li key={p.id} className="flex flex-wrap items-center gap-x-2 text-xs">
                  <Link href={`/prescriptions/${p.id}`} className="font-medium text-primary hover:underline">Đơn #{p.id.slice(0, 8)}</Link>
                  {p.created_at && <span className="text-muted-foreground">{new Date(p.created_at).toLocaleString("vi-VN")}</span>}
                  <span className="text-destructive">Đã hủy{cancelReason ? ` — ${cancelReason}` : ""}</span>
                </li>
              );
            })}
          </ul>
        </details>
      )}

      {signing && <SignPrescriptionWizard open onClose={() => setSigning(null)} prescription={signing} />}
      <ConfirmChoiceDialog open={askNew} onOpenChange={setAskNew} title="Toa hiện tại chưa lưu"
        description={`${currentLabel} còn thay đổi chưa lưu. Lưu trước khi tạo toa mới?`}
        choices={[
          { label: "Không lưu", variant: "outline", onClick: () => openNew() },
          { label: "Lưu và tạo toa mới", onClick: async () => { if (await doSave()) openNew(); } },
        ]} />
      <ConfirmDialog open={cancelOpen} onOpenChange={setCancelOpen} title="Hủy đơn thuốc" description="Bạn có chắc muốn hủy đơn thuốc này? Hành động này không thể hoàn tác."
        variant="destructive" isLoading={cancelRx.isPending}
        onConfirm={async () => {
          try {
            await cancelRx.mutateAsync("Bác sĩ hủy đơn");
            discard();
            setChoice(null);
          } catch { /* hook đã báo lỗi */ }
          setCancelOpen(false);
        }} />
    </div>
  );
}

const requantify = (r: RxRow): RxRow => patchRow(r, {});

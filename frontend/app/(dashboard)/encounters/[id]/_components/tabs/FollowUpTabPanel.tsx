"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Check, Link2, Loader2, Plus, Printer } from "lucide-react";
import { toast } from "sonner";
import { ConfirmChoiceDialog } from "@/components/domain/ConfirmChoiceDialog";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { Switch } from "@/components/ui/switch";
import { Textarea } from "@/components/ui/textarea";
import { listFollowUpPlanned, releaseFollowUpPlanned } from "@/lib/api/planned-services";
import { saveFollowUp, type FollowUp, type FollowUpSave } from "@/lib/api/follow-up";
import { printAppointmentSlipPdf } from "@/lib/api/appointments";
import { getCodeBatch } from "@/lib/api/codes";
import { APPOINTMENT_KEYS } from "@/lib/hooks/use-appointments";
import { followUpKey, useFollowUp } from "@/lib/hooks/use-follow-up";
import { useEncounterSaver } from "@/lib/stores/encounter-draft-store";
import { appendHint } from "@/lib/utils/emr-outpatient";
import { formatVnTime } from "@/lib/utils/encounter-format";
import { getErrorMessage } from "@/lib/utils/errors";
import { dateVn, weekdayVn } from "@/lib/utils/follow-up";
import { cn } from "@/lib/utils";

const DEFAULT_HINTS = ["Tái khám theo lịch hẹn", "Mang theo kết quả xét nghiệm", "Tái khám sớm nếu đau tăng"];
const LABEL = "mb-1 block text-[13px] text-muted-foreground";
const BOX = "flex min-h-10 items-center gap-2 rounded-[10px] border bg-card px-3";

interface Props {
  encounterId: string;
  canEdit: boolean;
  /** Tab đang mở: lần đầu mở thì ghi hẹn mặc định (công tắc mặc định bật) */
  active: boolean;
}

export function FollowUpTabPanel({ encounterId, canEdit, active }: Props) {
  const qc = useQueryClient();
  const { data, isLoading, isError, refetch } = useFollowUp(encounterId);
  const { data: hintCodes } = useQuery({
    queryKey: ["codes", "followup-hints"],
    queryFn: () => getCodeBatch(["HINT_NOI_DUNG_TAI_KHAM"]),
    staleTime: 30 * 60_000,
  });
  const hintItems = hintCodes?.HINT_NOI_DUNG_TAI_KHAM;
  const hints = hintItems?.length ? hintItems.map((h) => h.name) : DEFAULT_HINTS;

  const [daysDraft, setDaysDraft] = useState<string | null>(null);
  const [contentDraft, setContentDraft] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [blocked, setBlocked] = useState<string[] | null>(null);
  const chain = useRef<Promise<unknown>>(Promise.resolve());

  // Các lần lưu chạy nối tiếp, mỗi lần dựa trên dữ liệu mới nhất
  const save = useCallback(
    (patch: Partial<FollowUpSave>): Promise<boolean> => {
      const run = chain.current.catch(() => undefined).then(async () => {
        const cur = qc.getQueryData<FollowUp>(followUpKey(encounterId));
        if (!cur) return false;
        setSaving(true);
        try {
          const manual = patch.days_manual ?? cur.days_manual;
          const next = await saveFollowUp(encounterId, {
            is_enabled: patch.is_enabled ?? cur.is_enabled,
            days_manual: manual,
            days: patch.days ?? null,
            follow_up_date: patch.follow_up_date ?? (manual && patch.days == null ? cur.follow_up_date : null),
            content: patch.content !== undefined ? patch.content : cur.content,
          });
          qc.setQueryData(followUpKey(encounterId), next);
          qc.invalidateQueries({ queryKey: APPOINTMENT_KEYS.all });
          qc.invalidateQueries({ queryKey: ["planned-services"] });
          return true;
        } catch (e) {
          toast.error(getErrorMessage(e, "Chưa lưu được hẹn tái khám"));
          return false;
        } finally {
          setSaving(false);
        }
      });
      chain.current = run;
      return run;
    },
    [encounterId, qc],
  );

  // Công tắc mặc định bật: bác sĩ mở tab lần đầu thì ghi hẹn mặc định (chỉ mở lượt khám thì không tạo lịch)
  const initialised = useRef(false);
  useEffect(() => {
    if (!active || !canEdit || !data || data.saved || initialised.current) return;
    initialised.current = true;
    void save({});
  }, [active, canEdit, data, save]);

  const saveContent = useCallback(async () => {
    if (contentDraft === null) return true;
    const sent = contentDraft;
    const ok = await save({ content: sent });
    if (ok) setContentDraft((d) => (d === sent ? null : d));
    return ok;
  }, [contentDraft, save]);

  const commitDays = useCallback(async () => {
    if (daysDraft === null) return true;
    const n = Number(daysDraft);
    if (!Number.isInteger(n) || n < 1 || n > 730) {
      toast.error("Số ngày tái khám phải từ 1 đến 730");
      setDaysDraft(null);
      return false;
    }
    const ok = n === data?.days ? true : await save({ days: n, days_manual: true });
    setDaysDraft(null);
    return ok;
  }, [daysDraft, data?.days, save]);

  useEffect(() => {
    if (contentDraft === null || !canEdit) return;
    const t = setTimeout(() => void saveContent(), 1500);
    return () => clearTimeout(t);
  }, [contentDraft, canEdit, saveContent]);

  useEncounterSaver(
    encounterId,
    "followup",
    canEdit && (contentDraft !== null || daysDraft !== null),
    async () => (await commitDays()) && (await saveContent()),
    "Tái khám",
  );

  async function toggle(on: boolean) {
    if (!on) {
      try {
        const linked = await listFollowUpPlanned(encounterId);
        if (linked.length > 0) {
          setBlocked(linked);
          return;
        }
      } catch (e) {
        toast.error(getErrorMessage(e, "Chưa kiểm tra được dịch vụ chỉ định trước"));
        return;
      }
    }
    await save({ is_enabled: on });
  }

  async function releaseAndOff() {
    try {
      await releaseFollowUpPlanned(encounterId);
      setBlocked(null);
      await save({ is_enabled: false });
      qc.invalidateQueries();
    } catch (e) {
      toast.error(getErrorMessage(e, "Chưa bỏ được chỉ định trước"));
    }
  }

  if (isLoading) return <Skeleton className="h-60 w-full rounded-2xl" />;
  if (isError || !data)
    return (
      <div className="rounded-2xl border bg-card p-5 text-sm">
        Không tải được hẹn tái khám.{" "}
        <Button variant="outline" size="sm" onClick={() => refetch()}>Thử lại</Button>
      </div>
    );

  const content = contentDraft ?? data.content ?? "";
  const pending = contentDraft !== null || daysDraft !== null;
  return (
    <section className="space-y-4 rounded-2xl border bg-card px-5 py-4 [font-family:var(--font-roboto),var(--font-sans)]" data-testid="followup-card">
      <div className="flex items-center gap-3">
        <h3 className="text-base font-extrabold text-primary [font-family:var(--font-nunito)]">Hẹn tái khám</h3>
        <span className="ml-auto flex items-center gap-1.5 text-[13px] text-muted-foreground" data-testid="followup-saved">
          {saving && <><Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />Đang lưu…</>}
          {!saving && pending && "Có thay đổi, sẽ tự lưu"}
          {!saving && !pending && data.saved && data.updated_at && <><Check className="h-4 w-4 text-[#23C559]" aria-hidden="true" />{`Đã lưu lúc ${formatVnTime(data.updated_at)}`}</>}
          {!saving && !pending && !data.saved && "Chưa lưu"}
        </span>
      </div>

      <label className="flex w-fit items-center gap-2.5 text-sm font-medium">
        <Switch checked={data.is_enabled} disabled={!canEdit || saving} onCheckedChange={(v) => void toggle(v)} aria-label="Hẹn tái khám" />
        {data.is_enabled ? "Có hẹn tái khám" : "Không hẹn tái khám"}
      </label>

      {data.is_enabled && (
        <>
          <div className="flex flex-wrap items-end gap-x-6 gap-y-3">
            <div className="flex items-end gap-2">
              <div>
                <label className={LABEL} htmlFor="fu-days">Số ngày tái khám</label>
                <div className={cn(BOX, "w-32")}>
                  <input id="fu-days" inputMode="numeric" disabled={!canEdit} value={daysDraft ?? String(data.days)}
                    onChange={(e) => setDaysDraft(e.target.value.replace(/\D/g, ""))} onBlur={() => void commitDays()}
                    onKeyDown={(e) => { if (e.key === "Enter") e.currentTarget.blur(); }}
                    className="w-full min-w-0 bg-transparent text-sm text-primary outline-none [font-family:var(--font-viga)]" />
                  <span className="text-xs text-muted-foreground">ngày</span>
                </div>
              </div>
              {data.days_auto && (
                <span className="mb-2 inline-flex items-center gap-1 rounded-full bg-primary/10 px-2.5 py-1 text-[12.5px] text-primary">
                  <Link2 className="h-3.5 w-3.5" aria-hidden="true" />Tự động theo ngày dùng thuốc
                </span>
              )}
              {data.days_manual && canEdit && (
                <button type="button" className="mb-2 text-[12.5px] text-primary underline" onClick={() => void save({ days_manual: false })}>
                  {data.has_drugs ? "Lấy lại theo ngày dùng thuốc" : "Về mặc định 30 ngày"}
                </button>
              )}
            </div>
            <div>
              <label className={LABEL} htmlFor="fu-date">Ngày tái khám</label>
              <div className={BOX}>
                <input id="fu-date" type="date" disabled={!canEdit} value={data.follow_up_date}
                  onChange={(e) => { if (e.target.value && e.target.value !== data.follow_up_date) void save({ follow_up_date: e.target.value, days_manual: true }); }}
                  className="bg-transparent text-sm outline-none" />
                <span className="text-[13px] text-muted-foreground" data-testid="followup-weekday">{dateVn(data.follow_up_date)} · {weekdayVn(data.follow_up_date)}</span>
              </div>
            </div>
          </div>

          <div>
            <label className={LABEL} htmlFor="fu-content">Nội dung tái khám</label>
            <Textarea id="fu-content" rows={2} disabled={!canEdit} value={content} maxLength={2000} placeholder="Dặn dò khi tái khám…"
              onChange={(e) => setContentDraft(e.target.value)} onBlur={() => void saveContent()} className="rounded-[10px] text-sm" />
            {canEdit && (
              <div className="mt-2 flex flex-wrap items-center gap-1.5">
                <span className="text-xs text-muted-foreground">Thêm nhanh</span>
                {hints.map((h) => (
                  <button key={h} type="button" onClick={() => setContentDraft(appendHint(content, h))}
                    className="inline-flex items-center gap-1 rounded-full border border-amber-300 bg-amber-50 px-2 py-0.5 text-[12.5px] text-amber-900 hover:bg-amber-100 dark:border-amber-800 dark:bg-amber-950 dark:text-amber-200">
                    <Plus className="h-3 w-3" aria-hidden="true" />{h}
                  </button>
                ))}
              </div>
            )}
          </div>

          {data.appointment_id && (
            <Button variant="ghost" size="sm" className="gap-1.5 text-primary" onClick={() => void printAppointmentSlipPdf(data.appointment_id!)}>
              <Printer className="h-4 w-4" aria-hidden="true" />In giấy hẹn
            </Button>
          )}
        </>
      )}

      <ConfirmChoiceDialog
        open={!!blocked}
        onOpenChange={(o) => !o && setBlocked(null)}
        title="Tắt hẹn tái khám?"
        description={`${blocked?.length ?? 0} dịch vụ chỉ định trước đang gắn với lịch tái khám: ${(blocked ?? []).join(", ")}. Bỏ chỉ định trước thì các dịch vụ này quay về thực hiện hôm nay.`}
        choices={[{ label: "Bỏ chỉ định trước", onClick: releaseAndOff }]}
      />
    </section>
  );
}

"use client";

import { useCallback, useMemo, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, CalendarDays, Check, ChevronDown, ChevronRight, ChevronUp, Loader2, Plus, Save, Search, Trash2, X } from "lucide-react";
import { toast } from "sonner";
import { ConfirmChoiceDialog } from "@/components/domain/ConfirmChoiceDialog";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Skeleton } from "@/components/ui/skeleton";
import { saveClsOrderSheet, type ClsCatalogEntry, type ClsCatalogPackage, type SheetPlan } from "@/lib/api/cls-order-sheet";
import { clsSheetKey, useClsCatalog, useClsOrderSheet } from "@/lib/hooks/use-cls-order-sheet";
import { clsKeys } from "@/lib/hooks/use-cls-orders";
import { useClsOrderTemplates, useCreateClsOrderTemplate, useDeleteClsOrderTemplate } from "@/lib/hooks/use-cls-order-templates";
import { clsRoundKeys } from "@/lib/hooks/use-cls-rounds";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { useEncounterSaver } from "@/lib/stores/encounter-draft-store";
import { diffSheet, isEmptyDiff, rowAmount, rowFromCatalog, rowFromPlanned, rowsFromSheet, searchText, serviceKey, type SheetRow } from "@/lib/utils/cls-order-sheet";
import { formatVnDate, formatVnTime, formatVnd } from "@/lib/utils/encounter-format";
import { getErrorMessage } from "@/lib/utils/errors";
import { weekdayVn } from "@/lib/utils/follow-up";
import { cn } from "@/lib/utils";
import { ClsRoundsSection } from "./ClsRoundsSection";

const CARD = "rounded-2xl border bg-card px-5 py-4";
const FIELD = "min-h-10 w-full rounded-[10px] border bg-card px-3 text-sm outline-none focus-visible:border-primary disabled:bg-muted/60 disabled:text-muted-foreground";
const LABEL = "mb-1 block text-[13px] text-muted-foreground";
const VIGA = "[font-family:var(--font-viga)]";
const ICON_BTN = "inline-flex h-10 w-10 shrink-0 items-center justify-center rounded-[10px] border disabled:cursor-not-allowed disabled:opacity-40";
const GROUP_ORDER = ["LAB", "IMAGING", "XRAY", "ECG"];

interface Draft {
  rows: SheetRow[];
  base: SheetRow[];
}

interface Props {
  encounterId: string;
  canEdit: boolean;
}

export function ClsOrderTabPanel({ encounterId, canEdit: encounterEditable }: Props) {
  const qc = useQueryClient();
  const { has, isSuperAdmin } = usePermissions();
  const canEdit = encounterEditable && (isSuperAdmin || has("cls_round.create"));
  const { data: sheet, isLoading, isError, refetch } = useClsOrderSheet(encounterId);
  const { data: catalog } = useClsCatalog();

  const [draft, setDraft] = useState<Draft | null>(null);
  const [checked, setChecked] = useState<ReadonlySet<string>>(new Set());
  const [savedAt, setSavedAt] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [planKey, setPlanKey] = useState<string | null>(null);
  const [pendingPackage, setPendingPackage] = useState<ClsCatalogPackage | null>(null);

  const current = useMemo(() => (sheet ? rowsFromSheet(sheet) : []), [sheet]);
  // Dòng đã mất hoặc bị khoá ở nơi khác thì theo dữ liệu mới nhất
  const rows = useMemo(() => {
    if (!draft) return current;
    const now = new Map(current.map((r) => [r.key, r]));
    const mine = draft.rows.filter((r) => (!r.orderId && !r.plannedId) || now.has(r.key)).map((r) => (now.get(r.key)?.locked ? now.get(r.key)! : r));
    const keys = new Set([...draft.base, ...mine].map((r) => r.key));
    return [...mine, ...current.filter((r) => !keys.has(r.key) || (r.locked && !mine.some((m) => m.key === r.key)))];
  }, [draft, current]);
  const diff = useMemo(() => (draft ? diffSheet(rows, draft.base, current) : null), [draft, rows, current]);
  const dirty = !!diff && !isEmptyDiff(diff);

  const edit = (next: SheetRow[]) => setDraft((d) => ({ rows: next, base: d?.base ?? current }));
  const patch = (key: string, p: Partial<SheetRow>) => edit(rows.map((r) => (r.key === key ? { ...r, ...p } : r)));
  const chosen = useMemo(() => new Set(rows.map(serviceKey)), [rows]);
  const today = rows.filter((r) => !r.plan);
  const planned = rows.length - today.length;
  const total = today.reduce((n, r) => n + rowAmount(r), 0);
  const editable = rows.filter((r) => !r.locked);
  const selected = editable.filter((r) => checked.has(r.key));
  const followUp = sheet?.follow_up;
  const due = (sheet?.due ?? []).filter((p) => !rows.some((r) => r.fromPlannedId === p.id));

  const discard = useCallback(() => {
    setDraft(null);
    setChecked(new Set());
  }, []);

  const save = useCallback(async (): Promise<boolean> => {
    if (!diff || isEmptyDiff(diff)) {
      setDraft(null);
      return true;
    }
    setSaving(true);
    try {
      const next = await saveClsOrderSheet(encounterId, diff);
      qc.setQueryData(clsSheetKey(encounterId), next);
      discard();
      setSavedAt(new Date().toISOString());
      qc.invalidateQueries({ queryKey: clsRoundKeys.byEncounter(encounterId) });
      qc.invalidateQueries({ queryKey: clsKeys.labOrders(encounterId) });
      qc.invalidateQueries({ queryKey: clsKeys.radOrders(encounterId) });
      qc.invalidateQueries({ queryKey: ["follow-up", encounterId] });
      return true;
    } catch (e) {
      const msg = (e as { response?: { data?: { error?: { message?: string } } } })?.response?.data?.error?.message;
      toast.error(msg ?? getErrorMessage(e, "Chưa lưu được chỉ định"));
      void refetch();
      return false;
    } finally {
      setSaving(false);
    }
  }, [diff, encounterId, qc, discard, refetch]);

  useEncounterSaver(encounterId, "cls-orders", canEdit && dirty, save, "Chỉ định", discard);

  const addServices = (list: { entry: ClsCatalogEntry; quantity?: number; isFree?: boolean }[]) => {
    const fresh = list.filter((x) => !chosen.has(serviceKey(x.entry)));
    if (fresh.length === 0) return;
    const added = fresh.map((x) => rowFromCatalog(x.entry, x.quantity, x.isFree));
    edit([...rows, ...added]);
    setChecked((c) => new Set([...c, ...added.map((r) => r.key)]));
  };

  const find = (x: { kind: string; code: string }) => catalog?.items.find((i) => i.kind === x.kind && i.code === x.code);

  function applyPackage(pkg: ClsCatalogPackage, replace: boolean) {
    const list = pkg.items.flatMap((i) => {
      const entry = find(i);
      return entry ? [{ entry, quantity: i.quantity }] : [];
    });
    const keys = new Set(list.map((x) => serviceKey(x.entry)));
    const drop = (r: SheetRow) => replace && keys.has(serviceKey(r)) && !r.locked;
    const kept = rows.filter((r) => !drop(r));
    const have = new Set(kept.map(serviceKey));
    // Dòng trùng đã lưu thì giữ mã chỉ định, chỉ lấy số lượng của gói
    const replaced = rows.filter(drop).map((r) => {
      const src = list.find((x) => serviceKey(x.entry) === serviceKey(r))!;
      return { ...r, quantity: src.quantity, note: "", plan: null };
    });
    replaced.forEach((r) => have.add(serviceKey(r)));
    const added = list.filter((x) => !have.has(serviceKey(x.entry))).map((x) => rowFromCatalog(x.entry, x.quantity));
    edit([...kept, ...replaced, ...added]);
    if (pkg.unmapped.length > 0) toast.info(`Không có trong danh mục cận lâm sàng nên không thêm: ${pkg.unmapped.join(", ")}`);
  }

  function pickPackage(id: string) {
    const pkg = catalog?.packages.find((p) => p.id === id);
    if (!pkg) return;
    if (pkg.items.length === 0) {
      toast.error("Các dịch vụ của gói này chưa có trong danh mục cận lâm sàng");
      return;
    }
    if (pkg.items.some((i) => chosen.has(serviceKey(i)))) setPendingPackage(pkg);
    else applyPackage(pkg, false);
  }

  if (isLoading) return <div className="space-y-3"><Skeleton className="h-20 w-full" /><Skeleton className="h-64 w-full" /></div>;
  if (isError || !sheet)
    return (
      <Alert className="border-[color:var(--status-critical)]/30 bg-[color:var(--status-critical)]/10 text-[color:var(--status-critical)]">
        <AlertTriangle className="h-4 w-4" aria-hidden="true" />
        <AlertDescription className="flex items-center gap-3">
          Không tải được chỉ định cận lâm sàng.
          <Button variant="outline" size="sm" onClick={() => refetch()}>Thử lại</Button>
        </AlertDescription>
      </Alert>
    );

  const planRow = rows.find((r) => r.key === planKey);
  const duplicates = pendingPackage?.items.filter((i) => chosen.has(serviceKey(i))).map((i) => find(i)?.name ?? i.code) ?? [];
  const cols = "grid-cols-[20px_22px_minmax(110px,1.5fr)_minmax(76px,1fr)_46px_74px_78px_116px_52px]";

  return (
    <div className="space-y-4 [font-family:var(--font-roboto),var(--font-sans)]" data-testid="cls-order-sheet">
      <div className={cn(CARD, "flex flex-wrap items-end gap-3")}>
        <TemplateBox rows={rows} disabled={!canEdit} catalogReady={!!catalog} onApply={(items) => addServices(items.flatMap((i) => {
          const entry = find(i);
          return entry ? [{ entry, isFree: i.is_free }] : [];
        }))} />
        <div className="min-w-48 flex-1">
          <label htmlFor="cls-package" className={LABEL}>Gói dịch vụ</label>
          <select id="cls-package" className={FIELD} disabled={!canEdit || !catalog} value="" onChange={(e) => pickPackage(e.target.value)}>
            <option value="">{catalog && catalog.packages.length === 0 ? "Chưa có gói dịch vụ" : "Chọn gói…"}</option>
            {catalog?.packages.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
        </div>
        {canEdit && (
          <div className="flex min-h-10 items-center gap-3">
            <SaveState dirty={dirty} savedAt={savedAt} />
            <Button className="min-h-10 gap-1.5" disabled={!dirty || saving} onClick={() => void save()} data-testid="cls-save">
              {saving ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" /> : <Save className="h-4 w-4" aria-hidden="true" />}Lưu
            </Button>
          </div>
        )}
      </div>

      {canEdit && due.length > 0 && (
        <div className="space-y-2 rounded-2xl border border-amber-300 bg-amber-50 px-5 py-3 text-sm text-amber-900 dark:border-amber-800 dark:bg-amber-950 dark:text-amber-200" data-testid="cls-due">
          <p className="font-medium">Dịch vụ đã chỉ định trước cho lần này</p>
          {due.map((p) => (
            <div key={p.id} className="flex flex-wrap items-center gap-2">
              <span className="flex-1">{p.name}{p.quantity > 1 ? ` × ${p.quantity}` : ""}{p.date ? ` · hẹn ${formatVnDate(p.date)}` : ""}</span>
              {chosen.has(serviceKey(p))
                ? <span className="text-xs">Đã có trong bảng</span>
                : <Button variant="outline" size="sm" onClick={() => edit([...rows, rowFromPlanned(p)])}>Thêm vào bảng</Button>}
            </div>
          ))}
        </div>
      )}

      <div className={cn(CARD, "@container")}>
        <div className="mb-2 flex flex-wrap items-center gap-2">
          <h3 className="text-base font-extrabold text-primary [font-family:var(--font-nunito)]">Dịch vụ chỉ định</h3>
          <span className="rounded-full bg-[#EAEDEE] px-2.5 py-0.5 text-xs text-muted-foreground dark:bg-muted">{today.length} dịch vụ</span>
          {canEdit && (
            <button type="button" disabled={selected.length === 0} onClick={() => setConfirmDelete(true)}
              className="ml-auto inline-flex min-h-9 items-center gap-1.5 rounded-[10px] border border-[#F86F6F] bg-[#FFE9E9] px-3 text-sm font-medium text-[#AF0000] disabled:cursor-not-allowed disabled:opacity-45 dark:bg-transparent">
              <Trash2 className="h-4 w-4" aria-hidden="true" />Xoá đã chọn
            </button>
          )}
        </div>
        <div className={cn("grid gap-4", canEdit && "@min-[890px]:grid-cols-[220px_minmax(0,1fr)]")}>
          {canEdit && <CatalogTree items={catalog?.items} packages={catalog?.packages ?? []} chosen={chosen} onPick={(entry) => addServices([{ entry }])} onPickPackage={pickPackage} />}
          <div className="overflow-x-auto">
            <div className="min-w-[660px]" role="table" aria-label="Dịch vụ chỉ định">
              <div className={cn("grid items-center gap-2 border-b pb-2 text-xs text-muted-foreground", cols)} role="row">
                <span>#</span>
                <Checkbox aria-label="Chọn tất cả" disabled={!canEdit || editable.length === 0}
                  checked={editable.length > 0 && selected.length === editable.length}
                  onCheckedChange={(v) => setChecked(v ? new Set(editable.map((r) => r.key)) : new Set())} />
                <span>Tên dịch vụ</span><span>Ghi chú</span><span>SL</span><span>Đơn giá</span><span>Thành tiền</span><span>Trạng thái</span><span />
              </div>
              {rows.length === 0 && <p className="py-10 text-center text-sm text-muted-foreground">Chưa có dịch vụ nào. {canEdit && "Chọn từ danh mục bên trái hoặc gõ tên vào ô tìm."}</p>}
              {rows.map((r, i) => {
                const off = !canEdit || r.locked;
                return (
                  <div key={r.key} className={cn("grid items-center gap-2 border-b py-2", cols)} role="row" data-testid="cls-row" title={r.lockReason ?? undefined}>
                    <span className="text-[13px] text-muted-foreground">{i + 1}</span>
                    <Checkbox aria-label={`Chọn ${r.name}`} disabled={off} checked={!off && checked.has(r.key)}
                      onCheckedChange={(v) => setChecked((c) => {
                        const n = new Set(c);
                        if (v) n.add(r.key); else n.delete(r.key);
                        return n;
                      })} />
                    <div className="min-w-0"><p className="break-words text-sm font-medium">{r.name}</p><p className="text-xs text-muted-foreground">{r.groupName}</p></div>
                    <input aria-label={`Ghi chú ${r.name}`} className={cn(FIELD, "px-2")} disabled={off} value={r.note} placeholder={off ? "" : "Ghi chú…"} onChange={(e) => patch(r.key, { note: e.target.value })} />
                    <QuantityInput name={r.name} value={r.quantity} disabled={off} onChange={(quantity) => patch(r.key, { quantity })} />
                    <Money value={r.unitPrice} />
                    <div>
                      {r.isFree ? <span className="text-xs text-muted-foreground">Không thu phí</span> : <Money value={rowAmount(r)} />}
                      {!off && !r.orderId && !r.plannedId && !r.fromPlannedId && (
                        <button type="button" className="mt-0.5 text-[11px] text-primary hover:underline" onClick={() => patch(r.key, { isFree: !r.isFree })}>{r.isFree ? "Thu phí" : "Không thu phí"}</button>
                      )}
                    </div>
                    <RowStatus row={r} followUpDate={followUp?.date} />
                    <div className="flex items-center gap-1">
                      <button type="button" aria-label={`Chỉ định trước ${r.name}`} disabled={off || !!r.fromPlannedId} onClick={() => setPlanKey(r.key)}
                        className="rounded p-1 text-primary hover:bg-accent disabled:cursor-not-allowed disabled:opacity-40"><CalendarDays className="h-[18px] w-[18px]" aria-hidden="true" /></button>
                      {!off && <button type="button" aria-label={`Xoá ${r.name}`} className="rounded p-1 text-muted-foreground hover:text-destructive" onClick={() => edit(rows.filter((x) => x.key !== r.key))}><X className="h-4 w-4" aria-hidden="true" /></button>}
                    </div>
                  </div>
                );
              })}
            </div>
          </div>
        </div>
        <div className="mt-3 flex flex-wrap items-baseline justify-between gap-2 border-t pt-3 text-[13px]">
          <span className="font-medium">Tổng {today.length} dịch vụ{planned > 0 ? ` lượt này · ${planned} chỉ định trước` : ""}</span>
          <span className="text-muted-foreground">Tổng tiền <b className={cn("mx-1 text-lg font-normal text-primary", VIGA)} data-testid="cls-total">{formatVnd(total)}</b> đ</span>
        </div>
      </div>

      <ClsRoundsSection encounterId={encounterId} canEdit={canEdit} />

      <ConfirmChoiceDialog open={confirmDelete} onOpenChange={setConfirmDelete} title={`Xoá ${selected.length} dịch vụ đã chọn?`}
        description="Các dịch vụ đã chọn sẽ bị xoá khỏi chỉ định hiện tại."
        choices={[{ label: "Xoá", variant: "danger", onClick: () => {
          const del = new Set(selected.map((r) => r.key));
          edit(rows.filter((r) => !del.has(r.key)));
          setChecked(new Set());
          setConfirmDelete(false);
        } }]} />

      <ConfirmChoiceDialog open={!!pendingPackage} onOpenChange={(o) => !o && setPendingPackage(null)} title="Dịch vụ trùng"
        description={`Gói “${pendingPackage?.name ?? ""}” có ${duplicates.length} dịch vụ đã có trong bảng: ${duplicates.join(", ")}. Thay thế các dịch vụ này bằng dịch vụ của gói?`}
        choices={[{ label: "Thay thế", onClick: () => {
          if (pendingPackage) applyPackage(pendingPackage, true);
          setPendingPackage(null);
        } }]} />

      {planRow && followUp && (
        <PlanDialog row={planRow} followUp={followUp} onClose={() => setPlanKey(null)} onPlan={(plan) => patch(planRow.key, { plan })} />
      )}
    </div>
  );
}

function SaveState({ dirty, savedAt }: { dirty: boolean; savedAt: string | null }) {
  if (dirty) return <span className="flex items-center gap-1.5 text-[13px] text-muted-foreground"><span className="h-2 w-2 rounded-full bg-amber-500" />Chưa lưu thay đổi</span>;
  if (savedAt) return <span className="flex items-center gap-1.5 text-[13px] text-muted-foreground"><Check className="h-4 w-4 text-[#23C559]" aria-hidden="true" />Đã lưu lúc {formatVnTime(savedAt)}</span>;
  return null;
}

function Money({ value }: { value: number }) {
  return <span className={cn("flex min-h-10 items-center rounded-[10px] border bg-muted/60 px-1.5 text-sm text-primary", VIGA)}>{formatVnd(value)}</span>;
}

function QuantityInput({ name, value, disabled, onChange }: { name: string; value: number; disabled: boolean; onChange: (n: number) => void }) {
  const [text, setText] = useState<string | null>(null);
  return (
    <input aria-label={`Số lượng ${name}`} inputMode="numeric" disabled={disabled} className={cn(FIELD, "px-2 text-primary", VIGA)} value={text ?? String(value)}
      onChange={(e) => {
        const raw = e.target.value.replace(/\D/g, "").slice(0, 2);
        setText(raw);
        if (Number(raw) >= 1) onChange(Number(raw));
      }}
      onBlur={() => setText(null)} />
  );
}

function RowStatus({ row, followUpDate }: { row: SheetRow; followUpDate?: string }) {
  const [dot, label] = row.plan
    ? ["bg-amber-400", `Hẹn ${formatVnDate(row.plan.mode === "FOLLOW_UP" ? followUpDate : row.plan.date)}`]
    : row.status === "done" ? ["bg-[#23C559]", "Đã thực hiện"]
    : row.status === "ordered" || row.status === "new" ? ["bg-[#BFC6C6]", "Chờ thực hiện"]
    : ["bg-sky-500", "Đang thực hiện"];
  return <span className="flex items-center gap-1.5 text-[13px]"><span className={cn("h-2 w-2 shrink-0 rounded-full", dot)} />{label}</span>;
}

function CatalogTree({ items, packages, chosen, onPick, onPickPackage }: {
  items?: ClsCatalogEntry[]; packages: ClsCatalogPackage[]; chosen: ReadonlySet<string>; onPick: (e: ClsCatalogEntry) => void; onPickPackage: (id: string) => void;
}) {
  const [q, setQ] = useState("");
  const [open, setOpen] = useState<string | null>(null);
  const groups = useMemo(() => {
    const map = new Map<string, { name: string; items: ClsCatalogEntry[] }>();
    for (const i of items ?? []) {
      const g = map.get(i.group_key) ?? { name: i.group_name, items: [] };
      g.items.push(i);
      map.set(i.group_key, g);
    }
    return GROUP_ORDER.filter((k) => map.has(k)).map((k) => ({ key: k, ...map.get(k)! }));
  }, [items]);
  const words = searchText(q).split(" ").filter(Boolean);
  const hits = words.length === 0 ? null : (items ?? []).filter((i) => {
    const t = searchText(`${i.name} ${i.code} ${i.group_name}`);
    return words.every((w) => t.includes(w));
  });
  const item = (e: ClsCatalogEntry, withGroup: boolean) => {
    const on = chosen.has(serviceKey(e));
    return (
      <button key={serviceKey(e)} type="button" disabled={on} onClick={() => onPick(e)}
        className={cn("flex w-full items-center gap-2 rounded-lg px-2 py-1.5 text-left text-[13px] hover:bg-accent", on && "bg-accent text-primary")}>
        <span className="min-w-0 flex-1">{e.name}{withGroup && <span className="block text-xs text-muted-foreground">{e.group_name}</span>}</span>
        {on && <span className="shrink-0 text-[11px] text-primary">Đã chọn</span>}
      </button>
    );
  };
  const group = (key: string, name: string, children: React.ReactNode) => (
    <div key={key}>
      <button type="button" aria-expanded={open === key} onClick={() => setOpen(open === key ? null : key)}
        className={cn("flex min-h-9 w-full items-center gap-2 px-1 text-left text-sm font-medium", open === key && "text-primary")}>
        {open === key ? <ChevronUp className="h-4 w-4" aria-hidden="true" /> : <ChevronRight className="h-4 w-4" aria-hidden="true" />}{name}
      </button>
      {open === key && <div className="pl-5">{children}</div>}
    </div>
  );
  return (
    <div className="flex max-h-60 flex-col @min-[890px]:self-start @min-[890px]:max-h-[460px] rounded-2xl border bg-muted/40 p-3" data-testid="cls-catalog">
      <label htmlFor="cls-search" className={LABEL}>Danh mục dịch vụ</label>
      <div className="relative mb-1">
        <Search className="absolute left-2.5 top-3 h-4 w-4 text-muted-foreground" aria-hidden="true" />
        <input id="cls-search" className={cn(FIELD, "border-primary pl-8")} value={q} placeholder="Gõ tên dịch vụ cần chỉ định…" onChange={(e) => setQ(e.target.value)} />
      </div>
      <div className="min-h-0 flex-1 overflow-y-auto">
        {!items ? <Skeleton className="mt-2 h-32 w-full" />
          : hits ? (hits.length > 0 ? hits.slice(0, 60).map((e) => item(e, true)) : <p className="p-2 text-[13px] text-muted-foreground">Không tìm thấy dịch vụ.</p>)
          : (
            <>
              {groups.map((g) => group(g.key, g.name, g.items.map((e) => item(e, false))))}
              {packages.length > 0 && group("PACKAGE", "Gói dịch vụ", packages.map((p) => (
                <button key={p.id} type="button" className="block w-full rounded-lg px-2 py-1.5 text-left text-[13px] hover:bg-accent" onClick={() => onPickPackage(p.id)}>{p.name}</button>
              )))}
            </>
          )}
      </div>
    </div>
  );
}

function TemplateBox({ rows, disabled, catalogReady, onApply }: {
  rows: SheetRow[]; disabled: boolean; catalogReady: boolean; onApply: (items: { kind: "LAB" | "RAD"; code: string; is_free?: boolean }[]) => void;
}) {
  const { data: templates } = useClsOrderTemplates();
  const create = useCreateClsOrderTemplate();
  const remove = useDeleteClsOrderTemplate();
  const [selectedId, setSelectedId] = useState("");
  const [newName, setNewName] = useState<string | null>(null);
  const [confirm, setConfirm] = useState(false);
  const selected = templates?.find((t) => t.id === selectedId);
  const creating = newName !== null;

  async function saveTemplate() {
    const name = newName?.trim();
    if (!name) return;
    try {
      const made = await create.mutateAsync({
        name,
        items: rows.map((r) => ({ code: r.code, name: r.name, kind: r.kind, default_price: r.unitPrice, is_free: r.isFree })),
      });
      setNewName(null);
      if (made?.id) setSelectedId(made.id);
    } catch {
      /* hook đã báo lỗi */
    }
  }

  return (
    <div className="flex min-w-72 flex-[1.4] items-end gap-2">
      <div className="min-w-0 flex-1">
        <label htmlFor="cls-template" className={LABEL}>Chỉ định mẫu</label>
        {creating ? (
          <input id="cls-template" autoFocus className={FIELD} maxLength={200} value={newName} placeholder="Nhập tên mẫu mới…"
            onChange={(e) => setNewName(e.target.value)} onKeyDown={(e) => { if (e.key === "Enter") void saveTemplate(); if (e.key === "Escape") setNewName(null); }} />
        ) : (
          <div className="relative">
            <select id="cls-template" className={cn(FIELD, "appearance-none pr-8")} disabled={disabled || !catalogReady} value={selectedId}
              onChange={(e) => {
                setSelectedId(e.target.value);
                const t = templates?.find((x) => x.id === e.target.value);
                if (t) onApply(t.items);
              }}>
              <option value="">Chọn mẫu…</option>
              {templates?.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
            </select>
            <ChevronDown className="pointer-events-none absolute right-2.5 top-3 h-4 w-4" aria-hidden="true" />
          </div>
        )}
      </div>
      <button type="button" aria-label="Tạo chỉ định mẫu" aria-pressed={creating} disabled={disabled} onClick={() => setNewName(creating ? null : "")}
        className={cn(ICON_BTN, creating ? "bg-[#E3B23C] text-white" : "text-primary")}><Plus className="h-4 w-4" aria-hidden="true" /></button>
      <button type="button" aria-label="Lưu chỉ định mẫu" disabled={disabled || !newName?.trim() || rows.length === 0 || create.isPending} onClick={() => void saveTemplate()}
        className={cn(ICON_BTN, "border-primary bg-primary text-primary-foreground")}><Save className="h-4 w-4" aria-hidden="true" /></button>
      <button type="button" aria-label="Xoá chỉ định mẫu" disabled={disabled || creating || !selected} onClick={() => setConfirm(true)}
        className={cn(ICON_BTN, "border-[#F86F6F] bg-[#FFE9E9] text-[#AF0000] dark:bg-transparent")}><X className="h-4 w-4" aria-hidden="true" /></button>
      <ConfirmChoiceDialog open={confirm} onOpenChange={setConfirm} title="Xoá chỉ định mẫu?"
        description={`Chỉ định mẫu “${selected?.name ?? ""}” sẽ bị xoá khỏi danh sách chọn.`}
        choices={[{ label: "Xoá", variant: "danger", onClick: async () => {
          try {
            await remove.mutateAsync(selectedId);
            setSelectedId("");
            setConfirm(false);
          } catch {
            /* hook đã báo lỗi */
          }
        } }]} />
    </div>
  );
}

function PlanDialog({ row, followUp, onPlan, onClose }: {
  row: SheetRow; followUp: { is_enabled: boolean; date: string }; onPlan: (p: SheetPlan | null) => void; onClose: () => void;
}) {
  const [custom, setCustom] = useState(row.plan?.mode === "DATE");
  const yes = !custom && row.plan?.mode === "FOLLOW_UP";
  const min = new Date(Date.now() + (7 + 24) * 3600_000).toISOString().slice(0, 10);
  const date = row.plan?.mode === "DATE" ? row.plan.date ?? "" : "";
  const option = "flex w-full gap-2.5 rounded-xl p-3 text-left text-sm";
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="rounded-2xl sm:max-w-sm" data-testid="plan-dialog">
        <DialogHeader>
          <DialogTitle className="text-base">Chỉ định trước — {row.name}</DialogTitle>
          <DialogDescription className="text-sm font-medium text-foreground">Thực hiện ở lượt khám tiếp theo?</DialogDescription>
        </DialogHeader>
        <label className={cn(option, yes && "bg-accent", !followUp.is_enabled && "cursor-not-allowed")}>
          <input type="radio" name="plan" className="mt-0.5 h-4 w-4 accent-primary" checked={yes} disabled={!followUp.is_enabled}
            onChange={() => { setCustom(false); onPlan({ mode: "FOLLOW_UP" }); }} />
          <span>Có
            {!followUp.is_enabled
              ? <span className="mt-1 block text-xs text-destructive">Hẹn tái khám đang tắt. Bật Hẹn tái khám ở tab Tái khám trước.</span>
              : <span className="mt-1 block text-xs text-muted-foreground">Dịch vụ vào lượt khám tái khám ngày {formatVnDate(followUp.date)}.</span>}
          </span>
        </label>
        <div className={cn(option, custom && "bg-accent")}>
          <input id="plan-no" type="radio" name="plan" className="mt-0.5 h-4 w-4 accent-primary" checked={custom} onChange={() => setCustom(true)} />
          <div className="flex-1">
            <label htmlFor="plan-no">Không</label>
            {custom && (
              <>
                <div className="mt-2 flex items-center gap-2">
                  <input type="date" aria-label="Ngày thực hiện" min={min} className={FIELD} value={date}
                    onChange={(e) => { if (e.target.value >= min) onPlan({ mode: "DATE", date: e.target.value }); }} />
                  {date && <span className="shrink-0 text-xs">{weekdayVn(date)}</span>}
                </div>
                <span className="mt-1 block text-xs text-muted-foreground">Chọn ngày thực hiện. Dịch vụ vào một lượt không khám của ngày đó.</span>
              </>
            )}
          </div>
        </div>
        <div className="flex items-center justify-between">
          <button type="button" className="text-[13px] font-medium text-primary hover:underline" onClick={() => { onPlan(null); onClose(); }}>Bỏ chỉ định trước (thực hiện hôm nay)</button>
          <Button size="sm" onClick={onClose}>Xong</Button>
        </div>
      </DialogContent>
    </Dialog>
  );
}

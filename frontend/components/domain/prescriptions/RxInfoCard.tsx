"use client";

import { useState } from "react";
import { Check, Loader2, Plus, Save, X } from "lucide-react";
import { Input } from "@/components/ui/input";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { ConfirmChoiceDialog } from "@/components/domain/ConfirmChoiceDialog";
import type { PrescriptionTemplate } from "@/lib/api/prescriptions";
import { cn } from "@/lib/utils";

const LABEL = "mb-1 block text-[13px] text-muted-foreground";
const FIELD = "min-h-10 rounded-[10px] text-sm";
const ICON = "flex h-10 w-10 shrink-0 items-center justify-center rounded-[10px] border disabled:pointer-events-none disabled:opacity-40";

interface Props {
  editable: boolean;
  templates: PrescriptionTemplate[];
  onApplyTemplate: (t: PrescriptionTemplate) => void;
  /** true nếu lưu được */
  onCreateTemplate: (name: string) => Promise<boolean>;
  onDeleteTemplate: (id: string) => Promise<void>;
  days: string;
  onDays: (v: string) => void;
  options: { id: string; label: string }[];
  selected: string;
  onSelect: (id: string) => void;
  allergy: string;
  onAllergy: (v: string) => void;
  note: string;
  onNote: (v: string) => void;
  noteHints: string[];
  dirty: boolean;
  saving: boolean;
  savedAt: string | null;
  onSave: () => void;
}

/** Thẻ Thông tin toa: 2 hàng, không có tiêu đề. */
export function RxInfoCard(p: Props) {
  const [tplId, setTplId] = useState("");
  const [creating, setCreating] = useState(false);
  const [name, setName] = useState("");
  const [busy, setBusy] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const tpl = p.templates.find((t) => t.id === tplId);

  const saveTemplate = async () => {
    if (!name.trim() || busy) return;
    setBusy(true);
    try {
      if (await p.onCreateTemplate(name.trim())) {
        setCreating(false);
        setName("");
      }
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="space-y-3 rounded-2xl border bg-card px-5 py-4 [font-family:var(--font-roboto),var(--font-sans)]" data-testid="rx-info">
      <div className="flex flex-wrap items-end gap-2">
        <div className="min-w-60 flex-1">
          <span className={LABEL}>Toa mẫu</span>
          {creating ? (
            <Input autoFocus aria-label="Tên toa mẫu" placeholder="Nhập tên toa mẫu…" maxLength={200} className={FIELD} value={name} onChange={(e) => setName(e.target.value)}
              onKeyDown={(e) => { if (e.key === "Enter") void saveTemplate(); if (e.key === "Escape") setCreating(false); }} />
          ) : (
            <Select items={Object.fromEntries(p.templates.map((t) => [t.id, t.name]))} value={tplId || null} disabled={!p.editable}
              onValueChange={(v) => {
                setTplId(String(v ?? ""));
                const t = p.templates.find((x) => x.id === v);
                if (t) p.onApplyTemplate(t);
              }}>
              <SelectTrigger className={cn(FIELD, "w-full data-[size=default]:h-10")} aria-label="Toa mẫu"><SelectValue placeholder="Chọn mẫu…" /></SelectTrigger>
              <SelectContent>
                {p.templates.length === 0 && <p className="px-3 py-2 text-sm text-muted-foreground">Chưa có toa mẫu</p>}
                {p.templates.map((t) => <SelectItem key={t.id} value={t.id}>{t.name}</SelectItem>)}
              </SelectContent>
            </Select>
          )}
        </div>
        <button type="button" title="Tạo toa mẫu từ các thuốc trong bảng" aria-label="Tạo toa mẫu" aria-pressed={creating} disabled={!p.editable} onClick={() => setCreating((c) => !c)}
          className={cn(ICON, "text-primary", creating ? "border-amber-400 bg-amber-400" : "bg-card hover:bg-accent")}><Plus className="h-4 w-4" aria-hidden="true" /></button>
        <button type="button" title="Lưu toa mẫu" aria-label="Lưu toa mẫu" disabled={!creating || !name.trim() || busy} onClick={saveTemplate}
          className={cn(ICON, "border-primary bg-primary text-primary-foreground")}>{busy ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" /> : <Save className="h-4 w-4" aria-hidden="true" />}</button>
        <button type="button" title="Xoá toa mẫu" aria-label="Xoá toa mẫu" disabled={creating || !tpl || !p.editable} onClick={() => setConfirmDelete(true)}
          className={cn(ICON, "border-[#F86F6F] bg-[#FFE9E9] text-[#AF0000]")}><X className="h-4 w-4" aria-hidden="true" /></button>
        <div className="w-28">
          <label className={LABEL} htmlFor="rx-days">TG dùng</label>
          <div className="relative">
            <Input id="rx-days" inputMode="numeric" disabled={!p.editable} value={p.days} className={cn(FIELD, "pr-11 text-primary [font-family:var(--font-viga)]")} onChange={(e) => p.onDays(e.target.value.replace(/\D/g, "").slice(0, 4))} />
            <span className="pointer-events-none absolute right-3 top-1/2 -translate-y-1/2 text-xs text-muted-foreground">ngày</span>
          </div>
        </div>
        <div className="w-44">
          <span className={LABEL}>Toa trong ngày</span>
          <Select items={Object.fromEntries(p.options.map((o) => [o.id, o.label]))} value={p.selected} onValueChange={(v) => v && p.onSelect(String(v))}>
            <SelectTrigger className={cn(FIELD, "w-full data-[size=default]:h-10")} aria-label="Toa trong ngày"><SelectValue /></SelectTrigger>
            <SelectContent>{p.options.map((o) => <SelectItem key={o.id} value={o.id}>{o.label}</SelectItem>)}</SelectContent>
          </Select>
        </div>
      </div>
      <div className="flex flex-wrap items-end gap-3">
        <div className="min-w-56 flex-1">
          <label className={LABEL} htmlFor="rx-allergy">Ghi chú (dị ứng)</label>
          <Input id="rx-allergy" placeholder="Ghi chú dị ứng thuốc…" maxLength={2000} disabled={!p.editable} value={p.allergy} className={FIELD} onChange={(e) => p.onAllergy(e.target.value)} />
        </div>
        <div className="min-w-56 flex-1">
          <label className={LABEL} htmlFor="rx-note">Lời dặn BS</label>
          <Input id="rx-note" list="rx-note-hints" placeholder="Chọn hoặc gõ lời dặn…" maxLength={2000} disabled={!p.editable} value={p.note} className={FIELD} onChange={(e) => p.onNote(e.target.value)} />
          <datalist id="rx-note-hints">{p.noteHints.map((h) => <option key={h} value={h} />)}</datalist>
        </div>
        <span className="flex min-h-10 items-center gap-1.5 text-[13px] text-muted-foreground" data-testid="rx-save-state">
          {p.dirty ? <><span className="h-2 w-2 rounded-full bg-amber-500" />Chưa lưu thay đổi</> : p.savedAt ? <><Check className="h-4 w-4 text-[#23C559]" aria-hidden="true" />Đã lưu lúc {p.savedAt}</> : null}
        </span>
        <button type="button" onClick={p.onSave} disabled={!p.editable || !p.dirty || p.saving} data-testid="rx-save"
          className="inline-flex min-h-10 items-center gap-1.5 rounded-[10px] bg-primary px-4 text-sm font-medium text-primary-foreground disabled:pointer-events-none disabled:opacity-50">
          {p.saving ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" /> : <Save className="h-4 w-4" aria-hidden="true" />}Lưu
        </button>
      </div>

      <ConfirmChoiceDialog open={confirmDelete} onOpenChange={setConfirmDelete} title="Xoá toa mẫu?"
        description={`Toa mẫu “${tpl?.name ?? ""}” sẽ bị xoá khỏi danh sách chọn.`}
        choices={[{ label: "Xoá", variant: "danger", onClick: async () => { if (tpl) await p.onDeleteTemplate(tpl.id); setTplId(""); setConfirmDelete(false); } }]} />
    </section>
  );
}

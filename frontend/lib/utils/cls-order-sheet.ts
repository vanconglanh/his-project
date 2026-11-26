import type { ClsCatalogEntry, ClsOrderSheet, PlannedService, SaveClsOrderSheet, SheetPlan, ClsKind } from "@/lib/api/cls-order-sheet";

export interface SheetRow {
  key: string;
  /** Chỉ định đã lưu của lượt này */
  orderId?: string;
  /** Chỉ định trước đã lưu của lượt này */
  plannedId?: string;
  /** Lấy từ chỉ định trước của lượt khám cũ */
  fromPlannedId?: string;
  kind: ClsKind;
  code: string;
  name: string;
  groupName: string;
  quantity: number;
  note: string;
  unitPrice: number;
  isFree: boolean;
  status: string;
  locked: boolean;
  lockReason?: string | null;
  plan: SheetPlan | null;
}

export const serviceKey = (x: { kind: ClsKind; code: string }) => `${x.kind}:${x.code}`;

export function rowsFromSheet(s: ClsOrderSheet): SheetRow[] {
  return [
    ...s.items.map((i): SheetRow => ({
      key: i.id, orderId: i.id, kind: i.kind, code: i.code, name: i.name, groupName: i.group_name, quantity: i.quantity,
      note: i.note ?? "", unitPrice: i.unit_price, isFree: i.is_free, status: i.status, locked: i.locked, lockReason: i.lock_reason, plan: null,
    })),
    ...s.planned.map((p): SheetRow => ({ ...rowFromPlanned(p), plannedId: p.id, fromPlannedId: undefined, plan: { mode: p.mode, date: p.mode === "DATE" ? p.date : null } })),
  ];
}

export function rowFromPlanned(p: PlannedService): SheetRow {
  return {
    key: p.id, fromPlannedId: p.id, kind: p.kind, code: p.code, name: p.name, groupName: p.group_name, quantity: p.quantity,
    note: p.note ?? "", unitPrice: p.unit_price, isFree: p.is_free, status: "new", locked: false, plan: null,
  };
}

export function rowFromCatalog(e: ClsCatalogEntry, quantity = 1, isFree = false): SheetRow {
  return {
    key: `new-${serviceKey(e)}-${Math.random().toString(36).slice(2, 8)}`, kind: e.kind, code: e.code, name: e.name, groupName: e.group_name,
    quantity, note: "", unitPrice: e.unit_price, isFree, status: "new", locked: false, plan: null,
  };
}

const samePlan = (a: SheetPlan, b: SheetPlan) => a.mode === b.mode && (a.mode === "FOLLOW_UP" || a.date === b.date);

/** So bảng đang sửa với dữ liệu đã lưu. base: lúc bắt đầu sửa; current: mới nhất (dòng đã mất hoặc bị khoá ở nơi khác thì bỏ qua). */
export function diffSheet(rows: SheetRow[], base: SheetRow[], current: SheetRow[]): SaveClsOrderSheet {
  const out: SaveClsOrderSheet = { adds: [], updates: [], removes: [], planned_updates: [], planned_removes: [] };
  const now = new Map(current.map((r) => [r.key, r]));
  const kept = new Set(rows.map((r) => r.key));
  const addOf = (r: SheetRow, fromPlanned?: string) => ({
    kind: r.kind, code: r.code, quantity: r.quantity, note: r.note.trim() || null, is_free: r.isFree, plan: r.plan, from_planned_id: fromPlanned ?? null,
  });
  for (const r of rows) {
    if (!r.orderId && !r.plannedId) {
      out.adds.push(addOf(r, r.fromPlannedId));
      continue;
    }
    const old = now.get(r.key);
    if (!old || old.locked) continue;
    const changed = old.quantity !== r.quantity || old.note.trim() !== r.note.trim();
    if (r.orderId) {
      if (r.plan) {
        out.removes.push({ id: r.orderId, kind: r.kind });
        out.adds.push(addOf(r));
      } else if (changed) out.updates.push({ id: r.orderId, kind: r.kind, quantity: r.quantity, note: r.note.trim() || null });
    } else if (r.plannedId) {
      if (!r.plan) out.adds.push(addOf(r, r.plannedId));
      else if (changed || !old.plan || !samePlan(old.plan, r.plan))
        out.planned_updates.push({ id: r.plannedId, quantity: r.quantity, note: r.note.trim() || null, plan: r.plan });
    }
  }
  for (const b of base) {
    const cur = now.get(b.key);
    if (kept.has(b.key) || !cur || cur.locked) continue;
    if (b.orderId) out.removes.push({ id: b.orderId, kind: b.kind });
    else if (b.plannedId) out.planned_removes.push(b.plannedId);
  }
  return out;
}

export const isEmptyDiff = (d: SaveClsOrderSheet) => Object.values(d).every((x) => x.length === 0);

export const rowAmount = (r: SheetRow) => (r.isFree ? 0 : r.unitPrice * r.quantity);

/** Tìm không dấu, mọi từ phải khớp: "x quang" ra "X-quang". */
export function searchText(s: string) {
  return s.toLowerCase().normalize("NFD").replace(/\p{M}/gu, "").replace(/đ/g, "d").replace(/[^a-z0-9]+/g, " ").trim();
}

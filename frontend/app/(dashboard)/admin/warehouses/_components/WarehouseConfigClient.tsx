"use client";

// Man Cau hinh kho theo Figma "2. Kho" > 02.2 (K-101, K-504).
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Plus, Warehouse, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { Skeleton } from "@/components/ui/skeleton";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { HisStatusBadge } from "@/components/ui/status-badge";
import { useBranches } from "@/lib/hooks/use-branches";
import { useUsers } from "@/lib/hooks/use-users";
import { listLegalEntities } from "@/lib/api/legal-entities";
import { listWarehouseConfig, saveWarehouseConfig, type WarehouseConfig, type WarehouseDuty } from "@/lib/api/warehouse-config";
import { cn } from "@/lib/utils";

const DUTY_LABEL: Record<WarehouseDuty, string> = { MAKER: "Lập phiếu", APPROVER: "Duyệt", DELEGATE: "Duyệt thay" };

type Draft = {
  id: number | null;
  code: string;
  name: string;
  is_central: boolean;
  branch_id: number | null;
  is_active: boolean;
  legal_entity_id: number | null;
  staff: Array<{ user_id: string; full_name: string; duty: WarehouseDuty }>;
};

const empty: Draft = { id: null, code: "", name: "", is_central: false, branch_id: null, is_active: true, legal_entity_id: null, staff: [] };

function errMsg(e: unknown) {
  return (e as { response?: { data?: { error?: { message?: string } } } })?.response?.data?.error?.message ?? "Không lưu được cấu hình kho";
}

export function WarehouseConfigClient() {
  const qc = useQueryClient();
  const { data: list, isLoading } = useQuery({ queryKey: ["warehouse-config"], queryFn: listWarehouseConfig });
  const { data: branches } = useBranches({ page_size: 100 });
  const { data: legalEntities } = useQuery({ queryKey: ["legal-entities"], queryFn: listLegalEntities });
  const primaryLe = (legalEntities ?? []).find((l) => l.is_primary)?.id ?? null;
  const { data: users } = useUsers({ page_size: 200 } as never);
  const [selected, setSelected] = useState<number | "new" | null>(null);
  const [draft, setDraft] = useState<Draft>(empty);
  const [pickUser, setPickUser] = useState("");
  const [pickDuty, setPickDuty] = useState<WarehouseDuty>("MAKER");

  // Moi phap nhan 1 kho tong (9301): kiem theo phap nhan dang chon (mac dinh phap nhan chinh).
  const targetLe = draft.legal_entity_id ?? primaryLe;
  const hasCentral = (list ?? []).some(
    (w) => w.is_central && w.id !== draft.id && (w.legal_entity_id ?? primaryLe) === targetLe
  );

  useEffect(() => {
    if (selected === null && list && list.length > 0) setSelected(list[0].id);
  }, [list, selected]);

  useEffect(() => {
    if (selected === "new") { setDraft({ ...empty, is_central: !hasCentral ? true : false }); return; }
    const w = list?.find((x) => x.id === selected);
    if (w) setDraft({ id: w.id, code: w.code, name: w.name, is_central: w.is_central, branch_id: w.branch_id, is_active: w.is_active, legal_entity_id: w.legal_entity_id ?? null, staff: w.staff });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [selected, list]);

  const save = useMutation({
    mutationFn: () => saveWarehouseConfig(draft.id, {
      code: draft.code, name: draft.name, is_central: draft.is_central,
      branch_id: draft.is_central ? null : draft.branch_id, is_active: draft.is_active,
      legal_entity_id: draft.is_central ? draft.legal_entity_id : null,
      staff: draft.staff.map((s) => ({ user_id: s.user_id, duty: s.duty })),
    }),
    onSuccess: (w: WarehouseConfig) => {
      toast.success("Đã lưu cấu hình kho");
      qc.invalidateQueries({ queryKey: ["warehouse-config"] });
      qc.invalidateQueries({ queryKey: ["pharmacy"] });
      setSelected(w.id);
    },
    onError: (e) => toast.error(errMsg(e)),
  });

  const userOptions = useMemo(
    () => Object.fromEntries((users?.data ?? []).map((u) => [u.id, u.full_name || u.email])),
    [users]
  );
  const branchOptions = useMemo(
    () => Object.fromEntries((branches?.data ?? []).map((b) => [String(b.id), `${b.code} · ${b.name}`])),
    [branches]
  );

  return (
    <div className="grid gap-6 lg:grid-cols-[1fr_420px]">
      <div className="rounded-xl border bg-card">
        <div className="flex items-center justify-between px-4 py-3 border-b">
          <h3 className="text-sm font-semibold">Danh sách kho</h3>
          <Button size="sm" onClick={() => setSelected("new")}><Plus className="h-4 w-4 mr-1" />Thêm kho</Button>
        </div>
        {isLoading ? (
          <div className="p-4 space-y-2">{Array.from({ length: 4 }).map((_, i) => <Skeleton key={i} className="h-10" />)}</div>
        ) : (list ?? []).length === 0 ? (
          <div className="p-8 text-center text-sm text-muted-foreground">
            Chưa có kho nào. Tạo kho tổng trước, sau đó tạo các kho chi nhánh.
          </div>
        ) : (
          <table className="w-full text-sm">
            <thead className="text-xs text-muted-foreground">
              <tr className="border-b">
                <th className="text-left font-medium px-4 py-2">Mã kho</th>
                <th className="text-left font-medium px-4 py-2">Tên kho</th>
                <th className="text-left font-medium px-4 py-2">Loại kho</th>
                <th className="text-left font-medium px-4 py-2">Pháp nhân</th>
                <th className="text-left font-medium px-4 py-2">Chi nhánh</th>
                <th className="text-left font-medium px-4 py-2">Trạng thái</th>
              </tr>
            </thead>
            <tbody>
              {list!.map((w) => (
                <tr
                  key={w.id}
                  onClick={() => setSelected(w.id)}
                  className={cn("border-b last:border-0 cursor-pointer hover:bg-muted/40", selected === w.id && "bg-primary/5")}
                >
                  <td className="px-4 py-2.5 font-mono text-xs">{w.code}</td>
                  <td className="px-4 py-2.5 font-medium">
                    {w.is_central && <Warehouse className="inline h-4 w-4 mr-1 text-primary" aria-hidden />}{w.name}
                  </td>
                  <td className="px-4 py-2.5">{w.is_central ? "Kho tổng" : "Kho chi nhánh"}</td>
                  <td className="px-4 py-2.5">{w.legal_entity_name ?? "-"}</td>
                  <td className="px-4 py-2.5 text-muted-foreground">{w.is_central ? "Không thuộc chi nhánh" : w.branch_name ?? "-"}</td>
                  <td className="px-4 py-2.5">
                    <HisStatusBadge variant={w.is_active ? "done" : "waiting"} hideIcon>{w.is_active ? "Hoạt động" : "Ngưng"}</HisStatusBadge>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        <p className="px-4 py-3 text-xs text-muted-foreground border-t">
          Mỗi pháp nhân có một kho tổng. PO và GRN chỉ chọn được kho tổng; chi nhánh nhận hàng qua phiếu chuyển kho.
        </p>
      </div>

      {selected !== null && (
        <form
          className="rounded-xl border bg-card p-4 space-y-4 h-fit"
          onSubmit={(e) => { e.preventDefault(); save.mutate(); }}
        >
          <h3 className="text-sm font-semibold">
            {draft.id == null ? "Kho mới" : `${draft.code} · ${draft.name}`}
          </h3>
          <div className="grid grid-cols-2 gap-3">
            <div className="space-y-1">
              <Label>Mã kho *</Label>
              <Input value={draft.code} onChange={(e) => setDraft({ ...draft, code: e.target.value.toUpperCase() })} placeholder="KHO-D1" />
            </div>
            <div className="space-y-1">
              <Label>Tên kho *</Label>
              <Input value={draft.name} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
            </div>
          </div>
          <div className="space-y-1">
            <Label>Loại kho</Label>
            <div className="inline-flex rounded-lg border bg-muted/40 p-1 gap-1">
              {([true, false] as const).map((c) => (
                <button
                  key={String(c)}
                  type="button"
                  disabled={c && hasCentral}
                  title={c && hasCentral ? "Pháp nhân này đã có kho tổng. Chọn pháp nhân khác hoặc tạo kho chi nhánh." : undefined}
                  onClick={() => setDraft({ ...draft, is_central: c })}
                  className={cn("px-3 py-1.5 text-sm rounded-md disabled:opacity-40",
                    draft.is_central === c ? "bg-primary text-primary-foreground" : "text-muted-foreground")}
                >
                  {c ? "Kho tổng" : "Kho chi nhánh"}
                </button>
              ))}
            </div>
          </div>
          <div className="space-y-1">
            <Label>Chi nhánh</Label>
            {draft.is_central ? (
              <div className="space-y-1">
                <p className="text-sm text-muted-foreground">Không áp dụng: kho tổng thuộc pháp nhân</p>
                <Label htmlFor="wh-legal">Pháp nhân</Label>
                <select
                  id="wh-legal"
                  value={draft.legal_entity_id ? String(draft.legal_entity_id) : ""}
                  onChange={(e) => setDraft({ ...draft, legal_entity_id: e.target.value ? Number(e.target.value) : null })}
                  className="h-9 w-full rounded-md border bg-background px-3 text-sm"
                >
                  <option value="">— Pháp nhân chính —</option>
                  {(legalEntities ?? []).map((l) => (
                    <option key={l.id} value={String(l.id)}>{l.code} · {l.legal_name || l.name}</option>
                  ))}
                </select>
              </div>
            ) : (
              <Select
                items={branchOptions}
                value={draft.branch_id ? String(draft.branch_id) : ""}
                onValueChange={(v) => setDraft({ ...draft, branch_id: v ? Number(v) : null })}
              >
                <SelectTrigger><SelectValue placeholder="Chọn chi nhánh" /></SelectTrigger>
                <SelectContent>
                  {Object.entries(branchOptions).map(([k, l]) => <SelectItem key={k} value={k}>{l}</SelectItem>)}
                </SelectContent>
              </Select>
            )}
          </div>
          <div className="space-y-2">
            <Label>Nhân sự được gán</Label>
            {draft.staff.length === 0 && <p className="text-xs text-muted-foreground">Chưa gán nhân sự.</p>}
            <ul className="space-y-1">
              {draft.staff.map((s, i) => (
                <li key={`${s.user_id}-${s.duty}`} className="flex items-center justify-between rounded-md bg-muted/40 px-3 py-1.5 text-sm">
                  <span>{s.full_name || userOptions[s.user_id]} <span className="text-xs text-muted-foreground">· {DUTY_LABEL[s.duty]}</span></span>
                  <button type="button" aria-label="Bỏ gán" onClick={() => setDraft({ ...draft, staff: draft.staff.filter((_, j) => j !== i) })}>
                    <X className="h-4 w-4 text-muted-foreground" />
                  </button>
                </li>
              ))}
            </ul>
            <div className="flex gap-2">
              <Select items={userOptions} value={pickUser} onValueChange={(v) => setPickUser((v as string) ?? "")}>
                <SelectTrigger className="flex-1"><SelectValue placeholder="Chọn nhân sự" /></SelectTrigger>
                <SelectContent>
                  {Object.entries(userOptions).map(([k, l]) => <SelectItem key={k} value={k}>{l}</SelectItem>)}
                </SelectContent>
              </Select>
              <Select items={DUTY_LABEL} value={pickDuty} onValueChange={(v) => setPickDuty((v as WarehouseDuty) ?? "MAKER")}>
                <SelectTrigger className="w-32"><SelectValue /></SelectTrigger>
                <SelectContent>
                  {Object.entries(DUTY_LABEL).map(([k, l]) => <SelectItem key={k} value={k}>{l}</SelectItem>)}
                </SelectContent>
              </Select>
              <Button
                type="button"
                variant="outline"
                disabled={!pickUser}
                onClick={() => {
                  if (draft.staff.some((s) => s.user_id === pickUser && s.duty === pickDuty)) return;
                  setDraft({ ...draft, staff: [...draft.staff, { user_id: pickUser, full_name: userOptions[pickUser] ?? "", duty: pickDuty }] });
                  setPickUser("");
                }}
              >
                Gán
              </Button>
            </div>
            <p className="text-xs text-muted-foreground">
              Nhân sự chi nhánh chỉ thấy kho của mình; kho tổng thấy mọi kho. Quản lý hệ thống duyệt thay khi phiếu chờ quá 1 ngày.
            </p>
          </div>
          <label className="flex items-center gap-2 cursor-pointer">
            <Switch checked={draft.is_active} onCheckedChange={(v) => setDraft({ ...draft, is_active: v })} aria-label="Hoạt động" />
            <span className="text-sm">Hoạt động</span>
          </label>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="ghost" onClick={() => setSelected(list?.[0]?.id ?? null)}>Hủy</Button>
            <Button type="submit" disabled={save.isPending}>{save.isPending ? "Đang lưu..." : "Lưu"}</Button>
          </div>
        </form>
      )}
    </div>
  );
}

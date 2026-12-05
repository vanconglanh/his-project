"use client";

import { useEffect, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Plus, Star } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { Skeleton } from "@/components/ui/skeleton";
import { HisStatusBadge } from "@/components/ui/status-badge";
import {
  deactivateLegalEntity, getLegalEntity, listLegalEntities, saveLegalEntity, setPrimaryLegalEntity,
  type LegalEntity, type LegalEntityRequest,
} from "@/lib/api/legal-entities";
import { cn } from "@/lib/utils";
import { LegalEntityConfigPanel } from "./LegalEntityConfigPanel";

const empty: LegalEntityRequest = {
  code: "", name: "", legal_name: null, tax_code: null, cskcb_code: null,
  address: null, phone: null, email: null, invoice_email: null, is_active: true,
};

function errMsg(e: unknown) {
  return (e as { response?: { data?: { error?: { message?: string } } } })?.response?.data?.error?.message
    ?? "Không lưu được pháp nhân";
}

const FIELDS: Array<{ key: keyof LegalEntityRequest; label: string; placeholder?: string }> = [
  { key: "legal_name", label: "Tên pháp nhân (in hoá đơn)", placeholder: "Công ty TNHH ..." },
  { key: "tax_code", label: "Mã số thuế" },
  { key: "cskcb_code", label: "Mã CSKCB (dự phòng khi chi nhánh chưa có)" },
  { key: "address", label: "Địa chỉ" },
  { key: "phone", label: "Điện thoại" },
  { key: "email", label: "Email" },
  { key: "invoice_email", label: "Email hoá đơn điện tử" },
];

export function LegalEntitiesClient() {
  const qc = useQueryClient();
  const { data: list, isLoading } = useQuery({ queryKey: ["legal-entities"], queryFn: listLegalEntities });
  const [selected, setSelected] = useState<number | "new" | null>(null);
  const [draft, setDraft] = useState<LegalEntityRequest>(empty);

  useEffect(() => {
    if (selected === null && list && list.length > 0) setSelected(list[0].id);
  }, [list, selected]);

  useEffect(() => {
    if (selected === "new") { setDraft(empty); return; }
    const x = list?.find((l) => l.id === selected);
    if (x) {
      const { id: _id, is_primary: _p, branch_count: _b, central_warehouse_count: _c, ...rest } = x;
      setDraft(rest);
    }
  }, [selected, list]);

  const current: LegalEntity | undefined = typeof selected === "number" ? list?.find((l) => l.id === selected) : undefined;

  // UAT r3 S1-E20: bấm Lưu 2 lần nhanh gửi 2 POST vì isPending chưa kịp cập nhật → chặn bằng ref đồng bộ.
  const savingRef = useRef(false);
  const save = useMutation({
    mutationFn: () => saveLegalEntity(typeof selected === "number" ? selected : null, draft),
    onSettled: () => { savingRef.current = false; },
    onSuccess: (x) => {
      toast.success("Đã lưu pháp nhân");
      qc.invalidateQueries({ queryKey: ["legal-entities"] });
      // Panel Cấu hình pháp nhân hiển thị MST từ cache riêng → làm mới để không hiện/ghi giá trị cũ.
      qc.invalidateQueries({ queryKey: ["legal-entity-config"] });
      setSelected(x.id);
    },
    onError: (e) => toast.error(errMsg(e)),
  });

  const primary = useMutation({
    mutationFn: (id: number) => setPrimaryLegalEntity(id),
    onSuccess: () => {
      toast.success("Đã đặt pháp nhân chính");
      qc.invalidateQueries({ queryKey: ["legal-entities"] });
    },
    onError: (e) => toast.error(errMsg(e)),
  });

  const deactivate = useMutation({
    mutationFn: (id: number) => deactivateLegalEntity(id),
    onSuccess: () => {
      toast.success("Đã ngưng hoạt động pháp nhân");
      qc.invalidateQueries({ queryKey: ["legal-entities"] });
    },
    onError: (e) => toast.error(errMsg(e)),
  });

  const { data: detail } = useQuery({
    queryKey: ["legal-entities", "detail", current?.id],
    queryFn: () => getLegalEntity(current!.id),
    enabled: current !== undefined,
  });

  return (
    <div className="space-y-6">
    <div className="grid gap-6 lg:grid-cols-[1fr_420px]">
      <div className="rounded-xl border bg-card">
        <div className="flex items-center justify-between px-4 py-3 border-b">
          <h3 className="text-sm font-semibold">Danh sách pháp nhân</h3>
          <Button size="sm" onClick={() => setSelected("new")}><Plus className="h-4 w-4 mr-1" />Thêm pháp nhân</Button>
        </div>
        {isLoading ? (
          <div className="p-4 space-y-2">{Array.from({ length: 3 }).map((_, i) => <Skeleton key={i} className="h-10" />)}</div>
        ) : (list ?? []).length === 0 ? (
          <div className="p-8 text-center text-sm text-muted-foreground">Chưa có pháp nhân nào.</div>
        ) : (
          <table className="w-full text-sm">
            <thead className="text-xs text-muted-foreground">
              <tr className="border-b">
                <th className="text-left font-medium px-4 py-2">Mã</th>
                <th className="text-left font-medium px-4 py-2">Tên</th>
                <th className="text-left font-medium px-4 py-2">MST</th>
                <th className="text-right font-medium px-4 py-2">Chi nhánh</th>
                <th className="text-right font-medium px-4 py-2">Kho tổng</th>
                <th className="text-left font-medium px-4 py-2">Trạng thái</th>
              </tr>
            </thead>
            <tbody>
              {list!.map((l) => (
                <tr
                  key={l.id}
                  onClick={() => setSelected(l.id)}
                  className={cn("border-b last:border-0 cursor-pointer hover:bg-muted/40", selected === l.id && "bg-primary/5")}
                >
                  <td className="px-4 py-2.5 font-mono text-xs">{l.code}</td>
                  <td className="px-4 py-2.5 font-medium">
                    {l.is_primary && <Star className="inline h-4 w-4 mr-1 text-amber-500" aria-label="Pháp nhân chính" />}
                    {l.legal_name || l.name}
                  </td>
                  <td className="px-4 py-2.5">{l.tax_code ?? "-"}</td>
                  <td className="px-4 py-2.5 text-right">{l.branch_count}</td>
                  <td className="px-4 py-2.5 text-right">{l.central_warehouse_count}</td>
                  <td className="px-4 py-2.5">
                    <HisStatusBadge variant={l.is_active ? "done" : "waiting"} hideIcon>
                      {l.is_primary ? "Pháp nhân chính" : l.is_active ? "Hoạt động" : "Ngưng"}
                    </HisStatusBadge>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        <p className="px-4 py-3 text-xs text-muted-foreground border-t">
          Thêm người dùng và gán vai trò thực hiện ở cấp pháp nhân (màn Người dùng). Chọn pháp nhân cho chi nhánh ở màn Chi nhánh.
        </p>
      </div>

      {selected !== null && (
        <form className="rounded-xl border bg-card p-4 space-y-4 h-fit" onSubmit={(e) => {
          e.preventDefault();
          if (savingRef.current) return;
          savingRef.current = true;
          save.mutate();
        }}>
          <div className="flex items-center justify-between gap-2">
            <h3 className="text-sm font-semibold">{selected === "new" ? "Pháp nhân mới" : `${draft.code} · ${draft.name}`}</h3>
            {current && !current.is_primary && (
              <Button type="button" size="sm" variant="outline" disabled={primary.isPending} onClick={() => primary.mutate(current.id)}>
                <Star className="h-4 w-4 mr-1" />Đặt làm pháp nhân chính
              </Button>
            )}
          </div>
          {current && (
            // UAT r3 S1-L11: luôn hiện khối Chi nhánh / Kho tổng (số đếm lấy từ danh sách khi chi tiết chưa tải xong)
            <div className="rounded-lg bg-muted/40 p-3 text-xs space-y-1">
              <div><span className="font-medium">Chi nhánh ({detail ? detail.branches.length : current.branch_count}):</span>{" "}
                {!detail ? "đang tải…" : detail.branches.length === 0 ? "chưa có" : detail.branches.map((b) => `${b.code} · ${b.name}`).join(", ")}</div>
              <div><span className="font-medium">Kho tổng ({detail ? detail.central_warehouses.length : current.central_warehouse_count}):</span>{" "}
                {!detail ? "đang tải…" : detail.central_warehouses.length === 0 ? "chưa có" : detail.central_warehouses.map((w) => `${w.code} · ${w.name}`).join(", ")}</div>
            </div>
          )}
          <div className="grid grid-cols-2 gap-3">
            <div className="space-y-1">
              <Label>Mã *</Label>
              <Input value={draft.code} maxLength={20} onChange={(e) => setDraft({ ...draft, code: e.target.value.toUpperCase() })} placeholder="PN01" />
            </div>
            <div className="space-y-1">
              <Label>Tên ngắn *</Label>
              <Input value={draft.name} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
            </div>
          </div>
          {FIELDS.map((f) => (
            <div key={f.key} className="space-y-1">
              <Label>{f.label}</Label>
              <Input
                value={(draft[f.key] as string | null) ?? ""}
                placeholder={f.placeholder}
                onChange={(e) => setDraft({ ...draft, [f.key]: e.target.value || null })}
              />
            </div>
          ))}
          <label className="flex items-center gap-2 cursor-pointer">
            <Switch
              checked={draft.is_active}
              disabled={current?.is_primary}
              onCheckedChange={(v) => setDraft({ ...draft, is_active: v })}
              aria-label="Hoạt động"
            />
            <span className="text-sm">Hoạt động</span>
          </label>
          <div className="flex justify-end gap-2">
            {current && !current.is_primary && current.is_active && (
              <Button
                type="button" variant="outline" disabled={deactivate.isPending}
                onClick={() => { if (window.confirm("Ngưng hoạt động pháp nhân này?")) deactivate.mutate(current.id); }}
              >Ngưng hoạt động</Button>
            )}
            <Button type="button" variant="ghost" onClick={() => setSelected(list?.[0]?.id ?? null)}>Hủy</Button>
            <Button type="submit" disabled={save.isPending}>{save.isPending ? "Đang lưu..." : "Lưu"}</Button>
          </div>
        </form>
      )}
    </div>
    {current && <LegalEntityConfigPanel id={current.id} />}
    </div>
  );
}

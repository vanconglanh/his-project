"use client";

import { useEffect, useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { AdminLoading, apiErrorOf } from "@/components/domain/AdminStates";
import { useLegalEntityConfig, useSaveBranchOverride, useSaveLegalEntityConfig } from "@/lib/hooks/use-branch-config";
import type { BranchOverride } from "@/lib/api/branch-config";
import { LegalEntityRules } from "./legal-entity-rules";

/** Cấu hình pháp nhân (Figma 660-73): thông tin pháp lý, mặc định cho chi nhánh, giá trị theo chi nhánh. */
export function LegalEntityConfigPanel({ id }: { id: number }) {
  const { data, isLoading } = useLegalEntityConfig(id);
  const save = useSaveLegalEntityConfig(id);
  const [f, setF] = useState({ print_name: "", license_no: "", dtqg_link_code: "", debt: "14", petty: "0" });
  const [err, setErr] = useState<string | null>(null);

  useEffect(() => {
    if (!data) return;
    setF({
      print_name: data.print_name ?? "", license_no: data.license_no ?? "",
      dtqg_link_code: data.dtqg_link_code ?? "", debt: String(data.default_debt_days), petty: String(data.default_petty_cash),
    });
    setErr(null);
  }, [data]);

  if (isLoading) return <AdminLoading rows={4} />;
  if (!data) return null;

  function submit() {
    // MST không sửa ở đây (chỉ sửa ở form Thông tin pháp nhân) → không validate / không gửi.
    const e = LegalEntityRules.validate("", f.debt, f.petty);
    setErr(e);
    if (e) return;
    save.mutate(
      {
        // PATCH: chuỗi rỗng = xoá; không gửi tax_code để không ghi đè MST vừa sửa ở form trên.
        print_name: f.print_name.trim(), license_no: f.license_no.trim(), dtqg_link_code: f.dtqg_link_code.trim(),
        default_debt_days: Number(f.debt), default_petty_cash: Number(f.petty),
      },
      { onSuccess: () => toast.success("Đã lưu cấu hình pháp nhân"), onError: (x) => setErr(apiErrorOf(x).message) },
    );
  }

  const set = (k: keyof typeof f) => (e: React.ChangeEvent<HTMLInputElement>) => setF({ ...f, [k]: e.target.value });

  return (
    <section className="space-y-6 rounded-xl border bg-card p-4">
      <div>
        <h3 className="text-base font-semibold">Cấu hình pháp nhân</h3>
        <p className="text-xs text-muted-foreground">
          Thông tin pháp lý và giá trị mặc định cho chi nhánh. Mọi thay đổi ghi nhật ký: ai, lúc nào, giá trị cũ và mới.
        </p>
      </div>

      <div className="space-y-3">
        <h4 className="text-sm font-semibold">Thông tin pháp nhân</h4>
        <div className="grid gap-3 md:grid-cols-2">
          <div className="space-y-1"><Label>Tên pháp nhân</Label><Input value={data.name} readOnly disabled /></div>
          <div className="space-y-1"><Label>Tên in trên phiếu</Label><Input value={f.print_name} onChange={set("print_name")} />
            <p className="text-xs text-amber-600">Chưa áp dụng vào nghiệp vụ — chỉ lưu cấu hình.</p></div>
          <div className="space-y-1"><Label>Mã số thuế (MST người bán)</Label>
            <Input value={data.tax_code ?? "Chưa có MST"} readOnly disabled />
            <p className="text-xs text-muted-foreground">Sửa MST ở form thông tin pháp nhân phía trên.</p></div>
          <div className="space-y-1"><Label>Giấy phép hoạt động</Label>
            <Input value={f.license_no} onChange={set("license_no")} placeholder="Nhập số giấy phép" /></div>
          <div className="space-y-1"><Label>Mã liên thông đơn thuốc quốc gia</Label>
            <Input value={f.dtqg_link_code} onChange={set("dtqg_link_code")} />
            <p className="text-xs text-muted-foreground">
              {f.dtqg_link_code.trim() ? "Chỉ lưu mã, không lưu token." : "Chưa dùng · chưa gửi đơn thuốc"}
            </p></div>
          <div className="space-y-1"><Label>Kho tổng</Label>
            <Input value={data.central_warehouse_code ?? "Chưa có kho tổng"} readOnly disabled />
            <p className="text-xs text-muted-foreground">Kho tổng thuộc pháp nhân, không thuộc chi nhánh.</p></div>
        </div>
      </div>

      <div className="space-y-3">
        <h4 className="text-sm font-semibold">Mặc định cho chi nhánh</h4>
        <p className="text-xs text-amber-600">
          Hạn công nợ, mức petty cash và tiền tố chứng từ hiện chỉ được lưu, chưa áp dụng vào hoá đơn / công nợ / cảnh báo.
        </p>
        <div className="grid gap-3 md:grid-cols-2">
          <div className="space-y-1"><Label>Hạn thanh toán công nợ mặc định (ngày)</Label>
            <Input type="number" min={0} value={f.debt} onChange={set("debt")} /></div>
          <div className="space-y-1"><Label>Mức petty cash gửi thông báo (₫)</Label>
            <Input type="number" min={0} value={f.petty} onChange={set("petty")} /></div>
        </div>
      </div>

      {err && <p role="alert" className="text-sm text-destructive">{err}</p>}
      <div className="flex justify-end">
        <Button onClick={submit} disabled={save.isPending}>{save.isPending ? "Đang lưu..." : "Lưu cấu hình"}</Button>
      </div>

      <BranchOverrides id={id} rows={data.branches} defaultDebt={data.default_debt_days} defaultPetty={data.default_petty_cash} />
    </section>
  );
}

function BranchOverrides({ id, rows, defaultDebt, defaultPetty }: {
  id: number; rows: BranchOverride[]; defaultDebt: number; defaultPetty: number;
}) {
  return (
    <div className="space-y-2">
      <h4 className="text-sm font-semibold">Giá trị theo chi nhánh</h4>
      <div className="overflow-x-auto rounded-lg border">
        <table className="w-full text-sm">
          <thead className="text-xs text-muted-foreground">
            <tr className="border-b">
              <th className="px-3 py-2 text-left font-medium">Chi nhánh</th>
              <th className="px-3 py-2 text-left font-medium">Ghi đè riêng</th>
              <th className="px-3 py-2 text-left font-medium">Hạn công nợ (ngày)</th>
              <th className="px-3 py-2 text-left font-medium">Mức petty cash</th>
              <th className="px-3 py-2 text-left font-medium">Tiền tố chứng từ</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {rows.map((r) => <OverrideRow key={r.branch_id} id={id} row={r} defaultDebt={defaultDebt} defaultPetty={defaultPetty} />)}
            {rows.length === 0 && (
              <tr><td colSpan={6} className="px-3 py-4 text-center text-muted-foreground">Pháp nhân chưa có chi nhánh.</td></tr>
            )}
          </tbody>
        </table>
      </div>
      <p className="text-xs text-muted-foreground">Chi nhánh không đặt thì lấy giá trị mặc định của pháp nhân. Tiền tố chứng từ luôn riêng từng chi nhánh.</p>
    </div>
  );
}

function OverrideRow({ id, row, defaultDebt, defaultPetty }: {
  id: number; row: BranchOverride; defaultDebt: number; defaultPetty: number;
}) {
  const save = useSaveBranchOverride(id);
  const [debt, setDebt] = useState(row.debt_days?.toString() ?? "");
  const [petty, setPetty] = useState(row.petty_cash_limit?.toString() ?? "");
  useEffect(() => { setDebt(row.debt_days?.toString() ?? ""); setPetty(row.petty_cash_limit?.toString() ?? ""); }, [row]);
  const overridden = row.debt_days != null || row.petty_cash_limit != null;
  const bad = (v: string) => v !== "" && !(Number(v) >= 0);

  return (
    <tr className="border-b last:border-0">
      <td className="px-3 py-2 font-medium">{row.code}</td>
      <td className="px-3 py-2">{overridden ? "Được" : "Không"}</td>
      <td className="px-3 py-2"><Input type="number" min={0} className="h-8 w-28" value={debt}
        placeholder={`Mặc định ${defaultDebt}`} onChange={(e) => setDebt(e.target.value)} /></td>
      <td className="px-3 py-2"><Input type="number" min={0} className="h-8 w-36" value={petty}
        placeholder={`Mặc định ${defaultPetty}`} onChange={(e) => setPetty(e.target.value)} /></td>
      <td className="px-3 py-2">{row.invoice_prefix ?? "—"} <span className="text-xs text-muted-foreground">Luôn riêng</span></td>
      <td className="px-3 py-2 text-right">
        <Button size="sm" variant="outline" disabled={save.isPending || bad(debt) || bad(petty)}
          onClick={() => save.mutate(
            { branchId: row.branch_id, body: { debt_days: debt === "" ? null : Number(debt), petty_cash_limit: petty === "" ? null : Number(petty), invoice_prefix: row.invoice_prefix } },
            { onSuccess: () => toast.success(`Đã lưu cấu hình ${row.code}`), onError: (e) => toast.error(apiErrorOf(e).message) },
          )}>Lưu</Button>
      </td>
    </tr>
  );
}

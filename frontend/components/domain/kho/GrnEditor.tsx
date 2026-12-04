"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Skeleton } from "@/components/ui/skeleton";
import { PrintDocButton } from "./PrintDocButton";
import { DrugAutocomplete } from "@/components/domain/DrugAutocomplete";
import { useSuppliers } from "@/lib/hooks/use-suppliers";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { cn } from "@/lib/utils";
import {
  apiErrorMessage, getGrn, getPo, grnAction, lotSuggestions, saveGrn, GRN_STATUS_LABEL, type GrnDetail,
} from "@/lib/api/warehouse-docs";
import { ApprovalActions, HistoryList, Section, StatusPill, StatusSteps, fmtDateTime, fmtMoney, fmtNum, selectCls, useIsMe } from "./KhoShared";

interface Line {
  drug_id: string;
  label: string;
  unit: string;
  pack_unit: string | null;
  pack_factor: number;
  unit_kind: "PACK" | "BASE";
  po_item_id: string | null;
  po_qty: number | null;
  received_before: number;
  quantity: number;
  lot_no: string;
  expiry_date: string;
  unit_price: number;
  vat_percent: number;
  sale_price: string;
  diff_reason: string;
}

const fromDetail = (g: GrnDetail): Line[] =>
  g.items.map((i) => ({
    drug_id: i.drug_id,
    label: `${i.drug_code ?? ""} — ${i.drug_name ?? ""}`,
    unit: i.unit ?? "",
    pack_unit: i.pack_unit,
    pack_factor: i.unit_kind === "PACK" ? i.pack_factor : 1,
    unit_kind: i.unit_kind,
    po_item_id: i.po_item_id,
    po_qty: i.po_quantity,
    received_before: i.received_before,
    quantity: i.quantity,
    lot_no: i.lot_no ?? "",
    expiry_date: i.expiry_date ?? "",
    unit_price: i.unit_price,
    vat_percent: i.vat_percent,
    sale_price: i.sale_price != null ? String(i.sale_price) : "",
    diff_reason: i.diff_reason ?? "",
  }));

function LotCell({ line, warehouseId, editable, onChange }: { line: Line; warehouseId: number | null; editable: boolean; onChange: (p: Partial<Line>) => void }) {
  const { data } = useQuery({
    queryKey: ["kho-lots", line.drug_id, warehouseId],
    queryFn: () => lotSuggestions(line.drug_id, warehouseId),
    enabled: editable && !!line.drug_id,
    staleTime: 60_000,
  });
  const listId = `lots-${line.drug_id}`;
  const dupDiffExp = (data ?? []).some((s) => s.lot_no.toLowerCase() === line.lot_no.trim().toLowerCase() && line.expiry_date && s.expiry_date && s.expiry_date !== line.expiry_date);
  if (!editable) return <span>{line.lot_no || "—"}</span>;
  return (
    <div>
      <Input
        list={listId}
        className={cn("w-28", !line.lot_no.trim() && "border-red-500")}
        value={line.lot_no}
        placeholder="Nhập số lô"
        onChange={(e) => {
          const lot = e.target.value;
          const hit = (data ?? []).find((s) => s.lot_no.toLowerCase() === lot.trim().toLowerCase());
          onChange(hit?.expiry_date ? { lot_no: lot, expiry_date: hit.expiry_date } : { lot_no: lot });
        }}
      />
      <datalist id={listId}>
        {(data ?? []).map((s) => <option key={s.lot_no} value={s.lot_no}>{`HSD ${s.expiry_date ?? "—"} · tồn ${s.quantity}`}</option>)}
      </datalist>
      {dupDiffExp && <div className="text-xs text-amber-700">Lô đã có với HSD khác</div>}
    </div>
  );
}

/** GRN theo Figma 04.1–04.4 (K-203..K-206, Lark HIS-039/HIS-055). Tồn chỉ tăng khi kế toán duyệt. */
export function GrnEditor({ id, poId }: { id: string | null; poId?: string | null }) {
  const router = useRouter();
  const qc = useQueryClient();
  const { has } = usePermissions();
  const { data: grn, isLoading } = useQuery({ queryKey: ["kho-grn-detail", id], queryFn: () => getGrn(id!), enabled: !!id });
  const effectivePoId = grn?.purchase_order_id ?? poId ?? null;
  const { data: po } = useQuery({ queryKey: ["kho-po-detail", effectivePoId], queryFn: () => getPo(effectivePoId!), enabled: !!effectivePoId });
  const { data: suppliers } = useSuppliers({ page_size: 200 });
  const isMine = useIsMe(grn?.maker_id);

  const [hdr, setHdr] = useState({
    supplier_id: "", received_date: new Date().toISOString().slice(0, 10), invoice_no: "", invoice_series: "",
    invoice_date: "", contract_no: "", outside_po_reason: "", note: "",
  });
  const [lines, setLines] = useState<Line[]>([]);
  const [adding, setAdding] = useState(false);

  useEffect(() => {
    if (!grn) return;
    setHdr({
      supplier_id: grn.supplier_id ?? "", received_date: grn.received_date ?? "", invoice_no: grn.invoice_no ?? "",
      invoice_series: grn.invoice_series ?? "", invoice_date: grn.invoice_date ?? "", contract_no: grn.contract_no ?? "",
      outside_po_reason: grn.outside_po_reason ?? "", note: grn.note ?? "",
    });
    setLines(fromDetail(grn));
  }, [grn]);

  // Tạo mới từ PO: tự điền dòng còn lại của PO
  useEffect(() => {
    if (id || !po || lines.length > 0) return;
    setHdr((h) => ({ ...h, supplier_id: po.supplier_id, contract_no: po.contract_no ?? "" }));
    setLines(
      po.items
        .filter((i) => i.quantity_ordered > i.quantity_received)
        .map((i) => ({
          drug_id: i.drug_id, label: `${i.drug_code ?? ""} — ${i.drug_name ?? ""}`, unit: i.unit ?? "", pack_unit: i.pack_unit,
          pack_factor: i.pack_factor, unit_kind: "PACK" as const, po_item_id: i.id, po_qty: i.quantity_ordered,
          received_before: i.quantity_received, quantity: i.quantity_ordered - i.quantity_received, lot_no: "", expiry_date: "",
          unit_price: i.unit_price, vat_percent: 0, sale_price: "", diff_reason: "",
        })),
    );
  }, [id, po, lines.length]);

  const status = grn?.status ?? "DRAFT";
  const editable = (!id || status === "DRAFT") && has("warehouse.write");
  const set = (i: number, p: Partial<Line>) => setLines((ls) => ls.map((l, j) => (j === i ? { ...l, ...p } : l)));

  const totals = useMemo(() => {
    let amount = 0, vat = 0;
    for (const l of lines) {
      const a = l.quantity * l.unit_price;
      amount += a; vat += (a * l.vat_percent) / 100;
    }
    return { amount, vat, total: amount + vat };
  }, [lines]);

  const localErrors = lines.map((l) => {
    if (!(l.quantity > 0)) return "SL phải > 0";
    if (!l.lot_no.trim()) return "Thiếu số lô";
    if (!l.expiry_date) return "Thiếu HSD";
    const diff = l.po_qty != null ? l.quantity - (l.po_qty - l.received_before) : 0;
    if (diff !== 0 && !l.diff_reason.trim()) return "Dòng lệch PO phải ghi lý do";
    return null;
  });
  const missingCount = localErrors.filter(Boolean).length;

  const save = useMutation({
    mutationFn: () =>
      saveGrn(id, {
        purchase_order_id: effectivePoId,
        supplier_id: hdr.supplier_id || null,
        received_date: hdr.received_date || null,
        invoice_no: hdr.invoice_no || null,
        invoice_series: hdr.invoice_series || null,
        invoice_date: hdr.invoice_date || null,
        contract_no: hdr.contract_no || null,
        outside_po_reason: effectivePoId ? null : hdr.outside_po_reason || null,
        note: hdr.note || null,
        items: lines.map((l) => ({
          drug_id: l.drug_id, po_item_id: l.po_item_id, unit_kind: l.unit_kind, quantity: Number(l.quantity),
          lot_no: l.lot_no || null, expiry_date: l.expiry_date || null, unit_price: Number(l.unit_price),
          vat_percent: Number(l.vat_percent), sale_price: l.sale_price ? Number(l.sale_price) : null, diff_reason: l.diff_reason || null,
        })),
      }),
    onSuccess: (g) => {
      toast.success("Đã lưu phiếu nhập (Dự thảo) — tồn kho chưa đổi");
      qc.invalidateQueries({ queryKey: ["kho-grn"] });
      if (!id) router.replace(`/pharmacy/grn/${g.id}`);
      else qc.setQueryData(["kho-grn-detail", id], g);
    },
    onError: (e) => toast.error(apiErrorMessage(e, "Lưu phiếu nhập thất bại")),
  });

  const act = useMutation({
    mutationFn: (a: "submit" | "recall" | "mark-printed" | "delete") => grnAction(id!, a),
    onSuccess: (g, a) => {
      qc.invalidateQueries({ queryKey: ["kho-grn"] });
      if (a === "delete") { router.push("/pharmacy/grn"); return; }
      qc.setQueryData(["kho-grn-detail", id], g);
      if (a === "mark-printed") toast.success("Đã đánh dấu phiếu đã in");
      else toast.success(a === "submit" ? "Đã gửi kế toán duyệt" : "Đã cập nhật phiếu");
    },
    onError: (e) => toast.error(apiErrorMessage(e)),
  });

  if (id && isLoading) return <Skeleton className="h-96 w-full" />;
  const whId = grn?.warehouse_id ?? po?.warehouse_id ?? null;

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <div className="text-sm text-muted-foreground print:hidden">
            <Link href="/pharmacy/grn" className="hover:underline">Nhập kho / Phiếu nhập (GRN)</Link> / {grn?.grn_no ?? "Mới"}
          </div>
          <h1 className="text-2xl font-semibold">
            Phiếu nhập {grn?.grn_no ?? "(mới)"} {!effectivePoId && <span className="ml-2 rounded bg-amber-100 px-2 py-0.5 text-sm text-amber-800">Ngoài PO</span>}
          </h1>
        </div>
        <StatusPill status={status} label={GRN_STATUS_LABEL[status]} />
      </div>
      <div className="print:hidden">
        <StatusSteps current={status} steps={[
          { key: "DRAFT", label: "Dự thảo", sub: grn ? `${grn.maker_name ?? ""} · ${fmtDateTime(grn.created_at)}` : null },
          { key: "PENDING", label: "Chờ duyệt", sub: grn?.submitted_at ? `Gửi kế toán ${fmtDateTime(grn.submitted_at)}` : null },
          { key: "APPROVED", label: "Đã duyệt", sub: grn?.approved_at ? `${grn.approved_by_name ?? ""} · ${fmtDateTime(grn.approved_at)}` : null },
        ]} />
      </div>

      {status === "DRAFT" && <p className="rounded-md bg-muted p-2 text-sm">Tồn kho chưa đổi cho đến khi kế toán duyệt.</p>}
      {grn?.reject_reason && status === "DRAFT" && <p className="rounded-md bg-red-50 p-2 text-sm text-red-800">Bị kế toán từ chối: {grn.reject_reason}. Sửa rồi gửi duyệt lại.</p>}
      {status === "PENDING" && <p className="rounded-md bg-amber-50 p-2 text-sm text-amber-900">Đã gửi kế toán duyệt. Phiếu khóa chỉnh sửa; thu hồi về Dự thảo nếu cần sửa. Tồn kho chưa đổi.</p>}
      {status === "APPROVED" && (
        <p className="rounded-md bg-emerald-50 p-2 text-sm text-emerald-900">
          Đã duyệt: tồn {grn?.warehouse_code} đã tăng {fmtNum(grn?.items.reduce((s, i) => s + i.base_quantity, 0))} đơn vị dùng ({grn?.items.length} dòng). Phiếu không sửa được; muốn đổi hãy làm phiếu điều chỉnh có lý do.
        </p>
      )}
      {editable && missingCount > 0 && lines.length > 0 && (
        <p className="rounded-md bg-red-50 p-2 text-sm text-red-800">{missingCount} dòng thiếu số lô, HSD hoặc lý do lệch. Bổ sung để gửi duyệt.</p>
      )}

      <Section title="Thông tin phiếu">
        <div className="grid gap-3 md:grid-cols-4 text-sm">
          <div><Label>Kho nhập</Label><div>{grn?.warehouse_code ?? po?.warehouse_code ?? "Kho tổng"} <span className="text-xs text-muted-foreground">· Cố định</span></div></div>
          <div><Label>Theo PO</Label><div>{effectivePoId ? <Link className="hover:underline" href={`/pharmacy/purchase-orders/${effectivePoId}`}>{grn?.po_no ?? po?.order_no}</Link> : "Không (Ngoài PO)"}</div></div>
          <div className="space-y-1">
            <Label>Nhà cung cấp</Label>
            {editable && !effectivePoId ? (
              <select className={selectCls} value={hdr.supplier_id} onChange={(e) => setHdr({ ...hdr, supplier_id: e.target.value })}>
                <option value="">— Chọn —</option>
                {(suppliers?.data ?? []).map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
              </select>
            ) : <div>{grn?.supplier_name ?? po?.supplier_name ?? "—"}</div>}
          </div>
          {([
            ["received_date", "Ngày nhận hàng", "date"], ["invoice_no", "Số hóa đơn", "text"], ["invoice_series", "Ký hiệu hóa đơn", "text"],
            ["invoice_date", "Ngày hóa đơn", "date"], ["contract_no", "Hợp đồng", "text"], ["note", "Ghi chú phiếu", "text"],
          ] as const).map(([k, label, type]) => (
            <div key={k} className="space-y-1">
              <Label>{label}</Label>
              {editable ? <Input type={type} value={hdr[k]} onChange={(e) => setHdr({ ...hdr, [k]: e.target.value })} /> : <div>{hdr[k] || "—"}</div>}
            </div>
          ))}
          <div><Label>Người lập</Label><div>{grn?.maker_name ?? "Bạn"}</div></div>
          {!effectivePoId && (
            <div className="space-y-1 md:col-span-4">
              <Label>Lý do nhập ngoài PO (bắt buộc)</Label>
              {editable ? <Input value={hdr.outside_po_reason} placeholder="Nhập khẩn, hàng tặng…" onChange={(e) => setHdr({ ...hdr, outside_po_reason: e.target.value })} /> : <div>{hdr.outside_po_reason}</div>}
            </div>
          )}
        </div>
        <p className="text-xs text-muted-foreground">GRN chỉ nhập được vào kho tổng. Chi nhánh nhận hàng qua phiếu chuyển kho.</p>
      </Section>

      <Section title={editable ? "Dòng hàng" : "Dòng hàng (chỉ xem)"}>
        <div className="overflow-x-auto">
          <table className="w-full min-w-[1200px] text-sm">
            <thead className="text-left text-xs text-muted-foreground">
              <tr>
                <th className="py-1">Biệt dược / hoạt chất</th><th>ĐV nhập</th><th className="text-right">SL PO (quy cách)</th>
                <th className="text-right">Đã nhận trước</th><th className="text-right">SL thực nhận</th><th className="text-right">Quy ra ĐV dùng</th>
                <th>Số lô</th><th>HSD</th><th className="text-right">Đơn giá / ĐV nhập</th><th className="text-right">VAT %</th>
                <th className="text-right">Thành tiền</th><th className="text-right">Chênh lệch</th><th>Giá bán (không bắt buộc)</th><th />
              </tr>
            </thead>
            <tbody>
              {lines.map((l, i) => {
                const factor = l.unit_kind === "PACK" ? l.pack_factor : 1;
                const diff = l.po_qty != null ? l.quantity - (l.po_qty - l.received_before) : null;
                const serverErr = grn?.items[i]?.line_error;
                return (
                  <tr key={i} className={cn("border-t align-top", localErrors[i] && editable && "bg-red-50/40")}>
                    <td className="py-1.5">{l.label}<div className="text-xs text-muted-foreground">{l.pack_unit ? `${l.pack_unit} ${l.pack_factor} ${l.unit}` : l.unit}</div></td>
                    <td>
                      {editable ? (
                        <select className={selectCls + " w-24"} value={l.unit_kind}
                          onChange={(e) => {
                            const k = e.target.value as "PACK" | "BASE";
                            set(i, { unit_kind: k, pack_factor: k === "PACK" ? (grn?.items[i]?.pack_factor ?? l.pack_factor) : l.pack_factor });
                          }}>
                          <option value="PACK">{l.pack_unit ?? "Quy cách"}</option>
                          <option value="BASE">{l.unit || "ĐV dùng"}</option>
                        </select>
                      ) : l.unit_kind === "PACK" ? l.pack_unit ?? "Quy cách" : l.unit}
                    </td>
                    <td className="text-right">{l.po_qty != null ? fmtNum(l.po_qty) : "—"}</td>
                    <td className="text-right">{l.po_qty != null ? fmtNum(l.received_before) : "—"}</td>
                    <td className="text-right">
                      {editable ? <Input type="number" min={0} className="ml-auto w-20 text-right" value={l.quantity} onChange={(e) => set(i, { quantity: Number(e.target.value) })} /> : fmtNum(l.quantity)}
                    </td>
                    <td className="text-right">{fmtNum(l.quantity * factor)} {l.unit}</td>
                    <td><LotCell line={l} warehouseId={whId} editable={editable} onChange={(p) => set(i, p)} /></td>
                    <td>
                      {editable ? <Input type="date" className={cn("w-36", !l.expiry_date && "border-red-500")} value={l.expiry_date} onChange={(e) => set(i, { expiry_date: e.target.value })} /> : l.expiry_date || "—"}
                    </td>
                    <td className="text-right">
                      {editable ? <Input type="number" min={0} className="ml-auto w-28 text-right" value={l.unit_price} onChange={(e) => set(i, { unit_price: Number(e.target.value) })} /> : fmtMoney(l.unit_price)}
                      {factor > 1 && <div className="text-xs text-muted-foreground">{fmtMoney(Math.round(l.unit_price / factor))}/{l.unit}</div>}
                    </td>
                    <td className="text-right">
                      {editable ? <Input type="number" min={0} max={100} className="ml-auto w-16 text-right" value={l.vat_percent} onChange={(e) => set(i, { vat_percent: Number(e.target.value) })} /> : `${l.vat_percent}%`}
                    </td>
                    <td className="text-right">{fmtMoney(l.quantity * l.unit_price)}</td>
                    <td className={cn("text-right", diff && "bg-amber-100 font-medium")}>
                      {diff == null ? "—" : diff > 0 ? `+${diff}` : diff}
                      {diff != null && diff !== 0 && (editable ? (
                        <Input className={cn("mt-1 w-40", !l.diff_reason.trim() && "border-red-500")} placeholder="Lý do lệch (bắt buộc)" value={l.diff_reason} onChange={(e) => set(i, { diff_reason: e.target.value })} />
                      ) : <div className="text-xs font-normal">{l.diff_reason}</div>)}
                    </td>
                    <td>{editable ? <Input type="number" min={0} className="w-24" value={l.sale_price} onChange={(e) => set(i, { sale_price: e.target.value })} /> : l.sale_price || "—"}</td>
                    <td>
                      {editable && <Button size="icon" variant="ghost" onClick={() => setLines(lines.filter((_, j) => j !== i))}><Trash2 className="h-4 w-4" /></Button>}
                      {(editable ? localErrors[i] : null) && <div className="text-xs text-red-700">{localErrors[i]}</div>}
                      {!editable && serverErr && <div className="text-xs text-red-700">{serverErr}</div>}
                      {grn?.items[i]?.lot_warning && <div className="text-xs text-amber-700">{grn.items[i].lot_warning}</div>}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        {editable && (adding ? (
          <div className="max-w-md">
            <DrugAutocomplete
              placeholder="Tìm biệt dược, hoạt chất hoặc mã…"
              onSelect={(d) => {
                const poItem = po?.items.find((x) => x.drug_id === d.id);
                setLines([...lines, {
                  drug_id: d.id, label: `${d.code} — ${d.name_vi}`, unit: d.unit, pack_unit: d.pack_unit ?? null, pack_factor: d.pack_factor ?? 1,
                  unit_kind: d.pack_unit ? "PACK" : "BASE", po_item_id: poItem?.id ?? null, po_qty: poItem?.quantity_ordered ?? null,
                  received_before: poItem?.quantity_received ?? 0, quantity: 1, lot_no: "", expiry_date: "",
                  unit_price: poItem?.unit_price ?? 0, vat_percent: 0, sale_price: "", diff_reason: "",
                }]);
                setAdding(false);
              }}
            />
          </div>
        ) : (
          <Button size="sm" variant="outline" onClick={() => setAdding(true)}><Plus className="mr-1 h-4 w-4" />Thêm dòng</Button>
        ))}
        <div className="ml-auto w-full max-w-sm space-y-1 text-sm">
          <div className="flex justify-between"><span>Tiền hàng (chưa VAT)</span><span>{fmtMoney(totals.amount)}</span></div>
          <div className="flex justify-between"><span>VAT</span><span>{fmtMoney(Math.round(totals.vat))}</span></div>
          <div className="flex justify-between font-semibold"><span>Tổng thanh toán (đã gồm VAT)</span><span>{fmtMoney(Math.round(totals.total))}</span></div>
        </div>
        <p className="text-xs text-muted-foreground">
          Chênh lệch = SL thực nhận − (SL PO − Đã nhận trước). Quy đổi ra đơn vị dùng theo quy cách. Thiếu lô hoặc HSD chặn Gửi duyệt. Hàng chỉ chọn từ Danh mục hàng hóa.
        </p>
      </Section>

      <div className="flex flex-wrap gap-2 print:hidden">
        {editable && <Button variant="outline" disabled={save.isPending || lines.length === 0} onClick={() => save.mutate()}>Lưu nháp</Button>}
        {id && status === "DRAFT" && editable && (
          <Button disabled={act.isPending || !grn?.can_submit || missingCount > 0} title={!grn?.can_submit ? "Lưu nháp và bổ sung đủ lô/HSD trước" : undefined} onClick={() => act.mutate("submit")}>
            Gửi duyệt
          </Button>
        )}
        {id && status === "PENDING" && isMine && <Button variant="outline" onClick={() => act.mutate("recall")}>Thu hồi về Dự thảo</Button>}
        {id && status === "APPROVED" && (
          <PrintDocButton kind="grns" id={id} label={`In phiếu${grn?.printed_at ? ` (đã in ${fmtDateTime(grn.printed_at)})` : ""}`} onPrinted={() => act.mutate("mark-printed")} />
        )}
        {id && status === "DRAFT" && editable && <Button variant="ghost" className="text-destructive" onClick={() => act.mutate("delete")}>Xóa phiếu nháp</Button>}
      </div>
      {id && status === "PENDING" && <ApprovalActions pendingApprovalId={grn?.pending_approval_id ?? null} isMine={isMine} />}
      {grn && <Section title="Lịch sử" className="print:hidden"><HistoryList history={grn.history} /></Section>}
    </div>
  );
}

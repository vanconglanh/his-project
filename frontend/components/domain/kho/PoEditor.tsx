"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Plus, Printer, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Skeleton } from "@/components/ui/skeleton";
import { DrugAutocomplete } from "@/components/domain/DrugAutocomplete";
import { useSuppliers } from "@/lib/hooks/use-suppliers";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { apiErrorMessage, getPo, poAction, savePo, PO_STATUS_LABEL, type PoDetail } from "@/lib/api/warehouse-docs";
import {
  ApprovalActions, HistoryList, useIsMe, Section, StatusPill, StatusSteps, fmtDateTime, fmtMoney, fmtNum, selectCls,
} from "./KhoShared";

interface Line {
  drug_id: string;
  label: string;
  pack: string;
  quantity_ordered: number;
  unit_price: number;
}

const toLines = (po: PoDetail): Line[] =>
  po.items.map((i) => ({
    drug_id: i.drug_id,
    label: `${i.drug_code ?? ""} — ${i.drug_name ?? ""}`,
    pack: i.pack_unit ? `${i.pack_unit} ${i.pack_factor} ${i.unit ?? ""}` : i.unit ?? "",
    quantity_ordered: i.quantity_ordered,
    unit_price: i.unit_price,
  }));

/** PO theo Figma 03.1 / 03.2 (K-202): Dự thảo sửa được; sau khi gửi chỉ xem; in PO sau khi duyệt. */
export function PoEditor({ id }: { id: string | null }) {
  const router = useRouter();
  const qc = useQueryClient();
  const { has } = usePermissions();
  
  const { data: po, isLoading } = useQuery({ queryKey: ["kho-po-detail", id], queryFn: () => getPo(id!), enabled: !!id });
  const { data: suppliers } = useSuppliers({ page_size: 200 });

  const isMine = useIsMe(po?.maker_id);
  const [supplierId, setSupplierId] = useState("");
  const [contractNo, setContractNo] = useState("");
  const [expected, setExpected] = useState("");
  const [note, setNote] = useState("");
  const [lines, setLines] = useState<Line[]>([]);
  const [adding, setAdding] = useState(false);

  useEffect(() => {
    if (!po) return;
    setSupplierId(po.supplier_id);
    setContractNo(po.contract_no ?? "");
    setExpected(po.expected_delivery ?? "");
    setNote(po.note ?? "");
    setLines(toLines(po));
  }, [po]);

  const editable = !id || po?.status === "DRAFT";
  const canWrite = has("warehouse.write");
  const total = lines.reduce((s, l) => s + l.quantity_ordered * l.unit_price, 0);

  const save = useMutation({
    mutationFn: () =>
      savePo(id, {
        supplier_id: supplierId,
        contract_no: contractNo || null,
        expected_delivery: expected || null,
        note: note || null,
        items: lines.map((l) => ({ drug_id: l.drug_id, quantity_ordered: Number(l.quantity_ordered), unit_price: Number(l.unit_price) })),
      }),
    onSuccess: (saved) => {
      toast.success("Đã lưu PO");
      qc.invalidateQueries({ queryKey: ["kho-po"] });
      if (!id) router.replace(`/pharmacy/purchase-orders/${saved.id}`);
      else qc.setQueryData(["kho-po-detail", id], saved);
    },
    onError: (e) => toast.error(apiErrorMessage(e, "Lưu PO thất bại")),
  });

  const act = useMutation({
    mutationFn: (a: "submit" | "recall" | "mark-sent" | "cancel") => poAction(id!, a),
    onSuccess: (d) => {
      qc.setQueryData(["kho-po-detail", id], d);
      qc.invalidateQueries({ queryKey: ["kho-po"] });
      toast.success("Đã cập nhật PO");
    },
    onError: (e) => toast.error(apiErrorMessage(e)),
  });

  if (id && isLoading) return <Skeleton className="h-96 w-full" />;
  const status = po?.status ?? "DRAFT";

  return (
    <div className="space-y-4 print:space-y-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <div className="text-sm text-muted-foreground print:hidden">
            <Link href="/pharmacy/purchase-orders" className="hover:underline">Đơn đặt hàng (PO)</Link> / {po?.order_no ?? "Mới"}
          </div>
          <h1 className="text-2xl font-semibold">Đơn đặt hàng {po?.order_no ?? "(mới)"}</h1>
        </div>
        <StatusPill status={status} label={PO_STATUS_LABEL[status]} />
      </div>

      <div className="print:hidden">
        <StatusSteps
          current={status === "CANCELLED" ? "DRAFT" : status}
          steps={[
            { key: "DRAFT", label: "Dự thảo", sub: po?.maker_name },
            { key: "PENDING", label: "Chờ duyệt", sub: po?.submitted_at ? fmtDateTime(po.submitted_at) : null },
            { key: "APPROVED", label: "Đã duyệt", sub: po?.approved_by_name ? `${po.approved_by_name} · ${fmtDateTime(po.approved_at)}` : null },
            { key: "SENT", label: "Đã gửi NCC", sub: po?.sent_at ? fmtDateTime(po.sent_at) : null },
            { key: "PARTIAL", label: "Nhận một phần" },
            { key: "RECEIVED", label: "Đã nhận đủ" },
          ]}
        />
      </div>

      {po?.reject_reason && status === "DRAFT" && (
        <p className="rounded-md bg-red-50 p-3 text-sm text-red-800">Bị kế toán từ chối: {po.reject_reason}. Sửa rồi gửi duyệt lại.</p>
      )}
      {status === "APPROVED" && (
        <p className="rounded-md bg-emerald-50 p-3 text-sm text-emerald-900">
          PO đã được duyệt. In PO, gửi nhà cung cấp ngoài HIS rồi đánh dấu Đã gửi NCC. PO đã duyệt không sửa được.
        </p>
      )}

      <Section title="Thông tin PO">
        <div className="grid gap-3 md:grid-cols-4">
          <div className="space-y-1">
            <Label>Nhà cung cấp</Label>
            {editable ? (
              <select className={selectCls} value={supplierId} onChange={(e) => setSupplierId(e.target.value)}>
                <option value="">— Chọn nhà cung cấp —</option>
                {(suppliers?.data ?? []).map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
              </select>
            ) : <div className="text-sm">{po?.supplier_name}</div>}
          </div>
          <div className="space-y-1">
            <Label>Hợp đồng</Label>
            {editable ? <Input value={contractNo} onChange={(e) => setContractNo(e.target.value)} placeholder="Số hợp đồng" /> : <div className="text-sm">{po?.contract_no ?? "—"}</div>}
          </div>
          <div className="space-y-1">
            <Label>Ngày giao dự kiến</Label>
            {editable ? <Input type="date" value={expected} onChange={(e) => setExpected(e.target.value)} /> : <div className="text-sm">{po?.expected_delivery ?? "—"}</div>}
          </div>
          <div className="space-y-1">
            <Label>Kho nhận</Label>
            <div className="text-sm">{po?.warehouse_code ?? "Kho tổng"} <span className="text-xs text-muted-foreground">· Cố định</span></div>
          </div>
          <div className="space-y-1 md:col-span-4">
            <Label>Ghi chú</Label>
            {editable ? <Input value={note} onChange={(e) => setNote(e.target.value)} /> : <div className="text-sm">{po?.note ?? "—"}</div>}
          </div>
        </div>
        <p className="text-xs text-muted-foreground">PO chỉ dành cho kho tổng. Mọi PO đều phải kế toán duyệt trước khi in gửi nhà cung cấp.</p>
      </Section>

      <Section title={editable ? "Dòng hàng" : "Dòng hàng (chỉ xem)"}>
        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead className="text-left text-muted-foreground">
              <tr>
                <th className="py-1">Mặt hàng</th><th>Quy cách</th><th className="text-right">SL đặt (quy cách)</th>
                <th className="text-right">Đơn giá dự kiến / quy cách</th><th className="text-right">Thành tiền</th>
                {po && !editable && <><th className="text-right">Đã nhận (quy cách)</th><th className="text-right">Còn lại</th></>}
                {editable && <th />}
              </tr>
            </thead>
            <tbody>
              {lines.map((l, i) => {
                const item = po?.items[i];
                return (
                  <tr key={i} className="border-t">
                    <td className="py-1.5">{l.label}</td>
                    <td>{l.pack}</td>
                    <td className="text-right">
                      {editable ? (
                        <Input type="number" min={1} className="ml-auto w-24 text-right" value={l.quantity_ordered}
                          onChange={(e) => setLines(lines.map((x, j) => (j === i ? { ...x, quantity_ordered: Number(e.target.value) } : x)))} />
                      ) : fmtNum(l.quantity_ordered)}
                    </td>
                    <td className="text-right">
                      {editable ? (
                        <Input type="number" min={0} className="ml-auto w-32 text-right" value={l.unit_price}
                          onChange={(e) => setLines(lines.map((x, j) => (j === i ? { ...x, unit_price: Number(e.target.value) } : x)))} />
                      ) : fmtMoney(l.unit_price)}
                    </td>
                    <td className="text-right">{fmtMoney(l.quantity_ordered * l.unit_price)}</td>
                    {po && !editable && item && (
                      <>
                        <td className="text-right">{fmtNum(item.quantity_received)}</td>
                        <td className="text-right">{fmtNum(Math.max(0, item.quantity_ordered - item.quantity_received))}</td>
                      </>
                    )}
                    {editable && (
                      <td className="text-right">
                        <Button size="icon" variant="ghost" onClick={() => setLines(lines.filter((_, j) => j !== i))}><Trash2 className="h-4 w-4" /></Button>
                      </td>
                    )}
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
                setLines([...lines, {
                  drug_id: d.id,
                  label: `${d.code} — ${d.name_vi}`,
                  pack: d.pack_unit ? `${d.pack_unit} ${d.pack_factor ?? 1} ${d.unit}` : d.unit,
                  quantity_ordered: 1,
                  unit_price: 0,
                }]);
                setAdding(false);
              }}
            />
          </div>
        ) : (
          <Button size="sm" variant="outline" onClick={() => setAdding(true)} className="print:hidden"><Plus className="mr-1 h-4 w-4" />Thêm dòng</Button>
        ))}
        <div className="text-right font-semibold">Tổng {fmtMoney(total)}</div>
        <p className="text-xs text-muted-foreground">Đơn giá dự kiến; giá thực tế lấy theo hóa đơn khi nhập kho. Hàng phải có sẵn trong Danh mục hàng hóa.</p>
      </Section>

      <div className="flex flex-wrap gap-2 print:hidden">
        {editable && canWrite && (
          <Button variant="outline" disabled={save.isPending || !supplierId || lines.length === 0} onClick={() => save.mutate()}>Lưu nháp</Button>
        )}
        {id && status === "DRAFT" && canWrite && <Button disabled={act.isPending} onClick={() => act.mutate("submit")}>Gửi duyệt</Button>}
        {id && status === "PENDING" && canWrite && isMine && <Button variant="outline" onClick={() => act.mutate("recall")}>Thu hồi về Dự thảo</Button>}
        {id && ["APPROVED", "SENT", "PARTIAL", "RECEIVED"].includes(status) && (
          <Button variant="outline" onClick={() => window.print()}><Printer className="mr-1 h-4 w-4" />In PO</Button>
        )}
        {id && status === "APPROVED" && canWrite && <Button onClick={() => act.mutate("mark-sent")}>Đánh dấu Đã gửi NCC</Button>}
        {id && ["APPROVED", "SENT", "PARTIAL"].includes(status) && canWrite && (
          <Link href={`/pharmacy/grn/new?poId=${id}`}><Button variant="secondary">Tạo phiếu nhập từ PO</Button></Link>
        )}
        {id && ["DRAFT", "APPROVED", "SENT"].includes(status) && canWrite && po?.grns.length === 0 && (
          <Button variant="ghost" className="text-destructive" onClick={() => act.mutate("cancel")}>Hủy PO</Button>
        )}
      </div>
      {id && status === "PENDING" && <ApprovalActions pendingApprovalId={po?.pending_approval_id ?? null} isMine={isMine} />}

      {po && (
        <div className="grid gap-4 md:grid-cols-2 print:hidden">
          <Section title="Phiếu nhập liên quan">
            {po.grns.length === 0 ? <p className="text-sm text-muted-foreground">Chưa có phiếu nhập (GRN) nào theo PO này.</p> : (
              <ul className="space-y-1 text-sm">
                {po.grns.map((g) => (
                  <li key={g.id}>
                    <Link className="font-mono hover:underline" href={`/pharmacy/grn/${g.id}`}>{g.doc_no}</Link> · {fmtNum(g.quantity)} (ĐV dùng) ·{" "}
                    <StatusPill status={g.status} label={g.status === "APPROVED" ? "Đã duyệt" : g.status === "PENDING" ? "Chờ duyệt" : "Dự thảo"} />
                  </li>
                ))}
              </ul>
            )}
            <p className="text-xs text-muted-foreground">Trạng thái PO tự cập nhật theo tổng SL các GRN đã duyệt.</p>
          </Section>
          <Section title="Lịch sử"><HistoryList history={po.history} /></Section>
        </div>
      )}
    </div>
  );
}

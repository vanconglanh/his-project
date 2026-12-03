"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Skeleton } from "@/components/ui/skeleton";
import { DrugAutocomplete } from "@/components/domain/DrugAutocomplete";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { getDrug } from "@/lib/api/drugs";
import {
  apiErrorMessage, createTransferFromRequest, getStockRequest, rejectStockRequest, saveStockRequest, submitStockRequest,
  STOCK_REQUEST_STATUS_LABEL, WH_TRANSFER_STATUS_LABEL,
} from "@/lib/api/warehouse-docs";
import { Section, StatusPill, fmtDate, fmtDateTime, fmtNum, fmtPack, selectCls, useIsMe, useWarehouseList } from "./KhoShared";

interface Line { drug_id: string; label: string; unit: string; qty: string }

/** Yêu cầu xin hàng (K-301): chi nhánh lập, kho tổng xử lý → tạo phiếu chuyển. */
export function StockRequestEditor({ id, drugId }: { id: string | null; drugId?: string | null }) {
  const router = useRouter();
  const qc = useQueryClient();
  const { has } = usePermissions();
  const { data: whs } = useWarehouseList();
  const { data: doc, isLoading } = useQuery({ queryKey: ["kho-req-detail", id], queryFn: () => getStockRequest(id!), enabled: !!id });
  const [wh, setWh] = useState("");
  const [needBy, setNeedBy] = useState("");
  const [note, setNote] = useState("");
  const [lines, setLines] = useState<Line[]>([]);
  const [rejectReason, setRejectReason] = useState("");
  const [showReject, setShowReject] = useState(false);
  const isMine = useIsMe(doc?.maker_id);

  useEffect(() => {
    if (!doc) return;
    setWh(String(doc.requesting_warehouse_id));
    setNeedBy(doc.need_by?.slice(0, 10) ?? "");
    setNote(doc.note ?? "");
    setLines(doc.items.map((i) => ({ drug_id: i.drug_id, label: `${i.drug_code ?? ""} ${i.drug_name ?? ""}`.trim(), unit: i.unit ?? "", qty: String(i.qty_requested) })));
  }, [doc]);

  useEffect(() => {
    if (id || !drugId) return;
    getDrug(drugId).then((d) => setLines((l) => l.some((x) => x.drug_id === d.id) ? l : [...l, { drug_id: d.id, label: `${d.code} ${d.name_vi}`, unit: d.unit ?? "", qty: "" }])).catch(() => {});
  }, [id, drugId]);

  const editable = !id || doc?.status === "DRAFT";
  const save = useMutation({
    mutationFn: () => saveStockRequest(id, {
      requesting_warehouse_id: Number(wh), need_by: needBy || null, note: note || null,
      items: lines.map((l) => ({ drug_id: l.drug_id, qty_requested: Number(l.qty) })),
    }),
    onSuccess: (d) => {
      qc.invalidateQueries({ queryKey: ["kho-req"] });
      toast.success("Đã lưu yêu cầu (Dự thảo)");
      if (!id) router.push(`/pharmacy/requests/${d.id}`); else qc.setQueryData(["kho-req-detail", id], d);
    },
    onError: (e) => toast.error(apiErrorMessage(e, "Lưu yêu cầu thất bại")),
  });
  const after = { onSuccess: () => { qc.invalidateQueries({ queryKey: ["kho-req-detail", id] }); qc.invalidateQueries({ queryKey: ["kho-req"] }); }, onError: (e: unknown) => toast.error(apiErrorMessage(e)) };
  const submit = useMutation({ mutationFn: () => submitStockRequest(id!), ...after });
  const reject = useMutation({ mutationFn: () => rejectStockRequest(id!, rejectReason), ...after });
  const toTransfer = useMutation({
    mutationFn: () => createTransferFromRequest(id!),
    onSuccess: (tid) => { toast.success("Đã tạo phiếu chuyển nháp"); router.push(`/pharmacy/stock-transfers/${tid}`); },
    onError: (e) => toast.error(apiErrorMessage(e)),
  });

  if (id && isLoading) return <Skeleton className="h-96 w-full" />;
  const canProcess = has("stock_request.process") && !!doc && (doc.status === "SUBMITTED" || doc.status === "PARTIAL");

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <Link href="/pharmacy/requests" className="text-sm text-muted-foreground hover:underline">← Yêu cầu xin hàng</Link>
          <h1 className="text-xl font-semibold">{doc ? `Yêu cầu ${doc.request_no}` : "Lập yêu cầu xin hàng"}</h1>
          {doc && <div className="mt-1 flex gap-2 text-sm"><StatusPill status={doc.status} label={STOCK_REQUEST_STATUS_LABEL[doc.status] ?? doc.status} /><span className="text-muted-foreground">{doc.maker_name} · {fmtDateTime(doc.created_at)}</span></div>}
        </div>
        <div className="flex gap-2">
          {editable && <Button size="sm" variant="outline" disabled={save.isPending || !wh || lines.length === 0} onClick={() => save.mutate()}>Lưu nháp</Button>}
          {doc?.status === "DRAFT" && isMine && <Button size="sm" disabled={submit.isPending} onClick={() => submit.mutate()}>Gửi kho tổng</Button>}
          {canProcess && <Button size="sm" variant="outline" onClick={() => setShowReject((v) => !v)}>Từ chối</Button>}
          {canProcess && <Button size="sm" disabled={toTransfer.isPending} onClick={() => toTransfer.mutate()}>Tạo phiếu chuyển</Button>}
        </div>
      </div>

      {showReject && (
        <div className="flex gap-2 rounded-md border p-3">
          <Input placeholder="Lý do từ chối (bắt buộc)" value={rejectReason} onChange={(e) => setRejectReason(e.target.value)} />
          <Button size="sm" variant="destructive" disabled={rejectReason.trim().length < 3 || reject.isPending} onClick={() => reject.mutate()}>Xác nhận từ chối</Button>
        </div>
      )}
      {doc?.reject_reason && <div className="rounded-md border border-red-200 bg-red-50 p-3 text-sm text-red-700">Lý do từ chối: {doc.reject_reason}</div>}

      <Section title="Thông tin yêu cầu">
        <div className="grid gap-3 md:grid-cols-3">
          <div><Label>Kho xin hàng</Label>
            <select className={selectCls} disabled={!editable} value={wh} onChange={(e) => setWh(e.target.value)}>
              <option value="">— Chọn kho chi nhánh —</option>
              {(whs ?? []).filter((w) => !w.is_central && w.is_active).map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}
            </select>
          </div>
          <div><Label>Cần trước ngày</Label><Input type="date" disabled={!editable} value={needBy} onChange={(e) => setNeedBy(e.target.value)} /></div>
          <div><Label>Ghi chú</Label><Input disabled={!editable} value={note} onChange={(e) => setNote(e.target.value)} /></div>
        </div>
        {doc && <p className="mt-2 text-sm text-muted-foreground">Kho cấp: {doc.supplying_warehouse_code ?? "Kho tổng"}{doc.need_by && ` · cần trước ${fmtDate(doc.need_by)}`}</p>}
      </Section>

      <Section title="Danh sách thuốc">
        {editable && <div className="mb-3 max-w-md"><DrugAutocomplete placeholder="Thêm thuốc cần xin…" onSelect={(d) => setLines((l) => l.some((x) => x.drug_id === d.id) ? l : [...l, { drug_id: d.id, label: `${d.code} ${d.name_vi}`, unit: d.unit ?? "", qty: "" }])} /></div>}
        <table className="w-full text-sm">
          <thead><tr className="border-b text-left text-muted-foreground">
            <th className="py-2">Thuốc</th><th className="text-right">SL xin (ĐV dùng)</th>
            {doc && <><th className="text-right">Đã chuyển</th><th className="text-right">Tồn kho xin</th><th className="text-right">Tồn kho tổng</th></>}
            <th />
          </tr></thead>
          <tbody>
            {lines.length === 0 && <tr><td colSpan={6} className="py-6 text-center text-muted-foreground">Chưa có thuốc.</td></tr>}
            {lines.map((l, i) => {
              const it = doc?.items.find((x) => x.drug_id === l.drug_id);
              return (
                <tr key={l.drug_id} className="border-b">
                  <td className="py-2">{l.label}</td>
                  <td className="text-right">{editable
                    ? <Input className="ml-auto w-28 text-right" type="number" min={1} value={l.qty} onChange={(e) => setLines((ls) => ls.map((x, j) => j === i ? { ...x, qty: e.target.value } : x))} />
                    : `${fmtNum(Number(l.qty))} ${l.unit}`}</td>
                  {doc && <>
                    <td className="text-right">{it ? fmtNum(it.qty_transferred) : "—"}</td>
                    <td className="text-right">{it ? fmtPack(it.requesting_stock, it.pack_unit, it.pack_factor, it.unit) : "—"}</td>
                    <td className="text-right">{it ? fmtPack(it.supplying_stock, it.pack_unit, it.pack_factor, it.unit) : "—"}</td>
                  </>}
                  <td className="text-right">{editable && <Button size="icon" variant="ghost" onClick={() => setLines((ls) => ls.filter((_, j) => j !== i))}><Trash2 className="h-4 w-4" /></Button>}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </Section>

      {doc && doc.transfers.length > 0 && (
        <Section title="Phiếu chuyển liên quan">
          <ul className="space-y-1 text-sm">
            {doc.transfers.map((t) => (
              <li key={t.id}><Link className="font-mono hover:underline" href={`/pharmacy/stock-transfers/${t.id}`}>{t.transfer_no}</Link> · {WH_TRANSFER_STATUS_LABEL[t.status] ?? t.status} · {fmtNum(t.total_qty)}</li>
            ))}
          </ul>
        </Section>
      )}
    </div>
  );
}

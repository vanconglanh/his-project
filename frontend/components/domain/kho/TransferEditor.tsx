"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { PrintDocButton } from "./PrintDocButton";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Skeleton } from "@/components/ui/skeleton";
import { DrugAutocomplete } from "@/components/domain/DrugAutocomplete";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { cn } from "@/lib/utils";
import {
  apiErrorMessage, getWhTransfer, listWarehouseLots, receiveWhTransfer, saveWhTransfer, whTransferAction,
  WH_TRANSFER_STATUS_LABEL, type WhTransferDetail,
} from "@/lib/api/warehouse-docs";
import {
  ApprovalActions, HistoryList, Section, StatusPill, StatusSteps, fmtDate, fmtDateTime, fmtNum, fmtPack, selectCls, useIsMe, useWarehouseList,
} from "./KhoShared";

interface Line {
  drug_id: string;
  label: string;
  unit: string;
  pack_unit: string | null;
  pack_factor: number;
  lot_no: string;
  quantity: number;
}

function LotPicker({ warehouseId, line, onPick }: { warehouseId: number | null; line: Line; onPick: (lot: string) => void }) {
  const { data } = useQuery({
    queryKey: ["kho-wh-lots", warehouseId, line.drug_id],
    queryFn: () => listWarehouseLots(warehouseId!, line.drug_id),
    enabled: !!warehouseId && !!line.drug_id,
  });
  const lots = data ?? [];
  useEffect(() => {
    // Gợi ý lô hết hạn sớm nhất còn dùng được
    if (!line.lot_no && lots.length) {
      const first = lots.find((l) => !l.is_expired);
      if (first) onPick(first.lot_no);
    }
  }, [lots, line.lot_no, onPick]);
  const cur = lots.find((l) => l.lot_no === line.lot_no);
  return (
    <div className="space-y-0.5">
      <select className={selectCls + " w-56"} value={line.lot_no} onChange={(e) => onPick(e.target.value)}>
        <option value="">— Chọn lô —</option>
        {lots.map((l) => (
          <option key={l.lot_no} value={l.lot_no} disabled={l.is_expired}>
            {l.lot_no || "(không lô)"} · HSD {fmtDate(l.expiry_date)} · tồn {fmtNum(l.quantity)}{l.is_expired ? " · quá hạn" : ""}
          </option>
        ))}
      </select>
      {cur && <div className="text-xs text-muted-foreground">Tồn kho đi: {fmtPack(cur.quantity, line.pack_unit, line.pack_factor, line.unit)}</div>}
    </div>
  );
}

/** Chuyển kho theo Figma 05.1 / 05.2 (K-302, K-303). */
export function TransferEditor({ id }: { id: string | null }) {
  const router = useRouter();
  const qc = useQueryClient();
  const { has } = usePermissions();
  const { data: whs } = useWarehouseList();
  const { data: t, isLoading } = useQuery({ queryKey: ["kho-wht-detail", id], queryFn: () => getWhTransfer(id!), enabled: !!id });
  const isMine = useIsMe(t?.maker_id);

  const [fromWh, setFromWh] = useState<number | null>(null);
  const [toWh, setToWh] = useState<number | null>(null);
  const [reason, setReason] = useState("");
  const [lines, setLines] = useState<Line[]>([]);
  const [adding, setAdding] = useState(false);
  const [recv, setRecv] = useState<Record<string, { qty: number; reason: string }>>({});
  const [recvNote, setRecvNote] = useState("");

  useEffect(() => {
    if (!t) return;
    setFromWh(t.from_warehouse_id);
    setToWh(t.to_warehouse_id);
    setReason(t.reason ?? "");
    setLines(t.items.map((i) => ({
      drug_id: i.drug_id, label: `${i.drug_code ?? ""} — ${i.drug_name ?? ""}`, unit: i.unit ?? "", pack_unit: i.pack_unit,
      pack_factor: i.pack_factor, lot_no: i.lot_no ?? "", quantity: i.quantity,
    })));
    setRecv(Object.fromEntries(t.items.map((i) => [i.id, { qty: i.qty_shipped, reason: "" }])));
  }, [t]);

  const status = t?.status ?? "DRAFT";
  const editable = (!id || status === "DRAFT") && has("stock_transfer.create");
  const set = (i: number, p: Partial<Line>) => setLines((ls) => ls.map((l, j) => (j === i ? { ...l, ...p } : l)));

  const save = useMutation({
    mutationFn: () => saveWhTransfer(id, {
      from_warehouse_id: fromWh!, to_warehouse_id: toWh!, reason: reason || null, request_id: t?.request_id ?? null,
      items: lines.map((l) => ({ drug_id: l.drug_id, lot_no: l.lot_no, quantity: Number(l.quantity) })),
    }),
    onSuccess: (d) => {
      toast.success("Đã lưu phiếu chuyển (Dự thảo)");
      qc.invalidateQueries({ queryKey: ["kho-wht"] });
      if (!id) router.replace(`/pharmacy/stock-transfers/${d.id}`);
      else qc.setQueryData(["kho-wht-detail", id], d);
    },
    onError: (e) => toast.error(apiErrorMessage(e, "Lưu phiếu chuyển thất bại")),
  });
  const act = useMutation({
    mutationFn: (a: "submit" | "recall" | "cancel") => whTransferAction(id!, a),
    onSuccess: (d) => { qc.setQueryData(["kho-wht-detail", id], d); qc.invalidateQueries({ queryKey: ["kho-wht"] }); toast.success("Đã cập nhật phiếu"); },
    onError: (e) => toast.error(apiErrorMessage(e)),
  });
  const receive = useMutation({
    mutationFn: () => receiveWhTransfer(id!, {
      items: (t?.items ?? []).map((i) => ({ item_id: i.id, qty_received: Number(recv[i.id]?.qty ?? i.qty_shipped), reason: recv[i.id]?.reason || null })),
      note: recvNote || null,
    }),
    onSuccess: (d) => { qc.setQueryData(["kho-wht-detail", id], d); toast.success("Đã xác nhận nhận hàng"); },
    onError: (e) => toast.error(apiErrorMessage(e)),
  });

  if (id && isLoading) return <Skeleton className="h-96 w-full" />;
  const fromCode = whs?.find((w) => w.id === fromWh)?.code ?? t?.from_warehouse_code;
  const toCode = whs?.find((w) => w.id === toWh)?.code ?? t?.to_warehouse_code;
  const totalQty = lines.reduce((s, l) => s + Number(l.quantity || 0), 0);
  const recvTotal = (t?.items ?? []).reduce((s, i) => s + Number(recv[i.id]?.qty ?? i.qty_shipped), 0);

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <div className="text-sm text-muted-foreground"><Link className="hover:underline" href="/pharmacy/stock-transfers">Chuyển kho</Link> / {t?.transfer_no ?? "Mới"}</div>
          <h1 className="text-2xl font-semibold">Phiếu chuyển kho {t?.transfer_no ?? "(mới)"}</h1>
        </div>
        <StatusPill status={status} label={WH_TRANSFER_STATUS_LABEL[status]} />
      </div>
      <StatusSteps current={status} steps={[
        { key: "DRAFT", label: "Dự thảo", sub: t ? `${t.maker_name ?? ""} · ${fmtDateTime(t.created_at)}` : null },
        { key: "PENDING_APPROVAL", label: "Chờ duyệt", sub: t?.submitted_at ? `Từ ${fmtDateTime(t.submitted_at)}` : null },
        { key: "IN_TRANSIT", label: "Đang chuyển", sub: t?.approved_at ? `${t.approved_by_name ?? ""} · ${fmtDateTime(t.approved_at)}` : null },
        { key: "RECEIVED", label: "Đã nhận", sub: t?.received_at ? `${t.received_by_name ?? ""} · ${fmtDateTime(t.received_at)}` : null },
      ]} />
      {status === "DRAFT" && <p className="rounded-md bg-muted p-2 text-sm">Kế toán duyệt trước khi hàng đi. Tồn kho đi giảm khi sang Đang chuyển.</p>}
      {t?.reject_reason && status === "DRAFT" && <p className="rounded-md bg-red-50 p-2 text-sm text-red-800">Bị từ chối: {t.reject_reason}</p>}
      {status === "IN_TRANSIT" && <p className="rounded-md bg-sky-50 p-2 text-sm text-sky-900">Hàng đang đến {toCode}. Nhập số lượng thực nhận; lệch phải ghi lý do. Hàng đang chuyển không tính vào tồn kho nào.</p>}
      {status === "RECEIVED" && <p className="rounded-md bg-emerald-50 p-2 text-sm text-emerald-900">Đã nhận: {fromCode} −{fmtNum(t?.items.reduce((s, i) => s + i.qty_shipped, 0))}, {toCode} +{fmtNum(t?.items.reduce((s, i) => s + i.qty_received, 0))} (ĐV dùng).</p>}

      <Section title="Kho đi và kho đến">
        <div className="grid gap-3 md:grid-cols-4 text-sm">
          <div className="space-y-1">
            <Label>Kho đi</Label>
            {editable && !t?.request_id ? (
              <select className={selectCls} value={fromWh ?? ""} onChange={(e) => { setFromWh(Number(e.target.value) || null); setLines((ls) => ls.map((l) => ({ ...l, lot_no: "" }))); }}>
                <option value="">— Chọn —</option>
                {(whs ?? []).filter((w) => w.is_active).map((w) => <option key={w.id} value={w.id}>{w.code}{w.is_central ? " (kho tổng)" : ""}</option>)}
              </select>
            ) : <div>{fromCode}</div>}
          </div>
          <div className="space-y-1">
            <Label>Kho đến</Label>
            {editable && !t?.request_id ? (
              <select className={selectCls} value={toWh ?? ""} onChange={(e) => setToWh(Number(e.target.value) || null)}>
                <option value="">— Chọn —</option>
                {(whs ?? []).filter((w) => w.is_active && w.id !== fromWh).map((w) => <option key={w.id} value={w.id}>{w.code}</option>)}
              </select>
            ) : <div>{toCode}</div>}
          </div>
          <div><Label>Theo yêu cầu</Label><div>{t?.request_id ? <Link className="hover:underline" href={`/pharmacy/requests/${t.request_id}`}>{t.request_no}</Link> : "—"}</div></div>
          <div className="space-y-1">
            <Label>Lý do</Label>
            {editable ? <Input value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Bổ sung hàng sắp hết…" /> : <div>{reason || "—"}</div>}
          </div>
        </div>
        <p className="text-xs text-muted-foreground">Kho đi và kho đến phải khác nhau. Chuyển về kho tổng và giữa hai chi nhánh dùng chung màn này.</p>
      </Section>

      <Section title={editable ? "Dòng hàng" : "Dòng hàng chuyển (chỉ xem)"}>
        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead className="text-left text-xs text-muted-foreground">
              <tr>
                <th className="py-1">Mặt hàng</th><th>Lô</th><th>HSD</th><th>Tồn kho đi (quy cách)</th><th className="text-right">SL chuyển (ĐV dùng)</th>
                {status === "DRAFT" && <th className="text-right">Còn lại (ĐV dùng)</th>}
                {["IN_TRANSIT", "RECEIVED"].includes(status) && <><th className="text-right">SL thực nhận (ĐV dùng)</th><th className="text-right">Chênh lệch</th><th>Lý do lệch</th></>}
                {editable && <th />}
              </tr>
            </thead>
            <tbody>
              {lines.map((l, i) => {
                const item = t?.items[i];
                const r = item ? recv[item.id] : undefined;
                const diff = item && r ? Number(r.qty) - item.qty_shipped : 0;
                const err = editable ? (item && item.lot_no === l.lot_no && item.quantity === l.quantity ? item.line_error : null) : null;
                return (
                  <tr key={i} className={cn("border-t align-top", err && "bg-red-50/50")}>
                    <td className="py-1.5">{l.label}<div className="text-xs text-muted-foreground">{l.pack_unit ? `${l.pack_unit} ${l.pack_factor} ${l.unit}` : l.unit}</div></td>
                    <td>{editable ? <LotPicker warehouseId={fromWh} line={l} onPick={(lot) => set(i, { lot_no: lot })} /> : l.lot_no}</td>
                    <td>{fmtDate(item?.expiry_date)}</td>
                    <td>{item ? fmtPack(item.from_stock, l.pack_unit, l.pack_factor, l.unit) : "—"}</td>
                    <td className="text-right">
                      {editable ? <Input type="number" min={1} className="ml-auto w-24 text-right" value={l.quantity} onChange={(e) => set(i, { quantity: Number(e.target.value) })} /> : fmtNum(item?.qty_shipped || l.quantity)}
                    </td>
                    {status === "DRAFT" && <td className={cn("text-right", item && item.from_stock - l.quantity < 0 && "font-medium text-red-700")}>{item ? fmtNum(item.from_stock - l.quantity) : "—"}</td>}
                    {["IN_TRANSIT", "RECEIVED"].includes(status) && item && (
                      <>
                        <td className="text-right">
                          {status === "IN_TRANSIT" && has("stock_transfer.receive") ? (
                            <Input type="number" min={0} max={item.qty_shipped} className="ml-auto w-24 text-right" value={r?.qty ?? item.qty_shipped}
                              onChange={(e) => setRecv({ ...recv, [item.id]: { qty: Number(e.target.value), reason: r?.reason ?? "" } })} />
                          ) : fmtNum(item.qty_received)}
                        </td>
                        <td className={cn("text-right", (status === "RECEIVED" ? item.qty_received - item.qty_shipped : diff) !== 0 && "bg-amber-100 font-medium")}>
                          {status === "RECEIVED" ? item.qty_received - item.qty_shipped : diff}
                        </td>
                        <td>
                          {status === "IN_TRANSIT" && diff !== 0 ? (
                            <Input className={cn("w-48", !r?.reason && "border-red-500")} placeholder="Lý do lệch (bắt buộc)" value={r?.reason ?? ""}
                              onChange={(e) => setRecv({ ...recv, [item.id]: { qty: r?.qty ?? item.qty_shipped, reason: e.target.value } })} />
                          ) : item.receive_diff_reason ?? ""}
                        </td>
                      </>
                    )}
                    {editable && (
                      <td>
                        <Button size="icon" variant="ghost" onClick={() => setLines(lines.filter((_, j) => j !== i))}><Trash2 className="h-4 w-4" /></Button>
                        {err && <div className="text-xs text-red-700">{err}</div>}
                      </td>
                    )}
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        {editable && fromWh && (adding ? (
          <div className="max-w-md">
            <DrugAutocomplete placeholder="Tìm biệt dược, hoạt chất hoặc mã…" onSelect={(d) => {
              setLines([...lines, { drug_id: d.id, label: `${d.code} — ${d.name_vi}`, unit: d.unit, pack_unit: d.pack_unit ?? null, pack_factor: d.pack_factor ?? 1, lot_no: "", quantity: 1 }]);
              setAdding(false);
            }} />
          </div>
        ) : <Button size="sm" variant="outline" onClick={() => setAdding(true)}><Plus className="mr-1 h-4 w-4" />Thêm dòng</Button>)}
        <p className="text-xs text-muted-foreground">Lô xếp theo hạn dùng, lô gần hết hạn trước; lô quá hạn không chọn được. Phiếu chuyển giữ nguyên số lô và HSD sang kho đến.</p>
      </Section>

      <Section title="Tác động tồn">
        <ul className="space-y-1 text-sm">
          <li><b>{fromCode ?? "Kho đi"}</b> giảm {fmtNum(t?.items.reduce((s, i) => s + (i.qty_shipped || i.quantity), 0) ?? totalQty)} đơn vị khi phiếu được duyệt và sang Đang chuyển.</li>
          <li><b>{toCode ?? "Kho đến"}</b> tăng {status === "IN_TRANSIT" ? fmtNum(recvTotal) : ""} khi kho đến xác nhận nhận (theo SL thực nhận).</li>
          <li className="text-muted-foreground">Hàng đang chuyển không tính vào tồn của kho nào.</li>
        </ul>
      </Section>

      <div className="flex flex-wrap gap-2">
        {editable && <Button variant="outline" disabled={save.isPending || !fromWh || !toWh || lines.length === 0} onClick={() => save.mutate()}>Lưu nháp</Button>}
        {id && status === "DRAFT" && editable && <Button disabled={!t?.can_submit || act.isPending} onClick={() => act.mutate("submit")}>Gửi duyệt</Button>}
        {id && status === "PENDING_APPROVAL" && isMine && <Button variant="outline" onClick={() => act.mutate("recall")}>Thu hồi về Dự thảo</Button>}
        {id && status === "DRAFT" && editable && <Button variant="ghost" className="text-destructive" onClick={() => act.mutate("cancel")}>Hủy phiếu</Button>}
        {id && status !== "DRAFT" && <PrintDocButton kind="warehouse-transfers" id={id} />}
        {id && status === "IN_TRANSIT" && has("stock_transfer.receive") && (
          <>
            <Input className="w-64" placeholder="Ghi chú nhận hàng" value={recvNote} onChange={(e) => setRecvNote(e.target.value)} />
            <Button disabled={receive.isPending} onClick={() => receive.mutate()}>Xác nhận đã nhận</Button>
          </>
        )}
      </div>
      {id && status === "PENDING_APPROVAL" && <ApprovalActions pendingApprovalId={t?.pending_approval_id ?? null} isMine={isMine} />}
      {t && <Section title="Lịch sử"><HistoryList history={t.history} /></Section>}
    </div>
  );
}

export type { WhTransferDetail };

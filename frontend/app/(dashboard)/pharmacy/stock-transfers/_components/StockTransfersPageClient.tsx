"use client";

import { useState } from "react";
import Link from "next/link";
import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { listWhTransfers, WH_TRANSFER_STATUS_LABEL } from "@/lib/api/warehouse-docs";
import { StatusPill, fmtDateTime, fmtNum, selectCls, useWarehouseList } from "@/components/domain/kho/KhoShared";

/** Danh sách phiếu chuyển kho (Figma 05.x) — gồm cả phiếu điều chuyển chi nhánh cũ. */
export function StockTransfersPageClient() {
  const { has } = usePermissions();
  const [status, setStatus] = useState("");
  const [wh, setWh] = useState("");
  const { data: whs } = useWarehouseList();
  const { data, isLoading } = useQuery({
    queryKey: ["kho-wht", status, wh],
    queryFn: () => listWhTransfers({ status: status || undefined, warehouse_id: wh ? Number(wh) : undefined }),
  });
  const items = data?.data ?? [];
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex gap-2">
          <select className={selectCls + " w-44"} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">Tất cả trạng thái</option>
            {Object.entries(WH_TRANSFER_STATUS_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
          </select>
          <select className={selectCls + " w-44"} value={wh} onChange={(e) => setWh(e.target.value)}>
            <option value="">Tất cả kho</option>
            {(whs ?? []).map((w) => <option key={w.id} value={w.id}>{w.code}</option>)}
          </select>
        </div>
        <div className="flex gap-2">
          {has("stock_request.read") && <Link href="/pharmacy/requests"><Button size="sm" variant="outline">Yêu cầu xin hàng</Button></Link>}
          {has("stock_transfer.create") && <Link href="/pharmacy/stock-transfers/new"><Button size="sm"><Plus className="mr-1 h-4 w-4" />Lập phiếu chuyển</Button></Link>}
        </div>
      </div>
      {isLoading ? <Skeleton className="h-40 w-full" /> : (
        <div className="rounded-md border overflow-x-auto">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Số phiếu</TableHead><TableHead>Kho đi</TableHead><TableHead>Kho đến</TableHead><TableHead>Theo yêu cầu</TableHead>
                <TableHead className="text-right">SL (ĐV dùng)</TableHead><TableHead>Trạng thái</TableHead><TableHead>Người lập</TableHead><TableHead>Ngày lập</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {items.length === 0 && <TableRow><TableCell colSpan={8} className="py-8 text-center text-muted-foreground">Chưa có phiếu chuyển kho.</TableCell></TableRow>}
              {items.map((t) => (
                <TableRow key={t.id}>
                  <TableCell className="font-mono"><Link className="hover:underline" href={`/pharmacy/stock-transfers/${t.id}`}>{t.transfer_no}</Link></TableCell>
                  <TableCell>{t.from_label ?? "—"}{t.is_legacy && <span className="ml-1 text-xs text-muted-foreground">(chi nhánh)</span>}</TableCell>
                  <TableCell>{t.to_label ?? "—"}</TableCell>
                  <TableCell>{t.request_no ?? "—"}</TableCell>
                  <TableCell className="text-right">{fmtNum(t.total_qty)}</TableCell>
                  <TableCell><StatusPill status={t.status} label={WH_TRANSFER_STATUS_LABEL[t.status] ?? t.status} /></TableCell>
                  <TableCell>{t.maker_name ?? "—"}</TableCell>
                  <TableCell className="text-sm text-muted-foreground">{fmtDateTime(t.created_at)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}
    </div>
  );
}

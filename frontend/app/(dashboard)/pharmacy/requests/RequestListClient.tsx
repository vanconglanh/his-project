"use client";

import { useState } from "react";
import Link from "next/link";
import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { listStockRequests, STOCK_REQUEST_STATUS_LABEL } from "@/lib/api/warehouse-docs";
import { StatusPill, fmtDate, fmtDateTime, fmtNum, selectCls } from "@/components/domain/kho/KhoShared";

export function RequestListClient() {
  const { has } = usePermissions();
  const [status, setStatus] = useState("");
  const { data, isLoading } = useQuery({ queryKey: ["kho-req", status], queryFn: () => listStockRequests({ status: status || undefined }) });
  const items = data?.data ?? [];
  return (
    <div className="space-y-4">
      <div className="flex justify-between gap-2">
        <select className={selectCls + " w-48"} value={status} onChange={(e) => setStatus(e.target.value)}>
          <option value="">Tất cả trạng thái</option>
          {Object.entries(STOCK_REQUEST_STATUS_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </select>
        {has("stock_request.create") && <Link href="/pharmacy/requests/new"><Button size="sm"><Plus className="mr-1 h-4 w-4" />Lập yêu cầu</Button></Link>}
      </div>
      {isLoading ? <Skeleton className="h-40 w-full" /> : (
        <div className="overflow-x-auto rounded-md border">
          <Table>
            <TableHeader><TableRow>
              <TableHead>Số yêu cầu</TableHead><TableHead>Kho xin</TableHead><TableHead>Thuốc</TableHead><TableHead className="text-right">Đã chuyển / Xin</TableHead>
              <TableHead>Cần trước</TableHead><TableHead>Trạng thái</TableHead><TableHead>Người lập</TableHead><TableHead>Ngày lập</TableHead>
            </TableRow></TableHeader>
            <TableBody>
              {items.length === 0 && <TableRow><TableCell colSpan={8} className="py-8 text-center text-muted-foreground">Chưa có yêu cầu xin hàng.</TableCell></TableRow>}
              {items.map((r) => (
                <TableRow key={r.id}>
                  <TableCell className="font-mono"><Link className="hover:underline" href={`/pharmacy/requests/${r.id}`}>{r.request_no}</Link></TableCell>
                  <TableCell>{r.requesting_warehouse_code ?? "—"}</TableCell>
                  <TableCell className="max-w-xs truncate">{r.summary ?? "—"}</TableCell>
                  <TableCell className="text-right">{fmtNum(r.qty_transferred)} / {fmtNum(r.qty_requested)}</TableCell>
                  <TableCell>{fmtDate(r.need_by)}</TableCell>
                  <TableCell><StatusPill status={r.status} label={STOCK_REQUEST_STATUS_LABEL[r.status] ?? r.status} /></TableCell>
                  <TableCell>{r.maker_name ?? "—"}</TableCell>
                  <TableCell className="text-sm text-muted-foreground">{fmtDateTime(r.created_at)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}
    </div>
  );
}

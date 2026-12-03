"use client";

import { useState } from "react";
import Link from "next/link";
import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { cn } from "@/lib/utils";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { listStocktakes, STOCKTAKE_STATUS_LABEL } from "@/lib/api/warehouse-docs";
import { StatusPill, fmtDate, fmtDateTime, fmtMoney, fmtNum, selectCls, useWarehouseList } from "@/components/domain/kho/KhoShared";

/** Phiên kiểm kê + tab Lịch sử điều chỉnh (phiếu đã duyệt). */
export function StocktakeListClient() {
  const { has } = usePermissions();
  const [tab, setTab] = useState<"all" | "history">("all");
  const [status, setStatus] = useState("");
  const [wh, setWh] = useState("");
  const { data: whs } = useWarehouseList();
  const effStatus = tab === "history" ? "APPROVED" : status;
  const { data, isLoading } = useQuery({
    queryKey: ["kho-st", effStatus, wh],
    queryFn: () => listStocktakes({ status: effStatus || undefined, warehouse_id: wh ? Number(wh) : undefined }),
  });
  const items = data?.data ?? [];
  return (
    <div className="space-y-4">
      <div className="flex gap-1 border-b">
        {([["all", "Phiên kiểm kê"], ["history", "Lịch sử điều chỉnh"]] as const).map(([k, v]) => (
          <button key={k} className={cn("px-3 py-2 text-sm", tab === k ? "border-b-2 border-primary font-medium" : "text-muted-foreground")} onClick={() => setTab(k)}>{v}</button>
        ))}
      </div>
      <div className="flex flex-wrap justify-between gap-2">
        <div className="flex gap-2">
          {tab === "all" && (
            <select className={selectCls + " w-48"} value={status} onChange={(e) => setStatus(e.target.value)}>
              <option value="">Tất cả trạng thái</option>
              {Object.entries(STOCKTAKE_STATUS_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
            </select>
          )}
          <select className={selectCls + " w-44"} value={wh} onChange={(e) => setWh(e.target.value)}>
            <option value="">Tất cả kho</option>
            {(whs ?? []).map((w) => <option key={w.id} value={w.id}>{w.code}</option>)}
          </select>
        </div>
        {has("stocktake.write") && <Link href="/pharmacy/stocktakes/new"><Button size="sm"><Plus className="mr-1 h-4 w-4" />Mở phiên kiểm kê</Button></Link>}
      </div>
      {isLoading ? <Skeleton className="h-40 w-full" /> : (
        <div className="overflow-x-auto rounded-md border">
          <Table>
            <TableHeader><TableRow>
              <TableHead>Phiên</TableHead><TableHead>Phiếu điều chỉnh</TableHead><TableHead>Kho</TableHead><TableHead>Ngày kiểm</TableHead>
              <TableHead className="text-right">Dòng / lệch</TableHead><TableHead className="text-right">Giá trị lệch</TableHead><TableHead>Trạng thái</TableHead>
              <TableHead>Người lập</TableHead><TableHead>{tab === "history" ? "Ngày duyệt" : "Ngày lập"}</TableHead>
            </TableRow></TableHeader>
            <TableBody>
              {items.length === 0 && <TableRow><TableCell colSpan={9} className="py-8 text-center text-muted-foreground">{tab === "history" ? "Chưa có phiếu điều chỉnh đã duyệt." : "Chưa có phiên kiểm kê."}</TableCell></TableRow>}
              {items.map((s) => (
                <TableRow key={s.id}>
                  <TableCell className="font-mono"><Link className="hover:underline" href={`/pharmacy/stocktakes/${s.id}`}>{s.code || "—"}</Link></TableCell>
                  <TableCell className="font-mono">{s.adjust_no ?? "—"}</TableCell>
                  <TableCell>{s.warehouse_code ?? "—"}</TableCell>
                  <TableCell>{fmtDate(s.stocktake_date)}</TableCell>
                  <TableCell className="text-right">{fmtNum(s.line_count)} / {fmtNum(s.diff_lines)}</TableCell>
                  <TableCell className="text-right">{fmtMoney(s.diff_value)}</TableCell>
                  <TableCell><StatusPill status={s.status} label={STOCKTAKE_STATUS_LABEL[s.status] ?? s.status} /></TableCell>
                  <TableCell>{s.maker_name ?? "—"}</TableCell>
                  <TableCell className="text-sm text-muted-foreground">{fmtDateTime(tab === "history" ? s.approved_at : s.created_at)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}
    </div>
  );
}

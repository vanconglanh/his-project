"use client";

import { useState } from "react";
import Link from "next/link";
import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Skeleton } from "@/components/ui/skeleton";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { listGrn, GRN_STATUS_LABEL } from "@/lib/api/warehouse-docs";
import { StatusPill, fmtDate, fmtDateTime, fmtMoney, selectCls } from "@/components/domain/kho/KhoShared";

export function GrnListClient() {
  const { has } = usePermissions();
  const [status, setStatus] = useState("");
  const [search, setSearch] = useState("");
  const { data, isLoading } = useQuery({ queryKey: ["kho-grn", status, search], queryFn: () => listGrn({ status: status || undefined, search: search || undefined }) });
  const items = data?.data ?? [];
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex gap-2">
          <Input className="w-64" placeholder="Số phiếu, hóa đơn, NCC, PO…" value={search} onChange={(e) => setSearch(e.target.value)} />
          <select className={selectCls + " w-40"} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">Tất cả trạng thái</option>
            {Object.entries(GRN_STATUS_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
          </select>
        </div>
        <div className="flex gap-2">
          <Link href="/pharmacy/purchase-orders"><Button size="sm" variant="outline">Đơn đặt hàng (PO)</Button></Link>
          {has("warehouse.write") && <Link href="/pharmacy/grn/new"><Button size="sm"><Plus className="mr-1 h-4 w-4" />Nhập ngoài PO</Button></Link>}
        </div>
      </div>
      {isLoading ? <Skeleton className="h-40 w-full" /> : (
        <div className="rounded-md border overflow-x-auto">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Số phiếu</TableHead><TableHead>Theo PO</TableHead><TableHead>Nhà cung cấp</TableHead><TableHead>Kho</TableHead>
                <TableHead>Ngày nhận</TableHead><TableHead>Hóa đơn</TableHead><TableHead className="text-right">Số dòng</TableHead>
                <TableHead className="text-right">Tổng (gồm VAT)</TableHead><TableHead>Trạng thái</TableHead><TableHead>Người lập</TableHead><TableHead>Ngày lập</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {items.length === 0 && <TableRow><TableCell colSpan={11} className="py-8 text-center text-muted-foreground">Chưa có phiếu nhập.</TableCell></TableRow>}
              {items.map((g) => (
                <TableRow key={g.id}>
                  <TableCell className="font-mono"><Link className="hover:underline" href={`/pharmacy/grn/${g.id}`}>{g.grn_no ?? "—"}</Link></TableCell>
                  <TableCell>{g.outside_po ? <span className="rounded bg-amber-100 px-1.5 text-xs text-amber-800">Ngoài PO</span> : g.po_no}</TableCell>
                  <TableCell>{g.supplier_name ?? "—"}</TableCell>
                  <TableCell>{g.warehouse_code ?? "—"}</TableCell>
                  <TableCell>{fmtDate(g.received_date)}</TableCell>
                  <TableCell>{g.invoice_no ?? "—"}</TableCell>
                  <TableCell className="text-right">{g.line_count}</TableCell>
                  <TableCell className="text-right">{fmtMoney(g.total_amount)}</TableCell>
                  <TableCell><StatusPill status={g.status} label={GRN_STATUS_LABEL[g.status] ?? g.status} /></TableCell>
                  <TableCell>{g.maker_name ?? "—"}</TableCell>
                  <TableCell className="text-sm text-muted-foreground">{fmtDateTime(g.created_at)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}
    </div>
  );
}

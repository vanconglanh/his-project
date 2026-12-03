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
import { listPo, PO_STATUS_LABEL } from "@/lib/api/warehouse-docs";
import { StatusPill, fmtDate, fmtDateTime, fmtMoney, selectCls } from "@/components/domain/kho/KhoShared";

export function PoListClient() {
  const { has } = usePermissions();
  const [status, setStatus] = useState("");
  const [search, setSearch] = useState("");
  const { data, isLoading } = useQuery({ queryKey: ["kho-po", status, search], queryFn: () => listPo({ status: status || undefined, search: search || undefined }) });
  const items = data?.data ?? [];
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex gap-2">
          <Input className="w-60" placeholder="Số PO, nhà cung cấp…" value={search} onChange={(e) => setSearch(e.target.value)} />
          <select className={selectCls + " w-48"} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">Tất cả trạng thái</option>
            {Object.entries(PO_STATUS_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
          </select>
        </div>
        <div className="flex gap-2">
          <Link href="/pharmacy/grn"><Button size="sm" variant="outline">Phiếu nhập (GRN)</Button></Link>
          {has("warehouse.write") && (
            <Link href="/pharmacy/purchase-orders/new"><Button size="sm"><Plus className="mr-1 h-4 w-4" />Tạo PO</Button></Link>
          )}
        </div>
      </div>
      {isLoading ? <Skeleton className="h-40 w-full" /> : (
        <div className="rounded-md border overflow-x-auto">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Số PO</TableHead><TableHead>Nhà cung cấp</TableHead><TableHead>Kho nhận</TableHead>
                <TableHead>Giao dự kiến</TableHead><TableHead className="text-right">Tổng</TableHead>
                <TableHead>Trạng thái</TableHead><TableHead>Người lập</TableHead><TableHead>Ngày tạo</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {items.length === 0 && (
                <TableRow><TableCell colSpan={8} className="py-8 text-center text-muted-foreground">Chưa có đơn đặt hàng.</TableCell></TableRow>
              )}
              {items.map((p) => (
                <TableRow key={p.id}>
                  <TableCell className="font-mono"><Link className="hover:underline" href={`/pharmacy/purchase-orders/${p.id}`}>{p.order_no ?? "—"}</Link></TableCell>
                  <TableCell>{p.supplier_name ?? "—"}</TableCell>
                  <TableCell>{p.warehouse_code ?? "—"}</TableCell>
                  <TableCell>{fmtDate(p.expected_delivery)}</TableCell>
                  <TableCell className="text-right">{fmtMoney(p.total_amount)}</TableCell>
                  <TableCell><StatusPill status={p.status} label={PO_STATUS_LABEL[p.status]} /></TableCell>
                  <TableCell>{p.maker_name ?? "—"}</TableCell>
                  <TableCell className="text-sm text-muted-foreground">{fmtDateTime(p.created_at)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}
    </div>
  );
}

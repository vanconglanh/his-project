"use client";

import { useState } from "react";
import { useDrugs, useDeleteDrug, useSyncCucQld } from "@/lib/hooks/use-drugs";
import { DataTable } from "@/components/ui/DataTable";
import { Badge } from "@/components/ui/badge";
import { HisStatusBadge } from "@/components/ui/status-badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Sheet, SheetContent, SheetHeader, SheetTitle } from "@/components/ui/sheet";
import { DrugForm } from "@/components/domain/DrugForm";
import { DrugImportDropzone } from "@/components/domain/DrugImportDropzone";
import { ConfirmDialog } from "@/components/domain/ConfirmDialog";
import { Skeleton } from "@/components/ui/skeleton";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Search, Plus, Upload, RefreshCw, Trash2, Pencil } from "lucide-react";
import type { DrugMasterResponse, ItemType } from "@/lib/api/drugs";
import { cn } from "@/lib/utils";

export function DrugsPageClient() {
  const [q, setQ] = useState("");
  const [status, setStatus] = useState<"ACTIVE" | "INACTIVE" | "">("");
  const [requiresPrescription, setRequiresPrescription] = useState<boolean | undefined>();
  const [page, setPage] = useState(1);
  const [itemType, setItemType] = useState<ItemType | "">("");

  const [createOpen, setCreateOpen] = useState(false);
  const [importOpen, setImportOpen] = useState(false);
  const [editDrug, setEditDrug] = useState<DrugMasterResponse | null>(null);
  const [deleteDrug, setDeleteDrug] = useState<DrugMasterResponse | null>(null);

  const { data, isLoading } = useDrugs({
    q: q || undefined,
    status: status || undefined,
    requires_prescription: requiresPrescription,
    item_type: itemType || undefined,
    page,
    page_size: 20,
  });

  const deleteMutation = useDeleteDrug();
  const syncMutation = useSyncCucQld();

  const counts = data?.meta?.type_counts;
  const totalAll = counts ? counts.THUOC + counts.TPCN + counts.VATTU : undefined;
  const vnd = (n?: number | null) => (n == null ? "-" : Math.round(n).toLocaleString("vi-VN") + "đ");

  const columns = [
    {
      key: "code",
      header: "Mã (tự sinh)",
      cell: (row: DrugMasterResponse) => <span className="font-mono text-xs">{row.code}</span>,
    },
    {
      key: "name_vi",
      header: "Biệt dược",
      cell: (row: DrugMasterResponse) => {
        const t = row.item_type ?? "THUOC";
        const sub = t === "THUOC"
          ? `Thuốc${row.requires_prescription ? " · Kê đơn" : ""}`
          : t === "TPCN" ? "TPCN · Toa TPCN" : "Vật tư y tế";
        return (
          <div>
            <p className="font-medium text-sm">{row.name_vi || row.generic_name || row.code}</p>
            <p className="text-xs text-muted-foreground">
              {sub}
              {row.usage_kind === "CONSUME" && <span className="ml-1">· Tính kho</span>}
              {row.is_psychotropic && <Badge variant="destructive" className="ml-1 text-[10px] px-1 py-0">Hướng thần</Badge>}
              {row.is_narcotic && <Badge variant="destructive" className="ml-1 text-[10px] px-1 py-0">Gây nghiện</Badge>}
            </p>
          </div>
        );
      },
    },
    {
      key: "generic_name",
      header: "Hoạt chất · hàm lượng",
      cell: (row: DrugMasterResponse) => {
        const txt = [row.generic_name, row.strength].filter(Boolean).join(" ");
        if (!txt && row.item_type === "TPCN") return <span className="text-xs text-amber-600">{row.tpcn_ingredients || "Chưa nhập thành phần"}</span>;
        return <span className="text-xs">{txt || "-"}</span>;
      },
    },
    {
      key: "pack",
      header: "Quy cách đóng gói",
      cell: (row: DrugMasterResponse) => (
        <span className="text-xs">
          {row.pack_unit
            ? `${row.pack_unit} ${row.pack_desc || `× ${row.pack_factor ?? 1} ${(row.unit ?? "").toLowerCase()}`}`
            : "-"}
        </span>
      ),
    },
    {
      key: "unit",
      header: "ĐV dùng",
      cell: (row: DrugMasterResponse) => <span className="text-xs">{row.unit}</span>,
    },
    {
      key: "price",
      header: "Giá bán (ĐV dùng · quy cách)",
      cell: (row: DrugMasterResponse) => (
        <div className="text-xs text-right leading-5">
          <p>{vnd(row.price)}{row.price != null && row.unit ? ` / ${row.unit.toLowerCase()}` : ""}</p>
          {row.pack_unit && row.pack_price != null && (
            <p className="text-muted-foreground">{vnd(row.pack_price)} / {row.pack_unit.toLowerCase()}</p>
          )}
        </div>
      ),
    },
    {
      key: "status",
      header: "TT",
      cell: (row: DrugMasterResponse) => (
        <HisStatusBadge variant={row.status === "ACTIVE" ? "done" : "waiting"} hideIcon>
          {row.status === "ACTIVE" ? "Hoạt động" : "Ẩn"}
        </HisStatusBadge>
      ),
    },
    {
      key: "actions",
      header: "",
      cell: (row: DrugMasterResponse) => (
        <div className="flex gap-1">
          <Button
            variant="ghost"
            size="icon"
            className="h-8 w-8"
            onClick={(e) => { e.stopPropagation(); setEditDrug(row); }}
            onDoubleClick={(e) => e.stopPropagation()}
          >
            <Pencil className="h-4 w-4" />
          </Button>
          <Button
            variant="ghost"
            size="icon"
            className="h-8 w-8 text-destructive"
            onClick={(e) => { e.stopPropagation(); setDeleteDrug(row); }}
            onDoubleClick={(e) => e.stopPropagation()}
          >
            <Trash2 className="h-4 w-4" />
          </Button>
        </div>
      ),
    },
  ];

  const TABS: Array<[ItemType | "", string, number | undefined]> = [
    ["", "Tất cả", totalAll],
    ["THUOC", "Thuốc", counts?.THUOC],
    ["TPCN", "TPCN", counts?.TPCN],
    ["VATTU", "Vật tư y tế", counts?.VATTU],
  ];

  return (
    <div className="space-y-4">
      <p className="text-sm text-muted-foreground">
        Thuốc, thực phẩm chức năng và vật tư y tế dùng chung một danh mục, phân biệt bằng Loại hàng.
      </p>
      <div className="flex gap-1 border-b" role="tablist" aria-label="Loại hàng">
        {TABS.map(([v, label, n]) => (
          <button
            key={v || "ALL"}
            type="button"
            role="tab"
            aria-selected={itemType === v}
            onClick={() => { setItemType(v); setPage(1); }}
            className={cn(
              "px-3 py-2 text-sm -mb-px border-b-2 transition-colors",
              itemType === v ? "border-primary text-primary font-medium" : "border-transparent text-muted-foreground hover:text-foreground"
            )}
          >
            {label}{n !== undefined && <span className="ml-1.5 rounded-full bg-muted px-1.5 text-xs">{n}</span>}
          </button>
        ))}
      </div>
      {/* Toolbar */}
      <div className="flex flex-wrap gap-2 items-center justify-between">
        <div className="flex flex-wrap gap-2 items-center flex-1">
          <div className="relative min-w-[200px] flex-1">
            <Search className="absolute left-3 top-1/2 -translate-y-1/2 h-4 w-4 text-muted-foreground" />
            <Input
              value={q}
              onChange={(e) => { setQ(e.target.value); setPage(1); }}
              placeholder="Tìm tên, mã, hoạt chất..."
              className="pl-9"
            />
          </div>
          <Select
            items={{ "": "Tất cả", ACTIVE: "Hoạt động", INACTIVE: "Ẩn" }}
            value={status}
            onValueChange={(v) => { setStatus(v as "ACTIVE" | "INACTIVE" | ""); setPage(1); }}
          >
            <SelectTrigger className="w-36">
              <SelectValue placeholder="Tất cả TT" />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="">Tất cả</SelectItem>
              <SelectItem value="ACTIVE">Hoạt động</SelectItem>
              <SelectItem value="INACTIVE">Ẩn</SelectItem>
            </SelectContent>
          </Select>
          <Select
            items={{ "": "Tất cả", true: "Kê đơn bắt buộc", false: "OTC" }}
            value={requiresPrescription === undefined ? "" : String(requiresPrescription)}
            onValueChange={(v) => setRequiresPrescription(v === "" ? undefined : v === "true")}
          >
            <SelectTrigger className="w-36">
              <SelectValue placeholder="Kê đơn" />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="">Tất cả</SelectItem>
              <SelectItem value="true">Kê đơn bắt buộc</SelectItem>
              <SelectItem value="false">OTC</SelectItem>
            </SelectContent>
          </Select>
        </div>
        <div className="flex gap-2">
          <Button
            variant="outline"
            size="sm"
            onClick={() => syncMutation.mutate({ mode: "INCREMENTAL" })}
            disabled={syncMutation.isPending}
          >
            <RefreshCw className="h-4 w-4 mr-2" />
            Sync Cục QLD
          </Button>
          <Button variant="outline" size="sm" onClick={() => setImportOpen(true)}>
            <Upload className="h-4 w-4 mr-2" />
            Import Excel
          </Button>
          <Button size="sm" onClick={() => setCreateOpen(true)}>
            <Plus className="h-4 w-4 mr-2" />
            Tạo hàng hóa
          </Button>
        </div>
      </div>

      {/* Table */}
      {isLoading ? (
        <div className="space-y-2">
          {Array.from({ length: 5 }).map((_, i) => <Skeleton key={i} className="h-14 w-full" />)}
        </div>
      ) : (
        <>
          <DataTable
            columns={columns}
            data={data?.data ?? []}
            onRowDoubleClick={(row) => setEditDrug(row)}
          />
          {data?.meta && data.meta.total > 20 && (
            <div className="flex items-center justify-between text-sm text-muted-foreground">
              <span>Tổng: {data.meta.total} mặt hàng</span>
              <div className="flex gap-2">
                <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>Trước</Button>
                <span className="flex items-center px-2">{page} / {Math.ceil(data.meta.total / 20)}</span>
                <Button variant="outline" size="sm" disabled={page >= Math.ceil(data.meta.total / 20)} onClick={() => setPage((p) => p + 1)}>Tiếp</Button>
              </div>
            </div>
          )}
        </>
      )}

      {/* Create sheet */}
      <Sheet open={createOpen} onOpenChange={setCreateOpen}>
        <SheetContent className="w-full sm:max-w-2xl overflow-y-auto px-6 pb-6">
          <SheetHeader className="px-0"><SheetTitle>Tạo hàng hóa</SheetTitle></SheetHeader>
          <div className="mt-4">
            <DrugForm defaultItemType={itemType || "THUOC"} onSuccess={() => setCreateOpen(false)} onCancel={() => setCreateOpen(false)} />
          </div>
        </SheetContent>
      </Sheet>

      {/* Edit sheet */}
      <Sheet open={!!editDrug} onOpenChange={(o) => !o && setEditDrug(null)}>
        <SheetContent className="w-full sm:max-w-2xl overflow-y-auto px-6 pb-6">
          <SheetHeader className="px-0"><SheetTitle>Sửa hàng hóa</SheetTitle></SheetHeader>
          {editDrug && (
            <div className="mt-4">
              <DrugForm drug={editDrug} onSuccess={() => setEditDrug(null)} onCancel={() => setEditDrug(null)} />
            </div>
          )}
        </SheetContent>
      </Sheet>

      {/* Import sheet */}
      <Sheet open={importOpen} onOpenChange={setImportOpen}>
        <SheetContent className="w-full sm:max-w-lg overflow-y-auto px-6 pb-6">
          <SheetHeader className="px-0"><SheetTitle>Import thuốc từ Excel</SheetTitle></SheetHeader>
          <div className="mt-4">
            <DrugImportDropzone onSuccess={() => setImportOpen(false)} />
          </div>
        </SheetContent>
      </Sheet>

      {/* Delete confirm */}
      <ConfirmDialog
        open={!!deleteDrug}
        onOpenChange={(o) => !o && setDeleteDrug(null)}
        title="Xoá hàng hóa"
        description={`Bạn có chắc muốn xoá "${deleteDrug?.name_vi || deleteDrug?.generic_name || deleteDrug?.code}"? Hành động này không thể hoàn tác.`}
        variant="destructive"
        confirmLabel="Xoá"
        isLoading={deleteMutation.isPending}
        onConfirm={async () => {
          if (!deleteDrug) return;
          await deleteMutation.mutateAsync(deleteDrug.id);
          setDeleteDrug(null);
        }}
      />
    </div>
  );
}

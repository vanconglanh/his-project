"use client";

// Figma "2. Kho" 06.4 Báo cáo kho (K-502) + Lark HIS-043 (xuất Excel và PDF).

import { useState } from "react";
import { useSearchParams } from "next/navigation";
import { toast } from "sonner";
import { FileDown, FileSpreadsheet, RefreshCw, X } from "lucide-react";
import { DrugAutocomplete } from "@/components/domain/DrugAutocomplete";
import { useKhoReport } from "@/lib/hooks/use-kho";
import { exportKhoReport, type KhoReportParams, type KhoReportType } from "@/lib/api/kho";
import { WarehouseSelect } from "@/components/domain/kho/WarehouseSelect";
import { KhoTableView } from "@/components/domain/kho/KhoTableView";
import { Tabs, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Checkbox } from "@/components/ui/checkbox";
import { Skeleton } from "@/components/ui/skeleton";
import { getErrorMessage } from "@/lib/utils/errors";

const TYPES: { value: KhoReportType; label: string }[] = [
  { value: "stock-card", label: "Thẻ kho" },
  { value: "inout", label: "Xuất nhập tồn" },
  { value: "below-min", label: "Tồn dưới mức tối thiểu" },
  { value: "controlled", label: "Thuốc hướng thần, gây nghiện" },
  { value: "in-transit", label: "Hàng đang chuyển" },
];

function isoToday(offsetDays = 0) {
  const d = new Date();
  d.setDate(d.getDate() + offsetDays);
  return d.toLocaleDateString("sv-SE");
}
function firstOfMonth() {
  const d = new Date();
  return new Date(d.getFullYear(), d.getMonth(), 1).toLocaleDateString("sv-SE");
}

export function KhoReportsClient() {
  const sp = useSearchParams();
  const initialType = (TYPES.find((t) => t.value === sp.get("type"))?.value ?? "inout") as KhoReportType;
  const [type, setType] = useState<KhoReportType>(initialType);
  const [warehouseId, setWarehouseId] = useState<number | undefined>(
    sp.get("warehouse_id") ? Number(sp.get("warehouse_id")) : undefined
  );
  const [from, setFrom] = useState(firstOfMonth());
  const [to, setTo] = useState(isoToday());
  const [itemType, setItemType] = useState("");
  const [byLot, setByLot] = useState(false);
  const [drug, setDrug] = useState(sp.get("drug") ?? "");
  const [drugLabel, setDrugLabel] = useState(sp.get("drug") ?? "");
  const [lot, setLot] = useState("");
  const [applied, setApplied] = useState<{ type: KhoReportType; params: KhoReportParams } | null>(
    initialType === "stock-card" ? null : { type: initialType, params: { from: firstOfMonth(), to: isoToday() } }
  );
  const [exporting, setExporting] = useState<"xlsx" | "pdf" | null>(null);

  const current: KhoReportParams = {
    warehouse_id: warehouseId,
    from,
    to,
    item_type: itemType || undefined,
    by_lot: byLot || undefined,
    drug: type === "stock-card" ? drug.trim() || undefined : undefined,
    lot: type === "stock-card" ? lot.trim() || undefined : undefined,
  };

  const { data, isFetching, error } = useKhoReport(
    applied?.type ?? type,
    applied?.params ?? {},
    applied !== null
  );

  const load = () => {
    if (type === "stock-card" && !drug.trim()) {
      toast.error("Chọn hàng hóa để xem thẻ kho.");
      return;
    }
    setApplied({ type, params: current });
  };

  const doExport = async (format: "xlsx" | "pdf") => {
    if (type === "stock-card" && !drug.trim()) {
      toast.error("Chọn hàng hóa để xem thẻ kho.");
      return;
    }
    setExporting(format);
    try {
      await exportKhoReport(type, current, format);
    } catch (e) {
      toast.error(getErrorMessage(e));
    } finally {
      setExporting(null);
    }
  };

  const showRange = type !== "below-min" && type !== "in-transit";

  return (
    <div className="space-y-4">
      <Tabs
        value={type}
        onValueChange={(v) => {
          setType(v as KhoReportType);
          setApplied(null);
        }}
      >
        <TabsList className="h-auto flex-wrap">
          {TYPES.map((t) => (
            <TabsTrigger key={t.value} value={t.value}>
              {t.label}
            </TabsTrigger>
          ))}
        </TabsList>
      </Tabs>

      <div className="flex flex-wrap items-end gap-3 rounded-lg border p-3">
        <div className="space-y-1">
          <Label className="text-xs">Kho</Label>
          <WarehouseSelect value={warehouseId} onChange={setWarehouseId} />
        </div>
        {showRange && (
          <>
            <div className="space-y-1">
              <Label className="text-xs">Từ ngày</Label>
              <Input type="date" className="w-[150px]" value={from} onChange={(e) => setFrom(e.target.value)} />
            </div>
            <div className="space-y-1">
              <Label className="text-xs">Đến ngày</Label>
              <Input type="date" className="w-[150px]" value={to} onChange={(e) => setTo(e.target.value)} />
            </div>
          </>
        )}
        {type === "stock-card" ? (
          <>
            <div className="space-y-1">
              <Label className="text-xs">Hàng hóa</Label>
              {drug ? (
                <div className="flex h-9 w-[280px] items-center justify-between gap-2 rounded-md border px-3 text-sm">
                  <span className="truncate" title={drugLabel}>{drugLabel || drug}</span>
                  <button
                    type="button"
                    aria-label="Bỏ chọn hàng"
                    className="text-muted-foreground hover:text-foreground"
                    onClick={() => { setDrug(""); setDrugLabel(""); }}
                  >
                    <X className="h-4 w-4" />
                  </button>
                </div>
              ) : (
                <DrugAutocomplete
                  className="w-[280px]"
                  placeholder="Tìm theo tên hoặc mã hàng…"
                  onSelect={(d) => {
                    setDrug(d.code);
                    setDrugLabel(`${d.code} · ${d.name_vi || d.generic_name || d.name_en || ""}`);
                  }}
                />
              )}
            </div>
            <div className="space-y-1">
              <Label className="text-xs">Số lô (tuỳ chọn)</Label>
              <Input className="w-[140px]" value={lot} onChange={(e) => setLot(e.target.value)} />
            </div>
          </>
        ) : (
          <div className="space-y-1">
            <Label className="text-xs">Loại hàng</Label>
            <select
              className="h-9 rounded-md border border-input bg-background px-2 text-sm"
              value={itemType}
              onChange={(e) => setItemType(e.target.value)}
            >
              <option value="">Tất cả</option>
              <option value="THUOC">Thuốc</option>
              <option value="TPCN">TPCN</option>
              <option value="VATTU">Vật tư y tế</option>
            </select>
          </div>
        )}
        {(type === "inout" || type === "controlled") && (
          <label className="flex h-9 items-center gap-2 text-sm">
            <Checkbox checked={byLot} onCheckedChange={(v) => setByLot(Boolean(v))} />
            Xem theo lô
          </label>
        )}
        <div className="ml-auto flex gap-2">
          <Button onClick={load} disabled={isFetching}>
            <RefreshCw className="mr-2 h-4 w-4" /> Lấy dữ liệu
          </Button>
          <Button variant="outline" onClick={() => doExport("xlsx")} disabled={exporting !== null}>
            <FileSpreadsheet className="mr-2 h-4 w-4" /> Xuất Excel
          </Button>
          <Button variant="outline" onClick={() => doExport("pdf")} disabled={exporting !== null}>
            <FileDown className="mr-2 h-4 w-4" /> Xuất PDF
          </Button>
        </div>
      </div>

      {error && <p className="text-sm text-destructive">{getErrorMessage(error)}</p>}
      {isFetching ? (
        <Skeleton className="h-64 w-full" />
      ) : data && applied ? (
        <div className="space-y-2">
          <h2 className="font-semibold">{data.subtitle}</h2>
          {type === "in-transit" && (
            <p className="text-xs text-muted-foreground">Hàng đang chuyển báo cáo riêng, không tính vào tồn của kho nào.</p>
          )}
          <KhoTableView table={data} />
        </div>
      ) : (
        <p className="text-sm text-muted-foreground">Chọn bộ lọc rồi bấm “Lấy dữ liệu”.</p>
      )}
    </div>
  );
}

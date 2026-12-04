"use client";

import { useKhoWarehouses } from "@/lib/hooks/use-kho";
import { cn } from "@/lib/utils";

interface Props {
  value?: number;
  onChange: (id: number | undefined) => void;
  className?: string;
  /** Cho phép chọn "Tất cả kho" (mặc định true). */
  allowAll?: boolean;
}

/** Bộ chọn kho: chỉ liệt kê kho người dùng được xem (theo gán nhân sự / quyền xem mọi kho). */
export function WarehouseSelect({ value, onChange, className, allowAll = true }: Props) {
  const { data: warehouses, isLoading } = useKhoWarehouses();
  return (
    <select
      aria-label="Chọn kho"
      className={cn(
        "h-9 rounded-md border border-input bg-background px-2 text-sm min-w-[180px]",
        className
      )}
      disabled={isLoading}
      value={value ?? ""}
      onChange={(e) => onChange(e.target.value ? Number(e.target.value) : undefined)}
    >
      {allowAll && <option value="">Tất cả kho</option>}
      {(warehouses ?? []).map((w) => (
        <option key={w.id} value={w.id}>
          {w.code} · {w.name}
          {w.is_central ? " (kho tổng)" : ""}
        </option>
      ))}
    </select>
  );
}

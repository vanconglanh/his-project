"use client";

// Figma "2. Kho" 01.1 Tổng quan kho (K-503): mỗi thẻ bấm vào ra danh sách tương ứng, số thẻ = số dòng;
// lỗi một thẻ không chặn trang.

import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { ArrowRight } from "lucide-react";
import { useKhoDashboard } from "@/lib/hooks/use-kho";
import { WarehouseSelect } from "@/components/domain/kho/WarehouseSelect";
import { KhoTableView } from "@/components/domain/kho/KhoTableView";
import { Skeleton } from "@/components/ui/skeleton";
import { cn } from "@/lib/utils";

const TONE: Record<string, string> = {
  pending: "text-sky-700",
  requests_waiting: "text-teal-700",
  in_transit: "text-violet-700",
  low_stock: "text-orange-700",
  near_expiry: "text-amber-700",
  expired: "text-red-700",
};

export function KhoOverviewClient() {
  const router = useRouter();
  const [warehouseId, setWarehouseId] = useState<number | undefined>();
  const [selected, setSelected] = useState<string>("pending");
  const { data, isLoading, isError } = useKhoDashboard(warehouseId);

  const card = data?.cards.find((c) => c.key === selected);
  const withWh = (href: string) =>
    warehouseId ? `${href}${href.includes("?") ? "&" : "?"}warehouse_id=${warehouseId}` : href;

  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between gap-2">
        <p className="text-sm text-muted-foreground">Kho: {data?.warehouse_label ?? "…"}</p>
        <WarehouseSelect value={warehouseId} onChange={setWarehouseId} />
      </div>
      {isError && <p className="text-sm text-destructive">Không tải được tổng quan kho.</p>}
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6">
        {isLoading
          ? Array.from({ length: 6 }).map((_, i) => <Skeleton key={i} className="h-24" />)
          : data?.cards.map((c) => (
              <button
                key={c.key}
                type="button"
                onClick={() => setSelected(c.key)}
                className={cn(
                  "rounded-lg border p-4 text-left transition hover:bg-muted/40",
                  selected === c.key && "ring-2 ring-primary"
                )}
              >
                <div className="text-sm text-muted-foreground">{c.title}</div>
                <div className={cn("mt-1 text-3xl font-semibold", TONE[c.key])}>
                  {c.count ?? "—"}
                </div>
                {c.error && <div className="mt-1 text-xs text-destructive">{c.error}</div>}
              </button>
            ))}
      </div>

      {card && (
        <div className="space-y-2">
          <div className="flex items-center justify-between">
            <h2 className="font-semibold">
              {card.title}
              {card.table ? ` · ${card.table.subtitle}` : ""}
            </h2>
            <Link href={withWh(card.href)} className="flex items-center gap-1 text-sm text-primary hover:underline">
              Mở màn tương ứng <ArrowRight className="h-4 w-4" />
            </Link>
          </div>
          {card.table ? (
            <KhoTableView
              table={card.table}
              emptyText="Không có việc cần làm."
              onRowClick={(r) => {
                const href = typeof r.href === "string" ? r.href : null;
                if (href) router.push(href);
              }}
            />
          ) : (
            <p className="text-sm text-destructive">{card.error ?? "Không có dữ liệu."}</p>
          )}
        </div>
      )}
    </div>
  );
}

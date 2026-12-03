"use client";

import { useQuery } from "@tanstack/react-query";
import { Skeleton } from "@/components/ui/skeleton";
import { getWhTransfer } from "@/lib/api/warehouse-docs";
import { TransferEditor } from "@/components/domain/kho/TransferEditor";
import { StockTransferDetailClient } from "./_components/StockTransferDetailClient";

/** Phiếu theo kho (Figma 05.x) dùng màn mới; phiếu điều chuyển chi nhánh cũ giữ màn cũ. */
export function TransferDetailSwitch({ id }: { id: string }) {
  const { data, isLoading } = useQuery({ queryKey: ["kho-wht-detail", id], queryFn: () => getWhTransfer(id) });
  if (isLoading) return <Skeleton className="h-96 w-full" />;
  if (data?.is_legacy) return <StockTransferDetailClient id={id} />;
  return <TransferEditor id={id} />;
}

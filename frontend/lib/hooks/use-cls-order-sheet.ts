"use client";

import { useQuery } from "@tanstack/react-query";
import { getClsCatalog, getClsOrderSheet } from "@/lib/api/cls-order-sheet";

/** Nằm dưới "planned-services" để tab Tái khám đổi ngày hoặc tắt hẹn thì bảng tự tải lại. */
export const clsSheetKey = (encounterId: string) => ["planned-services", "sheet", encounterId] as const;

export function useClsOrderSheet(encounterId: string) {
  return useQuery({ queryKey: clsSheetKey(encounterId), queryFn: () => getClsOrderSheet(encounterId), enabled: !!encounterId });
}

export function useClsCatalog() {
  return useQuery({ queryKey: ["cls-catalog", "all"], queryFn: getClsCatalog, staleTime: 10 * 60_000 });
}

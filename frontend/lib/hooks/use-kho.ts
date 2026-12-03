import { useQuery } from "@tanstack/react-query";
import {
  getKhoDashboard,
  getKhoReport,
  getKhoStock,
  listKhoWarehouses,
  type KhoReportParams,
  type KhoReportType,
  type KhoStockParams,
} from "../api/kho";

export const khoKeys = {
  all: ["kho"] as const,
  warehouses: () => [...khoKeys.all, "warehouses"] as const,
  stock: (p: KhoStockParams) => [...khoKeys.all, "stock", p] as const,
  dashboard: (wh?: number) => [...khoKeys.all, "dashboard", wh] as const,
  report: (t: KhoReportType, p: KhoReportParams) => [...khoKeys.all, "report", t, p] as const,
};

export function useKhoWarehouses() {
  return useQuery({ queryKey: khoKeys.warehouses(), queryFn: listKhoWarehouses, staleTime: 5 * 60_000 });
}

export function useKhoStock(params: KhoStockParams) {
  return useQuery({ queryKey: khoKeys.stock(params), queryFn: () => getKhoStock(params) });
}

export function useKhoDashboard(warehouseId?: number) {
  return useQuery({ queryKey: khoKeys.dashboard(warehouseId), queryFn: () => getKhoDashboard(warehouseId) });
}

/** enabled=false: chỉ chạy khi bấm "Lấy dữ liệu" (refetch). */
export function useKhoReport(type: KhoReportType, params: KhoReportParams, enabled: boolean) {
  return useQuery({
    queryKey: khoKeys.report(type, params),
    queryFn: () => getKhoReport(type, params),
    enabled,
    retry: false,
  });
}

import { useQuery } from "@tanstack/react-query";
import {
  getDashboardOverview,
  getKpiSummary,
  getRevenueTrend,
  getEncountersTrend,
  getTopDoctors,
  getTopDrugs,
  getHba1cDistribution,
  getDashboardAlerts,
  getRecentActivity,
  type DateRangeParams,
} from "@/lib/api/dashboard";

const FIVE_MINUTES = 5 * 60 * 1000;

/** Khoảng kỳ đã resolve ra from/to (yyyy-MM-dd) để dùng chung cho mọi widget. */
export interface ResolvedPeriod {
  key: string; // định danh dùng cho queryKey (vd "30d", "today", "custom:2026-11-01:2026-11-10")
  from: string;
  to: string;
}

function params(p: ResolvedPeriod): DateRangeParams {
  return { from: p.from, to: p.to };
}

export function useDashboardOverview() {
  return useQuery({
    queryKey: ["dashboard", "overview"],
    queryFn: getDashboardOverview,
    refetchInterval: FIVE_MINUTES,
    retry: false,
  });
}

export function useKpiSummary(period: ResolvedPeriod) {
  return useQuery({
    queryKey: ["dashboard", "kpi-summary", period.key],
    queryFn: () => getKpiSummary(params(period)),
    refetchInterval: FIVE_MINUTES,
    retry: false,
  });
}

// BM-56: enabled=false (role khong co quyen doanh thu) -> khong goi API doanh thu.
export function useRevenueTrend(period: ResolvedPeriod, enabled = true) {
  return useQuery({
    queryKey: ["dashboard", "revenue-trend", period.key],
    queryFn: () => getRevenueTrend("30d", params(period)),
    refetchInterval: FIVE_MINUTES,
    retry: false,
    enabled,
  });
}

// Luot kham toan phong kham = so lieu kinh doanh -> enabled theo dashboard.finance (chi admin).
export function useEncountersTrend(period: ResolvedPeriod, enabled = true) {
  return useQuery({
    queryKey: ["dashboard", "encounters-trend", period.key],
    queryFn: () => getEncountersTrend("30d", params(period)),
    enabled,
    refetchInterval: FIVE_MINUTES,
    retry: false,
  });
}

// BM-56: enabled=false (role khong co quyen doanh thu) -> khong goi API top bac si theo doanh thu.
export function useTopDoctors(period: ResolvedPeriod, enabled = true) {
  return useQuery({
    queryKey: ["dashboard", "top-doctors", period.key],
    queryFn: () => getTopDoctors("30d", 10, params(period)),
    refetchInterval: FIVE_MINUTES,
    retry: false,
    enabled,
  });
}

// Top thuoc theo doanh thu = du lieu tai chinh -> enabled theo dashboard.finance (chi admin).
export function useTopDrugs(period: ResolvedPeriod, enabled = true) {
  return useQuery({
    queryKey: ["dashboard", "top-drugs", period.key],
    queryFn: () => getTopDrugs("30d", 10, params(period)),
    refetchInterval: FIVE_MINUTES,
    retry: false,
    enabled,
  });
}

export function useHba1cDistribution() {
  return useQuery({
    queryKey: ["dashboard", "hba1c-distribution"],
    queryFn: getHba1cDistribution,
    refetchInterval: FIVE_MINUTES,
    retry: false,
  });
}

export function useRecentActivity(limit = 12) {
  return useQuery({
    queryKey: ["dashboard", "recent-activity", limit],
    queryFn: () => getRecentActivity(limit),
    refetchInterval: FIVE_MINUTES,
    retry: false,
  });
}

export function useDashboardAlerts() {
  return useQuery({
    queryKey: ["dashboard", "alerts"],
    queryFn: () => getDashboardAlerts(),
    refetchInterval: FIVE_MINUTES,
    retry: false,
  });
}

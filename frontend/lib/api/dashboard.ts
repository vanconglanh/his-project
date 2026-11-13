import apiClient from "./client";

// ---- Types ----

/**
 * Khớp với backend DashboardOverviewResponse (flat, snake_case).
 * GET /api/v1/dashboard/overview → { data: DashboardOverview }
 */
export interface DashboardOverview {
  today_encounters: number;
  waiting_patients: number;
  today_revenue: number;
  low_stock_alerts: number;
  near_expiry_alerts: number;
  bhyt_pending_count: number;
  dtqg_failed_count: number;
}

/**
 * Khớp với backend ChartDataPoint record: { label, value, color? }.
 * FE cũ dùng secondary_value — đã đổi thành color để khớp BE.
 */
export interface ChartDataPoint {
  label: string;
  value: number;
  color?: string | null;
}

/**
 * Khớp với shape backend chart endpoints trả về:
 * { data: { series: ChartDataPoint[] } }
 * FE cũ dùng "points" — đã đổi thành "series" để khớp BE.
 */
export interface ChartResponse {
  chart_type: "line" | "bar" | "pie" | "histogram";
  x_label: string;
  y_label: string;
  series: ChartDataPoint[];
}

/** Khớp DashboardKpiSummaryResponse (snake_case). Trường tài chính null nếu thiếu report.read. */
export interface KpiCompare {
  current: number;
  previous: number;
  change_pct: number | null;
}
export interface RevenueGroupItem {
  group: string;
  amount: number;
}
export interface DashboardKpiSummary {
  from: string;
  to: string;
  revenue: KpiCompare | null;
  encounters: KpiCompare | null;
  new_patients: KpiCompare | null;
  returning_patients: number | null;
  waiting_now: number;
  in_progress_now: number;
  revenue_by_group: RevenueGroupItem[] | null;
  outstanding_debt: number | null;
  appointments_today: number;
  appointments_attended_today: number;
  attendance_rate: number;
  recall_overdue: number;
  hba1c_controlled: number;
  hba1c_total: number;
  hba1c_controlled_pct: number;
  high_risk_count: number;
  bhyt_pending: number;
}

export interface DateRangeParams {
  from?: string;
  to?: string;
}

export interface AlertItem {
  id: string;
  type: "LOW_STOCK" | "NEAR_EXPIRY" | "ENCOUNTER_OVER_12H" | "BHYT_PENDING" | "DTQG_FAILED";
  severity: "INFO" | "WARNING" | "CRITICAL";
  message: string;
  link?: string | null;
  count: number;
  created_at: string;
}

// ---- API functions ----

export async function getDashboardOverview(): Promise<DashboardOverview> {
  const { data } = await apiClient.get<{ data: DashboardOverview }>("/dashboard/overview");
  return data.data;
}

export async function getKpiSummary(params: DateRangeParams = {}): Promise<DashboardKpiSummary> {
  const { data } = await apiClient.get<{ data: DashboardKpiSummary }>("/dashboard/kpi-summary", {
    params,
  });
  return data.data;
}

export async function getRevenueTrend(range = "30d", params: DateRangeParams = {}): Promise<ChartResponse> {
  const { data } = await apiClient.get<{ data: ChartResponse }>("/dashboard/charts/revenue-trend", {
    params: { range, ...params },
  });
  return data.data;
}

export async function getEncountersTrend(range = "30d", params: DateRangeParams = {}): Promise<ChartResponse> {
  const { data } = await apiClient.get<{ data: ChartResponse }>("/dashboard/charts/encounters-trend", {
    params: { range, ...params },
  });
  return data.data;
}

export async function getTopDoctors(range = "30d", top = 10, params: DateRangeParams = {}): Promise<ChartResponse> {
  const { data } = await apiClient.get<{ data: ChartResponse }>("/dashboard/charts/top-doctors", {
    params: { range, top, ...params },
  });
  return data.data;
}

export async function getTopDrugs(range = "30d", top = 10, params: DateRangeParams = {}): Promise<ChartResponse> {
  const { data } = await apiClient.get<{ data: ChartResponse }>("/dashboard/charts/top-drugs", {
    params: { range, top, ...params },
  });
  return data.data;
}

export async function getHba1cDistribution(): Promise<ChartResponse> {
  const { data } = await apiClient.get<{ data: ChartResponse }>("/dashboard/charts/diabetes-hba1c");
  return data.data;
}

export interface ActivityApiItem {
  id: string;
  type: string;
  description: string;
  actor: string;
  created_at: string;
}

export async function getRecentActivity(limit = 12): Promise<ActivityApiItem[]> {
  const { data } = await apiClient.get<{ data: ActivityApiItem[] }>("/dashboard/recent-activity", {
    params: { limit },
  });
  return data.data;
}

export async function getDashboardAlerts(severity?: string): Promise<AlertItem[]> {
  const { data } = await apiClient.get<{ data: AlertItem[] }>("/dashboard/alerts", {
    params: severity ? { severity } : {},
  });
  return data.data;
}

import apiClient from "./client";

// Module Kho theo Figma "2. Kho", đợt 2A: Tồn kho (06.1), Báo cáo kho (06.4), Tổng quan kho (01.1).

export interface KhoWarehouse {
  id: number;
  code: string;
  name: string;
  is_central: boolean;
  branch_id: number | null;
}

export type KhoItemType = "THUOC" | "TPCN" | "VATTU";
export type KhoStockStatus = "low" | "near_expiry" | "expired";

export interface KhoStockRow {
  stock_id: string;
  drug_id: string;
  drug_code: string | null;
  drug_name: string;
  generic_name: string | null;
  strength: string | null;
  item_type: KhoItemType | string;
  unit: string | null;
  pack_unit: string | null;
  pack_factor: number;
  qty_pack_text: string;
  quantity: number;
  reserved: number;
  warehouse_id: number | null;
  warehouse_code: string | null;
  warehouse_name: string | null;
  lot: string;
  expiry_date: string | null;
  days_to_expiry: number;
  min_stock: number;
  drug_total: number;
  is_low: boolean;
  is_near_expiry: boolean;
  is_expired: boolean;
  status: "QUA_HAN" | "HET_HANG" | "SAP_HET_HAN" | "TON_THAP" | "CO_HANG";
  unit_cost: number;
  in_qty: number | null;
  out_qty: number | null;
}

export interface KhoStockPage {
  warehouse_label: string;
  warehouses: KhoWarehouse[];
  summary: { low_stock: number; near_expiry: number; expired: number };
  lots: string[];
  items: KhoStockRow[];
  total: number;
}

export interface KhoStockParams {
  warehouse_id?: number;
  q?: string;
  item_type?: string;
  lot?: string;
  status?: KhoStockStatus;
  from?: string;
  to?: string;
}

export interface KhoColumn {
  key: string;
  label: string;
  numeric: boolean;
}

export type KhoRow = Record<string, string | number | null>;

export interface KhoTable {
  title: string;
  subtitle: string;
  columns: KhoColumn[];
  rows: KhoRow[];
  totals: KhoRow | null;
}

export interface KhoDashboardCard {
  key: string;
  title: string;
  count: number | null;
  error: string | null;
  href: string;
  table: KhoTable | null;
}

export interface KhoDashboard {
  warehouse_label: string;
  cards: KhoDashboardCard[];
}

export type KhoReportType = "stock-card" | "inout" | "below-min" | "controlled" | "in-transit";

export interface KhoReportParams {
  warehouse_id?: number;
  from?: string;
  to?: string;
  item_type?: string;
  by_lot?: boolean;
  drug?: string;
  lot?: string;
}

function clean<T extends object>(p: T): Partial<T> {
  return Object.fromEntries(
    Object.entries(p).filter(([, v]) => v !== undefined && v !== null && v !== "")
  ) as Partial<T>;
}

export async function listKhoWarehouses(): Promise<KhoWarehouse[]> {
  const res = await apiClient.get<{ data: KhoWarehouse[] }>("/pharmacy/kho/warehouses");
  return res.data.data ?? [];
}

export async function getKhoStock(params: KhoStockParams): Promise<KhoStockPage> {
  const res = await apiClient.get<{ data: KhoStockPage }>("/pharmacy/kho/stock", { params: clean(params) });
  return res.data.data;
}

export async function getKhoDashboard(warehouse_id?: number): Promise<KhoDashboard> {
  const res = await apiClient.get<{ data: KhoDashboard }>("/pharmacy/kho/dashboard", {
    params: clean({ warehouse_id }),
  });
  return res.data.data;
}

export async function getKhoReport(type: KhoReportType, params: KhoReportParams): Promise<KhoTable> {
  const res = await apiClient.get<{ data: KhoTable }>(`/pharmacy/kho/reports/${type}`, { params: clean(params) });
  return res.data.data;
}

/** Tải file Excel/PDF báo cáo kho về máy. */
export async function exportKhoReport(
  type: KhoReportType,
  params: KhoReportParams,
  format: "xlsx" | "pdf"
): Promise<void> {
  const res = await apiClient.get(`/pharmacy/kho/reports/${type}/export`, {
    params: { ...clean(params), format },
    responseType: "blob",
  });
  const blob = res.data instanceof Blob ? res.data : new Blob([res.data]);
  const disposition = res.headers?.["content-disposition"] as string | undefined;
  const match = disposition?.match(/filename\*?=(?:UTF-8'')?"?([^";]+)"?/i);
  const fileName = match ? decodeURIComponent(match[1]) : `bao-cao-kho-${type}.${format}`;
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

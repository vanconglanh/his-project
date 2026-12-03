import apiClient from "./client";
import type { ApiMeta } from "./types";

/**
 * Module Kho theo Figma — đợt 3 (engine duyệt, PO, GRN).
 * Khớp DTO backend: ProDiabHis.Application.Pharmacy.Approvals.*
 */

export type ApprovalDocType = "PO" | "GRN" | "TRANSFER" | "ADJUSTMENT";

export const DOC_TYPE_LABEL: Record<ApprovalDocType, string> = {
  PO: "Đơn đặt hàng (PO)",
  GRN: "Nhập kho (GRN)",
  TRANSFER: "Chuyển kho",
  ADJUSTMENT: "Điều chỉnh tồn",
};

export interface ApprovalLog {
  action: string;
  actor_name: string | null;
  reason: string | null;
  before_status: string | null;
  after_status: string | null;
  created_at: string;
}

export interface ApprovalItem {
  id: string;
  doc_type: ApprovalDocType;
  doc_type_label: string;
  doc_id: string;
  doc_no: string | null;
  warehouse_label: string | null;
  maker_name: string | null;
  status: string;
  submitted_at: string;
  waiting: string;
  is_overdue: boolean;
  is_mine: boolean;
  can_approve: boolean;
  can_override: boolean;
  decided_by_name: string | null;
  decided_at: string | null;
  is_override: boolean;
  reject_reason: string | null;
}

export interface StockImpactLine {
  warehouse_code: string;
  drug_id: string;
  drug_name: string | null;
  lot_no: string | null;
  expiry_date: string | null;
  quantity: number;
  unit: string | null;
}

export interface ApprovalDetail {
  request: ApprovalItem;
  impact: StockImpactLine[];
  impact_total: number;
  history: ApprovalLog[];
}

export async function listApprovals(params: { doc_type?: string; status?: string }) {
  const { data } = await apiClient.get<{ data: ApprovalItem[]; meta: ApiMeta }>("/pharmacy/approvals", { params: { ...params, page_size: 100 } });
  return data;
}

export async function getApproval(id: string) {
  const { data } = await apiClient.get<{ data: ApprovalDetail }>(`/pharmacy/approvals/${id}`);
  return data.data;
}

export async function decideApproval(id: string, action: "approve" | "override" | "reject", body: { reason?: string; confirmed?: boolean }) {
  const { data } = await apiClient.post<{ data: ApprovalDetail }>(`/pharmacy/approvals/${id}/${action}`, body);
  return data.data;
}

// ─── PO ─────────────────────────────────────────────────────────────────────
export const PO_STATUS_LABEL: Record<string, string> = {
  DRAFT: "Dự thảo",
  PENDING: "Chờ duyệt",
  APPROVED: "Đã duyệt",
  SENT: "Đã gửi NCC",
  PARTIAL: "Nhận một phần",
  RECEIVED: "Đã nhận đủ",
  CANCELLED: "Đã hủy",
};

export interface PoLine {
  id: string;
  drug_id: string;
  drug_code: string | null;
  drug_name: string | null;
  unit: string | null;
  pack_unit: string | null;
  pack_factor: number;
  quantity_ordered: number;
  quantity_received: number;
  unit_price: number;
  amount: number;
}

export interface LinkedDoc {
  id: string;
  doc_no: string;
  status: string;
  date: string | null;
  quantity: number | null;
}

export interface PoDetail {
  id: string;
  order_no: string | null;
  supplier_id: string;
  supplier_name: string | null;
  warehouse_id: number;
  warehouse_code: string | null;
  status: string;
  contract_no: string | null;
  expected_delivery: string | null;
  note: string | null;
  total_amount: number;
  maker_id: string | null;
  maker_name: string | null;
  created_at: string;
  submitted_at: string | null;
  approved_by_name: string | null;
  approved_at: string | null;
  sent_at: string | null;
  reject_reason: string | null;
  items: PoLine[];
  grns: LinkedDoc[];
  history: ApprovalLog[];
  pending_approval_id: string | null;
}

export interface PoListItem {
  id: string;
  order_no: string | null;
  supplier_name: string | null;
  warehouse_code: string | null;
  status: string;
  total_amount: number;
  expected_delivery: string | null;
  maker_name: string | null;
  created_at: string;
}

export interface PoSaveRequest {
  supplier_id: string;
  contract_no?: string | null;
  expected_delivery?: string | null;
  note?: string | null;
  items: Array<{ drug_id: string; quantity_ordered: number; unit_price: number }>;
}

export async function listPo(params: { status?: string; search?: string }) {
  const { data } = await apiClient.get<{ data: PoListItem[]; meta: ApiMeta }>("/pharmacy/po", { params: { ...params, page_size: 100 } });
  return data;
}
export async function getPo(id: string) {
  const { data } = await apiClient.get<{ data: PoDetail }>(`/pharmacy/purchase-orders/${id}`);
  return data.data;
}
export async function savePo(id: string | null, body: PoSaveRequest) {
  const { data } = id
    ? await apiClient.put<{ data: PoDetail }>(`/pharmacy/purchase-orders/${id}`, body)
    : await apiClient.post<{ data: PoDetail }>("/pharmacy/po", body);
  return data.data;
}
export async function poAction(id: string, action: "submit" | "recall" | "mark-sent" | "cancel") {
  const { data } = await apiClient.post<{ data: PoDetail }>(`/pharmacy/purchase-orders/${id}/${action}`);
  return data.data;
}

// ─── GRN ────────────────────────────────────────────────────────────────────
export const GRN_STATUS_LABEL: Record<string, string> = {
  DRAFT: "Dự thảo",
  PENDING: "Chờ duyệt",
  APPROVED: "Đã duyệt",
};

export interface GrnLine {
  id: string;
  line_no: number;
  drug_id: string;
  drug_code: string | null;
  drug_name: string | null;
  unit: string | null;
  pack_unit: string | null;
  unit_kind: "PACK" | "BASE";
  pack_factor: number;
  po_item_id: string | null;
  po_quantity: number | null;
  received_before: number;
  quantity: number;
  base_quantity: number;
  lot_no: string | null;
  manufacture_date: string | null;
  expiry_date: string | null;
  unit_price: number;
  vat_percent: number;
  amount: number;
  vat_amount: number;
  total_amount: number;
  difference: number | null;
  diff_reason: string | null;
  sale_price: number | null;
  note: string | null;
  line_error: string | null;
  lot_warning: string | null;
}

export interface GrnDetail {
  id: string;
  grn_no: string | null;
  status: string;
  warehouse_id: number | null;
  warehouse_code: string | null;
  purchase_order_id: string | null;
  po_no: string | null;
  supplier_id: string | null;
  supplier_name: string | null;
  received_date: string | null;
  invoice_no: string | null;
  invoice_series: string | null;
  invoice_date: string | null;
  contract_no: string | null;
  outside_po_reason: string | null;
  note: string | null;
  amount: number;
  vat_amount: number;
  total_amount: number;
  maker_id: string | null;
  maker_name: string | null;
  created_at: string;
  submitted_at: string | null;
  approved_by_name: string | null;
  approved_at: string | null;
  printed_at: string | null;
  reject_reason: string | null;
  items: GrnLine[];
  history: ApprovalLog[];
  pending_approval_id: string | null;
  can_submit: boolean;
}

export interface GrnListItem {
  id: string;
  grn_no: string | null;
  status: string;
  warehouse_code: string | null;
  po_no: string | null;
  supplier_name: string | null;
  received_date: string | null;
  invoice_no: string | null;
  total_amount: number;
  line_count: number;
  maker_name: string | null;
  created_at: string;
  outside_po: boolean;
}

export interface GrnLineRequest {
  drug_id: string;
  po_item_id?: string | null;
  unit_kind: "PACK" | "BASE";
  quantity: number;
  lot_no?: string | null;
  manufacture_date?: string | null;
  expiry_date?: string | null;
  unit_price: number;
  vat_percent: number;
  sale_price?: number | null;
  diff_reason?: string | null;
  note?: string | null;
}

export interface GrnSaveRequest {
  purchase_order_id?: string | null;
  supplier_id?: string | null;
  received_date?: string | null;
  invoice_no?: string | null;
  invoice_series?: string | null;
  invoice_date?: string | null;
  contract_no?: string | null;
  outside_po_reason?: string | null;
  note?: string | null;
  items: GrnLineRequest[];
}

export interface LotSuggestion {
  lot_no: string;
  expiry_date: string | null;
  quantity: number;
  warehouse_code: string | null;
}

export async function listGrn(params: { status?: string; search?: string; purchase_order_id?: string }) {
  const { data } = await apiClient.get<{ data: GrnListItem[]; meta: ApiMeta }>("/pharmacy/grns", { params: { ...params, page_size: 100 } });
  return data;
}
export async function getGrn(id: string) {
  const { data } = await apiClient.get<{ data: GrnDetail }>(`/pharmacy/grns/${id}`);
  return data.data;
}
export async function saveGrn(id: string | null, body: GrnSaveRequest) {
  const { data } = id
    ? await apiClient.put<{ data: GrnDetail }>(`/pharmacy/grns/${id}`, body)
    : await apiClient.post<{ data: GrnDetail }>("/pharmacy/grns", body);
  return data.data;
}
export async function grnAction(id: string, action: "submit" | "recall" | "mark-printed" | "delete") {
  const { data } = await apiClient.post<{ data: GrnDetail }>(`/pharmacy/grns/${id}/${action}`);
  return data.data;
}
export async function lotSuggestions(drugId: string, warehouseId?: number | null) {
  const { data } = await apiClient.get<{ data: LotSuggestion[] }>("/pharmacy/lot-suggestions", {
    params: { drug_id: drugId, warehouse_id: warehouseId ?? undefined },
  });
  return data.data;
}

/** Lấy message lỗi tiếng Việt từ envelope backend. */
export function apiErrorMessage(e: unknown, fallback = "Thao tác thất bại"): string {
  const err = e as { response?: { data?: { error?: { message?: string } } } };
  return err?.response?.data?.error?.message ?? fallback;
}

// ─── Chuyển kho theo kho (đợt 4, K-302..K-304) ───────────────────────────────
export const WH_TRANSFER_STATUS_LABEL: Record<string, string> = {
  DRAFT: "Dự thảo",
  PENDING_APPROVAL: "Chờ duyệt",
  APPROVED: "Đã duyệt",
  IN_TRANSIT: "Đang chuyển",
  RECEIVED: "Đã nhận",
  PARTIALLY_RECEIVED: "Nhận thiếu",
  REJECTED: "Từ chối",
  CLOSED: "Đã đóng",
  CANCELLED: "Đã hủy",
};

export interface WhTransferLine {
  id: string;
  drug_id: string;
  drug_code: string | null;
  drug_name: string | null;
  unit: string | null;
  pack_unit: string | null;
  pack_factor: number;
  lot_no: string | null;
  expiry_date: string | null;
  from_stock: number;
  quantity: number;
  qty_shipped: number;
  qty_received: number;
  receive_diff_reason: string | null;
  line_error: string | null;
}

export interface WhTransferDetail {
  id: string;
  transfer_no: string;
  status: string;
  from_warehouse_id: number | null;
  from_warehouse_code: string | null;
  to_warehouse_id: number | null;
  to_warehouse_code: string | null;
  from_label: string | null;
  to_label: string | null;
  is_legacy: boolean;
  reason: string | null;
  request_id: string | null;
  request_no: string | null;
  maker_id: string | null;
  maker_name: string | null;
  created_at: string;
  submitted_at: string | null;
  approved_by_name: string | null;
  approved_at: string | null;
  shipped_at: string | null;
  received_by_name: string | null;
  received_at: string | null;
  receive_note: string | null;
  reject_reason: string | null;
  items: WhTransferLine[];
  history: ApprovalLog[];
  pending_approval_id: string | null;
  can_submit: boolean;
}

export interface WhTransferListItem {
  id: string;
  transfer_no: string;
  status: string;
  from_label: string | null;
  to_label: string | null;
  is_legacy: boolean;
  request_no: string | null;
  total_qty: number;
  maker_name: string | null;
  created_at: string;
}

export interface WarehouseLot {
  lot_no: string;
  expiry_date: string | null;
  quantity: number;
  is_expired: boolean;
  pack_unit: string | null;
  pack_factor: number;
}

export interface WhTransferSaveRequest {
  from_warehouse_id: number;
  to_warehouse_id: number;
  reason?: string | null;
  request_id?: string | null;
  items: Array<{ drug_id: string; lot_no: string; quantity: number; note?: string | null }>;
}

export async function listWhTransfers(params: { status?: string; warehouse_id?: number }) {
  const { data } = await apiClient.get<{ data: WhTransferListItem[]; meta: ApiMeta }>("/pharmacy/warehouse-transfers", { params: { ...params, page_size: 100 } });
  return data;
}
export async function getWhTransfer(id: string) {
  const { data } = await apiClient.get<{ data: WhTransferDetail }>(`/pharmacy/warehouse-transfers/${id}`);
  return data.data;
}
export async function saveWhTransfer(id: string | null, body: WhTransferSaveRequest) {
  const { data } = id
    ? await apiClient.put<{ data: WhTransferDetail }>(`/pharmacy/warehouse-transfers/${id}`, body)
    : await apiClient.post<{ data: WhTransferDetail }>("/pharmacy/warehouse-transfers", body);
  return data.data;
}
export async function whTransferAction(id: string, action: "submit" | "recall" | "cancel") {
  const { data } = await apiClient.post<{ data: WhTransferDetail }>(`/pharmacy/warehouse-transfers/${id}/${action}`);
  return data.data;
}
export async function receiveWhTransfer(id: string, body: { items: Array<{ item_id: string; qty_received: number; reason?: string | null }>; note?: string | null }) {
  const { data } = await apiClient.post<{ data: WhTransferDetail }>(`/pharmacy/warehouse-transfers/${id}/receive`, body);
  return data.data;
}
export async function listWarehouseLots(warehouseId: number, drugId: string) {
  const { data } = await apiClient.get<{ data: WarehouseLot[] }>("/pharmacy/warehouse-lots", { params: { warehouse_id: warehouseId, drug_id: drugId } });
  return data.data;
}

// ─── Yêu cầu xin hàng (K-301) ─────────────────────────────────────────────────
export const STOCK_REQUEST_STATUS_LABEL: Record<string, string> = {
  DRAFT: "Dự thảo",
  SUBMITTED: "Đã gửi",
  PARTIAL: "Đã chuyển một phần",
  FULFILLED: "Đã chuyển đủ",
  REJECTED: "Từ chối",
};

export interface StockRequestLine {
  id: string;
  drug_id: string;
  drug_code: string | null;
  drug_name: string | null;
  unit: string | null;
  pack_unit: string | null;
  pack_factor: number;
  min_stock: number | null;
  qty_requested: number;
  qty_transferred: number;
  requesting_stock: number;
  supplying_stock: number;
}

export interface StockRequestDetail {
  id: string;
  request_no: string;
  status: string;
  requesting_warehouse_id: number;
  requesting_warehouse_code: string | null;
  supplying_warehouse_id: number;
  supplying_warehouse_code: string | null;
  need_by: string | null;
  note: string | null;
  reject_reason: string | null;
  maker_id: string | null;
  maker_name: string | null;
  created_at: string;
  submitted_at: string | null;
  decided_at: string | null;
  items: StockRequestLine[];
  transfers: WhTransferListItem[];
}

export interface StockRequestListItem {
  id: string;
  request_no: string;
  status: string;
  requesting_warehouse_code: string | null;
  supplying_warehouse_code: string | null;
  summary: string | null;
  qty_requested: number;
  qty_transferred: number;
  need_by: string | null;
  maker_name: string | null;
  created_at: string;
  reject_reason: string | null;
}

export interface StockRequestSaveRequest {
  requesting_warehouse_id: number;
  need_by?: string | null;
  note?: string | null;
  items: Array<{ drug_id: string; qty_requested: number; note?: string | null }>;
}

export async function listStockRequests(params: { status?: string }) {
  const { data } = await apiClient.get<{ data: StockRequestListItem[]; meta: ApiMeta }>("/pharmacy/stock-requests", { params: { ...params, page_size: 100 } });
  return data;
}
export async function getStockRequest(id: string) {
  const { data } = await apiClient.get<{ data: StockRequestDetail }>(`/pharmacy/stock-requests/${id}`);
  return data.data;
}
export async function saveStockRequest(id: string | null, body: StockRequestSaveRequest) {
  const { data } = id
    ? await apiClient.put<{ data: StockRequestDetail }>(`/pharmacy/stock-requests/${id}`, body)
    : await apiClient.post<{ data: StockRequestDetail }>("/pharmacy/stock-requests", body);
  return data.data;
}
export async function submitStockRequest(id: string) {
  const { data } = await apiClient.post<{ data: StockRequestDetail }>(`/pharmacy/stock-requests/${id}/submit`);
  return data.data;
}
export async function rejectStockRequest(id: string, reason: string) {
  const { data } = await apiClient.post<{ data: StockRequestDetail }>(`/pharmacy/stock-requests/${id}/reject`, { reason });
  return data.data;
}
export async function createTransferFromRequest(id: string) {
  const { data } = await apiClient.post<{ data: string }>(`/pharmacy/stock-requests/${id}/create-transfer`);
  return data.data;
}

// ─── Đợt 5: kiểm kê + phiếu điều chỉnh (K-501) ──────────────────────────────
export const STOCKTAKE_STATUS_LABEL: Record<string, string> = {
  DRAFT: "Đang kiểm",
  PENDING_APPROVAL: "Chờ duyệt điều chỉnh",
  APPROVED: "Đã điều chỉnh",
  CANCELLED: "Đã hủy",
  COMPLETED: "Hoàn tất (cũ)",
};

export interface StocktakeLine {
  id: string;
  drug_id: string;
  drug_code: string | null;
  drug_name: string | null;
  unit: string | null;
  lot_no: string | null;
  expiry_date: string | null;
  system_qty: number;
  counted_qty: number | null;
  difference: number | null;
  unit_cost: number | null;
  reason: string | null;
  line_error: string | null;
}

export interface StocktakeDetail {
  id: string;
  code: string;
  adjust_no: string | null;
  status: string;
  warehouse_id: number | null;
  warehouse_code: string | null;
  warehouse_name: string | null;
  stocktake_date: string;
  note: string | null;
  maker_id: string | null;
  maker_name: string | null;
  created_at: string;
  submitted_at: string | null;
  approved_by_name: string | null;
  approved_at: string | null;
  reject_reason: string | null;
  pending_approval_id: string | null;
  line_count: number;
  counted_lines: number;
  diff_lines: number;
  diff_value: number;
  can_submit: boolean;
  items: StocktakeLine[];
  history: ApprovalLog[];
}

export interface StocktakeListItem {
  id: string;
  code: string;
  adjust_no: string | null;
  status: string;
  warehouse_id: number | null;
  warehouse_code: string | null;
  stocktake_date: string;
  line_count: number;
  diff_lines: number;
  diff_value: number;
  maker_name: string | null;
  created_at: string;
  approved_at: string | null;
  note: string | null;
}

export async function listStocktakes(params: { status?: string; warehouse_id?: number }) {
  const { data } = await apiClient.get<{ data: StocktakeListItem[]; meta: ApiMeta }>("/pharmacy/stocktakes", { params: { ...params, page_size: 100 } });
  return data;
}
export async function getStocktake(id: string) {
  const { data } = await apiClient.get<{ data: StocktakeDetail }>(`/pharmacy/stocktakes/${id}`);
  return data.data;
}
export async function createStocktake(body: { warehouse_id: number; note?: string | null }) {
  const { data } = await apiClient.post<{ data: StocktakeDetail }>("/pharmacy/stocktakes", body);
  return data.data;
}
export async function updateStocktake(id: string, body: { note?: string | null; items: Array<{ item_id: string; counted_qty: number | null; reason?: string | null }> }) {
  const { data } = await apiClient.put<{ data: StocktakeDetail }>(`/pharmacy/stocktakes/${id}`, body);
  return data.data;
}
export async function stocktakeAction(id: string, action: "submit" | "recall" | "cancel") {
  const { data } = await apiClient.post<{ data: StocktakeDetail }>(`/pharmacy/stocktakes/${id}/${action}`);
  return data.data;
}

// ─── In phieu kho (PDF, co tieu de phong kham) ─────────────────────────────
export type KhoPrintKind = "purchase-orders" | "grns" | "warehouse-transfers" | "stocktakes";

/** Tai PDF phieu va mo tab moi de in; trinh duyet chan popup thi tai file ve. */
export async function printKhoDoc(kind: KhoPrintKind, id: string): Promise<void> {
  const res = await apiClient.get(`/pharmacy/${kind}/${id}/pdf`, { responseType: "blob" });
  const blob = res.data instanceof Blob ? res.data : new Blob([res.data], { type: "application/pdf" });
  const url = URL.createObjectURL(new Blob([blob], { type: "application/pdf" }));
  const win = window.open(url, "_blank");
  if (!win) {
    const a = document.createElement("a");
    a.href = url;
    a.download = `${kind}-${id}.pdf`;
    document.body.appendChild(a);
    a.click();
    a.remove();
  }
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

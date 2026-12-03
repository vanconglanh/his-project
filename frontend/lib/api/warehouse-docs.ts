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

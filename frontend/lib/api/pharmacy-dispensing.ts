import apiClient from "./client";
import type { ApiResponse, ApiMeta } from "./types";

// ─── Types ────────────────────────────────────────────────────────────────────

export interface DispenseQueueItem {
  prescription_id: string;
  prescription_code: string;
  patient_id: string;
  patient_name: string;
  /** BM-82: Mã bệnh nhân (BN00001) — hiển thị trên thẻ hàng chờ */
  patient_code?: string;
  doctor_name: string;
  signed_at: string;
  items_count: number;
  total_amount: number;
  is_bhyt: boolean;
  status?: string;
  /** HIS-049: SAN_SANG phát được | CHO_KY bác sĩ chưa ký số (vẫn hiện để dược sĩ biết) */
  queue_state?: "SAN_SANG" | "CHO_KY" | "KHONG_CAN_PHAT";
  /** Số dòng Không thu (không phát) */
  no_charge_count?: number;
  created_at?: string | null;
  /** K-403: THUOC | TPCN */
  rx_kind?: "THUOC" | "TPCN";
}

/** K-406: lô gợi ý theo từng dòng đơn */
export interface DispenseLotView {
  stock_id: string;
  batch_no: string;
  expiry_date: string;
  available: number;
  unit_cost: number;
  locked: boolean;
  lock_reason?: string | null;
}
export interface DispenseLotPick { stock_id: string; batch_no: string; quantity: number }
export interface DispenseLineOptions {
  prescription_item_id: string;
  drug_id?: string | null;
  drug_name: string;
  unit?: string | null;
  quantity: number;
  charge_status: "CHARGE" | "NO_CHARGE";
  off_catalog: boolean;
  lots: DispenseLotView[];
  suggested_picks: DispenseLotPick[];
  shortage: number;
}
export interface DispenseBatchOptions { prescription_id: string; status: string; lines: DispenseLineOptions[] }

export async function getDispenseBatchOptions(prescriptionId: string): Promise<DispenseBatchOptions> {
  const { data } = await apiClient.get<ApiResponse<DispenseBatchOptions>>(`/pharmacy/dispense/${prescriptionId}/batch-options`);
  return data.data;
}

export interface DispenseRequest {
  warehouse_id: string;
  note?: string;
  items: Array<{
    prescription_item_id: string;
    batch_picks: Array<{
      batch_no: string;
      quantity: number;
    }>;
  }>;
}

export interface DispenseRecordResponse {
  id: string;
  tenant_id: string;
  prescription_id: string;
  warehouse_id: string;
  dispensed_at: string;
  dispensed_by: string;
  dispensed_by_name: string;
  status: "DISPENSED" | "REJECTED" | "RETURNED" | "PARTIAL";
  note?: string;
  items: Array<{
    id: string;
    prescription_item_id: string;
    drug_id: string;
    drug_name: string;
    batch_no: string;
    expiry_date: string;
    quantity: number;
    unit_cost: number;
    line_amount: number;
  }>;
  total_amount: number;
}

// ─── API calls ────────────────────────────────────────────────────────────────

export async function getDispenseQueue(params?: {
  warehouse_id?: string;
  q?: string;
  page?: number;
  page_size?: number;
}): Promise<{ data: DispenseQueueItem[]; meta: ApiMeta }> {
  const { data } = await apiClient.get<{ data: DispenseQueueItem[]; meta: ApiMeta }>(
    "/pharmacy/dispense/queue",
    { params }
  );
  return data;
}

export async function dispensePrescription(
  prescriptionId: string,
  body: DispenseRequest
): Promise<DispenseRecordResponse> {
  const { data } = await apiClient.post<ApiResponse<DispenseRecordResponse>>(
    `/pharmacy/dispense/${prescriptionId}`,
    body
  );
  return data.data;
}

export async function rejectDispense(id: string, reason: string): Promise<DispenseRecordResponse> {
  const { data } = await apiClient.post<ApiResponse<DispenseRecordResponse>>(
    `/pharmacy/dispense/${id}/reject`,
    { reason }
  );
  return data.data;
}

export async function returnDispense(
  id: string,
  body: { reason: string; items: Array<{ dispense_item_id: string; quantity: number }> }
): Promise<DispenseRecordResponse> {
  const { data } = await apiClient.post<ApiResponse<DispenseRecordResponse>>(
    `/pharmacy/dispense/${id}/return`,
    body
  );
  return data.data;
}

export async function listDispenseHistory(params?: {
  patient_id?: string;
  from_date?: string;
  to_date?: string;
  status?: string;
  page?: number;
  page_size?: number;
}): Promise<{ data: DispenseRecordResponse[]; meta: ApiMeta }> {
  const { data } = await apiClient.get<{ data: DispenseRecordResponse[]; meta: ApiMeta }>(
    "/pharmacy/dispense/history",
    { params }
  );
  return data;
}

export async function printDispenseReceipt(id: string): Promise<void> {
  // BUG FIX (QC print-button audit 2026-09-02): window.open() không gửi Bearer
  // token (API dùng JWT trong localStorage, không phải cookie) -> luôn 401.
  const url = `${apiClient.defaults.baseURL}/pharmacy/dispense/${id}/receipt-pdf`;
  const { printPdfBlob } = await import("@/lib/utils/printPdfBlob");
  await printPdfBlob(url);
}

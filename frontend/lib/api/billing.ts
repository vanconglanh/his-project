import apiClient from "./client";
import type { ApiMeta } from "./types";

// ─── Types ────────────────────────────────────────────────────────────────────

export type BillingStatus =
  | "DRAFT"
  | "FINALIZED"
  | "PARTIAL_PAID"
  | "PAID"
  | "VOID";

export type BillingItemType =
  | "SERVICE"
  | "DRUG"
  | "PROCEDURE"
  | "LAB"
  | "RAD"
  | "PACKAGE"
  | "OTHER";

export type PayerType = "SELF" | "BHYT" | "MIXED";

export interface BillingItem {
  id: string;
  type: BillingItemType;
  ref_id: string | null;
  code: string;
  name: string;
  quantity: number;
  unit_price: number;
  vat_rate: 0 | 5 | 8 | 10;
  discount_percent: number;
  line_total: number;
  bhyt_applicable: boolean;
  bhyt_amount: number;
  is_exam_fee?: boolean;
  covered_by_subscription_id?: string | null;
  adjust_reason?: string | null;
  /** HIS-014: giam theo so tien tren dong (migration 9254). */
  discount_amount?: number;
}

/** HIS-014: thu ngan giam gia / mien phi 1 dong. */
export interface AdjustBillingItemBody {
  mode: "PERCENT" | "AMOUNT" | "FREE" | "RESET";
  value?: number | null;
  reason: string;
}

export type BillingDiscountGroup = "EXAM" | "SERVICE" | "LAB" | "RAD" | "DRUG";

/** HIS-014: giam gia theo nhom danh muc. */
export interface DiscountBillingGroupBody {
  group: BillingDiscountGroup;
  mode: "PERCENT" | "AMOUNT";
  value: number;
  reason: string;
}

export interface AdjustExamFeeBody {
  exam_service_id?: string | null;
  unit_price?: number | null;
  discount_percent?: number | null;
  reason: string;
}

export interface BillingResponse {
  id: string;
  tenant_id: string;
  encounter_id: string | null;
  patient_id: string;
  patient_summary: {
    full_name: string;
    dob: string;
    gender: string;
    phone: string;
    bhyt_card_no_masked: string | null;
  };
  bill_no: string;
  items: BillingItem[];
  subtotal: number;
  vat_total: number;
  discount_amount: number;
  bhyt_amount: number;
  patient_payable: number;
  paid_amount: number;
  balance: number;
  status: BillingStatus;
  payment_due_date: string | null;
  payer: PayerType;
  note: string | null;
  created_at: string;
  created_by: string;
  finalized_at: string | null;
  void_reason: string | null;
}

export interface BillingListParams {
  status?: BillingStatus;
  patient_id?: string;
  encounter_id?: string;
  from_date?: string;
  to_date?: string;
  payer?: PayerType;
  page?: number;
  page_size?: number;
}

export interface BillingListResponse {
  data: BillingResponse[];
  meta: ApiMeta;
}

export interface BillingItemUpsert {
  type: BillingItemType;
  ref_id?: string | null;
  code?: string;
  name: string;
  quantity: number;
  unit_price: number;
  vat_rate?: number;
  discount_percent?: number;
  bhyt_applicable?: boolean;
}

export interface PendingEncounter {
  encounter_id: string;
  patient_code: string;
  patient_name: string;
  doctor_name: string;
  has_exam: boolean;
  has_lab: boolean;
  has_rad: boolean;
  has_drug: boolean;
  estimated_total: number;
  created_at: string;
}

export interface PendingEncounterListParams {
  branch_id?: string;
  date?: string;
}

export interface PendingEncounterListResponse {
  data: PendingEncounter[];
  meta: ApiMeta;
}

// ─── API ──────────────────────────────────────────────────────────────────────

export async function listBillings(params?: BillingListParams): Promise<BillingListResponse> {
  const { data } = await apiClient.get<BillingListResponse>("/billings", { params });
  return data;
}

export async function getBilling(id: string): Promise<BillingResponse> {
  const { data } = await apiClient.get<{ data: BillingResponse }>(`/billings/${id}`);
  return data.data;
}

export async function createBilling(body: {
  encounter_id: string;
  include_dispensing?: boolean;
  payer?: PayerType;
  note?: string;
}): Promise<BillingResponse> {
  const { data } = await apiClient.post<{ data: BillingResponse }>("/billings", body);
  return data.data;
}

export async function updateBilling(id: string, body: {
  note?: string;
  discount_amount?: number;
  payment_due_date?: string;
}): Promise<BillingResponse> {
  const { data } = await apiClient.put<{ data: BillingResponse }>(`/billings/${id}`, body);
  return data.data;
}

export async function addBillingItem(id: string, item: BillingItemUpsert): Promise<BillingResponse> {
  const { data } = await apiClient.post<{ data: BillingResponse }>(`/billings/${id}/items`, item);
  return data.data;
}

export async function removeBillingItem(itemId: string): Promise<void> {
  await apiClient.delete(`/billings/items/${itemId}`);
}

export async function finalizeBilling(id: string): Promise<BillingResponse> {
  const { data } = await apiClient.post<{ data: BillingResponse }>(`/billings/${id}/finalize`);
  return data.data;
}

export async function voidBilling(id: string, reason: string): Promise<BillingResponse> {
  const { data } = await apiClient.post<{ data: BillingResponse }>(`/billings/${id}/void`, { reason });
  return data.data;
}

export async function applyBhyt(id: string, body: {
  bhyt_card_no: string;
  copay_rate: 80 | 95 | 100;
  right_route?: "DUNG_TUYEN" | "TRAI_TUYEN" | "CAP_CUU";
}): Promise<BillingResponse> {
  const { data } = await apiClient.post<{ data: BillingResponse }>(`/billings/${id}/apply-bhyt`, body);
  return data.data;
}

/** BM-95 — áp mã voucher vào hoá đơn DRAFT; trả hoá đơn đã cập nhật. */
export async function applyVoucher(id: string, code: string): Promise<BillingResponse> {
  const { data } = await apiClient.post<{ data: BillingResponse }>(`/billings/${id}/apply-voucher`, { code });
  return data.data;
}

/** Thu ngân điều chỉnh dòng phí khám (đổi loại khám / sửa đơn giá / giảm giá %) kèm lý do. */
export async function adjustExamFee(id: string, body: AdjustExamFeeBody): Promise<BillingResponse> {
  const { data } = await apiClient.post<{ data: BillingResponse }>(`/billings/${id}/exam-fee/adjust`, body);
  return data.data;
}

export async function adjustBillingItem(id: string, itemId: string, body: AdjustBillingItemBody): Promise<BillingResponse> {
  const { data } = await apiClient.post<{ data: BillingResponse }>(`/billings/${id}/items/${itemId}/adjust`, body);
  return data.data;
}

export async function discountBillingGroup(id: string, body: DiscountBillingGroupBody): Promise<BillingResponse> {
  const { data } = await apiClient.post<{ data: BillingResponse }>(`/billings/${id}/discount-group`, body);
  return data.data;
}

/** BUG-F01— liệt kê lượt khám có dịch vụ nhưng CHƯA lập hoá đơn, phục vụ màn "Hàng chờ thu ngân". */
export async function listPendingEncounters(params?: PendingEncounterListParams): Promise<PendingEncounterListResponse> {
  const { data } = await apiClient.get<PendingEncounterListResponse>("/billings/pending-encounters", { params });
  return data;
}

export async function getBillingsByEncounter(encounterId: string): Promise<BillingResponse[]> {
  const { data } = await apiClient.get<{ data: BillingResponse[] }>(`/billings/encounter/${encounterId}`);
  return data.data;
}

/** FR-911 H-9 — QR VietQR động theo số tiền phải thu THẬT SỰ của hoá đơn (server tự tính). */
export interface DynamicBillingQrResponse {
  billing_id: string;
  amount: number;
  qr_payload: string;
  qr_payload_image_base64: string;
  qr_url: string | null;
  transaction_ref: string;
}

export async function generateDynamicBillingQr(id: string): Promise<DynamicBillingQrResponse> {
  const { data } = await apiClient.post<{ data: DynamicBillingQrResponse }>(`/billings/${id}/qr-dynamic`);
  return data.data;
}

export async function printBillingPdf(id: string): Promise<void> {
  // BUG FIX (QC print-button audit 2026-09-02): window.open() không gửi Bearer
  // token (API dùng JWT trong localStorage, không phải cookie) -> luôn 401.
  const url = `${apiClient.defaults.baseURL}/billings/${id}/pdf`;
  const { printPdfBlob } = await import("@/lib/utils/printPdfBlob");
  await printPdfBlob(url);
}

/** BM-126: in PHIẾU THU TẠM theo hoá đơn (số tiền tạm phải thu), kể cả khi chưa thanh toán. Endpoint POST. */
export async function printProvisionalReceiptPdf(id: string): Promise<void> {
  const url = `${apiClient.defaults.baseURL}/billings/${id}/provisional-receipt`;
  const { printPdfBlob } = await import("@/lib/utils/printPdfBlob");
  await printPdfBlob(url, "POST");
}

/** In BẢNG KÊ CHI PHÍ (A5) theo hoá đơn. Endpoint POST. */
export async function printCostStatementPdf(id: string): Promise<void> {
  const url = `${apiClient.defaults.baseURL}/billings/${id}/cost-statement`;
  const { printPdfBlob } = await import("@/lib/utils/printPdfBlob");
  await printPdfBlob(url, "POST");
}

// ─── K-404/K-405: dòng kê đơn (nhóm Thuốc/TPCN) — Không thu / Thu lại ─────────
export interface RxChargeLine {
  prescription_item_id: string;
  prescription_id: string;
  group: "THUOC" | "TPCN";
  drug_id?: string | null;
  name: string;
  unit?: string | null;
  quantity: number;
  unit_price: number;
  amount: number;
  charged: boolean;
  no_charge_reason?: string | null;
  stock_label: "CO_TRONG_KHO" | "SAP_HET" | "HET_HANG" | "CHUA_RO" | "NGOAI_KHO";
  stock_on_hand?: number | null;
  prescription_status: string;
}
export interface RxChargeGroupTotal { group: string; label: string; charged_total: number; charged_count: number; no_charge_count: number }
export interface RxCharges {
  encounter_id: string;
  lines: RxChargeLine[];
  totals: { groups: RxChargeGroupTotal[]; grand_total: number; no_charge_total: number };
}

export async function getEncounterRxCharges(encounterId: string): Promise<RxCharges> {
  const { data } = await apiClient.get<{ data: RxCharges }>(`/billings/encounters/${encounterId}/rx-charges`);
  return data.data;
}

export async function setEncounterRxCharge(
  encounterId: string,
  body: { item_ids?: string[]; group?: string; charge: boolean; reason?: string },
): Promise<RxCharges> {
  const { data } = await apiClient.put<{ data: RxCharges }>(`/billings/encounters/${encounterId}/rx-charges`, body);
  return data.data;
}

// ─── K-407: Bán lẻ TPCN → hoá đơn nháp ─────────────────────────────────────────
export async function retailCheckout(body: { patient_id: string; items: Array<{ drug_id: string; packs: number }>; note?: string }): Promise<{ id: string; bill_no?: string | null }> {
  const { data } = await apiClient.post<{ data: { id: string; bill_no?: string | null } }>("/billings/retail", body);
  return data.data;
}

// ─── K-404/K-405: hoá đơn gộp 4 nhóm (Phí khám, Chỉ định, Thuốc, TPCN) ─────────
export type InvoiceGroup = "PHI_KHAM" | "CHI_DINH" | "THUOC" | "TPCN";
export interface EncounterInvoiceLine {
  id: string;
  group: InvoiceGroup;
  source: "SERVICE" | "RX";
  name: string;
  unit?: string | null;
  quantity: number;
  unit_price: number;
  amount: number;
  charged: boolean;
  no_charge_reason?: string | null;
  stock_label?: RxChargeLine["stock_label"] | null;
  stock_on_hand?: number | null;
  prescription_status?: string | null;
  awaiting_dispense: boolean;
}
export interface EncounterInvoicePreview {
  encounter_id: string;
  lines: EncounterInvoiceLine[];
  totals: RxCharges["totals"];
  awaiting_dispense_total: number;
  billing?: { id: string; bill_no?: string | null; status: string; patient_payable: number; paid_amount: number; balance: number } | null;
}
export async function getEncounterInvoicePreview(encounterId: string): Promise<EncounterInvoicePreview> {
  const { data } = await apiClient.get<{ data: EncounterInvoicePreview }>(`/billings/encounters/${encounterId}/invoice-preview`);
  return data.data;
}

export interface EncounterPaymentStatus { encounter_id: string; unpaid: boolean; outstanding: number; billing_id?: string | null; billing_status?: string | null }
export async function getEncounterPaymentStatus(encounterId: string): Promise<EncounterPaymentStatus> {
  const { data } = await apiClient.get<{ data: EncounterPaymentStatus }>(`/billings/encounters/${encounterId}/payment-status`);
  return data.data;
}

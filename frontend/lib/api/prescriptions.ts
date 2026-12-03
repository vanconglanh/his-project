import apiClient from "./client";
import type { ApiResponse, ApiMeta } from "./types";

// ─── Types ────────────────────────────────────────────────────────────────────

export type PrescriptionStatus =
  | "DRAFT"
  | "SIGNED"
  | "SUBMITTED_DTQG"
  | "DISPENSED"
  | "PARTIAL_DISPENSED"
  | "CANCELLED";

export type DtqgStatus = "NONE" | "PENDING" | "SUBMITTED" | "ACCEPTED" | "REJECTED";

export type RouteEnum = "ORAL" | "IV" | "IM" | "SC" | "TOP" | "INH" | "OPH" | "OTIC" | "NAS" | "REC" | "OTHER";

export type DdiSeverity = "MINOR" | "MODERATE" | "MAJOR" | "CONTRAINDICATED";

export interface DdiWarning {
  drug1_id: string;
  drug1_name: string;
  drug2_id: string;
  drug2_name: string;
  severity: DdiSeverity;
  description: string;
  evidence_level: "A" | "B" | "C";
}

export interface PrescriptionItemRequest {
  drug_id: string;
  dosage: string;
  frequency: string;
  route: RouteEnum;
  duration_days: number;
  quantity: number;
  instructions?: string;
  // BM-32: liều dùng theo từng buổi (sáng/trưa/chiều/tối) + cách dùng riêng.
  // Optional để tương thích ngược, nhưng UI mới luôn gửi kèm các trường này.
  morning_dose?: number | null;
  noon_dose?: number | null;
  afternoon_dose?: number | null;
  evening_dose?: number | null;
  cach_dung?: string | null;
}

export interface PrescriptionItemResponse extends PrescriptionItemRequest {
  id: string;
  drug_name: string;
  strength: string;
  unit: string;
  dose_unit?: string | null;
  is_manual_quantity?: boolean;
  unit_price?: number;
  line_total?: number;
  generic_name?: string | null;
  batch_dispensed?: Array<{ batch_no: string; quantity: number }>;
}

export interface PrescriptionResponse {
  id: string;
  tenant_id: string;
  encounter_id: string;
  patient_id: string;
  patient_summary: {
    full_name: string;
    gender: string;
    dob: string;
    bhyt_no?: string;
  };
  doctor_id: string;
  doctor_name: string;
  status: PrescriptionStatus;
  prescribed_at: string;
  signed_at?: string | null;
  signed_by?: string | null;
  dtqg_code?: string | null;
  dtqg_status: DtqgStatus;
  items: PrescriptionItemResponse[];
  ddi_warnings: DdiWarning[];
  total_amount: number;
  note?: string;
  created_at: string;
  updated_at: string;
  row_version: number;
  allergy_note?: string | null;
  default_days?: number | null;
  prescription_no?: string | null;
  /** Cảnh báo không chặn lưu (vd SL vượt tồn kho) */
  warnings?: string[] | null;
  /** K-403: toa thuốc hay toa TPCN */
  rx_kind?: "THUOC" | "TPCN";
}

export interface SavePrescriptionItem {
  /** null = thuốc ngoài danh mục */
  drug_id: string | null;
  drug_name: string | null;
  unit: string | null;
  dose_unit: string | null;
  morning_dose: number;
  noon_dose: number;
  afternoon_dose: number;
  evening_dose: number;
  cach_dung: string | null;
  route: string | null;
  duration_days: number;
  quantity: number;
  is_manual_quantity: boolean;
  instructions: string | null;
}

export interface SavePrescriptionRequest {
  encounter_id: string;
  note: string | null;
  allergy_note: string | null;
  default_days: number | null;
  row_version: number | null;
  items: SavePrescriptionItem[];
  /** K-403: THUOC | TPCN — chỉ dùng khi tạo toa mới */
  rx_kind?: "THUOC" | "TPCN";
}

export interface PrescriptionTemplate {
  id: string;
  name: string;
  items: SavePrescriptionItem[];
}

export interface PrescriptionDiagnosis {
  icd10_code: string;
  icd10_name: string;
  is_primary: boolean;
}

export interface PrescriptionCreateRequest {
  encounter_id?: string;
  patient_id: string;
  doctor_id?: string;
  diagnoses?: PrescriptionDiagnosis[];
  note?: string;
  items?: PrescriptionItemRequest[];
}

export interface PrescriptionListParams {
  page?: number;
  page_size?: number;
  status?: PrescriptionStatus;
  patient_id?: string;
  encounter_id?: string;
  doctor_id?: string;
  from_date?: string;
  to_date?: string;
  q?: string;
}

export interface PrescriptionListResponse {
  data: PrescriptionResponse[];
  meta: ApiMeta;
}

// ─── API calls ────────────────────────────────────────────────────────────────

export async function listPrescriptions(params?: PrescriptionListParams): Promise<PrescriptionListResponse> {
  const { data } = await apiClient.get<PrescriptionListResponse>("/prescriptions", { params });
  return data;
}

export async function getPrescription(id: string): Promise<PrescriptionResponse> {
  const { data } = await apiClient.get<ApiResponse<PrescriptionResponse>>(`/prescriptions/${id}`);
  return data.data;
}

export async function createPrescription(body: PrescriptionCreateRequest): Promise<PrescriptionResponse> {
  const { data } = await apiClient.post<ApiResponse<PrescriptionResponse>>("/prescriptions", body);
  return data.data;
}

export async function updatePrescription(
  id: string,
  body: { note?: string; row_version: number }
): Promise<PrescriptionResponse> {
  const { data } = await apiClient.put<ApiResponse<PrescriptionResponse>>(`/prescriptions/${id}`, body);
  return data.data;
}

/** Lưu cả toa nháp (không ký). Có id thì sửa toa đã có. */
export async function savePrescription(id: string | undefined, body: SavePrescriptionRequest): Promise<PrescriptionResponse> {
  const { data } = id
    ? await apiClient.put<ApiResponse<PrescriptionResponse>>(`/prescriptions/${id}/draft`, body)
    : await apiClient.post<ApiResponse<PrescriptionResponse>>("/prescriptions/draft", body);
  return data.data;
}

export async function listPrescriptionTemplates(): Promise<PrescriptionTemplate[]> {
  const { data } = await apiClient.get<ApiResponse<PrescriptionTemplate[]>>("/prescriptions/templates");
  return data.data;
}

export async function createPrescriptionTemplate(name: string, items: SavePrescriptionItem[]): Promise<PrescriptionTemplate> {
  const { data } = await apiClient.post<ApiResponse<PrescriptionTemplate>>("/prescriptions/templates", { name, items });
  return data.data;
}

export async function deletePrescriptionTemplate(id: string): Promise<void> {
  await apiClient.delete(`/prescriptions/templates/${id}`);
}

export async function deletePrescription(id: string): Promise<void> {
  await apiClient.delete(`/prescriptions/${id}`);
}

export async function addPrescriptionItems(
  id: string,
  items: PrescriptionItemRequest[]
): Promise<PrescriptionItemResponse[]> {
  const { data } = await apiClient.post<ApiResponse<PrescriptionItemResponse[]>>(
    `/prescriptions/${id}/items`,
    { items }
  );
  return data.data;
}

export async function removePrescriptionItem(id: string, itemId: string): Promise<void> {
  await apiClient.delete(`/prescriptions/${id}/items/${itemId}`);
}

export async function signPrescription(
  id: string,
  body: { signature_data: string; certificate_thumbprint: string; signing_time?: string }
): Promise<PrescriptionResponse> {
  const { data } = await apiClient.post<ApiResponse<PrescriptionResponse>>(`/prescriptions/${id}/sign`, body);
  return data.data;
}

export async function cancelPrescription(id: string, reason: string): Promise<PrescriptionResponse> {
  const { data } = await apiClient.post<ApiResponse<PrescriptionResponse>>(`/prescriptions/${id}/cancel`, { reason });
  return data.data;
}

export async function getDdiCheck(id: string): Promise<{ prescription_id: string; warnings: DdiWarning[]; has_contraindicated: boolean }> {
  const { data } = await apiClient.get<ApiResponse<{ prescription_id: string; warnings: DdiWarning[]; has_contraindicated: boolean }>>(`/prescriptions/${id}/ddi-check`);
  return data.data;
}

export async function getPrescriptionQrUrl(id: string): Promise<string> {
  return `${apiClient.defaults.baseURL}/prescriptions/${id}/qr`;
}

export async function printPrescriptionPdf(id: string): Promise<void> {
  // BUG FIX (QC print-button audit 2026-09-02): window.open() không gửi Bearer
  // token (API dùng JWT trong localStorage, không phải cookie) -> luôn 401.
  const url = `${apiClient.defaults.baseURL}/prescriptions/${id}/pdf`;
  const { printPdfBlob } = await import("@/lib/utils/printPdfBlob");
  await printPdfBlob(url);
}

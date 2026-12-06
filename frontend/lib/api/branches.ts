import apiClient from "./client";
import type { ApiResponse, ApiMeta } from "./types";

/**
 * Chi nhánh (Branch) — quan ly da chi nhanh trong 1 tenant.
 * Casing xac nhan tu backend/src/ProDiabHis.Application/Branches/BranchDtos.cs
 * (BranchDto/CreateBranchRequest/UpdateBranchRequest) — JsonNamingPolicy.SnakeCaseLower.
 */
export interface BranchResponse {
  id: number;
  code: string;
  name: string;
  cskcb_code?: string | null;
  address?: string | null;
  phone?: string | null;
  email?: string | null;
  working_hours?: string | null;
  timezone?: string;
  is_default: boolean;
  is_active: boolean;
  sort_order?: number;
  user_count?: number;
  status: string;
  hospital_rank?: string | null;
  kcb_tuyen?: string | null;
  bhyt_contract_code?: string | null;
  bhyt_contract_valid_from?: string | null;
  bhyt_contract_valid_to?: string | null;
  bhyt_enabled: boolean;
  dtqg_enabled: boolean;
  created_at?: string;
  updated_at?: string;
  /** Pháp nhân của chi nhánh (diab_his_sys_clinics) */
  legal_entity_id?: number | null;
  legal_entity_name?: string | null;
  /** Figma 01.2 / 01.7 */
  short_name?: string | null;
  warehouse_code?: string | null;
  invoice_prefix?: string | null;
  debt_days?: number | null;
  petty_cash_limit?: number | null;
  catalog_source?: string | null;
}

export interface BranchRequest {
  code: string;
  name: string;
  cskcb_code?: string;
  address?: string;
  phone?: string;
  email?: string;
  working_hours?: string;
  timezone?: string;
  hospital_rank?: string;
  kcb_tuyen?: string;
  bhyt_contract_code?: string;
  bhyt_contract_valid_from?: string | null;
  bhyt_contract_valid_to?: string | null;
  bhyt_enabled?: boolean;
  dtqg_enabled?: boolean;
  legal_entity_id?: number | null;
  short_name?: string;
  invoice_prefix?: string;
  /** null = sao chép từ "Danh mục pháp nhân" */
  copy_catalog_from_branch_id?: number | null;
}

export interface ListBranchesParams {
  is_active?: boolean;
  q?: string;
  page?: number;
  page_size?: number;
}

/** Khớp BranchListPaging.MaxPageSize ở backend. */
export const BRANCH_LIST_MAX_PAGE_SIZE = 200;
/** Chặn vòng lặp vô hạn nếu backend trả meta sai. */
const BRANCH_LIST_MAX_PAGES = 50;

async function fetchBranchPage(
  params: ListBranchesParams
): Promise<{ data: BranchResponse[]; meta?: ApiMeta }> {
  const { data } = await apiClient.get<{ data: BranchResponse[]; meta?: ApiMeta }>(
    "/branches",
    { params }
  );
  return data;
}

/**
 * Danh sách chi nhánh.
 * - Truyền `page` → trả đúng 1 trang (phân trang phía server).
 * - Không truyền `page` → tải HẾT mọi trang rồi gộp lại (UAT R6 BUG-R6-1: trước đây
 *   chỉ nhận trang 1 / 20 dòng nên danh sách, ô tìm kiếm và các bộ chọn chi nhánh
 *   bị thiếu chi nhánh khi tenant có hơn 20 chi nhánh).
 */
export async function listBranches(
  params?: ListBranchesParams
): Promise<{ data: BranchResponse[]; meta?: ApiMeta }> {
  if (params?.page != null) return fetchBranchPage(params);

  const pageSize = params?.page_size ?? BRANCH_LIST_MAX_PAGE_SIZE;
  const first = await fetchBranchPage({ ...params, page: 1, page_size: pageSize });
  const totalPages = Math.min(first.meta?.total_pages ?? 1, BRANCH_LIST_MAX_PAGES);
  if (totalPages <= 1) return first;

  const rest = await Promise.all(
    Array.from({ length: totalPages - 1 }, (_, i) =>
      fetchBranchPage({ ...params, page: i + 2, page_size: pageSize })
    )
  );
  const seen = new Set<number>();
  const all = [first, ...rest]
    .flatMap((r) => r.data ?? [])
    .filter((b) => (seen.has(b.id) ? false : (seen.add(b.id), true)));
  return {
    data: all,
    meta: {
      page: 1,
      page_size: all.length,
      total: first.meta?.total ?? all.length,
      total_pages: 1,
    },
  };
}

export async function getBranch(id: number | string): Promise<BranchResponse> {
  const { data } = await apiClient.get<ApiResponse<BranchResponse>>(`/branches/${id}`);
  return data.data;
}

export async function createBranch(body: BranchRequest): Promise<BranchResponse> {
  const { data } = await apiClient.post<ApiResponse<BranchResponse>>("/branches", body);
  return data.data;
}

export async function updateBranch(
  id: number | string,
  body: BranchRequest
): Promise<BranchResponse> {
  const { data } = await apiClient.put<ApiResponse<BranchResponse>>(`/branches/${id}`, body);
  return data.data;
}

export async function deleteBranch(id: number | string): Promise<void> {
  await apiClient.delete(`/branches/${id}`);
}

export async function setDefaultBranch(id: number | string): Promise<BranchResponse> {
  const { data } = await apiClient.post<ApiResponse<BranchResponse>>(
    `/branches/${id}/set-default`
  );
  return data.data;
}

export async function setBranchStatus(
  id: number | string,
  is_active: boolean
): Promise<BranchResponse> {
  const { data } = await apiClient.post<ApiResponse<BranchResponse>>(
    `/branches/${id}/status`,
    { is_active }
  );
  return data.data;
}

export interface BranchUserRef {
  user_id: string;
  full_name?: string;
  email?: string;
}

export async function getBranchUsers(id: number | string): Promise<BranchUserRef[]> {
  const { data } = await apiClient.get<ApiResponse<BranchUserRef[]>>(`/branches/${id}/users`);
  return data.data;
}

export async function addBranchUsers(
  id: number | string,
  user_ids: string[]
): Promise<void> {
  await apiClient.post(`/branches/${id}/users`, { user_ids });
}

// ─── NV1: Tuân thủ BHYT/ĐTQG theo chi nhánh (BR-107) ───────────────────────────
// Casing xac nhan tu BranchBhytComplianceDto.

export interface BranchBhytComplianceResponse {
  branch_id: number;
  name: string;
  has_cskcb: boolean;
  bhyt_enabled: boolean;
  bhyt_contract_valid: boolean;
  dtqg_connected: boolean;
  dtqg_token_valid: boolean;
  last_bhyt_export_period: string | null;
}

export async function getBranchBhytCompliance(): Promise<BranchBhytComplianceResponse[]> {
  const { data } = await apiClient.get<ApiResponse<BranchBhytComplianceResponse[]>>(
    "/branches/bhyt-compliance"
  );
  return data.data;
}

// ─── NV2: Nhân bản chi nhánh + checklist go-live (BR-110/111/112) ──────────────
// Casing xac nhan tu CloneBranchRequest/ReadinessItemDto/BranchReadinessDto.

export interface CloneBranchRequest {
  source_branch_id: number;
  code: string;
  name: string;
  address?: string;
  phone?: string;
  email?: string;
  timezone?: string;
  group_id?: number;
}

export async function cloneBranch(
  sourceBranchId: number | string,
  body: CloneBranchRequest
): Promise<BranchResponse> {
  const { data } = await apiClient.post<ApiResponse<BranchResponse>>(
    `/branches/${sourceBranchId}/clone`,
    body
  );
  return data.data;
}

export interface BranchReadinessItem {
  key: string;
  label: string;
  passed: boolean;
  detail: string;
}

export interface BranchReadinessResponse {
  branch_id: number;
  all_passed: boolean;
  items: BranchReadinessItem[];
}

export async function getBranchReadiness(
  id: number | string
): Promise<BranchReadinessResponse> {
  const { data } = await apiClient.get<ApiResponse<BranchReadinessResponse>>(
    `/branches/${id}/readiness`
  );
  return data.data;
}

export async function activateBranch(id: number | string): Promise<BranchResponse> {
  const { data } = await apiClient.post<ApiResponse<BranchResponse>>(
    `/branches/${id}/activate`
  );
  return data.data;
}

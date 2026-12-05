import apiClient from "./client";

/** Cấu hình pháp nhân (01.4) + danh mục và giá chi nhánh (01.5). Casing snake_case theo BranchAdminDtos.cs. */
export interface BranchOverride {
  branch_id: number;
  code: string;
  name: string;
  debt_days: number | null;
  petty_cash_limit: number | null;
  invoice_prefix: string | null;
}

export interface LegalEntityConfig {
  id: number;
  name: string;
  print_name: string | null;
  tax_code: string | null;
  license_no: string | null;
  dtqg_link_code: string | null;
  central_warehouse_code: string | null;
  default_debt_days: number;
  default_petty_cash: number;
  branches: BranchOverride[];
}

/** PATCH: không gửi / null = giữ nguyên, chuỗi rỗng = xoá. */
export interface SaveLegalEntityConfigRequest {
  print_name?: string | null;
  /** MST chỉ sửa ở form Thông tin pháp nhân — màn cấu hình không gửi trường này. */
  tax_code?: string | null;
  license_no?: string | null;
  dtqg_link_code?: string | null;
  default_debt_days: number | null;
  default_petty_cash: number | null;
}

export interface SaveBranchOverrideRequest {
  debt_days: number | null;
  petty_cash_limit: number | null;
  invoice_prefix: string | null;
}

export async function getLegalEntityConfig(id: number): Promise<LegalEntityConfig> {
  const { data } = await apiClient.get<{ data: LegalEntityConfig }>(`/admin/legal-entities/${id}/config`);
  return data.data;
}

export async function saveLegalEntityConfig(id: number, body: SaveLegalEntityConfigRequest): Promise<LegalEntityConfig> {
  const { data } = await apiClient.put<{ data: LegalEntityConfig }>(`/admin/legal-entities/${id}/config`, body);
  return data.data;
}

export async function saveBranchOverride(
  id: number, branchId: number, body: SaveBranchOverrideRequest,
): Promise<LegalEntityConfig> {
  const { data } = await apiClient.put<{ data: LegalEntityConfig }>(
    `/admin/legal-entities/${id}/branches/${branchId}/override`, body);
  return data.data;
}

export type CatalogStatus = "STANDARD" | "OVERRIDE" | "HIDDEN";

export interface BranchCatalogRow {
  drug_id: string;
  code: string;
  name: string;
  strength: string | null;
  unit: string | null;
  pack_unit: string | null;
  pack_desc: string | null;
  standard_price: number;
  branch_price: number | null;
  standard_pack_price: number | null;
  branch_pack_price: number | null;
  sold_at_branch: boolean;
  status: CatalogStatus;
}

export interface BranchCatalog {
  branch_id: number;
  catalog_source: string | null;
  rows: BranchCatalogRow[];
}

export async function getBranchCatalog(branchId: number, q?: string): Promise<BranchCatalog> {
  const { data } = await apiClient.get<{ data: BranchCatalog }>("/admin/branch-catalog", {
    params: { branchId, q: q || undefined },
  });
  return data.data;
}

export interface CopyCatalogRequest {
  target_branch_id: number;
  source_branch_id: number | null;
  include_overrides: boolean;
}

export interface SaveCatalogItem {
  drug_id: string;
  /** null + sold = true → về giá chuẩn */
  branch_price: number | null;
  sold: boolean;
}

export async function saveBranchCatalog(body: { branch_id: number; items: SaveCatalogItem[] }): Promise<BranchCatalog> {
  const { data } = await apiClient.put<{ data: BranchCatalog }>("/admin/branch-catalog", body);
  return data.data;
}

export async function copyBranchCatalog(body: CopyCatalogRequest): Promise<unknown> {
  const { data } = await apiClient.post("/admin/branch-catalog/copy", body);
  return data;
}

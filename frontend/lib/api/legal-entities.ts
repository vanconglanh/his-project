import apiClient from "./client";

/** Pháp nhân (Hệ thống → Pháp nhân → Chi nhánh → Kho). */
export interface LegalEntity {
  id: number;
  code: string;
  name: string;
  legal_name: string | null;
  tax_code: string | null;
  cskcb_code: string | null;
  address: string | null;
  phone: string | null;
  email: string | null;
  invoice_email: string | null;
  is_primary: boolean;
  is_active: boolean;
  branch_count: number;
  central_warehouse_count: number;
}

export type LegalEntityRequest = Omit<LegalEntity, "id" | "is_primary" | "branch_count" | "central_warehouse_count">;

export async function listLegalEntities(): Promise<LegalEntity[]> {
  const { data } = await apiClient.get<{ data: LegalEntity[] }>("/admin/legal-entities");
  return data.data ?? [];
}

export async function saveLegalEntity(id: number | null, body: LegalEntityRequest): Promise<LegalEntity> {
  const { data } = id == null
    ? await apiClient.post<{ data: LegalEntity }>("/admin/legal-entities", body)
    : await apiClient.put<{ data: LegalEntity }>(`/admin/legal-entities/${id}`, body);
  return data.data;
}

export async function setPrimaryLegalEntity(id: number): Promise<LegalEntity> {
  const { data } = await apiClient.post<{ data: LegalEntity }>(`/admin/legal-entities/${id}/set-primary`);
  return data.data;
}

export interface LegalEntityDetail extends LegalEntity {
  branches: Array<{ id: number; code: string; name: string; is_active: boolean }>;
  central_warehouses: Array<{ id: number; code: string; name: string }>;
}

export async function getLegalEntity(id: number): Promise<LegalEntityDetail> {
  const { data } = await apiClient.get<{ data: LegalEntityDetail }>(`/admin/legal-entities/${id}`);
  return data.data;
}

export async function deactivateLegalEntity(id: number): Promise<LegalEntity> {
  const { data } = await apiClient.post<{ data: LegalEntity }>(`/admin/legal-entities/${id}/deactivate`);
  return data.data;
}

import apiClient from "./client";

export type WarehouseDuty = "MAKER" | "APPROVER" | "DELEGATE";

export interface WarehouseStaff {
  user_id: string;
  full_name: string;
  duty: WarehouseDuty;
}

export interface WarehouseConfig {
  id: number;
  code: string;
  name: string;
  is_central: boolean;
  branch_id: number | null;
  branch_name: string | null;
  is_active: boolean;
  address: string | null;
  staff: WarehouseStaff[];
  legal_entity_id?: number | null;
  legal_entity_name?: string | null;
}

export interface WarehouseConfigRequest {
  code: string;
  name: string;
  is_central: boolean;
  branch_id: number | null;
  is_active: boolean;
  address?: string | null;
  staff?: Array<{ user_id: string; duty: WarehouseDuty }>;
  legal_entity_id?: number | null;
}

export async function listWarehouseConfig(): Promise<WarehouseConfig[]> {
  const { data } = await apiClient.get<{ data: WarehouseConfig[] }>("/pharmacy/warehouse-config");
  return data.data;
}

export async function saveWarehouseConfig(id: number | null, body: WarehouseConfigRequest): Promise<WarehouseConfig> {
  const { data } = id == null
    ? await apiClient.post<{ data: WarehouseConfig }>("/pharmacy/warehouse-config", body)
    : await apiClient.put<{ data: WarehouseConfig }>(`/pharmacy/warehouse-config/${id}`, body);
  return data.data;
}

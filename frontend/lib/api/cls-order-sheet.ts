import apiClient from "./client";
import type { ApiResponse } from "./types";

export type ClsKind = "LAB" | "RAD";
export interface SheetPlan {
  mode: "FOLLOW_UP" | "DATE";
  /** yyyy-MM-dd; FOLLOW_UP do backend tính theo lịch tái khám */
  date?: string | null;
}

export interface SheetItem {
  id: string;
  kind: ClsKind;
  code: string;
  name: string;
  group_key: string;
  group_name: string;
  quantity: number;
  note?: string | null;
  unit_price: number;
  is_free: boolean;
  status: string;
  locked: boolean;
  lock_reason?: string | null;
}

export interface PlannedService {
  id: string;
  encounter_id: string;
  kind: ClsKind;
  code: string;
  name: string;
  group_key: string;
  group_name: string;
  quantity: number;
  note?: string | null;
  unit_price: number;
  is_free: boolean;
  mode: "FOLLOW_UP" | "DATE";
  date?: string | null;
}

export interface ClsOrderSheet {
  items: SheetItem[];
  planned: PlannedService[];
  due: PlannedService[];
  follow_up: { is_enabled: boolean; date: string };
}

export interface SaveClsOrderSheet {
  adds: { kind: ClsKind; code: string; quantity: number; note?: string | null; is_free: boolean; plan?: SheetPlan | null; from_planned_id?: string | null }[];
  updates: { id: string; kind: ClsKind; quantity: number; note?: string | null }[];
  removes: { id: string; kind: ClsKind }[];
  planned_updates: { id: string; quantity: number; note?: string | null; plan: SheetPlan }[];
  planned_removes: string[];
}

export interface ClsCatalogEntry {
  code: string;
  name: string;
  kind: ClsKind;
  group_key: string;
  group_name: string;
  unit_price: number;
}
export interface ClsCatalogPackage {
  id: string;
  name: string;
  items: { code: string; kind: ClsKind; quantity: number }[];
  /** Dịch vụ của gói không có trong danh mục cận lâm sàng */
  unmapped: string[];
}
export interface ClsCatalog {
  items: ClsCatalogEntry[];
  packages: ClsCatalogPackage[];
}

export async function getClsCatalog() {
  return (await apiClient.get<ApiResponse<ClsCatalog>>("/cls-catalog")).data.data;
}

export async function getClsOrderSheet(encounterId: string) {
  return (await apiClient.get<ApiResponse<ClsOrderSheet>>(`/encounters/${encounterId}/cls-order-sheet`)).data.data;
}

export async function saveClsOrderSheet(encounterId: string, body: SaveClsOrderSheet) {
  return (await apiClient.put<ApiResponse<ClsOrderSheet>>(`/encounters/${encounterId}/cls-order-sheet`, body)).data.data;
}

/** Lễ tân: dịch vụ chỉ định trước theo ngày riêng đã đến hẹn. */
export async function listDuePlannedServices(patientId: string) {
  return (await apiClient.get<ApiResponse<PlannedService[]>>(`/reception/patients/${patientId}/planned-services`)).data.data ?? [];
}

import apiClient from "./client";

/** Quản trị phân cấp pháp nhân / chi nhánh (Figma 657-2). JSON snake_case theo BranchAdminDtos.cs. */

export interface OverviewBranchCard {
  branch_id: number;
  code: string;
  name: string;
  warehouse_code: string | null;
  status: string;
  open_shifts: number;
  encounters_today: number;
  /** null khi không có quyền dashboard.finance. */
  revenue_today: number | null;
  low_stock: number;
  expiring_soon: number;
  /** null khi không có quyền dashboard.finance. */
  overdue_debt: number | null;
  pending_count: number;
}

export interface OverviewPending {
  doc_type: string;
  doc_id: string | null;
  kind: string;
  doc_no: string;
  branch_label: string;
  maker_name: string | null;
  submitted_at: string | null;
  waiting_hours: number;
  over_one_day: boolean;
}

export interface LegalEntityOverview {
  legal_entity_name: string;
  branch_count: number;
  encounters_today: number;
  /** null khi không có quyền dashboard.finance. */
  revenue_today: number | null;
  pending_count: number;
  pending_over_one_day: number;
  /** null khi không có quyền dashboard.finance. */
  overdue_debt: number | null;
  branches: OverviewBranchCard[];
  pending: OverviewPending[];
}

export async function getLegalEntityOverview(branchId?: number | null): Promise<LegalEntityOverview> {
  const { data } = await apiClient.get<{ data: LegalEntityOverview }>("/admin/legal-entity-overview", {
    params: branchId ? { branchId } : undefined,
  });
  return data.data;
}

export type LifecycleAction = "close" | "suspend" | "reopen";

export interface LifecycleItem {
  key: string;
  label: string;
  passed: boolean;
  count: number;
  detail: string;
}

export interface BranchLifecycleCheck {
  branch_id: number;
  branch_code: string;
  action: LifecycleAction;
  current_status: string;
  can_proceed: boolean;
  title: string;
  items: LifecycleItem[];
}

export async function getBranchLifecycleCheck(id: number, action: LifecycleAction): Promise<BranchLifecycleCheck> {
  const { data } = await apiClient.get<{ data: BranchLifecycleCheck }>(`/branches/${id}/lifecycle-check`, {
    params: { action },
  });
  return data.data;
}

export async function changeBranchLifecycle(id: number, action: LifecycleAction): Promise<void> {
  await apiClient.post(`/branches/${id}/${action}`);
}

export interface ActivationConditions {
  branch_id: number;
  all_passed: boolean;
  items: LifecycleItem[];
}

export async function getActivationConditions(id: number | string): Promise<ActivationConditions> {
  const { data } = await apiClient.get<{ data: ActivationConditions }>(`/branches/${id}/activation-conditions`);
  return data.data;
}

import apiClient from "./client";

/** Nhân sự và phân quyền (Figma 01.3). Casing snake_case theo BranchAdminDtos.cs. */
export interface StaffMatrixBranch { id: number; code: string; name: string }
export interface StaffMatrixUser { user_id: string; full_name: string; email: string | null }
export interface StaffAssignment {
  id: string;
  user_id: string;
  /** null = toàn pháp nhân */
  branch_id: number | null;
  role_id: string;
  role_code: string;
  role_name: string;
  start_date: string;
  end_date: string | null;
  is_active: boolean;
}
export interface AssignableRole { id: string; code: string; name: string; legal_entity_level: boolean }
export interface AdminChangeLog {
  id: string;
  changed_at: string;
  actor_name: string | null;
  change_type: string;
  object_label: string | null;
  branch_id: number | null;
  old_value: string | null;
  new_value: string | null;
}
export interface StaffMatrix {
  branches: StaffMatrixBranch[];
  users: StaffMatrixUser[];
  assignments: StaffAssignment[];
  roles: AssignableRole[];
  recent_changes: AdminChangeLog[];
}

export interface CreateStaffAssignmentRequest {
  user_id: string;
  branch_id: number | null;
  role_id: string;
  start_date?: string | null;
  end_date?: string | null;
}

export interface BranchStaffRow {
  user_id: string;
  full_name: string;
  email: string | null;
  roles: string;
  status: string;
}

export async function getStaffMatrix(): Promise<StaffMatrix> {
  const { data } = await apiClient.get<{ data: StaffMatrix }>("/admin/branch-staff/matrix");
  return data.data;
}

export async function addStaffAssignment(body: CreateStaffAssignmentRequest): Promise<StaffAssignment> {
  const { data } = await apiClient.post<{ data: StaffAssignment }>("/admin/branch-staff/assignments", body);
  return data.data;
}

/** Gán 1 người dùng vào nhiều chi nhánh cùng lúc (cùng vai trò, cùng hiệu lực). Lỗi ở 1 chi nhánh thì không gán chi nhánh nào. */
export interface CreateStaffAssignmentsBulkRequest {
  user_id: string;
  branch_ids: number[];
  role_id: string;
  start_date?: string | null;
  end_date?: string | null;
}

export async function addStaffAssignmentsBulk(body: CreateStaffAssignmentsBulkRequest): Promise<StaffAssignment[]> {
  const { data } = await apiClient.post<{ data: StaffAssignment[] }>("/admin/branch-staff/assignments/bulk", body);
  return data.data ?? [];
}

export async function removeStaffAssignment(id: string): Promise<void> {
  await apiClient.delete(`/admin/branch-staff/assignments/${id}`);
}

export async function getBranchStaff(branchId: number): Promise<BranchStaffRow[]> {
  const { data } = await apiClient.get<{ data: BranchStaffRow[] }>(`/admin/branch-staff/branches/${branchId}`);
  return data.data ?? [];
}

export const CHANGE_TYPE_LABELS: Record<string, string> = {
  ASSIGN_ROLE: "Gán quyền",
  REVOKE_ROLE: "Gỡ quyền",
  SELF_ASSIGN_DENIED: "Từ chối tự gán quyền",
  LEGAL_CONFIG: "Cấu hình pháp nhân",
  BRANCH_STATUS: "Đổi trạng thái chi nhánh",
  BRANCH_PRICE: "Giá bán chi nhánh",
  BRANCH_CATALOG: "Danh mục chi nhánh",
};

export interface PagedLogs<T> { data: T[]; meta?: { page: number; page_size: number; total: number; total_pages: number } }

export async function listAdminChangeLogs(params: { type?: string; branch_id?: number; page?: number; page_size?: number }) {
  const { data } = await apiClient.get<PagedLogs<AdminChangeLog>>("/admin/change-logs", { params });
  return data;
}

export interface PatientAccessLog {
  id: string;
  accessed_at: string;
  viewer_name: string | null;
  viewer_branch_id: number | null;
  action: string;
  patient_label: string | null;
  target_branch_id: number | null;
  scope_note: string | null;
}

export async function listPatientAccessLogs(params: { page?: number; page_size?: number }) {
  const { data } = await apiClient.get<PagedLogs<PatientAccessLog>>("/admin/patient-access-logs", { params });
  return data;
}

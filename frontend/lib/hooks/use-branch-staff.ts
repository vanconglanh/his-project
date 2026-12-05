import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  addStaffAssignment, getBranchStaff, getStaffMatrix, listAdminChangeLogs, listPatientAccessLogs,
  removeStaffAssignment, type CreateStaffAssignmentRequest,
} from "@/lib/api/branch-staff";

const KEY = "branch-staff";

export function useStaffMatrix(enabled = true) {
  return useQuery({ queryKey: [KEY, "matrix"], queryFn: getStaffMatrix, enabled });
}

export function useBranchStaff(branchId: number | null) {
  return useQuery({
    queryKey: [KEY, "branch", branchId],
    queryFn: () => getBranchStaff(branchId!),
    enabled: branchId != null,
    retry: false,
  });
}

export function useAddStaffAssignment() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: CreateStaffAssignmentRequest) => addStaffAssignment(body),
    onSuccess: () => qc.invalidateQueries({ queryKey: [KEY] }),
  });
}

export function useRemoveStaffAssignment() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => removeStaffAssignment(id),
    onSuccess: () => qc.invalidateQueries({ queryKey: [KEY] }),
  });
}

export function useAdminChangeLogs(params: { type?: string; branch_id?: number; page?: number; page_size?: number }) {
  return useQuery({ queryKey: [KEY, "change-logs", params], queryFn: () => listAdminChangeLogs(params) });
}

export function usePatientAccessLogs(params: { page?: number; page_size?: number }) {
  return useQuery({ queryKey: [KEY, "access-logs", params], queryFn: () => listPatientAccessLogs(params) });
}

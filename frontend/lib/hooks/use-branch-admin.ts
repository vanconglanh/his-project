import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import {
  getLegalEntityOverview,
  getBranchLifecycleCheck,
  changeBranchLifecycle,
  getActivationConditions,
  type LifecycleAction,
} from "../api/branch-admin";
import { branchKeys } from "./use-branches";

export const branchAdminKeys = {
  overview: (branchId?: number | null) => ["branch-admin", "overview", branchId ?? "all"] as const,
  lifecycle: (id: number, action: LifecycleAction) => ["branch-admin", "lifecycle", id, action] as const,
  activation: (id: number | string) => ["branch-admin", "activation", id] as const,
};

export function useLegalEntityOverview(branchId?: number | null) {
  return useQuery({
    queryKey: branchAdminKeys.overview(branchId),
    queryFn: () => getLegalEntityOverview(branchId),
  });
}

export function useBranchLifecycleCheck(id: number | undefined, action: LifecycleAction, enabled: boolean) {
  return useQuery({
    queryKey: branchAdminKeys.lifecycle(id ?? 0, action),
    queryFn: () => getBranchLifecycleCheck(id as number, action),
    enabled: enabled && !!id,
    // Điều kiện thay đổi theo dữ liệu vận hành → luôn lấy mới khi mở hộp thoại
    staleTime: 0,
    gcTime: 0,
  });
}

const ACTION_DONE: Record<LifecycleAction, string> = {
  close: "Đã đóng chi nhánh",
  suspend: "Đã tạm ngưng chi nhánh",
  reopen: "Đã mở lại chi nhánh",
};

export function useChangeBranchLifecycle() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { id: number; action: LifecycleAction }) => changeBranchLifecycle(v.id, v.action),
    onSuccess: (_d, v) => {
      qc.invalidateQueries({ queryKey: branchKeys.all });
      qc.invalidateQueries({ queryKey: ["branch-admin"] });
      toast.success(ACTION_DONE[v.action]);
    },
    onError: () => toast.error("Không đổi được trạng thái chi nhánh. Hãy kiểm tra lại điều kiện."),
  });
}

export function useActivationConditions(id: number | string | undefined) {
  return useQuery({
    queryKey: branchAdminKeys.activation(id ?? ""),
    queryFn: () => getActivationConditions(id as number | string),
    enabled: !!id,
  });
}

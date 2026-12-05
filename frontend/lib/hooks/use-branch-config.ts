import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  copyBranchCatalog, getBranchCatalog, getLegalEntityConfig, saveBranchCatalog, saveBranchOverride, saveLegalEntityConfig,
  type CopyCatalogRequest, type SaveCatalogItem, type SaveBranchOverrideRequest, type SaveLegalEntityConfigRequest,
} from "@/lib/api/branch-config";

export function useLegalEntityConfig(id: number | null) {
  return useQuery({
    queryKey: ["legal-entity-config", id],
    queryFn: () => getLegalEntityConfig(id!),
    enabled: id != null,
  });
}

export function useSaveLegalEntityConfig(id: number) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: SaveLegalEntityConfigRequest) => saveLegalEntityConfig(id, body),
    // MST / tên hiển thị dùng chung với form Thông tin pháp nhân → làm mới cả 2 cache.
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["legal-entity-config", id] });
      qc.invalidateQueries({ queryKey: ["legal-entities"] });
    },
  });
}

export function useSaveBranchOverride(id: number) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { branchId: number; body: SaveBranchOverrideRequest }) => saveBranchOverride(id, v.branchId, v.body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["legal-entity-config", id] }),
  });
}

export function useBranchCatalog(branchId: number | null, q: string) {
  return useQuery({
    queryKey: ["branch-catalog", branchId, q],
    queryFn: () => getBranchCatalog(branchId!, q),
    enabled: branchId != null,
  });
}

export function useSaveBranchCatalog() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: { branch_id: number; items: SaveCatalogItem[] }) => saveBranchCatalog(body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["branch-catalog"] }),
  });
}

export function useCopyBranchCatalog() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: CopyCatalogRequest) => copyBranchCatalog(body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["branch-catalog"] }),
  });
}

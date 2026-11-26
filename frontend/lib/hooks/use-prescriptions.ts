import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { isAxiosError } from "axios";
import { getErrorMessage } from "@/lib/utils/errors";
import {
  listPrescriptions,
  getPrescription,
  createPrescription,
  updatePrescription,
  deletePrescription,
  addPrescriptionItems,
  removePrescriptionItem,
  signPrescription,
  cancelPrescription,
  getDdiCheck,
  savePrescription,
  listPrescriptionTemplates,
  createPrescriptionTemplate,
  deletePrescriptionTemplate,
  type SavePrescriptionItem,
  type SavePrescriptionRequest,
  type PrescriptionListParams,
  type PrescriptionListResponse,
  type PrescriptionCreateRequest,
  type PrescriptionItemRequest,
} from "../api/prescriptions";

export const prescriptionKeys = {
  all: ["prescriptions"] as const,
  list: (params?: PrescriptionListParams) => [...prescriptionKeys.all, "list", params] as const,
  detail: (id: string) => [...prescriptionKeys.all, "detail", id] as const,
  ddi: (id: string) => [...prescriptionKeys.all, "ddi", id] as const,
};

export function usePrescriptions(params?: PrescriptionListParams) {
  return useQuery({
    queryKey: prescriptionKeys.list(params),
    queryFn: () => listPrescriptions(params),
  });
}

export function usePrescription(id: string) {
  return useQuery({
    queryKey: prescriptionKeys.detail(id),
    queryFn: () => getPrescription(id),
    enabled: !!id,
  });
}

export function useDdiCheck(id: string) {
  return useQuery({
    queryKey: prescriptionKeys.ddi(id),
    queryFn: () => getDdiCheck(id),
    enabled: !!id,
  });
}

export function useCreatePrescription() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: PrescriptionCreateRequest) => createPrescription(body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: prescriptionKeys.all });
      toast.success("Đã tạo đơn thuốc nháp");
    },
    // BM-45: truoc day toast chung "Tao don thuoc that bai" -> nguoi dung khong biet ly do.
    onError: (error) => toast.error(getErrorMessage(error, "Tạo đơn thuốc thất bại, vui lòng thử lại")),
  });
}

export function useUpdatePrescription(id: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: { note?: string; row_version: number }) => updatePrescription(id, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: prescriptionKeys.detail(id) });
      toast.success("Đã cập nhật đơn thuốc");
    },
    onError: (error) => {
      const code = isAxiosError(error) ? error.response?.data?.error?.code : undefined;
      if (code === "PRESCRIPTION_CONFLICT") {
        toast.error("Đơn thuốc đã bị thay đổi ở nơi khác, vui lòng tải lại");
        qc.invalidateQueries({ queryKey: prescriptionKeys.detail(id) });
        return;
      }
      toast.error(getErrorMessage(error, "Cập nhật thất bại"));
    },
  });
}

/** Lưu cả toa nháp; lỗi do nơi gọi tự báo. */
export function useSavePrescription() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id?: string; body: SavePrescriptionRequest }) => savePrescription(id, body),
    // Đưa bản vừa lưu vào danh sách ngay, tránh tab đọc dữ liệu cũ rồi tạo toa trùng
    onSuccess: (saved) =>
      qc.setQueryData<PrescriptionListResponse>(prescriptionKeys.list({ encounter_id: saved.encounter_id, page_size: 50 }), (old) =>
        old && { ...old, data: [saved, ...old.data.filter((p) => p.id !== saved.id)] }),
    onSettled: () => qc.invalidateQueries({ queryKey: prescriptionKeys.all }),
  });
}

/** Toa mẫu của bác sĩ đang đăng nhập. */
export function usePrescriptionTemplates() {
  const qc = useQueryClient();
  const key = ["prescription-templates"];
  const { data } = useQuery({ queryKey: key, queryFn: listPrescriptionTemplates, staleTime: 5 * 60_000 });
  return {
    list: data ?? [],
    create: async (name: string, items: SavePrescriptionItem[]) => {
      try {
        await createPrescriptionTemplate(name, items);
        await qc.invalidateQueries({ queryKey: key });
        toast.success("Đã lưu toa mẫu");
        return true;
      } catch (e) {
        toast.error(getErrorMessage(e, "Lưu toa mẫu thất bại"));
        return false;
      }
    },
    remove: async (id: string) => {
      try {
        await deletePrescriptionTemplate(id);
        await qc.invalidateQueries({ queryKey: key });
        toast.success("Đã xoá toa mẫu");
      } catch (e) {
        toast.error(getErrorMessage(e, "Xoá toa mẫu thất bại"));
      }
    },
  };
}

export function useDeletePrescription() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deletePrescription(id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: prescriptionKeys.all });
      toast.success("Đã xóa đơn thuốc");
    },
    onError: () => toast.error("Xóa thất bại"),
  });
}

export function useAddPrescriptionItems(prescriptionId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (items: PrescriptionItemRequest[]) => addPrescriptionItems(prescriptionId, items),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: prescriptionKeys.detail(prescriptionId) });
      qc.invalidateQueries({ queryKey: prescriptionKeys.ddi(prescriptionId) });
      toast.success("Đã lưu thuốc vào đơn");
    },
    onError: () => toast.error("Thêm thuốc thất bại"),
  });
}

export function useRemovePrescriptionItem(prescriptionId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (itemId: string) => removePrescriptionItem(prescriptionId, itemId),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: prescriptionKeys.detail(prescriptionId) });
      qc.invalidateQueries({ queryKey: prescriptionKeys.ddi(prescriptionId) });
    },
    onError: () => toast.error("Xóa thuốc thất bại"),
  });
}

export function useSignPrescription(prescriptionId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: { signature_data: string; certificate_thumbprint: string; signing_time?: string }) =>
      signPrescription(prescriptionId, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: prescriptionKeys.detail(prescriptionId) });
      qc.invalidateQueries({ queryKey: prescriptionKeys.all });
      toast.success("Ký số đơn thuốc thành công");
    },
    onError: (error) => {
      const code = isAxiosError(error) ? error.response?.data?.error?.code : undefined;
      if (code === "PRESCRIPTION_ALREADY_SIGNED") {
        toast.error("Đơn thuốc đã được ký trước đó, vui lòng tải lại");
        qc.invalidateQueries({ queryKey: prescriptionKeys.detail(prescriptionId) });
        return;
      }
      if (code === "VALIDATION_ERROR") {
        toast.error(getErrorMessage(error, "Đơn thuốc chưa hợp lệ để ký số"));
        return;
      }
      toast.error(getErrorMessage(error, "Ký số thất bại"));
    },
  });
}

export function useCancelPrescription(prescriptionId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (reason: string) => cancelPrescription(prescriptionId, reason),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: prescriptionKeys.detail(prescriptionId) });
      qc.invalidateQueries({ queryKey: prescriptionKeys.all });
      toast.success("Đã hủy đơn thuốc");
    },
    onError: () => toast.error("Hủy đơn thất bại"),
  });
}

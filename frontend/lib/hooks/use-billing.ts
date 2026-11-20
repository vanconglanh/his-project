import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import {
  adjustBillingItem,
  discountBillingGroup,
  type AdjustBillingItemBody,
  type DiscountBillingGroupBody,
} from "@/lib/api/billing";
import {
  listBillings,
  getBilling,
  createBilling,
  updateBilling,
  addBillingItem,
  removeBillingItem,
  finalizeBilling,
  voidBilling,
  applyBhyt,
  applyVoucher,
  adjustExamFee,
  getBillingsByEncounter,
  generateDynamicBillingQr,
  listPendingEncounters,
  type BillingListParams,
  type BillingItemUpsert,
  type PayerType,
  type PendingEncounterListParams,
  type AdjustExamFeeBody,
} from "@/lib/api/billing";

export const BILLING_KEYS = {
  all: ["billings"] as const,
  list: (params?: BillingListParams) => ["billings", "list", params] as const,
  detail: (id: string) => ["billings", id] as const,
  byEncounter: (encounterId: string) => ["billings", "encounter", encounterId] as const,
  pendingEncounters: (params?: PendingEncounterListParams) => ["billings", "pending-encounters", params] as const,
};

/** BUG-F01 — hook cho màn "Hàng chờ thu ngân" (lượt khám chưa lập hoá đơn). */
export function usePendingEncounters(params?: PendingEncounterListParams) {
  return useQuery({
    queryKey: BILLING_KEYS.pendingEncounters(params),
    queryFn: () => listPendingEncounters(params),
  });
}

export function useBillings(params?: BillingListParams) {
  return useQuery({
    queryKey: BILLING_KEYS.list(params),
    queryFn: () => listBillings(params),
  });
}

export function useBilling(id: string) {
  return useQuery({
    queryKey: BILLING_KEYS.detail(id),
    queryFn: () => getBilling(id),
    enabled: Boolean(id),
  });
}

export function useBillingsByEncounter(encounterId: string) {
  return useQuery({
    queryKey: BILLING_KEYS.byEncounter(encounterId),
    queryFn: () => getBillingsByEncounter(encounterId),
    enabled: Boolean(encounterId),
  });
}

export function useCreateBilling() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: { encounter_id: string; include_dispensing?: boolean; payer?: PayerType; note?: string }) =>
      createBilling(body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.all });
      qc.invalidateQueries({ queryKey: ["billings", "pending-encounters"] });
    },
  });
}

export function useUpdateBilling() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: { note?: string; discount_amount?: number; payment_due_date?: string } }) =>
      updateBilling(id, body),
    onSuccess: (_, { id }) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(id) });
      qc.invalidateQueries({ queryKey: BILLING_KEYS.all });
    },
  });
}

export function useAddBillingItem() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, item }: { id: string; item: BillingItemUpsert }) =>
      addBillingItem(id, item),
    onSuccess: (data) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(data.id) });
    },
  });
}

export function useRemoveBillingItem() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ itemId, billingId }: { itemId: string; billingId: string }) =>
      removeBillingItem(itemId).then(() => billingId),
    onSuccess: (billingId) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(billingId) });
    },
  });
}

export function useFinalizeBilling() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => finalizeBilling(id),
    onSuccess: (data) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(data.id) });
      qc.invalidateQueries({ queryKey: BILLING_KEYS.all });
    },
  });
}

export function useVoidBilling() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, reason }: { id: string; reason: string }) => voidBilling(id, reason),
    onSuccess: (data) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(data.id) });
      qc.invalidateQueries({ queryKey: BILLING_KEYS.all });
    },
  });
}

/** FR-911 H-9 — sinh QR VietQR động theo số tiền phải thu thật sự của hoá đơn. */
export function useGenerateDynamicBillingQr() {
  return useMutation({
    mutationFn: (id: string) => generateDynamicBillingQr(id),
  });
}

export function useApplyVoucher() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, code }: { id: string; code: string }) => applyVoucher(id, code),
    onSuccess: (data) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(data.id) });
      qc.invalidateQueries({ queryKey: BILLING_KEYS.all });
    },
  });
}

export function useAdjustExamFee() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: AdjustExamFeeBody }) => adjustExamFee(id, body),
    onSuccess: (data) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(data.id) });
      qc.invalidateQueries({ queryKey: BILLING_KEYS.all });
    },
  });
}

export function useApplyBhyt() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: { bhyt_card_no: string; copay_rate: 80 | 95 | 100; right_route?: "DUNG_TUYEN" | "TRAI_TUYEN" | "CAP_CUU" } }) =>
      applyBhyt(id, body),
    onSuccess: (data) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(data.id) });
    },
  });
}
/** HIS-014: thu ngan giam gia / mien phi 1 dong hoa don. */
export function useAdjustBillingItem() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, itemId, body }: { id: string; itemId: string; body: AdjustBillingItemBody }) =>
      adjustBillingItem(id, itemId, body),
    onSuccess: (data) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(data.id) });
      qc.invalidateQueries({ queryKey: BILLING_KEYS.all });
    },
  });
}

/** HIS-014: giam gia theo nhom danh muc. */
export function useDiscountBillingGroup() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: DiscountBillingGroupBody }) => discountBillingGroup(id, body),
    onSuccess: (data) => {
      qc.invalidateQueries({ queryKey: BILLING_KEYS.detail(data.id) });
      qc.invalidateQueries({ queryKey: BILLING_KEYS.all });
    },
  });
}

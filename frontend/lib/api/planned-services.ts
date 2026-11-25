import apiClient from "./client";
import type { ApiResponse } from "./types";
import type { PlannedService } from "./cls-order-sheet";

/** Tên các dịch vụ chỉ định trước đang gắn với lịch tái khám của lượt khám. */
export async function listFollowUpPlanned(encounterId: string): Promise<string[]> {
  const { data } = await apiClient.get<ApiResponse<PlannedService[]>>(`/encounters/${encounterId}/planned-services`);
  return (data.data ?? []).filter((p) => p.mode === "FOLLOW_UP").map((p) => p.name);
}

/** Đưa các dịch vụ đó về thực hiện hôm nay. */
export async function releaseFollowUpPlanned(encounterId: string): Promise<void> {
  await apiClient.post(`/encounters/${encounterId}/planned-services/release-follow-up`);
}

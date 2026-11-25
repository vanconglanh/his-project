import apiClient from "./client";

export interface FollowUp {
  is_enabled: boolean;
  days: number;
  /** yyyy-MM-dd */
  follow_up_date: string;
  content: string | null;
  days_auto: boolean;
  days_manual: boolean;
  has_drugs: boolean;
  /** false: chưa lưu lần nào, đang là giá trị mặc định */
  saved: boolean;
  appointment_id: number | null;
  updated_at: string | null;
}

export interface FollowUpSave {
  is_enabled: boolean;
  days?: number | null;
  follow_up_date?: string | null;
  days_manual: boolean;
  content?: string | null;
}

export async function getFollowUp(encounterId: string): Promise<FollowUp> {
  const { data } = await apiClient.get<{ data: FollowUp }>(`/encounters/${encounterId}/follow-up`);
  return data.data;
}

export async function saveFollowUp(encounterId: string, body: FollowUpSave): Promise<FollowUp> {
  const { data } = await apiClient.put<{ data: FollowUp }>(`/encounters/${encounterId}/follow-up`, body);
  return data.data;
}

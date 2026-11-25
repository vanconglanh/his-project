"use client";

// Nội dung bệnh án đang nhập, để cột trái (mục lục) và hộp thoại Kết thúc khám dùng chung với tab Bệnh án.
import { create } from "zustand";
import type { EmrFormValues } from "@/lib/api/types";

export interface EmrFormLive {
  isOutpatient: boolean;
  templateId?: string;
  values: EmrFormValues;
  chiefComplaint: string;
}

interface State {
  live: Record<string, EmrFormLive | undefined>;
  showErrors: Record<string, boolean | undefined>;
  setLive: (id: string, v: EmrFormLive | undefined) => void;
  setShowErrors: (id: string, v: boolean) => void;
}

export const useEmrFormStore = create<State>((set) => ({
  live: {},
  showErrors: {},
  setLive: (id, v) => set((s) => ({ live: { ...s.live, [id]: v } })),
  setShowErrors: (id, v) => set((s) => ({ showErrors: { ...s.showErrors, [id]: v } })),
}));

const savers = new Map<string, () => Promise<boolean>>();

export function registerEmrSave(id: string, fn: () => Promise<boolean>): () => void {
  savers.set(id, fn);
  return () => {
    if (savers.get(id) === fn) savers.delete(id);
  };
}

/** Lưu bệnh án ngay (kể cả khi không có thay đổi, để bản ký dùng đúng mẫu và kết quả CLS mới nhất). */
export async function saveEmrNow(id: string): Promise<boolean> {
  return savers.get(id)?.() ?? true;
}

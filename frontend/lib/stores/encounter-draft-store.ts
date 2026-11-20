"use client";

// HIS-006: nut "Lưu" chung tren header man kham benh.
// Moi tab co du lieu nhap dang ky 1 "saver" (key duy nhat theo encounter). Trang thai dirty
// nam trong Zustand de header/beforeunload phan ung; ham save giu trong Map (khong serialize).

import { useEffect, useRef } from "react";
import { create } from "zustand";

export interface EncounterSaver {
  /** Tra ve true neu luu thanh cong (hoac khong co gi de luu). */
  save: () => Promise<boolean>;
  label: string;
}

interface DraftState {
  /** dirty["<encounterId>:<key>"] = true khi tab co thay doi chua luu */
  dirty: Record<string, boolean>;
  setDirty: (id: string, value: boolean) => void;
  remove: (id: string) => void;
}

export const useEncounterDraftStore = create<DraftState>((set) => ({
  dirty: {},
  setDirty: (id, value) =>
    set((s) => (s.dirty[id] === value ? s : { dirty: { ...s.dirty, [id]: value } })),
  remove: (id) =>
    set((s) => {
      if (!(id in s.dirty)) return s;
      const next = { ...s.dirty };
      delete next[id];
      return { dirty: next };
    }),
}));

const savers = new Map<string, EncounterSaver>();

/**
 * Dang ky saver cho 1 tab. `dirty` cap nhat moi render; `save` luon dung ban moi nhat qua ref.
 */
export function useEncounterSaver(
  encounterId: string,
  key: string,
  dirty: boolean,
  save: () => Promise<boolean>,
  label: string,
) {
  const id = `${encounterId}:${key}`;
  const saveRef = useRef(save);
  useEffect(() => {
    saveRef.current = save;
  });
  const setDirty = useEncounterDraftStore((s) => s.setDirty);
  const remove = useEncounterDraftStore((s) => s.remove);

  useEffect(() => {
    savers.set(id, { save: () => saveRef.current(), label });
    return () => {
      savers.delete(id);
      remove(id);
    };
  }, [id, label, remove]);

  useEffect(() => {
    setDirty(id, dirty);
  }, [id, dirty, setDirty]);
}

/** Co tab nao cua encounter con thay doi chua luu khong. */
export function useEncounterHasUnsaved(encounterId: string) {
  return useEncounterDraftStore((s) =>
    Object.entries(s.dirty).some(([k, v]) => v && k.startsWith(`${encounterId}:`)),
  );
}

/** Luu tat ca tab dang co thay doi. Tra ve danh sach nhan tab luu loi. */
export async function saveAllEncounterDrafts(encounterId: string): Promise<{ saved: string[]; failed: string[] }> {
  const { dirty } = useEncounterDraftStore.getState();
  const saved: string[] = [];
  const failed: string[] = [];
  for (const [id, saver] of savers) {
    if (!id.startsWith(`${encounterId}:`) || !dirty[id]) continue;
    try {
      if (await saver.save()) saved.push(saver.label);
      else failed.push(saver.label);
    } catch {
      failed.push(saver.label);
    }
  }
  return { saved, failed };
}

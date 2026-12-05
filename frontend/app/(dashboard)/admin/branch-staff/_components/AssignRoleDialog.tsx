"use client";

import { useEffect, useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@/components/ui/dialog";
import { apiErrorOf } from "@/components/domain/AdminStates";
import { useAddStaffAssignment } from "@/lib/hooks/use-branch-staff";
import { useAuthStore } from "@/lib/stores/auth-store";
import type { StaffMatrix } from "@/lib/api/branch-staff";

const SELF_MSG = "Không gán hay nâng quyền cho chính mình";
const today = () => new Date().toISOString().slice(0, 10);
const selectCls = "h-9 w-full rounded-md border bg-background px-2 text-sm";

/** Hộp thoại Thêm gán quyền (Figma 741-237) + lỗi tự nâng quyền (741-318). */
export function AssignRoleDialog({ open, onOpenChange, matrix, defaultUserId }: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  matrix: StaffMatrix;
  defaultUserId: string | null;
}) {
  const me = useAuthStore((s) => s.user);
  const add = useAddStaffAssignment();
  const [userId, setUserId] = useState("");
  const [branch, setBranch] = useState<string>("");
  const [roleId, setRoleId] = useState("");
  const [start, setStart] = useState(today());
  const [end, setEnd] = useState("");
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (open) { setUserId(defaultUserId ?? ""); setBranch(""); setRoleId(""); setStart(today()); setEnd(""); setError(null); }
  }, [open, defaultUserId]);

  const role = matrix.roles.find((r) => r.id === roleId);
  const isSelf = !!me && userId !== "" && String(me.id) === userId;
  const levelMismatch = role && ((role.legal_entity_level && branch !== "all") || (!role.legal_entity_level && branch === "all"));

  function submit() {
    setError(null);
    if (!userId || !roleId || !branch) { setError("Chọn đủ người dùng, chi nhánh và vai trò."); return; }
    if (isSelf) { setError(`${SELF_MSG}. Chỉ ghi phần khác: chọn người dùng khác để lưu.`); return; }
    if (levelMismatch) {
      setError(role!.legal_entity_level
        ? "Vai trò cấp pháp nhân chỉ gán ở cột Toàn pháp nhân."
        : "Cột Toàn pháp nhân chỉ dành cho vai trò cấp pháp nhân.");
      return;
    }
    if (end && end < start) { setError("Hiệu lực đến phải sau hiệu lực từ."); return; }
    add.mutate(
      { user_id: userId, branch_id: branch === "all" ? null : Number(branch), role_id: roleId, start_date: start, end_date: end || null },
      {
        onSuccess: () => { toast.success("Đã thêm gán quyền"); onOpenChange(false); },
        onError: (e) => {
          const x = apiErrorOf(e);
          setError(x.code === "SELF_ASSIGN_FORBIDDEN" ? `${SELF_MSG}. Chỉ ghi phần khác.` : x.message);
        },
      },
    );
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Thêm gán quyền</DialogTitle>
          <DialogDescription>
            Chỉ Quản trị cấp pháp nhân gán. Mọi thay đổi được ghi nhật ký. Vai trò áp dụng cho mọi chi nhánh người dùng
            được vào; ngày bắt đầu ở tương lai sẽ được cấp khi tới ngày, hết hiệu lực thì tự thu hồi.
          </DialogDescription>
        </DialogHeader>
        <div className="space-y-3">
          <div className="space-y-1">
            <Label htmlFor="as-user">Người dùng</Label>
            <select id="as-user" className={selectCls} value={userId} onChange={(e) => setUserId(e.target.value)}>
              <option value="">Chọn người dùng…</option>
              {matrix.users.map((u) => (
                <option key={u.user_id} value={u.user_id}>
                  {u.full_name}{me && String(me.id) === u.user_id ? " · chính bạn" : ""}
                </option>
              ))}
            </select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="as-role">Vai trò</Label>
            <select id="as-role" className={selectCls} value={roleId} onChange={(e) => setRoleId(e.target.value)}>
              <option value="">Chọn vai trò…</option>
              {matrix.roles.map((r) => (
                <option key={r.id} value={r.id}>{r.name}{r.legal_entity_level ? " (cấp pháp nhân)" : ""}</option>
              ))}
            </select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="as-branch">Chi nhánh</Label>
            <select id="as-branch" className={selectCls} value={branch} onChange={(e) => setBranch(e.target.value)}>
              <option value="">Chọn chi nhánh…</option>
              <option value="all" disabled={!!role && !role.legal_entity_level}>Toàn pháp nhân</option>
              {matrix.branches.map((b) => (
                <option key={b.id} value={b.id} disabled={!!role?.legal_entity_level}>{b.code} · {b.name}</option>
              ))}
            </select>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div className="space-y-1">
              <Label htmlFor="as-start">Hiệu lực từ</Label>
              <Input id="as-start" type="date" value={start} onChange={(e) => setStart(e.target.value)} />
            </div>
            <div className="space-y-1">
              <Label htmlFor="as-end">Hiệu lực đến (tuỳ chọn)</Label>
              <Input id="as-end" type="date" value={end} onChange={(e) => setEnd(e.target.value)} />
            </div>
          </div>
          {(isSelf || error) && (
            <p role="alert" className="rounded-md border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm text-destructive">
              {error ?? `${SELF_MSG}. Chỉ ghi phần khác.`}
            </p>
          )}
        </div>
        <DialogFooter>
          <Button variant="ghost" onClick={() => onOpenChange(false)}>Hủy</Button>
          <Button onClick={submit} disabled={add.isPending}>{add.isPending ? "Đang lưu..." : "Thêm gán quyền"}</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

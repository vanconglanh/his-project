"use client";

import { useEffect, useMemo, useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@/components/ui/dialog";
import { apiErrorOf } from "@/components/domain/AdminStates";
import { useAddStaffAssignment, useAddStaffAssignmentsBulk } from "@/lib/hooks/use-branch-staff";
import { useAuthStore } from "@/lib/stores/auth-store";
import type { StaffMatrix } from "@/lib/api/branch-staff";
import { cn } from "@/lib/utils";

const SELF_MSG = "Không gán hay nâng quyền cho chính mình";
// Ngày theo giờ địa phương (toISOString trả ngày UTC → 00:00–07:00 giờ VN bị lùi 1 ngày).
const today = () => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
};
const selectCls = "h-9 w-full rounded-md border bg-background px-2 text-sm";

/**
 * Hộp thoại Thêm gán quyền (Figma 741-237) + lỗi tự nâng quyền (741-318).
 * PO: một nhân sự được gán vào NHIỀU chi nhánh — vai trò cấp chi nhánh chọn được nhiều chi nhánh cùng lúc.
 */
export function AssignRoleDialog({ open, onOpenChange, matrix, defaultUserId }: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  matrix: StaffMatrix;
  defaultUserId: string | null;
}) {
  const me = useAuthStore((s) => s.user);
  const add = useAddStaffAssignment();
  const addBulk = useAddStaffAssignmentsBulk();
  const [userId, setUserId] = useState("");
  const [branchIds, setBranchIds] = useState<number[]>([]);
  const [roleId, setRoleId] = useState("");
  const [start, setStart] = useState(today());
  const [end, setEnd] = useState("");
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (open) { setUserId(defaultUserId ?? ""); setBranchIds([]); setRoleId(""); setStart(today()); setEnd(""); setError(null); }
  }, [open, defaultUserId]);

  const role = matrix.roles.find((r) => r.id === roleId);
  const isLegalLevel = !!role?.legal_entity_level;
  const isSelf = !!me && userId !== "" && String(me.id) === userId;
  const pending = add.isPending || addBulk.isPending;

  // Chi nhánh người này đã có đúng vai trò đang chọn → không chọn lại (tránh lỗi trùng).
  const assignedBranchIds = useMemo(() => new Set(
    matrix.assignments
      .filter((a) => a.is_active && a.user_id === userId && a.role_id === roleId && a.branch_id != null)
      .map((a) => a.branch_id as number),
  ), [matrix.assignments, userId, roleId]);
  const selectable = matrix.branches.filter((b) => !assignedBranchIds.has(b.id));
  const allSelected = selectable.length > 0 && selectable.every((b) => branchIds.includes(b.id));

  // Đổi người dùng / vai trò thì bỏ các chi nhánh đã có sẵn vai trò đó khỏi lựa chọn.
  useEffect(() => {
    setBranchIds((ids) => ids.filter((id) => !assignedBranchIds.has(id)));
  }, [assignedBranchIds]);

  function toggle(id: number, checked: boolean) {
    setBranchIds((ids) => (checked ? (ids.includes(id) ? ids : [...ids, id]) : ids.filter((x) => x !== id)));
  }

  function onError(e: unknown) {
    const x = apiErrorOf(e);
    setError(x.code === "SELF_ASSIGN_FORBIDDEN" ? `${SELF_MSG}. Chỉ ghi phần khác.` : x.message);
  }

  function submit() {
    setError(null);
    if (!userId || !roleId || (!isLegalLevel && branchIds.length === 0)) {
      setError("Chọn đủ người dùng, vai trò và ít nhất một chi nhánh.");
      return;
    }
    if (isSelf) { setError(`${SELF_MSG}. Chỉ ghi phần khác: chọn người dùng khác để lưu.`); return; }
    if (end && end < start) { setError("Hiệu lực đến phải sau hiệu lực từ."); return; }

    if (isLegalLevel) {
      add.mutate(
        { user_id: userId, branch_id: null, role_id: roleId, start_date: start, end_date: end || null },
        { onSuccess: () => { toast.success("Đã thêm gán quyền"); onOpenChange(false); }, onError },
      );
      return;
    }
    // Giữ thứ tự chi nhánh như trong ma trận.
    const ordered = matrix.branches.map((b) => b.id).filter((id) => branchIds.includes(id));
    addBulk.mutate(
      { user_id: userId, branch_ids: ordered, role_id: roleId, start_date: start, end_date: end || null },
      {
        onSuccess: (rows) => {
          toast.success(rows.length > 1 ? `Đã gán quyền tại ${rows.length} chi nhánh` : "Đã thêm gán quyền");
          onOpenChange(false);
        },
        onError,
      },
    );
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Thêm gán quyền</DialogTitle>
          <DialogDescription>
            Chỉ Quản trị cấp pháp nhân gán. Mọi thay đổi được ghi nhật ký. Một người có thể được gán vào nhiều chi nhánh;
            ngày bắt đầu ở tương lai sẽ được cấp khi tới ngày, hết hiệu lực thì tự thu hồi.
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
            <div className="flex items-center justify-between">
              <span className="text-sm font-medium">Chi nhánh</span>
              {!isLegalLevel && selectable.length > 0 && (
                <button
                  type="button"
                  className="text-xs text-primary hover:underline"
                  onClick={() => setBranchIds(allSelected ? [] : selectable.map((b) => b.id))}
                >
                  {allSelected ? "Bỏ chọn tất cả" : "Chọn tất cả"}
                </button>
              )}
            </div>
            {isLegalLevel ? (
              <p className="rounded-md border bg-muted/40 px-3 py-2 text-sm">
                Toàn pháp nhân <span className="text-muted-foreground">— vai trò cấp pháp nhân áp dụng cho mọi chi nhánh.</span>
              </p>
            ) : matrix.branches.length === 0 ? (
              <p className="text-sm text-muted-foreground">Chưa có chi nhánh nào.</p>
            ) : (
              <>
                <div className="max-h-48 space-y-1 overflow-y-auto rounded-md border p-2" role="group" aria-label="Chọn chi nhánh">
                  {matrix.branches.map((b) => {
                    const assigned = assignedBranchIds.has(b.id);
                    return (
                      <label
                        key={b.id}
                        className={cn("flex items-center gap-2 rounded px-1 py-1 text-sm",
                          assigned ? "text-muted-foreground" : "cursor-pointer hover:bg-muted/40")}
                      >
                        <Checkbox
                          checked={assigned || branchIds.includes(b.id)}
                          disabled={assigned}
                          onCheckedChange={(v) => toggle(b.id, v === true)}
                          aria-label={`${b.code} · ${b.name}`}
                        />
                        <span>{b.code} · {b.name}</span>
                        {assigned && <span className="ml-auto text-xs">Đã có vai trò này</span>}
                      </label>
                    );
                  })}
                </div>
                <p className="text-xs text-muted-foreground">
                  Đã chọn {branchIds.length} chi nhánh. Mỗi chi nhánh tạo một dòng gán riêng, gỡ được từng dòng.
                </p>
                <p role="note" className="rounded-md border border-amber-300 bg-amber-50 px-3 py-2 text-xs text-amber-900">
                  Lưu ý: vai trò chỉ có hiệu lực khi người dùng làm việc tại chi nhánh đã chọn. Ở chế độ Tất cả chi
                  nhánh (chỉ xem và duyệt), quyền được tính gộp theo mọi chi nhánh được gán.
                </p>
              </>
            )}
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
          <Button onClick={submit} disabled={pending}>
            {pending ? "Đang lưu..." : !isLegalLevel && branchIds.length > 1 ? `Gán vào ${branchIds.length} chi nhánh` : "Thêm gán quyền"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

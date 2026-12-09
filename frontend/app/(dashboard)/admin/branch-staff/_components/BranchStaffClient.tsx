"use client";

import { useState } from "react";
import { Plus, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { AdminEmpty, AdminForbidden, AdminLoading, apiErrorOf } from "@/components/domain/AdminStates";
import { useHasPermission } from "@/lib/hooks/use-users";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { useBranches } from "@/lib/hooks/use-branches";
import { useBranchStaff, useRemoveStaffAssignment, useStaffMatrix } from "@/lib/hooks/use-branch-staff";
import { CHANGE_TYPE_LABELS, type StaffAssignment, type StaffMatrix } from "@/lib/api/branch-staff";
import { formatDate, formatDateTime } from "@/lib/utils/format";
import { cn } from "@/lib/utils";
import { AssignRoleDialog } from "./AssignRoleDialog";

/** Ma trận Người dùng × (Toàn pháp nhân, chi nhánh) — Figma 659-252. Không có quyền gán → góc nhìn chỉ xem 659-417. */
export function BranchStaffClient() {
  // PO (Lark 09/12): Quản trị viên toàn pháp nhân phải luôn thấy ma trận gán quyền (chọn nhiều chi nhánh), không rơi
  // vào góc nhìn chỉ xem. Quản trị viên (JWT is_super_admin, không nhồi danh sách quyền) → usePermissions().has.
  const { has } = usePermissions();
  const canAssignByMe = useHasPermission("branch.assign_user");
  const canAssign = has("branch.assign_user") || canAssignByMe;
  return canAssign ? <MatrixView /> : <BranchReadOnlyView />;
}

function MatrixView() {
  const { data, isLoading, error } = useStaffMatrix();
  const [selectedUser, setSelectedUser] = useState<string | null>(null);
  const [dialogOpen, setDialogOpen] = useState(false);
  const remove = useRemoveStaffAssignment();

  if (isLoading) return <AdminLoading />;
  if (error) {
    const e = apiErrorOf(error);
    return e.status === 403
      ? <AdminForbidden description="Chỉ Quản trị cấp pháp nhân được gán quyền." />
      : <AdminForbidden title="Không tải được dữ liệu" description={e.message} />;
  }
  if (!data) return null;

  const active = data.assignments.filter((a) => a.is_active);
  const cell = (userId: string, branchId: number | null): StaffAssignment[] =>
    active.filter((a) => a.user_id === userId && (a.branch_id ?? null) === branchId);
  const selected = data.users.find((u) => u.user_id === selectedUser) ?? null;
  // Một nhân sự thuộc được NHIỀU chi nhánh (yêu cầu PO) — tóm tắt các chi nhánh người đang chọn được gán.
  const selectedBranchCodes = selected
    ? data.branches
        .filter((b) => active.some((a) => a.user_id === selected.user_id && a.branch_id === b.id))
        .map((b) => b.code)
    : [];
  const branchLabel = (id: number | null) =>
    id == null ? "Toàn pháp nhân" : data.branches.find((b) => b.id === id)?.code ?? `#${id}`;

  return (
    <div className="space-y-4">
      <div className="flex justify-end">
        <Button size="sm" onClick={() => setDialogOpen(true)}>
          <Plus className="mr-1 h-4 w-4" />Gán người dùng vào chi nhánh
        </Button>
      </div>

      {data.users.length === 0 ? (
        <AdminEmpty title="Chưa có người dùng nào" />
      ) : (
        <div className="grid gap-4 lg:grid-cols-[1fr_360px]">
          <div className="overflow-x-auto rounded-xl border bg-card">
            <table className="w-full text-sm">
              <thead className="text-xs text-muted-foreground">
                <tr className="border-b">
                  <th className="px-4 py-2 text-left font-medium">Người dùng</th>
                  <th className="px-4 py-2 text-left font-medium">Toàn pháp nhân</th>
                  {data.branches.map((b) => (
                    <th key={b.id} className="px-4 py-2 text-left font-medium" title={b.name}>{b.code}</th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {data.users.map((u) => (
                  <tr
                    key={u.user_id}
                    onClick={() => setSelectedUser(u.user_id)}
                    className={cn("cursor-pointer border-b last:border-0 hover:bg-muted/40",
                      selectedUser === u.user_id && "bg-primary/5")}
                  >
                    <td className="px-4 py-2.5 font-medium">{u.full_name}</td>
                    <MatrixCell items={cell(u.user_id, null)} />
                    {data.branches.map((b) => <MatrixCell key={b.id} items={cell(u.user_id, b.id)} />)}
                  </tr>
                ))}
              </tbody>
            </table>
            <p className="border-t px-4 py-3 text-xs text-muted-foreground">
              Một người có nhiều dòng gán, mỗi dòng gồm chi nhánh và vai trò. Cột Toàn pháp nhân chỉ dành cho vai trò cấp pháp nhân.
            </p>
          </div>

          <aside className="h-fit space-y-3 rounded-xl border bg-card p-4">
            {selected ? (
              <>
                <div className="flex items-center justify-between gap-2">
                  <h3 className="text-sm font-semibold">Gán quyền · {selected.full_name}</h3>
                  <Button size="sm" variant="outline" className="h-7 px-2 text-xs" onClick={() => setDialogOpen(true)}>
                    <Plus className="mr-1 h-3.5 w-3.5" />Thêm gán
                  </Button>
                </div>
                <p className="text-xs text-muted-foreground">Chỉ Quản trị cấp pháp nhân gán.</p>
                <p className="text-xs">
                  {selectedBranchCodes.length === 0
                    ? "Chưa thuộc chi nhánh nào."
                    : `Đang thuộc ${selectedBranchCodes.length} chi nhánh: ${selectedBranchCodes.join(", ")}`}
                  <span className="text-muted-foreground"> · Một người được gán vào nhiều chi nhánh.</span>
                </p>
                <table className="w-full text-xs">
                  <thead className="text-muted-foreground">
                    <tr className="border-b">
                      <th className="py-1 text-left font-medium">Chi nhánh</th>
                      <th className="py-1 text-left font-medium">Vai trò</th>
                      <th className="py-1 text-left font-medium">Hiệu lực</th>
                      <th />
                    </tr>
                  </thead>
                  <tbody>
                    {active.filter((a) => a.user_id === selected.user_id).map((a) => (
                      <tr key={a.id} className="border-b last:border-0">
                        <td className="py-1.5">{branchLabel(a.branch_id)}</td>
                        <td className="py-1.5">{a.role_name}</td>
                        <td className="py-1.5">
                          Từ {formatDate(a.start_date)}{a.end_date ? ` đến ${formatDate(a.end_date)}` : ""}
                        </td>
                        <td className="py-1.5 text-right">
                          <Button
                            variant="ghost" size="icon" className="h-7 w-7 text-destructive"
                            title="Gỡ quyền" disabled={remove.isPending}
                            onClick={() => {
                              if (!window.confirm(`Gỡ vai trò ${a.role_name} tại ${branchLabel(a.branch_id)}?`)) return;
                              remove.mutate(a.id, {
                                onSuccess: () => toast.success("Đã gỡ quyền"),
                                onError: (e) => toast.error(apiErrorOf(e).message),
                              });
                            }}
                          ><Trash2 className="h-4 w-4" /></Button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
                {active.every((a) => a.user_id !== selected.user_id) && (
                  <p className="text-xs text-muted-foreground">Người này chưa có dòng gán nào.</p>
                )}
                <p className="text-xs text-muted-foreground">Không gán hay nâng quyền cho chính mình.</p>
              </>
            ) : (
              <p className="text-sm text-muted-foreground">Chọn một người dùng để xem và chỉnh các dòng gán quyền.</p>
            )}
          </aside>
        </div>
      )}

      <ChangeLog data={data} />
      <AssignRoleDialog open={dialogOpen} onOpenChange={setDialogOpen} matrix={data} defaultUserId={selectedUser} />
    </div>
  );
}

function MatrixCell({ items }: { items: StaffAssignment[] }) {
  return (
    <td className="px-4 py-2.5">
      {items.length === 0
        ? <span className="text-muted-foreground">—</span>
        : <div className="flex flex-col gap-0.5">{items.map((a) => <span key={a.id}>{a.role_name}</span>)}</div>}
    </td>
  );
}

function ChangeLog({ data }: { data: StaffMatrix }) {
  return (
    <section className="rounded-xl border bg-card">
      <h3 className="border-b px-4 py-3 text-sm font-semibold">Nhật ký thay đổi</h3>
      {data.recent_changes.length === 0 ? (
        <p className="p-4 text-sm text-muted-foreground">Chưa có thay đổi nào.</p>
      ) : (
        <ul className="divide-y text-sm">
          {data.recent_changes.map((c) => (
            <li key={c.id} className="px-4 py-2">
              <span className="text-xs text-muted-foreground">{formatDateTime(c.changed_at)}</span>
              {" · "}{c.actor_name ?? "—"} · {CHANGE_TYPE_LABELS[c.change_type] ?? c.change_type}
              {c.object_label ? ` · ${c.object_label}` : ""}
              {(c.old_value || c.new_value) && (
                <span className="text-muted-foreground"> ({c.old_value ?? "Chưa có"} → {c.new_value ?? "—"})</span>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

/** Nhân sự chi nhánh — chỉ xem (Figma 659-417). Không có nút thêm / sửa / gỡ. */
function BranchReadOnlyView() {
  const { data: branches } = useBranches();
  const list = branches?.data ?? [];
  const [picked, setPicked] = useState<number | null>(null);
  const branchId = picked ?? list[0]?.id ?? null;
  const current = list.find((b) => b.id === branchId);
  const { data, isLoading, error } = useBranchStaff(branchId);
  const err = error ? apiErrorOf(error) : null;

  return (
    <div className="space-y-4">
      <div className="flex items-center gap-2">
        <label htmlFor="branch-pick" className="text-sm font-medium">Nhân sự chi nhánh</label>
        <select
          id="branch-pick"
          className="h-9 rounded-md border bg-background px-2 text-sm"
          value={branchId ?? ""}
          onChange={(e) => setPicked(Number(e.target.value))}
        >
          {list.map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
        </select>
      </div>
      <p className="text-sm text-muted-foreground">
        Chỉ xem. Muốn thêm người hoặc đổi vai trò, liên hệ Quản lý hệ thống. Chi nhánh không gán quyền.
      </p>

      {branchId == null || isLoading ? (
        <AdminLoading />
      ) : err?.code === "BRANCH_FORBIDDEN" || err?.status === 403 ? (
        <AdminForbidden description={`Tài khoản của bạn chỉ có vai trò ở chi nhánh được gán. Bạn không xem được nhân sự của ${current?.code ?? "chi nhánh này"}.`} />
      ) : err ? (
        <AdminForbidden title="Không tải được dữ liệu" description={err.message} />
      ) : (data ?? []).length === 0 ? (
        <AdminEmpty title={`${current?.code ?? "Chi nhánh"} chưa có nhân sự nào được gán`} />
      ) : (
        <div className="overflow-x-auto rounded-xl border bg-card">
          <table className="w-full text-sm">
            <thead className="text-xs text-muted-foreground">
              <tr className="border-b">
                <th className="px-4 py-2 text-left font-medium">Người dùng</th>
                <th className="px-4 py-2 text-left font-medium">Vai trò tại chi nhánh</th>
                <th className="px-4 py-2 text-left font-medium">Trạng thái</th>
              </tr>
            </thead>
            <tbody>
              {data!.map((r) => (
                <tr key={r.user_id} className="border-b last:border-0">
                  <td className="px-4 py-2.5 font-medium">{r.full_name}</td>
                  <td className="px-4 py-2.5">{r.roles || "—"}</td>
                  <td className="px-4 py-2.5">{r.status}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

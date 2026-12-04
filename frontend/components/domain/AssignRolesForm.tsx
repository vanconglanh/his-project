"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Label } from "@/components/ui/label";
import { Loader2 } from "lucide-react";
import { useAssignRoles } from "@/lib/hooks/use-users";
import { useRoles } from "@/lib/hooks/use-roles";
import type { UserResponse } from "@/lib/api/types";

// Danh sach vai tro lay tu API (gom ca vai tro tuy chinh admin tao); fallback khi chua tai xong.
const FALLBACK_ROLES = [
  { code: "admin", label: "Quản trị viên" },
  { code: "bac_si", label: "Bác sĩ" },
  { code: "le_tan", label: "Lễ tân" },
  { code: "dieu_duong", label: "Điều dưỡng" },
  { code: "duoc_si", label: "Dược sĩ" },
  { code: "ke_toan", label: "Kế toán" },
  { code: "thu_ngan", label: "Thu ngân" },
  { code: "quan_ly_kho", label: "Quản lý kho" },
  { code: "nhan_su_chi_nhanh", label: "Nhân sự chi nhánh" },
  { code: "ky_thuat_vien", label: "Kỹ thuật viên" },
];

interface AssignRolesFormProps {
  user: UserResponse;
  onClose: () => void;
}

export function AssignRolesForm({ user, onClose }: AssignRolesFormProps) {
  const [selected, setSelected] = useState<string[]>(user.roles.map((r) => r.code));
  const assignMutation = useAssignRoles();
  const { data: apiRoles } = useRoles();
  const roles =
    apiRoles && apiRoles.length > 0
      ? apiRoles.map((r) => ({ code: r.code, label: r.name }))
      : FALLBACK_ROLES;

  function toggleRole(code: string) {
    setSelected((prev) =>
      prev.includes(code) ? prev.filter((r) => r !== code) : [...prev, code]
    );
  }

  async function handleSubmit() {
    await assignMutation.mutateAsync({ id: user.id, role_codes: selected });
    onClose();
  }

  return (
    <div className="space-y-4">
      <p className="text-sm text-muted-foreground">
        Chọn vai trò cho <span className="font-medium text-foreground">{user.full_name}</span>
      </p>

      <div className="grid grid-cols-2 gap-3">
        {roles.map((role) => (
          <div key={role.code} className="flex items-center gap-2">
            <Checkbox
              id={`assign-${role.code}`}
              checked={selected.includes(role.code)}
              onCheckedChange={() => toggleRole(role.code)}
            />
            <Label htmlFor={`assign-${role.code}`} className="font-normal cursor-pointer">
              {role.label}
            </Label>
          </div>
        ))}
      </div>

      <div className="flex justify-end gap-3 pt-2">
        <Button variant="outline" onClick={onClose} disabled={assignMutation.isPending}>
          Huỷ
        </Button>
        <Button onClick={handleSubmit} disabled={assignMutation.isPending || selected.length === 0}>
          {assignMutation.isPending && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
          Lưu vai trò
        </Button>
      </div>
    </div>
  );
}

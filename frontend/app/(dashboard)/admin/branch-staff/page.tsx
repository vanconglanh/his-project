import type { Metadata } from "next";
import { BranchStaffClient } from "./_components/BranchStaffClient";

export const metadata: Metadata = { title: "Nhân sự và phân quyền" };

export default function BranchStaffPage() {
  return (
    <div className="space-y-6">
      <div>
        <h2 className="text-xl font-bold tracking-tight">Nhân sự và phân quyền</h2>
        <p className="text-sm text-muted-foreground">
          Gán người dùng vào chi nhánh theo vai trò. Bảng gán quyết định chi nhánh người dùng được vào; vai trò được
          gán áp dụng cho mọi chi nhánh người đó được vào. Vai trò có hiệu lực từ ngày bắt đầu và tự thu hồi sau ngày
          hết hiệu lực (người dùng cần đăng nhập lại để nhận thay đổi).
        </p>
      </div>
      <BranchStaffClient />
    </div>
  );
}

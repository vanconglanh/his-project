import type { Metadata } from "next";
import { BranchStaffClient } from "./_components/BranchStaffClient";

export const metadata: Metadata = { title: "Nhân sự và phân quyền" };

export default function BranchStaffPage() {
  return (
    <div className="space-y-6">
      <div>
        <h2 className="text-xl font-bold tracking-tight">Nhân sự và phân quyền</h2>
        <p className="text-sm text-muted-foreground">
          Gán người dùng vào chi nhánh theo vai trò. Quyền truy cập chi nhánh chỉ lấy từ bảng gán này.
        </p>
      </div>
      <BranchStaffClient />
    </div>
  );
}

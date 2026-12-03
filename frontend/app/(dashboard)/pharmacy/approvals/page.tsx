import type { Metadata } from "next";
import { PageHeader } from "@/components/ui/page-header";
import { ApprovalQueueClient } from "./ApprovalQueueClient";

export const metadata: Metadata = { title: "Hàng chờ duyệt" };

export default function ApprovalQueuePage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Hàng chờ duyệt"
        description="Phiếu chờ bạn duyệt, xếp theo thời gian chờ. PO, GRN, chuyển kho và điều chỉnh tồn nằm chung một danh sách."
      />
      <ApprovalQueueClient />
    </div>
  );
}

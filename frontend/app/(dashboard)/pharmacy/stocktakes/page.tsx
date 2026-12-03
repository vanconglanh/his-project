import type { Metadata } from "next";
import { PageHeader } from "@/components/ui/page-header";
import { StocktakeListClient } from "./StocktakeListClient";

export const metadata: Metadata = { title: "Kiểm kê kho" };

export default function StocktakesPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Kiểm kê kho" description="Đếm tồn thực tế theo kho và lô; chênh lệch thành phiếu điều chỉnh, kế toán duyệt mới đổi tồn." />
      <StocktakeListClient />
    </div>
  );
}

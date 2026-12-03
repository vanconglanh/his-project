import type { Metadata } from "next";
import { TransferDetailSwitch } from "./TransferDetailSwitch";

export const metadata: Metadata = { title: "Phiếu chuyển kho" };

export default async function StockTransferDetailPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <div className="space-y-6">
      <TransferDetailSwitch id={id} />
    </div>
  );
}

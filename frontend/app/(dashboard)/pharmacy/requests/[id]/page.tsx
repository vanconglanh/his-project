import { StockRequestEditor } from "@/components/domain/kho/StockRequestEditor";

export default async function StockRequestDetailPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return <StockRequestEditor id={id} />;
}

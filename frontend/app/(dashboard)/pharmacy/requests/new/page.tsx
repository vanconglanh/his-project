import { StockRequestEditor } from "@/components/domain/kho/StockRequestEditor";

export default async function NewStockRequestPage({ searchParams }: { searchParams: Promise<{ drug?: string }> }) {
  const { drug } = await searchParams;
  return <StockRequestEditor id={null} drugId={drug ?? null} />;
}

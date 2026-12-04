import { StocktakeEditor } from "@/components/domain/kho/StocktakeEditor";

export default async function StocktakeDetailPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return <StocktakeEditor id={id} />;
}

import { PoEditor } from "@/components/domain/kho/PoEditor";

export default async function PoDetailPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return <PoEditor id={id} />;
}

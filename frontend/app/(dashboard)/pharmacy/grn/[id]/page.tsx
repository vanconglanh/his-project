import { GrnEditor } from "@/components/domain/kho/GrnEditor";

export default async function GrnDetailPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return <GrnEditor id={id} />;
}

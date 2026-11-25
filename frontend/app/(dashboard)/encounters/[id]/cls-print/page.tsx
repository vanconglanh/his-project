import { redirect } from "next/navigation";

// HIS-041: trang in HTML cũ đã thay bằng PDF xem trước trong màn khám (nút In)
export default async function Page({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  redirect(`/encounters/${id}?tab=cls-orders`);
}

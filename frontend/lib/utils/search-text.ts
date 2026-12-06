/**
 * Chuẩn hoá chuỗi để so khớp tìm kiếm tiếng Việt (UAT R7 BUG-R7-1 ticket #35).
 * Dữ liệu có thể lưu dạng Unicode tổ hợp NFD còn bàn phím gõ NFC, nên cả hai phía
 * đều phải chuẩn hoá: tách dấu (NFD) → bỏ dấu → đ/Đ → d → chữ thường → gộp khoảng trắng.
 * Kết quả: "Quận 7", "QUẬN 7", "quan 7" đều khớp "PHÒNG KHÁM ... QUẬN 7".
 */
export function foldSearchText(value: string | null | undefined): string {
  if (!value) return "";
  return value
    .normalize("NFD")
    .replace(/\p{M}/gu, "")
    .replace(/[đĐ]/g, "d")
    .toLowerCase()
    .replace(/\s+/g, " ")
    .trim();
}

/** true nếu `haystack` chứa `query` sau khi chuẩn hoá (query rỗng → luôn khớp). */
export function matchesSearch(haystack: string | null | undefined, query: string | null | undefined): boolean {
  const q = foldSearchText(query);
  return q === "" || foldSearchText(haystack).includes(q);
}

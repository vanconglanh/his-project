import apiClient from "./client";
import type { ApiResponse } from "./types";

// ─── Danh muc hanh chinh: Tinh/Thanh -> Quan/Huyen -> Phuong/Xa ───────────────

export interface AdministrativeUnit {
  code: string;
  name: string;
  name_with_type: string;
}

/** GET /api/v1/catalog/provinces */
export async function getProvinces(): Promise<AdministrativeUnit[]> {
  const res = await apiClient.get<ApiResponse<AdministrativeUnit[]>>("/catalog/provinces");
  return res.data.data ?? [];
}

/** GET /api/v1/catalog/districts?provinceCode= */
export async function getDistricts(provinceCode: string): Promise<AdministrativeUnit[]> {
  const res = await apiClient.get<ApiResponse<AdministrativeUnit[]>>("/catalog/districts", {
    params: { provinceCode },
  });
  return res.data.data ?? [];
}

/** GET /api/v1/catalog/wards?districtCode= */
export async function getWards(districtCode: string): Promise<AdministrativeUnit[]> {
  const res = await apiClient.get<ApiResponse<AdministrativeUnit[]>>("/catalog/wards", {
    params: { districtCode },
  });
  return res.data.data ?? [];
}

/** Phuong/xa loc truc tiep theo tinh (bo qua cap huyen) — kem quan/huyen de phan biet ten trung. */
export interface WardInProvince extends AdministrativeUnit {
  district_code: string;
  district_name: string | null;
}

/** GET /api/v1/catalog/wards?provinceCode= (HIS-018) */
export async function getWardsByProvince(provinceCode: string): Promise<WardInProvince[]> {
  const res = await apiClient.get<ApiResponse<WardInProvince[]>>("/catalog/wards", {
    params: { provinceCode },
  });
  return res.data.data ?? [];
}

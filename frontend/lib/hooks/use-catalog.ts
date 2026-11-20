"use client";

import { useQuery } from "@tanstack/react-query";
import * as catalogApi from "@/lib/api/catalog";
import type { AdministrativeUnit } from "@/lib/api/catalog";

// Danh muc hanh chinh gan nhu khong doi -> cache dai (60 phut).
const CATALOG_STALE_TIME = 60 * 60_000;

export function useProvinces() {
  return useQuery<AdministrativeUnit[]>({
    queryKey: ["catalog", "provinces"],
    queryFn: catalogApi.getProvinces,
    staleTime: CATALOG_STALE_TIME,
  });
}

export function useDistricts(provinceCode: string | undefined) {
  return useQuery<AdministrativeUnit[]>({
    queryKey: ["catalog", "districts", provinceCode],
    queryFn: () => catalogApi.getDistricts(provinceCode as string),
    enabled: !!provinceCode,
    staleTime: CATALOG_STALE_TIME,
  });
}

export function useWards(districtCode: string | undefined) {
  return useQuery<AdministrativeUnit[]>({
    queryKey: ["catalog", "wards", districtCode],
    queryFn: () => catalogApi.getWards(districtCode as string),
    enabled: !!districtCode,
    staleTime: CATALOG_STALE_TIME,
  });
}

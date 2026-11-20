// HIS-018: tach chuoi dia chi dan nguyen o thanh Tinh/TP + Phuong/Xa + phan con lai (so nha, duong).
// Khop TU CUOI chuoi: tinh/TP truoc, sau do (bo qua quan/huyen neu co) toi phuong/xa thuoc tinh do.
// Khong phan biet dau/hoa thuong, bo tien to "TP.", "Tỉnh", "Phường", "P.", "Xã", "Quận"...

export interface AddressUnit {
  code: string;
  name: string;
  district_code?: string;
}

export interface ParsedAddress {
  provinceCode?: string;
  wardCode?: string;
  /** Phan con lai sau khi bo tinh/quan/phuong — so nha, ten duong. */
  street: string;
}

/** Bo dau tieng Viet, ve chu thuong, chi giu chu + so. */
export function normalizeVi(s: string): string {
  return s
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/[đĐ]/g, "d")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, " ")
    .trim()
    // "Phường 02" trong danh muc == "P.2" nguoi dung go
    .replace(/\b0+(\d)/g, "$1");
}

const PROVINCE_PREFIXES = [["thanh", "pho"], ["tp"], ["tinh"]];
const DISTRICT_PREFIXES = [["quan"], ["q"], ["huyen"], ["h"], ["thi", "xa"], ["tx"], ["thanh", "pho"], ["tp"]];
const WARD_PREFIXES = [["phuong"], ["p"], ["xa"], ["x"], ["thi", "tran"], ["tt"], ["dac", "khu"]];

// Ten goi tat pho bien -> ten trong danh muc (da normalize).
const PROVINCE_ALIASES: Record<string, string> = {
  hcm: "ho chi minh",
  tphcm: "ho chi minh",
  "sai gon": "ho chi minh",
  hn: "ha noi",
};

interface Word {
  raw: string;
  norm: string;
}

/** Tach tu, giu tu goc (raw) o token dau de ghep lai phan so nha/duong. */
function toWords(text: string): Word[] {
  const out: Word[] = [];
  for (const raw of text.split(/[\s,;.]+/)) {
    const tokens = normalizeVi(raw)
      .split(" ")
      .filter(Boolean)
      // "P1", "Q10" viet lien -> tien to + so
      .flatMap((t) => {
        const m = /^(p|q|f)(\d+)$/.exec(t);
        return m ? [m[1] === "f" ? "p" : m[1], m[2]] : [t];
      });
    tokens.forEach((norm, i) => out.push({ raw: i === 0 ? raw : "", norm }));
  }
  return out;
}

/** Do dai hau to khop (so tu), 0 neu khong khop. */
function suffixLen(words: Word[], end: number, tokens: string[]): number {
  if (tokens.length === 0 || tokens.length > end) return 0;
  for (let i = 0; i < tokens.length; i++) {
    if (words[end - tokens.length + i].norm !== tokens[i]) return 0;
  }
  return tokens.length;
}

/** Bo tien to (vd "thanh pho", "phuong") ngay truoc vi tri end; tra ve vi tri moi va co bo duoc khong. */
function stripPrefix(words: Word[], end: number, prefixes: string[][]): { end: number; stripped: boolean } {
  let best = 0;
  for (const p of prefixes) best = Math.max(best, suffixLen(words, end, p));
  return { end: end - best, stripped: best > 0 };
}

interface Match<T> {
  unit: T;
  start: number;
}

/**
 * Tim don vi co ten khop hau to words[0..end). Ten chi gom so (vd "Phường 1", "Quận 3")
 * bat buoc co tien to de tranh nham so nha. Uu tien ten dai nhat.
 */
function matchUnit<T extends AddressUnit>(
  words: Word[],
  end: number,
  units: T[],
  prefixes: string[][],
  aliases?: Record<string, string>,
): Match<T>[] {
  const out: Match<T>[] = [];
  let bestLen = 0;
  const tryName = (unit: T, name: string) => {
    const tokens = name.split(" ");
    const n = suffixLen(words, end, tokens);
    if (n === 0) return;
    const { end: start, stripped } = stripPrefix(words, end - n, prefixes);
    if (/^\d+$/.test(name) && !stripped) return;
    if (n > bestLen) {
      bestLen = n;
      out.length = 0;
    }
    if (n === bestLen && !out.some((m) => m.unit.code === unit.code)) out.push({ unit, start });
  };
  for (const u of units) {
    const name = normalizeVi(u.name);
    tryName(u, name);
    if (aliases) {
      for (const [alias, target] of Object.entries(aliases)) if (target === name) tryName(u, alias);
    }
  }
  return out;
}

function remainder(words: Word[], end: number): string {
  return words
    .slice(0, end)
    .map((w) => w.raw)
    .filter(Boolean)
    .join(" ")
    .replace(/[\s,;-]+$/, "")
    .trim();
}

/** Buoc 1: tim tinh/TP o cuoi chuoi. */
export function matchProvince<T extends AddressUnit>(text: string, provinces: T[]) {
  const words = toWords(text);
  const m = matchUnit(words, words.length, provinces, PROVINCE_PREFIXES, PROVINCE_ALIASES);
  return m.length === 1 ? { province: m[0].unit, words, end: m[0].start } : null;
}

/**
 * Buoc 2: trong phan truoc tinh, bo qua quan/huyen (neu go kem) roi tim phuong/xa.
 * Ten phuong trung nhau trong cung tinh (danh muc cu) -> dung quan/huyen da go de chon, khong thi bo trong.
 */
export function parseAddress<P extends AddressUnit, W extends AddressUnit>(
  text: string,
  provinces: P[],
  wardsOf: (provinceCode: string) => W[],
  districtsOf?: (provinceCode: string) => AddressUnit[],
): ParsedAddress {
  const pm = matchProvince(text, provinces);
  if (!pm) return { street: text.trim() };
  const { words } = pm;
  let end = pm.end;
  const wards = wardsOf(pm.province.code);

  let districtCode: string | undefined;
  const districts = districtsOf?.(pm.province.code) ?? [];
  const dm = matchUnit(words, end, districts, DISTRICT_PREFIXES);
  // Chi coi la quan/huyen khi phia truoc con khop duoc phuong/xa, tranh nuot nham ten phuong trung ten huyen.
  if (dm.length === 1 && matchUnit(words, dm[0].start, wards, WARD_PREFIXES).length > 0) {
    districtCode = dm[0].unit.code;
    end = dm[0].start;
  }

  let wm = matchUnit(words, end, wards, WARD_PREFIXES);
  if (wm.length > 1 && districtCode) wm = wm.filter((m) => m.unit.district_code === districtCode);
  if (wm.length !== 1) {
    return { provinceCode: pm.province.code, street: remainder(words, end) };
  }
  return {
    provinceCode: pm.province.code,
    wardCode: wm[0].unit.code,
    street: remainder(words, wm[0].start),
  };
}

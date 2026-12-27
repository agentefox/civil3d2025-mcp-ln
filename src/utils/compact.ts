/**
 * Salida compacta para las herramientas (v2.5): JSON sin sangría y decimales recortados.
 * En el uso real, la sangría de JSON.stringify(x, null, 2) era hasta ~35% de los tokens de
 * cada respuesta de civil3d_query/civil3d_execute (listas de handles y coordenadas).
 * CIVIL3D_COMPACT=false vuelve al formato con sangría.
 */
const COMPACT = process.env.CIVIL3D_COMPACT?.trim().toLowerCase() !== "false";
const MAX_CHARS = Number(process.env.CIVIL3D_MAX_CHARS ?? 40000);

function round(_k: string, v: unknown) {
  return typeof v === "number" && !Number.isInteger(v) ? Math.round(v * 10000) / 10000 : v;
}

// v2.6: quita de los objetos los campos null, "", [] y {} (los elementos de los arreglos se conservan).
function prune(v: unknown): unknown {
  if (Array.isArray(v)) return v.map(prune);
  if (v && typeof v === "object") {
    const out: Record<string, unknown> = {};
    for (const [k, x] of Object.entries(v as Record<string, unknown>)) {
      const c = prune(x);
      if (c === null || c === undefined || c === "") continue;
      if (Array.isArray(c) && c.length === 0) continue;
      if (typeof c === "object" && !Array.isArray(c) && Object.keys(c as object).length === 0) continue;
      out[k] = c;
    }
    return out;
  }
  return v;
}

export function compact(obj: unknown): string {
  if (typeof obj === "string") return obj;
  let s = COMPACT ? JSON.stringify(prune(obj), round) : JSON.stringify(obj, null, 2);
  if (s === undefined) s = "null";
  if (MAX_CHARS > 0 && s.length > MAX_CHARS) {
    s = s.slice(0, MAX_CHARS) +
      `…[recortado: ${s.length} caracteres; filtra, pagina o devuelve menos campos]`;
  }
  return s;
}

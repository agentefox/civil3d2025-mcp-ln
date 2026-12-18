import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import * as fs from "fs";
import * as path from "path";
import { fileURLToPath } from "url";
import { withApplicationConnection } from "../utils/ConnectionManager.js";
import { getConfig } from "../utils/config.js";
import { createLogger } from "../utils/logger.js";
import { compact } from "../utils/compact.js";

const log = createLogger("RecipeTools");

/**
 * v2.2 (Ing. Leonard Natividad): recetas C# probadas, guardadas en la carpeta recipes/ del MCP.
 * Se ejecutan con una llamada corta (nombre + parámetros) en lugar de reenviar el código completo,
 * lo que reduce los tokens y evita errores de transcripción. Agregar o corregir una receta solo
 * requiere editar el .csx: no hay que recompilar ni reiniciar.
 *
 * Encabezado de cada receta:
 *   // @description texto
 *   // @write true|false
 *   // @param nombre tipo valorPorDefecto | descripción      (tipo: string, string[], number, bool)
 */

const here = path.dirname(fileURLToPath(import.meta.url)); // build/tools
const RECIPES_DIR = path.resolve(here, "..", "..", "recipes");

type Param = { name: string; type: string; def: string; desc: string };
type Recipe = { name: string; description: string; write: boolean; params: Param[]; body: string };

function load(name: string): Recipe | null {
  const file = path.join(RECIPES_DIR, name.endsWith(".csx") ? name : `${name}.csx`);
  if (!fs.existsSync(file)) return null;
  const body = fs.readFileSync(file, "utf8");
  const r: Recipe = { name: path.basename(file, ".csx"), description: "", write: true, params: [], body };
  for (const line of body.split(/\r?\n/)) {
    const m = line.match(/^\/\/\s*@(\w+)\s*(.*)$/);
    if (!m) continue;
    if (m[1] === "description") r.description = m[2].trim();
    else if (m[1] === "write") r.write = m[2].trim() !== "false";
    else if (m[1] === "param") {
      const [left, desc = ""] = m[2].split("|");
      const parts = left.trim().split(/\s+/);
      r.params.push({ name: parts[0], type: parts[1], def: parts.slice(2).join(" "), desc: desc.trim() });
    }
  }
  return r;
}

const csStr = (s: string) => `@"${String(s).replace(/"/g, '""')}"`;

function declare(p: Param, value: unknown): string {
  let v: unknown = value;
  if (v === undefined || v === null || v === "") {
    if (p.name === "template" && !p.def) v = getConfig().templatePath;
    else v = p.type === "string[]" ? (p.def ? p.def.split(",").map((s) => s.trim()) : []) : p.def;
  }
  switch (p.type) {
    case "string[]": {
      const arr = Array.isArray(v) ? v : String(v).split(",").map((s) => s.trim()).filter((s) => s.length);
      return `var ${p.name} = new string[]{${arr.map((x) => csStr(String(x))).join(",")}};`;
    }
    case "number": {
      const n = Number(v);
      if (!Number.isFinite(n)) throw new Error(`Parámetro ${p.name}: número no válido (${v}).`);
      return `double ${p.name} = ${n};`;
    }
    case "bool":
      return `bool ${p.name} = ${String(v) === "true" ? "true" : "false"};`;
    default:
      return `string ${p.name} = ${csStr(String(v ?? ""))};`;
  }
}

export function registerRecipeTools(server: McpServer) {
  server.tool(
    "civil3d_recipes",
    "Lista las recetas C# probadas del MCP (carpeta recipes/) con su descripción y parámetros. " +
      "Usarlas antes de escribir código propio: hacen en una llamada tareas completas (p. ej. formato SINCO de láminas: " +
      "sinco_membrete, sinco_estilos, sinco_hatch).",
    {},
    async () => {
      try {
        const list = fs.existsSync(RECIPES_DIR)
          ? fs.readdirSync(RECIPES_DIR).filter((f) => f.endsWith(".csx")).map((f) => load(f)!).filter(Boolean)
          : [];
        const out = list.map((r) => ({ name: r.name, write: r.write, description: r.description, params: r.params.map((p) => `${p.name} (${p.type}${p.def ? ", def " + p.def : ""}): ${p.desc}`) }));
        return { content: [{ type: "text" as const, text: compact({ folder: RECIPES_DIR, recipes: out }) }] };
      } catch (e) {
        return { content: [{ type: "text" as const, text: `civil3d_recipes failed: ${e instanceof Error ? e.message : String(e)}` }], isError: true };
      }
    }
  );

  server.tool(
    "civil3d_recipe",
    "Ejecuta una receta C# del MCP en el dibujo activo con los parámetros indicados (ver civil3d_recipes). " +
      "Las recetas de escritura corren en una transacción que se confirma al terminar sin error.",
    {
      name: z.string().describe("Nombre de la receta, p. ej. 'sinco_hatch'."),
      params: z.record(z.any()).optional().describe("Parámetros por nombre; listas como arreglo JSON."),
      timeout_s: z.number().min(5).max(600).optional().describe("Tiempo máximo (por defecto 300 s)."),
    },
    async (args) => {
      try {
        const r = load(args.name);
        if (!r) throw new Error(`No existe la receta '${args.name}' en ${RECIPES_DIR}.`);
        const given = args.params ?? {};
        const unknown = Object.keys(given).filter((k) => !r.params.some((p) => p.name === k));
        if (unknown.length) throw new Error(`Parámetros desconocidos: ${unknown.join(", ")}. Válidos: ${r.params.map((p) => p.name).join(", ")}.`);
        const missing = r.params.filter((p) => p.type === "string[]" && !p.def && p.name !== "notes" && (given[p.name] === undefined || (Array.isArray(given[p.name]) && given[p.name].length === 0)));
        if (missing.length) throw new Error(`Faltan parámetros: ${missing.map((p) => p.name).join(", ")}.`);
        const header = r.params.map((p) => declare(p, given[p.name])).join("\n");
        const code = `${header}\n${r.body}`;
        log.info("Recipe", { name: r.name });
        const result = await withApplicationConnection(async (client) =>
          client.sendCommand("executeCode", { code, readOnly: !r.write, description: `receta ${r.name}` }, (args.timeout_s ?? 300) * 1000)
        );
        return { content: [{ type: "text" as const, text: compact(result) }] };
      } catch (e) {
        const message = e instanceof Error ? e.message : String(e);
        log.error("Recipe failed", { error: message });
        return { content: [{ type: "text" as const, text: `civil3d_recipe failed: ${message}` }], isError: true };
      }
    }
  );
}

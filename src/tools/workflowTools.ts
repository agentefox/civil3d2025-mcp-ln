import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import * as fs from "fs";
import { withApplicationConnection } from "../utils/ConnectionManager.js";
import { ensureCivil } from "../utils/launcher.js";
import { createLogger } from "../utils/logger.js";
import { compact } from "../utils/compact.js";

const log = createLogger("WorkflowTools");

/**
 * v2 (Ing. Leonard Natividad): herramientas de flujo de trabajo que eliminan el uso de
 * mouse/teclado sobre la PC del usuario:
 *  - civil3d_launch: inicia Civil 3D si no está abierto (nunca abre una segunda instancia).
 *  - civil3d_apply_standards: escalas de anotación 1:S, capas A - COTAS y ACERO, flecha y tipos de línea.
 *  - civil3d_view: cambia de layout, zoom y regeneración.
 *  - civil3d_render: imagen PNG del layout o de una ventana (revisión sin capturas de pantalla).
 *  - civil3d_import_records: importador nativo de registros P/H/T/D/M.
 */

type ToolResult = { content: any[]; isError?: boolean };

function text(obj: unknown): ToolResult {
  return { content: [{ type: "text" as const, text: typeof obj === "string" ? obj : compact(obj) }] };
}
function fail(method: string, error: unknown): ToolResult {
  const message = error instanceof Error ? error.message : String(error);
  log.error(`${method} failed`, { error: message });
  return { content: [{ type: "text" as const, text: `${method} failed: ${message}` }], isError: true };
}
async function rpc(method: string, params: Record<string, unknown>, timeoutMs = 120000) {
  return withApplicationConnection(async (client) => client.sendCommand(method, params, timeoutMs));
}

export function registerWorkflowTools(server: McpServer) {
  // ── Iniciar Civil 3D
  server.tool(
    "civil3d_launch",
    "Verifica que Civil 3D esté abierto y con el plugin activo. Si no hay ninguna instancia en ejecución, " +
      "inicia Civil 3D (perfil métrico) abriendo el archivo indicado o un dibujo nuevo desde la plantilla SINCO, " +
      "y espera a que el plugin responda. Nunca abre una segunda instancia. Si devuelve status 'starting', " +
      "vuelva a llamarla. Para crear un plano nuevo use directamente civil3d_new_from_template (también inicia Civil 3D).",
    {
      file: z.string().optional().describe("Dibujo .dwg a abrir al iniciar (opcional)."),
      useTemplate: z.boolean().optional().describe("Si no se indica file, iniciar con un dibujo nuevo desde la plantilla SINCO (por defecto true)."),
    },
    async (args) => {
      try {
        return text(await ensureCivil(args.file, args.useTemplate !== false));
      } catch (e) {
        return fail("civil3d_launch", e);
      }
    }
  );

  // ── Normas SINCO
  server.tool(
    "civil3d_apply_standards",
    "Prepara el dibujo activo para la norma SINCO de anotación: crea las escalas de anotación 1:S indicadas " +
      "(las cotas SINCO, los leaders SINCO - Texto y los textos CENTURY GOTHIC de la plantilla son anotativos), " +
      "la capa A - COTAS, la capa ACERO color 152, la flecha _DotBlank, los tipos de línea DASHED/CENTER/HIDDEN y PSLTSCALE.",
    {
      scales: z.array(z.number().int().positive()).describe("Denominadores de escala, p. ej. [20, 50, 1250]."),
    },
    async (args) => {
      try {
        return text(await rpc("applyStandards", { scales: args.scales }));
      } catch (e) {
        return fail("civil3d_apply_standards", e);
      }
    }
  );

  // ── Vista
  server.tool(
    "civil3d_view",
    "Cambia el layout actual (o 'Model'), hace zoom a la extensión o a una ventana, regenera y (v2.2) fija los límites de hoja de uno o varios layouts, sin usar la línea de comandos.",
    {
      layout: z.string().optional().describe("Nombre del layout (p. ej. 'CIV-01' o 'Model')."),
      zoom: z.enum(["none", "extents", "window"]).optional(),
      window: z.array(z.number()).length(4).optional().describe("[x0, y0, x1, y1] para zoom=window."),
      regen: z.boolean().optional(),
      limits: z.array(z.number()).length(4).optional().describe("v2.2: límites de hoja [x0,y0,x1,y1] del layout (p. ej. [0,0,840,594] para la plantilla SINCO)."),
      layouts: z.array(z.string()).optional().describe("v2.2: aplica 'limits' a varios layouts seguidos."),
    },
    async (args) => {
      try {
        if (args.layouts && args.layouts.length > 0) {
          const out: unknown[] = [];
          for (const l of args.layouts) out.push(await rpc("setView", { layout: l, zoom: args.zoom ?? "none", window: args.window, regen: args.regen ?? false, limits: args.limits }, 300000));
          return text(out);
        }
        return text(await rpc("setView", { layout: args.layout, zoom: args.zoom ?? "none", window: args.window, regen: args.regen ?? false, limits: args.limits }, 300000));
      } catch (e) {
        return fail("civil3d_view", e);
      }
    }
  );

  // ── Imagen PNG
  server.tool(
    "civil3d_render",
    "Genera una imagen PNG del layout (completo) o de una ventana [x0,y0,x1,y1] en coordenadas del layout o del modelo, " +
      "imprimiendo con 'PublishToWeb PNG.pc3', y la devuelve para revisión visual. No usa capturas de pantalla. " +
      "Un layout de papel sin window puede salir en blanco: pasar window del papel en mm (A3: [0,0,420,297]).",
    {
      layout: z.string().optional().describe("Layout a imprimir (por defecto el actual). 'Model' para el espacio modelo."),
      window: z.array(z.number()).length(4).optional().describe("Ventana [x0, y0, x1, y1] a imprimir (opcional)."),
      minWidth: z.number().int().optional().describe("Ancho mínimo en píxeles (por defecto 1280; usa 1600-2400 solo para leer textos pequeños, o una window para acercar)."),
    },
    async (args) => {
      try {
        const r: any = await rpc("renderPng", { layout: args.layout, window: args.window, minWidth: args.minWidth ?? 1280 }, 300000);
        const data = fs.readFileSync(r.path).toString("base64");
        return {
          content: [
            { type: "image" as const, data, mimeType: "image/png" },
            { type: "text" as const, text: JSON.stringify(r) },
          ],
        };
      } catch (e) {
        return fail("civil3d_render", e);
      }
    }
  );

  // ── Importador
  server.tool(
    "civil3d_import_records",
    "Importa al espacio modelo del dibujo activo un archivo de registros (una entidad por línea): " +
      "P (polilínea), H (hatch), T (texto), D (cota), M (multileader). Coordenadas en metros. " +
      "Por defecto (norma SINCO) cotas, leaders y textos salen ANOTATIVOS con los estilos de la plantilla " +
      "(SINCO, SINCO - Texto, CENTURY GOTHIC 2.5) y la escala de anotación 1:S de cada registro. " +
      "Opcionalmente borra antes las entidades de las capas que empiezan con clearLayerPrefix.",
    {
      path: z.string().describe("Ruta del archivo .txt en el equipo del usuario."),
      from: z.number().int().optional().describe("Primera línea (0 = inicio)."),
      to: z.number().int().optional().describe("Última línea (exclusiva)."),
      clearLayerPrefix: z.string().optional().describe("Prefijo de capas a vaciar antes de importar, p. ej. 'SC_CC_'."),
      annotative: z.boolean().optional().describe("true (por defecto): anotativos con estilos SINCO. false: modo no anotativo anterior."),
    },
    async (args) => {
      try {
        return text(await rpc("importRecords", { path: args.path, from: args.from, to: args.to, clearLayerPrefix: args.clearLayerPrefix, annotative: args.annotative ?? true }, 300000));
      } catch (e) {
        return fail("civil3d_import_records", e);
      }
    }
  );
}

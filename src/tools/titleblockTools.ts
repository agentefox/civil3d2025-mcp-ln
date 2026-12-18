import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { withApplicationConnection } from "../utils/ConnectionManager.js";
import { createLogger } from "../utils/logger.js";
import { compact } from "../utils/compact.js";

const log = createLogger("TitleBlockTools");

/**
 * v2.1 (Ing. Leonard Natividad):
 *  - civil3d_titleblock: lee o llena el membrete SINCO (cliente, revisiones, revisión general, atributos)
 *    en el dibujo activo o en varios archivos cerrados, sin scripts.
 *  - civil3d_command: ejecuta comandos/LISP y espera a que terminen (editor de bloques, comandos con guion).
 *  - civil3d_styles: inventario de estilos Civil 3D y AutoCAD del dibujo activo.
 */

type ToolResult = { content: { type: "text"; text: string }[]; isError?: boolean };

async function call(method: string, params: Record<string, unknown>, timeoutMs = 120000): Promise<ToolResult> {
  try {
    const result = await withApplicationConnection(async (client) => client.sendCommand(method, params, timeoutMs));
    return { content: [{ type: "text" as const, text: compact(result) }] };
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    log.error(`${method} failed`, { error: message });
    return { content: [{ type: "text" as const, text: `${method} failed: ${message}` }], isError: true };
  }
}

export const revisionRowSchema = z.object({
  row: z.number().int().min(1).max(5).optional().describe("Fila del cuadro de revisiones (1 = la superior)."),
  date: z.string().optional().describe("Fecha (atributo FECHA-n)."),
  rev: z.string().optional().describe("Revisión: A, B, C, 0, 1, 2 o --."),
  description: z.string().optional().describe("p. ej. EMITIDO PARA REVISIÓN INTERNA / DEL CLIENTE / PARA CONSTRUCCIÓN."),
  drawnBy: z.string().optional().describe("Dibujado por (p. ej. --)."),
  designedBy: z.string().optional().describe("Diseñado por (p. ej. L. NATIVIDAD)."),
  reviewedBy: z.string().optional().describe("Revisado por (p. ej. B. TORREBLANCA)."),
  approvedBy: z.string().optional().describe("Aprobado por (p. ej. A. GARCÍA)."),
});

export function registerTitleBlockTools(server: McpServer) {
  server.tool(
    "civil3d_titleblock",
    "Lee (action='get') o llena (action='set') el membrete SINCO usando sus bloques dinámicos: logo del cliente " +
      "(client, p. ej. 'SANTA LUISA'), filas del cuadro de revisiones, revisión general del cajetín y atributos del " +
      "membrete (NOMBRE_DEL_PLANO, NOMBRE_DEL_PROYECTO, NRO_PLANO, DISEÑO, N°.PLANOS, FECHA-n, REF_n). " +
      "Sin 'files' trabaja sobre el dibujo activo; con 'files' modifica archivos cerrados (con respaldo previo " +
      "en _RESPALDO_<fecha>). Los valores deben coincidir con las opciones del bloque; si no, se usa EDITAR con texto libre.",
    {
      action: z.enum(["get", "set"]).optional().describe("get (por defecto) o set."),
      files: z.array(z.string()).optional().describe("Archivos .dwg cerrados a modificar (solo set)."),
      path: z.string().optional().describe("Archivo a leer sin abrirlo (solo get)."),
      layout: z.string().optional().describe("Limitar a un layout (por defecto todos)."),
      client: z.string().optional().describe("Estado del bloque de logos del cliente, p. ej. 'SANTA LUISA'."),
      generalRevision: z.string().optional().describe("Revisión del cajetín (SC_REVICIÓN_G), p. ej. 'B'."),
      revisions: z.array(revisionRowSchema).optional(),
      attributes: z.record(z.string()).optional().describe("Atributos del membrete por etiqueta."),
      backup: z.boolean().optional().describe("Respaldo previo de los archivos (por defecto true)."),
    },
    async (args) => {
      if ((args.action ?? "get") === "get") {
        return call("getTitleBlock", { path: args.path, layout: args.layout });
      }
      return call("setTitleBlock", {
        files: args.files,
        layout: args.layout,
        client: args.client,
        generalRevision: args.generalRevision,
        revisions: args.revisions,
        attributes: args.attributes,
        backup: args.backup ?? true,
      }, 600000);
    }
  );

  server.tool(
    "civil3d_command",
    "Ejecuta en el dibujo activo uno o varios comandos o expresiones AutoLISP (en orden) y ESPERA a que terminen, " +
      "sin teclear en la interfaz ni usar el portapapeles. Usar para lo que la API no cubre: editor de bloques " +
      "((command \"-BEDIT\" \"bloque\"), -BVSTATE, BVHIDE/BVSHOW con selecciones (ssget \"X\" ...), BSAVE, " +
      "(command \"_.BCLOSE\")), comandos con guion, variables de sistema. Para devolver datos desde LISP use " +
      "(setvar \"USERS1\" \"texto\") … USERS5: se devuelven en 'users'. Si un paso queda esperando (diálogo o pregunta), " +
      "devuelve status 'timeout' con el último mensaje de la línea de comandos.",
    {
      command: z.string().optional().describe("Comando o expresión LISP. Se agrega Enter al final."),
      commands: z.array(z.string()).optional().describe("Varios pasos; cada uno espera al anterior."),
      document: z.string().optional().describe("Nombre del dibujo (por defecto el activo)."),
      timeout_s: z.number().min(2).max(600).optional().describe("Espera máxima por paso (por defecto 60 s)."),
    },
    async (args) => {
      const t = Math.round((args.timeout_s ?? 60) * 1000);
      const steps = (args.commands?.length ?? 0) + (args.command ? 1 : 0);
      return call("runCommand", { command: args.command, commands: args.commands, document: args.document, timeoutMs: t }, t * Math.max(1, steps) + 15000);
    }
  );

  server.tool(
    "civil3d_styles",
    "Inventario de estilos del dibujo activo: colecciones de estilos de Civil 3D (superficies, alineamientos, perfiles, " +
      "vistas, bandas, puntos, secciones, etiquetas…) y de AutoCAD (capas, textos, cotas, multileaders, tablas, tipos de " +
      "línea, bloques, escalas de anotación). Usar antes de crear objetos para elegir solo estilos de la plantilla.",
    {
      filter: z.string().optional().describe("Texto para filtrar colecciones (p. ej. 'Profile', 'Surface', 'Capas')."),
    },
    async (args) => call("listStyles", { filter: args.filter }, 180000)
  );
}

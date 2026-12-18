import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { withApplicationConnection } from "../utils/ConnectionManager.js";
import { createLogger } from "../utils/logger.js";
import * as fs from "fs";
import * as path from "path";
import { getConfig } from "../utils/config.js";
import { ensureCivil, markQuit } from "../utils/launcher.js";
import { revisionRowSchema } from "./titleblockTools.js";
import { compact } from "../utils/compact.js";

const log = createLogger("DocumentTools");

/**
 * v2 (Ing. Leonard Natividad): gestión de documentos de Civil 3D sin interfaz.
 * Las operaciones se ejecutan en contexto de aplicación dentro del plugin, por lo que
 * no requieren teclear comandos, cuadros de diálogo ni control de pantalla.
 */

async function call(
  method: string,
  params: Record<string, unknown>,
  timeoutMs = 120000
): Promise<{ content: { type: "text"; text: string }[]; isError?: boolean }> {
  try {
    const result = await withApplicationConnection(async (client) =>
      await client.sendCommand(method, params, timeoutMs)
    );
    return {
      content: [{ type: "text" as const, text: compact(result) }],
    };
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    log.error(`${method} failed`, { error: message });
    return {
      content: [{ type: "text" as const, text: `${method} failed: ${message}` }],
      isError: true,
    };
  }
}

export function registerDocumentTools(server: McpServer) {
  server.tool(
    "civil3d_documents",
    "Lista los dibujos abiertos en Civil 3D: nombre, ruta, si es el activo, si tiene cambios sin guardar, " +
      "si es de solo lectura y si fue abierto o creado por el MCP en esta sesión.",
    {},
    async () => call("listDocuments", {})
  );

  server.tool(
    "civil3d_open",
    "Abre un dibujo (.dwg) en la instancia de Civil 3D que ya está en ejecución y lo deja activo. " +
      "Si ya estaba abierto, solo lo activa. No usa la interfaz ni cuadros de diálogo.",
    {
      path: z.string().describe("Ruta completa del archivo .dwg en el equipo del usuario."),
      readOnly: z.boolean().optional().describe("Abrir en solo lectura (por defecto false)."),
    },
    async (args) => call("openDocument", { path: args.path, readOnly: args.readOnly ?? false })
  );

  server.tool(
    "civil3d_new_from_template",
    "Crea un dibujo nuevo a partir de una plantilla (por defecto la plantilla SINCO) copiándola a la ruta indicada y " +
      "lo abre; si Civil 3D está cerrado, lo inicia directamente con ese archivo (no hace falta civil3d_launch). Aplica el membrete por defecto de civil3d-mcp.config.json (logo del cliente SANTA LUISA, revisiones, " +
      "proyecto) más los valores que se indiquen aquí (nombre del plano, número, etc.). Si se indican escalas, prepara " +
      "además la norma SINCO (escalas de anotación 1:S, capas A - COTAS y ACERO). No sobrescribe salvo overwrite=true.",
    {
      path: z.string().describe("Ruta completa del nuevo .dwg."),
      template: z.string().optional().describe("Ruta de la plantilla. Por defecto la plantilla SINCO de civil3d-mcp.config.json."),
      scales: z.array(z.number().int().positive()).optional().describe("Escalas a preparar, p. ej. [20] o [50, 1250]."),
      overwrite: z.boolean().optional().describe("Reemplazar si ya existe (por defecto false)."),
      titleblock: z.boolean().optional().describe("Aplicar el membrete por defecto (por defecto true)."),
      planName: z.string().optional().describe("NOMBRE_DEL_PLANO (dos líneas con \\P)."),
      planNumber: z.string().optional().describe("NRO_PLANO."),
      attributes: z.record(z.string()).optional().describe("Otros atributos del membrete."),
      client: z.string().optional().describe("Cliente distinto al de la configuración."),
      revisions: z.array(revisionRowSchema).optional().describe("Revisiones distintas a las de la configuración."),
      generalRevision: z.string().optional(),
    },
    async (args) => {
      // v2.1.1: el archivo se crea copiando la plantilla (no requiere Civil 3D ni su hilo principal);
      // luego se abre en la instancia existente o se inicia Civil 3D directamente con ese archivo.
      const t0 = Date.now();
      const template = args.template ?? getConfig().templatePath;
      const target = args.path;
      try {
        if (!fs.existsSync(template)) throw new Error(`No existe la plantilla: ${template}`);
        if (fs.existsSync(target) && !args.overwrite) throw new Error(`Ya existe ${target}. Use overwrite=true para reemplazarlo.`);
        fs.mkdirSync(path.dirname(target), { recursive: true });
        fs.copyFileSync(template, target);
      } catch (e) {
        return { content: [{ type: "text" as const, text: `civil3d_new_from_template failed: ${e instanceof Error ? e.message : String(e)}` }], isError: true };
      }

      let civil = await ensureCivil(target);
      for (let i = 0; i < 3 && civil.status === "starting"; i++) civil = await ensureCivil(target);
      if (civil.status !== "ready") {
        return { content: [{ type: "text" as const, text: compact({ created: target, civil }) }], isError: true };
      }
      if (civil.launched) {
        // Civil 3D se inició con el archivo: esperar a que termine de abrirlo antes de pedirlo.
        const until = Date.now() + 90000;
        while (Date.now() < until) {
          try {
            const docs: any = await withApplicationConnection(async (c) => c.sendCommand("listDocuments", {}, 15000));
            if (Array.isArray(docs) && docs.some((d: any) => String(d.path).toLowerCase() === target.toLowerCase())) break;
          } catch { /* sigue iniciando */ }
          await new Promise((r) => setTimeout(r, 1500));
        }
      }
      const opened = await call("openDocument", { path: target, readOnly: false, claim: true }, 180000);
      if (opened.isError) return opened;
      const content = [...opened.content];
      let isError = false;

      if (args.titleblock !== false) {
        const d = getConfig().titleblock ?? {};
        const attributes: Record<string, string> = { ...(d.attributes ?? {}), ...(args.attributes ?? {}) };
        delete (attributes as any)._comentario;
        if (args.planName) attributes["NOMBRE_DEL_PLANO"] = args.planName;
        if (args.planNumber) attributes["NRO_PLANO"] = args.planNumber;
        const tb = await call("setTitleBlock", {
          client: args.client ?? d.client,
          generalRevision: args.generalRevision ?? d.generalRevision,
          revisions: args.revisions ?? d.revisions,
          attributes,
        });
        content.push(...tb.content);
        isError = isError || !!tb.isError;
      }
      if (args.scales && args.scales.length > 0) {
        const std = await call("applyStandards", { scales: args.scales });
        content.push(...std.content);
        isError = isError || !!std.isError;
      }
      content.push({ type: "text" as const, text: `Tiempo total: ${((Date.now() - t0) / 1000).toFixed(1)} s` });
      return { content, isError };
    }
  );

  server.tool(
    "civil3d_activate",
    "Activa un dibujo ya abierto (por nombre de archivo, nombre sin extensión o ruta completa). " +
      "civil3d_execute y civil3d_query trabajan siempre sobre el dibujo activo.",
    {
      name: z.string().describe("Nombre o ruta del dibujo abierto."),
    },
    async (args) => call("activateDocument", { name: args.name })
  );

  server.tool(
    "civil3d_save",
    "Guarda un dibujo abierto (por defecto el activo) sin usar la línea de comandos. " +
      "Con saveAs guarda una copia con otro nombre. Devuelve la hora de escritura del archivo.",
    {
      name: z.string().optional().describe("Nombre o ruta del dibujo (por defecto el activo)."),
      saveAs: z.string().optional().describe("Ruta completa para guardar como otro archivo."),
    },
    async (args) => call("saveDocument", { name: args.name, saveAs: args.saveAs }, 300000)
  );

  server.tool(
    "civil3d_close",
    "Cierra un dibujo abierto. Por protección, no cierra sin guardar un dibujo del usuario con cambios " +
      "pendientes que no haya sido abierto por el MCP, salvo save=true o force=true.",
    {
      name: z.string().describe("Nombre o ruta del dibujo."),
      save: z.boolean().optional().describe("Guardar antes de cerrar (por defecto false)."),
      force: z.boolean().optional().describe("Cerrar descartando cambios aunque sea un dibujo del usuario."),
    },
    async (args) =>
      call("closeDocument", { name: args.name, save: args.save ?? false, force: args.force ?? false }, 300000)
  );

  server.tool(
    "civil3d_quit",
    "Cierra Civil 3D por completo sin teclado ni pantalla. No cierra si hay dibujos con cambios sin guardar, " +
      "salvo save=true (los guarda antes) o force=true (los descarta). Responde antes de cerrar.",
    {
      save: z.boolean().optional().describe("Guardar los dibujos con cambios antes de cerrar."),
      force: z.boolean().optional().describe("Cerrar descartando los cambios."),
    },
    async (args) => {
      const r = await call("quitApplication", { save: args.save ?? false, force: args.force ?? false }, 300000);
      if (!(r as any)?.isError) markQuit();
      return r;
    }
  );
}

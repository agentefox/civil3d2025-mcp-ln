import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { withApplicationConnection } from "../utils/ConnectionManager.js";
import { createLogger } from "../utils/logger.js";
import { compact } from "../utils/compact.js";

const log = createLogger("ExecuteTool");

/**
 * civil3d_execute — Executes C# code in Civil 3D with WRITE access.
 * The code runs inside a transaction that gets committed on success.
 *
 * Available globals in the script:
 *   - Document (active AutoCAD document)
 *   - CivilDoc (active Civil 3D document)
 *   - Database (document database)
 *   - Transaction (active transaction — auto-committed)
 *   - Editor (document editor)
 *
 * The script can use all Civil 3D and AutoCAD namespaces (auto-imported).
 * Return a value to send it back as JSON to the AI.
 */
export function registerExecuteTool(server: McpServer) {
  server.tool(
    "civil3d_execute",
    "Execute C# code in Civil 3D with write access. The code runs inside a committed transaction. " +
      "Available globals: Document, CivilDoc, Database, Transaction, Editor; helpers Id(h), H(id), Get<T>(h,write), ModelSpace(dxf), Space(layout,write), Layouts(), Ents(layout,dxf,layer), Layer(name,aci,lt), Add(ent,layer,layout)->handle, Pl(xy[],closed), Del(handles), NameOf(id), R(x,d). Entity/Surface/FeatureLine/Label/DBObject/Exception/Color pre-aliased; Autodesk.AutoCAD.Colors imported. Do many objects per call (batch) and return only counts/handles: output is compact JSON, cut at 40k chars. " +
      "All Civil 3D namespaces are auto-imported. Return a value to get results back as JSON. " +
      "Use this for operations that MODIFY the drawing (create, edit, delete objects).",
    {
      code: z.string().describe(
        "C# code to execute. Has access to Document, CivilDoc, Database, Transaction, Editor. " +
          "Example: var id = TinSurface.Create(Database, \"MySurface\"); return new { success = true };"
      ),
      description: z.string().optional().describe(
        "Brief description of what this code does (for logging/audit trail)."
      ),
      timeout_s: z.number().min(5).max(600).optional().describe(
        "Tiempo máximo de espera en segundos (por defecto 120)."
      ),
    },
    async (args) => {
      try {
        log.info("Executing write operation", { description: args.description });
        log.debug("Code", { code: args.code });

        const result = await withApplicationConnection(async (client) =>
          await client.sendCommand("executeCode", {
            code: args.code,
            readOnly: false,
            description: args.description,
          }, args.timeout_s ? args.timeout_s * 1000 : undefined)
        );

        return {
          content: [
            {
              type: "text" as const,
              text: compact(result),
            },
          ],
        };
      } catch (error) {
        const message = error instanceof Error ? error.message : String(error);
        log.error("Execute failed", { error: message });
        return {
          content: [{ type: "text" as const, text: `Execution failed: ${message}` }],
          isError: true,
        };
      }
    }
  );
}

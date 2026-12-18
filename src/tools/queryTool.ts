import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { withApplicationConnection } from "../utils/ConnectionManager.js";
import { createLogger } from "../utils/logger.js";
import { compact } from "../utils/compact.js";

const log = createLogger("QueryTool");

/**
 * civil3d_query — Executes C# code in Civil 3D in READ-ONLY mode.
 * The transaction is NOT committed — no changes are persisted.
 *
 * Same globals as civil3d_execute but safe for data retrieval.
 * Use this for listing objects, getting properties, analyzing data, etc.
 */
export function registerQueryTool(server: McpServer) {
  server.tool(
    "civil3d_query",
    "Execute C# code in Civil 3D in READ-ONLY mode (no changes saved). " +
      "Available globals: Document, CivilDoc, Database, Transaction, Editor; helpers Id(h), H(id), Get<T>(h,write), ModelSpace(dxf), Space(layout,write), Layouts(), Ents(layout,dxf,layer), Layer(name,aci,lt), Add(ent,layer,layout)->handle, Pl(xy[],closed), Del(handles), NameOf(id), R(x,d). Entity/Surface/FeatureLine/Label/DBObject/Exception/Color pre-aliased; Autodesk.AutoCAD.Colors imported. Do many objects per call (batch) and return only counts/handles: output is compact JSON, cut at 40k chars. " +
      "All Civil 3D namespaces are auto-imported. Return a value to get results as JSON. " +
      "Use this for querying data: listing objects, getting properties, analyzing surfaces, etc.",
    {
      code: z.string().describe(
        "C# code to query data. Has access to Document, CivilDoc, Database, Transaction, Editor. " +
          "Example: var surfaces = new List<object>(); " +
          "foreach (ObjectId id in CivilDoc.GetSurfaceIds()) { " +
          "var s = Transaction.GetObject(id, OpenMode.ForRead) as TinSurface; " +
          'surfaces.Add(new { s.Name, s.Layer }); } return surfaces;'
      ),
      timeout_s: z.number().min(5).max(600).optional().describe(
        "Tiempo máximo de espera en segundos (por defecto 120)."
      ),
    },
    async (args) => {
      try {
        log.debug("Executing query", { code: args.code });

        const result = await withApplicationConnection(async (client) =>
          await client.sendCommand("executeCode", {
            code: args.code,
            readOnly: true,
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
        log.error("Query failed", { error: message });
        return {
          content: [{ type: "text" as const, text: `Query failed: ${message}` }],
          isError: true,
        };
      }
    }
  );
}

import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { registerTools } from "./tools/register.js";
import { createLogger } from "./utils/logger.js";

const log = createLogger("MCP");

const server = new McpServer({
  name: "civil3d-mcp",
  version: "2.3.0", // v2: Ing. Leonard Natividad
});

async function main() {
  await registerTools(server);

  const transport = new StdioServerTransport();
  await server.connect(transport);
  log.info("Civil 3D MCP Server v2.0.0 started (Ing. Leonard Natividad, basado en civil3d-mcp MIT)");
}

main().catch((error) => {
  log.error("Error starting Civil 3D MCP Server", { error: String(error) });
  process.exit(1);
});

import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { registerExecuteTool } from "./executeTool.js";
import { registerQueryTool } from "./queryTool.js";
import { registerSkillsTool } from "./skillsTool.js";
import { registerDocumentTools } from "./documentTools.js";
import { registerWorkflowTools } from "./workflowTools.js";
import { registerTitleBlockTools } from "./titleblockTools.js";
import { registerRecipeTools } from "./recipeTools.js";

/**
 * Register the 3 meta-tools for code execution architecture.
 *
 * - civil3d_execute: Write operations (committed transaction)
 * - civil3d_query: Read-only operations (no commit)
 * - civil3d_skills: Browse/search/read code skill templates
 */
export async function registerTools(server: McpServer) {
  registerExecuteTool(server);
  registerQueryTool(server);
  registerSkillsTool(server);
  registerDocumentTools(server); // v2: gestión de documentos sin interfaz
  registerWorkflowTools(server); // v2: inicio de Civil 3D, normas SINCO, vista, imagen, importador
  registerTitleBlockTools(server); // v2.1: membrete, comandos con espera, estilos
  registerRecipeTools(server); // v2.2: recetas C# probadas (formato SINCO, hatch)
}

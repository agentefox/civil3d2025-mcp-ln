import * as fs from "fs";
import * as path from "path";
import { fileURLToPath } from "url";

/**
 * Configuración local de Civil3D MCP v2 (Ing. Leonard Natividad).
 * Se lee de civil3d-mcp.config.json en la raíz del proyecto.
 */
export interface Civil3dConfig {
  acadExe: string;
  acadArgs: string[];
  templatePath: string;
  outputFolder: string;
  launchWaitSeconds: number;
  /** v2.1: valores por defecto del membrete que se aplican a cada plano nuevo. */
  titleblock?: TitleBlockDefaults;
}

export interface RevisionRow {
  row?: number;
  rev?: string;
  description?: string;
  drawnBy?: string;
  designedBy?: string;
  reviewedBy?: string;
  approvedBy?: string;
}

export interface TitleBlockDefaults {
  client?: string;
  generalRevision?: string;
  revisions?: RevisionRow[];
  attributes?: Record<string, string>;
}

const DEFAULTS: Civil3dConfig = {
  acadExe: "C:\\Program Files\\Autodesk\\AutoCAD 2025\\acad.exe",
  acadArgs: [
    "/ld", "C:\\Program Files\\Autodesk\\AutoCAD 2025\\AecBase.dbx",
    "/p", "<<C3D_Metric>>",
    "/product", "C3D",
    "/language", "en-US",
  ],
  templatePath: "D:\\STANDAR SINCO\\SINCO SAC.dwt",
  outputFolder: "",
  launchWaitSeconds: 70,
  titleblock: {
    client: "SANTA LUISA",
  },
};

let cached: Civil3dConfig | null = null;

export function getConfig(): Civil3dConfig {
  if (cached) return cached;
  const here = path.dirname(fileURLToPath(import.meta.url)); // build/utils
  const file = path.resolve(here, "..", "..", "civil3d-mcp.config.json");
  let user: Partial<Civil3dConfig> = {};
  try {
    user = JSON.parse(fs.readFileSync(file, "utf8"));
  } catch {
    // sin archivo de configuración: se usan los valores por defecto
  }
  cached = { ...DEFAULTS, ...user };
  return cached;
}

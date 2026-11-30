import { spawn, execSync } from "child_process";
import * as fs from "fs";
import { withApplicationConnection } from "./ConnectionManager.js";
import { getConfig } from "./config.js";
import { createLogger } from "./logger.js";

const log = createLogger("Launcher");
const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));
let launchedAt = 0;

/** Ping rápido al plugin (no toca el hilo principal de Civil 3D). */
export async function pluginAlive(timeoutMs = 3000): Promise<any | null> {
  try {
    return await withApplicationConnection(async (c) => c.sendCommand("ping", {}, timeoutMs));
  } catch {
    return null;
  }
}

export function acadRunning(): boolean {
  try {
    const out = execSync('tasklist /FI "IMAGENAME eq acad.exe" /NH', { encoding: "utf8" });
    return out.toLowerCase().includes("acad.exe");
  } catch {
    return false;
  }
}

export type EnsureResult = {
  status: "ready" | "starting" | "plugin_not_responding" | "error";
  launched?: boolean;
  plugin?: any;
  message?: string;
};

/**
 * v2.1.1 (Ing. Leonard Natividad): deja Civil 3D listo.
 * - Plugin responde → ready (no abre nada).
 * - Civil 3D cerrado → lo inicia con 'file' (si se indica) o con la plantilla, y espera al plugin.
 * - Civil 3D abierto sin plugin → espera si se acaba de iniciar; si no, informa.
 * Nunca abre una segunda instancia.
 */
export async function ensureCivil(file?: string, useTemplate = true): Promise<EnsureResult> {
  const cfg = getConfig();
  const alive = await pluginAlive();
  if (alive) return { status: "ready", plugin: alive };

  const waitPlugin = async (launched: boolean): Promise<EnsureResult> => {
    const deadline = Date.now() + cfg.launchWaitSeconds * 1000;
    while (Date.now() < deadline) {
      await sleep(1500);
      const a = await pluginAlive();
      if (a) return { status: "ready", launched, plugin: a };
    }
    return { status: "starting", launched, message: "Civil 3D se está iniciando; vuelva a llamar a civil3d_launch." };
  };

  if (acadRunning()) {
    if (Date.now() - launchedAt < 10 * 60 * 1000) return waitPlugin(false);
    return {
      status: "plugin_not_responding",
      message:
        "Civil 3D está abierto pero el plugin no responde: cuadro de diálogo abierto, plugin no instalado " +
        "(ejecutar build.bat) o detenido (comando C3DMCPSTART). No se abrió otra instancia.",
    };
  }

  if (!fs.existsSync(cfg.acadExe)) {
    return { status: "error", message: `No se encontró ${cfg.acadExe}. Revise civil3d-mcp.config.json.` };
  }
  const extra: string[] = [];
  if (file) extra.push(file);
  else if (useTemplate && fs.existsSync(cfg.templatePath)) extra.push("/t", cfg.templatePath);

  const child = spawn(cfg.acadExe, [...cfg.acadArgs, ...extra], { detached: true, stdio: "ignore" });
  child.unref();
  launchedAt = Date.now();
  log.info("Civil 3D launched", { exe: cfg.acadExe, extra });
  return waitPlugin(true);
}

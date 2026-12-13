import { spawn, execSync } from "child_process";
import * as fs from "fs";
import { withApplicationConnection } from "./ConnectionManager.js";
import { getConfig } from "./config.js";
import { createLogger } from "./logger.js";

const log = createLogger("Launcher");
const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));
let launchedAt = 0;
let quitAt = 0;

/** v2.4: civil3d_quit avisa aqui para que el siguiente civil3d_launch no quede esperando a un acad.exe que se esta cerrando. */
export function markQuit(): void {
  quitAt = Date.now();
  launchedAt = 0;
}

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

/** Procesos acad.exe con indicacion de si tienen ventana (los que no, suelen ser zombis). */
export function acadProcesses(): { pid: number; hasWindow: boolean }[] {
  try {
    const out = execSync(
      "powershell -NoProfile -Command \"Get-Process acad -ErrorAction SilentlyContinue | ForEach-Object { [string]$_.Id + ';' + [string]$_.MainWindowHandle }\"",
      { encoding: "utf8", timeout: 15000 },
    );
    return out.split(/\r?\n/).map((l) => l.trim()).filter(Boolean).map((l) => {
      const [pid, h] = l.split(";");
      return { pid: Number(pid), hasWindow: h !== "0" };
    }).filter((p) => Number.isFinite(p.pid));
  } catch {
    return [];
  }
}

/** v2.3: cierra acad.exe sin ventana que bloquean el puerto. Devuelve los PID que no se pudieron cerrar. */
export async function killZombieAcad(): Promise<number[]> {
  const zombies = acadProcesses().filter((p) => !p.hasWindow);
  for (const z of zombies) {
    try { execSync(`taskkill /F /T /PID ${z.pid}`, { stdio: "ignore", timeout: 15000 }); } catch { /* se informa abajo */ }
  }
  if (zombies.length) await sleep(3000);
  const left = acadProcesses().filter((p) => !p.hasWindow).map((p) => p.pid);
  if (zombies.length) log.warn("Zombie acad.exe", { found: zombies.map((z) => z.pid), left });
  return left;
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
    // v2.4: despues de civil3d_quit, esperar hasta 45 s a que acad.exe termine; si sigue (cierre colgado,
    // a veces con una ventana oculta), finalizarlo: los dibujos ya se guardaron o descartaron en el quit.
    if (quitAt && Date.now() - quitAt < 15 * 60 * 1000) {
      for (let i = 0; i < 30 && acadRunning(); i++) await sleep(1500);
      if (acadRunning()) {
        for (const p of acadProcesses()) {
          try { execSync(`taskkill /F /T /PID ${p.pid}`, { stdio: "ignore", timeout: 15000 }); } catch { /* se informa abajo */ }
        }
        await sleep(3000);
      }
      quitAt = 0;
      if (acadRunning()) {
        return {
          status: "plugin_not_responding",
          message: "Civil 3D no termino de cerrarse y Windows no deja finalizarlo. Finalice acad.exe en el Administrador de tareas (Detalles) o reinicie la PC.",
        };
      }
      return ensureCivil(file, useTemplate);
    }
    if (Date.now() - launchedAt < 10 * 60 * 1000) return waitPlugin(false);
    // v2.3: si todos los acad.exe estan sin ventana (zombis), se cierran y se inicia uno nuevo.
    const procs = acadProcesses();
    if (procs.length > 0 && procs.every((p) => !p.hasWindow)) {
      const left = await killZombieAcad();
      if (left.length) {
        return {
          status: "plugin_not_responding",
          message:
            `Hay acad.exe colgados sin ventana (PID ${left.join(", ")}) que Windows no deja cerrar. ` +
            "Reinicie la PC o finalícelos como administrador en el Administrador de tareas (Detalles).",
        };
      }
      return ensureCivil(file, useTemplate);
    }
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

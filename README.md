# Civil 3D MCP Server — v2.1

**Versión 2 desarrollada por Ing. Leonard Natividad.**
Basada en el proyecto de código abierto [civil3d-mcp](https://github.com/barbosaihan/civil3d-mcp) (licencia MIT, Copyright (c) 2025 lisiting01).

## Novedades de la versión 2.1

| Herramienta | Uso |
|---|---|
| `civil3d_titleblock` | Lee o llena el membrete SINCO con sus bloques dinámicos: logo del cliente, filas de revisión (fecha, revisión, descripción, dibujado, diseñado, revisado, aprobado), revisión general y atributos. Trabaja en el dibujo activo o en varios archivos cerrados, con respaldo en `_RESPALDO_<fecha>`. |
| `civil3d_command` | Ejecuta comandos o expresiones AutoLISP y espera a que terminen. Reemplaza el uso de teclado y pantalla para el editor de bloques y los comandos con guion. Los datos se devuelven con `(setvar "USERS1" ...)`. |
| `civil3d_styles` | Inventario de estilos Civil 3D y AutoCAD del dibujo activo, para usar solo los de la plantilla. |

`civil3d_new_from_template` aplica ahora el membrete por defecto definido en `civil3d-mcp.config.json` (`titleblock`: cliente SANTA LUISA, revisiones, proyecto) y acepta `planName`, `planNumber` y `attributes`.

## Novedades de la versión 2

| Herramienta | Función |
|---|---|
| `civil3d_documents` | Lista los dibujos abiertos (activo, cambios sin guardar, abierto por el MCP) |
| `civil3d_open` | Abre un .dwg en la instancia en ejecución, sin interfaz ni cuadros de diálogo |
| `civil3d_new_from_template` | Crea un dibujo desde una plantilla (.dwt) y lo abre |
| `civil3d_activate` | Cambia el dibujo activo |
| `civil3d_save` | Guarda el dibujo (o "guardar como") sin usar la línea de comandos |
| `civil3d_close` | Cierra un dibujo, con protección para dibujos del usuario con cambios pendientes |
| `civil3d_launch` | Inicia Civil 3D si no está abierto (archivo indicado o dibujo nuevo desde la plantilla SINCO); nunca abre una segunda instancia |
| `civil3d_apply_standards` | Prepara la norma SINCO: escalas de anotación 1:S, capas A - COTAS y ACERO (152), flecha `_DotBlank`, tipos de línea |
| `civil3d_view` | Cambia de layout, zoom y regeneración sin línea de comandos |
| `civil3d_render` | Imagen PNG del layout o de una ventana para revisión, sin capturas de pantalla |
| `civil3d_import_records` | Importador nativo P/H/T/D/M. Cotas (estilo SINCO), leaders (SINCO - Texto) y textos (CENTURY GOTHIC 2.5) **anotativos** con la escala 1:S |

La configuración local (ruta de Civil 3D, plantilla SINCO, carpeta de salida) está en
`civil3d-mcp.config.json`.

Además:
- `civil3d_execute` y `civil3d_query` aceptan `timeout_s` (5–600 s).
- Registro local de cada llamada en `%LOCALAPPDATA%\civil3d-mcp\logs`.
- Carga automática del plugin mediante bundle (`%APPDATA%\Autodesk\ApplicationPlugins\Civil3dMcp.bundle`).
- Ensamblado identificado y firmado digitalmente por el autor (`firmar.ps1`).

### Instalación (v2)
1. Cerrar Civil 3D.
2. Ejecutar `build.bat` (compila el servidor y el plugin, instala el bundle y firma el DLL).
3. Reiniciar Claude Desktop.
4. Abrir Civil 3D: el plugin se carga solo (no usar NETLOAD). Verificar con `C3DMCPSTATUS`.

---

# Civil 3D MCP Server — Code Execution Architecture (proyecto base)

An MCP server that enables AI assistants to **write and execute C# code** directly inside Autodesk Civil 3D. Instead of fixed tools, the AI generates code that runs with full API access.

## Architecture

```
┌─────────────────┐     stdio      ┌──────────────────┐     TCP/JSON-RPC    ┌──────────────────┐
│   AI Assistant   │ ◄────────────► │  MCP Server (TS) │ ◄──────────────────► │  Civil 3D Plugin │
│ (Claude, Cline)  │               │   3 meta-tools    │     port 8080       │  Roslyn Engine   │
└─────────────────┘               └──────────────────┘                      └──────────────────┘
                                         │                                         │
                                    Skills Library                           C# Code Execution
                                   (.skill.md files)                      (full Civil 3D API)
```

## 3 Meta-Tools

| Tool | Purpose | Safety |
|------|---------|--------|
| `civil3d_execute` | Execute C# code with **write** access (transaction committed) | ⚠️ Modifies drawing |
| `civil3d_query` | Execute C# code **read-only** (no commit) | ✅ No side effects |
| `civil3d_skills` | Browse/search/read code skill templates | ✅ Metadata only |

### How It Works

1. **AI reads a skill** → Gets a documented C# code template
2. **AI adapts the code** → Fills in parameters, combines patterns
3. **AI sends code** → Via `civil3d_execute` or `civil3d_query`
4. **Roslyn compiles + runs** → Inside Civil 3D with full API access
5. **Results return as JSON** → Back to the AI

### Example Interaction

```
User: "What surfaces are in my drawing?"

AI: Uses civil3d_query with:
  var surfaces = new List<object>();
  foreach (ObjectId id in CivilDoc.GetSurfaceIds()) {
    var s = Transaction.GetObject(id, OpenMode.ForRead) as TinSurface;
    surfaces.Add(new { s.Name, s.Layer });
  }
  return surfaces;

Result: [{ "Name": "EG", "Layer": "C-TOPO-EG" }, ...]
```

## Skills Library

Skills are documented C# code templates in `skills/`:

```
skills/
├── surfaces/           # Surface operations
├── alignments/         # Alignment + station/offset
├── points/             # COGO points
├── geometry/           # Lines, polylines, text
├── drawing/            # Drawing info
└── workflows/          # Complex multi-object operations
```

### Script Globals

Code executed via `civil3d_execute` or `civil3d_query` has access to:

| Global | Type | Description |
|--------|------|-------------|
| `Document` | `Document` | Active AutoCAD document |
| `CivilDoc` | `CivilDocument` | Active Civil 3D document |
| `Database` | `Database` | Document database |
| `Transaction` | `Transaction` | Active transaction |
| `Editor` | `Editor` | Document editor |

All Civil 3D namespaces are auto-imported.

## Setup

### 1. Build MCP Server
```bash
npm install && npm run build
```

### 2. Build Plugin
```bash
# Copy DLLs from Civil 3D to C_References/ (see C_References/README.md)
cd plugin/Civil3dMcpPlugin
dotnet build
```

### 3. Load in Civil 3D
```
NETLOAD → select Civil3dMcpPlugin.dll
C3DMCPSTATUS → verify running
```

### 4. Configure AI
```json
{
  "mcpServers": {
    "civil3d": {
      "command": "node",
      "args": ["/path/to/civil3d-mcp/build/index.js"]
    }
  }
}
```

## Environment Variables

| Variable | Default | Description |
|----------|---------|-------------|
| `CIVIL3D_HOST` | `localhost` | Plugin host |
| `CIVIL3D_PORT` | `8080` | Plugin port |
| `CIVIL3D_COMMAND_TIMEOUT` | `120000` | Execution timeout (ms) |
| `LOG_LEVEL` | `info` | Log level |

## Security

The Roslyn sandbox blocks:
- Process execution (`Process.Start`)
- File deletion (`File.Delete`)
- Network requests (`HttpClient`, `Sockets`)
- Registry access
- Dynamic assembly loading

All Civil 3D API operations are allowed.

## License

MIT. Copyright (c) 2025 lisiting01 (proyecto base) y Copyright (c) 2026 Ing. Leonard Natividad (versión 2).

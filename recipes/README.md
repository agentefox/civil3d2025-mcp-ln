# Recetas C# del civil3d-mcp (v2.3)

Código probado que se ejecuta con `civil3d_recipe(name, params)`. Se listan con `civil3d_recipes`.
Editar o agregar un `.csx` no requiere recompilar ni reiniciar.

Encabezado:
```
// @description Qué hace
// @write true|false
// @param nombre tipo valorPorDefecto | descripción   (tipo: string, string[], number, bool)
```
El cuerpo usa las variables globales Document, CivilDoc, Database, Transaction, Editor y los parámetros
declarados. Debe terminar con `return` de un resultado corto (conteos, avisos), no de listas largas.
Un `string[]` sin valor por defecto es obligatorio; para hacerlo opcional, usar `-` como valor por defecto.

## Dos MCP, una sola instancia de Civil 3D
- **civil3d** (puerto 8080, v2.3 SINCO): documentos, abrir/guardar/cerrar, plantilla, membrete, recetas,
  `civil3d_query`/`civil3d_execute`, `civil3d_render`, `civil3d_command`. Es el que hace el trabajo de láminas.
- **civil3d-sacred** (puerto 8081, v1.4): `civil3d_health`, `civil3d_drawing info` (sistema de coordenadas,
  conteo de objetos Civil) y objetos de Civil 3D (superficies, alineamientos, perfiles, corredores, grading,
  parcelas, secciones). Usarlo para diagnóstico rápido y para todo lo que sea modelo Civil.
- Ambos trabajan sobre el dibujo activo: no lanzar operaciones de escritura en paralelo desde los dos.

## Formato SINCO de láminas existentes (orden)
1. `sinco_membrete` — membrete SINCO, contenido centrado, notas.
2. `civil3d_view(layouts=[...], limits=[0,0,840,594])` y `civil3d_titleblock` por layout.
3. `sinco_estilos` — cotas, leaders, textos, viewports, títulos.
4. `sinco_hatch` — concreto, solado y acero en las vistas.

## Rehacer un plano dañado y su grilla (02/12/2026, Anexo C del Manual de Contingencia)
Síntoma de dibujo dañado: Import Styles, pegar etiquetas o `ExportTo` no traen estilos de etiqueta
(quedan nulos o como copia vacía de Standard). No se repara: se rehace.
1. Abrir el original en solo lectura y `civil3d_save(saveAs=...\_ANTERIOR\<nombre>.dwg)`; cerrar.
2. `civil3d_new_from_template(path=<original>, titleblock=false, overwrite=true)`.
3. `sinco_rehacer_plano` en 3 pasos, guardando después de cada uno:
   `modelo=true, traerLayouts=false` → `modelo=false, traerLayouts=true` → `geomap=true` (manda las imágenes al fondo).
4. `sinco_encajar(layout)` — zona útil con 5 mm a las guías Defpoints (34–825 × 75–579); si no cabe en alto,
   recorta el mapa por arriba. Primero `soloInforme=true`.
5. `sinco_grilla(layouts)` — grilla en el modelo con etiquetas COORDENADA NORTE/ESTE; borra grillas antiguas y
   grupos huérfanos.
6. `civil3d_render(layout, window=[0,0,840,594])` (sin ventana el render puede salir en blanco) y `civil3d_save`.

## Recetas de consulta (v2.5, 18/12/2026)
- `inventario_rapido` — layouts con viewports y escalas, conteo tipo|capa, superficies y alineamientos. Primera llamada de toda tarea.
- `areas_capas` — áreas por capa (polilíneas cerradas, hatch, regiones), total y los N mayores con handle; `factor` 0.0001 para ha.

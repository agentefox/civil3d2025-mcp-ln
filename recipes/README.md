# Recetas C# del civil3d-mcp (v2.2)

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

Formato SINCO de láminas existentes (orden):
1. `sinco_membrete` — membrete SINCO, contenido centrado, notas.
2. `civil3d_view(layouts=[...], limits=[0,0,840,594])` y `civil3d_titleblock` por layout.
3. `sinco_estilos` — cotas, leaders, textos, viewports, títulos.
4. `sinco_hatch` — concreto, solado y acero en las vistas.

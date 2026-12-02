# Patrones de hatch SINCO (.pat)

- `SINCO_ONDAS.pat` (02/12/2026, v2): réplica de la imagen de referencia. Módulo 25 x 25 (1 unidad = paso de la red),
  42 líneas horizontales y 41 verticales sobre la red, continuas entre módulos, y 15 ondas (periodo 5, amplitud 0.75,
  3 por fila, filas cada 5). 119 familias.
  Instalado en `D:\STANDAR SINCO\Support` (ruta agregada a las rutas de soporte de Civil 3D el 02/12/2026).
- Para replicar otra imagen (líneas sobre una red + curvas), en este orden, con la imagen en la misma carpeta:
  1. `1_trazar_imagen.py`: detecta los tramos horizontales y verticales (píxeles) -> `trazo.json`.
  2. `2_medir_ondas.py`: quita las líneas y ajusta cada onda (x0, periodo, amplitud, centro) -> `ondas.json`.
  3. `3_ajustar_red.py`: pasa a unidades de la red, une solapes y comprueba uniones y continuidad en los bordes -> `red.json`.
  4. `4_comparar.py`: píxeles de la imagen que el trazo no cubre (debe quedar solo el sobrante de los bordes).
  5. `5_generar_pat.py`: escribe el .pat (las curvas se aproximan con cuerdas en una subred de 1/16 para que repitan exacto).
  Revisar con `ver_patron.py archivo.pat salida.png`. Ajustar en los scripts: ruta de la imagen, paso y origen de la red.
- En un .pat de un solo patrón, el nombre del archivo debe ser igual al del patrón (`*SINCO_ONDAS`).

# GRILLA - grilla de coordenadas SINCO para Civil 3D 2025

Ing. Leonard Natividad - SINCO Geotechnical S.A.C. Idea original: GRILLA (VBA) de Walter Huatuco Lopez, Peru 2017.

- `src/` código C# (`GrillaSinco.cs` lógica, `FormGrilla.cs` ventana, `GrillaSinco.csproj` proyecto .NET 10).
- `COMPILAR-GRILLA.bat` compila y deja `GrillaSinco_v1.dll` en `D:\CHUSPIC-SANTA-LUISA\INFORMACION_CLAUDE\GRILLA`
  (o en la carpeta que se pase como parámetro). El DLL no se sube a git: cada PC lo compila.
- `paquete/` scripts del paquete para compartir (INSTALAR, DESINSTALAR, LEEME, PackageContents.xml). Al compilar se arma
  `INFORMACION_CLAUDE\GRILLA\Grilla-SINCO` con estos scripts, el DLL nuevo y la plantilla: solo hay que comprimirla y enviarla.
  La versión del paquete (manifiesto, INSTALAR y LEEME) se toma sola del DLL compilado; la plantilla se recopia si cambió.
- Comandos: `GRILLA` (ventana: Grilla en Layout / en Model / Utilitarios) y `GRILLABORRAR`.
- Versión: se cambia solo en `<Version>` del `.csproj`; la ventana la muestra.
- Las recetas del MCP `sinco_grilla`, `sinco_rehacer_plano` y `sinco_encajar` aplican la misma lógica sin interfaz.

## Historial
- 1.1.0 (02/12/2026): avisa si el dibujo no acepta los estilos de la plantilla y no deja copias vacías de Standard; versión visible en la ventana; .NET 10.
- 1.0.0: grilla en el modelo con etiquetas Civil 3D COORDENADA NORTE/ESTE, capa SC_CIV_06_COORDENADAS.

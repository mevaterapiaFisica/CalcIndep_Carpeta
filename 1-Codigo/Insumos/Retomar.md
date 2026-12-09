# Retomar el trabajo (estado al 2026-12-04)

Leer primero esto, después `PlanActualizacion.md` (plan completo y decisiones) y `Fase2_Flujos.md` §7 (reglas de flujos).
Objetivo: reescribir "Armado de Carpeta" (WinForms/ESAPI) como plugin WPF nuevo mientras el programa actual sigue en uso clínico.
Usuario: físico médico de Mevaterapia; prueba en Eclipse 13.6 real y pasa capturas/PDF/txt a `Insumos`. Respuestas en español, breves.

## Dónde está el código
- Programa actual (sigue en uso, NO romper): `1-Codigo/CalcIndep_Carpeta/` (WinForms). Algunos fuentes se comparten con el nuevo (una sola copia, enlazados): `Chequeos.cs`, `EsapiCompat.cs`, `crearPPF*.cs`, `IO.cs`, `Equipo.cs`, `Haz.cs`, `Estilos.cs`, `CargaEnGoogleDrive.cs`.
- Nuevo: `1-Codigo/Nuevo/`
  - `Core/` (net48, sin ESAPI/UI): Modelo, Equipos, DetectorTecnica, Flujo, Corrimientos, CIDatos(+`CIDatos.txt` embebido), CIFotones, Interpolacion, InformeFormato.
  - `Core.Tests/`: `dotnet run --project Core.Tests` imprime OK. Incluye regresión del CI contra el set de referencia de la red (se omite sin acceso) y golden `Datos/ci_base.csv`.
  - `Plugin/`: DLL ESAPI de una sola pieza (`Script.cs` punto de entrada; `Ventana.cs` ventana principal en código, sin XAML; `Etapa*.cs` una ventana por módulo; `LectorPlan.cs` adaptador ESAPI→Core; `ImagenesPlan.cs` imágenes del informe).
  - `build.ps1`: corre tests y compila las 3 versiones (`-p:EclipseVersion=13_6|15_6|18_2`).
- Datos de pacientes en `Insumos/` están en `.gitignore` (png, PPF, `_CI.txt`, Thumbs.db). No commitear datos de pacientes. Credenciales Google (`credentials.json`, `token.json`) también ignoradas.

## Cómo compilar y probar en Eclipse
- Compilar una versión suelta: `dotnet build Plugin/Plugin.csproj -c Release -p:Platform=x64 -p:EclipseVersion=13_6 -p:OutDir=bin/pruebaN/`.
- Eclipse bloquea la DLL cargada: compilar siempre a una carpeta nueva `bin/pruebaN/` (hoy van en la 11) y copiar la carpeta COMPLETA (trae las DLL de Google/MigraDoc) a Eclipse.
- Herramienta del entorno: las barras invertidas se pierden en heredocs de Bash/Python; para rutas UNC o strings con `\` usar la herramienta Edit/Write, no scripts.
- Commits al final con la línea `Co-Authored-By` que indique el sistema. Rama `master`; se pushea a `origin/master`.

## Estado por módulo (Fase 4)
| Módulo | Estado |
|---|---|
| Chequeos | Reutiliza `Chequeos.cs` actual. Proyecto Chequeos (instancia posterior, más completo) se compara y migra algo más adelante. |
| PPF | Probado en 13.6: idéntico byte a byte al programa viejo. |
| Corrimientos | Probado en 13.6: 1 iso, 2 isos con el primero en ref, FFS. Iguales al viejo. |
| CI fotones | Portado a Core; 601/601 campos idénticos al programa actual. Ventana `EtapaCI`; aviso en rojo si el punto está a ≤3 mm del borde del campo (alta sensibilidad por kernel 1/R y MLC). Cuña física: no se usa en ningún centro (no hace falta probar); dinámica sí en algunos. SRS: el programa viejo nunca anduvo (falta tabla OAR de Golden Data) → Core avisa en vez de dar número. Electrones: CI externo (MATLAB). |
| Informe | Probado en 13.6 con plan VMAT (pelvis) y con PlanSum (2 planes). Ver abajo. |
| Guardar imágenes (DRR) | `EtapaImagenes.cs` + botón en `Ventana`. Compila (`bin/prueba13/`), PENDIENTE probar en 13.6 y comparar PNG contra el programa viejo (sentido de giro del colimador, láminas, reglilla). Corregido: sin desborde de píxel, electrones se saltan (no cortan), láminas según nº de pares / `Beam.MLC.Model` (Millennium o HD120), solo campos elegibles sin DRR abortan. Pendiente: PlanSum (Script.cs solo abre Informe), eje = centro de imagen (como el viejo). |
| DICOM (mover) | `EtapaDicom.cs` + botón en `Ventana` (`bin/prueba15/`, compila, SIN PROBAR): busca en `5 - Para Asignar` el RP que coincide (ID, plan, campos, UM) y mueve RP+DRR setup+RS+CT a `1 - Inicios\<APELLIDO, Nombre ID>\` (`<plan>.dcm`, `DRRs\`, `BACKUP`). No borra RI sobrantes (el viejo sí). Pendiente: PlanSum (subcarpeta por plan), Quilmes fuera, exportación con DicomExport.Core (Fase 6; el fuente/DLL no está en el repo). |
| Orden de tratamiento | ESAPI solo da el de creación. Imágenes y PPF usan el diálogo manual. Idea: el RP exportado trae `ReferencedBeamSequence` (orden en el grupo de fracciones) → comprobar si coincide con el orden real. |

## Informe (último trabajo)
- `EtapaInforme.cs`: acepta `PlanningItem` (plan o `PlanSum`). Campos editables: tipo de tratamiento, dosis total y fracciones (por defecto suma de los planes), estructuras del DVH (lista múltiple), volumen donde centrar las imágenes (combo; auto = PTV "high/alt" o el PTV más grande o isocentro) y niveles de isodosis en cGy (coma; por defecto 107/100/95/80/50 % de la dosis total).
- Suma: se abre desde `Script.cs` cuando no hay `PlanSetup` y hay `PlanSumsInScope` (un chooser si son varias). En 13.6 `PlanSum` no tiene `StructureSet`: se usa el del primer plan. Tabla de campos por plan ("ID (dosis: X cGy)").
- `ImagenesPlan.cs`: axial/sagital/coronal por el centro; CT con ventana 400/40, curvas de isodosis (solo líneas, colores de frío a caliente), contornos de las estructuras elegidas, leyenda en cGy solo en el axial, axial recortado al body +15 mm; CT y dosis leídas solo en z de los PTV elegidos ±5 cm (también recorta sagital/coronal). Dosis leída por voxel (`Dose.GetVoxels`) e interpolada trilineal; render con sobremuestreo ×2 y reducción con filtro bicúbico (suaviza líneas); máscara de estructuras en sag/cor con cobertura interpolada (borde suave entre cortes). Supone imagen sin inclinación.
- Si hay exactamente 3 capturas del paciente en `<programa>\Imagenes` (por orden de nombre: axial, sagital, coronal) se usan en lugar de generarlas.
- MigraDoc/PDFsharp 1.32 NO muestra imágenes `base64:`; se pasan como archivos temporales (se borran al terminar).
- Bandas blancas verticales en el sagital = camilla del tomógrafo (no es problema).
- Última versión generada y probada: `Plugin/bin/prueba12/`. Imágenes se guardan como JPEG q90 (temporales `.jpg`). Tiempo ~40 s (ver pendiente 1).

## Pendientes (orden sugerido)
1. HECHO `prueba12` (probada 2026-12-04): imágenes JPEG q90 (PDF mucho más liviano), máscara de estructuras suavizada ([1 2 1]) y evaluada solo en su caja. Imágenes OK. PENDIENTE (más adelante): reducir tiempo de generación, sigue ~40 s (era 12 s antes del sobremuestreo). Ideas: `SUPER`/`ESCALA` más bajos, `dosis.En` y `Bil` por píxel (delegados) → precalcular por fila/grilla, paralelizar, dibujar isodosis a resolución menor.
1b. PENDIENTE Informe: al cambiar la dosis prescripta (dosis total) en la ventana, los niveles de isodosis sugeridos (107/100/95/80/50 %) deben recalcularse/actualizarse solos.
2a. HECHO sin probar (`bin/prueba20/`): PlanSum en todas las etapas vía `VentanaSuma.cs` (lista de planes de la suma; cada plan abre la `Ventana` normal con `enSuma`=true → DICOM en subcarpeta por plan; botón Informe de la suma). Pendiente: probar con una suma real.
2b. HECHO sin probar (`bin/prueba17/`): informe del CI nuevo en `EtapaCI.cs` (ventana única: tabla viva, punto de referencia por campo o para todos, resumen general, vista de la apertura con el punto, PDF + `_CI.txt`). Verificar en Eclipse orientación/signo del dibujo de apertura (X/Y del punto) y el PDF. Falta impresión directa (se imprime el PDF).
2. Informe: presets de isodosis para casos conocidos (cabeza y cuello 3 niveles, canal anal 3 etapas, etc.) — el usuario pidió dejarlo para cuando todo esté funcional; selección de estructuras por defecto según flujo; unificar con `crearInforme`/`crearInformeSuma` del viejo (código muerto en gran parte).
3. Informe del CI (PDF/impresión de ReporteCI, dibujo del campo) — hoy solo en el programa viejo.
4. Guardar imágenes (DRR), DICOM, Sitramed helper, PlanSum en las otras etapas (hoy solo informe).
5. Fase 4 restante: comparar Chequeos con Proyecto Chequeos; Viamonte (DicomID/RefToIso); tabla OAR SRS desde Golden Data.
6. Probar en 15.6 y 18.2 reales (compilan, nunca se cargaron). Equipos: hoy se usa solo Eclipse 13.6 (SJ pasa a 18.2, Viamonte 15.6 más adelante).
7. Seguridad: rotar el client secret de Google OAuth; endurecer credenciales.
8. Fase 5 (UI WPF definitiva, XAML) y 6 (automatizaciones) del plan; Fase 7 validación y puesta en marcha.

## Reglas de negocio útiles (ver `Fase2_Flujos.md` §7)
- Etapas exigen plan PlanningApproved/TreatmentApproved, salvo Chequeos.
- El plan CI se busca en el mismo curso (ID con "CI" y mismos campos de tratamiento); si hay más de uno se elige de una lista; el CI usa el plan que se abrió.
- PDF y `_CI.txt` se escriben en la carpeta del plan: `IO.crearCarpetaPaciente(apellido, nombre, id, curso, plan, equipo)`.

# Plan de actualización — Armado de Carpeta (CalcIndep)

> **Para retomar en un chat nuevo: leer primero `Retomar.md`** (estado actual, cómo compilar/probar, pendientes).

Fecha: 2026-11-25. Basado en lectura completa del código actual, `CalcIndepResumenTecnico.md`,
DicomExtract (`DicomExport.Core`), `SITRAMED_SCRAPING.md` (Meva.Rt) y UMindep (MATLAB).

## 0. Decisiones tomadas

| Tema | Decisión |
|---|---|
| Versiones Eclipse | **Actualizado 2026-11-25: hoy el programa se usa solo en Eclipse 13.6.** Se mantienen los 3 builds (`EsapiCompat`) para no cerrar la puerta a 15.6/18.2, pero la validación se hace solo en 13.6. |
| .NET | 4.8 (ya es el target actual en las 3 versiones). Compatible con `DicomExport.Core` (net48) y EvilDICOM (net472). |
| Estrategia | **Reescritura completa** en WPF. La versión actual sigue en uso clínico hasta validar la nueva. |
| Validación | Set de planes de referencia con resultados esperados; comparación automática antes/después. |
| Corrimientos | Se mantiene Google Sheets, asegurando credenciales y minimizando datos del paciente. |
| Modo de ejecución | Plugin ESAPI (DLL) es el modo real. El EXE standalone queda solo para debug y para correr el set de referencia. |
| Entorno de prueba | No hay Eclipse de prueba. Pruebas en Eclipse clínico (por el usuario) solo en modo lectura + tests offline sobre snapshots (ver Fase 1). |
| Detección de técnica | Reusar `ObtenerTecnica` de Proyecto Chequeos (`PruebaTreeListView\Plan.cs:156`, `MetodosAuxiliares.cs:125,144`). |

Principios (ponytail): sin frameworks de MVVM/DI/plugins; `INotifyPropertyChanged` a mano; flujos y
datos de equipos como archivos de datos (CSV/JSON), no código; una solución, pocos proyectos.

## 1. Diagnóstico resumido

**Estado general:** ~12k líneas. `Form2.cs` (Form_CI) tiene 3.092 líneas, la mayoría datos de haz
hardcodeados. La lógica está mezclada con la UI (botones de `Form1` llaman directo a ESAPI, archivos y
MessageBox). Lo único automático hoy son los Chequeos al abrir; todo lo demás es botón por botón.

**Bugs con impacto clínico (a corregir también en la versión actual, Fase 0):**
- `crearPPF.cs:76-83`: solo 6X/10X/6X-SRS cuentan como fotones → **15X (Q_Equipo2) se escribe ELECTRON en el PPF**.
- `crearPPF.cs:247-258`: `"16E".Contains("6")` → `_06MeV`; 15E/18E sin sufijo.
- `dcm.cs:63,601,607,618` y `crearInformeSuma.cs:41-44`: búsqueda de archivos por `Contains(paciente.Id)` →
  ID 123 matchea 1234 → **puede mover/borrar DICOM o imágenes de otro paciente**.
- `dcm.cs:192`: borra RI del plan que no son DRR de setup.
- `Form2.cs:1953`: `case "SRS"` nunca matchea `"6X-SRS"` → resultado 0, sesgo 100%. `OAR_GD_6X_SRS` vacío.
- `Form2.cs:1881` vs `1907/1933/1959`: 6X usa `x,z`, el resto `x,y` (probable copy-paste).
- `Form2.cs:195-204`: FFP con los mismos signos que FFS; inconsistente con `crearPatMove.cs:270-284`.
- `crearInforme*.cs`: `GetUniqueFilename` chequea en el directorio de trabajo pero guarda en otro → **puede sobrescribir PDFs**.
- `Equipo.cs:68`, `Haz.cs:29-33`: `Convert.ToDouble` dependiente de cultura (en es-AR "0.016" → 16).
- `Form1.cs:267`: `Environment.Exit(1)` en Salir → cierra Eclipse.

**Otros bugs:** catch que muestra `EventArgs` en lugar de la excepción (`Form1:299,311`); Guardar imágenes con
PlanSum siempre falla por cast (`Form1:426`); informe por portapapeles con plan único falla
(`crearInformeSuma:940`); numeración de isos en corrimientos se corre (`crearPatMove:129-136`);
`MiddleName.ToUpper()` con null; DRR corta en el primer campo de electrones; dose rate de CRC_EQ1/600C
siempre alerta; tabla CI se duplica con >8 campos; null refs varios (sin punto de referencia, beam fuera de
`Haces.csv`, PlanSum no elegido).

**Seguridad:** usuario/clave ARIA hardcodeados (`Form1:106`); `credentials.json` versionado en git;
`token.json` (refresh token) en share legible por todos; Spreadsheet IDs y rutas `\\10.130.1.253\...` en código.

**Código muerto:** `MoverAEquipo`, casi todo `crearInforme` (solo se usa `Curso()`), 5 métodos de `dcm.cs`,
generación `.PATMOVE` (3 métodos), `Calculo_Electrones` (~740 líneas, devuelve 0), bloques MATLAB comentados,
`Extreme.Numerics` (licencia comercial, usado solo para `IsEven/IsOdd`), MathNet, ~6 Settings sin uso,
`System.Windows.Forms.dll` suelto, `Equipos.txt`.

**Duplicación:** `crearInforme` ≈ `crearInformeSuma`; ramas PlanSetup/PlanSum repetidas en cada botón; lógica de
mover DICOM ×3; `"APELLIDO, NOMBRE-ID"` armado en ~12 lugares; tolerancia 4%/2 cGy en 3 lugares;
clasificación 3DC/IMRT/VMAT en 5 lugares.

**Decisiones por equipo/técnica/sede dispersas en código:** IDs de equipo en Chequeos, crearPatMove,
OrdenCampos, ReporteCI; "Castelar", "San Justo", "Quilmes", "Q_" como literales. SRS solo se infiere para
D-2300CD; **SBRT/IGRT no se detectan** (solo se eligen a mano en el informe).

## 2. Arquitectura objetivo

```
CalcIndep.sln
├─ CalcIndep.Core          (net48, sin UI, sin ESAPI)  ← lógica pura + testeable
│    Modelo propio (PlanInfo, CampoInfo, IsoInfo...), Flujos, Equipos, PPF, CI fotones,
│    Corrimientos, Chequeos, Informe (MigraDoc), rutas/nombres de paciente
├─ CalcIndep.Esapi         (net48, 3 builds 13.6/15.6/18.2, EsapiCompat)
│    Convierte PlanSetup/PlanSum → modelo Core. Render de imágenes (CT+dosis+estructuras, DRR).
├─ CalcIndep.Wpf           (net48, WPF) ← shell de flujos, se carga desde el plugin
│    Script.cs → Execute(ScriptContext) abre MainWindow (WPF)
├─ CalcIndep.Debug         (EXE: CreateApplication sin credenciales hardcodeadas)
│    Abre la UI o corre el set de referencia en batch
└─ CalcIndep.Tests         (asserts sobre Core + comparación contra set de referencia)
```

- ESAPI se lee **una vez** al inicio en el hilo de Eclipse y se convierte al modelo Core. Todo lo demás
  (cálculo, archivos, DicomExtract, Google) trabaja sobre ese modelo → testeable sin Eclipse y sin bloquear la UI.
- Datos de haz de `Form2.cs` (PDD, Sc,p, OAR, GSTT, Rp) → archivos en el share junto a `Haces.csv`.
- Configuración: `Equipos.csv` (ya existe, con parser corregido y cultura invariante) + `Flujos.json` (nuevo) +
  un `config.ini` en el share (rutas, IDs de spreadsheets). Nada de rutas en código.
- Despliegue: plugin `.esapi.dll` + DLLs dependientes en la misma carpeta, una carpeta por versión de Eclipse.

## 3. Plan paso a paso

### Fase 0 — Hotfixes en la versión actual (corre en paralelo, cambios mínimos)
La versión actual sigue en clínica meses → corregir lo peligroso ahí mismo:
1. PPF: clasificación fotón/electrón por `EnergyModeDisplayName` terminado en X/E (no lista fija); sufijo de MeV correcto.
2. Búsqueda de archivos por paciente: matchear ID exacto (token delimitado), no `Contains`.
3. Quitar el borrado de RI ajenos en `dcm.cs:192` (o moverlos a `BACKUP`).
4. `GetUniqueFilename` sobre el directorio destino real.
5. `Environment.Exit` → `Close()`.
6. Parseo CSV con `CultureInfo.InvariantCulture`.
7. `credentials.json` fuera de git (`git rm --cached` + `.gitignore`); rotar el client secret.
8. Catch que muestre la excepción real.
Los bugs de física de CI (SRS, x/z, FFP) **no** se tocan sin el set de referencia (Fase 1).

**Estado (2026-11-25): items 1–8 hechos en el código, compilan en 13.6/15.6/18.2 (EXE+DLL). Sin probar en Eclipse
ni commiteados.** Pendiente del usuario: rotar el client secret de Google (estuvo en git) y probar en Eclipse.

### Fase 1 — Set de planes de referencia (sin Eclipse de prueba)
Opciones evaluadas para probar sin Eclipse:
- *Mock desde DICOM*: obliga a escribir y mantener un segundo adaptador (RTPLAN → modelo) que no es el que corre
  en clínica, y la profundidad efectiva de los puntos de referencia puede no venir en el RTPLAN. Descartado como base.
- **Snapshot desde Eclipse (elegida)**: la nueva lógica trabaja sobre un modelo propio (`PlanInfo`), así que basta
  serializar ese modelo a JSON **una vez por plan** desde Eclipse y después todos los tests corren offline.

Pasos:
1. **Herramienta de captura (primer entregable, solo lectura, chico)**: script ESAPI que, desde el plan abierto,
   guarda en `\\ARIAMEVADB-SVR\va_data$\Calculo Independiente\SetReferencia\<HC>_<plan>.json` todo lo que usan los
   módulos (campos, CPs, mordazas, láminas, cuñas, puntos de referencia con prof. efectiva/SSD/dosis, isos, origen,
   orientación, estructuras relevantes, equipo, fraccionamiento, aprobación) **y** las salidas de la versión actual
   (PPF, sesgos CI, corrimientos, chequeos) cuando se generan. Mismo build x3 versiones.
2. Vos lo corrés sobre 15–25 planes cubriendo: 3DC con/sin cuña (EDW y física), 6X/10X/15X, 6X-SRS, electrones,
   FFS/FFP/HFP, multi-iso, PlanSum, cada equipo/sede, VMAT/IMRT, Quilmes. Prioridad: planes con `_CI.txt` ya
   existente en `\\ARIAMEVADB-SVR\va_data$\Pacientes\0Central` (2.945 históricos) → el sesgo histórico es la
   referencia del CI sin recalcular a mano.
3. Línea base = salidas actuales + sesgos históricos. Diferencias conocidas (bugs de Fase 0 y de CI) se anotan como
   "esperado que cambie" y vos validás el valor nuevo una vez.
4. Para DICOM: muestras reales de RP/RS/CT/RI que me pases (anonimizadas o no) para testear mover/renombrar
   archivos en una carpeta local.
5. Ciclo de trabajo: yo compilo + tests offline verdes → vos probás en Eclipse clínico (siempre solo lectura;
   las escrituras van a carpeta de prueba configurable hasta validar el módulo).

**Estado Fase 1 (2026-11-25):**
- Modo batch `--minar` (Minado.cs, PlanSnapshot.cs): 973 JSON de 500 pacientes en 13.6, en
  `\\ARIAMEVADB-SVR\va_data$\Calculo Independiente\SetReferencia` (+ `lista.txt`, `minado_log.txt`).
- PPF: regenerado desde JSON = histórico en 720/730 (salvo orden manual, fecha, DRNAME y planes editados después).
- CI fotones: `Form2.CIFotones.cs` extrae el cálculo de `button_Calc_Click` (sin UI/ESAPI) y `--ci-offline`
  (CIOffline.cs) lo recalcula sobre el set: **601/601 sesgos idénticos al `_CI.txt` histórico** (8 equipos).
  No calculadas: 4 por UM NaN en el plan, 4 con cuña (el snapshot no guardó ángulo/dirección), 2 sin punto localizado.
  Esto es **test de regresión**, no valida la física (ver bugs de x,z vs x,y y SRS más arriba).
- Huecos aceptados: electrones (CI en MATLAB), 15X/Quilmes (pendiente, chequeo manual, sin acceso a esos datos),
  EDW (en desuso), FFP (poco frecuente; el usuario buscará casos para PPF).

**Hallazgos del CI de fotones (2026-11-25), con `--ci-offline` / `--ci-barrido`:**
- Error con campos de 400 mm: `Interp2D`/`Interp1D` pasaban el último nodo de la tabla (400 mm). Corregido.
- `dist_agua` de 10X/15X/SRS usaba (x,y) en vez de (x,z) como 6X (y = eje del haz). Corregido; sobre el set solo
  afecta 10X de Equipo3: 4 de 26 filas cambian 0.1 punto.
- CP impares (IMRT/VMAT, no pasan por CI): ya no fallan (el último CP toma el intervalo anterior).
- **Matriz de transmisión del MLC** (`Multiply_subMatrix`): estaba desplazada 1 mm (filas y columnas) y con la última
  fila/columna en 0, por pasar índices de MATLAB (base 1, inclusivos) a C# (base 0, `<`): un campo abierto de 10x10 cm
  transmitía 9801 de 10000 píxeles y la fila superior de la apertura se descartaba. **Corregido** (decisión del usuario:
  corregir lo incorrecto aunque no mejore el acuerdo con el TPS). Efecto medido sobre 601 campos: mediana del cambio de
  sesgo 0.1 puntos, p90 0.8, p99 3.6; 14 campos pasan de 2 puntos; 9 cambian de semáforo (todos hacia peor, 8 de verde a
  rojo); el desvío del sesgo vs TPS pasa de 3.02 a 3.08. Los `_CI.txt` históricos ya no se reproducen exactamente con
  `--ci-offline` (antes 601/601; ahora 438/601 dentro de 0.15): la línea base anterior queda en el historial de git
  (commit `dde42d5` y anteriores).
- Dibujo del MLC (`dibujarMLC`, imagen del informe CI): dibujaba 59 pares en vez de 60. Corregido.

### Fase 2 — Definición de flujos (sesión conjunta) — CERRADA 2026-11-27, ver `Fase2_Flujos.md` §7
1. Matriz técnica × equipo × sede → etapas y modo de cada etapa (Auto / Guiada / Manual-checklist / No aplica).
   Borrador inicial (a confirmar):

   | Flujo | Chequeos | CI | DICOM | PPF | Corrim. | Guardar img | Informe |
   |---|---|---|---|---|---|---|---|
   | 3DC fotones, equipo DicomRT | Auto | Guiada | Auto (export+mover) | Auto | Auto | Auto+Guiada | Auto+Guiada |
   | 3DC fotones, equipo ARIA | Auto | Guiada | — | Auto | según equipo | Auto+Guiada | Auto+Guiada |
   | Electrones | Auto | Externo (UMindep) | según equipo | Auto | según equipo | Auto+Guiada | Auto+Guiada |
   | IMRT/VMAT | Auto | — | según equipo | Auto | según equipo | algunos equipos | Auto+Guiada |
   | SRS/SBRT | Auto | según técnica | + Exactrac | Auto | según equipo | ? | Auto+Guiada |
   | Equipo 3 | … | … | + SGRT | … | … | … | … |
2. **Detección automática** del flujo: portar `ObtenerTecnica` (Proyecto Chequeos) → técnicas Electrones,
   RC_HazSRS, RC_VMAT, SBRT_HazSRS, SBRT_VMAT, IMRT, VMAT, TBI, Arcos3DC, Static3DC. Hoy SRS/SBRT solo se detectan en
   D-2300CD (y SBRT también en Equipo3) con umbrales 390/590 cGy y estructura Brain/Cerebro → pasar equipo y umbrales
   a config. Equipo/sede desde `Equipos.csv`. El usuario confirma o cambia el flujo propuesto.
   Ideal: que Proyecto Chequeos y CalcIndep compartan esa clase (mismo archivo fuente) en vez de copiarla.
3. Mover a `Equipos.csv`/`Flujos.json` todo lo que hoy es `if (equipo == "...")`: necesidad de corrimientos,
   2D/2D match posible, camilla, dose rate, logo/centro, sufijo Sitra, modo DICOM (Inicios / Quilmes / ARIA).

### Fase 3 — Esqueleto de la nueva solución — EN CURSO (2026-11-27)
Hecho en `Nuevo/`: `Core` (modelo, tabla de equipos, detector de técnica, planificador de flujo; sin ESAPI/UI),
`Core.Tests` (check ejecutable), `Plugin` (DLL ESAPI de una sola pieza: adaptador `LectorPlan` + ventana WPF en código;
compila para 13_6, 15_6 y 18_2 con `Nuevouild.ps1`). **Probado en Eclipse 13.6 real (2026-11-30):** carga la DLL, abre la ventana WPF, detecta bien mama 3DC, próstata VMAT,
SBRT VMAT y RC haz SRS; con plan suma muestra el aviso. Falta: 15.6/18.2 reales, y el EXE de debug (abrir paciente por ESAPI sin credenciales en código).
Detalle original:
1. Crear solución y proyectos de §2; build script para las 3 versiones (reusar `build.ps1`).
2. `Script.cs` → ventana WPF vacía con datos del plan; verificar que carga en **Eclipse 13.6, 15.6 y 18.2 reales**
   (riesgo principal: carga de DLLs dependientes y WPF dentro de Eclipse 13.6).
3. Modelo Core + adaptador ESAPI (incluye PlanSum como "lista de etapas" → elimina todas las ramas duplicadas).
4. EXE de debug sin credenciales en código (usuario de Windows / prompt).

### Fase 4 — Portar módulos a Core (uno por vez, cada uno con su test contra el set de referencia)
Orden por riesgo/valor:
1. **Chequeos** (decisión 2026-11-30): NO se migran ni amplían ahora. El Proyecto Chequeos (instancia posterior, más exhaustiva y
   actualizada, con más equipos) queda aparte. Se reutiliza `Chequeos.cs` actual tal cual (mismo fuente enlazado desde
   `Nuevo/Plugin`, una sola copia) y se muestra en la ventana nueva. Más adelante, con el resto funcionando: comparar ambos
   conjuntos y traer algunos automáticos; ahí corregir dose rate y mover umbrales a config.
2. **PPF** (2026-11-30: botón "Generar PPF" en la ventana nueva, con orden de campos WPF; usa `crearPPF.ppfCompleto` compartido; probado en Eclipse 13.6: PPF idéntico byte a byte al del programa actual en un plan 3DC): mismo formato byte a byte (comparar con salida actual y con la de UMindep), con fixes de Fase 0.
3. **Corrimientos** (2026-11-30: `Core/Corrimientos.cs` + botón en la ventana nueva con confirmación; probado en Eclipse 13.6 (1 iso, 2 isos con el primero en ref, FFS): iguales al programa viejo; PatMove .PATMOVE legacy no se porta, no se usa): numeración de isos corregida; orientación de paciente en **un solo lugar**; Google Sheets con
   credenciales en carpeta restringida (o cuenta de servicio), sin nombre del paciente si el equipo no lo necesita;
   fallback CSV (Citrix/sin red) igual que hoy.
4. **CI fotones** (2026-11-30, port hecho; falta probar la ventana en Eclipse): `Core/CIFotones.cs` (una sola rutina, tablas por energía en `Core/CIDatos.txt` embebido, sin Extreme.Numerics, `Interpolacion.cs` literal). **Regresión: 601/601 campos idénticos** al programa actual (`Core.Tests/Datos/ci_base.csv`, generado con `--ci-offline`; el test lee el set de la red y se omite si no hay acceso). Ventana nueva `Plugin/EtapaCI.cs` (plan CI del curso, punto elegible, semáforo `CIFotones.Clasificar`, guarda `_CI.txt`). **Pendiente**: informe PDF/impresión del CI y dibujo del campo (siguen en el programa actual, van con el módulo Informe). **SRS no calcula**: el programa actual nunca cargó la tabla OAR del 6X-SRS (devolvía UM infinitas); Core avisa en vez de dar un número; hace falta el perfil fuera de eje del Golden Data. MLC distinto de 60 pares: error claro (antes índice fuera de rango). Cuña: portada sin comparar con el original (el set no la cubre; solo chequeo de cordura). Antes: tablas a archivos de datos; un solo método de cálculo para todas las energías; corregir SRS,
   x/z, FFP, CPs impares, >60 pares de láminas; quitar Extreme.Numerics. Validar contra el set antes de seguir.
5. **Guardar imágenes (DRR)**: corregir cast PlanSum, electrones, overflow de píxel; láminas según el MLC real.
6. **Informe** (2026-12-04: probado en Eclipse 13.6 con plan VMAT y con PlanSum de 2 planes, PDF ok; PlanSum implementado: dosis/fracciones editables, tabla de campos por plan; ver `Retomar.md`): `Core/InformeFormato.cs` (textos y formatos, con tests) + `Plugin/EtapaInforme.cs` (botón "Informe...": PDF con MigraDoc, DVH con Chart en memoria, tablas) + `Plugin/ImagenesPlan.cs` (axial/sagital/coronal generados desde ESAPI: centro del PTV alto o volumen elegido, curvas de isodosis en cGy editables con leyenda, contornos de las estructuras del DVH, axial recortado al body, lectura de CT/dosis solo en z de PTV ±5 cm). Si hay 3 capturas en `<programa>\Imagenes` se usan esas. Imágenes a MigraDoc como archivos temporales (`base64:` no se muestra en 1.32). Pendiente: presets de isodosis para casos conocidos (cabeza y cuello 3 niveles, canal anal 3 etapas), selección de estructuras por defecto según flujo, informe CI (PDF/impresión de ReporteCI). Antes: unificar `crearInforme`/`crearInformeSuma`.
7. **DICOM**: unificar las 3 variantes de mover/renombrar en una, configurada por equipo.
8. Borrar todo el código muerto listado en §1 (no se porta).

### Fase 5 — UI WPF
1. Pantalla 1: datos del plan + **flujo propuesto** (detectado) + resultado de chequeos.
2. Pantalla 2: lista de etapas del flujo con estado (pendiente / ok / alerta / error / omitida); botón
   "Ejecutar automáticas" y cada etapa guiada abre su panel (CI por campo, orden de campos, selección de
   imágenes, datos del informe).
3. Panel de log/resultados con rutas de archivos generados (clic para abrir carpeta).
4. Checklist final de tareas manuales que quedan (imprimir report Eclipse, cargar en Sitramed) mientras no se automaticen.
5. Mockups primero (los reviso con vos), después implementación.

### Fase 6 — Automatización adicional (cada una independiente, por valor)
1. **Exportación DICOM con DicomExtract** (alto valor, bajo riesgo): referenciar `DicomExport.Core`; reemplaza el
   export manual a `5 - Para Asignar`; se ejecuta en hilo de fondo (bloquea hasta ~2–10 min). Pendientes:
   registrar AE/IP de cada PC en el DICOM Daemon y DBDicom; probar RI (nunca probado contra el daemon real);
   verificar que la cantidad de archivos devuelta coincide (si no llega nada devuelve lista vacía sin error).
2. **Imágenes del informe generadas** (alto valor): render propio desde ESAPI de corte axial/sagital/coronal en el
   centro del PTV con CT + isodosis + contornos → elimina Greenshot para el informe y el orden frágil de capturas.
   **Imágenes extra de posicionamiento** (Guardar imágenes; ej. `TE.png`, `TI.png`, `B.png` en
   `Pacientes DRRs\Central Equipo2\PERRONE...\Plan1_FiF (C0_Nov26)`): son capturas de la vista 3D de superficie de
   Eclipse con contorno de campo, línea de láser y punto de dosis. Generables con `Structure.MeshGeometry` (BODY) +
   WPF `Viewport3D` + proyección del campo, pero es lo más costoso de esta fase → quedan **guiadas** (Greenshot +
   selección en la app, con nombre por paciente exacto) y se automatizan al final si vale la pena.
3. **DICOM Storage a Exactrac / Luna (SGRT)**: hoy se exporta desde Eclipse con un filtro por destino (DICOM Storage
   Service, AE local `VMSFSD`): Exactrac Eq4 → AE `PROXY` `10.0.0.38:104`; Luna (SGRT, Equipo 3) → AE `LUNA3D`
   `10.100.74.1:104`. Dos caminos:
   - **A (recomendado si IT acepta)**: registrar `PROXY` y `LUNA3D` como destinos de C-MOVE en el DICOM Daemon de ARIA
     → DicomExtract ya hace C-MOVE, solo cambia el AE destino por llamada. Casi sin código nuevo.
   - **B**: DicomExtract exporta a archivo y la app hace C-STORE (EvilDICOM SCU) a cada nodo. Código nuevo +
     confirmar qué AE llamante aceptan los nodos.
   En ambos: replicar exactamente qué objetos incluye cada filtro de Eclipse (ver pregunta abierta).
4. **Carga en Sitramed** (riesgo medio-alto): no puede correr dentro del plugin (Playwright requiere .NET 6+).
   Propuesta: el plugin deja un "pedido" (HC + rutas de PPF/PDF) en una carpeta cola y un helper en Meva.Rt lo
   sube, verificando HC y nombre en pantalla antes de confirmar. Antes: consultar al proveedor si hay API y
   capturar el formulario de carga.
5. **Cálculo de electrones**: corto plazo, alimentar UMindep con el RTPLAN exportado por DicomExtract (sin campos de
   setup) y dejar el flujo guiado; largo plazo, portar el cálculo de electrones a C# (con el set de referencia).
6. **Impresión de report de Eclipse**: automatizar la UI de Eclipse es frágil y dependiente de versión → última
   prioridad; queda como paso manual del checklist salvo que aparezca una alternativa.

### Fase 7 — Validación y puesta en marcha
1. Correr el set de referencia completo en las 3 versiones (EXE debug) → diferencias = 0 salvo las esperadas.
2. Uso en paralelo (nueva + actual) en un centro 13.6 durante N semanas; registrar discrepancias.
3. Habilitar en el centro 15.6 y el 18.2.
4. Retirar la versión actual y UMindep para PPF/PatMove (queda solo para electrones hasta portarlo).

## 4. Preguntas abiertas

Resueltas (2026-11-25): imágenes extra = capturas 3D de posicionamiento; Exactrac/Luna = DICOM Storage desde
Eclipse con filtros; técnica = `ObtenerTecnica`; sin Eclipse de prueba → snapshots; CI histórico en `0Central`.

Pendientes:
1. **Filtros de export Exactrac / Luna**: ¿qué objetos incluye cada uno (CT, RS completo o solo BODY, RP, RD, RI)?
   Captura de la pestaña de filtros de cada destino.
2. **IT / ARIA**: ¿se puede registrar `PROXY` y `LUNA3D` como destinos C-MOVE en el DICOM Daemon (camino A)?
3. **Corrimientos en Sheets**: ¿quién lee la planilla en el equipo y qué columnas necesita? (para sacar el nombre).
4. **Plan CI rechazado**: hoy solo avisa. ¿Debe bloquear el cálculo?
5. **Report de Eclipse**: ¿es obligatorio el report nativo o alcanza un PDF propio con los mismos datos?
6. **Quilmes**: ¿sigue el flujo propio (`\\10.130.1.253\FisicaQuilmes`) o se unifica con el resto?
7. **Imágenes de posicionamiento**: ¿qué equipos/técnicas las llevan y con qué nombres (TE/TI/B…)? ¿Hay una
   convención fija por técnica? (define si la etapa puede pedir exactamente las que faltan).
8. **Muestras DICOM**: un paciente reciente de Equipo 2 con RP/RS/CT/RI tal como queda en `5 - Para Asignar`.

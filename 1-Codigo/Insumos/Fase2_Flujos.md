# Fase 2 — Definición de flujos (borrador para corregir)

Cómo completarlo: **editá directo este archivo** (o pegame en el chat solo lo que difiere del borrador). Todo lo que
está escrito es lo que yo deduje del código y de `Equipos.csv`; marcá con ✏ lo que esté mal o falte.
Leyenda de modo: **A** = automático · **G** = guiado (el programa prepara y vos confirmás/elegís) ·
**M** = manual (queda en el checklist final) · **—** = no aplica.

## 1. Equipos (de `Equipos.csv`) — confirmar columna "Flujo habitual"

| Equipo | DicomID | Centro | Energías | ¿Opera por DicomRT? | RefToIso (planilla) | Guarda imágenes | Detector | Flujo habitual / observaciones ✏ |
|---|---|---|---|---|---|---|---|---|
| Central Equipo1 | Equipo1 | Central | 6X | no (ARIA) | — | no | MV | |
| Central Equipo2 | Equipo 2 6EX | Central | 6X | **sí** (`\\fisica0\equipo2\DICOM RT`) | Equipo 2 | sí | Chasis | |
| Central Equipo3 | Equipo3 | Central | 6X, 6X-SRS, 10X, 6E-12E | no (ARIA) | — | no | kV | SGRT (Luna) |
| Central Equipo4 | D-2300CD | Central | 6X, 6X-SRS, 10X, 6E-12E | no (ARIA) | — | no | kV | Exactrac |
| Medrano | CL21EX | Medrano | 6X, 6E-12E | **sí** | Medrano | sí | MV | |
| Cetro | PBA_6EX_730 | Cetro | 6X | sí (sin carpeta DICOM) | Equipo Cetro | sí | Chasis | |
| Castelar Equipo1 | CRC_EQ1 | Castelar | 6X, 6E-12E | sí (sin carpeta DICOM) | Castelar Equipo 1 | sí | MV | |
| Castelar Equipo2 | Varian-600C | Castelar | 6X | sí (sin carpeta DICOM) | Castelar Equipo 2 | sí | Chasis | |
| Quilmes Equipo1 | QBA_600CD_523 | Quilmes | 6X | sí | Q_Equipo1 | sí | Chasis | (fuera de alcance por ahora) |
| Quilmes Equipo2 | EQ2_iX_827 | Quilmes | 6X, 6X-SRS, 15X, 6E-12E | sí | Q_Equipo2 | no | kV | (fuera de alcance por ahora) |
| San Justo Equipo1 | SJ1HY | San Justo | 6X | no (Aria 18.2) | —  | sí | kV | |
| San Justo Equipo2 | Varian 21 EX | San Justo | 6X | si (sin carpeta DICOM) | — (txt) | no | Chasis | |
| Viamonte Equipo1 | Pendiente | Viamonte| 6X | si (sin carpeta DICOM) | Pendiente | sí | Chasis | |
| Viamonte Equipo2 | PEndiente| Viamonte| 6X | no (ARIA 15.6) | — | no | kV| |


Preguntas sobre equipos:
1. Los "sí DicomRT sin carpeta DICOM" (Cetro, Castelar 1 y 2): ¿cómo les llega hoy el DICOM? ¿a qué carpeta? ✏ No las tengo, mientras tanto crear carpetas por equipo en \\ARIAMEVADB-SVR\va_data$\Pacientes\DicomRT
2. Equipos con corrimientos: hoy Equipo1, Equipo3 y Equipo4 no cargan corrimientos y San Justo genera un `.txt`. ¿Es correcto
   y definitivo? ✏ Los equipos que no cargan corrimientos esta ok. Lo de SJ y Viamonte Equipo1 es provisorio
3. ¿Qué otros equipos/sedes existen que no estén en `Equipos.csv`? ✏ Agregué a la lista los dos equipos de Viamonte

## 2. Técnicas detectables (de `ObtenerTecnica` del Proyecto Chequeos)

`Static3DC`, `Arcos3DC`, `IMRT`, `VMAT`, `RC_HazSRS`, `RC_VMAT`, `SBRT_HazSRS`, `SBRT_VMAT`, `TBI`, `Electrones`
(+ `Indefinida`). ✏ ¿Falta o sobra alguna (p. ej. TSET, mama con técnica propia, IGRT)? TSET (es un flujo diferente ya que va sin tomo y los dicomRT se generan desde un programa de matlab que luego se importan. Dejar marcado para una etapa siguiente). IGRT es difícil de autodetectar. Agregarlo en la lista para poder seleccionar a mano (no en todos los equipos).

## 3. Matriz técnica × etapa (borrador)

Una fila por técnica; si dentro de una técnica el modo cambia según el equipo, anotalo en la columna "según equipo".

| Técnica | Chequeos | Cálculo indep. | DICOM (export/mover) | PPF | Corrimientos | Guardar imágenes (DRR + posicionamiento) | Informe | Según equipo / observaciones ✏ |
|---|---|---|---|---|---|---|---|---|
| Static3DC (fotones) | A | G (por campo) | A* | A (+ orden de campos G) | A* | A + G | A + G | *solo equipos DicomRT / con RefToIso |
| Arcos3DC | A | — (solo campos estáticos) | A* | A (+ orden de campos G) | A* | A (solo setup) | A + G | |
| IMRT | A | — | A* | A (+ orden de campos G) | A* | *solo equipos DicomRT | A + G | *solo equipos DicomRT |
| VMAT | A | — | — | A (+ orden de campos G) | — | — | A + G | |
| IGRT | A | — | — | A (+ orden de campos G) | — | — | A + G | |
| RC_HazSRS / RC_VMAT (radiocirugía) | A | — | Exactrac | A | A* | ✏ | A + G | Equipo4 (D-2300CD), Equipo 3, Viamonte Equipo2, San Justo Equipo2 |
| SBRT_HazSRS / SBRT_VMAT | A | — | A* + Exactrac (Eq4) / SGRT (Eq3) | A | A* | ✏ | A + G | Equipo4 (D-2300CD), Equipo 3, Viamonte Equipo2, San Justo Equipo2|
| Electrones | A | M (MATLAB, informe jpg) | A* | A | A* | A + G | A + G | Equipos con haces de electrones  |
| TBI | A | ✏ | ✏ | A | ✏ | ✏ | ✏ | | (por ahora dejarlo afuera del flujo igual que TSET. Una vez que esté funcionando lo retomamos)

Siempre, al final: **checklist manual** = impresión del report de Eclipse; carga del PPF y del informe en Sitramed.

## 4. Preguntas por etapa

**DICOM**
- Hoy se exporta a mano a `5 - Para Asignar` y el programa mueve/renombra si el plan está en TreatmentApproved.
  Con DicomExtract: ¿exportar siempre al aprobar el tratamiento, o a pedido del usuario? ✏ Exportar siempre que sea un equipo DicomRT
- Exactrac (`PROXY`, 10.0.0.38:104) y Luna (`LUNA3D`, 10.100.74.1:104): ¿qué objetos incluye cada filtro de export. Exactrac: CT, RS, RP. Luna RS, RP
  (CT, RS, RP, RD, RI)? ¿cuándo se envían (qué técnica/equipo)? ✏ *(captura de la pestaña de filtros)*
- ¿IT puede registrar `PROXY` y `LUNA3D` como destinos del DICOM Daemon? ✏ Creo que lo puedo configurar yo. Tengo acceso al Daemon

**Imágenes**
- ¿Qué técnicas y equipos llevan imágenes de posicionamiento (TE/TI/B…) y con qué nombres? ✏ Tratamientos de volumen mamario, electrones o posicionamientos especiales. Dentro de proyecto chequeo hay un método para detectar tratamientos de volumen mamario. En esos lo generaría automático y en otros 3D, IMRT, VMAT, Electrones permitir como opción
- ¿Qué imágenes lleva el informe (axial/sagital/coronal en el centro del PTV + isodosis): siempre las mismas 3? ✏ Siempre las mismas 3. Si hay varios PTVs centrado en el que se llame PTV_High

**Informe**
- ¿Alcanza un PDF propio o es obligatorio el report nativo de Eclipse? ✏ Obligatorio el report de Eclipse
- El tipo de tratamiento hoy se confirma a mano (IMRT/VMAT/3DC/SRS/SBRT/IGRT): ¿lo pre-detectamos y lo confirmás? ✏ Si

**Reglas de alerta/bloqueo**
- Si el plan CI no está rechazado: hoy avisa pero sigue. ¿Debe bloquear? ✏ No
- ¿Alguna etapa no debe poder ejecutarse hasta que otra esté lista (p. ej. DICOM solo con TreatmentApproved,
  PPF con PlanningApproved)? ✏ Todas deberían requerir mínimo PlanningApporved

**Corrimientos**
- Hoy se suben a Google Sheets (ID, nombre del paciente, plan, desplazamientos). ¿Quién lee la planilla en el equipo y
  qué columnas necesita realmente? ✏ Nombre de Paciente, ID, Nombre de Plan y desplazamientos. Todo

## 5. Cómo va a quedar después (para que lo valides)

1. Se abre el plan en Eclipse y se lanza el script.
2. El programa detecta **técnica + equipo + centro** y propone el flujo; vos confirmás o lo cambiás.
3. Se muestra la lista de etapas con su estado (pendiente / OK / alerta / error / omitida).
4. "Ejecutar automáticas" corre las etapas **A**; las **G** abren su panel (CI por campo, orden de campos, imágenes,
   datos del informe); las **M** quedan en el checklist final.
5. Al terminar: resumen con rutas de los archivos generados y lo que queda manual.

Me parece bien

---

## 6. Decisiones tomadas y pendientes (2026-11-27, revisión de Claude)

**Decidido**
- Quilmes, TSET y TBI quedan **fuera** del flujo por ahora (TSET: flujo aparte sin tomo, DICOM generado desde MATLAB).
- IGRT no se autodetecta: opción manual (solo en algunos equipos).
- CI no rechazado: solo avisa (no bloquea). Report nativo de Eclipse: obligatorio (queda en el checklist manual).
- DICOM: exportar siempre en equipos DicomRT, con DicomExtract, a carpetas nuevas `\\ARIAMEVADB-SVR\va_data$\Pacientes\DicomRT\<equipo>`.
- Exactrac (Eq4): CT + RS + RP. Luna (SGRT): RS + RP. Los destinos `PROXY` y `LUNA3D` los configura el usuario en el Daemon.
- Imágenes del informe: siempre las mismas 3, centradas en `PTV_High` si hay varios PTV. Tipo de tratamiento: se pre-detecta y se confirma.
- Corrimientos: se necesitan todas las columnas (nombre, ID, plan, desplazamientos). Equipos sin corrimientos (Eq1, Eq3, Eq4): correcto. San Justo y Viamonte Eq1 con `.txt`: provisorio.
- Imágenes de posicionamiento: automáticas en mama (método `EsTtodeMama` del Proyecto Chequeos), electrones y posicionamientos especiales; opcionales en 3D/IMRT/VMAT.

**Pendiente — bloquea la definición de flujos** (con la propuesta por defecto de Claude; contestá "ok" o corregí)
1. **Estado mínimo por etapa.** "Todas requieren al menos PlanningApproved" choca con el plan **CI**, que queda *Rejected* a
   propósito. *Propuesta:* el requisito se evalúa sobre el **plan clínico**, no sobre el plan CI; Chequeos corre siempre;
   DICOM (export/mover) exige **TreatmentApproved** como hoy; el resto PlanningApproved. ¿ok? ok
2. **Plan CI ↔ plan clínico.** Hoy se lanza el script sobre el plan CI para el CI y sobre el clínico para lo demás, y los nombres no
   siguen un patrón (`Plan1EZ_FiFCI`, `Plan_OPC1FiCI`, `P_MetaEZC/RCI`, `Planet3d_F_CI`). *Propuesta:* el flujo se abre sobre el
   plan clínico y el CI se busca en el mismo curso (ID con "CI" y mismos campos); si hay duda, se elige de una lista. Me parece bien. Requiere sumar métodos de ESAPI para acceder a planes que no son el de context. Entiendo que se puede: Desde el plan acceder al curso y desde el curso buscar los planes incluidos (quizá algun chequeo ya lo hace)
3. **Detección RC/SBRT en San Justo Eq2 y Viamonte Eq2.** `esRadioCirugia`/`esSBRT` solo funcionan en D-2300CD y Equipo3 (haz
   6X-SRS o VMAT con dosis/fracción > 390/590 cGy) y esos dos equipos solo tienen 6X. ¿Qué criterio usamos (dosis/fracción,
   estructuras, nombre del plan)? Van a ser siempre VMAT, asi que detección como SRS o SBRT VMAT
4. **RC/SBRT en San Justo Eq2 y Viamonte Eq2: ¿a dónde van los DICOM?** Exactrac es solo de Eq4 y SGRT/Luna de Eq3. ¿Tienen 
   algún equivalente? ¿Qué imágenes de posicionamiento llevan RC y SBRT (la celda sigue vacía)? No necesitan DICOM, todo por ARIA. RC no lleva imágenes. SBRT lleva CBCT
5. **Luna (SGRT): ¿todos los planes de Equipo3 o solo algunas técnicas?** (en el pedido inicial decía "pacientes de Equipo 3"). 
   ¿Y en qué momento se envía (estado del plan)? Por ahora dejarlo como opción a agregar, ya que no está definido. Con planning Aproval
6. **DICOM sin carpeta (Cetro, Castelar 1/2, Viamonte Eq1, San Justo Eq1):** ¿cómo recibe hoy el equipo el DICOM? Las carpetas
   `Pacientes\DicomRT\<equipo>` son un destino de paso: ¿se mantiene la estructura `1 - Inicios\<APELLIDO, Nombre ID>\` 
   con `BACKUP`/`DRRs`, o alcanza una carpeta plana por paciente? Mantener, luego tengo que ver en cada centro el flujo de red para que llegue a nala consola
7. **Versiones de Eclipse/ARIA.** San Justo Eq2 figura en ARIA **18.2** y Viamonte Eq2 en **15.6**, pero hoy se usa solo 13.6 (y
   los planes de San Justo que minamos salieron de 13.6). ¿Cuándo migran y cuándo se usaría el programa nuevo ahí? Define si hay
   que validar 15.6/18.2 (alguien debe correr `--minar` en cada uno) y si cambia dónde viven los datos. Aún no están integrados. Una vez que el programa esté funcional en 13.6 se harán pruebas para 15.6 y 18.2

**Pendiente — se puede avanzar con supuestos**
8. `Equipos.csv` (el que lee el programa actual) no tiene estos cambios (SJ1HY como DicomRT, detectores, imágenes de SJ, Viamonte,
   DicomID y hoja RefToIso "Pendiente"). *Propuesta:* no tocar el archivo en producción; la versión nueva usa su propio
   `Equipos` con estas columnas. ok


 Faltan los **DicomID** de Viamonte y la hoja RefToIso de Viamonte Eq1. Eso todavía no lo tengo. Dejar Viamonte comentado por ahora.


9. **"Equipo2 con haces de electrones":** en `Equipos.csv` Equipo 2 6EX solo tiene 6X (Medrano, Castelar 1, Eq3 y Eq4 sí tienen
   electrones). ¿Es Equipo 2 o es otro? Además: ¿automatizamos la exportación del RTPLAN (sin campos de setup) que necesita el
   MATLAB de electrones? No, fue un error de tipeo. Era Equipos con haces de Electrones


10. **IGRT:** ¿en qué equipos está disponible la opción manual? Los equipos que pueden hacer IGRT (en ppio) son Equipos 1,3  y 4 de Central, Equipo 2 de Viamonte, Equipo 1 de San Justo y Equipo 2 de quilmes

11. **Corrimientos en VMAT/IMRT** de los equipos ARIA con `.txt` (San Justo, Viamonte Eq2): la matriz dice "—" para VMAT pero hoy
    esos equipos generan `.txt`. ¿Se mantiene para VMAT/IMRT? No, no llevan corrimientos. Corrijo la tabla

12. **Imágenes del informe:** ¿qué niveles de isodosis se muestran (p. ej. 95/80/50 %) y si no existe `PTV_High` y hay un solo
    PTV con otro nombre, usamos ese (y con varios, el de mayor dosis prescripta)?
107%, 100%, 95%, 80%, 50%. Ok a los PTVs

13. **Imágenes de posicionamiento (mama):** nombres/vistas (TE, TI, B… ¿qué significan y cuándo cambian?) y un ejemplo de
    electrones y de un "posicionamiento especial". TE (tangencial Externo) TI (Tangencial Interno) B (boost). No es fundamental que tenga estos nombres, pueden tener el nombre del campo. Después te busco para fase 6

**Técnico, a probar (no es una pregunta para vos)**
- Que Exactrac (`PROXY`) y Luna (`LUNA3D`) acepten recibir del Daemon (el AE de origen del Daemon puede no estar en su lista de AE de
  confianza; hoy envían desde el servicio `VMSFSD`). Si no, se envía con C-STORE propio usando ese AE.
- Automatizar las imágenes 3D de superficie (TE/TI/B) es lo más caro de la Fase 6; se hace al final y mientras tanto quedan guiadas.


---

## 7. Especificación cerrada (2026-11-27) — base para `Equipos` / `Flujos` de la versión nueva

**Alcance:** equipos activos = Central Eq1-4, Medrano, Cetro, Castelar 1-2, San Justo 1-2. Viamonte: comentado hasta tener DicomID y hoja RefToIso. Quilmes, TSET, TBI: fuera.

**Reglas**
- Requisito de estado se evalúa sobre el **plan clínico**: Chequeos siempre; todas las demás etapas (incluido DICOM) exigen PlanningApproved.
- Flujo se abre en el plan clínico; el plan CI se busca en el mismo curso (ID con "CI" y mismos campos), lista de elección si hay duda. Requiere recorrer `Course.PlanSetups` (ESAPI, fuera del plan de contexto).
- RC/SBRT en San Justo Eq2 y Viamonte Eq2 (solo 6X): siempre VMAT → se detecta `RC_VMAT` / `SBRT_VMAT` por dosis/fracción (umbrales a config). Sin DICOM (todo por ARIA). RC sin imágenes; SBRT lleva CBCT.
- Luna (SGRT): opción agregable (no por defecto), con PlanningApproved. Exactrac: CT+RS+RP (Eq4). Luna: RS+RP.
- DICOM equipos DicomRT: siempre; destino de paso `Pacientes\DicomRT\<equipo>`; estructura final `1 - Inicios\<APELLIDO, Nombre ID>\` con `BACKUP`/`DRRs` se mantiene (red por centro: a resolver por centro).
- IGRT: selección manual, solo en Central Eq1/3/4, Viamonte Eq2, San Justo Eq1, Quilmes Eq2.
- Corrimientos: se decide **por equipo, no por técnica**. No llevan: Central Eq1/3/4, San Justo Eq1, Viamonte Eq2. El resto, según RefToIso.
- Informe: report Eclipse obligatorio (manual) + informe propio; 3 imágenes (axial/sagital/coronal) centradas en `PTV_High` (si no existe: PTV único, o el de mayor dosis prescripta); isodosis 107/100/95/80/50 %.
- Imágenes de posicionamiento: automáticas en mama (`EsTtodeMama`), electrones y especiales; opcionales en 3D/IMRT/VMAT. Nombre = nombre del campo (TE/TI/B no obligatorio). Fase 6.
- Electrones: CI externo MATLAB; sin automatizar RTPLAN por ahora.
- Versiones: construir y validar en 13.6; luego 15.6 (Viamonte Eq2) y 18.2 (San Justo Eq2).

**Matriz §3:** la columna Corrimientos pasa a depender solo del equipo (regla anterior).

**Quedan abiertos (no bloquean Fase 3):** DicomID/RefToIso Viamonte; red por centro hacia consola (Cetro, Castelar, Viamonte Eq1, SJ1); prueba AE Daemon→PROXY/LUNA3D; (cerrado: RC/SBRT en SJ2/Viamonte2 usan los mismos umbrales de dosis/fracción que Central Eq4.)

# Retomar el trabajo (estado al 2026-12-22)

**Tareas para arrancar en un chat nuevo: ver sección "TAREAS PARA EL PRÓXIMO CHAT" al final.** (Las secciones intermedias "Fase 5" y la tabla de módulos son históricas; lo vigente es prueba43 + esa lista. En la tabla, el CI ya NO imprime ni pregunta "¿Imprimir?"; Posicionamiento y Capturas extra son tareas separadas.)

Leer primero esto, después `PlanActualizacion.md` (plan completo y decisiones) y `Fase2_Flujos.md` §7 (reglas de flujos).
Objetivo: reescribir "Armado de Carpeta" (WinForms/ESAPI) como plugin WPF nuevo mientras el programa actual sigue en uso clínico (NO romperlo).
Usuario: físico médico de Mevaterapia; prueba en Eclipse 13.6 real y pasa capturas/PDF/logs (también carpetas de red). Respuestas en español, breves (modo caveman activo en el entorno del usuario).
**Próximo trabajo pedido: reestructurar la UI y el flujo del software (Fase 5, ver al final).**

## Dónde está el código
- Programa actual (sigue en uso): `1-Codigo/CalcIndep_Carpeta/` (WinForms). Fuentes compartidos con el nuevo (una sola copia, enlazados): `Chequeos.cs`, `EsapiCompat.cs`, `crearPPF*.cs`, `IO.cs`, `Equipo.cs`, `Haz.cs`, `Estilos.cs`, `CargaEnGoogleDrive.cs`.
- Nuevo: `1-Codigo/Nuevo/`
  - `Core/` (net48, sin ESAPI/UI): Modelo, Equipos, DetectorTecnica, Flujo, Corrimientos, CIDatos(+`CIDatos.txt`), CIFotones, Interpolacion, InformeFormato.
  - `Core.Tests/`: `dotnet run --project Core.Tests` (CI: 601/601 campos idénticos al viejo, se omite sin acceso a la red).
  - `Plugin/`: DLL ESAPI de una sola pieza. `Script.cs` (entrada: plan → `Ventana`; sin plan y con `PlanSumsInScope` → `VentanaSuma`), `Ventana.cs` (ventana principal, en código sin XAML), `VentanaSuma.cs`, `Etapa{CI,Corrimientos,Dicom,Imagenes,Informe}.cs`, `Posicionamiento.cs`, `ImagenesPlan.cs`, `LectorPlan.cs`, `OrdenCamposVentana`.
  - `build.ps1`: tests + compila 3 versiones (`-p:EclipseVersion=13_6|15_6|18_2`).
- Datos de pacientes (png, PPF, `_CI.txt`, Thumbs.db) y credenciales Google en `.gitignore`. No commitear.
- Commits sin pushear a `origin/master` (pushear solo si el usuario lo pide).

## Cómo compilar y probar
- `dotnet build Plugin/Plugin.csproj -c Release -p:Platform=x64 -p:EclipseVersion=13_6 -p:OutDir=bin/pruebaN/` (desde `Nuevo/`). Carpeta NUEVA cada vez (Eclipse bloquea la DLL cargada); el usuario copia la carpeta COMPLETA a Eclipse. **Última: `bin/prueba43`** (siguiente: 44; ventana nueva `VentanaPrincipal`, SIN PROBAR en Eclipse).
- Herramientas del entorno: las barras invertidas se pierden en heredocs de Bash/Python (usar Edit/Write para strings con `\`); no hay Python instalado; `pip` denegado.
- Commits con la línea `Co-Authored-By` que indique el sistema.

## LECCIÓN IMPORTANTE: ESAPI y los hilos
Los objetos de ESAPI tienen afinidad de hilo: leer CUALQUIER propiedad/método (`Image.Origin`, `XRes`, `XSize`, `Structure.GetContoursOnImagePlane`, `Dose...`) desde un hilo que no es el de UI hace que Eclipse se cierre con "Atomic access violation" (`CheckAtomicAccess`). Se puede paralelizar solo sobre arrays/números ya copiados a locales (así está `ImagenesPlan.Dibujar` con `Parallel.For` y `Posicionamiento.Calcular`). Nunca usar propiedades de `img` dentro de un lambda paralelo. (Crash de prueba21, arreglado en prueba22.)

## Estado por módulo
| Módulo | Estado |
|---|---|
| Chequeos | Reutiliza `Chequeos.cs` actual (no se compara con Proyecto Chequeos: es otro chequeo, general y profundo; el usuario lo descartó). La ventana de suma NO muestra chequeos (el viejo los corría con `esSuma=true`). |
| PPF | Probado en 13.6, idéntico al viejo. |
| Corrimientos | Probado en 13.6, iguales al viejo. |
| CI fotones | Portado a Core (601/601). `EtapaCI`: ventana dinámica con tabla viva, punto de referencia por campo o general, vista de apertura, PDF + `_CI.txt`; al generar pregunta "¿Imprimir?" (diálogo de impresora, `bin/prueba30`, impresión SIN PROBAR). SRS: NO lleva CI (decisión del usuario, rama cerrada). Electrones: CI externo (MATLAB). |
| Informe | Probado (plan, PlanSum). Imágenes axial/sagital/coronal generadas (`ImagenesPlan`), tiempo informe de suma ~3 s tras paralelizar. Dosis total y fracciones editables; isodosis sugeridas se actualizan al cambiar la dosis (si no se editaron a mano); **combo de presets de isodosis** desde `PresetsIsodosis.txt` (formato `nombre ; % , % ...`, hasta 12 niveles; plantilla en `Insumos/PresetsIsodosis.txt` con CyC y Anal; se copia a la carpeta del programa junto a `Imagenes\`). Presets por etapas (canal anal en 3 etapas) NO implementados: hoy un solo juego de % sobre la dosis total. |
| Guardar imágenes | DRR de cada campo (igual al viejo, verificado) en la carpeta de imágenes del equipo. Después **Posicionamiento 3D** (`Posicionamiento.cs`): render propio por software del BODY (sin Viewport3D), isocentro, eje, entrada y contorno del campo (jaws+láminas) proyectado sobre la piel; ventana con lista de campos (nombre editable, tildar), deslizadores de giro y ancho POR CAMPO; se abre solo en mama o con electrones, en el resto pregunta. Verificado contra TE/TI/B de BALBONA (colimador en sentido del DRR, no IEC). Sin texto de dosis (pedido del usuario). Luego las capturas extra sueltas (`Imagenes\` del programa). Sin botones de vista fija (el usuario dijo que así está ok). |
| DICOM (mover) | `EtapaDicom`: mueve RP+DRR+RS+CT desde `5 - Para Asignar` a `1 - Inicios\...`; plan de suma → subcarpeta por plan. Probado hasta ahora en plan simple. No borra RI sobrantes (el viejo sí). Exportación con DicomExport.Core: Fase 6. |
| Suma (PlanSum) | `VentanaSuma`: lista de planes de la suma (cada uno abre la `Ventana` normal con `enSuma`), botón "Informe de la suma". En 13.6 `PlanSum` no tiene `StructureSet`: se usa el del primer plan. Informe de suma probado; el resto de la ventana de suma SIN PROBAR con una suma real (incluye DICOM en subcarpeta por plan). |
| Orden de tratamiento | ESAPI solo da el de creación. Se pide UNA vez en `OrdenCamposVentana` y lo usan PPF, imágenes y posicionamiento. |

## Pendientes
1. **UI/flujo (próximo):** ver abajo.
2. Probar en Eclipse: ventana de suma con suma real (DICOM por plan), impresión del CI.
3. Informe: reducir tiempo si hace falta (`SUPER` 2→1); estructuras por defecto según flujo (preguntar al usuario cuáles por técnica); presets por etapas; unificar con `crearInforme`/`crearInformeSuma` del viejo (código muerto en gran parte).
4. DICOM: borrado opcional de RI sobrantes; exportación vía DicomExport.Core (Fase 6, fuente/DLL no están en el repo); Quilmes fuera.
5. Sitramed helper (plugin deja un pedido en carpeta cola; helper Meva.Rt lo sube; Playwright requiere .NET 6+).
6. TSET (flujo propio con MATLAB, segunda fase). DESCARTADA (2026-12-22): tabla OAR del 6X-SRS (SRS no lleva CI). Viamonte: quitado. IGRT a mano: definitivo asi.
7. Pruebas en Eclipse 15.6 y 18.2: SOLO cuando todo funcione en 13.6 (hoy solo 13.6; SJ pasará a 18.2, Viamonte 15.6).
8. Seguridad: rotar el client secret de Google OAuth; endurecer credenciales.
9. Fase 6 (automatizaciones) y 7 (validación y puesta en marcha).

## Próximo trabajo: reestructurar UI y flujo (Fase 5)
Estado actual de la UI para partir de ahí:
- `Ventana.cs`: datos del plan (equipo, técnica detectada editable, CI del curso), grilla con el flujo propuesto (`Flujo.Proponer(técnica, equipo, estado, esMama, luna, igrt)` en Core: cada etapa con Modo Auto/Guiada/NoAplica y Habilitada), cuadro de chequeos y un botón por etapa (PPF, Corrimientos, CI, Informe, Imágenes, DICOM) habilitados según el flujo. Todas las ventanas se arman en código (sin XAML, para no depender de BAML dentro de Eclipse; evaluar si la carga real permite XAML).
- Cada `Etapa*.cs` abre su propia ventana modal. La suma tiene `VentanaSuma` aparte con su propio flujo.
- Reglas de flujo y tabla técnica×etapa: `Fase2_Flujos.md` §7 y `Core/Flujo.cs`. Reglas de negocio: etapas exigen plan PlanningApproved/TreatmentApproved salvo Chequeos; plan CI en el mismo curso (ID con "CI" y mismos campos).
- Ideas a discutir con el usuario antes de codificar: un solo recorrido guiado (stepper/checklist por técnica) en vez de botones sueltos; estado visible por etapa (hecha/pendiente/no aplica); unificar la ventana de suma con la normal; mantener un único orden de campos; revisar qué datos se piden más de una vez.
- Preguntar al usuario qué le molesta hoy del flujo antes de proponer el diseño (no tengo capturas del uso diario).

## Fase 5 hecha (2026-12-10, prueba31)
`Plugin/VentanaPrincipal.cs` reemplaza `Ventana.cs` y `VentanaSuma.cs`: un solo flujo para plan y suma. Aceptar técnica -> pide orden de campos (por plan) -> corren Auto (Chequeos, Corrimientos, PPF, imágenes, DICOM) -> Guiadas (CI, Informe) esperan "Completar"; hechas en verde. Las `Etapa*.Ejecutar` devuelven bool. Si algún plan no es Planning/TreatmentApproved: aviso y no abre. Informe de suma pregunta suma vs uno por plan. Prototipo: https://claude.ai/artifact/39BFxLjVWvAhBKGpqxfbSY (el panel derecho ya está hecho; la ventana "imágenes de piel" era solo ejemplo).
prueba32: sin messagebox de "se generó"; chequeos corren al abrir en banner fijo (ámbar si hay observaciones); orden de campos y Posicionamiento 3D+capturas son tareas pedidas a mano (ya no saltan solas; PPF/DRR/Posic esperan el orden y las auto corren al confirmarlo); panel de detalle a la derecha con editor de orden embebido (`OrdenCamposPanel`); "Agregar" suma tareas No aplica. (El "editor de imágenes de piel" del prototipo era solo un ejemplo de ventana aparte: no es función pendiente; posicionamiento 3D y capturas extra ya existen.)
prueba33: DICOM borra los RI sobrantes del plan tras mover sin fallos (como el viejo; se avisa en la confirmación). Compila también en 15_6 y 18_2.
prueba34: **exportación DICOM desde ARIA** (DicomExport.Core integrado como fuentes en `Plugin/DicomExport/`, copiadas de `\\fisica0\...\1-En desarrollo\DicomExtract\DicomExport.Core`; DLLs en `Nuevo/lib/DicomExport`: EvilDICOM 3.0.8998.340 + Microsoft.Extensions 8.0 reemplazan EvilDICOM 2, Bcl.AsyncInterfaces 7 y DiagnosticSource 7; `Script.cs` resuelve DLLs desde la carpeta del plugin porque Eclipse no aplica bindingRedirect). `EtapaDicom`: si existe `DicomExport_config.ini` en la carpeta del programa (plantilla `Insumos/DicomExport_config.ini`; hay que poner `VMSFD_PATH` correcto y AE/IP de la PC registrados en el daemon y en DBDicom) exporta RP+RS+CT+serie RI (C-FIND por plan) a un temporal y mueve igual que antes; sin el ini usa `5 - Para Asignar` como hasta ahora. SIN PROBAR contra el daemon. CI de SRS: rama cerrada (no lleva CI).
prueba35: la exportación DICOM usa también `%LOCALAPPDATA%\DicomExtract\config.local.ini` por PC (AE_LOCAL/IP_LOCAL), como DicomExtract; el log de la exportación muestra qué AE/IP usa.
prueba36: el DicomExport_config.ini se busca junto a la DLL del plugin y, si no, en RutaPrograma (carpeta de datos \\ARIAMEVADB-SVR..., NO la del plugin; en prueba35 no se encontraba y caía al modo viejo). El log muestra la ruta del ini.
prueba37: corrimientos se cargan directo en RefToIso, sin pregunta previa.
prueba38: DICOM mueve sin preguntar; CI sin impresión (genera PDF y _CI.txt y cierra).
prueba39: avisos de las etapas (falta algo / errores) van al panel de detalle de la tarea (caja ámbar, la tarea se selecciona sola) vía Avisos.Mostrar; ya no hay MessageBox en esas etapas.
prueba40: DRR de los campos automática (Posic sigue guiada); DICOM avisa en el detalle la ruta donde busca DicomExport_config.ini si no lo encuentra (en la captura del usuario caía al modo viejo).
prueba41: tarea nueva 'Capturas extra' separada de 'Posicionamiento 3D' (a pedido, falla con aviso si no hay capturas); aviso 'equipo no está en la tabla' en el detalle; tests de modos de Flujo en Core.Tests. El código viejo crearInforme/crearInformeSuma NO se tocó: lo usa el programa en uso clínico (crearInforme.Curso, EstructurasDVHInforme); el plugin nuevo no lo compila. Borrarlo recién cuando el programa viejo se retire.
prueba42: Estilo.cs (aspecto común: botones/campos/colores en código) aplicado a todas las ventanas; franja del flujo (chips hechas/en curso/pendientes) y posición a la derecha de la principal en las ventanas secundarias (Estilo.Preparar). Probado solo con un arnés mínimo (plantillas y franja cargan); falta verlo en Eclipse. Propuesta visual: artefacto 'Armado de carpeta · Ventanas secundarias'. Falta: pasar a este formato los diálogos de pregunta (MessageBox) si el usuario lo decide, y ajustar tablas/combos (DataGrid de CI y ComboBox siguen con aspecto por defecto).
prueba43: Dialogos.cs (Informar/Preguntar/Elegir con el aspecto común; ya no queda ningún MessageBox en el plugin) y Plantillas.cs (ComboBox, CheckBox, ListBox, DataGrid, TabControl con XamlReader.Parse en runtime, sin BAML). Probado solo con arnés mínimo fuera de Eclipse (carga y abre sin error); falta verlo en Eclipse. Sliders de Posicionamiento siguen con el aspecto por defecto.

## TAREAS PARA EL PRÓXIMO CHAT (2026-12-17)
Estado: rama local `master`, NO `main` (push: `git push origin master`, solo si el usuario lo pide). Build vigente `Nuevo/Plugin/bin/prueba57` (53: envio Exactrac/Luna; 54-56: chequeos portados; 57: CI de electrones, ver sección G; todo sin probar) (solo 13_6; 15_6/18_2 sin recompilar desde prueba34). prueba43-48 probadas en Eclipse 13.6 (sección A); prueba49-52 SIN PROBAR en Eclipse (sección A2). Siguiente carpeta de build: prueba58. Compilado el 2026-12-22 sin errores en 13_6, 15_6 y 18_2 (build.ps1, Debug) hasta prueba56; Core.Tests OK.

### A. HECHO (2026-12-18): prueba43 a prueba48 probadas en Eclipse 13.6 por el usuario, incluida suma real. Sin pendientes de prueba en 13.6.
Cambios desde prueba43 (commits dd5b4c5, 5b1a924, 5ac3b8a; build vigente `Nuevo/Plugin/bin/prueba48`, solo 13_6):
- Chequeos con observaciones: check obligatorio "Evalué las observaciones" antes de aceptar el flujo.
- Lista ordenada por secuencia: automáticas libres, Orden de campos, PPF/DRR (dependen del orden), obligatorias a mano, opcionales, no aplica. Tras cada tarea las automáticas siguen solas y el foco pasa a la próxima tarea obligatoria.
- Capturas extra y Posicionamiento 3D arrancan deshabilitadas (Agregar); Posicionamiento es obligatorio solo en electrones o Static3D de mama (PTV_WB_Eval / PTV_CW_Eval).
- DICOM DicomRT: solo RP + RI (DRR de campos de setup, filtrados por RTImageLabel en el C-FIND; fallback a la serie entera); sin CT/RD/RS. Exportación ARIA sin ventana: log y barra en el panel de detalle.
- Informe: sagital/coronal recortadas al ancho del body y a igual altura (ancho repartido por proporción).
- PPF: ángulos enteros solo desde el plugin (`crearPPF.RedondearAngulos`, apagado por defecto: crearPPF.cs lo comparte el programa en uso clínico).
- Posicionamiento 3D: sin sliders; mouse (izq girar, der/rueda zoom), media resolución al arrastrar, muestra ms del último dibujo. Velo sobre la ventana principal mientras hay una secundaria abierta.

### A2. HECHO (2026-12-21): prueba49 a prueba52. Usuario: estructuras DVH OK (agrega a mano si hace falta); PresetsIsodosis.txt ya copiado a la red (pisado 2026-12-21); SIN PROBAR solo el tipo de tratamiento del informe (prueba51-52) y redaccion TBI.
- prueba49: estructuras del DVH tildadas por defecto según regla (`Core/EstructurasInforme.cs`, con tests). NO: empieza con "z" o contiene opti, ring, !, and, sub, couch, acc, mip, avg. SÍ (si no cae en NO): contiene gtv/ctv/itv/prv/ptv o tipo DICOM ORGAN. Riesgo conocido: "and"/"sub"/"acc"/"ring" por subcadena excluyen nombres como Mandibula, Glandula, Spring; si molesta, pasar a palabra completa.
- prueba50: `Insumos/PresetsIsodosis.txt` con RC y SBRT (120/100/80/50/25, se elige solo en técnicas RC/SBRT; el nombre "RC y SBRT" debe quedar exacto), Cabeza y Cuello, Canal Anal, Pelvis+Retro. Los presets nuevos se agregan solo en el .txt. OJO: el programa lee `PresetsIsodosis.txt` de la carpeta de red `\\ARIAMEVADB-SVR\va_data$\Calculo Independiente`, donde ya existe uno de OTRO formato (programa viejo: clave contenida en el ID del plan, máx. 8 niveles, hoy solo ejemplos comentados). NO se sobrescribió; el usuario decide si copia el nuevo.
- prueba51-52: tipo de tratamiento del informe = lista desplegable no editable (`InformeFormato.Tipos`): 3DC, IMRT, VMAT, electrones, SRS, SBRT, IGRT, TBI. Textos de SRS/SBRT/IGRT tomados de `DatosPlanSuma.cs` del programa original; TBI nuevo ("de irradiación corporal total (TBI)", redacción mía, confirmar). Preselección: RC (haz SRS o VMAT) -> SRS; SBRT (haz SRS o VMAT) -> SBRT; IGRT -> IGRT; TBI -> TBI; VMAT -> VMAT; electrones; resto 3DC.

### B. Pendientes de formato: ninguno. (Opcional: ajustar opacidad del velo en `VentanaPrincipal.velo` si el usuario lo pide.)

### C. Funciones pendientes (pedir datos al usuario)
- Informe: presets por etapas YA estan en PresetsIsodosis.txt; reducir tiempo (`SUPER` 2→1) si hace falta.
- DICOM: exportación ARIA contra el daemon CONFIRMADA OK (2026-12-21); Quilmes fuera.
- Sitramed helper (plugin deja pedido en carpeta cola; helper Meva.Rt lo sube; Playwright requiere .NET 6+).
- prueba53 (SIN PROBAR): envio a Exactrac (CT+RS+RP, auto en RC/SBRT Eq4) y Luna (RS+RP, guiada) por C-MOVE del daemon directo a los destinos PROXY / LUNA3D (hay que registrarlos en el daemon; AE_EXACTRAC / AE_LUNA en DicomExport_config.ini). Codigo: Plugin/EtapaEnvioDicom.cs, DicomExporter.Enviar. Si el nodo rechaza al daemon como origen: plan B = C-STORE propio desde el plugin.
- DESCARTADA: tabla OAR 6X-SRS (SRS no hace CI). TSET (flujo MATLAB, segunda fase). Viamonte quitado; IGRT a mano definitivo.
- Chequeos: comunes con Proyecto Chequeos YA portados (2026-12-21, prueba54, SIN PROBAR en Eclipse): isoEnArcos (VMAT, solo si el arco cruza al lado del iso), camposQueRequierenLateralizar (fijos, >5cm), isoCercaDeOrigen sin referencia = no aplica, doseRate por Equipos.csv (corrige bug 320/240), camilla por Equipos.csv + BrainLAB/ICT Eq4, X VMAT 16cm, merge criterio Proyecto, UMporSubField 2 dec, campos de setup (existencia, DRR, ant/lat, lateral del lado del iso) activos en plan y suma. Chequeos.cs es compartido con el programa viejo (cambia al recompilarlo). Dudas: setup lateral a 180 en Eq3/Eq4 con iso a la derecha (tal cual Proyecto); tieneCamposSetUp puede avisar siempre si los DRR de setup se crean despues. prueba55 (SIN PROBAR): + tablaTolerancia (misma en todos los campos; T_Elec/T_TBI/T_IGRT con SRS; fotones acepta T1/T_IGRT/T_CamEspecial porque la tecnica exacta no se conoce en Chequeos.cs; el usuario lo acepta asi, como barrera intermedia), normalizacionDelPlan 95-105, calculoCada1gradoTBI (TBI = ID con TBI o mordazas 40x40; prueba56), bolusLinkeado, masDe400Cortes (solo Eq4/Exactrac), referenciaPrimaria (existe y nombre no repetido en planes TreatmentApproved). No portados (a pedido): dosis vs prescripcion, iso redondeado, matriz/body, colimador, SSD, etc.; los de ARIA/archivos/DICOM quedan en Proyecto Chequeos.

### D. Después de que TODO funcione en 13.6
- Recompilar y probar en 15_6 y 18_2 (`build.ps1`; SJ → 18.2, Viamonte 15.6).
- Fase 6 (automatizaciones) y 7 (validación y puesta en marcha con set de referencia).
- Borrar `crearInforme`/`crearInformeSuma` viejos SOLO cuando se retire el programa viejo (lo usa en clínica; el plugin nuevo no lo compila).

### E. Seguridad
- PENDIENTE (el usuario lo deja para despues, 2026-12-21): rotar el client secret de Google OAuth sin romper el programa viejo. Plan: en Google Cloud agregar un secret NUEVO (el viejo sigue valido), reemplazar `credentials.json` en `\\ariamevadb-svr\va_data$\Calculo Independiente\` (y la de `Calculo Independiente Quilmes\` si usa el mismo cliente; guardar copia del viejo), probar una subida real (corrimientos a RefToIso) con el programa viejo, esperar unos dias, DESHABILITAR (no borrar) el viejo y borrarlo mas adelante. `token.json` no se invalida (atado al client ID). Sin recompilar nada: el programa lee el json de la red en cada subida. Antes de deshabilitar: buscar otras copias de `credentials.json`. Ademas: `credentials.json` esta en el historial de git (commits 3e506b5, 884faa3; remoto GitHub, falta ver si es publico: si lo es, urgente) y `token.json` esta en un share legible por todos (restringir permisos). No reescribir la historia sin pedido expreso. Endurecer credenciales. No commitear datos de pacientes ni `mapping_ids.csv`; no pegar CSV con HC/apellidos en chats.

### F. Notas de entorno
- Build: desde `Nuevo/`: `dotnet build Plugin/Plugin.csproj -c Release -p:Platform=x64 -p:EclipseVersion=13_6 -o Plugin/bin/pruebaN` (siguiente: **prueba53**, carpeta nueva siempre; copiar también `Insumos/PresetsIsodosis.txt` a la carpeta de build). Tests: `dotnet run --project Core.Tests` (esperado: CI 601 campos, 0 distintos; "OK").
- Arnés WPF fuera de Eclipse: compilar con Windows `powershell.exe -STA` y `Add-Type -ReferencedAssemblies PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Core,System.Xml` (el scratchpad anterior ya no existe).
- Artefacto de diseño: https://claude.ai/artifact/6nDtKD58HVctkDNKBAqtaB (privado).
- Commits con `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.

### G. prueba57 (2026-12-21, SIN PROBAR en Eclipse): CI de electrones propio
- `Core/CIElectrones.cs` (port del bloque de electrones de `UMindep_PPF_Patmove_v11.m`, F. Lisa) + `Core/CIElectronesDatos.txt` (export de `data_electrones2023.mat` con MATLAB R2020a; solo Varian_Trilogy + tabla de oblicuidad). Test `Core.Tests/CiElectrones.cs` contra MATLAB (8 casos, tol 0.2 %); referencia generada con una copia del .m.
- `Plugin/EtapaCIElectrones.cs`: tarea CI guiada en electrones para Equipo 3, Equipo 4 y Medrano (Eq3/Medrano usan datos del Eq4, leyenda roja en ventana y PDF; cargar sus tablas despues). Otros equipos siguen Manual (MATLAB).
- ESAPI no expone el contorno del bloque (Block no tiene Outline en 13.6/15.6/18.2): se exporta SOLO el RP desde ARIA (`ExportarAria.Exportar(..., soloRP: true)`), se lee `BlockSequence` (300A00F4/F8/0106) y se borra el temporal. Requiere DicomExport_config.ini.
- WED, SSD y dosis salen del punto de referencia (`FieldReferencePoint`); densidad = estimacion por HU del CT en el punto (curva aproximada, editable); theta (oblicuidad) = 0 por defecto, editable.
- Diferencias con el .m: interpolacion del COF entre SSD 100 y 110 corregida (el .m pondera al reves); aplicador A06 sin datos (el .m tampoco: PDD y coeficientes vacios en Trilogy); Eq1 sin mapeo.
- Pendiente: probar en Eclipse (lectura de BlockData, EffectiveDepth en electrones, signo/rotacion del punto), calcular theta desde el BODY, cargar tablas de Eq3 y Medrano.
- Datos para un equipo/energía nuevo de electrones: `Insumos/CI_Electrones_Datos_Nuevo_Haz.txt` (formato de `CIElectronesDatos.txt`, tablas y lista de verificación). Hoy Eq3, Eq4 y Medrano usan `Varian_Trilogy`; en el .mat original hay también `Varian_2100CMLC` (6/9/12/16/20 MeV) y `Varian_21EX`, importables con el mismo script de MATLAB si el usuario lo pide (MATLAB R2020a: `C:\Program Files\Polyspace\R2020a\bin\matlab.exe -batch`).

### H. Fase 6-7 (2026-12-22)
- Fase 6: hechas exportación DICOM, imágenes del informe, envío Exactrac/Luna (sin probar), CI electrones (sin probar). Pendiente: Sitramed (necesita saber si el proveedor tiene API y captura del formulario), impresión del report de Eclipse (queda manual).
- Fase 7: 7.1 hecha en lo posible sin Eclipse (tests + compila 13_6/15_6/18_2). Falta: probar en Eclipse 13.6 lo sin probar (prueba51-57), uso en paralelo con el programa actual durante unas semanas, habilitar 15.6 y 18.2, retirar el programa actual.
- prueba58 (SIN PROBAR): Exactrac tambien para Equipo1, como tarea opcional (limite 400 cortes tambien en Eq1; fila sin "Agregar" en equipos sin Exactrac; Luna solo Equipo3) (destino BRAINLAB_PROXY 10.0.0.207:104, registrar en el daemon; AE_EXACTRAC_EQ1 en DicomExport_config.ini). Siguiente build: prueba59.
- prueba59 (SIN PROBAR en Eclipse): envio Exactrac/Luna ya no da OK falso, lee la respuesta final del C-MOVE (probado contra daemon falso). Luna rechaza al daemon: falta agregar AE VMSDBD1 como cliente en Luna3D (hoy solo VMSFSD), ver Insumos/Error_luna.txt. Siguiente build: prueba60.
- prueba60 (SIN PROBAR): Luna tildado corre automatico. Siguiente build: prueba61.
- PENDIENTE: envio a Luna no funciona hasta agregar AE VMSDBD1 como cliente en Luna3D (la app avisa error, ver Insumos/Error_luna.txt). Se probo enviar directo como VMSFSD y se descarto: no se pudo verificar. Build vigente prueba60; siguiente prueba62.

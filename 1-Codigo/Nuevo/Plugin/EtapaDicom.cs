using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using CalcIndep.Core;
using EvilDICOM.Core;
using VMS.TPS.Common.Model.API;
using LegacyEquipo = CalcIndep_Carpeta.Equipo;

namespace CalcIndep.Plugin
{
    // DICOM de equipos DicomRT: busca en "5 - Para Asignar" el RP que coincide con el plan (ID, campos y UM) y mueve
    // RP + DRR de setup (RI) a "1 - Inicios\<APELLIDO, Nombre ID>\" (RP como <plan>.dcm; los RI en DRRs\<UID>.dcm; carpeta BACKUP). No lleva CT, RD ni RS.
    // Reemplaza las 3 variantes de dcm.cs (equipo / Eq3 / Quilmes; Quilmes queda fuera del alcance).
    // Borra los RI sobrantes del plan tras mover sin fallos (como el programa viejo). Plan de una suma: subcarpeta por plan (enSuma).
    public static class EtapaDicom
    {
        class Rp { public string Path, Uid, For, Plan, Id; public Dictionary<string, int> Campos = new Dictionary<string, int>(); public List<string> Setup = new List<string>(); }

        public static bool Ejecutar(Patient paciente, PlanSetup plan, Window owner, bool enSuma = false)
        {
            var eq = Equipos.Buscar(plan.Beams.First().TreatmentUnit.Id);
            var legacy = LegacyEquipo.seleccionarEquipo(plan);
            if (eq == null || !eq.DicomRT || legacy == null || !legacy.EsDicomRT) { Avisos.Mostrar(owner, "Este equipo no opera por DICOM RT.", "DICOM"); return false; }
            // con DicomExport_config.ini se exporta desde ARIA a una carpeta temporal (una subcarpeta por tipo); si no, se usa "5 - Para Asignar"
            bool exportado = ExportarAria.Disponible;
            if (!exportado) Avisos.Mostrar(owner, "Exportación desde ARIA desactivada: no existe DicomExport_config.ini en\n" + ExportarAria.IniPath + "\nSe busca el DICOM ya exportado en \"5 - Para Asignar\".", "DICOM");
            string origen = exportado ? ExportarAria.Exportar(paciente, plan, owner) : legacy.PathDICOMParaAsignar();
            if (origen == null) return false;
            if (!Directory.Exists(origen)) { Avisos.Mostrar(owner, "No se accede a la carpeta de origen:\n" + origen, "DICOM"); return false; }
            Func<string, string> tipo = a => exportado ? Path.GetFileName(Path.GetDirectoryName(a)) : Path.GetFileName(a).Substring(0, Math.Min(2, Path.GetFileName(a).Length));

            try
            {
                Func<string, bool> es = f => CalcIndep_Carpeta.IO.ArchivoEsDePaciente(f, paciente.Id);
                var archivos = exportado ? Directory.GetFiles(origen, "*.dcm", SearchOption.AllDirectories).ToList() : Directory.GetFiles(origen, "*.dcm").Where(es).ToList();
                var rp = archivos.Where(f => tipo(f) == "RP").Select(LeerRp).FirstOrDefault(r => r != null && Coincide(r, paciente, plan));
                if (rp == null) { Avisos.Mostrar(owner, "No se encontró en\n" + origen + "\nun RP que coincida con el plan " + plan.Id + " (ID, campos y UM).", "DICOM"); return false; }

                var mover = new List<Tuple<string, string>>(); // origen, nombre en DRRs
                var ri = archivos.Where(f => tipo(f) == "RI").Select(f => new { f, o = DICOMObject.Read(f) }).Where(x => Texto(x.o, "00081155") == rp.Uid).ToList();
                var drr = ri.Where(x => rp.Setup.Contains(Texto(x.o, "30020002").Replace("-DRR", "")) && Texto(x.o, "30020002").EndsWith("-DRR")).ToList();
                foreach (var x in drr) mover.Add(Tuple.Create(x.f, "RI." + Texto(x.o, "00080018")));
                // DicomRT: solo RP + RI (DRR); no se mueven CT, RD ni RS

                string reingreso = plan.Course.Id.Length > 1 ? plan.Course.Id[1].ToString() : paciente.Id.Last().ToString();
                string idCorr = paciente.Id;
                if (reingreso != paciente.Id.Last().ToString())
                {
                    Avisos.Mostrar(owner, "El dígito de reingreso del curso (" + reingreso + ") difiere del de la HC en Eclipse. Se usa el del curso para la carpeta.", "DICOM");
                    idCorr = paciente.Id.Substring(0, paciente.Id.Length - 1) + reingreso;
                }
                string destino = Path.Combine(legacy.PathDICOMInicios(), paciente.LastName.ToUpper() + ", " + paciente.FirstName + " " + idCorr);
                if (enSuma) destino = Path.Combine(destino, plan.Id); // suma de planes: una subcarpeta por plan
                var sobrantes = exportado ? new List<string>() : ri.Except(drr).Select(x => x.f).ToList(); // RI del plan que no son DRR de setup: se borran (como el programa anterior); en modo exportación el temporal se descarta entero

                Directory.CreateDirectory(Path.Combine(destino, "BACKUP"));
                string dDrr = Path.Combine(destino, "DRRs"); Directory.CreateDirectory(dDrr);
                var fallos = new StringBuilder();
                int ok = 0;
                Action<string, string> mueve = (de, a) =>
                {
                    if (File.Exists(a)) { fallos.AppendLine("Ya existe en destino: " + a); return; }
                    File.Move(de, a); ok++;
                };
                if (eq.Id == "Equipo 2 6EX") QuitarSetup(rp.Path); // el RP del Equipo 2 va solo con campos de tratamiento (sin Set Up ni placas portales)
                mueve(rp.Path, Path.Combine(destino, plan.Id + ".dcm"));
                foreach (var m in mover) mueve(m.Item1, Path.Combine(dDrr, m.Item2 + ".dcm"));
                if (fallos.Length == 0) foreach (var x in sobrantes) File.Delete(x);
                if (fallos.Length > 0) Avisos.Mostrar(owner, "Se movieron " + ok + " archivos. No se movieron:\n" + fallos, "DICOM"); return fallos.Length == 0;
            }
            catch (Exception ex) { Avisos.Mostrar(owner, "Error al mover DICOM:\n" + ex, "DICOM"); return false; }
            finally { if (exportado) try { Directory.Delete(origen, true); } catch { } }
        }

        static string Texto(DICOMObject o, string tag) { var e = o.FindFirst(tag); return e == null || e.DData == null ? "" : e.DData.ToString(); }

        static Rp LeerRp(string path)
        {
            try
            {
                var o = DICOMObject.Read(path);
                var rp = new Rp { Path = path, Id = Texto(o, "00100020"), Plan = Texto(o, "300A0002"), For = Texto(o, "00200052"), Uid = Texto(o, "00080018") };
                var beams = o.FindFirst("300A00B0").DData_;
                var refs = o.FindFirst("300C0004").DData_;
                foreach (var b in beams)
                {
                    var bo = (DICOMObject)b;
                    string id = (string)bo.FindFirst("300A00C2").DData;
                    string tipoCampo = (string)bo.FindFirst("300A00CE").DData;
                    bool setup = tipoCampo == "SETUP" || tipoCampo == "TRMT_PORTFILM";
                    if (setup) { rp.Setup.Add(id); continue; }
                    int num = (int)bo.FindFirst("300A00C0").DData;
                    foreach (var r in refs)
                    {
                        var ro = (DICOMObject)r;
                        if ((int)ro.FindFirst("300C0006").DData != num) continue;
                        var um = ro.FindFirst("300A0086");
                        rp.Campos[id] = um == null ? -1000 : Convert.ToInt32(Math.Round((double)um.DData));
                        break;
                    }
                }
                return rp;
            }
            catch { return null; }
        }

        // edita el RP exportado: saca los campos SETUP y TRMT_PORTFILM (BeamSequence y su referencia en el FractionGroup) y corrige NumberOfBeams
        static void QuitarSetup(string path)
        {
            var o = DICOMObject.Read(path);
            var beams = (EvilDICOM.Core.Element.Sequence)o.FindFirst("300A00B0");
            Func<DICOMObject, bool> noTrat = b => { var t = (string)b.FindFirst("300A00CE").DData; return t == "SETUP" || t == "TRMT_PORTFILM"; };
            var nums = beams.Items.Where(noTrat).Select(b => (int)b.FindFirst("300A00C0").DData).ToList();
            if (nums.Count == 0) return;
            beams.Items.RemoveAll(b => noTrat(b));
            var fg = ((EvilDICOM.Core.Element.Sequence)o.FindFirst("300A0070")).Items[0];
            var refs = (EvilDICOM.Core.Element.Sequence)fg.FindFirst("300C0004");
            refs.Items.RemoveAll(r => nums.Contains((int)r.FindFirst("300C0006").DData));
            ((EvilDICOM.Core.Element.IntegerString)fg.FindFirst("300A0080")).DData = beams.Items.Count;
            o.Write(path, EvilDICOM.Core.IO.Writing.DICOMIOSettings.DefaultExplicit());
        }

        static bool Coincide(Rp rp, Patient paciente, PlanSetup plan)
        {
            var campos = plan.Beams.Where(b => !b.IsSetupField).ToList();
            if (rp.Id != paciente.Id || rp.Plan != plan.Id || rp.Campos.Count != campos.Count) return false;
            return campos.All(c => rp.Campos.ContainsKey(c.Id) && rp.Campos[c.Id] == Convert.ToInt32(Math.Round(c.Meterset.Value)));
        }
    }
}

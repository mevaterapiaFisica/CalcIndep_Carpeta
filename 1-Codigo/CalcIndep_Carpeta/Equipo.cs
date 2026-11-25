using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using VMS.TPS.Common.Model.API;

namespace CalcIndep_Carpeta
{
    public class Equipo
    {
        public static string pathEquipos = @"\\ARIAMEVADB-SVR\va_data$\Calculo Independiente\Equipos.csv";

        public string Nombre { get; set; }
        public string SN { get; set; }
        public string DicomID { get; set; }
        public string Centro { get; set; }
        public string PrefijoSitra { get; set; }
        public string PathPacientes { get; set; }
        public string PathDRRs { get; set; }
        public bool EsNormaIEC { get; set; }
        public bool EsDicomRT { get; set; }
        public string PathDICOM { get; set; }

        public List<string> Energias { get; set; }

        public string Camilla {get;set;}
        public string HojaRefToIso {get;set;}
        public bool DeltaCouch { get; set; }
        public bool Imagenes {get;set;}
        public string Detector { get; set; }
        public double DoseRate { get; set; }




        public override string ToString()
        {
            return Nombre + "," + SN +"," + DicomID + "," + Centro + "," + PrefijoSitra + "," + PathPacientes + "," + PathDRRs + "," + EsNormaIEC.ToString() + "," + EsDicomRT.ToString() + "," + PathDICOM + "," + String.Join("-", this.Energias) + 
                "," + Camilla + "," + HojaRefToIso + "," + DeltaCouch.ToString() + "," + Imagenes.ToString();
        }

        public Equipo(string linea)
        {
            string[] aux = linea.Split(',');
            Nombre = aux[0];
            SN = aux[1];
            DicomID = aux[2];
            Centro = aux[3];
            PrefijoSitra = aux[4];
            PathPacientes = aux[5];
            PathDRRs = aux[6];
            EsNormaIEC = aux[7].ToLower() == "true";
            EsDicomRT = aux[8].ToLower() == "true";
            PathDICOM = aux[9];
            string[] aux_Energias = aux[10].Split('-');
            Energias = new List<string>();
            foreach (string s in aux_Energias)
            {
                Energias.Add(s);
            }
            Camilla = aux[11];
            HojaRefToIso = aux[12];
            DeltaCouch = aux[13].ToLower() == "true";
            Imagenes = aux[14].ToLower() == "true";
            Detector = aux[15];
            DoseRate = double.Parse(aux[16], System.Globalization.CultureInfo.InvariantCulture);
        }

        private static List<Equipo> _cache;

        public static List<Equipo> LeerArchivo()
        {
            List<Equipo> list = new List<Equipo>();
            string[] archivo = File.ReadAllLines(pathEquipos);
            foreach (string linea in archivo.Skip(1))
            {
                list.Add(new Equipo(linea));
            }
            return list;
        }

        public static void EscribirArchivo(List<Equipo> equipos)
        {
            List<string> salida = new List<string>();
            salida.Add("Nombre,SN,DicomID,Centro,PrefijoSitra,PathPaciente,PathDRRs,EsNormaIEC,EsDicomRT,PathDICOM,Energias;Camilla;Hoja RefToIso;DeltaCouch;Imagenes");
            foreach (Equipo equipo in equipos)
            {
                salida.Add(equipo.ToString());
            }
            File.WriteAllLines(pathEquipos, salida.ToArray());
            _cache = null;
        }

        public static Equipo seleccionarEquipo(string DicomRT)
        {
            if (_cache == null)
            {
                _cache = LeerArchivo();
            }
            Equipo equipo = _cache.FirstOrDefault(s => s.DicomID == DicomRT);
            if (equipo == null)
            {
                throw new InvalidOperationException("No se encontró el equipo con DicomID '" + DicomRT + "' en " + pathEquipos);
            }
            return equipo;
        }

        public static Equipo seleccionarEquipo(PlanSetup plan)
        {
            return seleccionarEquipo(plan.Beams.First().TreatmentUnit.Id);
        }
        
        public string PathDICOMInicios()
        {
            return Path.Combine(this.PathDICOM, "1 - Inicios");
        }
        public string PathDICOMParaAsignar()
        {
            return Path.Combine(this.PathDICOM, "5 - Para Asignar");
        }
    }


}




using System;
using VMS.TPS.Common.Model.API;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CalcIndep_Carpeta
{
    public class Haz
    {
        public static string pathEnergias = @"\\ARIAMEVADB-SVR\va_data$\Calculo Independiente\Haces.csv";
        public string SN { get; set; }
        public string DicomID { get; set; }
        public string Etiqueta { get; set; }
        public double Dmax { get; set; }
        public double tr_MLC { get; set; }
        public double TPR_20_10 { get; set; }
        public double Dose { get; set; }
        public double Energia { get; set; }

        public Haz(string linea)
        {
            string[] aux = linea.Split(',');
            SN = aux[0];
            DicomID = aux[1];
            Etiqueta = aux[2];
            Dmax = double.Parse(aux[3], System.Globalization.CultureInfo.InvariantCulture);
            tr_MLC = double.Parse(aux[4], System.Globalization.CultureInfo.InvariantCulture);
            TPR_20_10 = double.Parse(aux[5], System.Globalization.CultureInfo.InvariantCulture);
            Dose = double.Parse(aux[6], System.Globalization.CultureInfo.InvariantCulture);
            Energia = double.Parse(aux[7], System.Globalization.CultureInfo.InvariantCulture);
        }
        public static List<Haz> LeerArchivo()
        {
            List<Haz> list = new List<Haz>();
            string[] archivo = File.ReadAllLines(pathEnergias);
            foreach (string linea in archivo.Skip(1))
            {
                list.Add(new Haz(linea));
            }
            return list;
        }

        public static Haz seleccionarHaz(Beam campo)
        {
            List<Haz> haces = LeerArchivo();
            if (haces.Any(h => h.DicomID == campo.TreatmentUnit.Id && h.Etiqueta == campo.EnergyModeDisplayName))
            {
                return haces.First(h => h.DicomID == campo.TreatmentUnit.Id && h.Etiqueta == campo.EnergyModeDisplayName);
            }
            return null;
                
        }
    }
}

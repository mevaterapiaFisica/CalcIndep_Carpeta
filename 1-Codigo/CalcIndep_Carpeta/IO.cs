using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.ComponentModel;
using System.Windows.Forms;
//using EvilDICOM.Network.Messaging;

namespace CalcIndep_Carpeta
{
    public static class IO
    {

        public static string crearCarpetaPaciente(string pacienteLastName, string pacienteFirstName, string pacienteId, string cursoId, string planId, string EquipoDicom)
        {
            string nombreMasID = pacienteLastName.ToUpper() + ", " + pacienteFirstName.ToUpper() + "-" + pacienteId;
            string pathDirectorio;
            Equipo equipo = Equipo.seleccionarEquipo(EquipoDicom);
            pathDirectorio = equipo.PathPacientes + @"\" + nombreMasID;

            if (!Directory.Exists(pathDirectorio))
            {
                Directory.CreateDirectory(pathDirectorio);
            }
            string aux = planId.Replace(':','_').Replace('\\','_').Replace('/','_') + " (" + cursoId + ")";
            if (!Directory.Exists(pathDirectorio + @"\" + aux))
            {
                Directory.CreateDirectory(pathDirectorio + @"\" + aux);
            }
            return pathDirectorio + @"\" + aux;
        }

        public static string crearCarpetaPacienteImagenes(string pacienteLastName, string pacienteFirstName, string pacienteId, string cursoId, string planId, string EquipoDicom)
        {
            string nombreMasID = pacienteLastName.ToUpper() + ", " + pacienteFirstName.ToUpper() + "-" + pacienteId;
            string pathDirectorio;
            Equipo equipo = Equipo.seleccionarEquipo(EquipoDicom);


            pathDirectorio = equipo.PathDRRs + @"\" + nombreMasID;

            if (!Directory.Exists(pathDirectorio))
            {
                Directory.CreateDirectory(pathDirectorio);
            }
            string aux = planId.Replace(':', '_').Replace('\\', '_').Replace('/', '_') + " (" + cursoId + ")";
            if (!Directory.Exists(pathDirectorio + @"\" + aux))
            {
                Directory.CreateDirectory(pathDirectorio + @"\" + aux);
            }
            return pathDirectorio + @"\" + aux;
        }

        public static string GetUniqueFilename(string path, string baseName, string extention = "txt", int maxAttempts = 128)
        {
            if (!File.Exists(string.Format("{0}{1}.{2}", path, baseName, extention)))
            {
                return string.Format("{0}{1}.{2}", path, baseName, extention);
            }
            else
            {
                for (int i = 1; i < maxAttempts; i++)
                {
                    if (!File.Exists(string.Format("{0}{1} ({2}).{3}", path, baseName, i, extention)))
                    {
                        return string.Format("{0}{1} ({2}).{3}", path, baseName, i, extention);
                    }
                }
            }
            return string.Format("{0}{1} - {2:yyyy-MM-dd_hh-mm-ss}.{3}", path, baseName, DateTime.Now, extention);
        }
        // Nombre de archivo que contiene el ID del paciente como token completo
        // (evita que el ID 123 matchee 1234 y se muevan/borren archivos de otro paciente).
        public static bool ArchivoEsDePaciente(string pathArchivo, string idPaciente)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(pathArchivo),
                "(?<![A-Za-z0-9])" + System.Text.RegularExpressions.Regex.Escape(idPaciente) + "(?![A-Za-z0-9])",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        public static void crearCarpeta(string nombre)
        {
            if (!Directory.Exists(nombre))
            {
                Directory.CreateDirectory(nombre);
            }
        }

        public static bool moverArchivo(string pathOrigen, string pathDestino)
        {
            if (!File.Exists(pathOrigen))
            {
                MessageBox.Show("No se encuentra el archivo dcm en origen");
                return false;
            }
            else if (File.Exists(pathDestino))
            {
                MessageBox.Show("El archivo dcm ya existe en destino");
                return false;
            }
            else
            {
                File.Move(pathOrigen, pathDestino);
                return true;
            }
        }	 
    }
}
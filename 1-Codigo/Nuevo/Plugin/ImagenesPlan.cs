using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using VMS.TPS.Common.Model.API;
using VMS.TPS.Common.Model.Types;

namespace CalcIndep.Plugin
{
    // Cortes axial / sagital / coronal por el centro del PTV con isodosis (107/100/95/80/50 % de la prescripción), PNG en memoria.
    // Supone imagen sin inclinación (ejes de la imagen = ejes DICOM). Dosis por GetDoseToPoint en grilla gruesa (PASO px).
    // ponytail: sin contornos en sagital/coronal; si se piden, GetContoursOnImagePlane solo sirve para axial.
    public static class ImagenesPlan
    {
        const int PASO = 6;
        static readonly double[] Niveles = { 1.07, 1.00, 0.95, 0.80, 0.50 };
        static readonly Color[] Colores = { Color.Red, Color.Orange, Color.Yellow, Color.LimeGreen, Color.DeepSkyBlue };

        // centro del PTV de mayor dosis/nombre "alto", si no el PTV más grande, si no el isocentro del primer campo
        public static VVector Centro(PlanSetup plan, out string origen)
        {
            var ptvs = plan.StructureSet.Structures.Where(s => s.DicomType == "PTV" && !s.IsEmpty).ToList();
            var alto = ptvs.FirstOrDefault(s => s.Id.IndexOf("high", StringComparison.OrdinalIgnoreCase) >= 0 || s.Id.IndexOf("alt", StringComparison.OrdinalIgnoreCase) >= 0)
                       ?? ptvs.OrderByDescending(s => s.Volume).FirstOrDefault();
            if (alto != null) { origen = alto.Id; return alto.CenterPoint; }
            origen = "isocentro";
            return plan.Beams.First(b => !b.IsSetupField).IsocenterPosition;
        }

        // [axial, sagital, coronal]
        public static List<byte[]> Generar(PlanSetup plan)
        {
            string o;
            var c = Centro(plan, out o);
            var img = plan.StructureSet.Image;
            var dosis = plan.Dose;
            double prescripta = plan.TotalPrescribedDose.Dose;
            var ptv = plan.StructureSet.Structures.FirstOrDefault(s => s.Id == o);

            // índices de voxel del centro
            int ci = (int)Math.Round((c.x - img.Origin.x) / img.XRes);
            int cj = (int)Math.Round((c.y - img.Origin.y) / img.YRes);
            int ck = (int)Math.Round((c.z - img.Origin.z) / img.ZRes);
            ci = Math.Max(0, Math.Min(img.XSize - 1, ci)); cj = Math.Max(0, Math.Min(img.YSize - 1, cj)); ck = Math.Max(0, Math.Min(img.ZSize - 1, ck));

            // axial: plano ck, (x,y). sagital: plano ci, (y,z). coronal: plano cj, (x,z)
            var axial = Plano(img, dosis, prescripta, img.XSize, img.YSize, (a, b) => Tuple.Create(a, b, ck), 1, 1, ptv, ck);
            var sagital = Plano(img, dosis, prescripta, img.YSize, img.ZSize, (a, b) => Tuple.Create(ci, a, b), 1, img.ZRes / img.YRes, null, -1);
            var coronal = Plano(img, dosis, prescripta, img.XSize, img.ZSize, (a, b) => Tuple.Create(a, cj, b), 1, img.ZRes / img.XRes, null, -1);
            return new List<byte[]> { axial, sagital, coronal };
        }

        // Dibuja un plano: (a,b) son los índices de voxel en ancho/alto de la imagen; mapa los convierte a (i,j,k).
        static byte[] Plano(VMS.TPS.Common.Model.API.Image img, Dose dosis, double prescripta, int na, int nb, Func<int, int, Tuple<int, int, int>> mapa,
            double escalaA, double escalaB, Structure ptv, int kAxial)
        {
            // CT del plano (HU) -> gris con ventana 400/40
            var hu = new double[na, nb];
            var buf = new int[img.XSize, img.YSize];
            int ultimoK = -1;
            for (int b = 0; b < nb; b++) // b afuera: el corte (k) cambia lo menos posible
                for (int a = 0; a < na; a++)
                {
                    var t = mapa(a, b);
                    if (t.Item3 != ultimoK) { img.GetVoxels(t.Item3, buf); ultimoK = t.Item3; }
                    hu[a, b] = img.VoxelToDisplayValue(buf[t.Item1, t.Item2]);
                }
            int w = na, h = (int)Math.Round(nb * escalaB);
            using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        // coronal/sagital: z crece hacia arriba -> invertir verticalmente
                        int b = kAxial >= 0 ? y : Math.Min(nb - 1, (int)((h - 1 - y) / escalaB));
                        int g = (int)Math.Max(0, Math.Min(255, (hu[x, b] - (40 - 200)) / 400.0 * 255));
                        bmp.SetPixel(x, y, Color.FromArgb(g, g, g));
                    }
                // dosis en grilla gruesa
                for (int y = 0; y < h; y += PASO)
                    for (int x = 0; x < w; x += PASO)
                    {
                        int b = kAxial >= 0 ? y : Math.Min(nb - 1, (int)((h - 1 - y) / escalaB));
                        b = Math.Min(nb - 1, b);
                        var t = mapa(x, b);
                        var p = new VVector(img.Origin.x + t.Item1 * img.XRes, img.Origin.y + t.Item2 * img.YRes, img.Origin.z + t.Item3 * img.ZRes);
                        var d = dosis.GetDoseToPoint(p);
                        if (double.IsNaN(d.Dose)) continue;
                        double rel = d.Unit == DoseValue.DoseUnit.Percent ? d.Dose / 100 : d.Dose / prescripta;
                        for (int n = 0; n < Niveles.Length; n++)
                            if (rel >= Niveles[n])
                            {
                                // marca translúcida del nivel más alto alcanzado
                                for (int dy = 0; dy < PASO && y + dy < h; dy++)
                                    for (int dx = 0; dx < PASO && x + dx < w; dx++)
                                    {
                                        var g0 = bmp.GetPixel(x + dx, y + dy);
                                        var cc = Colores[n];
                                        bmp.SetPixel(x + dx, y + dy, Color.FromArgb((g0.R + cc.R * 2) / 3, (g0.G + cc.G * 2) / 3, (g0.B + cc.B * 2) / 3));
                                    }
                                break;
                            }
                    }
                // contorno del PTV (solo axial)
                if (ptv != null && kAxial >= 0)
                    using (var gr = Graphics.FromImage(bmp))
                    using (var pen = new Pen(Color.Magenta, 2))
                        foreach (var cont in ptv.GetContoursOnImagePlane(kAxial))
                        {
                            var pts = cont.Select(v => new PointF((float)((v.x - img.Origin.x) / img.XRes), (float)((v.y - img.Origin.y) / img.YRes))).ToArray();
                            if (pts.Length > 2) gr.DrawPolygon(pen, pts);
                        }
                using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
            }
        }
    }
}

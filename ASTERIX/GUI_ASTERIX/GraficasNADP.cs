using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace GUI_ASTERIX
{
    internal static class GraficasNADP
    {
        public static string GenerarDesdeCsv(string rutaCsv)
        {
            if (!File.Exists(rutaCsv))
                throw new FileNotFoundException("No se encuentra el CSV NADP.", rutaCsv);

            string[] lineas = File.ReadAllLines(rutaCsv);
            if (lineas.Length < 2)
                throw new Exception("El CSV no contiene resultados.");

            string[] cabeceras = lineas[0]
                .TrimStart('\uFEFF')
                .Split(';')
                .Select(Limpiar)
                .ToArray();

            int colNadp = Array.IndexOf(cabeceras, "NADP");
            int colDif = Array.IndexOf(cabeceras, "Diferencia IAS kt");
            int col800 = Array.IndexOf(cabeceras, "IAS800 kt");
            int col3000 = Array.IndexOf(cabeceras, "IAS3000 kt");

            if (colNadp < 0 || colDif < 0 || col800 < 0 || col3000 < 0)
                throw new Exception("Faltan columnas NADP/IAS en el CSV.");

            int nadp1 = 0;
            int nadp2 = 0;
            List<double> diferencias = new();
            List<double> velocidades800 = new();
            List<double> velocidades3000 = new();
            CultureInfo cultura = CultureInfo.GetCultureInfo("es-ES");

            foreach (string linea in lineas.Skip(1))
            {
                if (string.IsNullOrWhiteSpace(linea))
                    continue;

                string[] columnas = linea.Split(';');
                int ultimaColumna = Math.Max(Math.Max(colNadp, colDif), Math.Max(col800, col3000));
                if (columnas.Length <= ultimaColumna)
                    continue;

                string tipo = Limpiar(columnas[colNadp]);
                if (tipo != "NADP 1" && tipo != "NADP 2")
                    continue;

                bool tieneDif = double.TryParse(Limpiar(columnas[colDif]),
                    NumberStyles.Float, cultura, out double diferencia);
                bool tiene800 = double.TryParse(Limpiar(columnas[col800]),
                    NumberStyles.Float, cultura, out double ias800);
                bool tiene3000 = double.TryParse(Limpiar(columnas[col3000]),
                    NumberStyles.Float, cultura, out double ias3000);

                // Las tres magnitudes deben corresponder al mismo vuelo.
                if (!tieneDif || !tiene800 || !tiene3000)
                    continue;

                if (tipo == "NADP 1") nadp1++;
                else nadp2++;

                diferencias.Add(diferencia);
                velocidades800.Add(ias800);
                velocidades3000.Add(ias3000);
            }

            if (diferencias.Count == 0)
                throw new Exception("No hay vuelos NADP clasificados con IAS valida.");

            string carpeta = Path.GetDirectoryName(Path.GetFullPath(rutaCsv))!;
            string nombre = Path.GetFileNameWithoutExtension(rutaCsv);
            string archivoBarras = Path.Combine(carpeta, nombre + "_clasificacion.png");
            string archivoHistograma = Path.Combine(carpeta, nombre + "_histograma_IAS.png");
            string archivoCajas = Path.Combine(carpeta, nombre + "_IAS_800_3000.png");


            // FIGURA 1: Porcentaje de aeronaves clasificadas.
            int totalClasificados = nadp1 + nadp2;
            double porcentajeNadp1 = 100.0 * nadp1 / totalClasificados;
            double porcentajeNadp2 = 100.0 * nadp2 / totalClasificados;

            ScottPlot.Plot grafica1 = new();

            var barrasNadp = grafica1.Add.Bars(new ScottPlot.Bar[]
            {
                new()
                {
                    Position = 1,
                    Value = porcentajeNadp1,
                    Label = porcentajeNadp1.ToString("F2", cultura) + " %"
                },
                new()
                {
                    Position = 2,
                    Value = porcentajeNadp2,
                    Label = porcentajeNadp2.ToString("F2", cultura) + " %"
                }
            });

            barrasNadp.ValueLabelStyle.Bold = true;
            barrasNadp.ValueLabelStyle.FontSize = 18;

            grafica1.Axes.Bottom.SetTicks(
                new double[] { 1, 2 },
                new string[] { "NADP 1", "NADP 2" });

            grafica1.Title("Clasificación NADP - RWY 24L");
            grafica1.YLabel("Porcentaje de aeronaves (%)");
            grafica1.Axes.SetLimitsY(0, 100);
            grafica1.SavePng(archivoBarras, 1000, 600);


            // FIGURA 2: distribucion de diferencias IAS.
            ScottPlot.Plot grafica2 = new();
            var histograma = ScottPlot.Statistics.Histogram.WithBinCount(
                15, diferencias.ToArray());
            var barras = grafica2.Add.Bars(histograma.Bins, histograma.Counts);
            foreach (var barra in barras.Bars)
                barra.Size = histograma.FirstBinSize * 0.9;
            grafica2.Add.VerticalLine(25);
            grafica2.Title("Diferencia IAS entre 800 y 3000 ft");
            grafica2.XLabel("Diferencia IAS (kt)");
            grafica2.YLabel("Número de aeronaves");
            grafica2.Axes.Margins(bottom: 0);
            grafica2.SavePng(archivoHistograma, 1000, 600);

            // FIGURA 3: distribucion de IAS en los dos niveles.
            ScottPlot.Plot grafica3 = new();
            grafica3.Add.Box(CrearCaja(velocidades800, 1));
            grafica3.Add.Box(CrearCaja(velocidades3000, 2));
            grafica3.Axes.Bottom.SetTicks(
                new double[] { 1, 2 },
                new string[] { "800 ft", "3000 ft" });
            grafica3.Title("Distribución IAS en los dos niveles - RWY 24L");
            grafica3.XLabel("Nivel de referencia");
            grafica3.YLabel("IAS (kt)");
            grafica3.SavePng(archivoCajas, 1000, 600);

            return "Graficas guardadas correctamente." +
                   "\nNADP 1: " + nadp1 +
                   "\nNADP 2: " + nadp2 +
                   "\nIAS media 800 ft: " + velocidades800.Average().ToString("F2", cultura) + " kt" +
                   "\nIAS media 3000 ft: " + velocidades3000.Average().ToString("F2", cultura) + " kt" +
                   "\nArchivos: " + Path.GetFileName(archivoBarras) + ", " +
                   Path.GetFileName(archivoHistograma) + " y " +
                   Path.GetFileName(archivoCajas);
        }

        private static ScottPlot.Box CrearCaja(List<double> valores, double posicion)
        {
            double[] ordenados = valores.OrderBy(v => v).ToArray();
            return new ScottPlot.Box
            {
                Position = posicion,
                WhiskerMin = ordenados[0],
                BoxMin = Percentil(ordenados, 0.25),
                BoxMiddle = Percentil(ordenados, 0.50),
                BoxMax = Percentil(ordenados, 0.75),
                WhiskerMax = ordenados[ordenados.Length - 1]
            };
        }

        private static double Percentil(double[] ordenados, double proporcion)
        {
            double indice = (ordenados.Length - 1) * proporcion;
            int i = (int)Math.Floor(indice);
            int j = (int)Math.Ceiling(indice);
            return ordenados[i] + (ordenados[j] - ordenados[i]) * (indice - i);
        }

        private static string Limpiar(string texto)
        {
            return texto.Trim().Trim('"').Trim();
        }
    }
}


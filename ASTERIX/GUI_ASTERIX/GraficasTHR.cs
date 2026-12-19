using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace GUI_ASTERIX
{
    // Clase independiente: no modifica los cálculos THR ni los botones existentes.
    internal static class GraficasTHR
    {
        public static string GenerarDesdeCsv(string rutaCsv)
        {
            if (!File.Exists(rutaCsv))
                throw new FileNotFoundException("No se encuentra el CSV THR.", rutaCsv);

            string[] lineas = File.ReadAllLines(rutaCsv);
            if (lineas.Length < 2)
                throw new Exception("El CSV THR no contiene resultados.");

            string[] cabeceras = lineas[0].TrimStart('\uFEFF')
                .Split(';').Select(Limpiar).ToArray();

            int colPista = Array.IndexOf(cabeceras, "Pista despegue");
            int colEstado = Array.IndexOf(cabeceras, "Estado");
            int colIAS = Array.IndexOf(cabeceras, "IAS kt");
            int colAltitud = Array.IndexOf(cabeceras, "Altitud QNH ft");
            if (colPista < 0 || colEstado < 0 || colIAS < 0 || colAltitud < 0)
                throw new Exception("Faltan columnas necesarias en el CSV THR.");

            CultureInfo cultura = CultureInfo.GetCultureInfo("es-ES");
            List<double> altitud24L = new();
            List<double> altitud06R = new();
            List<double> ias24L = new();
            List<double> ias06R = new();

            int pasan = 0, noPasan = 0, insuficientes = 0;
            int pasan24L = 0, pasan06R = 0;
            int vuelos24L = 0, vuelos06R = 0;

            foreach (string linea in lineas.Skip(1))
            {
                if (string.IsNullOrWhiteSpace(linea)) continue;
                string[] c = linea.Split(';');
                int indiceMaximo = new[] { colPista, colEstado, colIAS, colAltitud }.Max();
                if (c.Length <= indiceMaximo) continue;

                string pista = Limpiar(c[colPista]);
                if (pista != "24L" && pista != "06R") continue;
                string estado = Limpiar(c[colEstado]);
                if (pista == "24L") vuelos24L++;
                else vuelos06R++;

                if (estado == "NO PASA") { noPasan++; continue; }
                if (estado == "DATOS INSUFICIENTES") { insuficientes++; continue; }
                if (estado != "PASA") continue;

                pasan++;
                if (pista == "24L") pasan24L++;
                else pasan06R++;

                if (double.TryParse(Limpiar(c[colAltitud]), NumberStyles.Float,
                    cultura, out double altitud) && double.IsFinite(altitud))
                {
                    if (pista == "24L") altitud24L.Add(altitud);
                    else altitud06R.Add(altitud);
                }

                if (double.TryParse(Limpiar(c[colIAS]), NumberStyles.Float,
                    cultura, out double ias) && double.IsFinite(ias))
                {
                    if (pista == "24L") ias24L.Add(ias);
                    else ias06R.Add(ias);
                }
            }

            if (altitud24L.Count == 0 || altitud06R.Count == 0 ||
                ias24L.Count == 0 || ias06R.Count == 0)
                throw new Exception("Faltan muestras válidas para comparar ambas pistas.");

            string carpeta = Path.GetDirectoryName(Path.GetFullPath(rutaCsv))!;
            string nombre = Path.GetFileNameWithoutExtension(rutaCsv);
            string archivoAltitud = Path.Combine(carpeta, nombre + "_altitud_QNH.png");
            string archivoIAS = Path.Combine(carpeta, nombre + "_IAS.png");
            string archivoEstados = Path.Combine(carpeta, nombre + "_estados.png");

            // FIGURA 1: Altitud QNH en los filtros THR.
            ScottPlot.Plot figuraAltitud = new();
            figuraAltitud.Add.Box(CrearCaja(altitud24L, 1));
            figuraAltitud.Add.Box(CrearCaja(altitud06R, 2));
            figuraAltitud.Axes.Bottom.SetTicks(
                new double[] { 1, 2 }, new string[] { "24L", "06R" });
            figuraAltitud.Title("Altitud QNH al paso por el filtro THR");
            figuraAltitud.XLabel("Pista de despegue");
            figuraAltitud.YLabel("Altitud QNH (ft)");
            figuraAltitud.SavePng(archivoAltitud, 1000, 600);

            // FIGURA 2: IAS en los filtros THR.
            ScottPlot.Plot figuraIAS = new();
            figuraIAS.Add.Box(CrearCaja(ias24L, 1));
            figuraIAS.Add.Box(CrearCaja(ias06R, 2));
            figuraIAS.Axes.Bottom.SetTicks(
                new double[] { 1, 2 }, new string[] { "24L", "06R" });
            figuraIAS.Title("IAS al paso por el filtro THR");
            figuraIAS.XLabel("Pista de despegue");
            figuraIAS.YLabel("IAS (kt)");
            figuraIAS.SavePng(archivoIAS, 1000, 600);


            // FIGURA 3: Porcentaje de aeronaves por estado THR.
            // NO PASA no significa necesariamente que haya girado antes del filtro.

            int totalTHR = pasan + noPasan + insuficientes;

            double porcentajePasan = 100.0 * pasan / totalTHR;
            double porcentajeNoPasan = 100.0 * noPasan / totalTHR;
            double porcentajeInsuficientes = 100.0 * insuficientes / totalTHR;

            ScottPlot.Plot figuraEstados = new();

            var barrasEstados = figuraEstados.Add.Bars(new ScottPlot.Bar[]
            {
                new()
                {
                    Position = 1,
                    Value = porcentajePasan,
                    Label = porcentajePasan.ToString("F2", cultura) + " %"
                },
                new()
                {
                    Position = 2,
                    Value = porcentajeNoPasan,
                    Label = porcentajeNoPasan.ToString("F2", cultura) + " %"
                },
                new()
                {
                    Position = 3,
                    Value = porcentajeInsuficientes,
                    Label = porcentajeInsuficientes.ToString("F2", cultura) + " %"
                }
            });

            barrasEstados.ValueLabelStyle.Bold = true;
            barrasEstados.ValueLabelStyle.FontSize = 18;

            figuraEstados.Axes.Bottom.SetTicks(
                new double[] { 1, 2, 3 },
                new string[] { "PASA", "NO PASA", "SIN DATOS" });

            figuraEstados.Title("Resultados del filtro THR - 24 horas");
            figuraEstados.YLabel("Porcentaje de aeronaves (%)");
            figuraEstados.Axes.SetLimitsY(0, 105);

            figuraEstados.SavePng(archivoEstados, 1000, 600);


            return "Gráficas THR guardadas correctamente." +
                "\n24L: " + vuelos24L + " despegues, " + pasan24L + " pasan" +
                "\n06R: " + vuelos06R + " despegues, " + pasan06R + " pasan" +
                "\nPASA: " + pasan + ", NO PASA: " + noPasan +
                ", SIN DATOS: " + insuficientes +
                "\nAltitud media 24L: " + altitud24L.Average().ToString("F2", cultura) + " ft" +
                "\nAltitud media 06R: " + altitud06R.Average().ToString("F2", cultura) + " ft" +
                "\nIAS media 24L: " + ias24L.Average().ToString("F2", cultura) + " kt" +
                "\nIAS media 06R: " + ias06R.Average().ToString("F2", cultura) + " kt" +
                "\nArchivos: " + Path.GetFileName(archivoAltitud) + ", " +
                Path.GetFileName(archivoIAS) + ", " +
                Path.GetFileName(archivoEstados);
        }

        private static ScottPlot.Box CrearCaja(List<double> valores, double posicion)
        {
            double[] v = valores.OrderBy(x => x).ToArray();
            return new ScottPlot.Box
            {
                Position = posicion,
                WhiskerMin = v[0],
                BoxMin = Percentil(v, 0.25),
                BoxMiddle = Percentil(v, 0.50),
                BoxMax = Percentil(v, 0.75),
                WhiskerMax = v[v.Length - 1]
            };
        }

        private static double Percentil(double[] ordenados, double proporcion)
        {
            double indice = (ordenados.Length - 1) * proporcion;
            int inferior = (int)Math.Floor(indice);
            int superior = (int)Math.Ceiling(indice);
            return ordenados[inferior] +
                (ordenados[superior] - ordenados[inferior]) * (indice - inferior);
        }

        private static string Limpiar(string s) => s.Trim().Trim('"').Trim();
    }
}

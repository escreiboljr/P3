using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using P3;
using Simulacion;

namespace GUI_ASTERIX
{
    public static class ControladorNADP
    {
        public static void AnalizarYExportar(
            IWin32Window ventana,
            List<AvionSimulacion> aviones,
            bool hayDatosRadar,
            Func<AvionSimulacion, List<MenuSimulacion.MuestraTrayectoriaP3>> obtenerTrayectoria )
        {
            if (!hayDatosRadar || aviones == null || aviones.Count == 0)
            {
                MessageBox.Show(
                    ventana,
                    "Primero carga los archivos ASTERIX y después " +
                    "los planes de vuelo.",
                    "NADP",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                return;
            }

            bool hayVuelos24L = aviones.Any(a =>
                a != null &&
                a.planVuelo != null &&
                string.Equals(
                    a.planVuelo.pistaDespegue?.Trim(),
                    "24L",
                    StringComparison.OrdinalIgnoreCase));

            if (!hayVuelos24L)
            {
                MessageBox.Show(
                    ventana,
                    "No hay planes de vuelo de la 24L.",
                    "NADP",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                return;
            }

            

            using SaveFileDialog guardar = new SaveFileDialog
            {
                Title = "Exportar estudio NADP de la 24L",
                Filter = "Archivo CSV (*.csv)|*.csv",
                DefaultExt = "csv",
                AddExtension = true,
                FileName = "NADP_24L.csv"
            };

            if (guardar.ShowDialog(ventana) != DialogResult.OK)
                return;

            try
            {
                List<ResultadoNADP> resultados =
                   AnalizadorNADP.Analizar(aviones, obtenerTrayectoria);

                AnalizadorNADP.Exportar(
                    guardar.FileName,
                    resultados);

                int nadp1 = resultados.Count(r =>
    r.nadp == "NADP 1");

                int nadp2 = resultados.Count(r =>
                    r.nadp == "NADP 2");

                int sinDatos = resultados.Count(r =>
                    r.nadp == "SIN DATOS");

                int clasificados = nadp1 + nadp2;

                double porcentajeClasificados =
                    resultados.Count > 0
                    ? 100.0 * clasificados / resultados.Count
                    : 0;

                MessageBox.Show(
                    ventana,
                    "CSV NADP guardado correctamente.\n\n" +

                    "Despegues 24L: " + resultados.Count +

                    "\nUmbral diferencia IAS: " +
                    AnalizadorNADP.umbralDiferenciaIAS + " kt" +

                    "\n\nNADP 1: " + nadp1 +
                    "\nNADP 2: " + nadp2 +
                    "\nSIN DATOS: " + sinDatos +

                    "\n\nTotal clasificados: " +
                    clasificados +

                    "\nPorcentaje clasificado: " +
                    porcentajeClasificados.ToString("F2") + " %",

                    "Resultados NADP",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }

            catch (Exception ex)
            {
                MessageBox.Show(
                    ventana,
                    "No se ha podido generar el CSV NADP:\n" +
                    ex.Message,
                    "NADP",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}
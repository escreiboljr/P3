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

                int conAmbasIAS = resultados.Count(r =>
                    double.IsFinite(r.nivel800.ias) &&
                    double.IsFinite(r.nivel3000.ias));

                int nadp1 = resultados.Count(r =>
                    r.nadp == "NADP 1");

                int nadp2 = resultados.Count(r =>
                    r.nadp == "NADP 2");

                int noEvaluables = resultados.Count(r =>
                    r.nadp == "NO EVALUABLE");

                int noConcluyentes = resultados.Count(r =>
                    r.nadp == "NO CONCLUYENTE");

                int conV2 = resultados.Count(r =>
                    double.IsFinite(r.v2Adoptada));

                int noClarosEntreMuestras = resultados.Count(r =>
                    r.nadp == "NO CLARO, aceleracion entre muestras");

                MessageBox.Show(
                     ventana,
                     "CSV NADP guardado correctamente.\n\n" +
                     "Planes 24L exportados: " + resultados.Count +
                     "\nCon ambas IAS disponibles: " + conAmbasIAS +
                     "\nCon V2 adoptada: " +
                         resultados.Count(r => double.IsFinite(r.v2Adoptada)) +
                     "\nUmbral diferencia IAS: " +
                         AnalizadorNADP.umbralDiferenciaIAS + " kt" +

                     "\nLimite de aumento entre muestras iniciales: " +
                         AnalizadorNADP.limiteIncrementoInicialKt + " kt" +
                     "\nNADP 1 estimado: " + nadp1 +
                     "\nNADP 2 estimado: " + nadp2 +
                     "\nNo concluyentes: " +
                         resultados.Count(r => r.nadp == "NO CONCLUYENTE") +
                     "\nNo claros por aceleracion entre muestras: " +
                         resultados.Count(r =>
                             r.nadp == "NO CLARO, aceleracion entre muestras") +
                     "\nNo evaluables: " + noEvaluables,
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
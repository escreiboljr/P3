using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using P3;
using Simulacion;

namespace GUI_ASTERIX
{
    public static class ControladorTHR
    {
        public static void AnalizarYExportar(
            IWin32Window ventana,
            List<AvionSimulacion> aviones,
            bool hayDatosRadar,
            Action<List<ZonaTHR>> mostrarEnMapa)
        {
            if (!hayDatosRadar ||
                aviones == null ||
                aviones.Count == 0)
            {
                MessageBox.Show(
                    ventana,
                    "Primero carga los datos ASTERIX " +
                    "y los planes de vuelo.",
                    "Estudio THR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                return;
            }

            try
            {
                var zonas = AnalizadorTHR.DefinirPoligonos(
                    longitudFiltroMetros: 600.0,
                    anchuraFiltroMetros: 150.0);

                mostrarEnMapa(zonas);

                var resultados = AnalizadorTHR.Analizar(
                    aviones,
                    zonas);

                if (resultados.Count == 0)
                {
                    MessageBox.Show(
                        ventana,
                        "No hay planes de vuelo de las pistas 24L o 06R.",
                        "Estudio THR",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                using var guardar = new SaveFileDialog
                {
                    Title = "Exportar estudio THR",
                    Filter = "Archivo CSV (*.csv)|*.csv",
                    DefaultExt = "csv",
                    AddExtension = true,
                    FileName = "THR.csv"
                };

                if (guardar.ShowDialog(ventana) != DialogResult.OK)
                    return;

                AnalizadorTHR.Exportar(
                    guardar.FileName,
                    resultados);

                string rutaPoligonos = Path.Combine(
                    Path.GetDirectoryName(guardar.FileName) ?? "",
                    Path.GetFileNameWithoutExtension(guardar.FileName) +
                    "_Poligonos.csv");

                AnalizadorTHR.ExportarPoligonos(
                    rutaPoligonos,
                    zonas);

                int pasan = resultados.Count(r =>
    r.pasaPorTHR == true);

                int noPasan = resultados.Count(r =>
                    r.pasaPorTHR == false);

                int insuficientes = resultados.Count(r =>
                    r.pasaPorTHR == null);

                int conIAS = resultados.Count(r =>
                    r.pasaPorTHR == true &&
                    double.IsFinite(r.ias));

                int conAltitud = resultados.Count(r =>
                    r.pasaPorTHR == true &&
                    double.IsFinite(r.altitudQNH));

                int completos = resultados.Count(r =>
                    r.pasaPorTHR == true &&
                    double.IsFinite(r.ias) &&
                    double.IsFinite(r.altitudQNH));

                double porcentajePaso =
                    resultados.Count > 0
                    ? 100.0 * pasan / resultados.Count
                    : 0;

                MessageBox.Show(
                    ventana,
                    "CSV THR y polígonos guardados.\n\n" +

                    "Despegues estudiados: " +
                    resultados.Count +

                    "\n\nPASA: " + pasan +
                    "\nNO PASA: " + noPasan +
                    "\nDATOS INSUFICIENTES: " + insuficientes +

                    "\n\nPorcentaje de paso detectado: " +
                    porcentajePaso.ToString("F2") + " %" +

                    "\n\nCon IAS disponible: " + conIAS +
                    "\nCon altitud disponible: " + conAltitud +
                    "\nCon ambas disponibles: " + completos,

                    "Resultados THR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ventana,
                    "No se ha podido completar el estudio THR:\n" +
                    ex.Message,
                    "Estudio THR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}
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

                int pasos = resultados.Count(r =>
                    r.pasaPorTHR == true);

                int completos = resultados.Count(r =>
                    r.pasaPorTHR == true &&
                    double.IsFinite(r.ias) &&
                    double.IsFinite(r.altitudQNH));

                int girosPrevios = resultados.Count(r =>
                    r.giroPrevioSinPaso == true);

                int sinPaso = resultados.Count(r =>
                    r.pasaPorTHR == false &&
                    r.giroPrevioSinPaso != true);

                int insuficientes = resultados.Count(r =>
                    r.pasaPorTHR == null);

                MessageBox.Show(
                    ventana,
                    "CSV THR y coordenadas de poligonos guardados.\n\n" +
                    "Vuelos exportados: " + resultados.Count +
                    "\nPasos detectados: " + pasos +
                    "\nCon IAS y altitud disponibles: " + completos +
                    "\nPasos con datos parciales: " + (pasos - completos) +
                    "\nGiro previo sin paso por filtro: " + girosPrevios +
                    "\nSin paso observado y giro no confirmado: " + sinPaso +
                    "\nDatos insuficientes para determinar el paso: " +
                    insuficientes ,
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
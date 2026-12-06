using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using P3;
using Simulacion;

namespace GUI_ASTERIX
{
    public static class ControladorVirajes24L
    {
        public static void AnalizarYExportar(
            IWin32Window ventana,
            List<AvionSimulacion> aviones,
            bool hayDatosRadar,
            Action<List<ResultadoViraje24L>>? mostrarEnMapa = null)
        {
            if (!hayDatosRadar ||
                aviones == null ||
                aviones.Count == 0)
            {
                MessageBox.Show(
                    ventana,
                    "Primero carga los archivos ASTERIX " +
                    "y los planes de vuelo.",
                    "Virajes 24L",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                return;
            }

            if (!aviones.Any(a =>
                a?.planVuelo != null &&
                string.Equals(
                    a.planVuelo.pistaDespegue?.Trim(),
                    "24L",
                    StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(
                    ventana,
                    "No hay planes de vuelo de la 24L.",
                    "Virajes 24L",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                return;
            }

            string fase = "Analizar los vuelos";
            string rutaCSV = "";
            string rutaKML = "";

            bool csvGuardado = false;
            bool kmlGuardado = false;

            try
            {
                var resultados =
                    AnalizadorVirajes24L.Analizar(aviones);

                fase = "Mostrar el estudio en el mapa";

                mostrarEnMapa?.Invoke(resultados);

                using (var guardar = new SaveFileDialog
                {
                    Title = "Guardar estudio: CSV y KML",
                    Filter = "Archivo CSV (*.csv)|*.csv",
                    DefaultExt = "csv",
                    AddExtension = true,
                    OverwritePrompt = true,
                    FileName = "Virajes_24L.csv"
                })
                {
                    if (guardar.ShowDialog(ventana) ==
                        DialogResult.OK)
                    {
                        rutaCSV = Path.GetFullPath(
                            guardar.FileName);

                        rutaKML = Path.ChangeExtension(
                            rutaCSV,
                            ".kml");

                        fase = "Guardar el CSV";

                        AnalizadorVirajes24L.Exportar(
                            rutaCSV,
                            resultados);

                        ComprobarArchivo(rutaCSV);
                        csvGuardado = true;

                        fase = "Guardar el KML";

                        AnalizadorVirajes24L.ExportarKML(
                            rutaKML,
                            resultados);

                        ComprobarArchivo(rutaKML);
                        kmlGuardado = true;
                    }
                }

                int compatibles = resultados.Count(r =>
                    r.alabeoCompatible == true);

                int soloHDG = resultados.Count(r =>
                    r.cambioHDGDetectado &&
                    r.alabeoCompatible == null);

                int discordantes = resultados.Count(r =>
                    r.alabeoCompatible == false);

                int sinDeteccion = resultados.Count(r =>
                    !r.cambioHDGDetectado);

                int cruces = resultados.Count(r =>
                    r.cruzaRadial234 == true);

                int sinCruce = resultados.Count(r =>
                    r.cruzaRadial234 == false);

                int noConcluyentes = resultados.Count(r =>
                    r.cruzaRadial234 == null);

                string informacionGuardado =
                    csvGuardado && kmlGuardado
                    ? "CSV y KML guardados y comprobados." +
                      "\n\nCSV:\n" + rutaCSV +
                      "\n\nKML:\n" + rutaKML
                    : "Analisis terminado. Guardado cancelado." +
                      "\nNo se han generado archivos nuevos.";

                MessageBox.Show(
                    ventana,
                    informacionGuardado +
                    "\n\nPlanes 24L: " + resultados.Count +
                    "\nCambio HDG con RA compatible: " + compatibles +
                    "\nCambio HDG sin apoyo suficiente de RA: " + soloHDG +
                    "\nHDG y RA discordantes: " + discordantes +
                    "\nSin inicio confirmado: " + sinDeteccion +
                    "\n\nRADIAL 234" +
                    "\nCruce detectado: " + cruces +
                    "\nSin cruce en tramo observado: " + sinCruce +
                    "\nNo concluyentes: " + noConcluyentes,
                    "Virajes 24L",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                string archivosGuardados = "";

                if (csvGuardado)
                {
                    archivosGuardados +=
                        "\n\nEl CSV si se ha guardado:\n" +
                        rutaCSV;
                }

                if (kmlGuardado)
                {
                    archivosGuardados +=
                        "\n\nEl KML si se ha guardado:\n" +
                        rutaKML;
                }

                MessageBox.Show(
                    ventana,
                    "Error en la fase: " + fase +
                    "\n\n" + ex.Message +
                    (!string.IsNullOrEmpty(rutaKML)
                        ? "\n\nRuta prevista del KML:\n" + rutaKML
                        : "") +
                    archivosGuardados,
                    "Virajes 24L",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static void ComprobarArchivo(string ruta)
        {
            var archivo = new FileInfo(ruta);

            if (!archivo.Exists)
            {
                throw new IOException(
                    "La exportacion ha terminado, pero no " +
                    "se encuentra el archivo:\n" + ruta);
            }

            if (archivo.Length == 0)
            {
                throw new IOException(
                    "El archivo se ha creado vacio:\n" + ruta);
            }
        }
    }
}
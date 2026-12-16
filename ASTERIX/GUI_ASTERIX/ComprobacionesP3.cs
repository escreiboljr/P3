
using DatosDecod;
using P3;
using Simulacion;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace GUI_ASTERIX
{
    public static class ComprobacionesP3
    {
        public static void ExportarComprobacionSID(
            IWin32Window ventana,
            List<PlanVueloP3> planes)
        {
            if (planes == null || planes.Count == 0)
            {
                MessageBox.Show(
                    ventana,
                    "Primero carga los planes de vuelo P3.",
                    "Comprobación SID",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                return;
            }

            // Seleccionar las pistas de interés.
            var vuelos = planes
                .Where(p =>
                    p != null &&
                    (p.pistaDespegue == "24L" ||
                     p.pistaDespegue == "06R"))
                .OrderBy(p => p.atot)
                .ToList();

            if (vuelos.Count == 0)
            {
                MessageBox.Show(
                    ventana,
                    "No hay vuelos de la 24L o 06R.",
                    "Comprobación SID",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                return;
            }

            using var guardar = new SaveFileDialog
            {
                Title = "Exportar comprobación de SID",
                Filter = "Archivo CSV (*.csv)|*.csv",
                DefaultExt = "csv",
                AddExtension = true,
                FileName = "Comprobacion_SID_P3.csv"
            };

            if (guardar.ShowDialog(ventana) != DialogResult.OK)
                return;

            try
            {
                using (var escritor = new StreamWriter(
                    guardar.FileName,
                    false,
                    new UTF8Encoding(true)))
                {
                    EscribirFila(
                        escritor,
                        "Indicativo",
                        "ATOT",
                        "Pista",
                        "Modelo",
                        "SID original",
                        "SID asignada",
                        "Grupo SID",
                        "Metodo identificacion",
                        "Nuevo procedimiento",
                        "Ruta SACTA");

                    foreach (PlanVueloP3 plan in vuelos)
                    {
                        EscribirFila(
                            escritor,
                            plan.indicativo,
                            FormatearHora(plan.atot),
                            plan.pistaDespegue,
                            plan.tipoAeronave,
                            plan.procDesp,
                            plan.sidDetectada,
                            plan.grupoSID,
                            ObtenerMetodoSID(plan),
                            plan.sidInferidaPorPuntos
                                ? "True"
                                : "False",
                            plan.rutaSACTA);
                    }
                }

                // Estadísticas de las asignaciones.
                int originales = vuelos.Count(p =>
                    ObtenerMetodoSID(p) == "EXCEL");

                int inferidasPorNombre = vuelos.Count(p =>
                    ObtenerMetodoSID(p) == "NOMBRE EN RUTA");

                int inferidasPorPuntos = vuelos.Count(p =>
                    ObtenerMetodoSID(p) == "PUNTOS INTERMEDIOS");

                int sinSID = vuelos.Count(p =>
                    !SIDValida(p.sidDetectada));

                int sinGrupo = vuelos.Count(p =>
                    p.grupoSID != "G1" &&
                    p.grupoSID != "G2" &&
                    p.grupoSID != "G3");

                int identificadas = vuelos.Count - sinSID;

                double porcentaje =
                    100.0 * identificadas / vuelos.Count;

                MessageBox.Show(
                    ventana,
                    "CSV guardado correctamente.\n\n" +

                    "Vuelos exportados: " + vuelos.Count +

                    "\nDespegues 24L: " +
                    vuelos.Count(p =>
                        p.pistaDespegue == "24L") +

                    "\nDespegues 06R: " +
                    vuelos.Count(p =>
                        p.pistaDespegue == "06R") +

                    "\n\nIDENTIFICACIÓN SID" +

                    "\nSID original del Excel: " +
                    originales +

                    "\nSID inferida por nombre en ruta: " +
                    inferidasPorNombre +

                    "\nSID inferida por puntos intermedios: " +
                    inferidasPorPuntos +

                    "\nSID no identificadas: " + sinSID +

                    "\nGrupos no identificados: " + sinGrupo +

                    "\n\nPorcentaje de SID identificadas: " +
                    porcentaje.ToString("F2") + " %" +

                    "\n\nArchivo: " +
                    guardar.FileName,

                    "Comprobación SID P3",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ventana,
                    "No se ha podido generar el CSV:\n" +
                    ex.Message,
                    "Comprobación SID P3",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string ObtenerMetodoSID(PlanVueloP3 plan)
        {
            if (!SIDValida(plan.sidDetectada))
                return "NO IDENTIFICADA";

            if (plan.sidInferidaPorPuntos)
                return "PUNTOS INTERMEDIOS";

            if (SIDValida(plan.procDesp))
                return "EXCEL";

            return "NOMBRE EN RUTA";
        }

        private static bool SIDValida(string? sid)
        {
            return !string.IsNullOrWhiteSpace(sid) &&
                   sid.Trim() != "-" &&
                   !string.Equals(
                       sid.Trim(),
                       "N/A",
                       StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatearHora(
            double segundos)
        {
            if (!double.IsFinite(segundos) ||
                segundos < 0 ||
                segundos >= 86400)
            {
                return "N/A";
            }

            return TimeSpan.FromSeconds(segundos)
                .ToString(@"hh\:mm\:ss\.fff");
        }

        private static void EscribirFila(
            StreamWriter escritor,
            params string?[] valores)
        {
            escritor.WriteLine(
                string.Join(
                    ";",
                    valores.Select(v =>
                        "\"" +
                        (v ?? "").Replace("\"", "\"\"") +
                        "\"")));
        }

        public static void ExportarDiagnosticoTHR(
            IWin32Window ventana,
            List<AvionSimulacion> aviones)
        {
            if (aviones == null || aviones.Count == 0)
            {
                MessageBox.Show(
                    ventana,
                    "Primero carga los datos radar y los planes P3.");

                return;
            }

            using var guardar = new SaveFileDialog
            {
                Title = "Exportar diagnóstico THR",
                Filter = "Archivo CSV (*.csv)|*.csv",
                DefaultExt = "csv",
                AddExtension = true,
                FileName = "Comprobacion_Muestras_THR.csv"
            };

            if (guardar.ShowDialog(ventana) != DialogResult.OK)
                return;

            string Numero(double valor)
            {
                return double.IsFinite(valor)
                    ? valor.ToString(
                        "F3",
                        CultureInfo.GetCultureInfo("es-ES"))
                    : "N/A";
            }

            try
            {
                // Reutilizar el análisis THR.
                var zonas = AnalizadorTHR.DefinirPoligonos(
                    longitudFiltroMetros: 600.0,
                    anchuraFiltroMetros: 150.0);

                var resultados = AnalizadorTHR.Analizar(
                    aviones,
                    zonas);

                var avionesPorPlan = aviones
                    .Where(a => a?.planVuelo != null)
                    .ToDictionary(a => a.planVuelo);

                int filas = 0;
                int vuelosConPaso = 0;
                int muestrasQNHEstimado = 0;

                using (var escritor = new StreamWriter(
                    guardar.FileName,
                    false,
                    new UTF8Encoding(true)))
                {
                    EscribirFila(
                        escritor,

                        "Indicativo",
                        "ATOT",
                        "Pista",
                        "SID",
                        "Hora THR",
                        "Hora mensaje radar",
                        "Diferencia temporal s",

                        "Estado STAT",
                        "Flight Level",
                        "FL valido",

                        "Altitud presion ft",
                        "Altitud QNH ft",
                        "BPS recibido hPa",
                        "QNH utilizado hPa",
                        "QNH estimado aeropuerto",

                        "IAS kt",
                        "Ground Speed kt",

                        "Valida filtro posicion",
                        "Valida filtro medidas",

                        "Utilizada altitud THR",
                        "Utilizada IAS THR",

                        "Altitud final THR",
                        "IAS final THR",

                        "Metodo altitud THR",
                        "Metodo IAS THR",
                        "Estado THR");

                    foreach (var resultado in resultados)
                    {
                        if (resultado.pasaPorTHR != true ||
                            !double.IsFinite(resultado.tiempoPaso))
                        {
                            continue;
                        }

                        if (!avionesPorPlan.TryGetValue(
                            resultado.plan,
                            out AvionSimulacion? avion))
                        {
                            continue;
                        }

                        if (avion.mensajesRadarP3 == null)
                            continue;

                        vuelosConPaso++;

                        var datos = avion.mensajesRadarP3
                            .Where(m =>
                                m != null &&
                                m.categoria == 48)
                            .Select(m => m.tira)
                            .OfType<TiraDatosDecod048>()
                            .Where(d =>
                                double.IsFinite(d.TimeOfDay) &&
                                Math.Abs(
                                    d.TimeOfDay -
                                    resultado.tiempoPaso) <= 15.0)
                            .OrderBy(d => d.TimeOfDay);

                        foreach (var d in datos)
                        {
                            int stat =
                                d.CommACAScapability?.STAT ?? -1;

                            bool flValido =
                                d.FL != null &&
                                d.FL.V == 0 &&
                                double.IsFinite(d.FL.FL);

                            double ias =
                                d.ModeS?.BDS60?.IAS ??
                                double.NaN;

                            if (ias <= 0)
                                ias = double.NaN;

                            double gs =
                                d.tieneTrackVelocity &&
                                d.TrckVelPolRepr != null &&
                                d.TrckVelPolRepr.Count > 0
                                    ? d.TrckVelPolRepr[0]
                                    : double.NaN;

                            double diferencia =
                                d.TimeOfDay -
                                resultado.tiempoPaso;

                            bool enVuelo =
                                stat == 0 || stat == 2;

                            bool enTierra =
                                stat == 1 || stat == 3;

                            bool validaFiltroPosicion =
                                enVuelo &&
                                d.TimeOfDay >= resultado.plan.atot;

                            bool validaFiltroMedidas =
                                validaFiltroPosicion ||
                                (
                                    d.TimeOfDay >=
                                        resultado.plan.atot - 6.0 &&

                                    d.TimeOfDay <=
                                        resultado.tiempoPaso &&

                                    Math.Abs(diferencia) <= 12.5 &&

                                    (enVuelo || enTierra)
                                );

                            bool usadaAltitud =
                                double.IsFinite(resultado.altitudQNH) &&
                                validaFiltroMedidas &&
                                flValido &&
                                double.IsFinite(d.altitudQNHFt) &&
                                (
                                    Math.Abs(
                                        d.TimeOfDay -
                                        resultado.tiempoAltitudAnterior)
                                        < 0.001 ||

                                    Math.Abs(
                                        d.TimeOfDay -
                                        resultado.tiempoAltitudPosterior)
                                        < 0.001
                                );

                            bool usadaIAS =
                                double.IsFinite(resultado.ias) &&
                                validaFiltroMedidas &&
                                double.IsFinite(ias) &&
                                (
                                    Math.Abs(
                                        d.TimeOfDay -
                                        resultado.tiempoIASAnterior)
                                        < 0.001 ||

                                    Math.Abs(
                                        d.TimeOfDay -
                                        resultado.tiempoIASPosterior)
                                        < 0.001
                                );

                            EscribirFila(
                                escritor,

                                resultado.plan.indicativo,
                                FormatearHora(resultado.plan.atot),
                                resultado.plan.pistaDespegue,
                                resultado.plan.sidDetectada,
                                FormatearHora(resultado.tiempoPaso),
                                FormatearHora(d.TimeOfDay),
                                Numero(diferencia),

                                stat.ToString(),
                                Numero(d.FL?.FL ?? double.NaN),
                                flValido.ToString(),

                                Numero(d.altitudPresionFt),
                                Numero(d.altitudQNHFt),
                                Numero(d.BPS),
                                Numero(d.qnhUtilizado),
                                d.qnhEstimadoAeropuerto.ToString(),

                                Numero(ias),
                                Numero(gs),

                                validaFiltroPosicion.ToString(),
                                validaFiltroMedidas.ToString(),

                                usadaAltitud.ToString(),
                                usadaIAS.ToString(),

                                Numero(resultado.altitudQNH),
                                Numero(resultado.ias),

                                resultado.metodoAltitud,
                                resultado.metodoIAS,
                                resultado.estado);

                            filas++;

                            if (d.qnhEstimadoAeropuerto)
                                muestrasQNHEstimado++;
                        }
                    }
                }

                MessageBox.Show(
                    ventana,
                    "CSV de diagnóstico guardado correctamente.\n\n" +

                    "Vuelos analizados: " + resultados.Count +

                    "\nVuelos con paso por THR: " +
                    vuelosConPaso +

                    "\nMensajes radar exportados: " +
                    filas +

                    "\nMensajes con QNH estimado: " +
                    muestrasQNHEstimado +

                    "\n\nArchivo: " + guardar.FileName,

                    "Comprobación THR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ventana,
                    "Error al exportar el diagnóstico THR:\n" +
                    ex.Message,
                    "Comprobación THR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
        public static void MostrarIncumplimientosP3(
    IWin32Window ventana,
    List<AvionSimulacion> aviones,
    IReadOnlyDictionary<PlanVueloP3, ResultadoLoAP3>
        resultadosLoA)
        {
            if (aviones == null ||
                !aviones.Any(a =>
                    a != null &&
                    double.IsFinite(a.separacionTWR)))
            {
                MessageBox.Show(
                    ventana,
                    "Primero ejecuta el análisis de separaciones P3.",
                    "Comprobaciones P3",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                return;
            }

            var parejas = aviones
                .Where(a =>
                    a?.planVuelo != null &&
                    a.avionPrecedente?.planVuelo != null &&
                    (a.planVuelo.pistaDespegue == "24L" ||
                     a.planVuelo.pistaDespegue == "06R"))
                .ToList();

            // ======================================
            // INCUMPLIMIENTOS
            // ======================================

            int radarTWR = parejas.Count(a =>
                a.incumplimientoRadarTWR == true);

            int radarTMA = parejas.Count(a =>
                a.incumplimientoRadarTMA == true);

            int estelaDistanciaTWR = parejas.Count(a =>
                a.incumplimientoEstelaTWR == true);

            int estelaTiempoTWR = parejas.Count(a =>
                a.incumplimientoTiempoEstelaTWR == true);

            int estelaTWR = parejas.Count(a =>
                a.incumplimientoTotalEstelaTWR == true);

            int estelaTMA = parejas.Count(a =>
                a.incumplimientoEstelaTMA == true);

            bool IncumpleLoA(AvionSimulacion a)
            {
                return resultadosLoA != null &&
                       resultadosLoA.TryGetValue(
                           a.planVuelo, out var resultado) &&
                       resultado?.incumple == true;
            }

            int loa = parejas.Count(IncumpleLoA);

            int totalIncumplimientos =
                radarTWR +
                radarTMA +
                estelaTWR +
                estelaTMA +
                loa;

            // Parejas distintas con al menos un incumplimiento.

            int parejasIncumplidoras = parejas.Count(a =>
                a.incumplimientoRadarTWR == true ||
                a.incumplimientoRadarTMA == true ||
                a.incumplimientoTotalEstelaTWR == true ||
                a.incumplimientoEstelaTMA == true ||
                IncumpleLoA(a));

            // ======================================
            // PÉRDIDAS OPERATIVAS
            // ======================================

            int perdidaRadarTWR = parejas.Count(a =>
                a.perdidaRadarTWR == true);

            int perdidaRadarTMA = parejas.Count(a =>
                a.perdidaRadarTMA == true);

            int perdidaEstelaTWR = parejas.Count(a =>
                a.perdidaEstelaTWR == true);

            int perdidaEstelaTMA = parejas.Count(a =>
                a.perdidaEstelaTMA == true);

            int totalPerdidas =
                perdidaRadarTWR +
                perdidaRadarTMA +
                perdidaEstelaTWR +
                perdidaEstelaTMA;

            int parejasConPerdida = parejas.Count(a =>
                a.perdidaRadarTWR == true ||
                a.perdidaRadarTMA == true ||
                a.perdidaEstelaTWR == true ||
                a.perdidaEstelaTMA == true);

            // ======================================
            // MOSTRAR RESULTADOS
            // ======================================

            MessageBox.Show(
                ventana,

                "COMPROBACIÓN SEPARACIONES P3\n\n" +

                "Parejas estudiadas: " + parejas.Count +

                "\n\nINCUMPLIMIENTOS\n" +

                "Radar TWR: " + radarTWR +
                "\nRadar TMA: " + radarTMA +

                "\n\nEstela TWR distancia: " +
                estelaDistanciaTWR +

                "\nEstela TWR tiempo: " +
                estelaTiempoTWR +

                "\nEstela TWR total: " +
                estelaTWR +

                "\nEstela TMA: " +
                estelaTMA +

                "\n\nLoA TWR: " + loa +

                "\n\nTotal incumplimientos: " +
                totalIncumplimientos +

                "\nParejas con incumplimiento: " +
                parejasIncumplidoras +

                "\n\nPÉRDIDAS OPERATIVAS\n" +

                "Radar TWR: " + perdidaRadarTWR +
                "\nRadar TMA: " + perdidaRadarTMA +

                "\nEstela TWR: " + perdidaEstelaTWR +
                "\nEstela TMA: " + perdidaEstelaTMA +

                "\n\nTotal pérdidas operativas: " +
                totalPerdidas +

                "\nParejas con pérdida operativa: " +
                parejasConPerdida,

                "Comprobación de separaciones P3",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }
}

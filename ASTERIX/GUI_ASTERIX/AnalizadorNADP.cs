using Archivos;
using DatosDecod;
using DatosDecod48;
using Simulacion;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GUI_ASTERIX;

namespace P3
{
    public class NivelNADP
    {
        public double ias { get; set; } = double.NaN;

        public double tiempoNivel { get; set; } = double.NaN;

        public double altitudNivel { get; set; } = double.NaN;

        public double tiempoIAS { get; set; } = double.NaN;

        public double altitudIAS { get; set; } = double.NaN;

        public double alturaAAL { get; set; } = double.NaN;

        public double iasEnNivel => ias;

        public string estado { get; set; } = "SIN DATOS";
    }

    public class ResultadoNADP
    {
        public PlanVueloP3 plan { get; set; } =
            new PlanVueloP3();

        public NivelNADP nivel800 { get; set; } =
            new NivelNADP();

        public NivelNADP nivel3000 { get; set; } =
            new NivelNADP();

        public double diferenciaIAS { get; set; } =
            double.NaN;

        public string nadp { get; set; } = "SIN DATOS";

        public string estado { get; set; } = "SIN DATOS";
    }

    public static class AnalizadorNADP
    {
        public const double umbralDiferenciaIAS = 25.0;

        private const double elevacionAerodromoFt = 14.0;

        private const double margenAntesATOT = 30.0;

        // ==========================================
        // ANALISIS PRINCIPAL
        // ==========================================

        public static List<ResultadoNADP> Analizar(
            IEnumerable<AvionSimulacion> aviones,
            Func<AvionSimulacion,
            List<MenuSimulacion.MuestraTrayectoriaP3>>
            obtenerTrayectoria)
        {
            ArgumentNullException.ThrowIfNull(aviones);

            var resultados = new List<ResultadoNADP>();

            var vuelos24L = aviones
                .Where(a =>
                    a != null &&
                    a.planVuelo != null &&
                    string.Equals(
                        a.planVuelo.pistaDespegue?.Trim(),
                        "24L",
                        StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a.planVuelo.atot);

            foreach (AvionSimulacion avion in vuelos24L)
            {
                var resultado = new ResultadoNADP
                {
                    plan = avion.planVuelo
                };

                resultados.Add(resultado);

                double atot = avion.planVuelo.atot;

                if (!double.IsFinite(atot) ||
                    atot < 0 ||
                    atot >= 86400)
                {
                    resultado.estado = "ATOT NO VALIDO";
                    continue;
                }

                // Obtener detecciones radar válidas.
                var datos = (
                    avion.mensajesRadarP3 ??
                    new List<Mensaje>())

                    .Where(m =>
                        m != null &&
                        m.categoria == 48)

                    .Select(m => m.tira)

                    .OfType<TiraDatosDecod048>()

                    .Where(d =>
                        double.IsFinite(d.TimeOfDay) &&
                        d.TimeOfDay >= atot - margenAntesATOT &&
                        d.TimeOfDay < 86400 &&

                        d.FL != null &&
                        d.FL.V == 0 &&
                        double.IsFinite(d.FL.FL) &&

                        d.CommACAScapability != null &&
                        (d.CommACAScapability.STAT == 0 ||
                         d.CommACAScapability.STAT == 2) &&

                        double.IsFinite(d.altitudQNHFt) &&
                        AlturaAAL(d) >= 0 &&
                        AlturaAAL(d) <= 6000 &&

                        (d.TimeOfDay >= atot ||
                         AlturaAAL(d) <= 1500))

                    .OrderBy(d => d.TimeOfDay)
                    .ToList();

                if (datos.Count == 0)
                {
                    resultado.estado =
                        "SIN DETECCIONES VALIDAS";

                    continue;
                }

                // Primera muestra real desde 800 ft.
                resultado.nivel800 = BuscarNivel(
                    datos,
                    800.0,
                    3000.0);

                // Primera muestra real desde 3000 ft.
                resultado.nivel3000 = BuscarNivel(
                    datos,
                    3000.0,
                    double.PositiveInfinity);

                // Clasificar el vuelo.
                ClasificarNADP(resultado);
            }

            return resultados;
        }

        // ==========================================
        // ALTURA SOBRE EL AERODROMO
        // ==========================================

        private static double AlturaAAL(
            TiraDatosDecod048 dato)
        {
            return dato.altitudQNHFt -
                   elevacionAerodromoFt;
        }

        // ==========================================
        // OBTENER IAS REAL
        // ==========================================

        private static double ObtenerIAS(
            TiraDatosDecod048 dato)
        {
            double ias =
                dato.ModeS?.BDS60?.IAS ?? double.NaN;

            return double.IsFinite(ias) && ias > 0
                ? ias
                : double.NaN;
        }

        // ==========================================
        // PRIMERA MUESTRA VALIDA DESDE EL NIVEL
        // ==========================================

        private static NivelNADP BuscarNivel(
            List<TiraDatosDecod048> datos,
            double alturaObjetivo,
            double alturaLimite)
        {
            var nivel = new NivelNADP();

            foreach (TiraDatosDecod048 dato in datos)
            {
                double altura = AlturaAAL(dato);

                // Todavía no ha alcanzado el nivel.
                if (altura < alturaObjetivo)
                    continue;

                // Evitar utilizar muestras de 3000 ft
                // como referencia de 800 ft.
                if (altura >= alturaLimite)
                    break;

                // Guardar la primera detección de altura,
                // aunque no disponga de IAS.
                if (!double.IsFinite(nivel.tiempoNivel))
                {
                    nivel.tiempoNivel = dato.TimeOfDay;
                    nivel.altitudNivel = dato.altitudQNHFt;
                }

                double ias = ObtenerIAS(dato);

                // Si no tiene IAS, buscar la siguiente
                // muestra válida sin límite temporal.
                if (!double.IsFinite(ias))
                    continue;

                nivel.ias = ias;
                nivel.tiempoIAS = dato.TimeOfDay;
                nivel.altitudIAS = dato.altitudQNHFt;
                nivel.alturaAAL = altura;

                nivel.estado = "MUESTRA ORIGINAL";

                return nivel;
            }

            return nivel;
        }

        // ==========================================
        // CLASIFICACION NADP
        // ==========================================

        private static void ClasificarNADP(
            ResultadoNADP resultado)
        {
            double ias800 = resultado.nivel800.ias;

            double ias3000 = resultado.nivel3000.ias;

            bool hay800 = double.IsFinite(ias800);

            bool hay3000 = double.IsFinite(ias3000);

            if (!hay800 || !hay3000)
            {
                resultado.nadp = "SIN DATOS";

                if (!hay800 && !hay3000)
                {
                    resultado.estado =
                        "SIN IAS 800 Y 3000 FT";
                }
                else if (!hay800)
                {
                    resultado.estado =
                        "SIN IAS 800 FT";
                }
                else
                {
                    resultado.estado =
                        "SIN IAS 3000 FT";
                }

                return;
            }

            resultado.diferenciaIAS =
                ias3000 - ias800;

            if (resultado.diferenciaIAS >
                umbralDiferenciaIAS)
            {
                resultado.nadp = "NADP 2";
            }
            else
            {
                resultado.nadp = "NADP 1";
            }

            resultado.estado = "CALCULADO";
        }

        // ==========================================
        // EXPORTACION CSV
        // ==========================================

        public static void Exportar(
            string ruta,
            IEnumerable<ResultadoNADP> resultados)
        {
            using StreamWriter escritor = new StreamWriter(
                ruta,
                false,
                new UTF8Encoding(true));

            string[] columnas =
            {
                "Callsign",
                "ATOT",
                "Pista",
                "SID",
                "Modelo",
                "Estela",

                "IAS800 kt",
                "Hora primera deteccion 800",
                "Hora IAS800",
                "Altitud QNH IAS800 ft",
                "Altura AAL IAS800 ft",

                "IAS3000 kt",
                "Hora primera deteccion 3000",
                "Hora IAS3000",
                "Altitud QNH IAS3000 ft",
                "Altura AAL IAS3000 ft",

                "Diferencia IAS kt",
                "Umbral IAS kt",
                "NADP",
                "Observaciones"
            };

            EscribirFila(escritor, columnas);

            foreach (ResultadoNADP r in resultados)
            {
                var valores = new List<string>
                {
                    ExportarResultadosP3.Texto(
                        r.plan.indicativo),

                    ExportarResultadosP3.Hora(
                        r.plan.atot),

                    ExportarResultadosP3.Texto(
                        r.plan.pistaDespegue),

                    ExportarResultadosP3.Texto(
                        r.plan.sidDetectada),

                    ExportarResultadosP3.Texto(
                        r.plan.tipoAeronave),

                    ExportarResultadosP3.Texto(
                        r.plan.estela)
                };

                AgregarNivel(valores, r.nivel800);

                AgregarNivel(valores, r.nivel3000);

                valores.Add(
                    ExportarResultadosP3.Numero(
                        r.diferenciaIAS));

                valores.Add(
                    ExportarResultadosP3.Numero(
                        umbralDiferenciaIAS));

                valores.Add(r.nadp);

                valores.Add(r.estado);

                EscribirFila(escritor, valores);
            }
        }

        private static void AgregarNivel(
            List<string> valores,
            NivelNADP nivel)
        {
            valores.Add(
                ExportarResultadosP3.Numero(nivel.ias));

            valores.Add(
                ExportarResultadosP3.Hora(
                    nivel.tiempoNivel));

            valores.Add(
                ExportarResultadosP3.Hora(
                    nivel.tiempoIAS));

            valores.Add(
                ExportarResultadosP3.Numero(
                    nivel.altitudIAS));

            valores.Add(
                ExportarResultadosP3.Numero(
                    nivel.alturaAAL));
        }

        private static void EscribirFila(
            StreamWriter escritor,
            IEnumerable<string> valores)
        {
            escritor.WriteLine(string.Join(
                ";",
                valores.Select(v =>
                    "\"" +
                    (v ?? "").Replace("\"", "\"\"") +
                    "\"")));
        }
    }
}
using Archivos;
using DatosDecod;
using DatosDecod48;
using Simulacion;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace P3
{
    public class NivelNADP
    {
        public double ias { get; set; } = double.NaN;

        public double tiempoNivel { get; set; } = double.NaN;
        public double altitudNivel { get; set; } = double.NaN;

        public double tiempoIAS { get; set; } = double.NaN;
        public double altitudIAS { get; set; } = double.NaN;

        public string estado { get; set; } = "SIN CRUCE OBSERVADO";

        public double retardoIAS =>
            double.IsFinite(tiempoIAS) &&
            double.IsFinite(tiempoNivel)
                ? tiempoIAS - tiempoNivel
                : double.NaN;
    }

    public class ResultadoNADP
    {
        public PlanVueloP3 plan { get; set; } = new PlanVueloP3();

        public NivelNADP nivel800 { get; set; } = new NivelNADP();
        public NivelNADP nivel3000 { get; set; } = new NivelNADP();

        public double diferenciaIAS { get; set; } = double.NaN;

        public double iasInicial { get; set; } = double.NaN;
        public double v2Adoptada { get; set; } = double.NaN;
        public double margen { get; set; } = 25.0;

        public double limiteIAS =>
            double.IsFinite(v2Adoptada)
                ? v2Adoptada + margen
                : double.NaN;

        public int muestrasV2 { get; set; }

        public string metodoV2 { get; set; } =
            "MEDIANA IAS 400-800 FT AAL MENOS 10 KT";

        public double tiempoSuperacion { get; set; } = double.NaN;
        public double alturaSuperacion { get; set; } = double.NaN;

        public string nadp { get; set; } = "NO EVALUABLE";
        public string estado { get; set; } = "DATOS INSUFICIENTES";
    }

    public static class AnalizadorNADP
    {
        // Límites de calidad elegidos para esta implementación.
        // No son umbrales oficiales del procedimiento NADP.
        private const double huecoMaximoSegundos = 12.0;
        private const double esperaMaximaIAS = 12.0;

        // Altitud QNH menos elevación del aeródromo = altura AAL.
        // AAL: sobre el nivel del aeródromo.
        private const double elevacionAerodromoFt = 14.0;

        // Hipótesis y tolerancias del estudio.
        private const double margenInicialSobreV2 = 10.0;
        private const double margenClasificacion = 25.0;
        private const double dispersionMaximaInicialKt = 20.0;
        private const double duracionMinimaSuperacionS = 8.0;
        private const int muestrasMinimasSuperacion = 3;

        public static List<ResultadoNADP> Analizar(
            IEnumerable<AvionSimulacion> aviones)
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
                    plan = avion.planVuelo,
                    margen = margenClasificacion
                };

                resultados.Add(resultado);

                double atot = avion.planVuelo.atot;

                if (!double.IsFinite(atot) ||
                    atot < 0 || atot >= 86400)
                {
                    resultado.estado = "ATOT NO VALIDO";
                    continue;
                }

                var datos = (
                    avion.mensajesRadarP3 ?? new List<Mensaje>())
                    .Where(m => m != null && m.categoria == 48)
                    .Select(m => m.tira)
                    .OfType<TiraDatosDecod048>()
                    .Where(d =>
                        double.IsFinite(d.TimeOfDay) &&
                        d.TimeOfDay >= atot &&
                        d.TimeOfDay < 86400 &&

                        d.FL != null &&
                        d.FL.V == 0 &&
                        double.IsFinite(d.FL.FL) &&

                        d.CommACAScapability != null &&
                        (d.CommACAScapability.STAT == 0 ||
                         d.CommACAScapability.STAT == 2) &&

                        double.IsFinite(d.altitudQNHFt) &&
                        AlturaAAL(d) >= 0 &&
                        AlturaAAL(d) <= 6000)

                    // Una misma hora no cuenta como varias muestras.
                    .GroupBy(d => d.TimeOfDay)
                    .Select(g =>
                        g.FirstOrDefault(d => double.IsFinite(ObtenerIAS(d)))
                        ?? g.First())
                    .OrderBy(d => d.TimeOfDay)
                    .ToList();

                if (datos.Count == 0)
                {
                    resultado.estado =
                        "SIN DETECCIONES VALIDAS CON ALTITUD QNH";
                    continue;
                }

                // BuscarNivel recibe altitudes QNH, no alturas AAL.
                resultado.nivel800 = BuscarNivel(
                    datos, 800 + elevacionAerodromoFt);

                resultado.nivel3000 = BuscarNivel(
                    datos, 3000 + elevacionAerodromoFt);

                if (double.IsFinite(resultado.nivel800.ias) &&
                    double.IsFinite(resultado.nivel3000.ias))
                {
                    resultado.diferenciaIAS =
                        resultado.nivel3000.ias -
                        resultado.nivel800.ias;
                }

                if (!AdoptarV2(datos, resultado, out var referencia))
                    continue;

                ClasificarPerfil(datos, referencia, resultado);
            }

            return resultados;
        }

        private static double AlturaAAL(TiraDatosDecod048 dato)
        {
            return dato.altitudQNHFt - elevacionAerodromoFt;
        }

        private static double ObtenerIAS(TiraDatosDecod048 dato)
        {
            double ias = dato.ModeS?.BDS60?.IAS ?? double.NaN;

            return double.IsFinite(ias) && ias > 0
                ? ias
                : double.NaN;
        }

        private static bool AdoptarV2(
            List<TiraDatosDecod048> datos,
            ResultadoNADP resultado,
            out TiraDatosDecod048 referencia)
        {
            referencia = null;

            // Solo usamos datos anteriores a la primera llegada a 800 ft:
            // así no mezclamos un ascenso posterior ni datos futuros.
            var iniciales = datos
                .TakeWhile(d => AlturaAAL(d) <= 800)
                .Where(d =>
                    AlturaAAL(d) >= 400 &&
                    double.IsFinite(ObtenerIAS(d)))
                .ToList();

            resultado.muestrasV2 = iniciales.Count;

            if (iniciales.Count < 3)
            {
                resultado.estado =
                    "V2 NO ESTIMABLE: MENOS DE 3 IAS ENTRE 400 Y 800 FT AAL";
                return false;
            }

            var primera = iniciales[0];
            var ultima = iniciales[iniciales.Count - 1];

            // Evitamos adoptar la referencia demasiado lejos de 800 ft.
            if (AlturaAAL(ultima) < 600 ||
                ultima.TimeOfDay - primera.TimeOfDay < 4)
            {
                resultado.estado =
                    "V2 NO ESTIMABLE: TRAMO INICIAL INSUFICIENTE";
                return false;
            }

            for (int i = 1; i < iniciales.Count; i++)
            {
                if (iniciales[i].TimeOfDay -
                    iniciales[i - 1].TimeOfDay > huecoMaximoSegundos)
                {
                    resultado.estado =
                        "V2 NO ESTIMABLE: HUECO EN LAS IAS INICIALES";
                    return false;
                }
            }

            var velocidades = iniciales
                .Select(ObtenerIAS)
                .OrderBy(v => v)
                .ToList();

            if (velocidades[velocidades.Count - 1] -
                velocidades[0] > dispersionMaximaInicialKt)
            {
                resultado.estado =
                    "V2 NO ESTIMABLE: IAS INICIAL POCO ESTABLE";
                return false;
            }

            int centro = velocidades.Count / 2;

            resultado.iasInicial = velocidades.Count % 2 == 0
                ? (velocidades[centro - 1] + velocidades[centro]) / 2.0
                : velocidades[centro];

            // Hipótesis del estudio: IAS inicial = V2 + 10 kt.
            resultado.v2Adoptada =
                resultado.iasInicial - margenInicialSobreV2;

            referencia = ultima;

            if (ObtenerIAS(referencia) > resultado.limiteIAS)
            {
                resultado.estado =
                    "LIMITE YA SUPERADO EN EL TRAMO DE REFERENCIA";
                return false;
            }

            return true;
        }

        private static void ClasificarPerfil(
            List<TiraDatosDecod048> datos,
            TiraDatosDecod048 referencia,
            ResultadoNADP resultado)
        {
            TiraDatosDecod048 anterior = referencia;
            TiraDatosDecod048 inicioSuperacion = null;

            int muestrasSuperacion = 0;
            double tiempoCruce = double.NaN;
            double alturaCruce = double.NaN;

            foreach (var actual in datos.Where(
                d => d.TimeOfDay > referencia.TimeOfDay))
            {
                double iasActual = ObtenerIAS(actual);

                if (!double.IsFinite(iasActual))
                    continue;

                double intervalo = actual.TimeOfDay - anterior.TimeOfDay;

                // Un hueco puede ocultar la aceleración.
                // No clasificamos utilizando solo los datos posteriores.
                if (intervalo > huecoMaximoSegundos)
                {
                    resultado.estado =
                        "HUECO DE IAS: NO SE PUEDE LOCALIZAR LA SUPERACION";
                    return;
                }

                if (AlturaAAL(actual) < AlturaAAL(anterior) - 100)
                {
                    resultado.estado =
                        "PERFIL NO ASCENDENTE: REVISAR";
                    return;
                }

                if (iasActual > resultado.limiteIAS)
                {
                    if (inicioSuperacion == null)
                    {
                        inicioSuperacion = actual;
                        muestrasSuperacion = 1;

                        double iasAnterior = ObtenerIAS(anterior);

                        // Interpolamos entre la última IAS <= límite
                        // y la primera IAS > límite.
                        double fraccion =
                            (resultado.limiteIAS - iasAnterior) /
                            (iasActual - iasAnterior);

                        fraccion = Math.Max(0, Math.Min(1, fraccion));

                        tiempoCruce =
                            anterior.TimeOfDay + fraccion * intervalo;

                        alturaCruce =
                            AlturaAAL(anterior) +
                            fraccion *
                            (AlturaAAL(actual) - AlturaAAL(anterior));
                    }
                    else
                    {
                        muestrasSuperacion++;
                    }

                    bool sostenida =
                        muestrasSuperacion >= muestrasMinimasSuperacion &&
                        actual.TimeOfDay - inicioSuperacion.TimeOfDay >=
                            duracionMinimaSuperacionS;

                    if (sostenida)
                    {
                        resultado.tiempoSuperacion = tiempoCruce;
                        resultado.alturaSuperacion = alturaCruce;

                        // Bandas de decisión del estudio.
                        // No son límites oficiales NADP.
                        if (alturaCruce >= 800 && alturaCruce <= 1500)
                        {
                            resultado.nadp = "NADP 2";
                            resultado.estado =
                                "ESTIMADO: SUPERACION TEMPRANA DE V2 + 25";
                        }
                        else if (alturaCruce >= 2500 && alturaCruce <= 3500)
                        {
                            resultado.nadp = "NADP 1";
                            resultado.estado =
                                "ESTIMADO: SUPERACION TARDIA DE V2 + 25";
                        }
                        else
                        {
                            resultado.estado =
                                "SUPERACION FUERA DE LAS BANDAS DEL ESTUDIO";
                        }

                        return;
                    }
                }
                else
                {
                    // Una superación aislada no sirve.
                    inicioSuperacion = null;
                    muestrasSuperacion = 0;
                }

                anterior = actual;
            }

            resultado.estado =
                "SIN SUPERACION SOSTENIDA OBSERVADA O CAPTURA INCOMPLETA";
        }

        private static NivelNADP BuscarNivel(
            List<TiraDatosDecod048> datos,
            double objetivo)
        {
            NivelNADP resultado = new NivelNADP();

            for (int i = 0; i < datos.Count; i++)
            {
                TiraDatosDecod048 actual = datos[i];

                bool nivelExactoInicial =
                    i == 0 &&
                    actual.altitudQNHFt == objetivo;

                bool cruceAscendente =
                    i > 0 &&
                    datos[i - 1].altitudQNHFt < objetivo &&
                    actual.altitudQNHFt >= objetivo;

                if (!nivelExactoInicial && !cruceAscendente)
                    continue;

                resultado.tiempoNivel = actual.TimeOfDay;
                resultado.altitudNivel = actual.altitudQNHFt;

                if (i > 0)
                {
                    double intervalo =
                        actual.TimeOfDay - datos[i - 1].TimeOfDay;

                    if (intervalo <= 0 ||
                        intervalo > huecoMaximoSegundos)
                    {
                        resultado.estado =
                            "HUECO EXCESIVO EN EL CRUCE";
                        return resultado;
                    }
                }

                // Primera IAS válida desde la detección del nivel.
                for (int j = i; j < datos.Count; j++)
                {
                    TiraDatosDecod048 muestra = datos[j];

                    double retardo =
                        muestra.TimeOfDay - actual.TimeOfDay;

                    if (retardo > esperaMaximaIAS)
                        break;

                    double ias =
                        muestra.ModeS?.BDS60?.IAS ?? double.NaN;

                    if (!double.IsFinite(ias) || ias <= 0)
                        continue;

                    resultado.ias = ias;
                    resultado.tiempoIAS = muestra.TimeOfDay;
                    resultado.altitudIAS = muestra.altitudQNHFt;

                    resultado.estado = j == i
                        ? "IAS EN DETECCION DEL NIVEL"
                        : "IAS VALIDA POSTERIOR";

                    return resultado;
                }

                resultado.estado =
                    "SIN IAS VALIDA EN LOS SIGUIENTES 12 S";

                return resultado;
            }

            // Si la captura comienza por encima del nivel,
            // no se inventa una muestra a ese nivel.
            return resultado;
        }

        public static void Exportar(
            string ruta,
            IEnumerable<ResultadoNADP> resultados)
        {
            string[] columnas =
            {
                "Callsign", "ATOT", "Pista", "SID", "Modelo", "Estela",

                "IAS800 kt",
                "Hora IAS800",
                "Altitud IAS800 ft",
                "Hora deteccion nivel800",
                "Altitud deteccion nivel800 ft",
                "Retardo IAS800 s",
                "Estado800",

                "IAS3000 kt",
                "Hora IAS3000",
                "Altitud IAS3000 ft",
                "Hora deteccion nivel3000",
                "Altitud deteccion nivel3000 ft",
                "Retardo IAS3000 s",
                "Estado3000",

               "Diferencia IAS kt",
                "IAS inicial adoptada kt",
                "V2 adoptada kt",
                "Metodo V2",
                "Muestras V2",
                "Margen kt",
                "Limite V2 mas margen kt",
                "Hora superacion limite",
                "Altura superacion limite ft AAL",
                "NADP",
                "Estado"
            };

            using StreamWriter escritor = new StreamWriter(
                ruta, false, new UTF8Encoding(true));

            EscribirFila(escritor, columnas);

            foreach (ResultadoNADP resultado in resultados)
            {
                List<string> valores = new List<string>
                {
                    ExportarResultadosP3.Texto(resultado.plan.indicativo),
                    ExportarResultadosP3.Hora(resultado.plan.atot),
                    ExportarResultadosP3.Texto(resultado.plan.pistaDespegue),
                    ExportarResultadosP3.Texto(resultado.plan.sidDetectada),
                    ExportarResultadosP3.Texto(resultado.plan.tipoAeronave),
                    ExportarResultadosP3.Texto(resultado.plan.estela)
                };

                AgregarNivel(valores, resultado.nivel800);
                AgregarNivel(valores, resultado.nivel3000);

                valores.Add(ExportarResultadosP3.Numero(resultado.diferenciaIAS));

                valores.Add(
                    ExportarResultadosP3.Numero(resultado.iasInicial));

                valores.Add(
                    ExportarResultadosP3.Numero(resultado.v2Adoptada));

                valores.Add(resultado.metodoV2);

                valores.Add(resultado.muestrasV2.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));

                valores.Add(
                    ExportarResultadosP3.Numero(resultado.margen));

                valores.Add(
                    ExportarResultadosP3.Numero(resultado.limiteIAS));

                valores.Add(
                    ExportarResultadosP3.Hora(resultado.tiempoSuperacion));

                valores.Add(
                    ExportarResultadosP3.Numero(resultado.alturaSuperacion));

                valores.Add(resultado.nadp);
                valores.Add(resultado.estado);

                EscribirFila(escritor, valores);
            }
        }

        private static void AgregarNivel(
            List<string> valores,
            NivelNADP nivel)
        {
            valores.Add(ExportarResultadosP3.Numero(nivel.ias));
            valores.Add(ExportarResultadosP3.Hora(nivel.tiempoIAS));
            valores.Add(ExportarResultadosP3.Numero(nivel.altitudIAS));

            valores.Add(ExportarResultadosP3.Hora(nivel.tiempoNivel));
            valores.Add(ExportarResultadosP3.Numero(nivel.altitudNivel));

            valores.Add(ExportarResultadosP3.Numero(nivel.retardoIAS));
            valores.Add(nivel.estado);
        }

        private static void EscribirFila(
            StreamWriter escritor,
            IEnumerable<string> valores)
        {
            // Entrecomillar todos los campos para proteger
            // separadores, comillas y saltos de línea.
            escritor.WriteLine(string.Join(
                ";",
                valores.Select(v =>
                    "\"" + (v ?? "").Replace("\"", "\"\"") + "\"")));
        }
    }
}
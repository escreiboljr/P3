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

        public string estado { get; set; } = "SIN CRUCE OBSERVADO";

        public double retardoIAS =>
            double.IsFinite(tiempoIAS) &&
            double.IsFinite(tiempoNivel)
                ? tiempoIAS - tiempoNivel
                : double.NaN;
        public double iasEnNivel { get; set; } = double.NaN;

        public string metodoIASEnNivel { get; set; } =
            "NO DISPONIBLE";

        public double tiempoIASNivelAnterior { get; set; } =
            double.NaN;

        public double tiempoIASNivelPosterior { get; set; } =
            double.NaN;
    }

    public class ResultadoNADP
    {
        public PlanVueloP3 plan { get; set; } = new PlanVueloP3();

        public NivelNADP nivel800 { get; set; } = new NivelNADP();
        public NivelNADP nivel3000 { get; set; } = new NivelNADP();

        public double diferenciaIAS { get; set; } = double.NaN;

        public double iasInicial { get; set; } = double.NaN;
        public double v2Adoptada { get; set; } = double.NaN;
        public double iasLlegada3000 { get; set; } = double.NaN;
        public double iasFinal3000 { get; set; } = double.NaN;

        public double incrementoPosterior { get; set; } = double.NaN;

        public int muestras3000 { get; set; }

        public double alturaUltimaMuestra800 { get; set; } = double.NaN;
        public double alturaUltimaMuestra3000 { get; set; } = double.NaN;
        public double tiempoCruceMargenS { get; set; } = double.NaN;

        public double tiempoAumentoPosteriorS { get; set; } = double.NaN;

        public double tiempoConfirmacionPosteriorS { get; set; } = double.NaN;

        public double incrementoConfirmado { get; set; } = double.NaN;
        public double iasPrimeraMuestra800 { get; set; } = double.NaN;

        public double iasUltimaMuestra800 { get; set; } = double.NaN;

        public double incrementoMuestras800 { get; set; } = double.NaN;

        public int muestrasV2 { get; set; }

        public string metodoV2 { get; set; } =
            "MEDIANA 5 IAS DESDE 800 FT AAL MENOS 10 KT";

        public string nadp { get; set; } = "NO EVALUABLE";
        public string estado { get; set; } = "DATOS INSUFICIENTES";
    }

    public static class AnalizadorNADP
    {
        private const double huecoMaximoIASEstadisticas = 20.0;
        public const string versionMetodo =
    "NADP_VENTANAS_AAL_1";
        private const double margenAntesATOT = 30;
        private const double cercaniaMaximaIASNivel = 6.0;

        private const double huecoMaximoSegundos = 12.5;
        private const double esperaMaximaIAS = 12.5;

        private const double elevacionAerodromoFt = 14.0;

        public const double margenInicialSobreV2 = 10.0;
        public const double umbralDiferenciaIAS = 25;
        public const double limiteIncrementoInicialKt = 25.0;

        private const int muestrasReferenciaIAS = 5;

        private const int muestrasPosterioresMinimas = 7;
        private const int muestrasPosterioresMaximas = 20;
        private const double ventanaPosteriorSegundos = 90.0;

        private const int muestrasConfirmacion = 3;
        private const double aumentoPosteriorRequeridoKt = 10.0;
        private const double aumentoMinimoPorMuestraKt = 5.0;

        public static List<ResultadoNADP> Analizar(
    IEnumerable<AvionSimulacion> aviones,
    Func<AvionSimulacion,
        List<MenuSimulacion.MuestraTrayectoriaP3>> obtenerTrayectoria)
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
                        AlturaAAL(d) <= 6000 && (d.TimeOfDay >= atot || AlturaAAL(d) <= 1500))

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

                // Alturas sobre el aeródromo: 800 y 3000 ft AAL.
                // Se utiliza el mismo cálculo que la clasificación NADP.
                resultado.nivel800 = BuscarNivel(datos, 800.0);

                resultado.nivel3000 = BuscarNivel(datos, 3000.0);

                AnalizarVentanas(datos, resultado);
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


        private static NivelNADP BuscarNivel(
    List<TiraDatosDecod048> datos,
    double alturaObjetivoAAL)
        {
            var resultado = new NivelNADP();

            if (datos == null ||
                datos.Count == 0 ||
                !double.IsFinite(alturaObjetivoAAL) ||
                alturaObjetivoAAL < 0)
            {
                resultado.estado =
                    "DATOS INSUFICIENTES PARA BUSCAR EL CRUCE";

                return resultado;
            }

            // Mismo método y límite de continuidad temporal
            // que utiliza AnalizarVentanas.
            double tiempoCruce = BuscarTiempoCruce(
                datos,
                alturaObjetivoAAL);

            if (!double.IsFinite(tiempoCruce))
            {
                resultado.estado =
                    "SIN CRUCE INTERPOLADO VALIDO";

                return resultado;
            }

            // Instante estimado del cruce exacto del nivel.
            resultado.tiempoNivel = tiempoCruce;

            // Altitud QNH correspondiente a la altura AAL objetivo.
            // Es un valor interpolado, no una detección original.
            resultado.altitudNivel =
                alturaObjetivoAAL + elevacionAerodromoFt;

            CalcularIASEnNivel(datos, resultado);

            // Buscar la primera IAS real disponible desde el cruce.
            // Los datos ya llegan ordenados cronológicamente.
            foreach (var deteccion in datos)
            {
                if (deteccion.TimeOfDay < tiempoCruce)
                    continue;

                double retardo =
                    deteccion.TimeOfDay - tiempoCruce;

                if (retardo > esperaMaximaIAS)
                    break;

                double ias = ObtenerIAS(deteccion);

                if (!double.IsFinite(ias))
                    continue;

                resultado.ias = ias;
                resultado.tiempoIAS = deteccion.TimeOfDay;
                resultado.altitudIAS = deteccion.altitudQNHFt;

                resultado.estado =
                    "IAS REAL DESDE CRUCE INTERPOLADO";

                return resultado;
            }

            resultado.estado =
                "CRUCE VALIDO, SIN IAS REAL EN LOS SIGUIENTES " +
                esperaMaximaIAS.ToString(
                    "0.###",
                    System.Globalization.CultureInfo.GetCultureInfo("es-ES")) +
                " S";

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
                "IAS en nivel800 kt",
                "Metodo IAS en nivel800",
                "Hora IAS anterior nivel800",
                "Hora IAS posterior nivel800",

                "IAS3000 kt",
                "Hora IAS3000",
                "Altitud IAS3000 ft",
                "Hora deteccion nivel3000",
                "Altitud deteccion nivel3000 ft",
                "Retardo IAS3000 s",
                "Estado3000",
                "IAS en nivel3000 kt",
                "Metodo IAS en nivel3000",
                "Hora IAS anterior nivel3000",
                "Hora IAS posterior nivel3000",

                "IAS base 5 muestras desde 800 kt",
                "V2 adoptada kt",
                "Muestras base800",
                "Metodo V2",
                "Altura ultima muestra base800 ft AAL",
                "IAS primera muestra base800 kt",
                "IAS ultima muestra base800 kt",
                "Incremento entre muestras base800 kt",
                "IAS llegada3000 interpolada kt",
                "Muestras desde3000",
                "Altura ultima muestra desde3000 ft AAL",
                "IAS final mediana ultimas3 kt",
                "Diferencia llegada3000 menos base800 kt",
                "Incremento posterior3000 kt",
                "Umbral diferencia IAS kt",
                "Tiempo superacion base800 mas umbral desde3000 s",
                "Tiempo primer alcance IAS3000 mas10 desde3000 s",
                "Tiempo confirmacion aumento posterior desde3000 s",
                "Incremento posterior confirmado kt",
                "NADP",
                "Estado",

                "Version metodo",
                "Margen IAS base sobre V2 kt",
                "Limite incremento muestras iniciales kt",
                "Hueco maximo entre muestras s",
                "Muestras base requeridas",
                "Muestras posteriores minimas",
                "Muestras posteriores maximas",
                "Ventana posterior maxima s",
                "Aumento posterior requerido kt",
                "Minimo por muestra confirmacion kt",
                "Muestras confirmacion posterior"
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

                valores.AddRange(new[]
                     {
                        ExportarResultadosP3.Numero(resultado.iasInicial),
                        ExportarResultadosP3.Numero(resultado.v2Adoptada),

                        resultado.muestrasV2.ToString(
                            System.Globalization.CultureInfo.InvariantCulture),

                        resultado.metodoV2,

                        ExportarResultadosP3.Numero(
                            resultado.alturaUltimaMuestra800),

                        ExportarResultadosP3.Numero(
                            resultado.iasPrimeraMuestra800),

                        ExportarResultadosP3.Numero(
                            resultado.iasUltimaMuestra800),

                        ExportarResultadosP3.Numero(
                            resultado.incrementoMuestras800),

                        ExportarResultadosP3.Numero(
                            resultado.iasLlegada3000),

                        resultado.muestras3000.ToString(
                            System.Globalization.CultureInfo.InvariantCulture),

                        ExportarResultadosP3.Numero(
                            resultado.alturaUltimaMuestra3000),

                        ExportarResultadosP3.Numero(
                            resultado.iasFinal3000),

                        ExportarResultadosP3.Numero(
                            resultado.diferenciaIAS),

                        ExportarResultadosP3.Numero(
                            resultado.incrementoPosterior),

                        ExportarResultadosP3.Numero(umbralDiferenciaIAS),

                        ExportarResultadosP3.Numero(
                            resultado.tiempoCruceMargenS),

                        ExportarResultadosP3.Numero(
                            resultado.tiempoAumentoPosteriorS),

                        ExportarResultadosP3.Numero(
                            resultado.tiempoConfirmacionPosteriorS),

                        ExportarResultadosP3.Numero(
                            resultado.incrementoConfirmado),

                        resultado.nadp,
                        resultado.estado,

                        versionMetodo,

                        ExportarResultadosP3.Numero(margenInicialSobreV2),
                        ExportarResultadosP3.Numero(limiteIncrementoInicialKt),
                        ExportarResultadosP3.Numero(huecoMaximoSegundos),

                        muestrasReferenciaIAS.ToString(
                            System.Globalization.CultureInfo.InvariantCulture),

                        muestrasPosterioresMinimas.ToString(
                            System.Globalization.CultureInfo.InvariantCulture),

                        muestrasPosterioresMaximas.ToString(
                            System.Globalization.CultureInfo.InvariantCulture),

                        ExportarResultadosP3.Numero(ventanaPosteriorSegundos),
                        ExportarResultadosP3.Numero(aumentoPosteriorRequeridoKt),
                        ExportarResultadosP3.Numero(aumentoMinimoPorMuestraKt),

                        muestrasConfirmacion.ToString(
                            System.Globalization.CultureInfo.InvariantCulture)
                      });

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
            valores.Add(
    ExportarResultadosP3.Numero(nivel.iasEnNivel));

            valores.Add(nivel.metodoIASEnNivel);

            valores.Add(
                ExportarResultadosP3.Hora(
                    nivel.tiempoIASNivelAnterior));

            valores.Add(
                ExportarResultadosP3.Hora(
                    nivel.tiempoIASNivelPosterior));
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

        private static void AnalizarVentanas(
     List<TiraDatosDecod048> datos,
     ResultadoNADP resultado)
        {
            resultado.nadp = "NO EVALUABLE";

            resultado.metodoV2 =
                $"MEDIANA {muestrasReferenciaIAS} IAS DESDE " +
                $"800 FT AAL MENOS {margenInicialSobreV2} KT";

            double tiempo800 = BuscarTiempoCruce(datos, 800);
            double tiempo3000 = BuscarTiempoCruce(datos, 3000);

            if (!double.IsFinite(tiempo800) ||
                !double.IsFinite(tiempo3000) ||
                tiempo3000 <= tiempo800)
            {
                resultado.estado =
                    "SIN CRUCES VALIDOS DE 800 Y 3000 FT";
                return;
            }

            var iasValidas = datos
                .Where(d => double.IsFinite(ObtenerIAS(d)))
                .OrderBy(d => d.TimeOfDay)
                .ToList();

            var iniciales = TomarMuestras(
                iasValidas,
                tiempo800,
                tiempo3000,
                muestrasReferenciaIAS);

            resultado.muestrasV2 = iniciales.Count;

            if (iniciales.Count > 0)
            {
                resultado.alturaUltimaMuestra800 =
                    AlturaAAL(iniciales[iniciales.Count - 1]);
            }

            if (iniciales.Count < muestrasReferenciaIAS)
            {
                resultado.estado =
                    $"MENOS DE {muestrasReferenciaIAS} IAS " +
                    "CONTINUAS DESDE 800 FT";
                return;
            }

            resultado.iasPrimeraMuestra800 =
                ObtenerIAS(iniciales[0]);

            resultado.iasUltimaMuestra800 =
                ObtenerIAS(iniciales[iniciales.Count - 1]);

            resultado.incrementoMuestras800 =
                resultado.iasUltimaMuestra800 -
                resultado.iasPrimeraMuestra800;

            resultado.iasInicial = Mediana(
                iniciales.Select(ObtenerIAS));

            resultado.v2Adoptada =
                resultado.iasInicial - margenInicialSobreV2;

            resultado.iasLlegada3000 = InterpolarIAS(
                iasValidas,
                tiempo3000);

            if (!double.IsFinite(resultado.iasLlegada3000))
            {
                resultado.estado =
                    "SIN IAS PROXIMAS AL CRUCE DE 3000 FT";
                return;
            }

            // Muestras posteriores con la misma continuidad temporal
            // que las iniciales.
            var posteriores = TomarMuestras(
                iasValidas,
                tiempo3000,
                tiempo3000 + ventanaPosteriorSegundos,
                muestrasPosterioresMaximas);

            resultado.muestras3000 = posteriores.Count;

            if (posteriores.Count > 0)
            {
                resultado.alturaUltimaMuestra3000 =
                    AlturaAAL(posteriores[posteriores.Count - 1]);
            }

            if (posteriores.Count < muestrasPosterioresMinimas)
            {
                resultado.estado =
                    $"MENOS DE {muestrasPosterioresMinimas} IAS " +
                    "CONTINUAS DESDE 3000 FT";
                return;
            }

            resultado.iasFinal3000 = Mediana(
                posteriores
                    .Skip(posteriores.Count - muestrasConfirmacion)
                    .Select(ObtenerIAS));

            resultado.diferenciaIAS =
                resultado.iasLlegada3000 - resultado.iasInicial;

            resultado.incrementoPosterior =
                resultado.iasFinal3000 - resultado.iasLlegada3000;

            // Primera superación de IAS base + umbral.
            resultado.tiempoCruceMargenS = TiempoHastaVelocidad(
                posteriores,
                tiempo3000,
                resultado.iasLlegada3000,
                resultado.iasInicial + umbralDiferenciaIAS,
                true);

            // Primer alcance del aumento posterior requerido.
            resultado.tiempoAumentoPosteriorS = TiempoHastaVelocidad(
                posteriores,
                tiempo3000,
                resultado.iasLlegada3000,
                resultado.iasLlegada3000 + aumentoPosteriorRequeridoKt,
                false);

            // Conservar el criterio actual:
            // empezar a confirmar cuando hay siete muestras disponibles.
            for (int cantidad = muestrasPosterioresMinimas;
                 cantidad <= posteriores.Count;
                 cantidad++)
            {
                var grupo = posteriores
                    .Skip(cantidad - muestrasConfirmacion)
                    .Take(muestrasConfirmacion)
                    .ToList();

                double incrementoGrupo =
                    Mediana(grupo.Select(ObtenerIAS)) -
                    resultado.iasLlegada3000;

                bool aumentoConfirmado =
                    incrementoGrupo >= aumentoPosteriorRequeridoKt &&
                    grupo.All(d =>
                        ObtenerIAS(d) >=
                        resultado.iasLlegada3000 +
                        aumentoMinimoPorMuestraKt);

                if (!aumentoConfirmado)
                    continue;

                resultado.tiempoConfirmacionPosteriorS =
                    grupo[grupo.Count - 1].TimeOfDay - tiempo3000;

                resultado.incrementoConfirmado = incrementoGrupo;
                break;
            }

            if (resultado.incrementoMuestras800 >
                limiteIncrementoInicialKt)
            {
                if (resultado.diferenciaIAS > umbralDiferenciaIAS)
                {
                    resultado.nadp = "NADP 2";

                    resultado.estado =
                        "ESTIMADO: ACELERACION ENTRE MUESTRAS INICIALES " +
                        $"Y DIFERENCIA AL LLEGAR A 3000 FT MAYOR DE " +
                        $"{umbralDiferenciaIAS} KT";
                }
                else
                {
                    resultado.nadp =
                        "NO CLARO, aceleracion entre muestras";

                    resultado.estado =
                        $"AUMENTO ENTRE MUESTRAS INICIALES MAYOR DE " +
                        $"{limiteIncrementoInicialKt} KT SIN SUPERAR " +
                        $"EL UMBRAL DE {umbralDiferenciaIAS} KT " +
                        "AL LLEGAR A 3000 FT";
                }

                return;
            }

            if (resultado.diferenciaIAS > umbralDiferenciaIAS)
            {
                resultado.nadp = "NADP 2";

                resultado.estado =
                    "ESTIMADO: DIFERENCIA AL LLEGAR A 3000 FT " +
                    $"MAYOR DE {umbralDiferenciaIAS} KT";

                return;
            }

            if (double.IsFinite(resultado.tiempoConfirmacionPosteriorS))
            {
                resultado.nadp = "NADP 1";

                resultado.estado =
                    $"ESTIMADO: DIFERENCIA HASTA {umbralDiferenciaIAS} KT " +
                    "Y AUMENTO POSTERIOR CONFIRMADO";

                return;
            }

            resultado.nadp = "NO CONCLUYENTE";

            resultado.estado =
                $"DIFERENCIA HASTA {umbralDiferenciaIAS} KT " +
                "SIN AUMENTO POSTERIOR CONFIRMADO";
        }

        private static double BuscarTiempoCruce(
            List<TiraDatosDecod048> datos,
            double alturaObjetivo)
        {
            for (int i = 0; i < datos.Count; i++)
            {
                var actual = datos[i];
                double alturaActual = AlturaAAL(actual);

                if (i == 0)
                {
                    if (alturaActual == alturaObjetivo)
                        return actual.TimeOfDay;

                    continue;
                }

                var anterior = datos[i - 1];
                double alturaAnterior = AlturaAAL(anterior);

                if (alturaAnterior >= alturaObjetivo ||
                    alturaActual < alturaObjetivo)
                {
                    continue;
                }

                double intervalo =
                    actual.TimeOfDay - anterior.TimeOfDay;

                if (intervalo <= 0 ||
                    intervalo > huecoMaximoSegundos)
                {
                    return double.NaN;
                }

                double fraccion =
                    (alturaObjetivo - alturaAnterior) /
                    (alturaActual - alturaAnterior);

                return anterior.TimeOfDay + fraccion * intervalo;
            }

            return double.NaN;
        }

        private static List<TiraDatosDecod048> TomarMuestras(
            List<TiraDatosDecod048> datos,
            double inicio,
            double fin,
            int cantidadMaxima)
        {
            var muestras = new List<TiraDatosDecod048>();
            double tiempoAnterior = inicio;

            foreach (var dato in datos)
            {
                if (dato.TimeOfDay < inicio)
                    continue;

                if (dato.TimeOfDay >= fin)
                    break;

                if (dato.TimeOfDay - tiempoAnterior >
                    huecoMaximoSegundos)
                {
                    break;
                }

                muestras.Add(dato);
                tiempoAnterior = dato.TimeOfDay;

                if (muestras.Count == cantidadMaxima)
                    break;
            }

            return muestras;
        }

        private static double InterpolarIAS(
            List<TiraDatosDecod048> datos,
            double tiempoObjetivo)
        {
            TiraDatosDecod048 anterior = null;

            foreach (var actual in datos)
            {
                if (actual.TimeOfDay == tiempoObjetivo)
                    return ObtenerIAS(actual);

                if (actual.TimeOfDay > tiempoObjetivo)
                {
                    if (anterior == null)
                        return double.NaN;

                    double intervalo =
                        actual.TimeOfDay - anterior.TimeOfDay;

                    if (intervalo <= 0 ||
                        intervalo > huecoMaximoSegundos)
                    {
                        return double.NaN;
                    }

                    double fraccion =
                        (tiempoObjetivo - anterior.TimeOfDay) / intervalo;

                    return ObtenerIAS(anterior) +
                        fraccion *
                        (ObtenerIAS(actual) - ObtenerIAS(anterior));
                }

                anterior = actual;
            }

            return double.NaN;
        }

        private static double Mediana(IEnumerable<double> valores)
        {
            var ordenados = valores.OrderBy(v => v).ToList();

            if (ordenados.Count == 0)
                return double.NaN;

            int centro = ordenados.Count / 2;

            return ordenados.Count % 2 == 0
                ? (ordenados[centro - 1] + ordenados[centro]) / 2.0
                : ordenados[centro];
        }


        private static void CalcularIASEnNivel(
            List<TiraDatosDecod048> datos,
            NivelNADP resultado)
        {
            double tiempo = resultado.tiempoNivel;

            if (!double.IsFinite(tiempo))
                return;

            var validas = datos
                .Where(d =>
                    double.IsFinite(d.TimeOfDay) &&
                    double.IsFinite(ObtenerIAS(d)))
                .GroupBy(d => d.TimeOfDay)
                .Select(g => g.First())
                .OrderBy(d => d.TimeOfDay)
                .ToList();

            if (validas.Count == 0)
            {
                resultado.metodoIASEnNivel =
                    "SIN IAS DISPONIBLES";

                return;
            }

            // Localizar la muestra más próxima.
            var cercana = validas
                .OrderBy(d =>
                    Math.Abs(d.TimeOfDay - tiempo))
                .First();

            double distanciaTemporal =
                Math.Abs(cercana.TimeOfDay - tiempo);

            // 1. Coincidencia con una detección original.
            if (distanciaTemporal < 0.001)
            {
                resultado.iasEnNivel =
                    ObtenerIAS(cercana);

                resultado.tiempoIASNivelAnterior =
                    cercana.TimeOfDay;

                resultado.tiempoIASNivelPosterior =
                    cercana.TimeOfDay;

                resultado.metodoIASEnNivel =
                    "MUESTRA ORIGINAL";

                return;
            }

            // 2. Buscar medidas a ambos lados del nivel.
            var anterior = validas.LastOrDefault(d =>
                d.TimeOfDay < tiempo);

            var posterior = validas.FirstOrDefault(d =>
                d.TimeOfDay > tiempo);

            resultado.tiempoIASNivelAnterior =
                anterior?.TimeOfDay ?? double.NaN;

            resultado.tiempoIASNivelPosterior =
                posterior?.TimeOfDay ?? double.NaN;

            if (anterior != null && posterior != null)
            {
                double intervalo =
                    posterior.TimeOfDay -
                    anterior.TimeOfDay;

                // Interpolación con un máximo de 12,5 segundos
                // entre las dos muestras.
                if (intervalo > 0 &&
                    intervalo <= huecoMaximoIASEstadisticas)
                {
                    double fraccion =
                        (tiempo - anterior.TimeOfDay) /
                        intervalo;

                    double iasAnterior =
                        ObtenerIAS(anterior);

                    double iasPosterior =
                        ObtenerIAS(posterior);

                    resultado.iasEnNivel =
                        iasAnterior +
                        fraccion *
                        (iasPosterior - iasAnterior);

                    resultado.metodoIASEnNivel =
                        intervalo <= huecoMaximoSegundos
                            ? "INTERPOLACION LINEAL"
                            : "INTERPOLACION BAJA PRECISION";

                    return;
                }
            }

            // 3. Si no podemos interpolar, admitir una
            // muestra próxima como aproximación.
            if (distanciaTemporal <= cercaniaMaximaIASNivel)
            {
                resultado.iasEnNivel =
                    ObtenerIAS(cercana);

                resultado.tiempoIASNivelAnterior =
                    cercana.TimeOfDay;

                resultado.tiempoIASNivelPosterior =
                    cercana.TimeOfDay;

                resultado.metodoIASEnNivel =
                    "MUESTRA CERCANA";

                return;
            }

            resultado.metodoIASEnNivel =
                "IAS DEMASIADO ALEJADA DEL NIVEL";
        }


        private static double TiempoHastaVelocidad(
    List<TiraDatosDecod048> muestras,
    double tiempoInicio,
    double iasInicio,
    double objetivo,
    bool exigirSuperacion)
        {
            bool Cumple(double velocidad)
            {
                return exigirSuperacion
                    ? velocidad > objetivo
                    : velocidad >= objetivo;
            }

            if (Cumple(iasInicio))
                return 0.0;

            double tiempoAnterior = tiempoInicio;
            double iasAnterior = iasInicio;

            foreach (var muestra in muestras)
            {
                double tiempoActual = muestra.TimeOfDay;
                double iasActual = ObtenerIAS(muestra);

                if (!double.IsFinite(iasActual) ||
                    tiempoActual < tiempoAnterior)
                {
                    continue;
                }

                double intervalo = tiempoActual - tiempoAnterior;

                if (intervalo > huecoMaximoSegundos)
                    return double.NaN;

                if (Cumple(iasActual))
                {
                    double tiempoCruce = tiempoActual;

                    if (intervalo > 0 && iasActual > iasAnterior)
                    {
                        double fraccion =
                            (objetivo - iasAnterior) /
                            (iasActual - iasAnterior);

                        fraccion = Math.Max(0.0, Math.Min(1.0, fraccion));

                        tiempoCruce =
                            tiempoAnterior + fraccion * intervalo;
                    }

                    return Math.Max(0.0, tiempoCruce - tiempoInicio);
                }

                tiempoAnterior = tiempoActual;
                iasAnterior = iasActual;
            }

            return double.NaN;
        }
    }
}
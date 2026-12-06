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

        public double limiteIAS =>
            double.IsFinite(v2Adoptada)
                ? v2Adoptada + margen
                : double.NaN;

        public int muestrasV2 { get; set; }

        public string metodoV2 { get; set; } =
            "MEDIA 5 IAS DESDE 800 FT AAL MENOS 10 KT";

        public double tiempoSuperacion { get; set; } = double.NaN;
        public double alturaSuperacion { get; set; } = double.NaN;

        public string nadp { get; set; } = "NO EVALUABLE";
        public string estado { get; set; } = "DATOS INSUFICIENTES";
    }

    public static class AnalizadorNADP
    {
        // Límites de calidad elegidos para esta implementación.
        // No son umbrales oficiales del procedimiento NADP.
        private const double huecoMaximoSegundos = 12.5;
        private const double esperaMaximaIAS = 12.5;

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

                var muestras = obtenerTrayectoria(avion);

                resultado.nivel800 = BuscarNivel(
                    datos, muestras, 800 + elevacionAerodromoFt);

                resultado.nivel3000 = BuscarNivel(
                    datos, muestras, 3000 + elevacionAerodromoFt);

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
     List<MenuSimulacion.MuestraTrayectoriaP3> muestras,
     double objetivo)
        {
            NivelNADP resultado = new NivelNADP();

            for (int i = 1; i < muestras.Count; i++)
            {
                var anterior = muestras[i - 1];
                var actual = muestras[i];

                // Comprobar que las altitudes son válidas
                if (!anterior.altitudValida ||
                    !actual.altitudValida)
                    continue;

                // Comprobar la continuidad temporal
                if (actual.tiempo - anterior.tiempo > 1.001)
                    continue;

                // Buscar el cruce ascendente del nivel
                if (anterior.altitud >= objetivo ||
                    actual.altitud < objetivo)
                    continue;

                // Comprobar las detecciones QNH originales
                var radarAnterior = datos.LastOrDefault(d =>
                    d.TimeOfDay <= anterior.tiempo);

                var radarPosterior = datos.FirstOrDefault(d =>
                    d.TimeOfDay >= actual.tiempo);

                if (radarAnterior == null ||
                    radarPosterior == null)
                    continue;

                if (radarPosterior.TimeOfDay -
                    radarAnterior.TimeOfDay > huecoMaximoSegundos)
                    continue;

                if (radarAnterior.altitudQNHFt >= objetivo ||
                    radarPosterior.altitudQNHFt < objetivo)
                    continue;

                // Guardar el cruce del nivel
                resultado.tiempoNivel = actual.tiempo;
                resultado.altitudNivel = actual.altitud;

                // Buscar una IAS real posterior al cruce
                foreach (var deteccion in datos)
                {
                    if (deteccion.TimeOfDay < actual.tiempo)
                        continue;

                    double retardo =
                        deteccion.TimeOfDay - actual.tiempo;

                    if (retardo > esperaMaximaIAS)
                        break;

                    double ias = ObtenerIAS(deteccion);

                    if (!double.IsFinite(ias))
                        continue;

                    resultado.ias = ias;
                    resultado.tiempoIAS = deteccion.TimeOfDay;
                    resultado.altitudIAS = deteccion.altitudQNHFt;

                    resultado.estado =
                        "IAS REAL TRAS CRUCE INTERPOLADO";

                    return resultado;
                }

                resultado.estado =
                    "SIN IAS VALIDA EN LOS SIGUIENTES 12 S";

                return resultado;
            }

            resultado.estado =
                "SIN CRUCE INTERPOLADO VALIDO";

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

                "IAS base 5 muestras desde800 kt",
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
                "Tiempo cruce base800 mas40 desde3000 s",
                "Tiempo primer alcance IAS3000 mas10 desde3000 s",
                "Tiempo confirmacion aumento posterior desde3000 s",
                "Incremento posterior confirmado kt",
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
                        resultado.estado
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

        private const double umbralDiferenciaIAS = 40.0;

        private static void AnalizarVentanas(
    List<TiraDatosDecod048> datos,
    ResultadoNADP resultado)
        {
            resultado.nadp = "NO EVALUABLE";

            resultado.metodoV2 =
                "MEDIANA 5 IAS DESDE 800 FT AAL MENOS 10 KT";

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

            // Cinco IAS desde el cruce de 800 ft,
            // siempre anteriores al cruce de 3000 ft.
            var iniciales = TomarMuestras(
                iasValidas,
                tiempo800,
                tiempo3000,
                5);

            resultado.muestrasV2 = iniciales.Count;

            if (iniciales.Count > 0)
            {
                resultado.alturaUltimaMuestra800 =
                    AlturaAAL(iniciales[iniciales.Count - 1]);
            }

            if (iniciales.Count < 5)
            {
                resultado.estado =
                    "MENOS DE 5 IAS CONTINUAS DESDE 800 FT";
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
                resultado.iasInicial - 10.0;

            // IAS estimada en el instante del cruce de 3000 ft.
            resultado.iasLlegada3000 = InterpolarIAS(
                iasValidas,
                tiempo3000);

            if (!double.IsFinite(resultado.iasLlegada3000))
            {
                resultado.estado =
                    "SIN IAS PROXIMAS AL CRUCE DE 3000 FT";
                return;
            }

            // Hasta veinte IAS durante los 90 s posteriores.
            // TomarMuestras utiliza el límite de huecos de 16,1 s.
            var posteriores = TomarMuestras(
                iasValidas,
                tiempo3000,
                tiempo3000 + 90.0,
                20);

            resultado.muestras3000 = posteriores.Count;

            if (posteriores.Count > 0)
            {
                resultado.alturaUltimaMuestra3000 =
                    AlturaAAL(posteriores[posteriores.Count - 1]);
            }

            if (posteriores.Count < 7)
            {
                resultado.estado =
                    "MENOS DE 7 IAS CONTINUAS DESDE 3000 FT";
                return;
            }

            // Resumen del final de toda la ventana observada.
            resultado.iasFinal3000 = Mediana(
                posteriores
                    .Skip(posteriores.Count - 3)
                    .Select(ObtenerIAS));

            resultado.diferenciaIAS =
                resultado.iasLlegada3000 - resultado.iasInicial;

            resultado.incrementoPosterior =
                resultado.iasFinal3000 - resultado.iasLlegada3000;

            // Tiempo hasta superar la velocidad inicial + 40 kt.
            // Si ya estaba superada al cruzar 3000 ft, devuelve 0.
            resultado.tiempoCruceMargenS = TiempoHastaVelocidad(
                posteriores,
                tiempo3000,
                resultado.iasLlegada3000,
                resultado.iasInicial + umbralDiferenciaIAS,
                true);

            // Primera llegada a IAS de cruce de 3000 ft + 10 kt.
            // Este primer alcance puede ser aislado; por eso
            // exportamos por separado el tiempo de confirmación.
            resultado.tiempoAumentoPosteriorS = TiempoHastaVelocidad(
                posteriores,
                tiempo3000,
                resultado.iasLlegada3000,
                resultado.iasLlegada3000 + 10.0,
                false);

            // Desde que disponemos de siete muestras, revisar
            // cada grupo de las tres últimas.
            // Así no dependemos únicamente del final de la ventana.
            for (int cantidad = 7;
                 cantidad <= posteriores.Count;
                 cantidad++)
            {
                var grupo = posteriores
                    .Skip(cantidad - 3)
                    .Take(3)
                    .ToList();

                double incrementoGrupo =
                    Mediana(grupo.Select(ObtenerIAS)) -
                    resultado.iasLlegada3000;

                bool aumentoConfirmado =
                    incrementoGrupo >= 10.0 &&
                    grupo.All(d =>
                        ObtenerIAS(d) >=
                        resultado.iasLlegada3000 + 5.0);

                if (!aumentoConfirmado)
                    continue;

                resultado.tiempoConfirmacionPosteriorS =
                    grupo[grupo.Count - 1].TimeOfDay - tiempo3000;

                resultado.incrementoConfirmado = incrementoGrupo;
                break;
            }

            // Comprobar si la referencia inicial ya incluye aceleración.
            if (resultado.incrementoMuestras800 > 25.0)
            {
                if (resultado.diferenciaIAS > umbralDiferenciaIAS)
                {
                    resultado.nadp = "NADP 2";
                    resultado.estado =
                        "ESTIMADO: ACELERACION ENTRE MUESTRAS INICIALES " +
                        "Y DIFERENCIA AL LLEGAR A 3000 FT MAYOR DE 40 KT";
                }
                else
                {
                    resultado.nadp =
                        "NO CLARO, aceleracion entre muestras";

                    resultado.estado =
                        "AUMENTO ENTRE MUESTRAS INICIALES MAYOR DE 25 KT " +
                        "SIN SUPERAR EL UMBRAL DE 40 KT AL LLEGAR A 3000 FT";
                }

                return;
            }

            if (resultado.diferenciaIAS > umbralDiferenciaIAS)
            {
                resultado.nadp = "NADP 2";
                resultado.estado =
                    "ESTIMADO: DIFERENCIA AL LLEGAR A 3000 FT MAYOR DE 40 KT";
                return;
            }

            if (double.IsFinite(resultado.tiempoConfirmacionPosteriorS))
            {
                resultado.nadp = "NADP 1";
                resultado.estado =
                    "ESTIMADO: DIFERENCIA HASTA 40 KT Y AUMENTO POSTERIOR CONFIRMADO";
                return;
            }

            resultado.nadp = "NO CONCLUYENTE";
            resultado.estado =
                "DIFERENCIA HASTA 40 KT SIN AUMENTO POSTERIOR CONFIRMADO";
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
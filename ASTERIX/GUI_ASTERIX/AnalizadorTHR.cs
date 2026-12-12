using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MultiCAT6.Utils;
using Archivos;
using DatosDecod;
using Simulacion;

namespace P3
{
    public class ZonaTHR
    {
        public string pistaDespegue { get; set; } = "";
        public string umbralSobrevolado { get; set; } = "";

        public double centroLatitud { get; set; }
        public double centroLongitud { get; set; }

        public double centroX { get; set; }
        public double centroY { get; set; }

        // Vector unitario orientado en el sentido del despegue.
        public double ejeX { get; set; }
        public double ejeY { get; set; }

        public double longitudMetros { get; set; }
        public double anchuraMetros { get; set; }

        public List<(
            double latitud,
            double longitud,
            double x,
            double y)> vertices
        { get; } = new();
    }

    public class ResultadoTHR
    {
        public string origenQNH { get; set; } = "N/A";

        public double qnhAnterior { get; set; } = double.NaN;

        public double qnhPosterior { get; set; } = double.NaN;
        public PlanVueloP3 plan { get; set; } = new PlanVueloP3();

        public bool? pasaPorTHR { get; set; }

        public string estado { get; set; } = "SIN ANALIZAR";
        public string metodoPaso { get; set; } = "N/A";
        public string umbralSobrevolado { get; set; } = "N/A";

        public int muestrasPosicion { get; set; }
        public int muestrasDentroFiltro { get; set; }

        public double tiempoPaso { get; set; } = double.NaN;
        public double tiempoPosicionAnterior { get; set; } = double.NaN;
        public double tiempoPosicionPosterior { get; set; } = double.NaN;

        public double latitud { get; set; } = double.NaN;
        public double longitud { get; set; } = double.NaN;

        public double x { get; set; } = double.NaN;
        public double y { get; set; } = double.NaN;

        public double distanciaLongitudinal { get; set; } = double.NaN;
        public double distanciaLateral { get; set; } = double.NaN;

        public double ias { get; set; } = double.NaN;
        public string metodoIAS { get; set; } = "N/A";

        public double tiempoIASAnterior { get; set; } = double.NaN;
        public double tiempoIASPosterior { get; set; } = double.NaN;

        public double altitudQNH { get; set; } = double.NaN;
        public string metodoAltitud { get; set; } = "N/A";

        public double tiempoAltitudAnterior { get; set; } = double.NaN;
        public double tiempoAltitudPosterior { get; set; } = double.NaN;
        public bool? giroPrevioSinPaso { get; set; }

        public string metodoGiroPrevio { get; set; } = "NO EVALUADO";

        public double tiempoAnteriorGiro { get; set; } = double.NaN;
        public double tiempoPosteriorGiro { get; set; } = double.NaN;
        public double tiempoConfirmacionGiro { get; set; } = double.NaN;

        public double tiempoSalidaCorredor { get; set; } = double.NaN;

        public double longitudinalSalidaCorredor { get; set; } = double.NaN;
        public double lateralSalidaCorredor { get; set; } = double.NaN;

        public double cambioDerrotaGiro { get; set; } = double.NaN;
        // True: cruce del plano dentro del filtro confirmado.
        // False: no hubo paso por el filtro en el tramo evaluado.
        // Null: no se puede determinar el paso por el plano.
        public bool? pasoPorPlanoTHR
        {
            get
            {
                if (pasaPorTHR == true)
                {
                    if (string.Equals(
                        metodoPaso,
                        "INTERPOLACION EN PLANO DEL UMBRAL",
                        StringComparison.Ordinal))
                    {
                        return true;
                    }

                    // Pasar por el rectángulo no demuestra
                    // haber cruzado el plano del umbral dentro de él.
                    return null;
                }

                if (pasaPorTHR == false)
                    return false;

                return null;
            }
        }

        public string tipoMedidaTHR
        {
            get
            {
                if (pasaPorTHR == true)
                {
                    return pasoPorPlanoTHR == true
                        ? "PLANO THR"
                        : "FILTRO GEOGRAFICO";
                }

                if (giroPrevioSinPaso == true)
                    return "GIRO PREVIO SIN PASO";

                if (pasaPorTHR == false)
                    return "SIN PASO OBSERVADO";

                return "DATOS INSUFICIENTES";
            }
        }

        // Duración del intervalo de posiciones utilizado.
        // Cero cuando se utiliza una muestra original.
        public double intervaloPosicionPaso
        {
            get
            {
                if (!double.IsFinite(tiempoPosicionAnterior) ||
                    !double.IsFinite(tiempoPosicionPosterior) ||
                    tiempoPosicionPosterior < tiempoPosicionAnterior)
                {
                    return double.NaN;
                }

                return tiempoPosicionPosterior -
                       tiempoPosicionAnterior;
            }
        }
    }

    public static class AnalizadorTHR
    {
        // Criterios iniciales para confirmar un giro que evita el filtro.
        private const double margenInteriorCorredorTHR = 5.0;
        private const double margenExteriorCorredorTHR = 10.0;
        private const double margenAntesFiltroTHR = 5.0;

        private const double alejamientoConfirmacionTHR = 10.0;
        private const double desplazamientoMinimoGiroTHR = 25.0;

        private const double desviacionInicialGiroTHR = 3.0;
        private const double desviacionConfirmadaGiroTHR = 5.0;
        private const double cambioMinimoDerrotaTHR = 3.0;

        private const double velocidadAngularMaximaGiroTHR = 6.0;

        // Control de saltos de posición: metros por segundo.
        private const double velocidadMaximaPosicionTHR = 350.0;
        // Coordenadas indicadas en el enunciado.
        private const double latitudTHR24L =
            41.0 + 17.0 / 60.0 + 31.99 / 3600.0;

        private const double longitudTHR24L =
            2.0 + 6.0 / 60.0 + 11.81 / 3600.0;

        private const double latitudTHR06R =
            41.0 + 16.0 / 60.0 + 56.32 / 3600.0;

        private const double longitudTHR06R =
            2.0 + 4.0 / 60.0 + 27.66 / 3600.0;

        public static List<ZonaTHR> DefinirPoligonos(
            double longitudFiltroMetros = 600.0,
            double anchuraFiltroMetros = 150.0)
        {
            if (!double.IsFinite(longitudFiltroMetros) ||
                longitudFiltroMetros <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(longitudFiltroMetros),
                    "La longitud debe ser finita y mayor que cero.");
            }

            if (!double.IsFinite(anchuraFiltroMetros) ||
                anchuraFiltroMetros <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(anchuraFiltroMetros),
                    "La anchura debe ser finita y mayor que cero.");
            }

            var proyeccion = CrearProyeccionTHR();

            var thr24L = Proyectar(
                latitudTHR24L,
                longitudTHR24L,
                proyeccion);

            var thr06R = Proyectar(
                latitudTHR06R,
                longitudTHR06R,
                proyeccion);

            // Eje de la pista en sentido de despegue 24L:
            // desde THR 24L hacia THR 06R / DER 24L.
            double dx = thr06R.x - thr24L.x;
            double dy = thr06R.y - thr24L.y;

            double longitudEje = Math.Sqrt(dx * dx + dy * dy);

            if (!double.IsFinite(longitudEje) ||
                longitudEje <= 0)
            {
                throw new InvalidOperationException(
                    "No se ha podido calcular el eje de pista.");
            }

            double ux = dx / longitudEje;
            double uy = dy / longitudEje;

            var zona24L = CrearZona(
                pistaDespegue: "24L",
                umbralSobrevolado: "06R / DER 24L",
                centroLatitud: latitudTHR06R,
                centroLongitud: longitudTHR06R,
                centroX: thr06R.x,
                centroY: thr06R.y,
                ejeX: ux,
                ejeY: uy,
                longitudMetros: longitudFiltroMetros,
                anchuraMetros: anchuraFiltroMetros,
                proyeccion: proyeccion);

            // Para el despegue 06R, el sentido es el contrario
            // y la zona se sitúa en THR 24L / DER 06R.
            var zona06R = CrearZona(
                pistaDespegue: "06R",
                umbralSobrevolado: "24L / DER 06R",
                centroLatitud: latitudTHR24L,
                centroLongitud: longitudTHR24L,
                centroX: thr24L.x,
                centroY: thr24L.y,
                ejeX: -ux,
                ejeY: -uy,
                longitudMetros: longitudFiltroMetros,
                anchuraMetros: anchuraFiltroMetros,
                proyeccion: proyeccion);

            return new List<ZonaTHR>
            {
                zona24L,
                zona06R
            };
        }

        private static ZonaTHR CrearZona(
            string pistaDespegue,
            string umbralSobrevolado,
            double centroLatitud,
            double centroLongitud,
            double centroX,
            double centroY,
            double ejeX,
            double ejeY,
            double longitudMetros,
            double anchuraMetros,
            GeoUtils proyeccion)
        {
            var zona = new ZonaTHR
            {
                pistaDespegue = pistaDespegue,
                umbralSobrevolado = umbralSobrevolado,

                centroLatitud = centroLatitud,
                centroLongitud = centroLongitud,

                centroX = centroX,
                centroY = centroY,

                ejeX = ejeX,
                ejeY = ejeY,

                longitudMetros = longitudMetros,
                anchuraMetros = anchuraMetros
            };

            double semilongitud = longitudMetros / 2.0;
            double semianchura = anchuraMetros / 2.0;

            // Vector perpendicular al eje.
            double perpendicularX = -ejeY;
            double perpendicularY = ejeX;

            // Orden consecutivo alrededor del rectángulo.
            var desplazamientos = new[]
            {
                (longitudinal: -semilongitud, lateral: -semianchura),
                (longitudinal:  semilongitud, lateral: -semianchura),
                (longitudinal:  semilongitud, lateral:  semianchura),
                (longitudinal: -semilongitud, lateral:  semianchura)
            };

            foreach (var desplazamiento in desplazamientos)
            {
                double x =
                    centroX +
                    desplazamiento.longitudinal * ejeX +
                    desplazamiento.lateral * perpendicularX;

                double y =
                    centroY +
                    desplazamiento.longitudinal * ejeY +
                    desplazamiento.lateral * perpendicularY;

                var geografica = Desproyectar(x, y, proyeccion);

                zona.vertices.Add((
                    geografica.latitud,
                    geografica.longitud,
                    x,
                    y));
            }

            return zona;
        }

        private static GeoUtils CrearProyeccionTHR()
        {
            // Mismo centro de proyección utilizado en P3.
            double latitudCentro =
                41.0 + 6.0 / 60.0 + 56.56 / 3600.0;

            double longitudCentro =
                1.0 + 41.0 / 60.0 + 33.01 / 3600.0;

            var centro = new CoordinatesWGS84(
                latitudCentro * GeoUtils.DEGS2RADS,
                longitudCentro * GeoUtils.DEGS2RADS,
                0.0);

            return new GeoUtils(
                Math.Sqrt(0.00669437999013),
                6378137.0,
                centro);
        }

        private static (double x, double y) Proyectar(
            double latitud,
            double longitud,
            GeoUtils proyeccion)
        {
            var geografica = new CoordinatesWGS84(
                latitud * GeoUtils.DEGS2RADS,
                longitud * GeoUtils.DEGS2RADS,
                0.0);

            var geocentrica =
                proyeccion.change_geodesic2geocentric(geografica);

            var cartesiana =
                proyeccion.change_geocentric2system_cartesian(
                    geocentrica);

            var estereografica =
                proyeccion.change_system_cartesian2stereographic(
                    cartesiana);

            return (estereografica.U, estereografica.V);
        }

        private static (
            double latitud,
            double longitud) Desproyectar(
                double x,
                double y,
                GeoUtils proyeccion)
        {
            var estereografica = new CoordinatesUVH
            {
                U = x,
                V = y,
                Height = 0.0
            };

            var cartesiana =
                proyeccion.change_stereographic2system_cartesian(
                    estereografica);

            var geocentrica =
                proyeccion.change_system_cartesian2geocentric(
                    cartesiana);

            var geografica =
                proyeccion.change_geocentric2geodesic(
                    geocentrica);

            double latitud =
                geografica.Lat / GeoUtils.DEGS2RADS;

            double longitud =
                geografica.Lon / GeoUtils.DEGS2RADS;

            if (!double.IsFinite(latitud) ||
                !double.IsFinite(longitud))
            {
                throw new InvalidOperationException(
                    "No se han podido obtener los vertices del poligono.");
            }

            return (latitud, longitud);
        }

        public static void ExportarPoligonos(
            string ruta,
            IEnumerable<ZonaTHR> zonas)
        {
            ArgumentNullException.ThrowIfNull(zonas);

            var cultura = CultureInfo.GetCultureInfo("es-ES");

            string Numero(double valor, int decimales)
            {
                return valor.ToString(
                    "F" + decimales,
                    cultura);
            }

            using var escritor = new StreamWriter(
                ruta,
                false,
                new UTF8Encoding(true));

            void Escribir(params string[] valores)
            {
                escritor.WriteLine(string.Join(
                    ";",
                    valores.Select(v =>
                        "\"" + (v ?? "").Replace("\"", "\"\"") + "\"")));
            }

            Escribir(
                "Pista despegue",
                "Umbral sobrevolado",
                "Vertice",
                "Latitud",
                "Longitud",
                "X m",
                "Y m",
                "Longitud filtro m",
                "Anchura filtro m",
                "Latitud centro",
                "Longitud centro");

            foreach (var zona in zonas)
            {
                for (int i = 0; i < zona.vertices.Count; i++)
                {
                    var vertice = zona.vertices[i];

                    Escribir(
                        zona.pistaDespegue,
                        zona.umbralSobrevolado,
                        (i + 1).ToString(
                            CultureInfo.InvariantCulture),
                        Numero(vertice.latitud, 8),
                        Numero(vertice.longitud, 8),
                        Numero(vertice.x, 3),
                        Numero(vertice.y, 3),
                        Numero(zona.longitudMetros, 3),
                        Numero(zona.anchuraMetros, 3),
                        Numero(zona.centroLatitud, 8),
                        Numero(zona.centroLongitud, 8));
                }
            }
        }

        private const double huecoMaximoTHR = 12.5;

        // Si no es posible interpolar un dato, se admite una muestra
        // original próxima, identificándola expresamente en el CSV.
        private const double cercaniaMaximaDatoTHR = 4.5;
        private const double cercaniaMaximaIASTHR = 6.0;

        public static List<ResultadoTHR> Analizar(
            IEnumerable<AvionSimulacion> aviones,
            IEnumerable<ZonaTHR> zonas)
        {
            ArgumentNullException.ThrowIfNull(aviones);
            ArgumentNullException.ThrowIfNull(zonas);

            var zonasPorPista = zonas.ToDictionary(
                z => z.pistaDespegue.Trim(),
                StringComparer.OrdinalIgnoreCase);

            var proyeccion = CrearProyeccionTHR();

            var resultados = new List<ResultadoTHR>();

            var vuelos = aviones
                .Where(a =>
                    a != null &&
                    a.planVuelo != null &&
                    zonasPorPista.ContainsKey(
                        a.planVuelo.pistaDespegue?.Trim() ?? ""))
                .OrderBy(a => a.planVuelo.atot);

            foreach (var avion in vuelos)
            {
                var resultado = new ResultadoTHR
                {
                    plan = avion.planVuelo
                };

                resultados.Add(resultado);

                var zona = zonasPorPista[
                    avion.planVuelo.pistaDespegue.Trim()];

                resultado.umbralSobrevolado = zona.umbralSobrevolado;

                double atot = avion.planVuelo.atot;

                if (!double.IsFinite(atot) || atot < 0)
                {
                    resultado.estado = "DATOS INSUFICIENTES: ATOT NO VALIDO";
                    continue;
                }

                // Todas las detecciones radar asociadas al vuelo.
                var datosRadar = (
                    avion.mensajesRadarP3 ?? new List<Mensaje>())
                    .Where(m => m != null && m.categoria == 48)
                    .Select(m => m.tira)
                    .OfType<TiraDatosDecod048>()
                    .Where(d =>
                        double.IsFinite(d.TimeOfDay) &&
                        d.TimeOfDay >= atot - 6.0)
                    .OrderBy(d => d.TimeOfDay)
                    .ToList();

                // Detecciones utilizadas para calcular la trayectoria
                // y confirmar el paso por el THR.
                var datos = datosRadar
                    .Where(d =>
                        d.TimeOfDay >= atot &&
                        d.CommACAScapability != null &&
                        (d.CommACAScapability.STAT == 0 ||
                         d.CommACAScapability.STAT == 2))
                    .ToList();

                var posiciones = new List<(
                    double tiempo,
                    double latitud,
                    double longitud,
                    double s,
                    double q)>();

                var datosPosicion = datos
                    .Where(d =>
                        d.PositionCorrectedLatLonAlt != null &&
                        d.PositionCorrectedLatLonAlt.Count >= 2 &&
                        double.IsFinite(d.PositionCorrectedLatLonAlt[0]) &&
                        double.IsFinite(d.PositionCorrectedLatLonAlt[1]) &&
                        d.PositionCorrectedLatLonAlt[0] >= -90 &&
                        d.PositionCorrectedLatLonAlt[0] <= 90 &&
                        d.PositionCorrectedLatLonAlt[1] >= -180 &&
                        d.PositionCorrectedLatLonAlt[1] <= 180)
                    .GroupBy(d => d.TimeOfDay)
                    .Select(g => g.First());

                foreach (var dato in datosPosicion)
                {
                    double latitud = dato.PositionCorrectedLatLonAlt[0];
                    double longitud = dato.PositionCorrectedLatLonAlt[1];

                    var punto = Proyectar(
                        latitud,
                        longitud,
                        proyeccion);

                    if (!double.IsFinite(punto.x) ||
                        !double.IsFinite(punto.y))
                    {
                        continue;
                    }

                    double dx = punto.x - zona.centroX;
                    double dy = punto.y - zona.centroY;

                    // s: distancia longitudinal al centro del filtro.
                    // q: distancia lateral al eje.
                    double s =
                        dx * zona.ejeX +
                        dy * zona.ejeY;

                    double q =
                        dx * (-zona.ejeY) +
                        dy * zona.ejeX;

                    posiciones.Add((
                        dato.TimeOfDay,
                        latitud,
                        longitud,
                        s,
                        q));
                }

                resultado.muestrasPosicion = posiciones.Count;

                double semilongitud = zona.longitudMetros / 2.0;
                double semianchura = zona.anchuraMetros / 2.0;

                int mejorPrioridad = 0;
                double mejorDistancia = double.PositiveInfinity;

                // Guarda un único candidato.
                // Prioridad 3: cruce del plano central del umbral.
                // Prioridad 2: posición interpolada dentro del filtro.
                // Prioridad 1: muestra original dentro del filtro.
                void Considerar(
                    double tiempo,
                    double latitud,
                    double longitud,
                    double s,
                    double q,
                    double tiempoAnterior,
                    double tiempoPosterior,
                    string metodo,
                    int prioridad)
                {
                    double distancia = Math.Sqrt(s * s + q * q);

                    if (prioridad < mejorPrioridad)
                        return;

                    if (prioridad == mejorPrioridad &&
                        distancia >= mejorDistancia)
                    {
                        return;
                    }

                    mejorPrioridad = prioridad;
                    mejorDistancia = distancia;

                    resultado.pasaPorTHR = true;
                    resultado.metodoPaso = metodo;

                    resultado.tiempoPaso = tiempo;
                    resultado.tiempoPosicionAnterior = tiempoAnterior;
                    resultado.tiempoPosicionPosterior = tiempoPosterior;

                    resultado.latitud = latitud;
                    resultado.longitud = longitud;

                    resultado.distanciaLongitudinal = s;
                    resultado.distanciaLateral = q;

                    resultado.x =
                        zona.centroX +
                        s * zona.ejeX -
                        q * zona.ejeY;

                    resultado.y =
                        zona.centroY +
                        s * zona.ejeY +
                        q * zona.ejeX;
                }

                foreach (var punto in posiciones)
                {
                    if (Math.Abs(punto.s) <= semilongitud &&
                        Math.Abs(punto.q) <= semianchura)
                    {
                        resultado.muestrasDentroFiltro++;

                        Considerar(
                            punto.tiempo,
                            punto.latitud,
                            punto.longitud,
                            punto.s,
                            punto.q,
                            punto.tiempo,
                            punto.tiempo,
                            "MUESTRA ORIGINAL DENTRO FILTRO",
                            1);
                    }
                }

                bool hayHuecos =
                    posiciones.Count > 0 &&
                    posiciones[0].tiempo - atot > huecoMaximoTHR;

                for (int i = 1; i < posiciones.Count; i++)
                {
                    var anterior = posiciones[i - 1];
                    var posterior = posiciones[i];

                    double dt = posterior.tiempo - anterior.tiempo;

                    if (dt <= 0)
                        continue;

                    if (dt > huecoMaximoTHR)
                    {
                        hayHuecos = true;
                        continue;
                    }

                    double ds = posterior.s - anterior.s;
                    double dq = posterior.q - anterior.q;

                    double entrada = 0.0;
                    double salida = 1.0;

                    // Recortar el tramo contra los dos límites
                    // longitudinales y los dos laterales del rectángulo.
                    if (!RecortarEjeTHR(
                            anterior.s, ds, semilongitud,
                            ref entrada, ref salida) ||
                        !RecortarEjeTHR(
                            anterior.q, dq, semianchura,
                            ref entrada, ref salida))
                    {
                        continue;
                    }

                    double fraccion;
                    int prioridad;
                    string metodo;

                    // Preferir el cruce del plano s = 0 en el
                    // sentido de despegue, si cae dentro del filtro.
                    double fraccionPlano = ds > 0
                        ? -anterior.s / ds
                        : double.NaN;

                    if (double.IsFinite(fraccionPlano) &&
                        fraccionPlano >= entrada &&
                        fraccionPlano <= salida)
                    {
                        fraccion = fraccionPlano;
                        prioridad = 3;

                        metodo =
                            "INTERPOLACION EN PLANO DEL UMBRAL";
                    }
                    else
                    {
                        // Si no cruza el plano, tomar el punto del
                        // tramo interior más próximo al centro.
                        double denominador = ds * ds + dq * dq;

                        fraccion = denominador > 0
                            ? -(anterior.s * ds + anterior.q * dq) /
                                denominador
                            : entrada;

                        fraccion = Math.Clamp(
                            fraccion, entrada, salida);

                        prioridad = 2;

                        metodo =
                            "INTERPOLACION DENTRO FILTRO";
                    }

                    Considerar(
                        anterior.tiempo + fraccion * dt,

                        anterior.latitud +
                            fraccion * (posterior.latitud - anterior.latitud),

                        anterior.longitud +
                            fraccion * (posterior.longitud - anterior.longitud),

                        anterior.s + fraccion * ds,
                        anterior.q + fraccion * dq,

                        anterior.tiempo,
                        posterior.tiempo,

                        metodo,
                        prioridad);
                }

                if (resultado.pasaPorTHR == true)
                {
                    // Seleccionar las detecciones útiles para obtener
                    // IAS y altitud alrededor del paso por el THR.
                    var datosMedidas = datosRadar
                        .Where(d =>
                        {
                            if (d.CommACAScapability == null)
                                return false;

                            int stat = d.CommACAScapability.STAT;

                            bool enVuelo =
                                stat == 0 || stat == 2;

                            bool enTierra =
                                stat == 1 || stat == 3;

                            // Mantener todas las muestras válidas
                            // utilizadas anteriormente.
                            if (enVuelo && d.TimeOfDay >= atot)
                                return true;

                            // Admitir muestras adicionales próximas
                            // al instante que estamos estudiando.
                            bool cercana =
                                Math.Abs(
                                    d.TimeOfDay -
                                    resultado.tiempoPaso) <= huecoMaximoTHR;

                            return cercana &&
                                   d.TimeOfDay <= resultado.tiempoPaso &&
                                   (enVuelo || enTierra);
                        })
                        .ToList();
                    resultado.giroPrevioSinPaso = false;
                    resultado.metodoGiroPrevio =
                        "NO APLICA: PASO POR FILTRO DETECTADO";
                    resultado.ias = EstimarDatoTHR(
                        datosMedidas,
                        d =>
                        {
                            double ias =
                                d.ModeS?.BDS60?.IAS ?? double.NaN;

                            return double.IsFinite(ias) && ias > 0
                                ? ias
                                : double.NaN;
                        },
                        resultado.tiempoPaso,
                        out string metodoIAS,
                        out double tiempoIASAnterior,
                        out double tiempoIASPosterior,
                        cercaniaMaximaIASTHR);

                    resultado.metodoIAS = metodoIAS;
                    resultado.tiempoIASAnterior = tiempoIASAnterior;
                    resultado.tiempoIASPosterior = tiempoIASPosterior;

                    resultado.altitudQNH = EstimarDatoTHR(
                        datosMedidas,
                        d => d.FL != null &&
                             d.FL.V == 0 &&
                             double.IsFinite(d.altitudQNHFt)
                            ? d.altitudQNHFt
                            : double.NaN,
                        resultado.tiempoPaso,
                        out string metodoAltitud,
                        out double tiempoAltitudAnterior,
                        out double tiempoAltitudPosterior);

                    resultado.metodoAltitud = metodoAltitud;
                    resultado.tiempoAltitudAnterior = tiempoAltitudAnterior;
                    resultado.tiempoAltitudPosterior = tiempoAltitudPosterior;

                    if (double.IsFinite(resultado.altitudQNH))
                    {
                        var muestrasAltitud = datosMedidas
                            .Where(d =>
                                d.FL != null &&
                                d.FL.V == 0 &&
                                double.IsFinite(d.altitudQNHFt))
                            .GroupBy(d => d.TimeOfDay)
                            .Select(g => g.First())
                            .ToList();

                        var anterior = muestrasAltitud
                            .FirstOrDefault(d =>
                                Math.Abs(
                                    d.TimeOfDay -
                                    tiempoAltitudAnterior) < 0.001);

                        var posterior = muestrasAltitud
                            .FirstOrDefault(d =>
                                Math.Abs(
                                    d.TimeOfDay -
                                    tiempoAltitudPosterior) < 0.001);

                        bool estimadoAnterior =
                            anterior?.qnhEstimadoAeropuerto == true;

                        bool estimadoPosterior =
                            posterior?.qnhEstimadoAeropuerto == true;

                        resultado.qnhAnterior =
                            anterior?.qnhUtilizado ?? double.NaN;

                        resultado.qnhPosterior =
                            posterior?.qnhUtilizado ?? double.NaN;

                        if (anterior == null || posterior == null)
                        {
                            resultado.origenQNH = "NO DETERMINABLE";
                        }
                        else if (estimadoAnterior && estimadoPosterior)
                        {
                            resultado.origenQNH = "ESTIMADO AEROPUERTO";
                        }
                        else if (estimadoAnterior || estimadoPosterior)
                        {
                            resultado.origenQNH = "COMBINADO";
                        }
                        else
                        {
                            resultado.origenQNH = "REFERENCIA ORIGINAL";
                        }
                    }

                    resultado.estado =
                        double.IsFinite(resultado.ias) &&
                        double.IsFinite(resultado.altitudQNH)
                        ? "PASO DETECTADO"
                        : "PASO DETECTADO CON DATOS PARCIALES";

                    continue;
                }

                // Este punto solo se alcanza cuando no se ha detectado paso.
                bool giroConfirmado = IntentarDetectarGiroPrevioTHR(
                    posiciones,
                    zona,
                    atot,
                    resultado);

                if (giroConfirmado)
                {
                    resultado.pasaPorTHR = false;
                    resultado.giroPrevioSinPaso = true;

                    resultado.estado =
                        "GIRA ANTES DEL FILTRO: ESTIMADO POR TRAYECTORIA";
                }
                else
                {
                    // No confirmar giro por el simple hecho de no ver un paso.
                    resultado.giroPrevioSinPaso = null;

                    resultado.metodoGiroPrevio =
                        "SIN EVIDENCIA SUFICIENTE PARA CONFIRMAR GIRO PREVIO";

                    if (posiciones.Count < 2)
                    {
                        resultado.estado =
                            "DATOS INSUFICIENTES: POSICION";
                    }
                    else if (hayHuecos)
                    {
                        resultado.estado =
                            "DATOS INSUFICIENTES: COBERTURA O CONTINUIDAD";
                    }
                    else if (posiciones[0].s > -semilongitud ||
                             posiciones[posiciones.Count - 1].s < semilongitud)
                    {
                        resultado.estado =
                            "DATOS INSUFICIENTES: TRAMO NO CUBRE LA ZONA";
                    }
                    else
                    {
                        resultado.pasaPorTHR = false;

                        resultado.estado =
                            "NO PASO OBSERVADO: GIRO PREVIO NO CONFIRMADO";
                    }
                }
            }

            return resultados;
        }
        private static bool IntentarDetectarGiroPrevioTHR(
    List<(
        double tiempo,
        double latitud,
        double longitud,
        double s,
        double q)> posiciones,
    ZonaTHR zona,
    double atot,
    ResultadoTHR resultado)
        {
            if (posiciones.Count < 3)
                return false;

            double semilongitud = zona.longitudMetros / 2.0;
            double semianchura = zona.anchuraMetros / 2.0;

            if (semianchura <= margenInteriorCorredorTHR)
                return false;

            // Necesitamos observar el vuelo antes del filtro.
            // Una captura que empieza después no demuestra un giro previo.
            if (posiciones[0].s >= -semilongitud)
                return false;

            if (posiciones[0].tiempo - atot > huecoMaximoTHR)
                return false;

            // Exigir cobertura hasta superar longitudinalmente la zona.
            // Esto evita concluir a partir de un recorrido que se corta.
            int indiceCobertura = -1;

            for (int i = 0; i < posiciones.Count; i++)
            {
                if (posiciones[i].s >= semilongitud)
                {
                    indiceCobertura = i;
                    break;
                }
            }

            if (indiceCobertura < 2)
                return false;

            // No unir posiciones a través de huecos durante el tramo
            // necesario para decidir si el avión evitó el filtro.
            for (int i = 1; i <= indiceCobertura; i++)
            {
                double dt =
                    posiciones[i].tiempo -
                    posiciones[i - 1].tiempo;

                if (dt <= 0 || dt > huecoMaximoTHR)
                    return false;
            }

            // Tres posiciones originales:
            // anterior -> salida lateral -> confirmación.
            for (int i = 0; i + 2 <= indiceCobertura; i++)
            {
                var anterior = posiciones[i];
                var posterior = posiciones[i + 1];
                var confirmacion = posiciones[i + 2];

                // La posición anterior debe estar antes de la entrada
                // y dentro del corredor longitudinal de la pista.
                if (anterior.s >= -semilongitud ||
                    Math.Abs(anterior.q) >
                        semianchura - margenInteriorCorredorTHR)
                {
                    continue;
                }

                int lado = Math.Sign(posterior.q);

                if (lado == 0)
                    continue;

                // Segunda posición suficientemente fuera del corredor.
                if (Math.Abs(posterior.q) <
                    semianchura + margenExteriorCorredorTHR)
                {
                    continue;
                }

                // La tercera debe confirmar alejamiento por el mismo lado.
                if (lado * confirmacion.q <
                    lado * posterior.q + alejamientoConfirmacionTHR)
                {
                    continue;
                }

                double ds1 = posterior.s - anterior.s;
                double dq1 = posterior.q - anterior.q;

                double ds2 = confirmacion.s - posterior.s;
                double dq2 = confirmacion.q - posterior.q;

                // Mantener avance en el sentido del despegue.
                if (ds1 <= 0 || ds2 <= 0)
                    continue;

                double dt1 = posterior.tiempo - anterior.tiempo;
                double dt2 = confirmacion.tiempo - posterior.tiempo;

                double distancia1 = Math.Sqrt(
                    ds1 * ds1 + dq1 * dq1);

                double distancia2 = Math.Sqrt(
                    ds2 * ds2 + dq2 * dq2);

                // Evitar calcular direcciones a partir de movimientos
                // muy pequeños o saltos de posición.
                if (distancia1 < desplazamientoMinimoGiroTHR ||
                    distancia2 < desplazamientoMinimoGiroTHR ||
                    distancia1 / dt1 > velocidadMaximaPosicionTHR ||
                    distancia2 / dt2 > velocidadMaximaPosicionTHR)
                {
                    continue;
                }

                // Encontrar dónde cruza el límite lateral del corredor.
                double lateralLimite = lado * semianchura;

                double fraccion =
                    (lateralLimite - anterior.q) / dq1;

                if (fraccion < 0 || fraccion > 1)
                    continue;

                double longitudinalSalida =
                    anterior.s + fraccion * ds1;

                // La salida debe ocurrir antes de la entrada al rectángulo.
                if (longitudinalSalida >=
                    -semilongitud - margenAntesFiltroTHR)
                {
                    continue;
                }

                // Derrotas relativas al eje, calculadas con posiciones.
                // No son heading magnético ni medidas de alabeo.
                double derrota1 =
                    Math.Atan2(dq1, ds1) * 180.0 / Math.PI;

                double derrota2 =
                    Math.Atan2(dq2, ds2) * 180.0 / Math.PI;

                double cambio = derrota2 - derrota1;

                cambio = ((cambio + 180.0) % 360.0 + 360.0)
                    % 360.0 - 180.0;

                // Exigir desviación y cambio de dirección hacia
                // el mismo lado por el que abandona el corredor.
                if (lado * derrota1 < desviacionInicialGiroTHR ||
                    lado * derrota2 < desviacionConfirmadaGiroTHR ||
                    lado * cambio < cambioMinimoDerrotaTHR)
                {
                    continue;
                }

                // Las direcciones corresponden a los centros temporales
                // de sus respectivos tramos.
                double intervaloDirecciones = (dt1 + dt2) / 2.0;

                if (Math.Abs(cambio) / intervaloDirecciones >
                    velocidadAngularMaximaGiroTHR)
                {
                    continue;
                }

                resultado.metodoGiroPrevio =
                    "SALIDA LATERAL ANTES DEL FILTRO " +
                    "CON CAMBIO DE DERROTA CONFIRMADO";

                resultado.tiempoAnteriorGiro = anterior.tiempo;
                resultado.tiempoPosteriorGiro = posterior.tiempo;
                resultado.tiempoConfirmacionGiro = confirmacion.tiempo;

                resultado.tiempoSalidaCorredor =
                    anterior.tiempo + fraccion * dt1;

                resultado.longitudinalSalidaCorredor =
                    longitudinalSalida;

                resultado.lateralSalidaCorredor =
                    lateralLimite;

                resultado.cambioDerrotaGiro = cambio;

                return true;
            }

            return false;
        }

        private static bool RecortarEjeTHR(
            double inicio,
            double incremento,
            double semidimension,
            ref double entrada,
            ref double salida)
        {
            if (Math.Abs(incremento) < 1e-12)
            {
                return inicio >= -semidimension &&
                       inicio <= semidimension;
            }

            double t1 = (-semidimension - inicio) / incremento;
            double t2 = (semidimension - inicio) / incremento;

            if (t1 > t2)
                (t1, t2) = (t2, t1);

            entrada = Math.Max(entrada, t1);
            salida = Math.Min(salida, t2);

            return entrada <= salida;
        }

        private static double EstimarDatoTHR(
            List<TiraDatosDecod048> datos,
            Func<TiraDatosDecod048, double> obtenerValor,
            double tiempo,
            out string metodo,
            out double tiempoAnterior,
            out double tiempoPosterior,
            double cercaniaMaxima = cercaniaMaximaDatoTHR)
        {
            metodo = "SIN DATO PROXIMO";
            tiempoAnterior = double.NaN;
            tiempoPosterior = double.NaN;

            var validos = datos
                .Select(d => (
                    tiempo: d.TimeOfDay,
                    valor: obtenerValor(d)))
                .Where(d => double.IsFinite(d.valor))
                .GroupBy(d => d.tiempo)
                .Select(g => g.First())
                .OrderBy(d => d.tiempo)
                .ToList();

            if (validos.Count == 0)
            {
                metodo = "SIN MUESTRAS VALIDAS";
                return double.NaN;
            }

            int siguiente = 0;

            while (siguiente < validos.Count &&
                   validos[siguiente].tiempo < tiempo)
            {
                siguiente++;
            }
            // Guardar las muestras disponibles alrededor
            // del instante, aunque no puedan utilizarse.
            if (siguiente > 0)
            {
                tiempoAnterior =
                    validos[siguiente - 1].tiempo;
            }

            if (siguiente < validos.Count)
            {
                tiempoPosterior =
                    validos[siguiente].tiempo;
            }

            if (siguiente < validos.Count &&
                Math.Abs(validos[siguiente].tiempo - tiempo) < 0.001)
            {
                var exacto = validos[siguiente];

                metodo = "MUESTRA ORIGINAL";
                tiempoAnterior = exacto.tiempo;
                tiempoPosterior = exacto.tiempo;

                return exacto.valor;
            }

            if (siguiente > 0 && siguiente < validos.Count)
            {
                var anterior = validos[siguiente - 1];
                var posterior = validos[siguiente];

                double intervalo = posterior.tiempo - anterior.tiempo;

                if (intervalo > 0 && intervalo <= huecoMaximoTHR)
                {
                    double fraccion =
                        (tiempo - anterior.tiempo) / intervalo;

                    metodo = "INTERPOLACION LINEAL";
                    tiempoAnterior = anterior.tiempo;
                    tiempoPosterior = posterior.tiempo;

                    return anterior.valor +
                        fraccion * (posterior.valor - anterior.valor);
                }
            }

            var cercano = validos
                .OrderBy(d => Math.Abs(d.tiempo - tiempo))
                .First();

            if (Math.Abs(cercano.tiempo - tiempo) <=
                cercaniaMaxima)
            {
                metodo = "MUESTRA CERCANA";
                tiempoAnterior = cercano.tiempo;
                tiempoPosterior = cercano.tiempo;

                return cercano.valor;
            }
            metodo =
                "SIN DATO DENTRO DE TOLERANCIA TEMPORAL";
            return double.NaN;
        }

        public static void Exportar(
            string ruta,
            IEnumerable<ResultadoTHR> resultados)
        {
            ArgumentNullException.ThrowIfNull(resultados);

            using var escritor = new StreamWriter(
                ruta,
                false,
                new UTF8Encoding(true));

            void Escribir(params string[] valores)
            {
                escritor.WriteLine(string.Join(
                    ";",
                    valores.Select(v =>
                        "\"" + (v ?? "").Replace("\"", "\"\"") + "\"")));
            }

            string Numero(double valor, int decimales = 3)
            {
                return double.IsFinite(valor)
                    ? valor.ToString(
                        "F" + decimales,
                        CultureInfo.GetCultureInfo("es-ES"))
                    : "N/A";
            }

            string Hora(double segundos)
            {
                if (!double.IsFinite(segundos) || segundos < 0)
                    return "N/A";

                var t = TimeSpan.FromSeconds(segundos);

                return $"{(long)t.TotalHours:00}:" +
                       $"{t.Minutes:00}:{t.Seconds:00}." +
                       $"{t.Milliseconds:000}";
            }

            Escribir(
                "Callsign", "ATOT", "Pista despegue",
                "Umbral sobrevolado", "SID", "Modelo", "Estela",
                "Pasa por filtro THR", "Estado", "Metodo paso",
                "Muestras posicion", "Muestras originales dentro filtro",
                "Hora paso",
                "Hora posicion anterior", "Hora posicion posterior",
                "Latitud", "Longitud", "X m", "Y m",
                "Distancia longitudinal m", "Distancia lateral m",
                "IAS kt", "Metodo IAS",
                "Hora IAS anterior", "Hora IAS posterior",
                "Altitud QNH ft", "Metodo altitud",
                "Hora altitud anterior", "Hora altitud posterior",

                "Origen QNH",
                "QNH anterior hPa",
                "QNH posterior hPa",

                "Giro previo sin paso",
                "Metodo giro previo",
                "Hora muestra anterior giro",
                "Hora muestra posterior giro",
                "Hora confirmacion giro",
                "Hora salida corredor estimada",
                "Longitudinal salida corredor m",
                "Lateral salida corredor m",
                "Cambio derrota giro deg",

                "Tipo medida THR",
                "Paso por plano THR dentro filtro",
                "Intervalo posiciones paso s");

            foreach (var r in resultados)
            {
                Escribir(
                    r.plan.indicativo,
                    Hora(r.plan.atot),
                    r.plan.pistaDespegue,
                    r.umbralSobrevolado,
                    r.plan.sidDetectada,
                    r.plan.tipoAeronave,
                    r.plan.estela,

                    r.pasaPorTHR.HasValue
                        ? r.pasaPorTHR.Value.ToString()
                        : "N/A",

                    r.estado,
                    r.metodoPaso,

                    r.muestrasPosicion.ToString(
                        CultureInfo.InvariantCulture),

                    r.muestrasDentroFiltro.ToString(
                        CultureInfo.InvariantCulture),

                    Hora(r.tiempoPaso),
                    Hora(r.tiempoPosicionAnterior),
                    Hora(r.tiempoPosicionPosterior),

                    Numero(r.latitud, 7),
                    Numero(r.longitud, 7),
                    Numero(r.x),
                    Numero(r.y),

                    Numero(r.distanciaLongitudinal),
                    Numero(r.distanciaLateral),

                    Numero(r.ias),
                    r.metodoIAS,
                    Hora(r.tiempoIASAnterior),
                    Hora(r.tiempoIASPosterior),

                    r.origenQNH,
                    Numero(r.qnhAnterior, 2),
                    Numero(r.qnhPosterior, 2),

                    Numero(r.altitudQNH),
                    r.metodoAltitud,
                    Hora(r.tiempoAltitudAnterior),
                    Hora(r.tiempoAltitudPosterior),

                    r.giroPrevioSinPaso.HasValue
                        ? r.giroPrevioSinPaso.Value.ToString()
                        : "N/A",

                    r.metodoGiroPrevio,

                    Hora(r.tiempoAnteriorGiro),
                    Hora(r.tiempoPosteriorGiro),
                    Hora(r.tiempoConfirmacionGiro),
                    Hora(r.tiempoSalidaCorredor),

                    Numero(r.longitudinalSalidaCorredor),
                    Numero(r.lateralSalidaCorredor),
                    Numero(r.cambioDerrotaGiro),

                    r.tipoMedidaTHR,

                    r.pasoPorPlanoTHR.HasValue
                        ? r.pasoPorPlanoTHR.Value.ToString()
                        : "N/A",

                    Numero(r.intervaloPosicionPaso));
            }
        }
    }
}
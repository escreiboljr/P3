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
        public PlanVueloP3 plan { get; set; } =
            new PlanVueloP3();

        public bool? pasaPorTHR { get; set; }

        public string estado =>
            pasaPorTHR switch
            {
                true => "PASA",
                false => "NO PASA",
                null => "DATOS INSUFICIENTES"
            };

        public string umbralSobrevolado { get; set; } =
            "N/A";

        public int muestrasPosicion { get; set; }

        public int muestrasDentroFiltro { get; set; }

        public double tiempoPaso { get; set; } =
            double.NaN;

        public double latitud { get; set; } =
            double.NaN;

        public double longitud { get; set; } =
            double.NaN;

        public double x { get; set; } =
            double.NaN;

        public double y { get; set; } =
            double.NaN;

        public double distanciaLongitudinal { get; set; } =
            double.NaN;

        public double distanciaLateral { get; set; } =
            double.NaN;

        public double ias { get; set; } =
            double.NaN;

        public double altitudQNH { get; set; } =
            double.NaN;

        public double qnhUtilizado { get; set; } =
            double.NaN;

        public string origenQNH { get; set; } =
            "N/A";

        // Compatibilidad con ComprobacionesP3.

        public string metodoIAS =>
            double.IsFinite(ias)
            ? "MUESTRA ORIGINAL"
            : "N/A";

        public string metodoAltitud =>
            double.IsFinite(altitudQNH)
            ? "MUESTRA ORIGINAL"
            : "N/A";

        public double tiempoIASAnterior =>
            double.IsFinite(ias)
            ? tiempoPaso
            : double.NaN;

        public double tiempoIASPosterior =>
            tiempoIASAnterior;

        public double tiempoAltitudAnterior =>
            double.IsFinite(altitudQNH)
            ? tiempoPaso
            : double.NaN;

        public double tiempoAltitudPosterior =>
            tiempoAltitudAnterior;
    }

    public static class AnalizadorTHR
    {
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

        // ==========================================
        // ANALISIS DEL PASO POR EL FILTRO THR
        // ==========================================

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

                resultado.umbralSobrevolado =
                    zona.umbralSobrevolado;

                double atot = avion.planVuelo.atot;

                if (!double.IsFinite(atot) ||
                    atot < 0 ||
                    atot >= 86400)
                {
                    continue;
                }

                double semilongitud =
                    zona.longitudMetros / 2.0;

                double semianchura =
                    zona.anchuraMetros / 2.0;

                // Obtener muestras radar originales
                // posteriores al despegue.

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
                        d.TimeOfDay >= atot &&

                        d.CommACAScapability != null &&

                        (d.CommACAScapability.STAT == 0 ||
                         d.CommACAScapability.STAT == 2) &&

                        d.PositionCorrectedLatLonAlt != null &&
                        d.PositionCorrectedLatLonAlt.Count >= 2 &&

                        double.IsFinite(
                            d.PositionCorrectedLatLonAlt[0]) &&

                        double.IsFinite(
                            d.PositionCorrectedLatLonAlt[1]) &&

                        d.PositionCorrectedLatLonAlt[0] >= -90 &&
                        d.PositionCorrectedLatLonAlt[0] <= 90 &&

                        d.PositionCorrectedLatLonAlt[1] >= -180 &&
                        d.PositionCorrectedLatLonAlt[1] <= 180)

                    .OrderBy(d => d.TimeOfDay)

                    .ToList();

                bool hayAntes = false;
                bool hayDurante = false;
                bool hayDespues = false;

                foreach (var dato in datos)
                {
                    double latitud =
                        dato.PositionCorrectedLatLonAlt[0];

                    double longitud =
                        dato.PositionCorrectedLatLonAlt[1];

                    // Proyección estereográfica.

                    var punto = Proyectar(
                        latitud,
                        longitud,
                        proyeccion);

                    if (!double.IsFinite(punto.x) ||
                        !double.IsFinite(punto.y))
                    {
                        continue;
                    }

                    resultado.muestrasPosicion++;

                    // Distancia respecto al centro del filtro.

                    double dx = punto.x - zona.centroX;

                    double dy = punto.y - zona.centroY;

                    // Distancia longitudinal.

                    double s =
                        dx * zona.ejeX +
                        dy * zona.ejeY;

                    // Distancia lateral.

                    double q =
                        dx * (-zona.ejeY) +
                        dy * zona.ejeX;

                    // Comprobar cobertura de la zona.

                    if (s < -semilongitud)
                    {
                        hayAntes = true;
                    }
                    else if (s <= semilongitud)
                    {
                        if (hayAntes)
                            hayDurante = true;
                    }
                    else if (hayDurante)
                    {
                        hayDespues = true;
                    }

                    // Comprobar si la muestra original
                    // está dentro del rectángulo.

                    bool dentroFiltro =
                        Math.Abs(s) <= semilongitud &&
                        Math.Abs(q) <= semianchura;

                    if (!dentroFiltro)
                        continue;

                    resultado.muestrasDentroFiltro++;

                    // Obtener IAS original del BDS 6.0.

                    double ias =
                        dato.ModeS?.BDS60?.IAS ?? double.NaN;

                    bool iasValida =
                        double.IsFinite(ias) && ias > 0;

                    // Comprobar altitud corregida por QNH.

                    bool altitudValida =
                        dato.FL != null &&
                        dato.FL.V == 0 &&
                        double.IsFinite(dato.altitudQNHFt);

                    // Comprobar si ya tenemos una muestra completa.

                    bool resultadoCompleto =
                        double.IsFinite(resultado.ias) &&
                        double.IsFinite(resultado.altitudQNH);

                    // Si ya tenemos ambos datos, conservarlos.

                    if (resultadoCompleto)
                        continue;

                    // Si ya tenemos una detección, únicamente sustituirla
                    // cuando la nueva muestra tenga ambos datos.

                    if (resultado.pasaPorTHR == true &&
                        !(iasValida && altitudValida))
                    {
                        continue;
                    }

                    // ==========================================
                    // GUARDAR MUESTRA DENTRO DEL FILTRO
                    // ==========================================

                    resultado.pasaPorTHR = true;

                    resultado.tiempoPaso = dato.TimeOfDay;

                    resultado.latitud = latitud;
                    resultado.longitud = longitud;

                    resultado.x = punto.x;
                    resultado.y = punto.y;

                    resultado.distanciaLongitudinal = s;
                    resultado.distanciaLateral = q;

                    // IAS.

                    resultado.ias = iasValida
                        ? ias
                        : double.NaN;

                    // Altitud QNH.

                    resultado.altitudQNH = altitudValida
                        ? dato.altitudQNHFt
                        : double.NaN;

                    // Información QNH.

                    resultado.qnhUtilizado = altitudValida
                        ? dato.qnhUtilizado
                        : double.NaN;

                    resultado.origenQNH = altitudValida
                        ? (dato.qnhEstimadoAeropuerto
                            ? "ESTIMADO AEROPUERTO"
                            : "QNH DISPONIBLE")
                        : "N/A";
                }

                // ==========================================
                // CLASIFICACION FINAL
                // ==========================================

                if (resultado.pasaPorTHR == true)
                    continue;

                // Se ha observado el tramo correspondiente
                // al filtro, pero fuera de sus límites laterales.

                if (hayAntes && hayDurante && hayDespues)
                {
                    resultado.pasaPorTHR = false;
                }
                else
                {
                    // No existe cobertura suficiente.

                    resultado.pasaPorTHR = null;
                }
            }

            return resultados;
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
                        "\"" +
                        (v ?? "").Replace("\"", "\"\"") +
                        "\"")));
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
                if (!double.IsFinite(segundos) ||
                    segundos < 0)
                {
                    return "N/A";
                }

                var t = TimeSpan.FromSeconds(segundos);

                return $"{(long)t.TotalHours:00}:" +
                       $"{t.Minutes:00}:{t.Seconds:00}." +
                       $"{t.Milliseconds:000}";
            }

            Escribir(
                "Callsign",
                "ATOT",
                "Pista despegue",
                "Umbral estudiado",
                "SID",
                "Modelo",
                "Estela",
                "Estado",
                "Hora paso THR",
                "IAS kt",
                "Altitud QNH ft",
                "QNH utilizado hPa",
                "Origen QNH",
                "Latitud",
                "Longitud",
                "X m",
                "Y m",
                "Distancia longitudinal m",
                "Distancia lateral m",
                "Muestras dentro filtro",
                "Muestras posicion");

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
                    r.estado,
                    Hora(r.tiempoPaso),
                    Numero(r.ias),
                    Numero(r.altitudQNH),
                    Numero(r.qnhUtilizado),
                    r.origenQNH,
                    Numero(r.latitud, 8),
                    Numero(r.longitud, 8),
                    Numero(r.x),
                    Numero(r.y),
                    Numero(r.distanciaLongitudinal),
                    Numero(r.distanciaLateral),
                    r.muestrasDentroFiltro.ToString(),
                    r.muestrasPosicion.ToString());
            }
        }
    }
}
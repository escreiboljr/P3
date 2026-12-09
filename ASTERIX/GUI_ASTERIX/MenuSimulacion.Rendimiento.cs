using Archivos;
using DatosDecod;
using MultiCAT6.Utils;
using P3;
using Simulacion;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GUI_ASTERIX
{
    public partial class MenuSimulacion
    {
        // Mantiene el límite de las funciones de interpolación
        // que actualmente aparecen en MenuSimulacion.cs de GitHub.
        // Es independiente del límite del analizador NADP.
        private const double huecoInterpolacionCargaP3 = 12.5;
        private const double toleranciaTiempoCargaP3 = 0.001;

        private readonly Dictionary<
            AvionSimulacion,
            DatosPreparadosCargaP3> datosPreparadosCargaP3 =
                new Dictionary<AvionSimulacion, DatosPreparadosCargaP3>();

        private readonly GeoUtils proyeccionCargaP3 =
            CrearProyeccionCargaP3();

        private sealed class DatosPreparadosCargaP3
        {
            public double inicio = double.NaN;
            public double fin = double.NaN;

            public double[] tiemposPosicion = Array.Empty<double>();
            public double[] x = Array.Empty<double>();
            public double[] y = Array.Empty<double>();

            public double[] tiemposAltitud = Array.Empty<double>();
            public double[] altitudes = Array.Empty<double>();
            public double[] ivv = Array.Empty<double>();
            public double[] tiemposAltitudPresion =
                Array.Empty<double>();

            public double[] altitudesPresion =
                Array.Empty<double>();
        }

        private static GeoUtils CrearProyeccionCargaP3()
        {
            double latCentro = 41 + 6.0 / 60 + 56.56 / 3600;
            double lonCentro = 1 + 41.0 / 60 + 33.01 / 3600;

            var centro = new CoordinatesWGS84(
                latCentro * GeoUtils.DEGS2RADS,
                lonCentro * GeoUtils.DEGS2RADS,
                0);

            return new GeoUtils(
                Math.Sqrt(0.00669437999013),
                6378137.0,
                centro);
        }

        private (double x, double y) ProyectarCoordenadasP3(
            double latitud,
            double longitud)
        {
            var posicion = new CoordinatesWGS84(
                latitud * GeoUtils.DEGS2RADS,
                longitud * GeoUtils.DEGS2RADS,
                0);

            var geocentrica =
                proyeccionCargaP3.change_geodesic2geocentric(posicion);

            var cartesiana =
                proyeccionCargaP3.change_geocentric2system_cartesian(
                    geocentrica);

            var proyectada =
                proyeccionCargaP3.change_system_cartesian2stereographic(
                    cartesiana);

            return (proyectada.U, proyectada.V);
        }

        private void LimpiarCachesCargaP3()
        {
            datosPreparadosCargaP3.Clear();
            trayectoriasP3.Clear();
        }

        private DatosPreparadosCargaP3 ObtenerDatosPreparadosCargaP3(
            AvionSimulacion avion)
        {
            if (datosPreparadosCargaP3.TryGetValue(
                avion, out var guardados))
            {
                return guardados;
            }

            var resultado = new DatosPreparadosCargaP3();

            // Ordenar una sola vez por avión.
            var detecciones = (
                avion.mensajesRadarP3 ?? new List<Mensaje>())
                .Where(m =>
                    m != null &&
                    m.categoria == 48 &&
                    m.tira is TiraDatosDecod048)
                .Select(m => (TiraDatosDecod048)m.tira)
                .Where(d => double.IsFinite(d.TimeOfDay))
                .OrderBy(d => d.TimeOfDay)
                .ToArray();

            foreach (var d in detecciones)
            {
                if (d.TimeOfDay < 0)
                    continue;

                if (!double.IsFinite(resultado.inicio))
                    resultado.inicio = d.TimeOfDay;

                resultado.fin = d.TimeOfDay;
            }

            var posiciones = detecciones
                .Where(d =>
                    d.TimeOfDay >= 0 &&
                    d.PositionCorrectedLatLonAlt != null &&
                    d.PositionCorrectedLatLonAlt.Count >= 2 &&
                    double.IsFinite(d.PositionCorrectedLatLonAlt[0]) &&
                    double.IsFinite(d.PositionCorrectedLatLonAlt[1]))
                .ToArray();

            resultado.tiemposPosicion =
                new double[posiciones.Length];

            resultado.x = new double[posiciones.Length];
            resultado.y = new double[posiciones.Length];

            // Proyectar una sola vez cada detección.
            for (int i = 0; i < posiciones.Length; i++)
            {
                var d = posiciones[i];

                var posicion = ProyectarCoordenadasP3(
                    d.PositionCorrectedLatLonAlt[0],
                    d.PositionCorrectedLatLonAlt[1]);

                resultado.tiemposPosicion[i] = d.TimeOfDay;
                resultado.x[i] = posicion.x;
                resultado.y[i] = posicion.y;
            }

            var tiemposAltitud = new List<double>();
            var altitudes = new List<double>();
            var velocidadesVerticales = new List<double>();

            var tiemposAltitudPresion = new List<double>();
            var altitudesPresion = new List<double>();

            foreach (var d in detecciones)
            {
                if (d.FL == null ||
                    d.CommACAScapability == null)
                {
                    continue;
                }

                int stat = d.CommACAScapability.STAT;

                if (stat != 0 && stat != 2)
                    continue;

                if (HaSalidoDeTMAP3(d, avion.planVuelo))
                    continue;

                // Referencia uniforme para diferencias verticales.
                double alturaPresion =
                    ObtenerAltitudPresionSeparacionP3(d);

                if (double.IsFinite(alturaPresion))
                {
                    tiemposAltitudPresion.Add(d.TimeOfDay);
                    altitudesPresion.Add(alturaPresion);
                }

                // Conservar la altitud de trabajo para los usos existentes.
                double altura = ObtenerAltitudTrabajoP3(d);

                if (!double.IsFinite(altura))
                    continue;

                tiemposAltitud.Add(d.TimeOfDay);
                altitudes.Add(altura);

                velocidadesVerticales.Add(
                    d.ModeS?.BDS60?.InertialVS ?? double.NaN);
            }

            resultado.tiemposAltitud = tiemposAltitud.ToArray();
            resultado.altitudes = altitudes.ToArray();
            resultado.ivv = velocidadesVerticales.ToArray();

            resultado.tiemposAltitudPresion =
                tiemposAltitudPresion.ToArray();

            resultado.altitudesPresion =
                altitudesPresion.ToArray();

            datosPreparadosCargaP3[avion] = resultado;

            return resultado;
        }

        private static int LimiteInferiorCargaP3(
            double[] tiempos,
            double objetivo)
        {
            int izquierda = 0;
            int derecha = tiempos.Length;

            while (izquierda < derecha)
            {
                int centro = izquierda + (derecha - izquierda) / 2;

                if (tiempos[centro] < objetivo)
                    izquierda = centro + 1;
                else
                    derecha = centro;
            }

            return izquierda;
        }

        private static bool BuscarPuntoOTramoCargaP3(
            double[] tiempos,
            double tiempo,
            out int indice,
            out bool exacta)
        {
            indice = -1;
            exacta = false;

            if (!double.IsFinite(tiempo) || tiempos.Length == 0)
                return false;

            int i = LimiteInferiorCargaP3(
                tiempos, tiempo - toleranciaTiempoCargaP3);

            // Conserva la tolerancia y el tratamiento de
            // tiempos repetidos de las búsquedas originales.
            while (i < tiempos.Length)
            {
                if (Math.Abs(tiempos[i] - tiempo) <
                    toleranciaTiempoCargaP3)
                {
                    indice = i;
                    exacta = true;
                    return true;
                }

                if (tiempos[i] >= tiempo)
                    break;

                i++;
            }

            if (i == 0 || i >= tiempos.Length)
                return false;

            double t1 = tiempos[i - 1];
            double t2 = tiempos[i];

            if (tiempo < t1 ||
                tiempo > t2 ||
                t2 <= t1 ||
                t2 - t1 > huecoInterpolacionCargaP3)
            {
                return false;
            }

            indice = i;
            return true;
        }

        private static bool ExisteTiempoOriginalCargaP3(
            double[] tiempos,
            double tiempo)
        {
            int i = LimiteInferiorCargaP3(
                tiempos, tiempo - toleranciaTiempoCargaP3);

            for (; i < tiempos.Length &&
                   tiempos[i] <= tiempo + toleranciaTiempoCargaP3;
                 i++)
            {
                if (Math.Abs(tiempos[i] - tiempo) <
                    toleranciaTiempoCargaP3)
                {
                    return true;
                }
            }

            return false;
        }

        private bool ObtenerPosicionInterpoladaP3(
            AvionSimulacion avion,
            double tiempo,
            out double x,
            out double y)
        {
            x = double.NaN;
            y = double.NaN;

            if (avion == null || !double.IsFinite(tiempo))
                return false;

            var datos = ObtenerDatosPreparadosCargaP3(avion);

            if (!BuscarPuntoOTramoCargaP3(
                datos.tiemposPosicion,
                tiempo,
                out int i,
                out bool exacta))
            {
                return false;
            }

            if (exacta)
            {
                x = datos.x[i];
                y = datos.y[i];
                return true;
            }

            double t1 = datos.tiemposPosicion[i - 1];
            double t2 = datos.tiemposPosicion[i];
            double factor = (tiempo - t1) / (t2 - t1);

            x = datos.x[i - 1] +
                factor * (datos.x[i] - datos.x[i - 1]);

            y = datos.y[i - 1] +
                factor * (datos.y[i] - datos.y[i - 1]);

            return true;
        }

        private bool ObtenerAltitudInterpoladaP3(
    AvionSimulacion avion,
    double tiempo,
    out double altitud)
        {
            altitud = double.NaN;

            if (avion == null || !double.IsFinite(tiempo))
                return false;

            var datos = ObtenerDatosPreparadosCargaP3(avion);

            if (!BuscarPuntoOTramoCargaP3(
                datos.tiemposAltitud,
                tiempo,
                out int indice,
                out bool exacta))
            {
                return false;
            }

            // Si hay una muestra original en ese instante,
            // conservar su altura.
            if (exacta)
            {
                double alturaOriginal = datos.altitudes[indice];

                if (!double.IsFinite(alturaOriginal) ||
                    alturaOriginal < 0)
                {
                    return false;
                }

                altitud = alturaOriginal;
                return true;
            }

            if (indice <= 0 ||
                indice >= datos.tiemposAltitud.Length)
            {
                return false;
            }

            double tiempoAnterior =
                datos.tiemposAltitud[indice - 1];

            double tiempoPosterior =
                datos.tiemposAltitud[indice];

            double alturaAnterior =
                datos.altitudes[indice - 1];

            double alturaPosterior =
                datos.altitudes[indice];

            double intervalo =
                tiempoPosterior - tiempoAnterior;

            if (!double.IsFinite(intervalo) ||
                intervalo <= 0 ||
                intervalo > huecoInterpolacionCargaP3 ||
                !double.IsFinite(alturaAnterior) ||
                !double.IsFinite(alturaPosterior) ||
                alturaAnterior < 0 ||
                alturaPosterior < 0)
            {
                return false;
            }

            // Interpolar únicamente entre las dos muestras.
            if (tiempo < tiempoAnterior ||
                tiempo > tiempoPosterior)
            {
                return false;
            }

            double fraccion =
                (tiempo - tiempoAnterior) / intervalo;

            double alturaInterpolada =
                alturaAnterior +
                fraccion * (alturaPosterior - alturaAnterior);

            if (!double.IsFinite(alturaInterpolada) ||
                alturaInterpolada < 0)
            {
                return false;
            }

            altitud = alturaInterpolada;
            return true;
        }

        private List<MuestraTrayectoriaP3> GenerarTrayectoriaP3(
            AvionSimulacion avion)
        {
            var muestras = new List<MuestraTrayectoriaP3>();

            if (avion == null)
                return muestras;

            var datos = ObtenerDatosPreparadosCargaP3(avion);

            if (!double.IsFinite(datos.inicio) ||
                !double.IsFinite(datos.fin))
            {
                return muestras;
            }

            double inicio = Math.Ceiling(datos.inicio);
            double fin = Math.Floor(datos.fin);

            // Se mantiene una muestra por segundo.
            for (double tiempo = inicio; tiempo <= fin; tiempo++)
            {
                bool posicionValida = ObtenerPosicionInterpoladaP3(
                    avion, tiempo, out double x, out double y);

                bool altitudValida = ObtenerAltitudInterpoladaP3(
                    avion, tiempo, out double altitud);

                bool posicionReal = ExisteTiempoOriginalCargaP3(
                    datos.tiemposPosicion, tiempo);

                bool altitudReal = ExisteTiempoOriginalCargaP3(
                    datos.tiemposAltitud, tiempo);

                muestras.Add(new MuestraTrayectoriaP3
                {
                    tiempo = tiempo,
                    x = posicionValida ? x : double.NaN,
                    y = posicionValida ? y : double.NaN,
                    altitud = altitudValida ? altitud : double.NaN,
                    posicionEstimada = posicionValida && !posicionReal,
                    altitudEstimada = altitudValida && !altitudReal
                });
            }

            return muestras;
        }

        public List<MuestraTrayectoriaP3> ObtenerTrayectoriaP3(
            AvionSimulacion avion)
        {
            if (avion == null)
                return new List<MuestraTrayectoriaP3>();

            if (!trayectoriasP3.TryGetValue(avion, out var muestras))
            {
                muestras = GenerarTrayectoriaP3(avion);
                trayectoriasP3[avion] = muestras;
            }

            return muestras;
        }

        public MuestraTrayectoriaP3? ObtenerMuestraP3(
            AvionSimulacion avion,
            double tiempo)
        {
            if (avion == null || !double.IsFinite(tiempo))
                return null;

            var muestras = ObtenerTrayectoriaP3(avion);

            if (muestras.Count == 0)
                return null;

            // Las muestras están separadas exactamente un segundo.
            double desplazamiento = tiempo - muestras[0].tiempo;

            if (desplazamiento < -toleranciaTiempoCargaP3 ||
                desplazamiento >
                    muestras.Count - 1 + toleranciaTiempoCargaP3)
            {
                return null;
            }

            int indice = (int)Math.Round(desplazamiento);

            if (indice < 0 || indice >= muestras.Count)
                return null;

            return Math.Abs(muestras[indice].tiempo - tiempo) <
                   toleranciaTiempoCargaP3
                ? muestras[indice]
                : null;
        }

        private void ValidarTrayectoriasP3()
        {
            LimpiarCachesCargaP3();

            foreach (var avion in avionesP3)
                ObtenerTrayectoriaP3(avion);
        }

        // ======================================================
        // ÍNDICES PARA ASOCIAR MENSAJES SIN INDICATIVO
        // ======================================================

        private sealed class IndiceReferenciasCargaP3
        {
            private const double margenTemporal = 12.0;

            private readonly Dictionary<
                string,
                List<(double tiempo, string indicativo)>> porDireccion =
                    new(StringComparer.OrdinalIgnoreCase);

            private readonly Dictionary<
                string,
                List<(double tiempo, string indicativo)>> porModo3 =
                    new(StringComparer.Ordinal);

            public void Agregar(
                TiraDatosDecod048 datos,
                string indicativo)
            {
                if (!double.IsFinite(datos.TimeOfDay))
                    return;

                if (!string.IsNullOrWhiteSpace(datos.AircrftAddrs))
                {
                    AgregarALista(
                        porDireccion,
                        datos.AircrftAddrs,
                        datos.TimeOfDay,
                        indicativo);
                }

                if (Modo3Valido(datos))
                {
                    AgregarALista(
                        porModo3,
                        datos.mode3.reply,
                        datos.TimeOfDay,
                        indicativo);
                }
            }

            private static void AgregarALista(
                Dictionary<
                    string,
                    List<(double tiempo, string indicativo)>> indice,
                string clave,
                double tiempo,
                string indicativo)
            {
                if (!indice.TryGetValue(clave, out var lista))
                {
                    lista = new List<(double tiempo, string indicativo)>();
                    indice[clave] = lista;
                }

                lista.Add((tiempo, indicativo));
            }

            public void Ordenar()
            {
                foreach (var lista in porDireccion.Values)
                    lista.Sort((a, b) => a.tiempo.CompareTo(b.tiempo));

                foreach (var lista in porModo3.Values)
                    lista.Sort((a, b) => a.tiempo.CompareTo(b.tiempo));
            }

            private static bool Modo3Valido(TiraDatosDecod048 datos)
            {
                return datos.mode3 != null &&
                    datos.mode3.V == 0 &&
                    datos.mode3.G == 0 &&
                    !string.IsNullOrWhiteSpace(datos.mode3.reply);
            }

            private List<(double tiempo, string indicativo)>? BuscarLista(
                TiraDatosDecod048 datos)
            {
                // Como antes: si hay dirección, buscar por dirección.
                // Solo usar Mode 3/A cuando falta la dirección.
                if (!string.IsNullOrWhiteSpace(datos.AircrftAddrs))
                {
                    return porDireccion.TryGetValue(
                        datos.AircrftAddrs, out var lista)
                        ? lista
                        : null;
                }

                if (Modo3Valido(datos))
                {
                    return porModo3.TryGetValue(
                        datos.mode3.reply, out var lista)
                        ? lista
                        : null;
                }

                return null;
            }

            private static int LimiteInferior(
                List<(double tiempo, string indicativo)> lista,
                double tiempo)
            {
                int izquierda = 0;
                int derecha = lista.Count;

                while (izquierda < derecha)
                {
                    int centro =
                        izquierda + (derecha - izquierda) / 2;

                    if (lista[centro].tiempo < tiempo)
                        izquierda = centro + 1;
                    else
                        derecha = centro;
                }

                return izquierda;
            }

            public bool TieneReferenciaCercana(
                TiraDatosDecod048 datos)
            {
                var lista = BuscarLista(datos);

                if (lista == null || !double.IsFinite(datos.TimeOfDay))
                    return false;

                int i = LimiteInferior(
                    lista, datos.TimeOfDay - margenTemporal);

                return i < lista.Count &&
                    lista[i].tiempo <=
                        datos.TimeOfDay + margenTemporal;
            }

            public int ContarIndicativosCercanos(
                TiraDatosDecod048 datos)
            {
                var lista = BuscarLista(datos);

                if (lista == null || !double.IsFinite(datos.TimeOfDay))
                    return 0;

                int i = LimiteInferior(
                    lista, datos.TimeOfDay - margenTemporal);

                var encontrados = new HashSet<string>(
                    StringComparer.OrdinalIgnoreCase);

                for (; i < lista.Count &&
                       lista[i].tiempo <=
                           datos.TimeOfDay + margenTemporal;
                     i++)
                {
                    encontrados.Add(lista[i].indicativo);

                    // Solo importa distinguir 0, 1 o varios.
                    if (encontrados.Count > 1)
                        return 2;
                }

                return encontrados.Count;
            }
        }

        private static int LimiteInferiorMensajesCargaP3(
            List<Mensaje> mensajes,
            double tiempo)
        {
            int izquierda = 0;
            int derecha = mensajes.Count;

            while (izquierda < derecha)
            {
                int centro = izquierda + (derecha - izquierda) / 2;

                double actual =
                    ((TiraDatosDecod048)mensajes[centro].tira).TimeOfDay;

                if (actual < tiempo)
                    izquierda = centro + 1;
                else
                    derecha = centro;
            }

            return izquierda;
        }

        private const double limiteHuecoCoberturaP3 = 12.5;

        private sealed class CoberturaSeparacionP3
        {
            public int muestras { get; private set; }

            public double primerTiempo { get; private set; } =
                double.NaN;

            public double ultimoTiempo { get; private set; } =
                double.NaN;

            public double huecoMaximo { get; private set; } =
                double.NaN;

            public int huecosExcesivos { get; private set; }

            public double duracion =>
                muestras >= 2
                    ? ultimoTiempo - primerTiempo
                    : double.NaN;

            public string estado
            {
                get
                {
                    if (muestras == 0)
                        return "SIN COMPARACIONES";

                    if (muestras == 1)
                        return "UNA SOLA COMPARACION";

                    if (huecosExcesivos > 0)
                        return "DATOS INTERMITENTES";

                    return "SIN HUECOS EXCESIVOS EN TRAMO OBSERVADO";
                }
            }

            public void Registrar(double tiempo)
            {
                if (!double.IsFinite(tiempo))
                    return;

                if (muestras == 0)
                {
                    primerTiempo = tiempo;
                    ultimoTiempo = tiempo;
                    muestras = 1;
                    return;
                }

                // Los métodos recorren las detecciones ordenadas.
                // No contar dos veces el mismo instante.
                if (tiempo <= ultimoTiempo)
                    return;

                double intervalo = tiempo - ultimoTiempo;

                huecoMaximo = double.IsFinite(huecoMaximo)
                    ? Math.Max(huecoMaximo, intervalo)
                    : intervalo;

                if (intervalo > limiteHuecoCoberturaP3)
                    huecosExcesivos++;

                ultimoTiempo = tiempo;
                muestras++;
            }
        }

        private readonly Dictionary<AvionSimulacion, CoberturaSeparacionP3>
            coberturaHorizontalTMAP3 =
                new Dictionary<AvionSimulacion, CoberturaSeparacionP3>();

        private readonly Dictionary<AvionSimulacion, CoberturaSeparacionP3>
            coberturaOperativaTMAP3 =
                new Dictionary<AvionSimulacion, CoberturaSeparacionP3>();

        private void AgregarCoberturaSeparacionesCSV_P3(
            Dictionary<string, string> fila,
            AvionSimulacion avion)
        {
            coberturaHorizontalTMAP3.TryGetValue(
                avion, out var horizontal);

            coberturaOperativaTMAP3.TryGetValue(
                avion, out var operativa);

            AgregarCoberturaCSV_P3(
                fila, "Horizontal TMA", horizontal);

            AgregarCoberturaCSV_P3(
                fila, "Operativa TMA", operativa);
        }

        private static void AgregarCoberturaCSV_P3(
            Dictionary<string, string> fila,
            string prefijo,
            CoberturaSeparacionP3? cobertura)
        {
            cobertura ??= new CoberturaSeparacionP3();

            fila[prefijo + " instantes comparados"] =
                cobertura.muestras.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);

            fila[prefijo + " primera comparacion"] =
                ExportarResultadosP3.Hora(
                    cobertura.primerTiempo);

            fila[prefijo + " ultima comparacion"] =
                ExportarResultadosP3.Hora(
                    cobertura.ultimoTiempo);

            fila[prefijo + " duracion observada s"] =
                ExportarResultadosP3.Numero(
                    cobertura.duracion);

            fila[prefijo + " hueco maximo s"] =
                ExportarResultadosP3.Numero(
                    cobertura.huecoMaximo);

            fila[prefijo + " huecos superiores a 12,5 s"] =
                cobertura.huecosExcesivos.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);

            fila[prefijo + " estado cobertura"] =
                cobertura.estado;
        }
        private static double ObtenerAltitudPresionSeparacionP3(
    TiraDatosDecod048 datos)
        {
            if (datos == null ||
                datos.FL == null ||
                datos.FL.V != 0 ||
                !double.IsFinite(datos.FL.FL) ||
                !double.IsFinite(datos.altitudPresionFt))
            {
                return double.NaN;
            }

            return datos.altitudPresionFt;
        }
        private bool ObtenerAltitudPresionInterpoladaP3(
    AvionSimulacion avion,
    double tiempo,
    out double altitud)
        {
            altitud = double.NaN;

            if (avion == null || !double.IsFinite(tiempo))
                return false;

            var datos = ObtenerDatosPreparadosCargaP3(avion);

            if (!BuscarPuntoOTramoCargaP3(
                datos.tiemposAltitudPresion,
                tiempo,
                out int i,
                out bool exacta))
            {
                return false;
            }

            if (exacta)
            {
                altitud = datos.altitudesPresion[i];

                return double.IsFinite(altitud);
            }

            double t1 = datos.tiemposAltitudPresion[i - 1];
            double t2 = datos.tiemposAltitudPresion[i];

            double h1 = datos.altitudesPresion[i - 1];
            double h2 = datos.altitudesPresion[i];

            double intervalo = t2 - t1;

            if (!double.IsFinite(h1) ||
                !double.IsFinite(h2) ||
                intervalo <= 0 ||
                intervalo > huecoInterpolacionCargaP3 ||
                tiempo < t1 ||
                tiempo > t2)
            {
                return false;
            }

            double factor = (tiempo - t1) / intervalo;

            altitud = h1 + factor * (h2 - h1);

            return double.IsFinite(altitud);
        }
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using Archivos;
using DatosDecod;
using MultiCAT6.Utils;
using Simulacion;

namespace GUI_ASTERIX
{
    public partial class MenuSimulacion
    {
        // Mantiene el límite de las funciones de interpolación
        // que actualmente aparecen en MenuSimulacion.cs de GitHub.
        // Es independiente del límite del analizador NADP.
        private const double huecoInterpolacionCargaP3 = 12.0;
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

            foreach (var d in detecciones)
            {
                if (d.FL == null ||
                    d.CommACAScapability == null)
                {
                    continue;
                }

                double altura = ObtenerAltitudTrabajoP3(d);

                if (!double.IsFinite(altura))
                    continue;

                int stat = d.CommACAScapability.STAT;

                if (stat != 0 && stat != 2)
                    continue;

                if (HaSalidoDeTMAP3(d, avion.planVuelo))
                    continue;

                tiemposAltitud.Add(d.TimeOfDay);
                altitudes.Add(altura);

                velocidadesVerticales.Add(
                    d.ModeS?.BDS60?.InertialVS ?? double.NaN);
            }

            resultado.tiemposAltitud = tiemposAltitud.ToArray();
            resultado.altitudes = altitudes.ToArray();
            resultado.ivv = velocidadesVerticales.ToArray();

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
                out int i,
                out bool exacta))
            {
                return false;
            }

            if (exacta)
            {
                altitud = datos.altitudes[i];
                return true;
            }

            double t1 = datos.tiemposAltitud[i - 1];
            double t2 = datos.tiemposAltitud[i];

            double h1 = datos.altitudes[i - 1];
            double h2 = datos.altitudes[i];

            double ivv = datos.ivv[i - 1];

            // Mantener la fórmula actual con IVV.
            if (double.IsFinite(ivv))
            {
                altitud = h1 + (ivv / 60.0) * (tiempo - t1);
            }
            else
            {
                double factor = (tiempo - t1) / (t2 - t1);
                altitud = h1 + factor * (h2 - h1);
            }

            return double.IsFinite(altitud) && altitud >= 0;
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
    }
}
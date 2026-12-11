using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Archivos;
using DatosDecod;
using Simulacion;
using MultiCAT6.Utils;
using System.Xml;
using System.Xml.Linq;

namespace P3
{
    public class ResultadoViraje24L
    {
        public PlanVueloP3 plan { get; set; } = new PlanVueloP3();

        public bool cambioHDGDetectado { get; set; }
        public bool? alabeoCompatible { get; set; }

        public string estado { get; set; } = "SIN ANALIZAR";
        public string metodo { get; set; } = "N/A";
        public string sentido { get; set; } = "N/A";

        public string casosParticulares { get; set; } = "SIN OBSERVACIONES";

        public int muestrasRadar { get; set; }
        public int muestrasHDG { get; set; }

        public double hdgReferencia { get; set; } = double.NaN;
        public double hdgAnterior { get; set; } = double.NaN;
        public double hdgDeteccion { get; set; } = double.NaN;
        public double hdgConfirmacion { get; set; } = double.NaN;

        public double variacionDeteccion { get; set; } = double.NaN;
        public double variacionConfirmada { get; set; } = double.NaN;

        public double tiempoAnterior { get; set; } = double.NaN;
        public double tiempoDeteccion { get; set; } = double.NaN;
        public double tiempoConfirmacion { get; set; } = double.NaN;
        public double tiempoInicioEstimado { get; set; } = double.NaN;

        public double raApoyo { get; set; } = double.NaN;
        public double tiempoRA { get; set; } = double.NaN;

        public double latitud { get; set; } = double.NaN;
        public double longitud { get; set; } = double.NaN;

        public double xEstereografica { get; set; } = double.NaN;
        public double yEstereografica { get; set; } = double.NaN;

        public double altitudAnterior { get; set; } = double.NaN;
        public double altitudDeteccion { get; set; } = double.NaN;
        public double altitudEstimada { get; set; } = double.NaN;

        public double amplitudIntervalo =>
            tiempoDeteccion - tiempoAnterior;

        public double desfaseRA =>
            tiempoRA - tiempoDeteccion;
        public bool? cruzaRadial234 { get; set; }

        public string estadoRadial234 { get; set; } = "SIN ANALIZAR";

        public double tiempoCruceRadial234 { get; set; } = double.NaN;
        public double intervaloCruceRadial234 { get; set; } = double.NaN;

        public double latitudCruceRadial234 { get; set; } = double.NaN;
        public double longitudCruceRadial234 { get; set; } = double.NaN;

        public double xCruceRadial234 { get; set; } = double.NaN;
        public double yCruceRadial234 { get; set; } = double.NaN;

        public double altitudCruceRadial234 { get; set; } = double.NaN;
        public double azimutVerdaderoBCN { get; set; } = double.NaN;

        public double radialMagneticoBCNEstimado { get; set; } = double.NaN;

        public double referenciaMagneticaBCN { get; set; } = double.NaN;

        public double distanciaBCNMetros { get; set; } = double.NaN;

        public double distanciaBCNNM =>
            distanciaBCNMetros / 1852.0;

        public string estadoRadialInicioBCN { get; set; } = "SIN CALCULAR";
        public bool? cumple500ft { get; set; }

        public string estado500ft { get; set; } =
            "NO CONCLUYENTE: SIN INICIO DE ALABEO ACOTADO";

        public double tiempoAnteriorAlabeo { get; set; } =
            double.NaN;

        public double tiempoPrimeraMuestraAlabeo { get; set; } =
            double.NaN;

        public double tiempoInicioAlabeo { get; set; } =
            double.NaN;

        public double intervaloInicioAlabeo =>
            tiempoPrimeraMuestraAlabeo - tiempoAnteriorAlabeo;

        public double altitudInicioAlabeo { get; set; } =
            double.NaN;

        public double altitudMinimaIntervaloAlabeo { get; set; } =
            double.NaN;

        public double altitudMaximaIntervaloAlabeo { get; set; } =
            double.NaN;

        public double latitudInicioAlabeo { get; set; } =
            double.NaN;

        public double longitudInicioAlabeo { get; set; } =
            double.NaN;

        public double xInicioAlabeo { get; set; } =
            double.NaN;

        public double yInicioAlabeo { get; set; } =
            double.NaN;

        // Datos originales de posición preparados una sola vez.
        // Se utilizan tanto para el análisis como para el mapa.
        public List<(
            double tiempo,
            double latitud,
            double longitud,
            double x,
            double y,
            double altitud)> trayectoriaRadial234
        { get; } = new();
    }


    public static class AnalizadorVirajes24L
    {
        // Tolerancia del detector, no límite oficial de alabeo.
        private const double alabeoNiveladoMaximo = 1.0;

        // Referencia de esta comprobación: altitud QNH.
        private const double limiteInicioAlabeoFt = 500.0;
        // Parámetros del detector original.
        // Son tolerancias del estudio, no límites oficiales.
        private const double desviacionDeteccion = 3.0;
        private const double desviacionConfirmacion = 5.0;
        private const double alabeoMinimo = 3.0;

        private const double huecoMaximoHDG = 12.5;
        private const double ventanaApoyoRA = 20.5;
        private const double ventanaBusqueda = 90.0;

        // Se conserva la referencia del detector anterior.
        private const double rumboPistaMagnetico = 244.0;
        private const double desviacionMaximaReferencia = 12.0;

        private const double velocidadAngularMaxima = 6.0;

        // Criterios para la columna "Casos particulares".
        private const double headingInicialEsperado =
            rumboPistaMagnetico;
        private const double toleranciaHeadingInicial = 2.0;

        private const double desfaseMaximoRAConcluyente = 12.5;
        private const double intervaloInicioPreciso = 4.5;

        public static List<ResultadoViraje24L> Analizar(
            IEnumerable<AvionSimulacion> aviones)
        {
            ArgumentNullException.ThrowIfNull(aviones);

            var resultados = new List<ResultadoViraje24L>();
            var proyeccionRadial = CrearProyeccionVirajes();

            var vuelos = aviones
                .Where(a =>
                    a != null &&
                    a.planVuelo != null &&
                    string.Equals(
                        a.planVuelo.pistaDespegue?.Trim(),
                        "24L",
                        StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a.planVuelo.atot);

            foreach (var avion in vuelos)
            {
                var resultado = new ResultadoViraje24L
                {
                    plan = avion.planVuelo
                };

                resultados.Add(resultado);
                // Independiente de que se consiga detectar el inicio del giro.
                ComprobarCruceRadial234(
                    avion,
                    resultado,
                    proyeccionRadial);

                double atot = avion.planVuelo.atot;

                if (!double.IsFinite(atot) || atot < 0)
                {
                    resultado.estado = "ATOT NO VALIDO";
                    continue;
                }

                // Conservar muestras originales.
                // No interpolar para confirmar HDG ni RA.
                var datos = (
                    avion.mensajesRadarP3 ?? new List<Mensaje>())
                    .Where(m => m != null && m.categoria == 48)
                    .Select(m => m.tira)
                    .OfType<TiraDatosDecod048>()
                    .Where(d =>
                        double.IsFinite(d.TimeOfDay) &&
                        d.TimeOfDay >= atot &&
                        d.TimeOfDay <=
                            atot + ventanaBusqueda + ventanaApoyoRA &&
                        d.CommACAScapability != null &&
                        (d.CommACAScapability.STAT == 0 ||
                         d.CommACAScapability.STAT == 2))
                    .GroupBy(d => d.TimeOfDay)
                    .Select(g => g
                        .OrderByDescending(d =>
                            (double.IsFinite(ObtenerHDG(d)) ? 2 : 0) +
                            (double.IsFinite(ObtenerRA(d)) ? 1 : 0))
                        .First())
                    .OrderBy(d => d.TimeOfDay)
                    .ToList();

                resultado.muestrasRadar = datos.Count;

                var datosHDG = datos
                    .Where(d =>
                        d.TimeOfDay <= atot + ventanaBusqueda &&
                        double.IsFinite(ObtenerHDG(d)))
                    .ToList();

                resultado.muestrasHDG = datosHDG.Count;

                if (datosHDG.Count < 3)
                {
                    resultado.estado =
                        "MENOS DE 3 OBSERVACIONES HDG VALIDAS";
                    continue;
                }

                double referencia = ObtenerHDG(datosHDG[0]);
                resultado.hdgReferencia = referencia;

                // Mantener el rechazo original de referencias
                // claramente alejadas del rumbo de pista.
                if (Math.Abs(DiferenciaAngular(
                    rumboPistaMagnetico,
                    referencia)) > desviacionMaximaReferencia)
                {
                    resultado.estado =
                        "SIN REFERENCIA INICIAL PROXIMA AL RUMBO DE PISTA";
                    continue;
                }

                bool hayHuecos = false;

                for (int i = 1; i < datosHDG.Count - 1; i++)
                {
                    var anterior = datosHDG[i - 1];
                    var actual = datosHDG[i];
                    var siguiente = datosHDG[i + 1];

                    double dt1 =
                        actual.TimeOfDay - anterior.TimeOfDay;

                    double dt2 =
                        siguiente.TimeOfDay - actual.TimeOfDay;

                    if (dt1 <= 0 ||
                        dt1 > huecoMaximoHDG ||
                        dt2 < 2.0 ||
                        dt2 > huecoMaximoHDG)
                    {
                        if (dt1 > huecoMaximoHDG ||
                            dt2 > huecoMaximoHDG)
                        {
                            hayHuecos = true;
                        }

                        continue;
                    }

                    double hdgAnterior = ObtenerHDG(anterior);
                    double hdgActual = ObtenerHDG(actual);
                    double hdgSiguiente = ObtenerHDG(siguiente);

                    double cambioAnterior = DiferenciaAngular(
                        referencia, hdgAnterior);

                    double cambioActual = DiferenciaAngular(
                        referencia, hdgActual);

                    double cambioSiguiente = DiferenciaAngular(
                        referencia, hdgSiguiente);

                    // La muestra anterior debe seguir dentro
                    // de la tolerancia de vuelo recto.
                    if (Math.Abs(cambioAnterior) >=
                        desviacionDeteccion)
                    {
                        continue;
                    }

                    if (Math.Abs(cambioActual) <
                        desviacionDeteccion)
                    {
                        continue;
                    }

                    // Confirmar una desviación suficiente
                    // en el mismo sentido.
                    if (Math.Abs(cambioSiguiente) <
                            desviacionConfirmacion ||
                        cambioActual * cambioSiguiente <= 0)
                    {
                        continue;
                    }

                    // Rechazar excursiones que vuelven claramente
                    // hacia la referencia.
                    if (Math.Abs(cambioSiguiente) <
                        Math.Abs(cambioActual) - 1.0)
                    {
                        continue;
                    }

                    double velocidad1 = Math.Abs(
                        DiferenciaAngular(
                            hdgAnterior, hdgActual)) / dt1;

                    double velocidad2 = Math.Abs(
                        DiferenciaAngular(
                            hdgActual, hdgSiguiente)) / dt2;

                    if (velocidad1 > velocidadAngularMaxima ||
                        velocidad2 > velocidadAngularMaxima)
                    {
                        continue;
                    }

                    resultado.cambioHDGDetectado = true;

                    resultado.hdgAnterior = hdgAnterior;
                    resultado.hdgDeteccion = hdgActual;
                    resultado.hdgConfirmacion = hdgSiguiente;

                    resultado.variacionDeteccion = cambioActual;
                    resultado.variacionConfirmada = cambioSiguiente;

                    resultado.tiempoAnterior = anterior.TimeOfDay;
                    resultado.tiempoDeteccion = actual.TimeOfDay;
                    resultado.tiempoConfirmacion = siguiente.TimeOfDay;

                    resultado.sentido = cambioActual < 0
                        ? "IZQUIERDA"
                        : "DERECHA";

                    // Inicio provisional: punto medio del intervalo.
                    resultado.tiempoInicioEstimado =
                        (anterior.TimeOfDay + actual.TimeOfDay) / 2.0;

                    resultado.altitudAnterior =
                        ObtenerAltitudQNH(anterior);

                    resultado.altitudDeteccion =
                        ObtenerAltitudQNH(actual);

                    resultado.altitudEstimada = Interpolar(
                        resultado.altitudAnterior,
                        resultado.altitudDeteccion,
                        0.5);

                    if (TienePosicion(anterior) &&
                        TienePosicion(actual))
                    {
                        resultado.latitud = Interpolar(
                            anterior.PositionCorrectedLatLonAlt[0],
                            actual.PositionCorrectedLatLonAlt[0],
                            0.5);

                        resultado.longitud = Interpolar(
                            anterior.PositionCorrectedLatLonAlt[1],
                            actual.PositionCorrectedLatLonAlt[1],
                            0.5);
                    }

                    ComprobarAlabeo(
                    datos, resultado, cambioActual);

                    ComprobarInicioAlabeo500(
                        datos,
                        resultado,
                        proyeccionRadial);

                    // Conservar el primer cambio confirmado.
                    break;
                }

                if (!resultado.cambioHDGDetectado)
                {
                    resultado.estado = hayHuecos
                        ? "INICIO NO ACOTADO: HUECOS EN HDG"
                        : "SIN CAMBIO HDG SOSTENIDO CONFIRMADO";
                }
            }

            // Evaluar también los vuelos que terminaron antes
            // por falta de muestras, referencia o ATOT válido.
            // Preparar la proyección una sola vez para todos los vuelos.
            var proyeccion = CrearProyeccionVirajes();

            foreach (var resultado in resultados)
            {
                CalcularCoordenadasInicio(resultado, proyeccion);

                CalcularRadialInicioBCN(resultado);

                resultado.casosParticulares =
                    ObtenerCasosParticulares(resultado);
            }

            return resultados;
        }
        private static void ComprobarInicioAlabeo500(
    List<TiraDatosDecod048> datos,
    ResultadoViraje24L resultado,
    GeoUtils proyeccion)
        {
            if (!resultado.cambioHDGDetectado)
                return;

            double sentido = Math.Sign(
                resultado.variacionDeteccion);

            if (sentido == 0)
                return;

            var muestrasRA = datos
                .Where(d =>
                    double.IsFinite(ObtenerRA(d)) &&
                    d.TimeOfDay <= resultado.tiempoConfirmacion)
                .OrderBy(d => d.TimeOfDay)
                .ToList();

            for (int i = 1; i < muestrasRA.Count - 1; i++)
            {
                var anterior = muestrasRA[i - 1];
                var actual = muestrasRA[i];
                var siguiente = muestrasRA[i + 1];

                // Asociar el alabeo al cambio HDG confirmado.
                // No buscar un inicio posterior a la detección HDG.
                if (actual.TimeOfDay <
                        resultado.tiempoDeteccion - ventanaApoyoRA ||
                    actual.TimeOfDay > resultado.tiempoDeteccion)
                {
                    continue;
                }

                double raAnterior = ObtenerRA(anterior);
                double raActual = ObtenerRA(actual);
                double raSiguiente = ObtenerRA(siguiente);

                // Debe existir una muestra previa casi nivelada.
                if (Math.Abs(raAnterior) > alabeoNiveladoMaximo)
                    continue;

                // Dos muestras de alabeo en el sentido del giro.
                if (raActual * sentido < alabeoMinimo ||
                    raSiguiente * sentido < alabeoMinimo)
                {
                    continue;
                }

                double dt1 =
                    actual.TimeOfDay - anterior.TimeOfDay;

                double dt2 =
                    siguiente.TimeOfDay - actual.TimeOfDay;

                if (dt1 <= 0 ||
                    dt2 <= 0 ||
                    dt1 > huecoMaximoHDG ||
                    dt2 > huecoMaximoHDG)
                {
                    continue;
                }

                // Rechazar un alabeo aislado que desaparezca
                // antes de confirmar el cambio de heading.
                bool sostenido = true;

                for (int j = i + 1; j < muestrasRA.Count; j++)
                {
                    double intervalo =
                        muestrasRA[j].TimeOfDay -
                        muestrasRA[j - 1].TimeOfDay;

                    if (intervalo <= 0 ||
                        intervalo > huecoMaximoHDG ||
                        ObtenerRA(muestrasRA[j]) * sentido <
                            alabeoMinimo)
                    {
                        sostenido = false;
                        break;
                    }
                }

                double ultimoTiempoRA =
                    muestrasRA[muestrasRA.Count - 1].TimeOfDay;

                if (!sostenido ||
                    resultado.tiempoConfirmacion - ultimoTiempoRA >
                        huecoMaximoHDG)
                {
                    continue;
                }

                resultado.tiempoAnteriorAlabeo =
                    anterior.TimeOfDay;

                resultado.tiempoPrimeraMuestraAlabeo =
                    actual.TimeOfDay;

                resultado.tiempoInicioAlabeo =
                    (anterior.TimeOfDay + actual.TimeOfDay) / 2.0;

                // Coordenadas del mismo inicio estimado.
                if (TienePosicion(anterior) && TienePosicion(actual))
                {
                    resultado.latitudInicioAlabeo = Interpolar(
                        anterior.PositionCorrectedLatLonAlt[0],
                        actual.PositionCorrectedLatLonAlt[0],
                        0.5);

                    resultado.longitudInicioAlabeo = Interpolar(
                        anterior.PositionCorrectedLatLonAlt[1],
                        actual.PositionCorrectedLatLonAlt[1],
                        0.5);

                    var posicion = ProyectarPuntoRadial234(
                        resultado.latitudInicioAlabeo,
                        resultado.longitudInicioAlabeo,
                        proyeccion);

                    if (double.IsFinite(posicion.x) &&
                        double.IsFinite(posicion.y))
                    {
                        resultado.xInicioAlabeo = posicion.x;
                        resultado.yInicioAlabeo = posicion.y;
                    }
                }

                bool alturaAnteriorDisponible =
                    InterpolarAltitudQNHAlabeo(
                        datos,
                        anterior.TimeOfDay,
                        out double alturaAnterior);

                bool alturaActualDisponible =
                    InterpolarAltitudQNHAlabeo(
                        datos,
                        actual.TimeOfDay,
                        out double alturaActual);

                bool alturaInicioDisponible =
                    InterpolarAltitudQNHAlabeo(
                        datos,
                        resultado.tiempoInicioAlabeo,
                        out double alturaInicio);

                if (alturaInicioDisponible)
                {
                    resultado.altitudInicioAlabeo =
                        alturaInicio;
                }

                if (!alturaAnteriorDisponible ||
                    !alturaActualDisponible ||
                    !alturaInicioDisponible)
                {
                    resultado.estado500ft =
                        "NO CONCLUYENTE: ALTITUD QNH INSUFICIENTE";

                    return;
                }

                // Considerar también las altitudes originales que haya
                // dentro del intervalo, no solo sus extremos.
                var alturas = datos
                    .Where(d =>
                        d.TimeOfDay >= anterior.TimeOfDay &&
                        d.TimeOfDay <= actual.TimeOfDay)
                    .Select(ObtenerAltitudQNH)
                    .Where(h => double.IsFinite(h))
                    .ToList();

                alturas.Add(alturaAnterior);
                alturas.Add(alturaActual);
                alturas.Add(alturaInicio);

                resultado.altitudMinimaIntervaloAlabeo =
                    alturas.Min();

                resultado.altitudMaximaIntervaloAlabeo =
                    alturas.Max();

                if (resultado.altitudMaximaIntervaloAlabeo <
                    limiteInicioAlabeoFt)
                {
                    resultado.cumple500ft = true;

                    resultado.estado500ft =
                        "CUMPLE ESTIMADO: INTERVALO BAJO 500 FT QNH";
                }
                else if (resultado.altitudMinimaIntervaloAlabeo >=
                         limiteInicioAlabeoFt)
                {
                    resultado.cumple500ft = false;

                    resultado.estado500ft =
                        "NO CUMPLE ESTIMADO: INTERVALO DESDE 500 FT QNH";
                }
                else
                {
                    resultado.cumple500ft = null;

                    resultado.estado500ft =
                        "NO CONCLUYENTE: INTERVALO ATRAVIESA 500 FT QNH";
                }

                // Conservar el primer inicio de alabeo confirmado.
                return;
            }
        }

        private static bool InterpolarAltitudQNHAlabeo(
            List<TiraDatosDecod048> datos,
            double tiempo,
            out double altitud)
        {
            altitud = double.NaN;

            TiraDatosDecod048 anterior = null;

            foreach (var actual in datos)
            {
                double alturaActual = ObtenerAltitudQNH(actual);

                if (!double.IsFinite(alturaActual))
                    continue;

                if (Math.Abs(actual.TimeOfDay - tiempo) < 0.000001)
                {
                    altitud = alturaActual;
                    return true;
                }

                if (actual.TimeOfDay > tiempo)
                {
                    if (anterior == null)
                        return false;

                    double intervalo =
                        actual.TimeOfDay - anterior.TimeOfDay;

                    if (intervalo <= 0 ||
                        intervalo > huecoMaximoHDG)
                    {
                        return false;
                    }

                    double fraccion =
                        (tiempo - anterior.TimeOfDay) / intervalo;

                    altitud = Interpolar(
                        ObtenerAltitudQNH(anterior),
                        alturaActual,
                        fraccion);

                    return double.IsFinite(altitud);
                }

                anterior = actual;
            }

            // No extrapolar fuera de las muestras disponibles.
            return false;
        }

        private static string ObtenerCasosParticulares(
    ResultadoViraje24L resultado)
        {
            var avisos = new List<string>();

            // Comparar con la misma referencia de pista
            // que utiliza el detector.
            if (!double.IsFinite(resultado.hdgReferencia))
            {
                avisos.Add(
                    "FALTAN DATOS: HDG INICIAL NO DISPONIBLE");
            }
            else
            {
                double diferencia = DiferenciaAngular(
                    headingInicialEsperado,
                    resultado.hdgReferencia);

                if (Math.Abs(diferencia) > toleranciaHeadingInicial)
                {
                    avisos.Add(
                        "REVISAR HDG INICIAL: FUERA DE " +
                        headingInicialEsperado.ToString(
                            "0.###",
                            CultureInfo.InvariantCulture) +
                        " +/- " +
                        toleranciaHeadingInicial.ToString(
                            "0.###",
                            CultureInfo.InvariantCulture) +
                        " GRADOS");
                }
            }

            // Alabeo compatible y suficientemente próximo
            // al instante de detección.
            if (resultado.alabeoCompatible != true ||
                !double.IsFinite(resultado.raApoyo) ||
                !double.IsFinite(resultado.desfaseRA) ||
                Math.Abs(resultado.desfaseRA) >
                    desfaseMaximoRAConcluyente)
            {
                avisos.Add("FALTAN DATOS DE INCLINACION");
            }

            // Precisión temporal del inicio.
            bool inicioNoAcotadoPorHuecos =
                resultado.estado.IndexOf(
                    "HUECOS",
                    StringComparison.OrdinalIgnoreCase) >= 0;

            bool intervaloAmplio =
                double.IsFinite(resultado.amplitudIntervalo) &&
                resultado.amplitudIntervalo > intervaloInicioPreciso;

            if (inicioNoAcotadoPorHuecos || intervaloAmplio)
            {
                avisos.Add("DATOS INTERMITENTES");
            }

            // Disponibilidad de altitud.
            if (!double.IsFinite(resultado.altitudEstimada))
            {
                avisos.Add("ALTURA NO CONCLUYENTE");
            }

            return avisos.Count > 0
                ? string.Join(" | ", avisos)
                : "SIN OBSERVACIONES";
        }

        private static void ComprobarAlabeo(
            List<TiraDatosDecod048> datos,
            ResultadoViraje24L resultado,
            double cambioHDG)
        {
            var muestrasRA = datos
                .Where(d =>
                    double.IsFinite(ObtenerRA(d)) &&
                    Math.Abs(
                        d.TimeOfDay - resultado.tiempoDeteccion)
                        <= ventanaApoyoRA)
                .ToList();

            var compatible = muestrasRA
                .Where(d =>
                    Math.Abs(ObtenerRA(d)) >= alabeoMinimo &&
                    ObtenerRA(d) * cambioHDG > 0)
                .OrderBy(d => Math.Abs(
                    d.TimeOfDay - resultado.tiempoDeteccion))
                .FirstOrDefault();

            if (compatible != null)
            {
                resultado.raApoyo = ObtenerRA(compatible);
                resultado.tiempoRA = compatible.TimeOfDay;
                resultado.alabeoCompatible = true;

                resultado.metodo = "HDG + RA";
                resultado.estado =
                    "CAMBIO HDG CONFIRMADO CON RA COMPATIBLE";
                return;
            }

            var opuesto = muestrasRA
                .Where(d =>
                    Math.Abs(ObtenerRA(d)) >= alabeoMinimo &&
                    ObtenerRA(d) * cambioHDG < 0)
                .OrderBy(d => Math.Abs(
                    d.TimeOfDay - resultado.tiempoDeteccion))
                .FirstOrDefault();

            if (opuesto != null)
            {
                resultado.raApoyo = ObtenerRA(opuesto);
                resultado.tiempoRA = opuesto.TimeOfDay;
                resultado.alabeoCompatible = false;

                resultado.metodo = "HDG / RA DISCORDANTES";
                resultado.estado =
                    "NO CLARO: RA OPUESTO AL CAMBIO HDG";
                return;
            }

            // Conservar el RA próximo aunque sea insuficiente.
            var cercano = muestrasRA
                .OrderBy(d => Math.Abs(
                    d.TimeOfDay - resultado.tiempoDeteccion))
                .FirstOrDefault();

            if (cercano != null)
            {
                resultado.raApoyo = ObtenerRA(cercano);
                resultado.tiempoRA = cercano.TimeOfDay;
            }

            resultado.alabeoCompatible = null;
            resultado.metodo = "HDG";
            resultado.estado =
                "CAMBIO HDG CONFIRMADO SIN APOYO SUFICIENTE DE RA";
        }

        private static double ObtenerHDG(TiraDatosDecod048 dato)
        {
            double valor =
                dato.ModeS?.BDS60?.Heading ?? double.NaN;

            return double.IsFinite(valor)
                ? NormalizarAngulo(valor)
                : double.NaN;
        }

        private static double ObtenerRA(TiraDatosDecod048 dato)
        {
            return dato.ModeS?.BDS50?.Roll ?? double.NaN;
        }

        private static double ObtenerAltitudQNH(
            TiraDatosDecod048 dato)
        {
            if (dato.FL == null ||
                dato.FL.V != 0 ||
                !double.IsFinite(dato.altitudQNHFt))
            {
                return double.NaN;
            }

            return dato.altitudQNHFt;
        }

        private static bool TienePosicion(TiraDatosDecod048 dato)
        {
            return dato.PositionCorrectedLatLonAlt != null &&
                dato.PositionCorrectedLatLonAlt.Count >= 2 &&
                double.IsFinite(dato.PositionCorrectedLatLonAlt[0]) &&
                double.IsFinite(dato.PositionCorrectedLatLonAlt[1]);
        }

        private static double Interpolar(
            double anterior,
            double posterior,
            double fraccion)
        {
            if (!double.IsFinite(anterior) ||
                !double.IsFinite(posterior))
            {
                return double.NaN;
            }

            return anterior + fraccion * (posterior - anterior);
        }

        private static double NormalizarAngulo(double angulo)
        {
            return ((angulo % 360.0) + 360.0) % 360.0;
        }

        private static double DiferenciaAngular(
            double origen,
            double destino)
        {
            double diferencia =
                NormalizarAngulo(destino - origen);

            return diferencia > 180.0
                ? diferencia - 360.0
                : diferencia;
        }

        public static void Exportar(
            string ruta,
            IEnumerable<ResultadoViraje24L> resultados)
        {
            ArgumentNullException.ThrowIfNull(resultados);

            string[] columnas =
            {
                "Callsign",
                "ATOT",
                "Pista",
                "SID",
                "Modelo",
                "Estela",
                "Estado",
                "Metodo",
                "Sentido",
                "Muestras radar",
                "Muestras HDG",
                "Hora inicio estimado",
                "Hora ultima muestra dentro tolerancia",
                "Hora primera desviacion",
                "Hora confirmacion HDG",
                "Amplitud intervalo inicio s",
                "HDG referencia deg",
                "HDG anterior deg",
                "HDG deteccion deg",
                "HDG confirmacion deg",
                "Variacion HDG deteccion deg",
                "Variacion HDG confirmada deg",
                "RA apoyo deg",
                "Hora RA",
                "Desfase RA respecto deteccion s",
                "RA compatible",
                "Latitud estimada",
                "Longitud estimada",
                "Altitud QNH anterior ft",
                "Altitud QNH deteccion ft",
                "Altitud QNH estimada ft",
                "X estereografica m",
                "Y estereografica m",

                "Cruza radial 234",
                "Estado radial 234",
                "Muestras posicion radial",
                "Hora cruce radial 234",
                "Intervalo cruce radial s",
                "Latitud cruce radial 234",
                "Longitud cruce radial 234",
                "X cruce radial m",
                "Y cruce radial m",
                "Altitud QNH cruce radial ft",

                "Azimut verdadero BCN a inicio deg",
                "Radial magnetico BCN a inicio estimado deg",
                "Referencia magnetica BCN adoptada E deg",
                "Distancia BCN a inicio m",
                "Distancia BCN a inicio NM",
                "Estado radial inicio BCN",

                "Casos particulares",

                "Hora ultima muestra nivelada RA",
                "Hora primera muestra alabeo sostenido",
                "Hora inicio alabeo estimado",
                "Intervalo inicio alabeo s",
                "Altitud QNH inicio alabeo ft",
                "Altitud minima intervalo alabeo ft",
                "Altitud maxima intervalo alabeo ft",
                "Latitud inicio alabeo",
                "Longitud inicio alabeo",
                "X inicio alabeo m",
                "Y inicio alabeo m",
                "Cumple inicio bajo 500 ft QNH",
                "Estado comprobacion 500 ft"
            };

            using var escritor = new StreamWriter(
                ruta, false, new UTF8Encoding(true));

            EscribirFila(escritor, columnas);

            foreach (var r in resultados)
            {
                // Actualizar los avisos directamente antes de escribir.
                r.casosParticulares = ObtenerCasosParticulares(r);

                EscribirFila(escritor, new[]
                {
                    ExportarResultadosP3.Texto(r.plan.indicativo),
                    Hora(r.plan.atot),
                    ExportarResultadosP3.Texto(r.plan.pistaDespegue),
                    ExportarResultadosP3.Texto(r.plan.sidDetectada),
                    ExportarResultadosP3.Texto(r.plan.tipoAeronave),
                    ExportarResultadosP3.Texto(r.plan.estela),

                    r.estado,
                    r.metodo,
                    r.sentido,

                    r.muestrasRadar.ToString(
                        CultureInfo.InvariantCulture),

                    r.muestrasHDG.ToString(
                        CultureInfo.InvariantCulture),

                    Hora(r.tiempoInicioEstimado),
                    Hora(r.tiempoAnterior),
                    Hora(r.tiempoDeteccion),
                    Hora(r.tiempoConfirmacion),

                    ExportarResultadosP3.Numero(r.amplitudIntervalo),
                    ExportarResultadosP3.Numero(r.hdgReferencia),
                    ExportarResultadosP3.Numero(r.hdgAnterior),
                    ExportarResultadosP3.Numero(r.hdgDeteccion),
                    ExportarResultadosP3.Numero(r.hdgConfirmacion),
                    ExportarResultadosP3.Numero(r.variacionDeteccion),
                    ExportarResultadosP3.Numero(r.variacionConfirmada),

                    ExportarResultadosP3.Numero(r.raApoyo),
                    Hora(r.tiempoRA),
                    ExportarResultadosP3.Numero(r.desfaseRA),
                    ExportarResultadosP3.Indicador(r.alabeoCompatible),

                    ExportarResultadosP3.Numero(r.latitud, 7),
                    ExportarResultadosP3.Numero(r.longitud, 7),

                    ExportarResultadosP3.Numero(r.altitudAnterior),
                    ExportarResultadosP3.Numero(r.altitudDeteccion),
                    ExportarResultadosP3.Numero(r.altitudEstimada),

                    ExportarResultadosP3.Numero(r.xEstereografica, 3),
                    ExportarResultadosP3.Numero(r.yEstereografica, 3),

                    ExportarResultadosP3.Indicador(r.cruzaRadial234),
                    r.estadoRadial234,

                    r.trayectoriaRadial234.Count.ToString(
                        CultureInfo.InvariantCulture),

                    Hora(r.tiempoCruceRadial234),
                    ExportarResultadosP3.Numero(r.intervaloCruceRadial234),

                    ExportarResultadosP3.Numero(r.latitudCruceRadial234, 7),
                    ExportarResultadosP3.Numero(r.longitudCruceRadial234, 7),

                    ExportarResultadosP3.Numero(r.xCruceRadial234, 3),
                    ExportarResultadosP3.Numero(r.yCruceRadial234, 3),

                    ExportarResultadosP3.Numero(r.altitudCruceRadial234),

                    ExportarResultadosP3.Numero(r.azimutVerdaderoBCN),
                    ExportarResultadosP3.Numero(r.radialMagneticoBCNEstimado),
                    ExportarResultadosP3.Numero(r.referenciaMagneticaBCN),
                    ExportarResultadosP3.Numero(r.distanciaBCNMetros),
                    ExportarResultadosP3.Numero(r.distanciaBCNNM),
                    r.estadoRadialInicioBCN,

                    r.casosParticulares,

                    Hora(r.tiempoAnteriorAlabeo),
                    Hora(r.tiempoPrimeraMuestraAlabeo),
                    Hora(r.tiempoInicioAlabeo),

                    ExportarResultadosP3.Numero(
                        r.intervaloInicioAlabeo),

                    ExportarResultadosP3.Numero(
                        r.altitudInicioAlabeo),

                    ExportarResultadosP3.Numero(
                        r.altitudMinimaIntervaloAlabeo),

                    ExportarResultadosP3.Numero(
                        r.altitudMaximaIntervaloAlabeo),

                    ExportarResultadosP3.Numero(
                        r.latitudInicioAlabeo, 7),

                    ExportarResultadosP3.Numero(
                        r.longitudInicioAlabeo, 7),

                    ExportarResultadosP3.Numero(
                        r.xInicioAlabeo, 3),

                    ExportarResultadosP3.Numero(
                        r.yInicioAlabeo, 3),

                    ExportarResultadosP3.Indicador(
                        r.cumple500ft),

                    r.estado500ft
                });
            }
        }

        private static string Hora(double segundos)
        {
            if (!double.IsFinite(segundos) || segundos < 0)
                return "N/A";

            var tiempo = TimeSpan.FromSeconds(segundos);

            return $"{(long)tiempo.TotalHours:00}:" +
                   $"{tiempo.Minutes:00}:" +
                   $"{tiempo.Seconds:00}." +
                   $"{tiempo.Milliseconds:000}";
        }

        private static void EscribirFila(
            StreamWriter escritor,
            IEnumerable<string> valores)
        {
            escritor.WriteLine(string.Join(
                ";",
                valores.Select(v =>
                    "\"" + (v ?? "").Replace("\"", "\"\"") + "\"")));
        }

        private static GeoUtils CrearProyeccionVirajes()
        {
            // Mismo centro utilizado en los cálculos P3 del programa.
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

        private static void CalcularCoordenadasInicio(
            ResultadoViraje24L resultado,
            GeoUtils proyeccion)
        {
            resultado.xEstereografica = double.NaN;
            resultado.yEstereografica = double.NaN;

            if (!resultado.cambioHDGDetectado ||
                !double.IsFinite(resultado.latitud) ||
                !double.IsFinite(resultado.longitud) ||
                resultado.latitud < -90.0 ||
                resultado.latitud > 90.0 ||
                resultado.longitud < -180.0 ||
                resultado.longitud > 180.0)
            {
                return;
            }

            // Proyectar el mismo punto estimado que aparece en el CSV.
            //
            // Altura cero para mantener la misma proyección horizontal
            // utilizada en los cálculos P3. La altitud QNH se conserva
            // por separado y sigue expresada en pies.
            var posicion = new CoordinatesWGS84(
                resultado.latitud * GeoUtils.DEGS2RADS,
                resultado.longitud * GeoUtils.DEGS2RADS,
                0.0);

            var geocentrica =
                proyeccion.change_geodesic2geocentric(posicion);

            var cartesiana =
                proyeccion.change_geocentric2system_cartesian(
                    geocentrica);

            var estereografica =
                proyeccion.change_system_cartesian2stereographic(
                    cartesiana);

            if (!double.IsFinite(estereografica.U) ||
                !double.IsFinite(estereografica.V))
            {
                return;
            }

            // Coordenadas expresadas en metros.
            resultado.xEstereografica = estereografica.U;
            resultado.yEstereografica = estereografica.V;
        }
        // Mismo límite utilizado para separar las rutas del mapa.
        public const double huecoMaximoRadial234 = 12.5;

        // Banda de incertidumbre del estudio.
        // No representa la precisión certificada del radar.
        private const double toleranciaRadial234Metros = 10.0;

        // Puntos de la recta equivalente al radial 234,
        // según la descripción del procedimiento del AIP.
        private const double latitudVORRadial234 =
            41.0 + 18.0 / 60.0 + 25.6 / 3600.0;

        private const double longitudVORRadial234 =
            2.0 + 6.0 / 60.0 + 28.1 / 3600.0;

        private const double latitudCostaRadial234 =
            41.0 + 16.0 / 60.0 + 5.4 / 3600.0;

        private const double longitudCostaRadial234 =
            2.0 + 2.0 / 60.0;

        private static (double x, double y) ProyectarPuntoRadial234(
            double latitud,
            double longitud,
            GeoUtils proyeccion)
        {
            var posicion = new CoordinatesWGS84(
                latitud * GeoUtils.DEGS2RADS,
                longitud * GeoUtils.DEGS2RADS,
                0.0);

            var geocentrica =
                proyeccion.change_geodesic2geocentric(posicion);

            var cartesiana =
                proyeccion.change_geocentric2system_cartesian(
                    geocentrica);

            var estereografica =
                proyeccion.change_system_cartesian2stereographic(
                    cartesiana);

            return (estereografica.U, estereografica.V);
        }

        private static (
            double x,
            double y,
            double ux,
            double uy) ObtenerGeometriaRadial234(
                GeoUtils proyeccion)
        {
            var origen = ProyectarPuntoRadial234(
                latitudVORRadial234,
                longitudVORRadial234,
                proyeccion);

            var costa = ProyectarPuntoRadial234(
                latitudCostaRadial234,
                longitudCostaRadial234,
                proyeccion);

            double dx = costa.x - origen.x;
            double dy = costa.y - origen.y;

            double longitud = Math.Sqrt(dx * dx + dy * dy);

            return (
                origen.x,
                origen.y,
                dx / longitud,
                dy / longitud);
        }

        private static double DistanciaFirmadaRadial234(
            double x,
            double y,
            (double x, double y, double ux, double uy) radial)
        {
            // Distancia perpendicular con signo, en metros.
            // El cambio de signo indica un cambio de lado.
            return radial.ux * (y - radial.y)
                 - radial.uy * (x - radial.x);
        }

        private static double DistanciaLongitudinalRadial234(
            double x,
            double y,
            (double x, double y, double ux, double uy) radial)
        {
            // Positiva desde el VOR hacia la costa y su prolongación.
            return (x - radial.x) * radial.ux
                 + (y - radial.y) * radial.uy;
        }

        private static void ComprobarCruceRadial234(
            AvionSimulacion avion,
            ResultadoViraje24L resultado,
            GeoUtils proyeccion)
        {
            resultado.trayectoriaRadial234.Clear();

            resultado.cruzaRadial234 = null;
            resultado.estadoRadial234 = "DATOS INSUFICIENTES";

            resultado.tiempoCruceRadial234 = double.NaN;
            resultado.intervaloCruceRadial234 = double.NaN;
            resultado.latitudCruceRadial234 = double.NaN;
            resultado.longitudCruceRadial234 = double.NaN;
            resultado.xCruceRadial234 = double.NaN;
            resultado.yCruceRadial234 = double.NaN;
            resultado.altitudCruceRadial234 = double.NaN;

            double atot = resultado.plan.atot;

            if (!double.IsFinite(atot) || atot < 0)
            {
                resultado.estadoRadial234 = "ATOT NO VALIDO";
                return;
            }

            // Independiente de TiempoActual y de la reproducción.
            // Utilizar el tramo radar asociado completo tras el ATOT.
            var datos = (
                avion.mensajesRadarP3 ?? new List<Mensaje>())
                .Where(m => m != null && m.categoria == 48)
                .Select(m => m.tira)
                .OfType<TiraDatosDecod048>()
                .Where(d =>
                    double.IsFinite(d.TimeOfDay) &&
                    d.TimeOfDay >= atot &&
                    TienePosicion(d) &&
                    d.PositionCorrectedLatLonAlt[0] >= -90.0 &&
                    d.PositionCorrectedLatLonAlt[0] <= 90.0 &&
                    d.PositionCorrectedLatLonAlt[1] >= -180.0 &&
                    d.PositionCorrectedLatLonAlt[1] <= 180.0 &&
                    d.CommACAScapability != null &&
                    (d.CommACAScapability.STAT == 0 ||
                     d.CommACAScapability.STAT == 2))
                .GroupBy(d => d.TimeOfDay)
                .Select(g => g
                    .OrderByDescending(d =>
                        double.IsFinite(ObtenerAltitudQNH(d)))
                    .First())
                .OrderBy(d => d.TimeOfDay)
                .ToList();

            foreach (var dato in datos)
            {
                double latitud = dato.PositionCorrectedLatLonAlt[0];
                double longitud = dato.PositionCorrectedLatLonAlt[1];

                var punto = ProyectarPuntoRadial234(
                    latitud,
                    longitud,
                    proyeccion);

                if (!double.IsFinite(punto.x) ||
                    !double.IsFinite(punto.y))
                {
                    continue;
                }

                resultado.trayectoriaRadial234.Add((
                    dato.TimeOfDay,
                    latitud,
                    longitud,
                    punto.x,
                    punto.y,
                    ObtenerAltitudQNH(dato)));
            }

            var trayectoria = resultado.trayectoriaRadial234;

            if (trayectoria.Count < 2)
                return;

            var radial = ObtenerGeometriaRadial234(proyeccion);

            // Si la cobertura empieza tarde o tiene huecos,
            // no afirmaremos que no hubo un cruce en lo no observado.
            bool hayHuecos =
                trayectoria[0].tiempo - atot > huecoMaximoRadial234;

            bool hayProximidadSinCruce = false;

            int indiceAnteriorFueraBanda = -1;
            double distanciaAnterior = double.NaN;

            for (int i = 0; i < trayectoria.Count; i++)
            {
                var actual = trayectoria[i];

                if (i > 0 &&
                    actual.tiempo - trayectoria[i - 1].tiempo >
                        huecoMaximoRadial234)
                {
                    hayHuecos = true;
                }

                double distanciaActual = DistanciaFirmadaRadial234(
                    actual.x,
                    actual.y,
                    radial);

                // Una observación pegada a la línea no demuestra
                // por sí sola que la aeronave haya cambiado de lado.
                if (Math.Abs(distanciaActual) <=
                    toleranciaRadial234Metros)
                {
                    if (DistanciaLongitudinalRadial234(
                        actual.x, actual.y, radial) >= 0)
                    {
                        hayProximidadSinCruce = true;
                    }

                    continue;
                }

                if (indiceAnteriorFueraBanda >= 0 &&
                    distanciaAnterior * distanciaActual < 0)
                {
                    var anterior =
                        trayectoria[indiceAnteriorFueraBanda];

                    double fraccion =
                        distanciaAnterior /
                        (distanciaAnterior - distanciaActual);

                    double xCruce =
                        anterior.x +
                        fraccion * (actual.x - anterior.x);

                    double yCruce =
                        anterior.y +
                        fraccion * (actual.y - anterior.y);

                    // Excluir la prolongación opuesta del radial.
                    bool delanteDelVOR =
                        DistanciaLongitudinalRadial234(
                            xCruce, yCruce, radial) >= 0;

                    if (delanteDelVOR)
                    {
                        double intervalo =
                            actual.tiempo - anterior.tiempo;

                        if (intervalo > 0 &&
                            intervalo <= huecoMaximoRadial234)
                        {
                            resultado.cruzaRadial234 = true;

                            resultado.estadoRadial234 =
                                "CRUCE DETECTADO ENTRE MUESTRAS";

                            resultado.tiempoCruceRadial234 =
                                anterior.tiempo +
                                fraccion * intervalo;

                            resultado.intervaloCruceRadial234 =
                                intervalo;

                            resultado.xCruceRadial234 = xCruce;
                            resultado.yCruceRadial234 = yCruce;

                            // Posición geográfica aproximada dentro
                            // del mismo intervalo de detecciones.
                            resultado.latitudCruceRadial234 =
                                Interpolar(
                                    anterior.latitud,
                                    actual.latitud,
                                    fraccion);

                            resultado.longitudCruceRadial234 =
                                Interpolar(
                                    anterior.longitud,
                                    actual.longitud,
                                    fraccion);

                            resultado.altitudCruceRadial234 =
                                Interpolar(
                                    anterior.altitud,
                                    actual.altitud,
                                    fraccion);

                            // Primer cruce confirmado en el tramo observado.
                            return;
                        }

                        hayHuecos = true;
                    }
                }

                indiceAnteriorFueraBanda = i;
                distanciaAnterior = distanciaActual;
            }

            if (hayHuecos)
            {
                resultado.estadoRadial234 =
                    "NO CONCLUYENTE: COBERTURA INCOMPLETA O DATOS INTERMITENTES";
            }
            else if (hayProximidadSinCruce)
            {
                resultado.estadoRadial234 =
                    "NO CONCLUYENTE: TRAYECTORIA PROXIMA AL RADIAL";
            }
            else
            {
                resultado.cruzaRadial234 = false;
                resultado.estadoRadial234 =
                    "SIN CRUCE EN TRAMO OBSERVADO";
            }
        }

        // Devuelve puntos de la misma línea utilizada en el cálculo.
        // El parámetro solo determina cuánto se dibuja en el mapa.
        public static List<(
            double latitud,
            double longitud)> ObtenerLineaRadial234(
                double longitudMetros = 20000.0)
        {
            if (!double.IsFinite(longitudMetros) ||
                longitudMetros <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(longitudMetros));
            }

            var proyeccion = CrearProyeccionVirajes();
            var radial = ObtenerGeometriaRadial234(proyeccion);

            var puntos = new List<(
                double latitud,
                double longitud)>();

            const int segmentos = 40;

            for (int i = 0; i <= segmentos; i++)
            {
                double distancia =
                    longitudMetros * i / segmentos;

                var estereografica = new CoordinatesUVH
                {
                    U = radial.x + radial.ux * distancia,
                    V = radial.y + radial.uy * distancia,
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

                puntos.Add((
                    geografica.Lat / GeoUtils.DEGS2RADS,
                    geografica.Lon / GeoUtils.DEGS2RADS));
            }

            return puntos;
        }

        public static void ExportarKML(
    string ruta,
    IEnumerable<ResultadoViraje24L> resultados)
        {
            ArgumentNullException.ThrowIfNull(resultados);

            var vuelos = resultados.ToList();

            XNamespace ns = "http://www.opengis.net/kml/2.2";

            string Numero(double valor)
            {
                return valor.ToString(
                    "0.########",
                    CultureInfo.InvariantCulture);
            }

            string Coordenada(double latitud, double longitud)
            {
                // KML utiliza longitud, latitud, altitud.
                // Altitud cero porque el dibujo se ajusta al terreno.
                return Numero(longitud) + "," +
                       Numero(latitud) + ",0";
            }

            bool PosicionValida(double latitud, double longitud)
            {
                return double.IsFinite(latitud) &&
                       double.IsFinite(longitud) &&
                       latitud >= -90.0 &&
                       latitud <= 90.0 &&
                       longitud >= -180.0 &&
                       longitud <= 180.0;
            }

            XElement CrearEstilo(string id, string color)
            {
                // Colores KML: AABBGGRR.
                return new XElement(ns + "Style",
                    new XAttribute("id", id),

                    new XElement(ns + "IconStyle",
                        new XElement(ns + "color", color),
                        new XElement(ns + "scale", "0.6")),

                    new XElement(ns + "LabelStyle",
                        new XElement(ns + "scale", "0.6")),

                    new XElement(ns + "LineStyle",
                        new XElement(ns + "color", color),
                        new XElement(ns + "width", "2")));
            }

            string EstiloVuelo(ResultadoViraje24L resultado)
            {
                if (resultado.cruzaRadial234 == true)
                    return "#cruce";

                if (resultado.cruzaRadial234 == false)
                    return "#sinCruce";

                return "#noConcluyente";
            }

            XElement CrearLinea(
                string nombre,
                string estilo,
                IEnumerable<string> coordenadas)
            {
                return new XElement(ns + "Placemark",
                    new XElement(ns + "name", nombre),
                    new XElement(ns + "styleUrl", estilo),

                    new XElement(ns + "LineString",
                        new XElement(ns + "tessellate", "1"),
                        new XElement(ns + "altitudeMode", "clampToGround"),
                        new XElement(ns + "coordinates",
                            string.Join(" ", coordenadas))));
            }

            var documento = new XElement(ns + "Document",
                new XElement(ns + "name", "Estudio virajes 24L"),

                CrearEstilo("cruce", "ff0000ff"),
                CrearEstilo("sinCruce", "ff228b22"),
                CrearEstilo("noConcluyente", "ff008cff"),

                new XElement(ns + "Style",
                    new XAttribute("id", "radial"),

                    new XElement(ns + "LineStyle",
                        new XElement(ns + "color", "ff000000"),
                        new XElement(ns + "width", "3"))));

            var carpetaInicios = new XElement(ns + "Folder",
                new XElement(ns + "name", "Inicios estimados del giro"),
                new XElement(ns + "visibility", "1"));

            var carpetaTrayectorias = new XElement(ns + "Folder",
                new XElement(ns + "name", "Trayectorias disponibles"),
                new XElement(ns + "visibility", "0"));

            foreach (var resultado in vuelos)
            {
                string nombre =
                    resultado.plan.indicativo +
                    " | ATOT " +
                    Hora(resultado.plan.atot);

                string descripcion =
                    "Estado del giro: " + resultado.estado +
                    "\nMetodo: " + resultado.metodo +
                    "\nHora de inicio estimada: " +
                        Hora(resultado.tiempoInicioEstimado) +
                    "\nIntervalo de inicio (s): " +
                        ExportarResultadosP3.Numero(
                            resultado.amplitudIntervalo) +
                    "\nAltitud QNH estimada (ft): " +
                        ExportarResultadosP3.Numero(
                            resultado.altitudEstimada) +
                    "\nSID: " + resultado.plan.sidDetectada +
                    "\nModelo: " + resultado.plan.tipoAeronave +
                    "\nCruce del radial 234: " + resultado.estadoRadial234 +

                    "\nAzimut verdadero BCN al inicio (deg): " +
                        ExportarResultadosP3.Numero(
                            resultado.azimutVerdaderoBCN) +

                    "\nRadial magnetico BCN al inicio estimado (deg): " +
                        ExportarResultadosP3.Numero(
                            resultado.radialMagneticoBCNEstimado) +

                    "\nReferencia magnetica adoptada, este positivo (deg): " +
                        ExportarResultadosP3.Numero(
                            resultado.referenciaMagneticaBCN) +

                    "\nDistancia desde BCN (NM): " +
                        ExportarResultadosP3.Numero(
                            resultado.distanciaBCNNM) +

                    "\nEstado del calculo del radial: " +
                        resultado.estadoRadialInicioBCN +

                    "\nCasos particulares: " +
                        resultado.casosParticulares;

                if (resultado.cambioHDGDetectado &&
                    PosicionValida(
                        resultado.latitud,
                        resultado.longitud))
                {
                    carpetaInicios.Add(
                        new XElement(ns + "Placemark",
                            new XElement(ns + "name", nombre),
                            new XElement(ns + "description", descripcion),

                            new XElement(ns + "styleUrl",
                                EstiloVuelo(resultado)),

                            new XElement(ns + "Point",
                                new XElement(ns + "altitudeMode",
                                    "clampToGround"),

                                new XElement(ns + "coordinates",
                                    Coordenada(
                                        resultado.latitud,
                                        resultado.longitud)))));
                }

                // Dividir las rutas para no unir huecos temporales.
                var segmento = new List<string>();
                double tiempoAnterior = double.NaN;
                int numeroSegmento = 0;

                void GuardarSegmento()
                {
                    if (segmento.Count >= 2)
                    {
                        carpetaTrayectorias.Add(
                            CrearLinea(
                                nombre + " | tramo " + (++numeroSegmento),
                                EstiloVuelo(resultado),
                                segmento));
                    }

                    segmento.Clear();
                }

                foreach (var punto in resultado.trayectoriaRadial234)
                {
                    if (!PosicionValida(
                        punto.latitud, punto.longitud))
                    {
                        GuardarSegmento();
                        tiempoAnterior = double.NaN;
                        continue;
                    }

                    if (double.IsFinite(tiempoAnterior) &&
                        punto.tiempo - tiempoAnterior >
                            huecoMaximoRadial234)
                    {
                        GuardarSegmento();
                    }

                    segmento.Add(
                        Coordenada(punto.latitud, punto.longitud));

                    tiempoAnterior = punto.tiempo;
                }

                GuardarSegmento();
            }

            var radial = ObtenerLineaRadial234();

            documento.Add(
                CrearLinea(
                    "Radial 234 BCN — referencia del estudio",
                    "#radial",
                    radial.Select(p =>
                        Coordenada(p.latitud, p.longitud))));

            documento.Add(carpetaInicios);
            documento.Add(carpetaTrayectorias);

            var kml = new XDocument(
                new XDeclaration("1.0", "UTF-8", null),
                new XElement(ns + "kml", documento));

            var ajustes = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = true
            };

            using var escritor = XmlWriter.Create(ruta, ajustes);

            kml.Save(escritor);
        }
        // Referencia adoptada para estimar el radial magnético.
        // Este positivo; oeste negativo.
        // No se actualiza automáticamente según la fecha.
        private const double referenciaMagneticaBCNAdoptada = 1.0;

        private static void CalcularRadialInicioBCN(
            ResultadoViraje24L resultado)
        {
            resultado.azimutVerdaderoBCN = double.NaN;
            resultado.radialMagneticoBCNEstimado = double.NaN;
            resultado.distanciaBCNMetros = double.NaN;

            resultado.referenciaMagneticaBCN =
                referenciaMagneticaBCNAdoptada;

            if (!resultado.cambioHDGDetectado)
            {
                resultado.estadoRadialInicioBCN =
                    "NO CALCULABLE: SIN INICIO DE GIRO";
                return;
            }

            if (!double.IsFinite(resultado.latitud) ||
                !double.IsFinite(resultado.longitud) ||
                resultado.latitud < -90.0 ||
                resultado.latitud > 90.0 ||
                resultado.longitud < -180.0 ||
                resultado.longitud > 180.0)
            {
                resultado.estadoRadialInicioBCN =
                    "NO CALCULABLE: POSICION NO DISPONIBLE";
                return;
            }

            // Desde BCN hacia el punto estimado de inicio del giro.
            bool calculado = AzimutYDistanciaWGS84(
                latitudVORRadial234,
                longitudVORRadial234,
                resultado.latitud,
                resultado.longitud,
                out double azimutVerdadero,
                out double distanciaMetros);

            if (!calculado)
            {
                resultado.estadoRadialInicioBCN =
                    "NO CALCULABLE: CALCULO GEODESICO SIN CONVERGENCIA";
                return;
            }

            resultado.distanciaBCNMetros = distanciaMetros;

            // En el propio origen, el azimut no queda definido.
            if (distanciaMetros < 1.0)
            {
                resultado.estadoRadialInicioBCN =
                    "NO DEFINIDO: INICIO MUY PROXIMO AL VOR";
                return;
            }

            if (!double.IsFinite(azimutVerdadero))
            {
                resultado.estadoRadialInicioBCN =
                    "NO CALCULABLE: AZIMUT NO DISPONIBLE";
                return;
            }

            resultado.azimutVerdaderoBCN = azimutVerdadero;

            // Magnético = verdadero - referencia este adoptada.
            resultado.radialMagneticoBCNEstimado =
                NormalizarAngulo(
                    azimutVerdadero -
                    referenciaMagneticaBCNAdoptada);

            resultado.estadoRadialInicioBCN =
                "CALCULADO: RADIAL MAGNETICO ESTIMADO";
        }

        // Problema geodésico inverso sobre el elipsoide WGS84.
        // Método de Vincenty: azimut inicial y distancia superficial.
        // No utiliza ni la altitud QNH ni el heading del avión.
        private static bool AzimutYDistanciaWGS84(
            double latitudOrigen,
            double longitudOrigen,
            double latitudDestino,
            double longitudDestino,
            out double azimutInicial,
            out double distanciaMetros)
        {
            azimutInicial = double.NaN;
            distanciaMetros = double.NaN;

            const double a = 6378137.0;
            const double f = 1.0 / 298.257223563;

            double b = a * (1.0 - f);
            double radianes = Math.PI / 180.0;

            double phi1 = latitudOrigen * radianes;
            double phi2 = latitudDestino * radianes;

            double diferenciaLongitudes =
                DiferenciaAngular(
                    longitudOrigen,
                    longitudDestino) * radianes;

            double u1 = Math.Atan((1.0 - f) * Math.Tan(phi1));
            double u2 = Math.Atan((1.0 - f) * Math.Tan(phi2));

            double sinU1 = Math.Sin(u1);
            double cosU1 = Math.Cos(u1);

            double sinU2 = Math.Sin(u2);
            double cosU2 = Math.Cos(u2);

            double lambda = diferenciaLongitudes;

            double sinSigma = 0.0;
            double cosSigma = 0.0;
            double sigma = 0.0;
            double cos2Alfa = 0.0;
            double cos2SigmaM = 0.0;

            bool convergido = false;

            for (int iteracion = 0; iteracion < 100; iteracion++)
            {
                double sinLambda = Math.Sin(lambda);
                double cosLambda = Math.Cos(lambda);

                double termino1 = cosU2 * sinLambda;

                double termino2 =
                    cosU1 * sinU2 -
                    sinU1 * cosU2 * cosLambda;

                sinSigma = Math.Sqrt(
                    termino1 * termino1 +
                    termino2 * termino2);

                cosSigma =
                    sinU1 * sinU2 +
                    cosU1 * cosU2 * cosLambda;

                if (sinSigma < 1e-15)
                {
                    if (cosSigma > 0)
                    {
                        distanciaMetros = 0.0;
                        return true;
                    }

                    return false;
                }

                sigma = Math.Atan2(sinSigma, cosSigma);

                double sinAlfa =
                    cosU1 * cosU2 * sinLambda / sinSigma;

                cos2Alfa = Math.Max(
                    0.0,
                    1.0 - sinAlfa * sinAlfa);

                cos2SigmaM = cos2Alfa > 1e-15
                    ? cosSigma - 2.0 * sinU1 * sinU2 / cos2Alfa
                    : 0.0;

                double c = f / 16.0 * cos2Alfa *
                    (4.0 + f * (4.0 - 3.0 * cos2Alfa));

                double lambdaAnterior = lambda;

                lambda = diferenciaLongitudes +
                    (1.0 - c) * f * sinAlfa *
                    (
                        sigma +
                        c * sinSigma *
                        (
                            cos2SigmaM +
                            c * cosSigma *
                            (-1.0 + 2.0 * cos2SigmaM * cos2SigmaM)
                        )
                    );

                if (Math.Abs(lambda - lambdaAnterior) <= 1e-12)
                {
                    convergido = true;
                    break;
                }
            }

            if (!convergido)
                return false;

            double uCuadrado =
                cos2Alfa * (a * a - b * b) / (b * b);

            double coeficienteA =
                1.0 +
                uCuadrado / 16384.0 *
                (
                    4096.0 +
                    uCuadrado *
                    (-768.0 + uCuadrado * (320.0 - 175.0 * uCuadrado))
                );

            double coeficienteB =
                uCuadrado / 1024.0 *
                (
                    256.0 +
                    uCuadrado *
                    (-128.0 + uCuadrado * (74.0 - 47.0 * uCuadrado))
                );

            double deltaSigma =
                coeficienteB * sinSigma *
                (
                    cos2SigmaM +
                    coeficienteB / 4.0 *
                    (
                        cosSigma *
                        (-1.0 + 2.0 * cos2SigmaM * cos2SigmaM) -
                        coeficienteB / 6.0 * cos2SigmaM *
                        (-3.0 + 4.0 * sinSigma * sinSigma) *
                        (-3.0 + 4.0 * cos2SigmaM * cos2SigmaM)
                    )
                );

            distanciaMetros =
                b * coeficienteA * (sigma - deltaSigma);

            double azimutRadianes = Math.Atan2(
                cosU2 * Math.Sin(lambda),

                cosU1 * sinU2 -
                sinU1 * cosU2 * Math.Cos(lambda));

            azimutInicial = NormalizarAngulo(
                azimutRadianes / radianes);

            return double.IsFinite(distanciaMetros) &&
                   distanciaMetros >= 0 &&
                   double.IsFinite(azimutInicial);
        }
    }
}
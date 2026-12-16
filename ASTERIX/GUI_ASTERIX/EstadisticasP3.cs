using ClosedXML.Excel;
using DatosDecod;
using MultiCAT6.Utils;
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
    public static class EstadisticasP3
    {
        private static List<PlanVueloP3> planesLEBL = new();

        private static string archivoOrigen = "";

        // =========================================================
        // CARGA DEL EXCEL
        // =========================================================

        public static List<PlanVueloP3> CargarPlanesP3(
            string rutaExcel)
        {
            var planesLeidos = new List<PlanVueloP3>();

            using (var libro = new XLWorkbook(rutaExcel))
            {
                var hoja = libro.Worksheet(1);

                var cabecera = hoja.FirstRowUsed()
                    ?? throw new InvalidDataException(
                        "El Excel está vacío.");

                var columnas = new Dictionary<string, int>();

                foreach (var celda in cabecera.CellsUsed())
                {
                    columnas[NormalizarCabecera(
                        celda.GetString())] =
                        celda.Address.ColumnNumber;
                }

                string[] obligatorias =
                {
                    "indicativo",
                    "atot",
                    "pistadesp",
                    "origen"
                };

                foreach (string nombre in obligatorias)
                {
                    if (!columnas.ContainsKey(nombre))
                    {
                        throw new InvalidDataException(
                            "Falta la columna obligatoria: " +
                            nombre);
                    }
                }

                int ultimaFila =
                    hoja.LastRowUsed()!.RowNumber();

                for (int numeroFila =
                         cabecera.RowNumber() + 1;
                     numeroFila <= ultimaFila;
                     numeroFila++)
                {
                    var fila = hoja.Row(numeroFila);

                    string indicativo = NormalizarTexto(
                        LeerTexto(
                            fila, columnas, "indicativo"));

                    if (indicativo.Length == 0)
                        continue;

                    string origen = NormalizarTexto(
                        LeerTexto(
                            fila, columnas, "origen"));

                    // Contar únicamente salidas de LEBL.
                    if (origen != "LEBL")
                        continue;

                    string pista = NormalizarTexto(
                        LeerTexto(
                            fila, columnas, "pistadesp"))
                        .Replace("LEBL-", "")
                        .Replace("RWY", "")
                        .Replace(" ", "");

                    double atot = LeerHora(
                        fila, columnas, "atot");

                    if (!double.IsFinite(atot) ||
                        atot < 0 ||
                        atot >= 86400)
                    {
                        throw new InvalidDataException(
                            "ATOT no válido en la fila " +
                            numeroFila +
                            ", vuelo " + indicativo);
                    }

                    var plan = new PlanVueloP3
                    {
                        id = LeerTexto(
                            fila, columnas, "id"),

                        indicativo = indicativo,

                        origen = origen,

                        destino = LeerTexto(
                            fila, columnas, "destino"),

                        horadespegue = LeerHora(
                            fila, columnas, "horadespegue"),

                        atot = atot,

                        rutaSACTA = LeerTexto(
                            fila, columnas, "rutasacta"),

                        tipoAeronave = LeerTexto(
                            fila, columnas, "tipoaeronave"),

                        estela = LeerTexto(
                            fila, columnas, "estela"),

                        estelaRECAT = LeerTexto(
                            fila, columnas, "estelarecat"),

                        procDesp = LeerTexto(
                            fila, columnas, "procdesp"),

                        pistaDespegue = pista
                    };

                    planesLeidos.Add(plan);
                }
            }

            // Evitar contar dos veces el mismo vuelo del día.
            // No eliminar vuelos solo por repetir indicativo.
            var planesUnicos = planesLeidos
                .GroupBy(p => (
                    p.indicativo,
                    p.atot,
                    p.pistaDespegue))
                .Select(g => g.First())
                .OrderBy(p => p.atot)
                .ToList();

            if (planesUnicos.Count == 0)
            {
                throw new InvalidDataException(
                    "No se han encontrado despegues " +
                    "válidos con origen LEBL.");
            }

            // Actualizar los datos solo si la lectura ha terminado.
            planesLEBL = planesUnicos;
            archivoOrigen = Path.GetFileName(rutaExcel);

            // Devolver las mismas instancias de los planes.
            // IdentificarSIDP3 actualizará también los objetos
            // conservados en esta clase.
            return planesLEBL
                .Where(p =>
                    p.pistaDespegue == "24L" ||
                    p.pistaDespegue == "06R")
                .ToList();
        }

        public static void Reiniciar()
        {
            planesLEBL = new List<PlanVueloP3>();
            archivoOrigen = "";
        }

        // =========================================================
        // INPUTS GENERALES
        // =========================================================

        public static string ObtenerInputsGenerales()
        {
            if (planesLEBL.Count == 0)
            {
                throw new InvalidOperationException(
                    "Primero carga el Excel de despegues.");
            }

            int totalLEBL = planesLEBL.Count;

            int total24L = planesLEBL.Count(p =>
                p.pistaDespegue == "24L");

            int total06R = planesLEBL.Count(p =>
                p.pistaDespegue == "06R");

            var der = CalcularDER24L();

            var cultura =
                CultureInfo.GetCultureInfo("es-ES");

            var texto = new StringBuilder();

            texto.AppendLine("INPUTS GENERALES");
            texto.AppendLine();

            texto.AppendLine(
                "N.º total despegues de LEBL: " +
                totalLEBL);

            texto.AppendLine(
                "N.º total por pistas de interés P3: " +
                (total24L + total06R));

            texto.AppendLine(
                "Despegues 24L: " + total24L);

            texto.AppendLine(
                "Despegues 06R: " + total06R);

            texto.AppendLine();

            texto.AppendLine(
                "SID → VLG2472: " +
                ObtenerSID("VLG2472"));

            texto.AppendLine(
                "SID → VLG55PB: " +
                ObtenerSID("VLG55PB"));

            texto.AppendLine(
                "SID → NJE838T: " +
                ObtenerSID("NJE838T"));

            texto.AppendLine();

            texto.AppendLine(
                "Posición estereográfica del DER 24L:");

            texto.AppendLine(
                "X = " +
                der.xNM.ToString("F5", cultura) +
                " NM");

            texto.AppendLine(
                "Y = " +
                der.yNM.ToString("F5", cultura) +
                " NM");

            texto.AppendLine();

            texto.AppendLine(
                "Archivo: " + archivoOrigen);

            texto.AppendLine(
                "Los recuentos corresponden al Excel cargado.");

            return texto.ToString();
        }

        public static void MostrarInputsGenerales(
            IWin32Window ventana)
        {
            try
            {
                MessageBox.Show(
                    ventana,
                    ObtenerInputsGenerales(),
                    "Inputs generales P3",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ventana,
                    ex.Message,
                    "Inputs generales P3",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        // =========================================================
        // SID DE LOS VUELOS SOLICITADOS
        // =========================================================

        private static string ObtenerSID(string indicativo)
        {
            string buscado = NormalizarTexto(indicativo);

            var vuelos = planesLEBL
                .Where(p => p.indicativo == buscado)
                .OrderBy(p => p.atot)
                .ToList();

            if (vuelos.Count == 0)
                return "VUELO NO ENCONTRADO";

            var descripciones = new List<string>();

            foreach (var vuelo in vuelos)
            {
                string original =
                    (vuelo.procDesp ?? "").Trim();

                string identificada =
                    (vuelo.sidDetectada ?? "").Trim();

                string descripcion;

                if (EsDatoDisponible(original))
                {
                    descripcion =
                        original + " [SID del Excel]";
                }
                else if (EsDatoDisponible(identificada))
                {
                    descripcion =
                        identificada + " [SID inferida]";
                }
                else
                {
                    descripcion = "SID NO IDENTIFICADA";
                }

                if (vuelos.Count > 1)
                {
                    descripcion =
                        TimeSpan.FromSeconds(vuelo.atot)
                            .ToString(@"hh\:mm\:ss") +
                        " / " + vuelo.pistaDespegue +
                        ": " + descripcion;
                }

                descripciones.Add(descripcion);
            }

            return string.Join(
                Environment.NewLine,
                descripciones);
        }

        private static bool EsDatoDisponible(string texto)
        {
            return !string.IsNullOrWhiteSpace(texto) &&
                   texto != "-";
        }

        // =========================================================
        // DER 24L EN COORDENADAS ESTEREOGRÁFICAS
        // =========================================================

        private static (double xNM, double yNM)
            CalcularDER24L()
        {
            // Mismo centro de proyección utilizado en el P3.
            double latitudCentro =
                41.0 + 6.0 / 60.0 + 56.56 / 3600.0;

            double longitudCentro =
                1.0 + 41.0 / 60.0 + 33.01 / 3600.0;

            var centro = new CoordinatesWGS84(
                latitudCentro * GeoUtils.DEGS2RADS,
                longitudCentro * GeoUtils.DEGS2RADS,
                0.0);

            var proyeccion = new GeoUtils(
                Math.Sqrt(0.00669437999013),
                6378137.0,
                centro);

            // DER 24L = extremo correspondiente al THR 06R.
            double latitudDER =
                41.0 + 16.0 / 60.0 + 56.32 / 3600.0;

            double longitudDER =
                2.0 + 4.0 / 60.0 + 27.66 / 3600.0;

            var posicion = new CoordinatesWGS84(
                latitudDER * GeoUtils.DEGS2RADS,
                longitudDER * GeoUtils.DEGS2RADS,
                0.0);

            var geocentrica =
                proyeccion.change_geodesic2geocentric(
                    posicion);

            var cartesiana =
                proyeccion.change_geocentric2system_cartesian(
                    geocentrica);

            var estereografica =
                proyeccion.change_system_cartesian2stereographic(
                    cartesiana);

            if (!double.IsFinite(estereografica.U) ||
                !double.IsFinite(estereografica.V))
            {
                throw new InvalidOperationException(
                    "No se ha podido proyectar el DER 24L.");
            }

            return (
                estereografica.U / 1852.0,
                estereografica.V / 1852.0);
        }

        // =========================================================
        // UTILIDADES DE LECTURA
        // =========================================================

        private static string NormalizarTexto(string? texto)
        {
            return (texto ?? "")
                .Trim()
                .ToUpperInvariant();
        }

        private static string NormalizarCabecera(string texto)
        {
            return new string(
                texto.Trim()
                    .ToLowerInvariant()
                    .Where(char.IsLetterOrDigit)
                    .ToArray());
        }

        private static string LeerTexto(
            IXLRow fila,
            Dictionary<string, int> columnas,
            string nombre)
        {
            if (!columnas.TryGetValue(
                nombre, out int columna))
            {
                return "";
            }

            return fila.Cell(columna)
                .GetFormattedString()
                .Trim();
        }

        private static double LeerHora(
            IXLRow fila,
            Dictionary<string, int> columnas,
            string nombre)
        {
            if (!columnas.TryGetValue(
                nombre, out int columna))
            {
                return double.NaN;
            }

            var celda = fila.Cell(columna);

            if (celda.IsEmpty())
                return double.NaN;

            if (celda.TryGetValue<DateTime>(
                out DateTime fecha))
            {
                return fecha.TimeOfDay.TotalSeconds;
            }

            if (celda.TryGetValue<TimeSpan>(
                out TimeSpan hora))
            {
                return hora.TotalSeconds;
            }

            if (celda.TryGetValue<double>(
                out double numero))
            {
                return (numero - Math.Floor(numero)) *
                       86400.0;
            }

            string texto =
                celda.GetFormattedString().Trim();

            if (TimeSpan.TryParse(
                texto,
                CultureInfo.GetCultureInfo("es-ES"),
                out hora))
            {
                return hora.TotalSeconds;
            }

            if (DateTime.TryParse(
                texto,
                CultureInfo.GetCultureInfo("es-ES"),
                DateTimeStyles.None,
                out fecha))
            {
                return fecha.TimeOfDay.TotalSeconds;
            }

            throw new InvalidDataException(
                "Hora incorrecta en fila " +
                fila.RowNumber() +
                ", columna " + nombre +
                ": " + texto);
        }

        // ======================================================
        // DEPARTURES CONSECUTIVOS
        // ======================================================

        private sealed class ParejaEstadisticaP3
        {
            public PlanVueloP3 precedente = null!;
            public PlanVueloP3 seguidor = null!;

            // Avión seguidor que contiene los resultados
            // de separación respecto a su precedente.
            public AvionSimulacion? avion;

            public double horaPrecedente05 = double.NaN;
            public double horaSeguidor05 = double.NaN;

            public double distanciaTWR =>
                avion?.separacionTWR ?? double.NaN;

            public double diferenciaAltitudTWR =>
                avion?.diferenciaAltitudTWR ?? double.NaN;

            public double distanciaMinimaTMA =>
                avion?.separacionMinimaTMA ?? double.NaN;

            public double intervalo05
            {
                get
                {
                    if (!double.IsFinite(horaPrecedente05) ||
                        !double.IsFinite(horaSeguidor05) ||
                        horaSeguidor05 < horaPrecedente05)
                    {
                        return double.NaN;
                    }

                    return horaSeguidor05 - horaPrecedente05;
                }
            }

            public string nombre =>
                precedente.indicativo + " → " +
                seguidor.indicativo +
                " [" + seguidor.pistaDespegue + "]";
        }

        public static void MostrarDeparturesConsecutivos(
            IWin32Window ventana,
            List<AvionSimulacion> aviones,
            Func<AvionSimulacion, double> obtenerHoraPaso05)
        {
            try
            {
                if (planesLEBL.Count == 0)
                {
                    MessageBox.Show(
                        ventana,
                        "Primero carga el Excel de despegues.",
                        "Departures consecutivos",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                if (aviones == null ||
                    !aviones.Any(a =>
                        a?.planVuelo != null &&
                        double.IsFinite(a.separacionTWR)))
                {
                    MessageBox.Show(
                        ventana,
                        "Primero ejecuta el análisis de separación P3.",
                        "Departures consecutivos",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                if (obtenerHoraPaso05 == null)
                {
                    throw new ArgumentNullException(
                        nameof(obtenerHoraPaso05));
                }

                string rutaClasificacion = Path.Combine(
                    AppContext.BaseDirectory,
                    "Tabla_Clasificacion_aeronaves.xlsx");

                var analizadorLoA =
                    new AnalizadorLoAP3(rutaClasificacion);

                List<ParejaEstadisticaP3> parejas =
                    CrearParejasEstadisticasP3(
                        aviones,
                        obtenerHoraPaso05);

                var texto = new StringBuilder();

                texto.AppendLine("DEPARTURES CONSECUTIVOS");
                texto.AppendLine();

                texto.AppendLine(
                    "Parejas consecutivas en pistas de interés: " +
                    parejas.Count);

                texto.AppendLine(
                    "Con separación horizontal TWR disponible: " +
                    parejas.Count(p =>
                        double.IsFinite(p.distanciaTWR)));

                texto.AppendLine(
                    "Con diferencia de altitud TWR disponible: " +
                    parejas.Count(p =>
                        double.IsFinite(p.diferenciaAltitudTWR)));

                texto.AppendLine();

                AñadirVueloTWRP3(
                    texto, parejas, "RYR73JP", true);

                AñadirVueloTWRP3(
                    texto, parejas, "VLG911N", false);

                texto.AppendLine(
                    "Menor distancia horizontal TWR: " +
                    ResumirMinimoParejasP3(
                        parejas,
                        p => p.distanciaTWR,
                        "NM",
                        5));

                texto.AppendLine(
                    "Menor diferencia de altitud TWR: " +
                    ResumirMinimoParejasP3(
                        parejas,
                        p => p.diferenciaAltitudTWR,
                        "ft",
                        1));

                texto.AppendLine();

                var parejasEstela = parejas
                    .Where(p => AplicaEstelaEstadisticasP3(p))
                    .ToList();

                texto.AppendLine(
                    "Parejas a las que aplica criterio de estela: " +
                    parejasEstela.Count);

                texto.AppendLine(
                    "De ellas, con intervalo entre pasos 0,5 NM: " +
                    parejasEstela.Count(p =>
                        double.IsFinite(p.intervalo05)));

                AñadirParejaEstelaP3(
                    texto,
                    parejas,
                    "UAE256",
                    "RYR77HR");

                texto.AppendLine(
                    "Menor intervalo con criterio de estela: " +
                    ResumirMinimoParejasP3(
                        parejasEstela,
                        p => p.intervalo05,
                        "s",
                        3));

                AñadirCombinacionesCriticasP3(
                    texto, parejasEstela);

                AñadirEstelaTMAP3(
                    texto,
                    parejas,
                    "KLM73T",
                    "AFR32SN");

                texto.AppendLine();

                AñadirClasificacionLoAP3(
                    texto,
                    "SWT220",
                    analizadorLoA);

                AñadirClasificacionLoAP3(
                    texto,
                    "MAC644",
                    analizadorLoA);

                texto.AppendLine();

                AñadirSIDParejaP3(
                    texto,
                    parejas,
                    "ITY075",
                    "RYR2A");

                AñadirSIDParejaP3(
                    texto,
                    parejas,
                    "VLG3TC",
                    "VLG84ZE");

                AñadirMinimoLoAP3(
                    texto,
                    parejas,
                    analizadorLoA,
                    "VLG365N",
                    "VLG3YR");

                AñadirMinimoLoAP3(
                    texto,
                    parejas,
                    analizadorLoA,
                    "LHX06E",
                    "ANE53GX");

                texto.AppendLine();
                texto.AppendLine(
                    "Tiempo entre DEP: intervalo entre pasos por 0,5 NM.");

                texto.AppendLine(
                    "Diferencia vertical: altitud de presión.");

                MessageBox.Show(
                    ventana,
                    texto.ToString(),
                    "Departures consecutivos P3",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ventana,
                    "No se han podido obtener las estadísticas:\n" +
                    ex.Message,
                    "Departures consecutivos P3",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string ClavePlanEstadisticasP3(
            PlanVueloP3 plan)
        {
            return
                (plan.indicativo ?? "").Trim().ToUpperInvariant() +
                "|" +
                plan.atot.ToString(
                    "R",
                    CultureInfo.InvariantCulture) +
                "|" +
                (plan.pistaDespegue ?? "")
                    .Trim()
                    .ToUpperInvariant();
        }

        private static List<ParejaEstadisticaP3>
            CrearParejasEstadisticasP3(
                List<AvionSimulacion> aviones,
                Func<AvionSimulacion, double> obtenerHoraPaso05)
        {
            var avionesPorPlan =
                new Dictionary<string, AvionSimulacion>();

            var horasPorPlan =
                new Dictionary<string, double>();

            foreach (AvionSimulacion avion in aviones)
            {
                if (avion?.planVuelo == null)
                    continue;

                string clave =
                    ClavePlanEstadisticasP3(avion.planVuelo);

                if (avionesPorPlan.ContainsKey(clave))
                {
                    throw new InvalidOperationException(
                        "Hay más de un avión asociado al mismo vuelo: " +
                        avion.planVuelo.indicativo +
                        ". Revisa las asignaciones duplicadas.");
                }

                avionesPorPlan.Add(clave, avion);

                // Se calcula una sola vez por vuelo.
                horasPorPlan.Add(
                    clave,
                    obtenerHoraPaso05(avion));
            }

            var resultado =
                new List<ParejaEstadisticaP3>();

            var grupos = planesLEBL
                .Where(p =>
                    p.pistaDespegue == "24L" ||
                    p.pistaDespegue == "06R")
                .GroupBy(p => p.pistaDespegue);

            foreach (var grupo in grupos)
            {
                var vuelos = grupo
                    .OrderBy(p => p.atot)
                    .ToList();

                for (int i = 1; i < vuelos.Count; i++)
                {
                    PlanVueloP3 precedente = vuelos[i - 1];
                    PlanVueloP3 seguidor = vuelos[i];

                    string clavePrecedente =
                        ClavePlanEstadisticasP3(precedente);

                    string claveSeguidor =
                        ClavePlanEstadisticasP3(seguidor);

                    var pareja = new ParejaEstadisticaP3
                    {
                        precedente = precedente,
                        seguidor = seguidor
                    };

                    if (horasPorPlan.TryGetValue(
                        clavePrecedente, out double horaPrecedente))
                    {
                        pareja.horaPrecedente05 =
                            horaPrecedente;
                    }

                    if (horasPorPlan.TryGetValue(
                        claveSeguidor, out double horaSeguidor))
                    {
                        pareja.horaSeguidor05 =
                            horaSeguidor;
                    }

                    if (avionesPorPlan.TryGetValue(
                        claveSeguidor, out AvionSimulacion? avion))
                    {
                        // Solo usar los resultados si corresponden
                        // al precedente real de esta pareja.
                        PlanVueloP3? precedenteCalculado =
                            avion.avionPrecedente?.planVuelo;

                        if (precedenteCalculado != null &&
                            ClavePlanEstadisticasP3(
                                precedenteCalculado) ==
                            clavePrecedente)
                        {
                            pareja.avion = avion;
                        }
                    }

                    resultado.Add(pareja);
                }
            }

            return resultado
                .OrderBy(p => p.seguidor.atot)
                .ToList();
        }

        private static string NumeroDeparturesP3(
            double valor,
            int decimales = 3)
        {
            return double.IsFinite(valor)
                ? valor.ToString(
                    "F" + decimales,
                    CultureInfo.GetCultureInfo("es-ES"))
                : "NO DISPONIBLE";
        }

        private static string HoraDeparturesP3(double segundos)
        {
            if (!double.IsFinite(segundos) || segundos < 0)
                return "NO DISPONIBLE";

            return TimeSpan.FromSeconds(segundos)
                .ToString(@"hh\:mm\:ss\.fff");
        }

        private static bool IndicativoIgualP3(
            string? primero,
            string? segundo)
        {
            return string.Equals(
                primero?.Trim(),
                segundo?.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }

        private static void AñadirVueloTWRP3(
            StringBuilder texto,
            List<ParejaEstadisticaP3> parejas,
            string indicativo,
            bool incluirAltitud)
        {
            var encontrados = parejas
                .Where(p => IndicativoIgualP3(
                    p.seguidor.indicativo,
                    indicativo))
                .ToList();

            if (encontrados.Count == 0)
            {
                texto.AppendLine(
                    indicativo +
                    ": no encontrado como seguidor de una pareja.");

                return;
            }

            foreach (var pareja in encontrados)
            {
                texto.AppendLine(
                    pareja.nombre +
                    " | Hora TWR: " +
                    HoraDeparturesP3(pareja.horaSeguidor05));

                texto.AppendLine(
                    "Distancia TWR: " +
                    NumeroDeparturesP3(
                        pareja.distanciaTWR, 5) +
                    " NM");

                if (incluirAltitud)
                {
                    texto.AppendLine(
                        "Diferencia altitudes TWR: " +
                        NumeroDeparturesP3(
                            pareja.diferenciaAltitudTWR, 1) +
                        " ft");
                }

                texto.AppendLine();
            }
        }

        private static string ResumirMinimoParejasP3(
            IEnumerable<ParejaEstadisticaP3> parejas,
            Func<ParejaEstadisticaP3, double> obtenerValor,
            string unidad,
            int decimales)
        {
            var validas = parejas
                .Select(p => new
                {
                    pareja = p,
                    valor = obtenerValor(p)
                })
                .Where(x =>
                    double.IsFinite(x.valor) &&
                    x.valor >= 0)
                .ToList();

            if (validas.Count == 0)
                return "NO DISPONIBLE";

            double minimo = validas.Min(x => x.valor);

            var empatadas = validas
                .Where(x => Math.Abs(x.valor - minimo) <= 1e-9)
                .ToList();

            // Limitar el texto para que el MessageBox
            // no crezca demasiado si existen muchos empates.
            string nombres = string.Join(
                "; ",
                empatadas
                    .Take(3)
                    .Select(x => x.pareja.nombre));

            if (empatadas.Count > 3)
            {
                nombres +=
                    "; y " + (empatadas.Count - 3) +
                    " parejas más empatadas";
            }

            return NumeroDeparturesP3(minimo, decimales) +
                " " + unidad +
                " | " + nombres;
        }

        private static List<ParejaEstadisticaP3>
            BuscarParejaDeparturesP3(
                List<ParejaEstadisticaP3> parejas,
                string precedente,
                string seguidor)
        {
            return parejas
                .Where(p =>
                    IndicativoIgualP3(
                        p.precedente.indicativo,
                        precedente) &&
                    IndicativoIgualP3(
                        p.seguidor.indicativo,
                        seguidor))
                .ToList();
        }

        private static bool AplicaEstelaEstadisticasP3(
            ParejaEstadisticaP3 pareja)
        {
            return
                SeparacionesEstela.MinimaTWR(
                    pareja.precedente.estela,
                    pareja.seguidor.estela).HasValue ||
                SeparacionesEstela.TiempoTWR(
                    pareja.precedente.estela,
                    pareja.seguidor.estela).HasValue ||
                SeparacionesEstela.MinimaTMA(
                    pareja.precedente.estela,
                    pareja.seguidor.estela).HasValue;
        }

        private static void AñadirParejaEstelaP3(
            StringBuilder texto,
            List<ParejaEstadisticaP3> parejas,
            string precedente,
            string seguidor)
        {
            var encontradas = BuscarParejaDeparturesP3(
                parejas, precedente, seguidor);

            if (encontradas.Count == 0)
            {
                texto.AppendLine(
                    precedente + " → " + seguidor +
                    ": no encontrada como pareja consecutiva.");

                return;
            }

            foreach (var pareja in encontradas)
            {
                double? minimo = SeparacionesEstela.TiempoTWR(
                    pareja.precedente.estela,
                    pareja.seguidor.estela);

                texto.AppendLine(
                    pareja.nombre +
                    " | Intervalo 0,5 NM: " +
                    NumeroDeparturesP3(
                        pareja.intervalo05, 3) +
                    " s");

                texto.AppendLine(
                    "Tiempo mínimo estela TWR: " +
                    (minimo.HasValue
                        ? NumeroDeparturesP3(minimo.Value, 0) + " s"
                        : "SIN MÍNIMO TEMPORAL ESPECÍFICO"));
            }
        }

        private static void AñadirCombinacionesCriticasP3(
            StringBuilder texto,
            List<ParejaEstadisticaP3> parejas)
        {
            var combinaciones = parejas
                .Select(p => new
                {
                    precedente =
                        SeparacionesEstela.NormalizarCategoria(
                            p.precedente.estela),

                    seguidor =
                        SeparacionesEstela.NormalizarCategoria(
                            p.seguidor.estela),

                    distancia = SeparacionesEstela.MinimaTWR(
                        p.precedente.estela,
                        p.seguidor.estela),

                    tiempo = SeparacionesEstela.TiempoTWR(
                        p.precedente.estela,
                        p.seguidor.estela)
                })
                .GroupBy(x => new
                {
                    x.precedente,
                    x.seguidor
                })
                .Select(g => g.First())
                .ToList();

            var conDistancia = combinaciones
                .Where(x => x.distancia.HasValue)
                .ToList();

            if (conDistancia.Count > 0)
            {
                double maxima = conDistancia
                    .Max(x => x.distancia!.Value);

                texto.AppendLine(
                    "Mayor distancia mínima estela observada: " +
                    NumeroDeparturesP3(maxima, 0) +
                    " NM | " +
                    string.Join(
                        ", ",
                        conDistancia
                            .Where(x => x.distancia == maxima)
                            .Select(x =>
                                x.precedente + " → " + x.seguidor)));
            }

            var conTiempo = combinaciones
                .Where(x => x.tiempo.HasValue)
                .ToList();

            if (conTiempo.Count > 0)
            {
                double maximo = conTiempo
                    .Max(x => x.tiempo!.Value);

                texto.AppendLine(
                    "Mayor tiempo mínimo estela observado: " +
                    NumeroDeparturesP3(maximo, 0) +
                    " s | " +
                    string.Join(
                        ", ",
                        conTiempo
                            .Where(x => x.tiempo == maximo)
                            .Select(x =>
                                x.precedente + " → " + x.seguidor)));
            }
        }

        private static void AñadirEstelaTMAP3(
            StringBuilder texto,
            List<ParejaEstadisticaP3> parejas,
            string precedente,
            string seguidor)
        {
            var encontradas = BuscarParejaDeparturesP3(
                parejas, precedente, seguidor);

            if (encontradas.Count == 0)
            {
                texto.AppendLine(
                    precedente + " → " + seguidor +
                    ": no encontrada como pareja consecutiva.");

                return;
            }

            foreach (var pareja in encontradas)
            {
                double? minimo = SeparacionesEstela.MinimaTMA(
                    pareja.precedente.estela,
                    pareja.seguidor.estela);

                texto.AppendLine(
                    pareja.nombre +
                    " | Mínimo requerido estela TMA: " +
                    (minimo.HasValue
                        ? NumeroDeparturesP3(minimo.Value, 0) + " NM"
                        : "SIN MÍNIMO ESPECÍFICO"));

                texto.AppendLine(
                    "Menor distancia horizontal TMA observada: " +
                    NumeroDeparturesP3(
                        pareja.distanciaMinimaTMA, 5) +
                    " NM");
            }
        }

        private static void AñadirClasificacionLoAP3(
            StringBuilder texto,
            string indicativo,
            AnalizadorLoAP3 analizador)
        {
            var vuelos = planesLEBL
                .Where(p => IndicativoIgualP3(
                    p.indicativo, indicativo))
                .OrderBy(p => p.atot)
                .ToList();

            if (vuelos.Count == 0)
            {
                texto.AppendLine(
                    indicativo + ": vuelo no encontrado.");

                return;
            }

            foreach (var vuelo in vuelos)
            {
                string categoria =
                    analizador.ObtenerCategoria(vuelo.tipoAeronave);

                string descripcion = categoria switch
                {
                    "HP" => "High Performance",
                    "R" => "Reactor",
                    "LP" => "Low Performance",
                    "NR+" => "No reactor: TAS > 210 kt",
                    "NR-" => "No reactor: 160 < TAS ≤ 210 kt",
                    "NR" => "No reactor: TAS < 160 kt",
                    _ => "NO DISPONIBLE"
                };

                bool encontrado = analizador
                    .ModeloEncontradoEnExcel(vuelo.tipoAeronave);

                texto.AppendLine(
                    indicativo +
                    " | Modelo: " + vuelo.tipoAeronave +
                    " | Clasificación LoA: " +
                    categoria + " (" + descripcion + ")" +
                    (!encontrado && categoria == "R"
                        ? " [R por regla del enunciado]"
                        : ""));
            }
        }

        private static string SIDDeparturesP3(PlanVueloP3 plan)
        {
            string original = (plan.procDesp ?? "").Trim();

            if (original != "" && original != "-")
                return original;

            string inferida = (plan.sidDetectada ?? "").Trim();

            return inferida != "" && inferida != "-"
                ? inferida + " [inferida]"
                : "NO IDENTIFICADA";
        }

        private static string GrupoDeparturesP3(PlanVueloP3 plan)
        {
            string grupo = (plan.grupoSID ?? "")
                .Trim()
                .ToUpperInvariant();

            return grupo == "G1" ||
                   grupo == "G2" ||
                   grupo == "G3"
                ? grupo
                : "";
        }

        private static void AñadirSIDParejaP3(
            StringBuilder texto,
            List<ParejaEstadisticaP3> parejas,
            string precedente,
            string seguidor)
        {
            var encontradas = BuscarParejaDeparturesP3(
                parejas, precedente, seguidor);

            if (encontradas.Count == 0)
            {
                texto.AppendLine(
                    precedente + " → " + seguidor +
                    ": no encontrada como pareja consecutiva.");

                return;
            }

            foreach (var pareja in encontradas)
            {
                string grupoPrecedente =
                    GrupoDeparturesP3(pareja.precedente);

                string grupoSeguidor =
                    GrupoDeparturesP3(pareja.seguidor);

                string comparacion =
                    grupoPrecedente == "" || grupoSeguidor == ""
                        ? "GRUPO SID NO DETERMINABLE"
                        : grupoPrecedente == grupoSeguidor
                            ? "MISMO GRUPO SID"
                            : "DISTINTO GRUPO SID";

                texto.AppendLine(pareja.nombre);

                texto.AppendLine(
                    "SID: " +
                    SIDDeparturesP3(pareja.precedente) +
                    " [" +
                    (grupoPrecedente == "" ? "?" : grupoPrecedente) +
                    "] / " +
                    SIDDeparturesP3(pareja.seguidor) +
                    " [" +
                    (grupoSeguidor == "" ? "?" : grupoSeguidor) +
                    "]");

                texto.AppendLine("LoA: " + comparacion);
            }
        }

        private static void AñadirMinimoLoAP3(
            StringBuilder texto,
            List<ParejaEstadisticaP3> parejas,
            AnalizadorLoAP3 analizador,
            string precedente,
            string seguidor)
        {
            var encontradas = BuscarParejaDeparturesP3(
                parejas, precedente, seguidor);

            if (encontradas.Count == 0)
            {
                texto.AppendLine(
                    precedente + " → " + seguidor +
                    ": no encontrada como pareja consecutiva.");

                return;
            }

            foreach (var pareja in encontradas)
            {
                ResultadoLoAP3 resultado =
                    analizador.Evaluar(
                        pareja.precedente,
                        pareja.seguidor,
                        pareja.distanciaTWR);

                texto.AppendLine(
                    pareja.nombre +
                    " | Mínimo LoA requerido: " +
                    (double.IsFinite(resultado.minimaNM)
                        ? NumeroDeparturesP3(
                            resultado.minimaNM, 0) + " NM"
                        : "NO DETERMINABLE: " + resultado.estado));
            }
        }
        // ======================================================
        // ESTADÍSTICAS NADP
        // ======================================================

        private const double elevacionNADPEstadisticasFt = 14.0;
        private const double huecoNADPEstadisticasS = 12.5;

        public static void MostrarEstadisticasNADP(
            IWin32Window ventana,
            List<AvionSimulacion> aviones,
            Func<
                AvionSimulacion,
                List<MenuSimulacion.MuestraTrayectoriaP3>>
                obtenerTrayectoria)
        {
            try
            {
                if (aviones == null ||
                    !aviones.Any(a =>
                        a?.planVuelo != null &&
                        string.Equals(
                            a.planVuelo.pistaDespegue?.Trim(),
                            "24L",
                            StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(
                        ventana,
                        "Primero carga los datos radar y los planes " +
                        "de vuelo de la 24L.",
                        "Estadísticas NADP",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                // Reutilizar exactamente el analizador del CSV NADP.
                List<ResultadoNADP> resultados =
                    AnalizadorNADP.Analizar(
                        aviones,
                        obtenerTrayectoria);

                // Detectar asociaciones duplicadas antes de calcular
                // recuentos y medias.
                var duplicados = resultados
                    .GroupBy(r =>
                        ClavePlanEstadisticasP3(r.plan))
                    .Where(g => g.Count() > 1)
                    .ToList();

                if (duplicados.Count > 0)
                {
                    throw new InvalidOperationException(
                        "Hay vuelos duplicados en el estudio NADP. " +
                        "Revisa las asignaciones antes de obtener " +
                        "las estadísticas.");
                }

                var texto = new StringBuilder();

                texto.AppendLine("NADP — DESPEGUES 24L");
                texto.AppendLine();

                texto.AppendLine(
                    "Vuelos estudiados: " + resultados.Count);

                texto.AppendLine(
                    "Con IAS800 disponible: " +
                    resultados.Count(r =>
                        double.IsFinite(r.nivel800.ias)));

                texto.AppendLine(
                    "Con IAS3000 disponible: " +
                    resultados.Count(r =>
                        double.IsFinite(r.nivel3000.ias)));

                texto.AppendLine();

                texto.AppendLine(
                    "NADP 1: " +
                    resultados.Count(r => r.nadp == "NADP 1"));

                texto.AppendLine(
                    "NADP 2: " +
                    resultados.Count(r => r.nadp == "NADP 2"));

                texto.AppendLine(
                    "SIN DATOS: " +
                    resultados.Count(r => r.nadp == "SIN DATOS"));

                texto.AppendLine();

                texto.AppendLine(
                    "Umbral IAS: " +
                    AnalizadorNADP.umbralDiferenciaIAS +
                    " kt");

                texto.AppendLine();

                AñadirNivelNADPEstadisticas(
                    texto,
                    resultados,
                    "SWT220");

                AñadirNivelNADPEstadisticas(
                    texto,
                    resultados,
                    "VLG2974");

                AñadirNivelNADPEstadisticas(
                    texto,
                    resultados,
                    "RYR6QP");

                // 11:20:01.734 expresado en segundos del día.
                double horaRYR6QP =
                    11 * 3600 + 20 * 60 + 1.734;

                AñadirConsultaInstanteNADP(
                    texto,
                    aviones,
                    "RYR6QP",
                    horaRYR6QP,
                    incluirIAS: false);

                // 03:49:09.859 expresado en segundos del día.
                double horaBCS3WP =
                    3 * 3600 + 49 * 60 + 9.859;

                AñadirConsultaInstanteNADP(
                    texto,
                    aviones,
                    "BCS3WP",
                    horaBCS3WP,
                    incluirIAS: true);

                texto.AppendLine(
                    "Media IAS a 800 ft: " +
                    MediaIASEstadisticasNADP(
                        resultados.Select(r =>
                            r.nivel800.iasEnNivel)));

                texto.AppendLine(
                    "Media IAS a 3000 ft: " +
                    MediaIASEstadisticasNADP(
                        resultados.Select(r =>
                            r.nivel3000.iasEnNivel)));

                var vuelosCompletos = resultados
                    .Where(r =>
                        double.IsFinite(r.nivel800.iasEnNivel) &&
                        double.IsFinite(r.nivel3000.iasEnNivel))
                    .ToList();

                texto.AppendLine();

                texto.AppendLine(
                    "Vuelos con ambas IAS: " +
                    vuelosCompletos.Count);

                texto.AppendLine(
                    "Media IAS800 (mismos vuelos): " +
                    MediaIASEstadisticasNADP(
                        vuelosCompletos.Select(r =>
                            r.nivel800.iasEnNivel)));

                texto.AppendLine(
                    "Media IAS3000 (mismos vuelos): " +
                    MediaIASEstadisticasNADP(
                        vuelosCompletos.Select(r =>
                            r.nivel3000.iasEnNivel)));

                texto.AppendLine();
                texto.AppendLine(
                    "Niveles 800/3000 ft: altura sobre aeródromo (AAL).");

                texto.AppendLine(
                    "Altitudes consultadas: corregidas por QNH.");

                texto.AppendLine(
                    "IAS: primera muestra válida desde cada nivel.");

                MessageBox.Show(
                    ventana,
                    texto.ToString(),
                    "Estadísticas NADP",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ventana,
                    "No se han podido obtener las estadísticas NADP:\n" +
                    ex.Message,
                    "Estadísticas NADP",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string NumeroEstadisticasNADP(
            double valor,
            int decimales = 3)
        {
            return double.IsFinite(valor)
                ? valor.ToString(
                    "F" + decimales,
                    CultureInfo.GetCultureInfo("es-ES"))
                : "NO DISPONIBLE";
        }

        private static string HoraEstadisticasNADP(
            double segundos)
        {
            if (!double.IsFinite(segundos) || segundos < 0)
                return "NO DISPONIBLE";

            return TimeSpan.FromSeconds(segundos)
                .ToString(@"hh\:mm\:ss\.fff");
        }

        private static string MediaIASEstadisticasNADP(
            IEnumerable<double> valores)
        {
            var disponibles = valores
                .Where(v =>
                    double.IsFinite(v) &&
                    v > 0)
                .ToList();

            if (disponibles.Count == 0)
                return "NO DISPONIBLE (n = 0)";

            return
                NumeroEstadisticasNADP(
                    disponibles.Average(), 3) +
                " kt (n = " +
                disponibles.Count + ")";
        }

        private static void AñadirNivelNADPEstadisticas(
    StringBuilder texto,
    List<ResultadoNADP> resultados,
    string indicativo)
        {
            var encontrados = resultados
                .Where(r =>
                    string.Equals(
                        r.plan.indicativo?.Trim(),
                        indicativo,
                        StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r.plan.atot)
                .ToList();

            if (encontrados.Count == 0)
            {
                texto.AppendLine(
                    indicativo + ": no encontrado.");

                texto.AppendLine();

                return;
            }

            foreach (ResultadoNADP r in encontrados)
            {
                texto.AppendLine(
                    indicativo +
                    " | ATOT: " +
                    HoraEstadisticasNADP(r.plan.atot));

                texto.AppendLine(
                    "Primera detección 800 ft: " +
                    HoraEstadisticasNADP(
                        r.nivel800.tiempoNivel));

                texto.AppendLine(
                    "IAS800: " +
                    NumeroEstadisticasNADP(
                        r.nivel800.ias) + " kt");

                texto.AppendLine(
                    "Timestamp IAS800: " +
                    HoraEstadisticasNADP(
                        r.nivel800.tiempoIAS));

                texto.AppendLine(
                    "Altura muestra: " +
                    NumeroEstadisticasNADP(
                        r.nivel800.alturaAAL) + " ft AAL");

                texto.AppendLine(
                    "IAS3000: " +
                    NumeroEstadisticasNADP(
                        r.nivel3000.ias) + " kt");

                texto.AppendLine(
                    "Timestamp IAS3000: " +
                    HoraEstadisticasNADP(
                        r.nivel3000.tiempoIAS));

                texto.AppendLine(
                    "Altura muestra: " +
                    NumeroEstadisticasNADP(
                        r.nivel3000.alturaAAL) + " ft AAL");

                texto.AppendLine(
                    "Diferencia IAS: " +
                    NumeroEstadisticasNADP(
                        r.diferenciaIAS) + " kt");

                texto.AppendLine(
                    "Clasificación: " + r.nadp);

                texto.AppendLine();
            }
        }

        private sealed class ValorInstanteNADP
        {
            public double valor = double.NaN;
            public string metodo = "SIN DATOS SUFICIENTES";
        }

        private static ValorInstanteNADP
            ObtenerValorInstanteNADP(
                List<TiraDatosDecod048> datos,
                double instante,
                Func<TiraDatosDecod048, double> obtenerValor)
        {
            // Altitud e IAS se consultan por separado:
            // puede existir una aunque falte la otra.
            var muestras = datos
                .Select(d => new
                {
                    tiempo = d.TimeOfDay,
                    valor = obtenerValor(d)
                })
                .Where(m =>
                    double.IsFinite(m.tiempo) &&
                    double.IsFinite(m.valor))
                .OrderBy(m => m.tiempo)
                .ToList();

            // Tolerancia de medio milisegundo:
            // permite consultar timestamps mostrados con 3 decimales.
            var exactas = muestras
                .Where(m =>
                    Math.Abs(m.tiempo - instante) <= 0.0005)
                .ToList();

            if (exactas.Count > 0)
            {
                double minimo = exactas.Min(m => m.valor);
                double maximo = exactas.Max(m => m.valor);

                if (maximo - minimo > 1e-6)
                {
                    return new ValorInstanteNADP
                    {
                        metodo =
                            "DATOS CONTRADICTORIOS EN EL MISMO INSTANTE"
                    };
                }

                return new ValorInstanteNADP
                {
                    valor = exactas[0].valor,
                    metodo = "MUESTRA ORIGINAL"
                };
            }

            var anterior = muestras
                .LastOrDefault(m => m.tiempo < instante);

            var posterior = muestras
                .FirstOrDefault(m => m.tiempo > instante);

            if (anterior == null || posterior == null)
            {
                return new ValorInstanteNADP
                {
                    metodo = "SIN MUESTRAS A AMBOS LADOS"
                };
            }

            double intervalo =
                posterior.tiempo - anterior.tiempo;

            if (intervalo <= 0 ||
                intervalo > huecoNADPEstadisticasS)
            {
                return new ValorInstanteNADP
                {
                    metodo =
                        "HUECO TEMPORAL SUPERIOR A " +
                        huecoNADPEstadisticasS.ToString(
                            "0.###",
                            CultureInfo.GetCultureInfo("es-ES")) +
                        " S"
                };
            }

            // Comprobar si existen valores contradictorios
            // en alguno de los extremos de la interpolación.
            foreach (double extremo in new[]
            {
        anterior.tiempo,
        posterior.tiempo
    })
            {
                var valoresExtremo = muestras
                    .Where(m => m.tiempo == extremo)
                    .Select(m => m.valor)
                    .ToList();

                if (valoresExtremo.Max() -
                    valoresExtremo.Min() > 1e-6)
                {
                    return new ValorInstanteNADP
                    {
                        metodo =
                            "DATOS CONTRADICTORIOS EN LA INTERPOLACIÓN"
                    };
                }
            }

            double fraccion =
                (instante - anterior.tiempo) / intervalo;

            return new ValorInstanteNADP
            {
                valor =
                    anterior.valor +
                    fraccion *
                    (posterior.valor - anterior.valor),

                metodo =
                    "INTERPOLADA ENTRE " +
                    HoraEstadisticasNADP(anterior.tiempo) +
                    " Y " +
                    HoraEstadisticasNADP(posterior.tiempo)
            };
        }

        private static void AñadirConsultaInstanteNADP(
            StringBuilder texto,
            List<AvionSimulacion> aviones,
            string indicativo,
            double instante,
            bool incluirIAS)
        {
            var encontrados = aviones
                .Where(a =>
                    a?.planVuelo != null &&

                    string.Equals(
                        a.planVuelo.pistaDespegue?.Trim(),
                        "24L",
                        StringComparison.OrdinalIgnoreCase) &&

                    string.Equals(
                        a.planVuelo.indicativo?.Trim(),
                        indicativo,
                        StringComparison.OrdinalIgnoreCase) &&

                    double.IsFinite(a.planVuelo.atot) &&
                    instante >= a.planVuelo.atot &&
                    instante <= a.planVuelo.atot + 1200)
                .ToList();

            texto.AppendLine(
                indicativo +
                " a las " +
                HoraEstadisticasNADP(instante));

            if (encontrados.Count != 1)
            {
                texto.AppendLine(
                    encontrados.Count == 0
                        ? "No se encuentra un vuelo válido para ese instante."
                        : "Hay varias asociaciones: revisar el vuelo.");

                texto.AppendLine();
                return;
            }

            AvionSimulacion avion = encontrados[0];

            var datos = avion.mensajesRadarP3?
                .Where(m => m != null && m.categoria == 48)
                .Select(m => m.tira)
                .OfType<TiraDatosDecod048>()
                .Where(d =>
                    double.IsFinite(d.TimeOfDay) &&
                    d.TimeOfDay >= avion.planVuelo.atot &&
                    d.TimeOfDay <= avion.planVuelo.atot + 1200 &&
                    d.CommACAScapability != null &&
                    (d.CommACAScapability.STAT == 0 ||
                     d.CommACAScapability.STAT == 2))
                .OrderBy(d => d.TimeOfDay)
                .ToList()
                ?? new List<TiraDatosDecod048>();

            ValorInstanteNADP altitud =
                ObtenerValorInstanteNADP(
                    datos,
                    instante,
                    d =>
                    {
                        if (d.FL == null ||
                            d.FL.V != 0 ||
                            !double.IsFinite(d.FL.FL))
                        {
                            return double.NaN;
                        }

                        return d.altitudQNHFt;
                    });

            texto.AppendLine(
                "Altitud QNH: " +
                NumeroEstadisticasNADP(altitud.valor) +
                " ft");

            texto.AppendLine(
                "Método altitud: " + altitud.metodo);

            if (double.IsFinite(altitud.valor))
            {
                texto.AppendLine(
                    "Altura sobre aeródromo: " +
                    NumeroEstadisticasNADP(
                        altitud.valor -
                        elevacionNADPEstadisticasFt) +
                    " ft AAL");
            }

            if (incluirIAS)
            {
                ValorInstanteNADP ias =
                    ObtenerValorInstanteNADP(
                        datos,
                        instante,
                        d =>
                        {
                            double valor =
                                d.ModeS?.BDS60?.IAS ??
                                double.NaN;

                            return double.IsFinite(valor) &&
                                   valor > 0
                                ? valor
                                : double.NaN;
                        });

                texto.AppendLine(
                    "IAS: " +
                    NumeroEstadisticasNADP(ias.valor) +
                    " kt");

                texto.AppendLine(
                    "Método IAS: " + ias.metodo);
            }

            texto.AppendLine();
        }

        // ======================================================
        // ESTADÍSTICAS VIRAJES 24L
        // ======================================================

        public static void MostrarEstadisticasVirajes24L(
    IWin32Window ventana,
    List<AvionSimulacion> aviones)
        {
            try
            {
                if (aviones == null ||
                    !aviones.Any(a =>
                        a?.planVuelo != null &&
                        string.Equals(
                            a.planVuelo.pistaDespegue?.Trim(),
                            "24L",
                            StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(
                        ventana,
                        "Primero carga los datos radar " +
                        "y los planes de vuelo.",
                        "Estadísticas virajes 24L",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                var resultados =
                    AnalizadorVirajes24L.Analizar(aviones);

                bool duplicados = resultados
                    .GroupBy(r => new
                    {
                        indicativo =
                            r.plan.indicativo?.Trim()
                                .ToUpperInvariant(),

                        atot = r.plan.atot,

                        pista = r.plan.pistaDespegue
                    })
                    .Any(g => g.Count() > 1);

                if (duplicados)
                {
                    throw new InvalidOperationException(
                        "Existen vuelos duplicados.");
                }

                var texto = new StringBuilder();

                texto.AppendLine("VIRAJES 24L");
                texto.AppendLine();

                texto.AppendLine(
                    "Vuelos estudiados: " +
                    resultados.Count);

                texto.AppendLine(
                    "Giros detectados: " +
                    resultados.Count(r =>
                        r.giroDetectado));

                texto.AppendLine(
                    "Sin datos: " +
                    resultados.Count(r =>
                        !r.giroDetectado));

                texto.AppendLine();

                texto.AppendLine("HEADING A 500 FT");

                texto.AppendLine(
                    "Con HDG disponible: " +
                    resultados.Count(r =>
                        double.IsFinite(r.hdg500ft)));

                texto.AppendLine(
                    "Sin HDG disponible: " +
                    resultados.Count(r =>
                        !double.IsFinite(r.hdg500ft)));

                texto.AppendLine();

                texto.AppendLine("RADIAL 234");

                texto.AppendLine(
                    "Cruzan: " +
                    resultados.Count(r =>
                        r.cruzaRadial234 == true));

                texto.AppendLine(
                    "Sin cruce observado: " +
                    resultados.Count(r =>
                        r.cruzaRadial234 == false));

                texto.AppendLine(
                    "Sin datos: " +
                    resultados.Count(r =>
                        r.cruzaRadial234 == null));

                texto.AppendLine();

                var encontrados = resultados
                    .Where(r =>
                        string.Equals(
                            r.plan.indicativo?.Trim(),
                            "VLG2472",
                            StringComparison.OrdinalIgnoreCase))
                    .OrderBy(r => r.plan.atot)
                    .ToList();

                if (encontrados.Count == 0)
                {
                    texto.AppendLine(
                        "VLG2472: NO ENCONTRADO.");
                }

                foreach (var r in encontrados)
                {
                    texto.AppendLine(
                        "VLG2472 | ATOT: " +
                        HoraEstadisticasVirajes(
                            r.plan.atot));

                    texto.AppendLine(
                        "HDG inicio viraje: " +
                        NumeroEstadisticasVirajes(
                            r.hdgInicio) + "°");

                    texto.AppendLine(
                        "Hora inicio viraje: " +
                        HoraEstadisticasVirajes(
                            r.tiempoInicioEstimado));

                    texto.AppendLine(
                        "Hora muestra HDG: " +
                        HoraEstadisticasVirajes(
                            r.tiempoHDGInicio));

                    texto.AppendLine(
                        "Altitud inicio: " +
                        NumeroEstadisticasVirajes(
                            r.altitudEstimada) + " ft");

                    texto.AppendLine(
                        "Método: " + r.metodo);

                    texto.AppendLine();

                    texto.AppendLine(
                        "HDG a 500 ft: " +
                        NumeroEstadisticasVirajes(
                            r.hdg500ft) + "°");

                    texto.AppendLine(
                        "Hora muestra HDG: " +
                        HoraEstadisticasVirajes(
                            r.tiempoHDG500ft));

                    texto.AppendLine(
                        "Altitud real de la muestra: " +
                        NumeroEstadisticasVirajes(
                            r.altitud500ft) + " ft");

                    texto.AppendLine(
                        "Resultado estimado: " +
                        r.estado500ft);
                    texto.AppendLine();

                    texto.AppendLine(
                        "FINAL DEL VIRAJE");

                    texto.AppendLine(
                        "HDG estabilizado: " +
                        NumeroEstadisticasVirajes(
                            r.hdgFinal) + "°");

                    texto.AppendLine(
                        "Hora fin viraje: " +
                        HoraEstadisticasVirajes(
                            r.tiempoFinViraje));

                    texto.AppendLine(
                        "Altitud fin viraje: " +
                        NumeroEstadisticasVirajes(
                            r.altitudFinViraje) + " ft");

                    texto.AppendLine(
                        "Duración viraje: " +
                        NumeroEstadisticasVirajes(
                            r.duracionViraje) + " s");

                    texto.AppendLine(
                        "Giro total: " +
                        NumeroEstadisticasVirajes(
                            r.giroTotal) + "°");
                }

                MessageBox.Show(
                    ventana,
                    texto.ToString(),
                    "Estadísticas virajes 24L",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ventana,
                    "Error al obtener las estadísticas:\n" +
                    ex.Message,
                    "Estadísticas virajes 24L",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string NumeroEstadisticasVirajes(
            double valor)
        {
            return double.IsFinite(valor)
                ? valor.ToString(
                    "F3",
                    CultureInfo.GetCultureInfo("es-ES"))
                : "NO DISPONIBLE";
        }

        private static string HoraEstadisticasVirajes(
            double segundos)
        {
            if (!double.IsFinite(segundos) || segundos < 0)
                return "NO DISPONIBLE";

            return TimeSpan.FromSeconds(segundos)
                .ToString(@"hh\:mm\:ss\.fff");
        }

        // ======================================================
        // ESTADÍSTICAS THR
        // ======================================================

        public static void MostrarEstadisticasTHR(
            IWin32Window ventana,
            List<AvionSimulacion> aviones,
            Action<List<ZonaTHR>>? mostrarPoligonos = null)
        {
            // Funciones locales: solo se utilizan en este bloque.
            string Numero(double valor, int decimales = 3)
            {
                return double.IsFinite(valor)
                    ? valor.ToString(
                        "F" + decimales,
                        CultureInfo.GetCultureInfo("es-ES"))
                    : "NO DISPONIBLE";
            }

            string Hora(double segundos)
            {
                if (!double.IsFinite(segundos) || segundos < 0)
                    return "NO DISPONIBLE";

                return TimeSpan.FromSeconds(segundos)
                    .ToString(@"hh\:mm\:ss\.fff");
            }

            string Booleano(bool? valor)
            {
                return valor.HasValue
                    ? (valor.Value ? "True" : "False")
                    : "NO DETERMINABLE";
            }

            try
            {
                if (aviones == null ||
                    !aviones.Any(a =>
                        a?.planVuelo != null &&
                        a.mensajesRadarP3 != null &&
                        a.mensajesRadarP3.Count > 0))
                {
                    MessageBox.Show(
                        ventana,
                        "Primero carga los datos radar y " +
                        "los planes de vuelo.",
                        "Estadísticas THR",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                var zonas = AnalizadorTHR.DefinirPoligonos(
                    longitudFiltroMetros: 600.0,
                    anchuraFiltroMetros: 150.0);

                var resultados = AnalizadorTHR.Analizar(
                    aviones,
                    zonas);

                if (resultados.Count == 0)
                {
                    MessageBox.Show(
                        ventana,
                        "No hay vuelos de las pistas 24L o 06R.",
                        "Estadísticas THR",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                bool hayDuplicados = resultados
                    .GroupBy(r => new
                    {
                        indicativo = (r.plan.indicativo ?? "")
                            .Trim()
                            .ToUpperInvariant(),

                        atot = r.plan.atot,

                        pista = (r.plan.pistaDespegue ?? "")
                            .Trim()
                            .ToUpperInvariant()
                    })
                    .Any(g => g.Count() > 1);

                if (hayDuplicados)
                {
                    throw new InvalidOperationException(
                        "Hay vuelos duplicados en el estudio THR. " +
                        "Revisa las asignaciones.");
                }

                mostrarPoligonos?.Invoke(zonas);

                var texto = new StringBuilder();

                texto.AppendLine("THR — DESPEGUES 24L Y 06R");
                texto.AppendLine();

                texto.AppendLine(
                    "Vuelos incluidos: " + resultados.Count +
                    " | 24L: " +
                    resultados.Count(r =>
                        r.plan.pistaDespegue == "24L") +
                    " | 06R: " +
                    resultados.Count(r =>
                        r.plan.pistaDespegue == "06R"));

                texto.AppendLine();

                texto.AppendLine(
                    "PASA: " +
                    resultados.Count(r =>
                        r.pasaPorTHR == true));

                texto.AppendLine(
                    "NO PASA: " +
                    resultados.Count(r =>
                        r.pasaPorTHR == false));

                texto.AppendLine(
                    "DATOS INSUFICIENTES: " +
                    resultados.Count(r =>
                        r.pasaPorTHR == null));

                texto.AppendLine();

                texto.AppendLine(
                    "Con IAS disponible: " +
                    resultados.Count(r =>
                        double.IsFinite(r.ias)));

                texto.AppendLine(
                    "Con altitud disponible: " +
                    resultados.Count(r =>
                        double.IsFinite(r.altitudQNH)));

                texto.AppendLine();

                string[] indicativos =
                {
            "RYR1FB",
            "VLG1265",
            "VLG6516",
            "TES231",
            "VLG3YR",
            "VLG7830"
        };

                foreach (string indicativo in indicativos)
                {
                    var encontrados = resultados
                        .Where(r =>
                            string.Equals(
                                r.plan.indicativo?.Trim(),
                                indicativo,
                                StringComparison.OrdinalIgnoreCase))
                        .OrderBy(r => r.plan.atot)
                        .ToList();

                    if (encontrados.Count == 0)
                    {
                        texto.AppendLine(
                            indicativo + ": NO ENCONTRADO");

                        texto.AppendLine();
                        continue;
                    }

                    foreach (var resultado in encontrados)
                    {
                        texto.AppendLine(
                            indicativo +
                            " [" + resultado.plan.pistaDespegue + "]" +
                            " | " + resultado.estado);

                        if (resultado.pasaPorTHR == true)
                        {
                            texto.AppendLine(
                                "IAS: " +
                                Numero(resultado.ias) +
                                " kt | Altitud QNH: " +
                                Numero(resultado.altitudQNH) +
                                " ft");

                            texto.AppendLine(
                                "Timestamp: " +
                                Hora(resultado.tiempoPaso));

                            texto.AppendLine(
                                "Muestras dentro del filtro: " +
                                resultado.muestrasDentroFiltro);
                        }

                        texto.AppendLine();
                    }
                }

                texto.AppendLine(
                    "POLÍGONOS WGS84 (latitud; longitud)");

                foreach (var zona in zonas)
                {
                    texto.AppendLine(
                        "Salida " + zona.pistaDespegue +
                        " → " + zona.umbralSobrevolado +
                        " | " +
                        Numero(zona.longitudMetros, 0) +
                        " × " +
                        Numero(zona.anchuraMetros, 0) +
                        " m");

                    for (int i = 0; i < zona.vertices.Count; i++)
                    {
                        var vertice = zona.vertices[i];

                        texto.AppendLine(
                            "V" + (i + 1) + ": " +
                            Numero(vertice.latitud, 8) +
                            "; " +
                            Numero(vertice.longitud, 8));
                    }
                }

                texto.AppendLine();
                texto.AppendLine(
                    "IAS en kt. Altitud corregida por QNH en ft.");

                texto.AppendLine(
                    "Muestra radar original dentro del filtro.");

                MessageBox.Show(
                    ventana,
                    texto.ToString(),
                    "Estadísticas THR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ventana,
                    "No se han podido obtener las estadísticas THR:\n" +
                    ex.Message,
                    "Estadísticas THR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}
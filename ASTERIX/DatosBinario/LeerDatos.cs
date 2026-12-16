using Archivos;
using DatosDecod;
using DatosDecod21;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics;

namespace Archvios
{
    public class LeerDatos
    {
        private readonly CorrectorQnh correctorQnh = new CorrectorQnh();

        // Detecciones exteriores para comprobar la salida de TMA
        public List<Mensaje> MensajesFueraZonaP3 { get; }
            = new List<Mensaje>();
        public double qnhReferencia { get; set; } = double.NaN;

        private readonly Dictionary<string, string> textosCompartidos =
    new Dictionary<string, string>(
        StringComparer.Ordinal);

        private string CompartirTexto(string texto)
        {
            if (string.IsNullOrEmpty(texto))
                return texto;

            if (textosCompartidos.TryGetValue(
                texto, out string existente))
            {
                return existente;
            }

            textosCompartidos.Add(texto, texto);

            return texto;
        }

        private void OptimizarMemoriaCAT48(
    TiraDatosDecod048 datos)
        {
            if (datos == null)
                return;

            datos.AircrftAddrs =
                CompartirTexto(datos.AircrftAddrs);

            datos.AircrftIddent =
                CompartirTexto(datos.AircrftIddent);

            if (datos.mode3 != null)
            {
                datos.mode3.reply =
                    CompartirTexto(datos.mode3.reply);
            }

            if (datos.TargetRep != null)
            {
                datos.TargetRep.TYP =
                    CompartirTexto(datos.TargetRep.TYP);

                datos.TargetRep.FOE_FRI =
                    CompartirTexto(datos.TargetRep.FOE_FRI);
            }

            if (datos.TrckStatus != null)
            {
                datos.TrckStatus.RAD =
                    CompartirTexto(datos.TrckStatus.RAD);

                datos.TrckStatus.CDM =
                    CompartirTexto(datos.TrckStatus.CDM);
            }

            if (datos.CommACAScapability != null)
            {
                datos.CommACAScapability.B1B =
                    CompartirTexto(
                        datos.CommACAScapability.B1B);
            }
        }

        public List<Mensaje> DatosProcesados(string nombreArchivo, IProgress<int> progreso = null)
        {
            ultimosBPS.Clear();
            ultimosTiemposBPS.Clear();
            correctorQnh.Reiniciar();
            MensajesFueraZonaP3.Clear();
            List<Mensaje> listaTiras = new List<Mensaje>();
            Queue<byte> cola = new Queue<byte>();

            using (FileStream fs = new FileStream(nombreArchivo, FileMode.Open, FileAccess.Read))
            {
                byte[] buffer = new byte[8 * 1024 * 1024];
                int leidos;

                long bytesTotales = fs.Length;
                int ultimoPorcentaje = -1;

                progreso?.Report(0);

                while ((leidos = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    for (int i = 0; i < leidos; i++)
                        cola.Enqueue(buffer[i]);

                    ProcesarMensajes(cola, listaTiras);

                    // Calcular el porcentaje de carga
                    int porcentaje = (int)(fs.Position * 100 / bytesTotales);

                    // Actualizar solo si cambia el porcentaje
                    if (porcentaje != ultimoPorcentaje)
                    {
                        progreso?.Report(porcentaje);
                        ultimoPorcentaje = porcentaje;
                    }
                }
            }

            // Procesar los mensajes restantes
            ProcesarMensajes(cola, listaTiras);

            progreso?.Report(100);

            var mensajesOrdenados =
    NormalizarYOrdenarTiempos(listaTiras);

            CompletarQNHDesdeAeropuerto(mensajesOrdenados);

            return mensajesOrdenados;
        }

        private void ProcesarMensajes(Queue<byte> cola, List<Mensaje> listaTiras)
        {
            while (true)
            {
                // ¿Hay al menos CAT + LEN?
                if (cola.Count < 3)
                    return;

                byte[] cabecera = cola.Take(3).ToArray();
                int longitud = (cabecera[1] << 8) | cabecera[2];
                int bytesMensaje = longitud - 3;

                // ¿Hay suficientes bytes para el mensaje completo?
                if (cola.Count < longitud)
                    return; // mensaje partido → esperar más datos

                // Extraer CAT + LEN
                byte categoria = cola.Dequeue();
                cola.Dequeue(); // MSB
                cola.Dequeue(); // LSB

                // Extraer el mensaje completo
                byte[] mensajeBytes = new byte[bytesMensaje];
                for (int i = 0; i < bytesMensaje; i++)
                    mensajeBytes[i] = cola.Dequeue();

                Queue<byte> colaMensaje = new Queue<byte>(mensajeBytes);

                // Decodificar

                if (categoria == 48)
                {
                    var tira48 = DecodificarCAT048(colaMensaje);
                    OptimizarMemoriaCAT48(tira48);
                    tira48.CompactarMemoria();

                    double lat = tira48.PositionCorrectedLatLonAlt[0];
                    double lon = tira48.PositionCorrectedLatLonAlt[1];

                    // Comprobar que la posición es válida
                    if (double.IsFinite(lat) && double.IsFinite(lon))
                    {
                        Mensaje mensaje = new Mensaje
                        {
                            categoria = categoria,
                            tira = tira48,
                            TransFijo = tira48.mode3.reply == "7777"
                        };

                        // Conservar los mensajes dentro de la zona de estudio
                        if (lat > 40.9 && lat < 41.7 &&
                            lon > 1.5 && lon < 2.6)
                        {
                            listaTiras.Add(mensaje);
                        }
                        else
                        {
                            // Conservar únicamente las detecciones exteriores
                            // que pueden utilizarse en el estudio P3.

                            if (!mensaje.TransFijo &&
                                tira48.TrckStatus.CNF != 1)
                            {
                                MensajesFueraZonaP3.Add(mensaje);
                            }
                        }
                    }
                }

                else if (categoria == 21)
                {
                    var tira21 = DecodificarCAT021(colaMensaje);
                    DetectarCambioBPS(tira21);

                    if (!double.IsNaN(tira21.FlightLevel) &&
                    tira21.FlightLevel < 60 &&
                    !string.IsNullOrEmpty(tira21.TargetAddress))
                    {
                        /*Debug.WriteLine(
                            "PRUEBA QNH | " +
                            "ADDR: " + tira21.TargetAddress +
                            " | TIEMPO: " + tira21.TimeReceptionPosition.ToString("F2") +
                            " | FL: " + tira21.FlightLevel.ToString("F2") +
                            " | BPS: " + tira21.BPS.ToString("F1") +
                            " | STD: " + tira21.ajusteEstandar +
                            " | QNH GUARDADO: " + tira21.qnhUtilizado.ToString("F1") +
                            " | ALT PRESION: " + tira21.altitudPresionFt.ToString("F1") +
                            " | ALT QNH: " + tira21.altitudQNHFt.ToString("F1")
                        );*/
                    }
                    if (tira21.TargetRep.GBS == 0)
                    {
                        if (tira21.PosWGS84HighRes[0] > 40.9 && //Descartar mensajes de aeronaves que no se encuentren dentro del filtro geográfico
                            tira21.PosWGS84HighRes[0] < 41.7 &&
                            tira21.PosWGS84HighRes[1] > 1.5 &&
                            tira21.PosWGS84HighRes[1] < 2.6)
                        {
                            listaTiras.Add(new Mensaje { categoria = categoria, tira = tira21, TransFijo = false });
                        }
                    }
                }
            }
        }

        private static void SaltarBytes(
    Queue<byte> cola,
    int cantidad)
        {
            if (cantidad < 0 || cola.Count < cantidad)
            {
                throw new System.IO.InvalidDataException(
                    "Campo ASTERIX incompleto al saltar bytes.");
            }

            for (int i = 0; i < cantidad; i++)
            {
                cola.Dequeue();
            }
        }


        // leer varios archivos asterix y eliminar los solapamientos antes de decodificar
        public List<Mensaje> DatosProcesadosMultiples(
    string[] archivos,
    IProgress<int> progreso = null)
        {
            if (archivos == null || archivos.Length == 0)
                return new List<Mensaje>();

            ultimosBPS.Clear();
            ultimosTiemposBPS.Clear();

            correctorQnh.Reiniciar();
            MensajesFueraZonaP3.Clear();
            textosCompartidos.Clear();

            progreso?.Report(0);

            // Leer los archivos progresivamente.

            List<byte[]> mensajesUnidos =
                LeerMensajesOriginales(archivos[0]);

            progreso?.Report(40 / archivos.Length);

            for (int i = 1; i < archivos.Length; i++)
            {
                List<byte[]> siguientes =
                    LeerMensajesOriginales(archivos[i]);

                mensajesUnidos = UnirSecuencias(
                    mensajesUnidos,
                    siguientes);

                progreso?.Report(
                    (int)((i + 1) * 40.0 / archivos.Length));
            }

            progreso?.Report(50);

            List<Mensaje> resultado = new List<Mensaje>();

            Queue<byte> cola = new Queue<byte>(256);

            int total = mensajesUnidos.Count;

            for (int i = 0; i < total; i++)
            {
                byte[] mensaje = mensajesUnidos[i];

                foreach (byte dato in mensaje)
                    cola.Enqueue(dato);

                ProcesarMensajes(cola, resultado);

                // Dejar de conservar los bytes originales
                // una vez decodificado el mensaje.

                mensajesUnidos[i] = null!;

                if (i % 10000 == 0)
                {
                    progreso?.Report(
                        50 + (int)((i + 1) * 49.0 / total));
                }
            }

            mensajesUnidos.Clear();
            mensajesUnidos.TrimExcess();

            var mensajesOrdenados =
                NormalizarYOrdenarTiempos(resultado);

            CompletarQNHDesdeAeropuerto(mensajesOrdenados);

            progreso?.Report(100);

            return mensajesOrdenados;
        }

        private static double ObtenerTiempo(Mensaje mensaje)
        {
            if (mensaje.tira is TiraDatosDecod048 radar)
                return radar.TimeOfDay;

            if (mensaje.tira is TiraDatosDecod021 adsb)
                return adsb.TimeReceptionPosition;

            return double.NaN;
        }

        private static List<Mensaje> NormalizarYOrdenarTiempos(
            List<Mensaje> mensajes)
        {
            const double segundosDia = 86400.0;
            const double medioDia = 43200.0;

            double mayorTiempo = double.NaN;

            // Recorrer en el orden original de la captura.
            // Los archivos deben haberse unido en orden cronológico.
            foreach (Mensaje mensaje in mensajes)
            {
                double tiempoOriginal = ObtenerTiempo(mensaje);

                if (!double.IsFinite(tiempoOriginal) ||
                    tiempoOriginal < 0 ||
                    tiempoOriginal >= segundosDia)
                {
                    continue;
                }

                double tiempoContinuo = tiempoOriginal;

                if (double.IsFinite(mayorTiempo))
                {
                    double inicioDia =
                        Math.Floor(mayorTiempo / segundosDia) * segundosDia;

                    tiempoContinuo = inicioDia + tiempoOriginal;

                    if (tiempoContinuo < mayorTiempo - medioDia)
                    {
                        // Paso de 23:xx a 00:xx: siguiente día.
                        tiempoContinuo += segundosDia;
                    }
                    else if (tiempoContinuo > mayorTiempo + medioDia)
                    {
                        // Mensaje retrasado del día anterior.
                        tiempoContinuo -= segundosDia;
                    }
                }

                if (mensaje.tira is TiraDatosDecod048 radar)
                {
                    radar.TimeOfDay = tiempoContinuo;
                }
                else if (mensaje.tira is TiraDatosDecod021 adsb)
                {
                    adsb.TimeReceptionPosition = tiempoContinuo;
                }

                if (!double.IsFinite(mayorTiempo) ||
                    tiempoContinuo > mayorTiempo)
                {
                    mayorTiempo = tiempoContinuo;
                }
            }

            // Ordenar también los pequeños retrocesos de un segundo.
            // OrderBy conserva el orden original entre tiempos iguales.
            return mensajes
                .OrderBy(m =>
                {
                    double tiempo = ObtenerTiempo(m);

                    return double.IsFinite(tiempo) && tiempo >= 0
                        ? tiempo
                        : double.PositiveInfinity;
                })
                .ToList();
        }

        // extraer los mensajes asterix completos sin decodificarlos
        private List<byte[]> LeerMensajesOriginales(string ruta)
        {
            List<byte[]> mensajes = new List<byte[]>();

            using (FileStream fs = new FileStream(
                ruta, FileMode.Open, FileAccess.Read))
            {
                while (fs.Position < fs.Length)
                {
                    byte[] cabecera = new byte[3];

                    int leidos = fs.Read(cabecera, 0, 3);

                    if (leidos == 0)
                        break;

                    if (leidos != 3)
                        throw new InvalidDataException(
                            "Cabecera ASTERIX incompleta: " + ruta);

                    // Comprobar que la categoría sea válida
                    if (cabecera[0] != 21 && cabecera[0] != 48)
                    {
                        throw new InvalidDataException(
                            "El archivo seleccionado no contiene mensajes ASTERIX CAT21 o CAT48."
                        );
                    }

                    int longitud = (cabecera[1] << 8) | cabecera[2];

                    if (longitud < 3 || longitud - 3 > fs.Length - fs.Position)
                        throw new InvalidDataException(
                            "Longitud ASTERIX no válida: " + ruta);

                    byte[] mensaje = new byte[longitud];

                    Array.Copy(cabecera, mensaje, 3);

                    int posicion = 3;

                    while (posicion < longitud)
                    {
                        int cantidad = fs.Read(
                            mensaje, posicion, longitud - posicion);

                        if (cantidad == 0)
                            throw new EndOfStreamException();

                        posicion += cantidad;
                    }

                    mensajes.Add(mensaje);
                }
            }

            return mensajes;
        }


        // combinar dos secuencias sin repetir su parte solapada
        private List<byte[]> UnirSecuencias(
    List<byte[]> primera,
    List<byte[]> segunda)
        {
            if (primera.Count == 0)
                return segunda;

            if (segunda.Count == 0)
                return primera;

            // Comprobar si un archivo ya está
            // completamente contenido en el otro.

            if (segunda.Count <= primera.Count &&
                BuscarSecuencia(primera, segunda) >= 0)
            {
                return primera;
            }

            if (primera.Count < segunda.Count &&
                BuscarSecuencia(segunda, primera) >= 0)
            {
                return segunda;
            }

            int solapamiento =
                CalcularSolapamiento(primera, segunda);

            primera.EnsureCapacity(
                primera.Count + segunda.Count - solapamiento);

            for (int i = solapamiento; i < segunda.Count; i++)
            {
                primera.Add(segunda[i]);
            }

            return primera;
        }

        private static bool MensajesIguales(
    byte[] primero,
    byte[] segundo)
        {
            return primero.AsSpan().SequenceEqual(segundo);
        }

        // buscar una secuencia completa dentro de otra mediante kmp
        private int BuscarSecuencia(
    List<byte[]> texto,
    List<byte[]> patron)
        {
            if (patron.Count == 0)
                return 0;

            if (patron.Count > texto.Count)
                return -1;

            int[] prefijos = CalcularPrefijos(patron);

            int j = 0;

            for (int i = 0; i < texto.Count; i++)
            {
                while (j > 0 &&
                       !MensajesIguales(texto[i], patron[j]))
                {
                    j = prefijos[j - 1];
                }

                if (MensajesIguales(texto[i], patron[j]))
                    j++;

                if (j == patron.Count)
                    return i - j + 1;
            }

            return -1;
        }


        // calcular cuántos mensajes finales coinciden con el inicio de otra captura
        private int CalcularSolapamiento(
    List<byte[]> primera,
    List<byte[]> segunda)
        {
            if (segunda.Count == 0)
                return 0;

            int[] prefijos = CalcularPrefijos(segunda);

            int j = 0;

            int inicio = Math.Max(
                0,
                primera.Count - segunda.Count);

            for (int i = inicio; i < primera.Count; i++)
            {
                byte[] mensaje = primera[i];

                while (j > 0 &&
                       (j == segunda.Count ||
                        !MensajesIguales(mensaje, segunda[j])))
                {
                    j = prefijos[j - 1];
                }

                if (j < segunda.Count &&
                    MensajesIguales(mensaje, segunda[j]))
                {
                    j++;
                }
            }

            return j;
        }


        // preparar la tabla de prefijos para comparar secuencias eficientemente
        private int[] CalcularPrefijos(
    List<byte[]> patron)
        {
            int[] prefijos = new int[patron.Count];

            int j = 0;

            for (int i = 1; i < patron.Count; i++)
            {
                while (j > 0 &&
                       !MensajesIguales(patron[i], patron[j]))
                {
                    j = prefijos[j - 1];
                }

                if (MensajesIguales(patron[i], patron[j]))
                    j++;

                prefijos[i] = j;
            }

            return prefijos;
        }


        private void SkipUnknownFRN(Queue<byte> q)
        {
            while (q.Count > 0)
                q.Dequeue();
        }

        private static readonly Dictionary<int, Action<Queue<byte>, TiraDatosDecod048>> decoders =
    new Dictionary<int, Action<Queue<byte>, TiraDatosDecod048>>
    {
        { 1,  (q, td) => td.DecDataSourceID(q) },
        { 2,  (q, td) => td.DecodeTimeOfDayFromBits(q) },
        { 3,  (q, td) => td.DecodeTargetRep(q) },
        { 4, (q, td) => td.DecodePosSlantPolarCoord(q) },
        { 5, (q, td)  => td.DecodeMode3A(q) },
        { 6,  (q, td) => td.DecodeFL(q) },
        { 7,  (q, td) => td.DecodeRadarPlot(q) },
        { 8,  (q, td) => td.DecodeAircraftAddress(q) },
        { 9,  (q, td) => td.DecodeAircraftID(q) },
        { 10, (q, td) => td.DecodeI048_250(q) },
        { 11, (q, td) => td.DecodeTrack(q) },
        { 12, (q, td) =>
            {
                q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue();
            }
        },
        { 13, (q, td) => td.DecodeTrackVelocityPolar(q) },
        { 14, (q, td) => td.DecodeTrackStatus(q) },
        { 15, (q, td) =>
            {
                q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue();
            }
        },
        { 16, (q, td) =>
            {
                byte b = q.Dequeue();
                List<int> bits = TiraDatosDecod048.ByteToBits(b);

                // FX = bit 7
                while (bits[7] == 1)
                {
                    b = q.Dequeue();
                    bits = TiraDatosDecod048.ByteToBits(b);
                }
            }
        },
        { 17, (q, td) =>
            {
                q.Dequeue(); q.Dequeue();
            }
        },
        { 18, (q, td) =>
            {
                q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue();
            }
        },
        { 19, (q, td) =>
            {
                q.Dequeue(); q.Dequeue();
            }
        },
        { 20, (q, td) =>
            {
                byte octInfo = q.Dequeue();
                List<int> bits = TiraDatosDecod048.ByteToBits(octInfo);

                if (bits[7] == 1)
                   { q.Dequeue(); }

                if (bits[0] == 1)
                {
                    q.Dequeue();
                    q.Dequeue();
                }
                if (bits[1] == 1)
                {
                    q.Dequeue(); q.Dequeue(); q.Dequeue();
                    q.Dequeue(); q.Dequeue(); q.Dequeue();
                    q.Dequeue();
                }
            }
        },
        { 21, (q, td) => td.DecodeCommACAScapability(q) }
    };


        public TiraDatosDecod048 DecodificarCAT048(Queue<byte> listaBytes)
        {
            TiraDatosDecod048 td = new TiraDatosDecod048();

            List<int> listaFRN = SacarFRNpresentes(listaBytes);

            foreach (int frn in listaFRN)
            {
                if (decoders.TryGetValue(frn, out var accion))
                    accion(listaBytes, td);
                else if (frn > 21)
                {
                    SkipUnknownFRN(listaBytes);
                    break;   // ya no hay nada más que decodificar
                }
            }
            if (!double.IsNaN(td.PosSlantPolarCoord[0]) && !double.IsNaN(td.PosSlantPolarCoord[1]))
            {
                td.ConvertToWGS84(41.3007023333, 2.1020581944, 27.257);
            }
            AplicarCorreccionQNH(td);
            return td;
        }

        private static readonly Dictionary<int, Action<Queue<byte>, TiraDatosDecod021>>
            decodersCAT021 =
            new Dictionary<int, Action<Queue<byte>, TiraDatosDecod021>>
            {
                { 1, (q, td) => td.DecDataSourceID(q) },

                { 2, (q, td) => td.DecodeTargetReportDescriptor(q)},

                { 3, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 4, (q, td) =>
                    {
                        q.Dequeue();
                    }
                },

                { 5, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue(); q.Dequeue();
                    }
                },

                { 6, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue();
                    }
                },

                { 7, (q, td) => td.DecodePosWGS84HighRes(q) },

                { 8, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue(); q.Dequeue();
                    }
                },

                { 9, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 10, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 11, (q, td) => td.DecodeTargetAddress(q) },

                { 12, (q, td) => td.DecodeTimeReceptionPosition(q) },

                { 13, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue();
                    }
                },

                { 14, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue(); q.Dequeue();
                    }
                },

                { 15, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue();
                    }
                },

                { 16, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 17, (q, td) =>
                    {
                        byte b = q.Dequeue();
                        List<int> listaBits = td.ByteToBits(b);
                        if (listaBits[7]==1)
                        {
                            b = q.Dequeue();
                            listaBits = td.ByteToBits(b);
                            if (listaBits[7]==1)
                            {
                                b = q.Dequeue();
                                listaBits = td.ByteToBits(b);
                                if (listaBits[7]==1)
                                {
                                    b = q.Dequeue();
                                    listaBits = td.ByteToBits(b);
                                }
                            }
                        }
                    }
                },

                { 18, (q, td) => q.Dequeue() },

                { 19, (q, td) => td.DecodeMode3A(q) },

                { 20, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 21, (q, td) => td.DecodeFlightLevel(q) },

                { 22, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 23, (q, td) => q.Dequeue() },

                { 24, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 25, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 26, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue();
                    }
                },

                { 27, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 28, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue(); q.Dequeue();
                    }
                },

                { 29, (q, td) => td.DecodeTargetIdentification(q) },

                { 30, (q, td) =>
                    {
                        q.Dequeue();
                    }
                },

                { 31, (q, td) =>
                    {
                        byte b = q.Dequeue();
                        List<int> listaBits = td.ByteToBits(b);
                        if (listaBits[7]==1)
                        {
                            q.Dequeue();
                        }
                        if (listaBits[3]==1)
                        {
                            q.Dequeue();
                        }
                        if (listaBits[2]==1)
                        {
                            q.Dequeue();
                            q.Dequeue();
                        }
                        if (listaBits[1]==1)
                        {
                            q.Dequeue();
                            q.Dequeue() ;
                        }
                        if (listaBits[0]==1)
                        {
                            q.Dequeue();
                            q.Dequeue();
                        }
                    }
                },

                { 32, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                { 33, (q, td) =>
                    {
                        q.Dequeue(); q.Dequeue();
                    }
                },

                {
                    34, (q, td) =>
                    {
                        if (q.Count < 1)
                        {
                            throw new System.IO.InvalidDataException(
                                "I021/110 incompleto.");
                        }

                        byte presencia = q.Dequeue();

                        // Esta implementación admite los subcampos definidos
                        // en la edición 2.1: TIS y TID.
                        if ((presencia & 0x01) != 0)
                        {
                            throw new System.IO.InvalidDataException(
                                "Extensión de presencia I021/110 no soportada.");
                        }

                        // TIS: subcampo extensible.
                        if ((presencia & 0x80) != 0)
                        {
                            byte octeto;

                            do
                            {
                                if (q.Count < 1)
                                {
                                    throw new System.IO.InvalidDataException(
                                        "Subcampo TIS incompleto.");
                                }

                                octeto = q.Dequeue();
                            }
                            while ((octeto & 0x01) != 0);
                        }

                        // TID: REP seguido de 15 bytes por punto.
                        if ((presencia & 0x40) != 0)
                        {
                            if (q.Count < 1)
                            {
                                throw new System.IO.InvalidDataException(
                                    "Subcampo TID incompleto: falta REP.");
                            }

                            int repeticiones = q.Dequeue();

                            SaltarBytes(q, repeticiones * 15);
                        }
                    }
                },

                { 35, (q, td) =>
                    {
                        q.Dequeue();
                    }
                },

                { 36, (q, td) =>
                    {
                        q.Dequeue();
                    }
                },

                { 37, (q, td) =>
                    {
                        byte b = q.Dequeue();
                        List<int> listaBits = td.ByteToBits(b);
                        if (listaBits[7]==1)
                        {
                            q.Dequeue();
                        }
                    }
                },

                { 38, (q, td) =>
                    {
                        q.Dequeue();
                    }
                },

                { 39, (q, td) =>
                    {
                        if (q.Count < 1)
                        {
                            throw new System.IO.InvalidDataException(
                                "I021/250 incompleto: falta REP.");
                        }

                        int repeticiones = q.Dequeue();

                        SaltarBytes(q, repeticiones * 8);
                    }
                },

                { 40, (q, td) => // I021/260: 7 bytes
                    {
                        q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue(); q.Dequeue();
                    }
                },

                { 41, (q, td) =>
                    {
                        q.Dequeue();
                    }
                },

                { 42, (q, td) =>
                    {
                        int contador = 0;
                        while (q.Count > 0)
                        {
                            byte b = q.Dequeue();
                            List<int> listaBits = td.ByteToBits(b);
                            int fx = listaBits[7];
                            listaBits.RemoveAt(7);
                            foreach (int bit in listaBits)
                            {
                                if (bit == 1)
                                {contador++; }
                            }
                            if (fx == 0)
                            {
                                break;
                            }
                        }
                        int j = 0;
                        while (j<contador)
                        {
                            q.Dequeue();
                            j ++;
                        }
                    }
                },

                { 48, (q, td) =>
                    {
                        td.DecodeReservedExp(q);
                    }
                },

                { 49, (q, td) =>
                    {
                        while (q.Count()>0)
                        {
                            q.Dequeue();
                        }
                    }
                }

            };

        public TiraDatosDecod021 DecodificarCAT021(Queue<byte> listaBytes)
        {
            TiraDatosDecod021 td = new TiraDatosDecod021();

            List<int> listaFRN = SacarFRNpresentes(listaBytes);

            foreach (int frn in listaFRN)
            {
                if (decodersCAT021.TryGetValue(frn, out var accion))
                    accion(listaBytes, td);
                else if (frn > 48)
                {
                    SkipUnknownFRN(listaBytes);
                    break;
                }
            }
            td.IdentificarAjusteBarometrico();
            AplicarCorreccionQNH(td);

            return td;
        }

        public List<int> SacarFRNpresentes(Queue<byte> ColaBytes)
        {
            List<int> listaBits = new List<int>();
            bool seguir = true;

            while (seguir)
            {
                byte b = ColaBytes.Dequeue();
                listaBits.AddRange(TiraDatosDecod048.ByteToBits(b));

                if (listaBits[listaBits.Count - 1] == 0)
                    seguir = false;
            }
            List<int> FRNpresentes = new List<int>();
            int frnBase = 1;   // FRN 1–7 en el primer octeto

            // Procesar cada octeto FSPEC
            for (int i = 0; i < listaBits.Count; i += 8)
            {
                List<int> octeto = listaBits.GetRange(i, 8);
                for (int bit = 0; bit < 7; bit++)
                {
                    if (octeto[bit] == 1)
                        FRNpresentes.Add(frnBase + bit);
                }
                bool fx = octeto[7] == 1;

                if (!fx)
                    break;

                frnBase += 7;
            }

            return FRNpresentes;
        }
        private readonly Dictionary<string, double> ultimosBPS = new Dictionary<string, double>();


        private readonly Dictionary<string, double> ultimosTiemposBPS =
            new Dictionary<string, double>();


        private void DetectarCambioBPS(TiraDatosDecod021 td)
        {
            if (td == null || string.IsNullOrEmpty(td.TargetAddress))
                return;

            if (double.IsNaN(td.BPS) || double.IsInfinity(td.BPS))
                return;

            string direccion = td.TargetAddress;
            double tiempo = td.TimeReceptionPosition;

            if (!ultimosBPS.TryGetValue(direccion, out double bpsReferencia))
            {
                ultimosBPS[direccion] = td.BPS;

                if (tiempo >= 0 && !double.IsInfinity(tiempo))
                    ultimosTiemposBPS[direccion] = tiempo;

                return;
            }

            double diferencia = td.BPS - bpsReferencia;

            if (Math.Abs(diferencia) < 3.0)
                return;

            string tiempoTranscurrido = "N/A";

            if (tiempo >= 0 &&
                !double.IsInfinity(tiempo) &&
                ultimosTiemposBPS.TryGetValue(direccion, out double tiempoAnterior))
            {
                double dt = tiempo - tiempoAnterior;

                if (dt < -43200)
                    dt += 86400;

                if (dt >= 0)
                    tiempoTranscurrido = dt.ToString("F2") + " s";
            }
            ultimosBPS[direccion] = td.BPS;

            if (tiempo >= 0 && !double.IsInfinity(tiempo))
                ultimosTiemposBPS[direccion] = tiempo;
        }

        private void AplicarCorreccionQNH(TiraDatosDecod021 td)
        {
            if (td == null)
            {
                return;
            }

            double qnh = correctorQnh.Obtener(
                td.TargetAddress,
                td.BPS,
                td.TimeReceptionPosition,
                qnhReferencia);

            td.CalcularAltitudBarometrica(qnh);
        }

        private void AplicarCorreccionQNH(TiraDatosDecod048 td)
        {
            if (td == null)
            {
                return;
            }

            td.altitudQNHFt = double.NaN;
            td.qnhUtilizado = double.NaN;

            // Actualizar el historial aunque no haya FL
            // o el avión esté por encima del umbral.
            double qnh = correctorQnh.Obtener(
                td.AircrftAddrs,
                td.BPS,
                td.TimeOfDay,
                qnhReferencia);

            if (!double.IsFinite(td.altitudPresionFt) ||
                td.altitudPresionFt >= 6000.0 ||
                !double.IsFinite(qnh))
            {
                return;
            }

            td.qnhUtilizado = qnh;

            td.altitudQNHFt =
                td.altitudPresionFt +
                (qnh - 1013.25) * 30.0;
        }

        private static double MedianaQNH(IEnumerable<double> valores)
        {
            var ordenados = valores
                .Where(double.IsFinite)
                .OrderBy(v => v)
                .ToArray();

            if (ordenados.Length == 0)
                return double.NaN;

            int centro = ordenados.Length / 2;

            if (ordenados.Length % 2 != 0)
                return ordenados[centro];

            return (ordenados[centro - 1] +
                    ordenados[centro]) / 2.0;
        }

        private static void CompletarQNHDesdeAeropuerto(
            List<Mensaje> mensajes)
        {
            const double intervaloSegundos = 300.0;
            const int minimoAeronaves = 3;

            // Recuperar las detecciones CAT48.
            var radar = mensajes
                .Where(m => m != null && m.categoria == 48)
                .Select(m => m.tira)
                .OfType<TiraDatosDecod048>()
                .Where(d => double.IsFinite(d.TimeOfDay) &&
                            d.TimeOfDay >= 0)
                .ToList();

            // Seleccionar aeronaves en tierra dentro del
            // entorno del aeropuerto de Barcelona.
            var referencias = radar
                .Where(d =>
                    d.CommACAScapability != null &&
                    (d.CommACAScapability.STAT == 1 ||
                     d.CommACAScapability.STAT == 3) &&

                    d.PositionCorrectedLatLonAlt != null &&
                    d.PositionCorrectedLatLonAlt.Count >= 2 &&

                    d.PositionCorrectedLatLonAlt[0] >= 41.26 &&
                    d.PositionCorrectedLatLonAlt[0] <= 41.32 &&
                    d.PositionCorrectedLatLonAlt[1] >= 2.04 &&
                    d.PositionCorrectedLatLonAlt[1] <= 2.12 &&

                    d.FL != null &&
                    d.FL.V == 0 &&

                    double.IsFinite(d.altitudPresionFt) &&
                    Math.Abs(d.altitudPresionFt) <= 200 &&

                    d.TrckStatus.CNF == 0 &&

                    !string.IsNullOrWhiteSpace(d.AircrftAddrs) &&
                    d.AircrftAddrs != "-1" &&
                    d.AircrftAddrs != "-" &&
                    d.AircrftAddrs != "000000" &&

                    double.IsFinite(d.BPS) &&
                    d.BPS >= 950 &&
                    d.BPS <= 1050)
                .GroupBy(d =>
                    (long)Math.Floor(
                        d.TimeOfDay / intervaloSegundos));

            var qnhPorIntervalo =
                new Dictionary<long, double>();

            foreach (var intervalo in referencias)
            {
                // Cada aeronave aporta un único valor.
                // Evitamos que una aeronave estacionada
                // durante mucho tiempo domine el cálculo.
                var presiones = intervalo
                    .GroupBy(
                        d => d.AircrftAddrs,
                        StringComparer.OrdinalIgnoreCase)
                    .Select(g =>
                        MedianaQNH(g.Select(d => d.BPS)))
                    .Where(double.IsFinite)
                    .ToList();

                if (presiones.Count < minimoAeronaves)
                    continue;

                double referencia = MedianaQNH(presiones);

                // Comprobar que al menos dos tercios de las
                // aeronaves coinciden aproximadamente.
                var compatibles = presiones
                    .Where(p =>
                        Math.Abs(p - referencia) <= 1.0)
                    .ToList();

                if (compatibles.Count < minimoAeronaves ||
                    compatibles.Count * 3 < presiones.Count * 2)
                {
                    continue;
                }

                qnhPorIntervalo[intervalo.Key] =
                    MedianaQNH(compatibles);
            }

            // Completar únicamente las altitudes que
            // no pudieron corregirse anteriormente.
            foreach (var dato in radar)
            {
                if (double.IsFinite(dato.altitudQNHFt))
                    continue;

                if (dato.FL == null ||
                    dato.FL.V != 0 ||
                    !double.IsFinite(dato.altitudPresionFt) ||
                    dato.altitudPresionFt >= 6000)
                {
                    continue;
                }

                long intervalo = (long)Math.Floor(
                    dato.TimeOfDay / intervaloSegundos);

                if (!qnhPorIntervalo.TryGetValue(
                    intervalo, out double qnh))
                {
                    continue;
                }

                dato.qnhUtilizado = qnh;

                // Mantener la fórmula utilizada en el proyecto.
                dato.altitudQNHFt =
                    dato.altitudPresionFt +
                    (qnh - 1013.25) * 30.0;

                dato.qnhEstimadoAeropuerto = true;
            }
        }

    }
}

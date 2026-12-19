using Archivos;
using Archvios;
using DatosDecod;
using DatosDecod21;
using DatosDecod48;
using GMap.NET;
using GMap.NET.MapProviders;
using GMap.NET.WindowsForms;
using GMap.NET.WindowsForms.Markers;
using Gst;
using Microsoft.VisualBasic;
using MultiCAT6.Utils;
using P3;
using Simulacion;
using System;
using System.Collections.Generic;
using System.Data.Entity.Core.Mapping;
using System.Diagnostics;
using System.Drawing;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Security.Policy;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.TextBox;

namespace GUI_ASTERIX
{
    public partial class MenuSimulacion : Form
    {
        private bool generandoGraficasEstudios;
        private BarraTiempoPersonalizada barraTiempoNueva;
        private BarraTiempoPersonalizada barraVelocidadNueva;
        private double TiempoActual = 0;
        private double tiempoInicioSimulacion = 0;
        private double tiempoFinSimulacion = 0;
        private List<Mensaje> ListaMensajes = new List<Mensaje>();

        // Mensajes radar fuera de la zona de estudio del P3
        private List<Mensaje> mensajesFueraZonaP3 = new List<Mensaje>();
        private List<Mensaje> ListaMensajesFiltrados = new List<Mensaje>();
        private List<AvionSimulacion> AvionesActuales = new List<AvionSimulacion>();
        private List<AvionSimulacion> MensajesActuales = new List<AvionSimulacion>();
        private List<PlanVueloP3> planesVueloP3 = new List<PlanVueloP3>();
        private List<AvionSimulacion> avionesP3 = new List<AvionSimulacion>();
        private Dictionary<PlanVueloP3, ResultadoLoAP3> resultadosLoAP3 =
            new Dictionary<PlanVueloP3, ResultadoLoAP3>();
        private bool mostrarSoloAvionesP3 = false;
        private HashSet<Mensaje> mensajesVisiblesP3 = new HashSet<Mensaje>();
        // Instante de salida de TMA de cada plan de vuelo
        private Dictionary<PlanVueloP3, double> tiemposSalidaP3 =
            new Dictionary<PlanVueloP3, double>();
        // Motivo de salida de la TMA de cada vuelo
        private Dictionary<PlanVueloP3, string> motivosSalidaP3 =
            new Dictionary<PlanVueloP3, string>();

        // Intervalo temporal asignado a cada plan
        private Dictionary<PlanVueloP3, (double inicio, double fin)> intervalosP3 =
            new Dictionary<PlanVueloP3, (double inicio, double fin)>();
        private bool Reproduciendo = false;
        private GMapOverlay capaAviones;
        private GMapOverlay capaTrayectorias;
        private GMapOverlay capaHeatmap;
        private bool mostrarHeatmapDinamico = false;
        private double ultimoTiempoHeatmap = -1;
        private const double intervaloHeatmap = 10;
        private bool mostrarHeatmap = false;
        private List<AvionSimulacion> avionesTrayectoriaSeleccionados = new List<AvionSimulacion>();
        private bool mostrarTodasTrayectorias = false;
        private ScrollBarASTERIX barraDataGrid;
        public MenuSimulacion()
        {
            // inicializar el formulario y configurar el temporizador y el mapa
            InitializeComponent();

            CrearEscalaHeatmap();
            panelLeyendaHeatmap.Visible = false;

            timerSimulacion.Interval = 1000;
            gMapControl1.OnMarkerClick += GMapControl1_OnMarkerClick;

            // Ajustar cuando la ventana ya está mostrada y escalada.
            this.Shown += (sender, e) =>
            {
                AjustarMapa();
            };

            // Esperar a que se hayan recolocado los controles
            // antes de calcular el espacio disponible.
            this.Resize += (sender, e) =>
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (!IsDisposed)
                        {
                            AjustarMapa();
                        }
                    }));
                }
            };

            // crear la barra personalizada para controlar el tiempo de simulación
            barraTiempoNueva = new BarraTiempoPersonalizada();

            barraTiempoNueva.Location = trackBarTiempo.Location;
            barraTiempoNueva.Size = new Size(trackBarTiempo.Width, 36);

            barraTiempoNueva.Anchor = trackBarTiempo.Anchor;
            barraTiempoNueva.BackColor = Color.FromArgb(18, 28, 45);

            barraTiempoNueva.TiempoMinimo = trackBarTiempo.Minimum;
            barraTiempoNueva.TiempoMaximo = trackBarTiempo.Maximum;
            barraTiempoNueva.TiempoValor = trackBarTiempo.Value;

            // sustituir visualmente la barra original por la personalizada
            trackBarTiempo.Parent.Controls.Add(barraTiempoNueva);
            trackBarTiempo.Visible = false;
            barraTiempoNueva.BringToFront();

            // actualizar el tiempo de simulación al soltar la barra
            barraTiempoNueva.ValorConfirmado += (sender, e) =>
            {
                bool estabaReproduciendo = Reproduciendo;

                trackBarTiempo.Value = barraTiempoNueva.TiempoValor;

                trackBarTiempo_Scroll(sender, EventArgs.Empty);

                if (estabaReproduciendo)
                {
                    Reproduciendo = true;
                    pictureBox1.Image = Properties.Resources.botonPausa;
                    timerSimulacion.Start();
                }
            };

            // mostrar la hora seleccionada mientras se arrastra la barra
            barraTiempoNueva.ValorCambiado += (sender, e) =>
            {
                if (!barraTiempoNueva.EstaArrastrando)
                    return;

                double tiempoPrevisualizado =
                    tiempoInicioSimulacion + barraTiempoNueva.TiempoValor;

                TimeSpan hora = TimeSpan.FromSeconds(tiempoPrevisualizado);

                textBoxHora.Text = ((int)hora.TotalHours).ToString("00");
                textBoxMinuto.Text = hora.Minutes.ToString("00");
                textBoxSegundo.Text = hora.Seconds.ToString("00");
            };

            // permitir introducir manualmente la hora de simulación
            textBoxHora.KeyDown += HoraTextBox_KeyDown;
            textBoxMinuto.KeyDown += HoraTextBox_KeyDown;
            textBoxSegundo.KeyDown += HoraTextBox_KeyDown;

            // crear la barra personalizada para controlar la velocidad
            barraVelocidadNueva = new BarraTiempoPersonalizada();

            barraVelocidadNueva.Location = trackBarVelSimulacion.Location;
            barraVelocidadNueva.Size = new Size(
                trackBarVelSimulacion.Width, 32);

            barraVelocidadNueva.Anchor = trackBarVelSimulacion.Anchor;
            barraVelocidadNueva.BackColor = Color.FromArgb(18, 28, 45);

            barraVelocidadNueva.TiempoMinimo = 1;
            barraVelocidadNueva.TiempoMaximo = 8;
            barraVelocidadNueva.TiempoValor = trackBarVelSimulacion.Value;

            // sustituir visualmente la barra de velocidad original
            trackBarVelSimulacion.Parent.Controls.Add(barraVelocidadNueva);
            trackBarVelSimulacion.Visible = false;
            barraVelocidadNueva.BringToFront();

            // aplicar la velocidad seleccionada al soltar la barra
            barraVelocidadNueva.ValorConfirmado += (sender, e) =>
            {
                trackBarVelSimulacion.Value = barraVelocidadNueva.TiempoValor;

                trackBarVelSimulacion_Scroll(sender, EventArgs.Empty);
            };

            // mostrar el multiplicador de velocidad mientras se mueve la barra
            barraVelocidadNueva.ValorCambiado += (sender, e) =>
            {
                int valor = barraVelocidadNueva.TiempoValor;
                int velocidad = (int)Math.Pow(2, valor - 1);

                labelVelocidad.Text = "x" + velocidad;
            };

            // ajustar la tabla de aviones cuando cambia el tamaño o la posición del mapa
            AjustarDataGrid();

            gMapControl1.Resize += (sender, e) =>
            {
                AjustarDataGrid();
            };

            gMapControl1.LocationChanged += (sender, e) =>
            {
                AjustarDataGrid();
            };
            // aplicar el diseño personalizado al menú

            // aplicar el diseño personalizado
            menuStrip1.Renderer = new ColoresMenu();

            // colores de la barra superior
            menuStrip1.BackColor = Color.FromArgb(16, 27, 45);
            menuStrip1.ForeColor = Color.White;

            // configurar los elementos principales y desplegables
            foreach (ToolStripMenuItem item in menuStrip1.Items)
            {
                item.ForeColor = Color.White;

                foreach (ToolStripItem subItem in item.DropDownItems)
                {
                    subItem.ForeColor = Color.White;
                }

            }

            ConfigurarScrollBarDataGrid();
            EstiloDataGrid.PersonalizarDataGrid(dataGridAviones);

            //this.Shown += MenuSimulacion_Shown;
        }

        private void AjustarDataGrid()
        {
            dataGridAviones.Location = gMapControl1.Location;
            dataGridAviones.Size = gMapControl1.Size;
        }

        private void MenuSimulacion_Load(object sender, EventArgs e)
        {
            pictureBoxContorles.Location = gMapControl1.Location;
            pictureBoxContorles.Size = gMapControl1.Size;

            //-----------parte del datagrid.-------------------------------
            dataGridAviones.Columns.Clear();

            dataGridAviones.Columns.Add("direccion", "Dirección");
            dataGridAviones.Columns.Add("identificador", "Identificador");
            dataGridAviones.Columns.Add("latitud", "Latitud");
            dataGridAviones.Columns.Add("longitud", "Longitud");
            dataGridAviones.Columns.Add("fl", "FL");
            dataGridAviones.Columns.Add("altitud", "Altitud ft");
            dataGridAviones.Columns.Add("sistema", "Sistema");
            dataGridAviones.Columns.Add("ultimoTiempo", "Último mensaje");

            dataGridAviones.AllowUserToAddRows = false;
            dataGridAviones.ReadOnly = true;
            dataGridAviones.AutoSizeColumnsMode =
                DataGridViewAutoSizeColumnsMode.Fill;

            //---------------parte del mapañ.........................
            GMapProvider.UserAgent = "PGTA-ASTERIX-Simulator/1.0";

            GMaps.Instance.Mode = AccessMode.ServerOnly;
            gMapControl1.MapProvider = OpenStreetMapProvider.Instance;

            gMapControl1.MinZoom = 2;
            gMapControl1.MaxZoom = 18;

            gMapControl1.DragButton = MouseButtons.Left;
            gMapControl1.ShowCenter = false;

            // Zona de interés con un poco de margen
            RectLatLng zona = RectLatLng.FromLTRB(
                1.7,    // Oeste
                41.5,   // Norte
                2.4,    // Este
                41.1    // Sur
            );

            gMapControl1.SetZoomToFitRect(zona);

            //parte del heatmap
            capaHeatmap = new GMapOverlay("heatmap");
            gMapControl1.Overlays.Add(capaHeatmap);

            capaTrayectorias = new GMapOverlay("trayectorias");
            gMapControl1.Overlays.Add(capaTrayectorias);

            capaAviones = new GMapOverlay("aviones");
            gMapControl1.Overlays.Add(capaAviones);
        }

        private void timerSimulacion_Tick(object sender, EventArgs e)
        {
            AvanzarUnSegundo();
        }
        private void ReconstruirAvionesFiltrados()
        {
            ReconstruirAviones(TiempoActual);
        }

        private void ReconstruirAviones(double tiempoSeleccionado)
        {
            // Guardar las trayectorias seleccionadas
            List<string> clavesSeleccionadas = new List<string>();

            foreach (AvionSimulacion avion in avionesTrayectoriaSeleccionados)
            {
                clavesSeleccionadas.Add(ObtenerClaveAvion(avion));
            }

            // Limpiar el estado actual
            AvionesActuales.Clear();
            MensajesActuales.Clear();

            capaAviones.Markers.Clear();
            capaTrayectorias.Routes.Clear();

            avionesTrayectoriaSeleccionados.Clear();

            // Reconstruir los últimos 10 segundos
            double tiempoInicial = Math.Max(
                tiempoInicioSimulacion,
                Math.Floor(tiempoSeleccionado) - 10
            );

            for (double tiempo = tiempoInicial;
                 tiempo <= tiempoSeleccionado;
                 tiempo++)
            {
                TiempoActual = tiempo;

                ActualizarAviones();
                EliminarAvionesInactivos();
            }

            // Recuperar el instante solicitado
            TiempoActual = tiempoSeleccionado;

            EliminarAvionesInactivos();

            // Reconstruir los mensajes visibles
            ActualizarMensajesActuales();

            // Recuperar las trayectorias seleccionadas
            foreach (AvionSimulacion avion in AvionesActuales)
            {
                if (clavesSeleccionadas.Contains(ObtenerClaveAvion(avion)))
                {
                    avionesTrayectoriaSeleccionados.Add(avion);
                }
            }

            // Actualizar la barra de tiempo
            trackBarTiempo.Value = Math.Max(
                trackBarTiempo.Minimum,
                Math.Min(
                    trackBarTiempo.Maximum,
                    (int)(TiempoActual - tiempoInicioSimulacion)
                )
            );

            barraTiempoNueva.TiempoValor = trackBarTiempo.Value;

            // Actualizar la interfaz
            ActualizarHoraTextBox();
            ActualizarDataGrid();
            ActualizarMapa();
            MostrarTrayectorias();
        }
        private void AvanzarUnSegundo()
        {
            // guardar el estado actual para poder retroceder en la simulación

            // avanzar un segundo y actualizar la barra de tiempo
            TiempoActual = TiempoActual + 1;
            if (TiempoActual <= tiempoFinSimulacion)
            {
                trackBarTiempo.Value = (int)(
                    TiempoActual - tiempoInicioSimulacion
                );
            }
            barraTiempoNueva.TiempoValor = trackBarTiempo.Value;

            // convertir el tiempo actual a formato de horas, minutos y segundos
            TimeSpan hora = TimeSpan.FromSeconds(TiempoActual);

            //actualiza todo lo del form
            ActualizarHoraTextBox();
            ActualizarAviones();
            EliminarAvionesInactivos();
            ActualizarDataGrid();
            ActualizarMapa();
            MostrarTrayectorias();
            ActualizarHeatmapDinamico();
        }

        private void trackBarVelSimulacion_Scroll(object sender, EventArgs e)
        {
            //cada posicion es una velocidad diferente
            if (trackBarVelSimulacion.Value == 1)
            {
                timerSimulacion.Interval = 1000;
                labelVelocidad.Text = "x1";
            }

            if (trackBarVelSimulacion.Value == 2)
            {
                timerSimulacion.Interval = 500;
                labelVelocidad.Text = "x2";
            }

            if (trackBarVelSimulacion.Value == 3)
            {
                timerSimulacion.Interval = 250;
                labelVelocidad.Text = "x4";
            }

            if (trackBarVelSimulacion.Value == 4)
            {
                timerSimulacion.Interval = 125;
                labelVelocidad.Text = "x8";
            }
            if (trackBarVelSimulacion.Value == 5)
            {
                timerSimulacion.Interval = 62;
                labelVelocidad.Text = "x16";
            }

            if (trackBarVelSimulacion.Value == 6)
            {
                timerSimulacion.Interval = 31;
                labelVelocidad.Text = "x32";
            }

            if (trackBarVelSimulacion.Value == 7)
            {
                timerSimulacion.Interval = 16;
                labelVelocidad.Text = "x64";
            }

            if (trackBarVelSimulacion.Value == 8)
            {
                timerSimulacion.Interval = 8;
                labelVelocidad.Text = "x128";
            }
        }


        private void ActualizarAviones()
        {
            // recorrer los mensajes filtrados de la simulación
            foreach (Mensaje mensaje in ListaMensajesFiltrados)
            {
                double tiempoMensaje = -1;

                string direccion = "";
                string identificador = "";

                double latitud = double.NaN;
                double longitud = double.NaN;
                double altitud = double.NaN;
                double flightLevel = double.NaN;

                double bps = double.NaN;
                double altitudPresionFt = double.NaN;
                double altitudQNHFt = double.NaN;
                double qnhUtilizado = double.NaN;

                int trackNumber = -1;

                double velocidad = double.NaN;
                double rumbo = double.NaN;
                string mode3A = "";
                string estadoVuelo = "";

                bool esADSB = false;
                bool esRadar = false;

                // obtener los datos de los mensajes ads-b
                if (mensaje.categoria == 21)
                {
                    TiraDatosDecod021 mensaje21 = (TiraDatosDecod021)mensaje.tira;

                    mode3A = mensaje21.Mode3ACode;

                    tiempoMensaje = mensaje21.TimeReceptionPosition;

                    direccion = mensaje21.TargetAddress;
                    identificador = mensaje21.TargetIdentification;

                    latitud = mensaje21.PosWGS84HighRes[0];
                    longitud = mensaje21.PosWGS84HighRes[1];

                    if (!double.IsNaN(mensaje21.FlightLevel))
                    {
                        flightLevel = mensaje21.FlightLevel;

                        bps = mensaje21.BPS;
                        altitudPresionFt = mensaje21.altitudPresionFt;
                        altitudQNHFt = mensaje21.altitudQNHFt;
                        qnhUtilizado = mensaje21.qnhUtilizado;

                        // utilizar la altitud corregida si está disponible
                        if (!double.IsNaN(altitudQNHFt))
                        {
                            altitud = altitudQNHFt;
                        }
                        else
                        {
                            altitud = altitudPresionFt;
                        }
                    }

                    esADSB = true;
                }

                // obtener los datos de los mensajes radar
                else if (mensaje.categoria == 48)
                {
                    TiraDatosDecod048 mensaje48 = (TiraDatosDecod048)mensaje.tira;

                    // descartar los mensajes radar no confirmados o sin identificar
                    bool trackSinIdentificar = string.IsNullOrEmpty(mensaje48.AircrftAddrs) && string.IsNullOrEmpty(mensaje48.AircrftIddent) && mensaje48.TargetRep.TYP == "001";

                    if (mensaje48.TrckStatus.CNF == 1 || trackSinIdentificar)
                    {
                        continue;
                    }

                    if (mensaje48.tieneTrackVelocity)
                    {
                        velocidad = mensaje48.groundSpeedOptimizada;
                        rumbo = mensaje48.headingOptimizado;
                    }

                    mode3A = mensaje48.mode3.reply;

                    tiempoMensaje = mensaje48.TimeOfDay;

                    // utilizar una cadena vacía si la dirección del avión es nula
                    direccion = mensaje48.AircrftAddrs ?? "";
                    identificador = mensaje48.AircrftIddent;
                    trackNumber = mensaje48.TrackNum;

                    latitud = mensaje48.PositionCorrectedLatLonAlt[0];
                    longitud = mensaje48.PositionCorrectedLatLonAlt[1];

                    if (!double.IsNaN(mensaje48.FL.FL))
                    {
                        flightLevel = mensaje48.FL.FL;

                        bps = mensaje48.BPS;
                        altitudPresionFt = mensaje48.altitudPresionFt;
                        altitudQNHFt = mensaje48.altitudQNHFt;
                        qnhUtilizado = mensaje48.qnhUtilizado;

                        // utilizar la altitud corregida si está disponible
                        altitud = !double.IsNaN(altitudQNHFt)
                            ? altitudQNHFt
                            : altitudPresionFt;
                    }

                    esRadar = true;
                }

                // procesar únicamente los mensajes correspondientes al segundo actual
                if (tiempoMensaje >= TiempoActual &&
                    tiempoMensaje < TiempoActual + 1)
                {
                    // crear un mensaje visual para representar la detección en el mapa
                    if (!double.IsNaN(latitud) && !double.IsNaN(longitud))
                    {
                        AvionSimulacion mensajeVisual =
                            new AvionSimulacion();

                        mensajeVisual.direccion = direccion;
                        mensajeVisual.identificador = identificador;
                        mensajeVisual.trackNumber = trackNumber;

                        mensajeVisual.latitud = latitud;
                        mensajeVisual.longitud = longitud;

                        mensajeVisual.altitud = altitud;
                        mensajeVisual.flightLevel = flightLevel;
                        mensajeVisual.bps = bps;
                        mensajeVisual.altitudPresionFt = altitudPresionFt;
                        mensajeVisual.altitudQNHFt = altitudQNHFt;
                        mensajeVisual.qnhUtilizado = qnhUtilizado;

                        mensajeVisual.velocidad = velocidad;
                        mensajeVisual.rumbo = rumbo;
                        mensajeVisual.mode3A = mode3A;

                        mensajeVisual.ultimoTiempo = tiempoMensaje;

                        mensajeVisual.mensajeOriginal = mensaje;

                        if (esADSB)
                        {
                            mensajeVisual.detectadoADSB = true;
                            mensajeVisual.ultimoTiempoADSB = tiempoMensaje;
                        }

                        if (esRadar)
                        {
                            mensajeVisual.detectadoRadar = true;
                            mensajeVisual.ultimoTiempoRadar = tiempoMensaje;
                        }

                        ActualizarMensajeVisual(mensajeVisual);
                    }

                    // buscar si el avión ya existe mediante su dirección o número de track
                    AvionSimulacion avionEncontrado = null;

                    foreach (AvionSimulacion avion in AvionesActuales)
                    {
                        if (direccion != "" && direccion != "-1")
                        {
                            if (avion.direccion == direccion)
                            {
                                avionEncontrado = avion;
                                break;
                            }
                        }
                        else if (esRadar && trackNumber != -1)
                        {
                            if ((avion.direccion == "" || avion.direccion == "-1") &&
                                avion.trackNumber == trackNumber)
                            {
                                avionEncontrado = avion;
                                break;
                            }
                        }
                    }

                    // añadir un nuevo avión si todavía no existe en la simulación
                    if (avionEncontrado == null)
                    {
                        AvionSimulacion nuevoAvion = new AvionSimulacion();

                        nuevoAvion.direccion = direccion;
                        nuevoAvion.identificador = identificador;
                        nuevoAvion.trackNumber = trackNumber;
                        nuevoAvion.rumbo = rumbo;

                        nuevoAvion.latitud = latitud;
                        nuevoAvion.longitud = longitud;

                        if (!double.IsNaN(latitud) && !double.IsNaN(longitud))
                        {
                            nuevoAvion.trayectoria.Add(
                            new double[] { latitud, longitud }
                            );
                        }

                        nuevoAvion.altitud = altitud;
                        nuevoAvion.flightLevel = flightLevel;
                        nuevoAvion.bps = bps;
                        nuevoAvion.altitudPresionFt = altitudPresionFt;
                        nuevoAvion.altitudQNHFt = altitudQNHFt;
                        nuevoAvion.qnhUtilizado = qnhUtilizado;

                        nuevoAvion.ultimoTiempo = tiempoMensaje;

                        nuevoAvion.velocidad = velocidad;
                        nuevoAvion.mode3A = mode3A;
                        nuevoAvion.estadoVuelo = estadoVuelo;

                        if (esADSB)
                        {
                            nuevoAvion.ultimoTiempoADSB = tiempoMensaje;
                            nuevoAvion.detectadoADSB = true;
                        }

                        if (esRadar)
                        {
                            nuevoAvion.ultimoTiempoRadar = tiempoMensaje;
                            nuevoAvion.detectadoRadar = true;
                        }

                        nuevoAvion.mensajeOriginal = mensaje;

                        if (mensaje.categoria == 21)
                            nuevoAvion.ultimoMensajeCAT21 = mensaje;
                        else if (mensaje.categoria == 48)
                            nuevoAvion.ultimoMensajeCAT48 = mensaje;

                        AvionesActuales.Add(nuevoAvion);
                    }

                    // actualizar los datos del avión si ya existe
                    else
                    {
                        if (!double.IsNaN(latitud) && !double.IsNaN(longitud))
                        {
                            bool actualizarPosicion = true;

                            // dar prioridad a la posición ads-b frente a la del radar
                            if (esRadar && avionEncontrado.detectadoADSB)
                            {
                                actualizarPosicion = false;
                            }

                            // actualizar la posición, el rumbo y la trayectoria
                            if (actualizarPosicion &&
                                !double.IsNaN(latitud) &&
                                !double.IsNaN(longitud))
                            {
                                if (!double.IsNaN(avionEncontrado.latitud) &&
                                    !double.IsNaN(avionEncontrado.longitud))
                                {
                                    avionEncontrado.rumbo = CalcularRumbo(
                                        avionEncontrado.latitud,
                                        avionEncontrado.longitud,
                                        latitud,
                                        longitud
                                    );
                                }

                                avionEncontrado.latitud = latitud;
                                avionEncontrado.longitud = longitud;
                                avionEncontrado.trayectoria.Add(
                                new double[] { latitud, longitud }
                                );
                            }

                            // actualizar los datos de vuelo disponibles
                            if (double.IsFinite(altitud))
                            {
                                avionEncontrado.altitud = altitud;

                                avionEncontrado.bps = bps;
                                avionEncontrado.altitudPresionFt = altitudPresionFt;
                                avionEncontrado.altitudQNHFt = altitudQNHFt;
                                avionEncontrado.qnhUtilizado = qnhUtilizado;
                            }

                            if (!double.IsNaN(flightLevel))
                            {
                                avionEncontrado.flightLevel = flightLevel;
                            }

                            if (!double.IsNaN(velocidad))
                            {
                                avionEncontrado.velocidad = velocidad;
                            }

                            if (!string.IsNullOrWhiteSpace(mode3A))
                            {
                                avionEncontrado.mode3A = mode3A;
                            }

                            if (!string.IsNullOrWhiteSpace(estadoVuelo))
                            {
                                avionEncontrado.estadoVuelo = estadoVuelo;
                            }

                            // guardar el último mensaje recibido del avión
                            avionEncontrado.ultimoTiempo = tiempoMensaje;
                            avionEncontrado.mensajeOriginal = mensaje;

                            if (mensaje.categoria == 21)
                                avionEncontrado.ultimoMensajeCAT21 = mensaje;
                            else if (mensaje.categoria == 48)
                                avionEncontrado.ultimoMensajeCAT48 = mensaje;

                            if (identificador != "")
                            {
                                avionEncontrado.identificador = identificador;
                            }

                            // actualizar los sistemas que han detectado el avión
                            if (esADSB)
                            {
                                avionEncontrado.ultimoTiempoADSB = tiempoMensaje;
                                avionEncontrado.detectadoADSB = true;
                            }

                            if (esRadar)
                            {
                                avionEncontrado.ultimoTiempoRadar = tiempoMensaje;
                                avionEncontrado.detectadoRadar = true;
                            }

                            if (esRadar && trackNumber != -1)
                            {
                                avionEncontrado.trackNumber = trackNumber;
                            }
                        }
                    }
                }

                // desactivar las detecciones que llevan 10 segundos sin actualizarse
                for (int i = AvionesActuales.Count - 1; i >= 0; i--)
                {
                    AvionSimulacion avion = AvionesActuales[i];

                    if (avion.ultimoTiempoADSB >= 0 &&
                        TiempoActual - avion.ultimoTiempoADSB >= 10)
                    {
                        avion.detectadoADSB = false;
                    }

                    if (avion.ultimoTiempoRadar >= 0 &&
                        TiempoActual - avion.ultimoTiempoRadar >= 10)
                    {
                        avion.detectadoRadar = false;
                    }
                }
            }
        }

        private double CalcularRumbo(double lat1, double lon1, double lat2, double lon2)
        {
            double lat1Rad = lat1 * Math.PI / 180.0;
            double lat2Rad = lat2 * Math.PI / 180.0;
            double diferenciaLon = (lon2 - lon1) * Math.PI / 180.0;

            double y = Math.Sin(diferenciaLon) * Math.Cos(lat2Rad);

            double x =
                Math.Cos(lat1Rad) * Math.Sin(lat2Rad) -
                Math.Sin(lat1Rad) * Math.Cos(lat2Rad) *
                Math.Cos(diferenciaLon);

            double rumbo = Math.Atan2(y, x) * 180.0 / Math.PI;

            if (rumbo < 0)
            {
                rumbo += 360;
            }

            return rumbo;
        }
        private void BuscarTiempoInicial()
        {
            // buscar el primer y último tiempo de los mensajes filtrados
            double primerTiempo = double.MaxValue;
            double ultimoTiempo = double.MinValue;

            foreach (Mensaje mensaje in ListaMensajesFiltrados)
            {
                double tiempo = double.NaN;

                // obtener el tiempo del mensaje según su categoría
                if (mensaje.categoria == 21)
                {
                    TiraDatosDecod021 mensaje21 =
                        (TiraDatosDecod021)mensaje.tira;

                    tiempo = mensaje21.TimeReceptionPosition;
                }
                else if (mensaje.categoria == 48)
                {
                    TiraDatosDecod048 mensaje48 =
                        (TiraDatosDecod048)mensaje.tira;

                    tiempo = mensaje48.TimeOfDay;
                }

                // descartar los tiempos no válidos --> los Nan
                if (double.IsNaN(tiempo) ||
                    double.IsInfinity(tiempo) ||
                    tiempo < 0)
                {
                    continue;
                }

                // actualizar los límites de tiempo de la simulación
                if (tiempo < primerTiempo)
                    primerTiempo = tiempo;

                if (tiempo > ultimoTiempo)
                    ultimoTiempo = tiempo;
            }

            // configurar el intervalo de simulación y las barras de tiempo
            if (primerTiempo != double.MaxValue)
            {
                tiempoInicioSimulacion = Math.Floor(primerTiempo);
                tiempoFinSimulacion = Math.Ceiling(ultimoTiempo);
                trackBarTiempo.Minimum = 0;

                trackBarTiempo.Maximum = (int)(
                    tiempoFinSimulacion - tiempoInicioSimulacion
                );

                trackBarTiempo.Value = 0;
                barraTiempoNueva.TiempoMinimo = trackBarTiempo.Minimum;
                barraTiempoNueva.TiempoMaximo = trackBarTiempo.Maximum;
                barraTiempoNueva.TiempoValor = trackBarTiempo.Value;

                // establecer el tiempo inicial y actualizar las horas mostradas
                TiempoActual = tiempoInicioSimulacion;

                TimeSpan hora = TimeSpan.FromSeconds(TiempoActual);
                ActualizarHoraTextBox();

                TimeSpan horaFinal = TimeSpan.FromSeconds(tiempoFinSimulacion);

                labelTiempoFinal.Text = horaFinal.ToString(@"hh\:mm\:ss");
            }
        }

        private void trackBarTiempo_Scroll(object sender, EventArgs e)
        {
            if (ListaMensajesFiltrados.Count == 0)
                return;

            // pausar la simulación
            timerSimulacion.Stop();
            Reproduciendo = false;
            pictureBox1.Image = Properties.Resources.botonReproducir;

            // obtener el tiempo seleccionado
            double tiempoSeleccionado =
                tiempoInicioSimulacion + trackBarTiempo.Value;

            // limpiar los datos anteriores
            AvionesActuales.Clear();
            MensajesActuales.Clear();

            avionesTrayectoriaSeleccionados.Clear();

            capaAviones.Markers.Clear();
            capaTrayectorias.Routes.Clear();

            // reconstruir los aviones de los últimos 10 segundos
            double tiempoInicial = Math.Max(
                tiempoInicioSimulacion,
                Math.Floor(tiempoSeleccionado) - 10
            );

            for (double tiempo = tiempoInicial;
                 tiempo <= tiempoSeleccionado;
                 tiempo++)
            {
                TiempoActual = tiempo;

                ActualizarAviones();
                EliminarAvionesInactivos();
            }

            // recuperar el tiempo seleccionado
            TiempoActual = tiempoSeleccionado;

            // eliminar los aviones que ya no están activos
            EliminarAvionesInactivos();

            // actualizar los mensajes visibles
            ActualizarMensajesActuales();

            // actualizar la hora
            ActualizarHoraTextBox();

            // actualizar la interfaz inmediatamente
            ActualizarDataGrid();
            ActualizarMapa();
            MostrarTrayectorias();

            ActualizarHeatmapDinamico(true);
        }


        private void buttonAvanzar_Click(object sender, EventArgs e)
        {
            AvanzarUnSegundo();
        }

        private void buttonReset_Click(object sender, EventArgs e)
        {
            //limpia todos los vectores y esas cosas
            timerSimulacion.Stop();
            Reproduciendo = false;

            AvionesActuales.Clear();
            MensajesActuales.Clear();

            dataGridAviones.Rows.Clear();

            capaTrayectorias.Routes.Clear();
            avionesTrayectoriaSeleccionados.Clear();

            //busca el inicio de la simulacion 
            BuscarTiempoInicial();

            TimeSpan hora = TimeSpan.FromSeconds(TiempoActual);
            ActualizarHoraTextBox();

            ActualizarAviones();
            ActualizarDataGrid();
            ActualizarMapa();

            pictureBox1.Image = Properties.Resources.botonReproducir;

            capaTrayectorias.Routes.Clear();

            densidadesDinamicas.Clear();
            siguientePuntoHeatmap = 0;
            ultimoTiempoHeatmap = -1;

            ActualizarHeatmapDinamico(true);
        }



        private async void cargaDatosrToolStripMenuItem_Click(object sender, EventArgs e)
        {
            // Abrir el explorador para seleccionar archivos ASTERIX
            using (OpenFileDialog explorador = new OpenFileDialog())
            {
                explorador.Multiselect = true;
                explorador.Title = "Seleccionar archivos ASTERIX";

                if (explorador.ShowDialog() != DialogResult.OK)
                    return;

                await CargarArchivosAsterix(explorador.FileNames);
            }
        }


        // Cargar y procesar los archivos ASTERIX
        private async Task CargarArchivosAsterix(string[] archivos)
        {
            try
            {
                List<Mensaje> nuevosMensajes;
                List<Mensaje> nuevosMensajesFueraZona = new List<Mensaje>();

                // Leer y decodificar los archivos mostrando el progreso
                using (FormCargando cargando = new FormCargando())
                {
                    cargando.Show(this);
                    cargando.ActualizarProgreso(0);

                    IProgress<int> progreso = new Progress<int>(porcentaje =>
                    {
                        if (!cargando.IsDisposed)
                            cargando.ActualizarProgreso(porcentaje);
                    });

                    try
                    {
                        nuevosMensajes = await Task.Run(() =>
                        {
                            LeerDatos lector = new LeerDatos();

                            // Combinar los archivos eliminando solapamientos
                            // y decodificar los mensajes resultantes

                            var mensajes = lector.DatosProcesadosMultiples(
                                archivos,
                                progreso
                            );

                            // Recuperar las detecciones exteriores de la TMA
                            nuevosMensajesFueraZona = lector.MensajesFueraZonaP3;

                            return mensajes;

                        });
                    }
                    finally
                    {
                        cargando.Close();
                    }
                }

                // Comprobar que los archivos contienen mensajes válidos
                if (nuevosMensajes == null || nuevosMensajes.Count == 0)
                {
                    MessageBox.Show(
                        "Los archivos seleccionados no contienen mensajes válidos."
                    );
                    return;
                }

                // Detener la simulación anterior
                timerSimulacion.Stop();
                Reproduciendo = false;

                pictureBox1.Image =
                    Properties.Resources.botonReproducir;

                // Eliminar los datos de la simulación anterior
                AvionesActuales.Clear();
                MensajesActuales.Clear();

                avionesTrayectoriaSeleccionados.Clear();

                dataGridAviones.Rows.Clear();

                capaAviones.Markers.Clear();
                capaTrayectorias.Routes.Clear();

                // Guardar los nuevos mensajes y restablecer los filtros
                RestablecerFiltros();

                ListaMensajes = nuevosMensajes;
                mensajesFueraZonaP3 = nuevosMensajesFueraZona;

                // Comprobar cuántas detecciones exteriores se han guardado
                Debug.WriteLine("Detecciones fuera de TMA: " +
                    mensajesFueraZonaP3.Count);
                // Desactivar el filtro P3 al cambiar los datos radar
                mostrarSoloAvionesP3 = false;

                LiberarColeccionesP3();

                Filtros gestorFiltros = new Filtros();

                ListaMensajesFiltrados =
                    gestorFiltros.PrepararMensajes(ListaMensajes);

                // Preparar los datos del mapa de calor
                InvalidarHeatmap();
                PrepararPuntosHeatmap();

                // Reiniciar el tiempo al comienzo de los archivos
                TiempoActual = 0;
                BuscarTiempoInicial();

                TimeSpan hora = TimeSpan.FromSeconds(TiempoActual);
                ActualizarHoraTextBox();

                // Actualizar la simulación y los elementos visuales
                ActualizarAviones();
                ActualizarDataGrid();
                ActualizarMapa();
                MostrarTrayectorias();

                ActualizarHeatmapDinamico(true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Error al cargar los archivos:\n" + ex.Message
                );
            }
        }


        /*private async void MenuSimulacion_Shown(object sender, EventArgs e)
        {
            // Ruta del archivo ASTERIX que queremos cargar automáticamente
            string rutaArchivo = @"C:\Users\user\Desktop\asterix_radar.ast";
            //string rutaArchivo = @"C:\Users\PC-ADRIAN\Downloads\asterix_radar.ast";

            // Comprobar que existe
            if (!File.Exists(rutaArchivo))
            {
                MessageBox.Show(
                    "No se encuentra el archivo ASTERIX:\n" +
                    rutaArchivo
                );

                return;
            }

            // Cargar automáticamente el archivo
            await CargarArchivosAsterix(
                new string[] { rutaArchivo }
            );
        }*/


        private void ActualizarDataGrid()
        {
            int primeraFila = dataGridAviones.FirstDisplayedScrollingRowIndex;
            dataGridAviones.Rows.Clear();

            foreach (AvionSimulacion avion in AvionesActuales)
            {
                string sistema = "";

                if (avion.detectadoRadar)
                {
                    sistema = "Radar";
                }
                else if (avion.detectadoADSB)
                {
                    sistema = "ADS-B";
                }

                dataGridAviones.Rows.Add(
                    avion.direccion,
                    avion.identificador,
                    avion.latitud,
                    avion.longitud,
                    avion.flightLevel,
                    avion.altitud,
                    sistema,
                    avion.ultimoTiempo
                );
            }
            // restaurar la posición del datagrid
            if (dataGridAviones.Rows.Count > 0 && primeraFila >= 0)
            {
                int indice = Math.Min(primeraFila, dataGridAviones.Rows.Count - 1);

                try
                {
                    dataGridAviones.FirstDisplayedScrollingRowIndex = indice;
                }
                catch (InvalidOperationException)
                {
                    // ignorar si la fila no puede mostrarse
                }
            }

            barraDataGrid?.Actualizar();
        }

        private void ActualizarMapa()
        {
            // eliminar los marcadores anteriores del mapa
            capaAviones.Markers.Clear();

            foreach (AvionSimulacion mensaje in MensajesActuales)
            {
                // Filtrar los mensajes visibles cuando está activo el P3

                if (mostrarSoloAvionesP3)
                {
                    // Comprobar la detección original ya asociada a un vuelo.
                    // También admite detecciones recuperadas sin indicativo.
                    if (!mensaje.detectadoRadar ||
                        mensaje.mensajeOriginal == null ||
                        !mensajesVisiblesP3.Contains(mensaje.mensajeOriginal))
                    {
                        continue;
                    }
                }

                if (!double.IsNaN(mensaje.latitud) &&
                    !double.IsNaN(mensaje.longitud))
                {
                    PointLatLng posicion =
                        new PointLatLng(
                            mensaje.latitud,
                            mensaje.longitud
                        );

                    // buscar el avión correspondiente para obtener sus datos actualizados
                    AvionSimulacion avionReal = null;

                    foreach (AvionSimulacion avion in AvionesActuales)
                    {
                        if (!string.IsNullOrEmpty(mensaje.direccion) &&
                            mensaje.direccion != "-1")
                        {
                            if (avion.direccion == mensaje.direccion)
                            {
                                avionReal = avion;
                                break;
                            }
                        }
                        else if (mensaje.trackNumber != -1)
                        {
                            if ((avion.direccion == "" ||
                                 avion.direccion == "-1") &&
                                avion.trackNumber == mensaje.trackNumber)
                            {
                                avionReal = avion;
                                break;
                            }
                        }
                    }

                    // asignar el color del marcador según el sistema de detección
                    Color colorAvion;

                    if (mensaje.detectadoRadar)
                    {
                        colorAvion = Color.Red;
                    }
                    else
                    {
                        colorAvion = Color.Green;
                    }

                    // obtener el rumbo del avión para orientar el marcador
                    double rumbo = mensaje.rumbo;

                    if (avionReal != null && !double.IsNaN(avionReal.rumbo))
                    {
                        rumbo = avionReal.rumbo;
                    }

                    if (double.IsNaN(rumbo))
                    {
                        rumbo = 0;
                    }

                    // crear el marcador del avión con su posición, rumbo y color
                    MarcadorAvion marcador =
                        new MarcadorAvion(
                            posicion,
                            rumbo,
                            colorAvion
                        );

                    marcador.Tag = mensaje;

                    // preparar la información que aparece al pasar el ratón sobre el avión
                    string fl = "N/A";

                    if (!double.IsNaN(mensaje.flightLevel))
                    {
                        fl = mensaje.flightLevel.ToString();
                    }

                    string sistema = "";

                    if (mensaje.detectadoRadar)
                    {
                        sistema = "Radar";
                    }
                    else if (mensaje.detectadoADSB)
                    {
                        sistema = "ADS-B";
                    }

                    marcador.ToolTipText =
                        "\n" +
                        mensaje.identificador +
                        "\nFL " +
                        fl +
                        "\n" +
                        sistema;

                    marcador.ToolTipMode =
                        MarkerTooltipMode.OnMouseOver;

                    // añadir el marcador a la capa de aviones
                    capaAviones.Markers.Add(marcador);
                }
            }

            // refrescar el mapa para mostrar los marcadores actualizados
            gMapControl1.Refresh();
        }

        private void GMapControl1_OnMarkerClick(GMapMarker item, MouseEventArgs e)
        {
            AvionSimulacion mensaje = item.Tag as AvionSimulacion;

            if (mensaje == null)
            {
                return;
            }


            // CLICK IZQUIERDO -> mostrar trayectoria
            if (e.Button == MouseButtons.Left)
            {
                // Buscamos el avión real, que contiene
                // toda la trayectoria acumulada
                AvionSimulacion avionTrayectoria =
                    BuscarAvionSeleccionado(mensaje);

                if (avionTrayectoria == null)
                {
                    return;
                }

                if (avionesTrayectoriaSeleccionados.Contains(avionTrayectoria))
                {
                    avionesTrayectoriaSeleccionados.Remove(avionTrayectoria);
                }
                else
                {
                    avionesTrayectoriaSeleccionados.Add(avionTrayectoria);
                }

                MostrarTrayectorias();
            }


            // CLICK DERECHO -> información del mensaje concreto
            else if (e.Button == MouseButtons.Right)
            {
                AvionSimulacion avionReal = BuscarAvionSeleccionado(mensaje);

                if (avionReal == null)
                    return;

                InformacionAvion ventana = new InformacionAvion();

                ventana.avion = avionReal;

                ventana.categoriaSeleccionada =
                    mensaje.detectadoRadar ? 48 : 21;

                ventana.Show(this);
            }
        }

        private void pictureBox1_Click(object sender, EventArgs e)   //boton de reproducir/pausar
        {
            if (Reproduciendo == false)
            {
                Reproduciendo = true;
                pictureBox1.Image = Properties.Resources.botonPausa;
                timerSimulacion.Start();
            }
            else if (Reproduciendo == true)
            {
                Reproduciendo = false;
                timerSimulacion.Stop();
                pictureBox1.Image = Properties.Resources.botonReproducir;
            }
        }
        private void pictureBox2_Click(object sender, EventArgs e)   //boton de avanzar un segundo
        {
            AvanzarUnSegundo();
        }

        private void pictureBox3_Click(object sender, EventArgs e)
        {
            if (ListaMensajesFiltrados.Count == 0)
                return;

            // No retroceder antes del inicio
            if (TiempoActual <= tiempoInicioSimulacion)
                return;

            // Retroceder un segundo
            double nuevoTiempo = TiempoActual - 1;

            // Reconstruir los aviones en ese instante
            ReconstruirAviones(nuevoTiempo);

            // Actualizar el mapa de calor
            ActualizarHeatmapDinamico(true);
        }
        private void ActualizarMensajesActuales()
        {
            // limpiar los mensajes visuales anteriores
            MensajesActuales.Clear();

            // recorrer los mensajes filtrados y obtener sus datos
            foreach (Mensaje mensaje in ListaMensajesFiltrados)
            {
                double tiempoMensaje = -1;

                string direccion = "";
                string identificador = "";

                double latitud = double.NaN;
                double longitud = double.NaN;
                double altitud = double.NaN;
                double flightLevel = double.NaN;
                double rumbo = double.NaN;

                double bps = double.NaN;
                double altitudPresionFt = double.NaN;
                double altitudQNHFt = double.NaN;
                double qnhUtilizado = double.NaN;

                int trackNumber = -1;

                bool esADSB = false;
                bool esRadar = false;

                double velocidad = double.NaN;
                string mode3A = "";

                // obtener los datos de los mensajes ads-b
                if (mensaje.categoria == 21)
                {
                    TiraDatosDecod021 mensaje21 =
                        (TiraDatosDecod021)mensaje.tira;

                    tiempoMensaje =
                        mensaje21.TimeReceptionPosition;

                    direccion =
                        mensaje21.TargetAddress;

                    identificador =
                        mensaje21.TargetIdentification;

                    latitud =
                        mensaje21.PosWGS84HighRes[0];

                    longitud =
                        mensaje21.PosWGS84HighRes[1];

                    flightLevel =
                        mensaje21.FlightLevel;

                    altitud = !double.IsNaN(mensaje21.altitudQNHFt)
                                 ? mensaje21.altitudQNHFt
                                 : mensaje21.altitudPresionFt;

                    bps = mensaje21.BPS;
                    altitudPresionFt = mensaje21.altitudPresionFt;
                    altitudQNHFt = mensaje21.altitudQNHFt;
                    qnhUtilizado = mensaje21.qnhUtilizado;

                    esADSB = true;

                    mode3A = mensaje21.Mode3ACode;
                }

                // obtener los datos de los mensajes radar y descartar los no válidos
                else if (mensaje.categoria == 48)
                {
                    TiraDatosDecod048 mensaje48 =
                        (TiraDatosDecod048)mensaje.tira;

                    bool trackSinIdentificar =
                        string.IsNullOrEmpty(mensaje48.AircrftAddrs) &&
                        string.IsNullOrEmpty(mensaje48.AircrftIddent) &&
                        mensaje48.TargetRep.TYP == "001";

                    if (mensaje48.TrckStatus.CNF == 1 ||
                        trackSinIdentificar)
                    {
                        continue;
                    }

                    tiempoMensaje =
                        mensaje48.TimeOfDay;

                    direccion = mensaje48.AircrftAddrs ?? "";

                    identificador =
                        mensaje48.AircrftIddent;

                    trackNumber =
                        mensaje48.TrackNum;

                    latitud =
                        mensaje48.PositionCorrectedLatLonAlt[0];

                    longitud =
                        mensaje48.PositionCorrectedLatLonAlt[1];

                    if (!double.IsNaN(mensaje48.FL.FL))
                    {
                        flightLevel = mensaje48.FL.FL;

                        bps = mensaje48.BPS;
                        altitudPresionFt = mensaje48.altitudPresionFt;
                        altitudQNHFt = mensaje48.altitudQNHFt;
                        qnhUtilizado = mensaje48.qnhUtilizado;

                        altitud = !double.IsNaN(altitudQNHFt)
                            ? altitudQNHFt
                            : altitudPresionFt;
                    }

                    esRadar = true;

                    if (mensaje48.tieneTrackVelocity)
                    {
                        velocidad = mensaje48.TrckVelPolRepr[0];
                        rumbo = mensaje48.TrckVelPolRepr[1];
                    }

                    mode3A = mensaje48.mode3.reply;
                }

                // seleccionar los mensajes recibidos durante los últimos 10 segundos
                if (tiempoMensaje <= TiempoActual &&
                    tiempoMensaje > TiempoActual - 10)
                {
                    if (double.IsNaN(latitud) ||
                        double.IsNaN(longitud))
                    {
                        continue;
                    }

                    // crear el objeto visual con los datos del mensaje
                    AvionSimulacion mensajeVisual =
                        new AvionSimulacion();

                    mensajeVisual.mensajeOriginal = mensaje;

                    mensajeVisual.direccion = direccion;
                    mensajeVisual.identificador = identificador;

                    mensajeVisual.trackNumber = trackNumber;

                    mensajeVisual.latitud = latitud;
                    mensajeVisual.longitud = longitud;

                    mensajeVisual.altitud = altitud;
                    mensajeVisual.flightLevel = flightLevel;
                    mensajeVisual.bps = bps;
                    mensajeVisual.altitudPresionFt = altitudPresionFt;
                    mensajeVisual.altitudQNHFt = altitudQNHFt;
                    mensajeVisual.qnhUtilizado = qnhUtilizado;

                    mensajeVisual.ultimoTiempo = tiempoMensaje;

                    mensajeVisual.detectadoADSB = esADSB;
                    mensajeVisual.detectadoRadar = esRadar;
                    mensajeVisual.rumbo = rumbo;

                    if (esADSB)
                    {
                        mensajeVisual.ultimoTiempoADSB =
                            tiempoMensaje;
                    }

                    if (esRadar)
                    {
                        mensajeVisual.ultimoTiempoRadar =
                            tiempoMensaje;
                    }

                    mensajeVisual.velocidad = velocidad;
                    mensajeVisual.mode3A = mode3A;

                    ActualizarMensajeVisual(mensajeVisual);
                }
            }

            // calcular el rumbo de los aviones que no tienen uno disponible
            foreach (AvionSimulacion avion in MensajesActuales)
            {
                if (!double.IsNaN(avion.rumbo))
                    continue;

                double mejorTiempo = double.MinValue;
                double latitudAnterior = double.NaN;
                double longitudAnterior = double.NaN;

                // buscar la posición anterior más reciente del mismo avión
                foreach (Mensaje mensaje in ListaMensajesFiltrados)
                {
                    double tiempo;
                    string direccion;
                    double latitud;
                    double longitud;

                    if (mensaje.categoria == 21)
                    {
                        TiraDatosDecod021 datos = (TiraDatosDecod021)mensaje.tira;

                        tiempo = datos.TimeReceptionPosition;
                        direccion = datos.TargetAddress;
                        latitud = datos.PosWGS84HighRes[0];
                        longitud = datos.PosWGS84HighRes[1];
                    }
                    else if (mensaje.categoria == 48)
                    {
                        TiraDatosDecod048 datos = (TiraDatosDecod048)mensaje.tira;

                        tiempo = datos.TimeOfDay;
                        direccion = datos.AircrftAddrs;
                        latitud = datos.PositionCorrectedLatLonAlt[0];
                        longitud = datos.PositionCorrectedLatLonAlt[1];
                    }
                    else
                    {
                        continue;
                    }

                    if (direccion != avion.direccion ||
                        tiempo >= avion.ultimoTiempo ||
                        tiempo <= mejorTiempo)
                    {
                        continue;
                    }

                    if (double.IsNaN(latitud) || double.IsNaN(longitud))
                        continue;

                    mejorTiempo = tiempo;
                    latitudAnterior = latitud;
                    longitudAnterior = longitud;
                }

                // calcular el rumbo a partir de las dos posiciones del avión
                if (!double.IsNaN(latitudAnterior))
                {
                    avion.rumbo = CalcularRumbo(
                        latitudAnterior,
                        longitudAnterior,
                        avion.latitud,
                        avion.longitud
                    );
                }
            }
        }

        private void ActualizarMensajeVisual(AvionSimulacion nuevoMensaje)
        {
            // buscar un mensaje anterior del mismo avión y sistema de detección
            AvionSimulacion mensajeAnterior = null;

            foreach (AvionSimulacion mensaje in MensajesActuales)
            {
                bool mismoAvion = false;

                // identificar el avión por su dirección o número de track
                if (!string.IsNullOrEmpty(nuevoMensaje.direccion) &&
                    nuevoMensaje.direccion != "-1")
                {
                    mismoAvion =
                        mensaje.direccion == nuevoMensaje.direccion;
                }
                else if (nuevoMensaje.trackNumber != -1)
                {
                    mismoAvion =
                        (mensaje.direccion == "" ||
                         mensaje.direccion == "-1") &&
                        mensaje.trackNumber == nuevoMensaje.trackNumber;
                }

                if (!mismoAvion)
                {
                    continue;
                }

                // comprobar que ambos mensajes pertenecen al mismo sistema
                bool mismoSistema =
                    (mensaje.detectadoADSB &&
                     nuevoMensaje.detectadoADSB)
                    ||
                    (mensaje.detectadoRadar &&
                     nuevoMensaje.detectadoRadar);

                if (mismoSistema)
                {
                    mensajeAnterior = mensaje;
                    break;
                }
            }

            // actualizar el mensaje anterior con los nuevos datos disponibles
            if (mensajeAnterior != null)
            {
                mensajeAnterior.direccion = nuevoMensaje.direccion;
                mensajeAnterior.identificador = nuevoMensaje.identificador;
                mensajeAnterior.trackNumber = nuevoMensaje.trackNumber;

                mensajeAnterior.latitud = nuevoMensaje.latitud;
                mensajeAnterior.longitud = nuevoMensaje.longitud;

                mensajeAnterior.mensajeOriginal = nuevoMensaje.mensajeOriginal;

                if (!double.IsNaN(nuevoMensaje.altitud))
                {
                    mensajeAnterior.altitud = nuevoMensaje.altitud;
                }

                if (!double.IsNaN(nuevoMensaje.flightLevel))
                {
                    mensajeAnterior.flightLevel = nuevoMensaje.flightLevel;
                }

                if (nuevoMensaje.detectadoADSB || nuevoMensaje.detectadoRadar)
                {
                    mensajeAnterior.bps = nuevoMensaje.bps;
                    mensajeAnterior.altitudPresionFt = nuevoMensaje.altitudPresionFt;
                    mensajeAnterior.altitudQNHFt = nuevoMensaje.altitudQNHFt;
                    mensajeAnterior.qnhUtilizado = nuevoMensaje.qnhUtilizado;
                }

                if (!double.IsNaN(nuevoMensaje.velocidad))
                {
                    mensajeAnterior.velocidad = nuevoMensaje.velocidad;
                }

                if (!double.IsNaN(nuevoMensaje.rumbo))
                {
                    mensajeAnterior.rumbo = nuevoMensaje.rumbo;
                }

                if (!string.IsNullOrWhiteSpace(nuevoMensaje.mode3A))
                {
                    mensajeAnterior.mode3A = nuevoMensaje.mode3A;
                }

                // actualizar el tiempo y el sistema de detección
                mensajeAnterior.ultimoTiempo = nuevoMensaje.ultimoTiempo;

                mensajeAnterior.detectadoADSB = nuevoMensaje.detectadoADSB;
                mensajeAnterior.detectadoRadar = nuevoMensaje.detectadoRadar;

                if (nuevoMensaje.detectadoADSB)
                {
                    mensajeAnterior.ultimoTiempoADSB =
                        nuevoMensaje.ultimoTiempoADSB;
                }

                if (nuevoMensaje.detectadoRadar)
                {
                    mensajeAnterior.ultimoTiempoRadar =
                        nuevoMensaje.ultimoTiempoRadar;
                }
            }
            else
            {
                // añadir el mensaje si no existe otro del mismo avión y sistema
                MensajesActuales.Add(nuevoMensaje);
            }
        }
        private string ObtenerClaveAvion(AvionSimulacion avion)
        {
            if (!string.IsNullOrEmpty(avion.direccion) &&
                avion.direccion != "-1")
            {
                return avion.direccion;
            }

            return "TRACK_" + avion.trackNumber;
        }

        private bool filtroBlancoPuro = false;
        private bool filtroTransFijo = false;
        private bool filtroGround = false;

        private bool filtroCat21 = true;
        private bool filtroCat48 = true;

        private bool filtroTrayectoria = false;
        private double filtroTrayectoriaMin = 0;
        private double filtroTrayectoriaMax = 360;

        private bool filtroAltura = false;
        private double filtroAlturaMin = 0;
        private double filtroAlturaMax = 600;

        private void aplicarToolStripMenuItem_Click(object sender, EventArgs e)
        {
            FormFiltro ventana = new FormFiltro(
                filtroBlancoPuro,
                filtroTransFijo,
                filtroGround,
                filtroCat21,
                filtroCat48,
                filtroTrayectoria,
                filtroTrayectoriaMin,
                filtroTrayectoriaMax,
                filtroAltura,
                filtroAlturaMin,
                filtroAlturaMax
            );

            if (ventana.ShowDialog() == DialogResult.OK)
            {
                // Guardar los filtros seleccionados
                filtroBlancoPuro = ventana.BlancoPuro;
                filtroTransFijo = ventana.transFijo;
                filtroGround = ventana.ground;

                filtroCat21 = ventana.Cat21;
                filtroCat48 = ventana.Cat48;

                filtroTrayectoria = ventana.FiltrarTrayectoria;
                filtroTrayectoriaMin = ventana.trayectoriaMin;
                filtroTrayectoriaMax = ventana.trayectoriaMax;

                filtroAltura = ventana.FiltrarAltura;
                filtroAlturaMin = ventana.AlturaMin;
                filtroAlturaMax = ventana.AlturaMax;

                // Aplicar todos los filtros, incluido el P3
                ActualizarFiltros();

                // Actualizar el mapa de calor
                InvalidarHeatmap();
                PrepararPuntosHeatmap();
                ActualizarHeatmapDinamico(true);

                gMapControl1.Refresh();
            }
        }

        private void limpiarToolStripMenuItem_Click(object sender, EventArgs e)
        {
            // Restablecer los filtros normales
            RestablecerFiltros();

            // Aplicar los filtros manteniendo el P3 activo
            ActualizarFiltros();

            // Actualizar el mapa de calor
            InvalidarHeatmap();
            PrepararPuntosHeatmap();
            ActualizarHeatmapDinamico(true);

            gMapControl1.Refresh();
        }

        private void RestablecerFiltros()
        {
            filtroBlancoPuro = false;
            filtroTransFijo = false;
            filtroGround = false;

            filtroCat21 = true;
            filtroCat48 = true;

            filtroTrayectoria = false;
            filtroTrayectoriaMin = 0;
            filtroTrayectoriaMax = 360;

            filtroAltura = false;
            filtroAlturaMin = 0;
            filtroAlturaMax = 999;
        }

        private void guardarEnCSVToolStripMenuItem_Click(object sender, EventArgs e)
        {
            // configurar el explorador para guardar el archivo csv
            SaveFileDialog guardar = new SaveFileDialog();

            guardar.Filter = "Archivo CSV (*.csv)|*.csv";
            guardar.DefaultExt = "csv";
            guardar.FileName = "ASTERIX.csv";

            // exportar los mensajes filtrados al archivo seleccionado
            if (guardar.ShowDialog() == DialogResult.OK)
            {
                int cat21 = ListaMensajesFiltrados.Count(m => m.categoria == 21);
                int cat48 = ListaMensajesFiltrados.Count(m => m.categoria == 48);

                ExportarCSV exportador = new ExportarCSV();

                exportador.Exportar(
                    ListaMensajesFiltrados,
                    guardar.FileName
                );

                MessageBox.Show("CSV guardado correctamente");
            }
        }

        private AvionSimulacion BuscarAvionSeleccionado(AvionSimulacion avionAnterior)
        {
            // comprobar que el avión seleccionado existe
            if (avionAnterior == null)
            {
                return null;
            }

            // buscar el avión en la lista actual mediante su dirección o número de track
            foreach (AvionSimulacion avion in AvionesActuales)
            {
                if (!string.IsNullOrEmpty(avionAnterior.direccion) &&
                    avionAnterior.direccion != "-1")
                {
                    if (avion.direccion == avionAnterior.direccion)
                    {
                        return avion;
                    }
                }

                else
                {
                    if (avion.trackNumber == avionAnterior.trackNumber)
                    {
                        return avion;
                    }
                }
            }

            // devolver null si el avión ya no se encuentra en la simulación
            return null;
        }

        private void MostrarTrayectorias()
        {
            // eliminar las trayectorias anteriores del mapa
            capaTrayectorias.Routes.Clear();

            // seleccionar todos los aviones o únicamente los seleccionados
            List<AvionSimulacion> avionesMostrar = mostrarTodasTrayectorias
                ? AvionesActuales
                : avionesTrayectoriaSeleccionados;

            foreach (AvionSimulacion avion in avionesMostrar)
            {
                if (avion.trayectoria == null || avion.trayectoria.Count < 2)
                {
                    continue;
                }

                // convertir las posiciones del avión en puntos del mapa
                List<PointLatLng> puntos = new List<PointLatLng>();

                foreach (double[] punto in avion.trayectoria)
                {
                    puntos.Add(new PointLatLng(punto[0], punto[1]));
                }

                // crear la trayectoria del avión y dibujarla en azul
                GMapRoute ruta = new GMapRoute(
                    puntos,
                    "Trayectoria " + avion.identificador
                );

                ruta.Stroke = new Pen(Color.Blue, 2);

                capaTrayectorias.Routes.Add(ruta);
            }

            // actualizar el mapa para mostrar las trayectorias
            gMapControl1.Refresh();
        }

        private void EliminarAvionesInactivos()
        {
            // Eliminar mensajes antiguos o fuera de TMA
            MensajesActuales.RemoveAll(mensaje =>
            {
                if (TiempoActual - mensaje.ultimoTiempo >= 10)
                    return true;

                if (AvionFueraDeTMAP3(
                    mensaje.identificador,
                    TiempoActual))
                {
                    return true;
                }

                return false;
            });

            // Eliminar aviones antiguos o fuera de TMA
            AvionesActuales.RemoveAll(avion =>
            {
                if (TiempoActual - avion.ultimoTiempo >= 10)
                    return true;

                if (AvionFueraDeTMAP3(
                    avion.identificador,
                    TiempoActual))
                {
                    return true;
                }

                return false;
            });
        }
        private void buttonSimularDesdeHora_Click(object sender, EventArgs e)
        {
            //posibles errores al poner la hora
            if (!int.TryParse(textBoxHora.Text, out int horas) ||
                !int.TryParse(textBoxMinuto.Text, out int minutos) ||
                !int.TryParse(textBoxSegundo.Text, out int segundos))
            {
                MessageBox.Show("Introduce valores numéricos válidos.");
                return;
            }

            if (horas < 0 || horas > 23 ||
                minutos < 0 || minutos > 59 ||
                segundos < 0 || segundos > 59)
            {
                MessageBox.Show("La hora introducida no es válida.");
                return;
            }

            if (ListaMensajesFiltrados.Count == 0)
            {
                MessageBox.Show("Primero debes cargar un archivo ASTERIX.");
                return;
            }

            double nuevoTiempo = horas * 3600 + minutos * 60 + segundos;

            if (nuevoTiempo < tiempoInicioSimulacion ||
                nuevoTiempo > tiempoFinSimulacion)
            {
                MessageBox.Show("La hora está fuera del intervalo de la simulación.");
                return;
            }

            bool estabaReproduciendo = Reproduciendo;

            // Actualizar la barra de reproducción
            trackBarTiempo.Value = Math.Max(
                trackBarTiempo.Minimum,
                Math.Min(
                    trackBarTiempo.Maximum,
                    (int)(nuevoTiempo - tiempoInicioSimulacion)
                )
            );

            barraTiempoNueva.TiempoValor = trackBarTiempo.Value;

            // Aprovechar el método existente para actualizar mapa y datos
            trackBarTiempo_Scroll(sender, EventArgs.Empty);

            // Mostrar la hora introducida
            textBoxHora.Text = horas.ToString("00");
            textBoxMinuto.Text = minutos.ToString("00");
            textBoxSegundo.Text = segundos.ToString("00");

            // Mantener la reproducción si estaba activa
            if (estabaReproduciendo)
            {
                Reproduciendo = true;
                pictureBox1.Image = Properties.Resources.botonPausa;
                timerSimulacion.Start();
            }
        }

        private void mostrarDatosEnCeldasToolStripMenuItem_Click(object sender, EventArgs e)
        {
            dataGridAviones.BringToFront();
            dataGridAviones.Visible = !dataGridAviones.Visible;
            // actualizar la barra después de mostrar la tabla
            if (dataGridAviones.Visible)
            {
                barraDataGrid.BringToFront();
            }

            barraDataGrid.Actualizar();
            mostrarDatosEnCeldasToolStripMenuItem.Checked = dataGridAviones.Visible;
        }

        private void trayectoriasToolStripMenuItem_Click(object sender, EventArgs e)
        {
            mostrarTodasTrayectorias = !mostrarTodasTrayectorias;

            trayectoriasToolStripMenuItem.Checked =
                mostrarTodasTrayectorias;

            if (mostrarTodasTrayectorias)
            {
                // Mostrar todas las trayectorias
                MostrarTrayectorias();
            }
            else
            {
                // Quitar todas las trayectorias
                avionesTrayectoriaSeleccionados.Clear();
                capaTrayectorias.Routes.Clear();
                gMapControl1.Refresh();
            }
        }

        private void mostrarHeatmapCompletoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            mostrarHeatmapDinamico = false;
            LiberarMemoriaHeatmap();
            mostrarHeatmapDinamicoToolStripMenuItem.Checked = false;

            mostrarHeatmap = !mostrarHeatmap;
            mostrarHeatmapCompletoToolStripMenuItem.Checked = mostrarHeatmap;
            if (mostrarHeatmap)
            {
                CalcularHeatmapCompleto();
            }
            capaHeatmap.IsVisibile = mostrarHeatmap;
            gMapControl1.Refresh();

            ActualizarLeyendaHeatmap();
        }


        private void CalcularHeatmapCompleto()
        {
            // eliminar los datos anteriores del mapa de calor
            capaHeatmap.Markers.Clear();

            // definir el tamaño de las celdas del mapa de calor
            const double tamanoCelda = 0.0005;

            // guardar los aviones distintos que han pasado por cada celda
            Dictionary<(int, int), HashSet<string>> densidades =
                new Dictionary<(int, int), HashSet<string>>();

            // recorrer los mensajes filtrados y obtener sus posiciones
            foreach (Mensaje mensaje in ListaMensajesFiltrados)
            {
                double latitud;
                double longitud;
                string identificadorAvion;

                if (mensaje.categoria == 21)
                {
                    TiraDatosDecod021 datos =
                        (TiraDatosDecod021)mensaje.tira;

                    if (datos.PosWGS84HighRes == null ||
                        datos.PosWGS84HighRes.Count < 2)
                        continue;

                    latitud = datos.PosWGS84HighRes[0];
                    longitud = datos.PosWGS84HighRes[1];

                    identificadorAvion = datos.TargetAddress;

                    if (string.IsNullOrWhiteSpace(identificadorAvion))
                        identificadorAvion = datos.TargetIdentification;
                }
                else if (mensaje.categoria == 48)
                {
                    TiraDatosDecod048 datos =
                        (TiraDatosDecod048)mensaje.tira;

                    // descartar los mensajes radar no confirmados o sin identificar
                    bool trackSinIdentificar =
                        string.IsNullOrEmpty(datos.AircrftAddrs) &&
                        string.IsNullOrEmpty(datos.AircrftIddent) &&
                        datos.TargetRep.TYP == "001";

                    if (datos.TrckStatus.CNF == 1 || trackSinIdentificar)
                        continue;

                    if (datos.PositionCorrectedLatLonAlt == null ||
                        datos.PositionCorrectedLatLonAlt.Count < 2)
                        continue;

                    latitud = datos.PositionCorrectedLatLonAlt[0];
                    longitud = datos.PositionCorrectedLatLonAlt[1];

                    identificadorAvion = datos.AircrftAddrs;

                    if (string.IsNullOrWhiteSpace(identificadorAvion))
                        identificadorAvion = datos.AircrftIddent;
                }
                else
                {
                    continue;
                }

                // descartar las posiciones no válidas o sin identificación
                if (double.IsNaN(latitud) ||
                    double.IsNaN(longitud) ||
                    double.IsInfinity(latitud) ||
                    double.IsInfinity(longitud))
                    continue;

                if (string.IsNullOrWhiteSpace(identificadorAvion))
                    continue;

                // calcular la celda correspondiente a la posición del avión
                int fila = (int)Math.Floor(latitud / tamanoCelda);
                int columna = (int)Math.Floor(longitud / tamanoCelda);

                var clave = (fila, columna);

                // crear la celda si todavía no existe
                if (!densidades.TryGetValue(clave, out HashSet<string> aviones))
                {
                    aviones = new HashSet<string>();
                    densidades.Add(clave, aviones);
                }

                // registrar el avión sin contar varias veces el mismo en una celda
                aviones.Add(identificadorAvion);
            }

            // dibujar el mapa de calor con las densidades calculadas
            DibujarHeatmap(densidades);
        }

        private void DibujarHeatmap(
    Dictionary<(int, int), HashSet<string>> densidades)
        {
            capaHeatmap.Markers.Clear();

            if (densidades.Count == 0)
            {
                ActualizarNumerosLeyenda(0);
                gMapControl1.Refresh();
                return;
            }

            // Máximo real de aviones distintos en una celda
            int maximo = densidades.Values.Max(aviones => aviones.Count);

            ActualizarNumerosLeyenda(maximo);

            foreach (var celda in densidades)
            {
                int cantidad = celda.Value.Count;

                if (cantidad == 0)
                    continue;

                double intensidad = maximo > 1
                    ? (double)(cantidad - 1) / (maximo - 1)
                    : 0;

                Color color;

                if (intensidad < 0.33)
                {
                    double t = intensidad / 0.33;

                    color = Color.FromArgb(
                        110, (int)(255 * t), 220, 0);
                }
                else if (intensidad < 0.66)
                {
                    double t = (intensidad - 0.33) / 0.33;

                    color = Color.FromArgb(
                        130, 255, (int)(220 - 100 * t), 0);
                }
                else
                {
                    double t = (intensidad - 0.66) / 0.34;

                    color = Color.FromArgb(
                        160, 255, (int)(120 * (1 - t)), 0);
                }

                double latMin = celda.Key.Item1 * tamanoCeldaHeatmap;
                double lonMin = celda.Key.Item2 * tamanoCeldaHeatmap;

                CeldaHeatmap marcador = new CeldaHeatmap(
                    latMin,
                    latMin + tamanoCeldaHeatmap,
                    lonMin,
                    lonMin + tamanoCeldaHeatmap,
                    color
                );

                capaHeatmap.Markers.Add(marcador);
            }

            gMapControl1.Refresh();
        }

        private void InvalidarHeatmap()
        {
            if (capaHeatmap == null)
                return;

            capaHeatmap.Markers.Clear();

            if (mostrarHeatmap)
                CalcularHeatmapCompleto();
        }

        private void ActualizarHeatmapDinamico(bool forzar = false)
        {
            if (!mostrarHeatmapDinamico)
                return;

            if (!forzar &&
                ultimoTiempoHeatmap >= 0 &&
                TiempoActual >= ultimoTiempoHeatmap &&
                TiempoActual - ultimoTiempoHeatmap < intervaloHeatmap)
            {
                return;
            }
            CalcularDensidadesDinamicas();
            DibujarHeatmap(densidadesDinamicas);

            ultimoTiempoHeatmap = TiempoActual;
            ActualizarLeyendaHeatmap();
        }


        private struct PuntoHeatmap
        {
            public double tiempo;
            public double latitud;
            public double longitud;
            public string identificador;
        }
        private List<PuntoHeatmap> puntosHeatmap = new List<PuntoHeatmap>();
        private Dictionary<(int, int), HashSet<string>> densidadesDinamicas = new Dictionary<(int, int), HashSet<string>>();
        private int siguientePuntoHeatmap = 0;
        private const double tamanoCeldaHeatmap = 0.0005;


        private void PrepararPuntosHeatmap()
        {
            if (!mostrarHeatmapDinamico)
            {
                LiberarMemoriaHeatmap();
                return;
            }

            puntosHeatmap.Clear();

            // recorrer los mensajes filtrados y obtener sus datos
            foreach (Mensaje mensaje in ListaMensajesFiltrados)
            {
                double tiempo;
                double latitud;
                double longitud;
                string identificador;

                // obtener los datos de los mensajes ads-b
                if (mensaje.categoria == 21)
                {
                    TiraDatosDecod021 datos =
                        (TiraDatosDecod021)mensaje.tira;

                    if (datos.PosWGS84HighRes == null ||
                        datos.PosWGS84HighRes.Count < 2)
                        continue;

                    tiempo = datos.TimeReceptionPosition;
                    latitud = datos.PosWGS84HighRes[0];
                    longitud = datos.PosWGS84HighRes[1];

                    identificador = datos.TargetAddress;

                    if (string.IsNullOrWhiteSpace(identificador))
                        identificador = datos.TargetIdentification;
                }

                // obtener los datos de los mensajes radar y descartar los no válidos
                else if (mensaje.categoria == 48)
                {
                    TiraDatosDecod048 datos =
                        (TiraDatosDecod048)mensaje.tira;

                    bool trackSinIdentificar =
                        string.IsNullOrEmpty(datos.AircrftAddrs) &&
                        string.IsNullOrEmpty(datos.AircrftIddent) &&
                        datos.TargetRep.TYP == "001";

                    if (datos.TrckStatus.CNF == 1 || trackSinIdentificar)
                        continue;

                    if (datos.PositionCorrectedLatLonAlt == null ||
                        datos.PositionCorrectedLatLonAlt.Count < 2)
                        continue;

                    tiempo = datos.TimeOfDay;
                    latitud = datos.PositionCorrectedLatLonAlt[0];
                    longitud = datos.PositionCorrectedLatLonAlt[1];

                    identificador = datos.AircrftAddrs;

                    if (string.IsNullOrWhiteSpace(identificador))
                        identificador = datos.AircrftIddent;
                }
                else
                {
                    continue;
                }

                // descartar los mensajes con tiempos, posiciones o identificadores no válidos
                if (double.IsNaN(tiempo) ||
                    double.IsInfinity(tiempo) ||
                    tiempo < 0 ||
                    double.IsNaN(latitud) ||
                    double.IsInfinity(latitud) ||
                    double.IsNaN(longitud) ||
                    double.IsInfinity(longitud) ||
                    string.IsNullOrWhiteSpace(identificador))
                {
                    continue;
                }

                // guardar los puntos válidos para generar el mapa de calor
                puntosHeatmap.Add(new PuntoHeatmap
                {
                    tiempo = tiempo,
                    latitud = latitud,
                    longitud = longitud,
                    identificador = identificador
                });
            }

            // ordenar los puntos cronológicamente
            puntosHeatmap.Sort((a, b) =>
                a.tiempo.CompareTo(b.tiempo));

            // reiniciar los datos del mapa de calor dinámico
            densidadesDinamicas.Clear();
            siguientePuntoHeatmap = 0;
            ultimoTiempoHeatmap = -1;
        }

        private void LiberarMemoriaHeatmap()
        {
            puntosHeatmap.Clear();
            puntosHeatmap.TrimExcess();

            densidadesDinamicas.Clear();
            densidadesDinamicas.TrimExcess();

            siguientePuntoHeatmap = 0;
            ultimoTiempoHeatmap = -1;
        }

        private void CalcularDensidadesDinamicas()
        {
            // Si hemos retrocedido, reconstruir desde el principio
            if (ultimoTiempoHeatmap >= 0 &&
                TiempoActual < ultimoTiempoHeatmap)
            {
                densidadesDinamicas.Clear();
                siguientePuntoHeatmap = 0;
            }

            // Incorporar solo las posiciones hasta TiempoActual
            while (siguientePuntoHeatmap < puntosHeatmap.Count)
            {
                PuntoHeatmap punto =
                    puntosHeatmap[siguientePuntoHeatmap];

                if (punto.tiempo > TiempoActual)
                    break;

                int fila = (int)Math.Floor(
                    punto.latitud / tamanoCeldaHeatmap);

                int columna = (int)Math.Floor(
                    punto.longitud / tamanoCeldaHeatmap);

                var clave = (fila, columna);

                if (!densidadesDinamicas.TryGetValue(
                    clave, out HashSet<string> aviones))
                {
                    aviones = new HashSet<string>();
                    densidadesDinamicas.Add(clave, aviones);
                }

                aviones.Add(punto.identificador);

                siguientePuntoHeatmap++;
            }
        }


        private void mostrarHeatmapDinamicoToolStripMenuItem_Click(object sender, EventArgs e)
        {

            mostrarHeatmapDinamico = !mostrarHeatmapDinamico;

            if (mostrarHeatmapDinamico)
            {
                // Desactivar el modo completo
                mostrarHeatmap = false;
                mostrarHeatmapCompletoToolStripMenuItem.Checked = false;

                mostrarHeatmapDinamicoToolStripMenuItem.Checked = true;

                capaHeatmap.IsVisibile = true;

                PrepararPuntosHeatmap();
                ActualizarHeatmapDinamico(true);
            }
            else
            {
                LiberarMemoriaHeatmap();
                mostrarHeatmapDinamicoToolStripMenuItem.Checked = false;

                capaHeatmap.Markers.Clear();
                capaHeatmap.IsVisibile = false;

                ultimoTiempoHeatmap = -1;
            }

            gMapControl1.Refresh();
        }
        private void AjustarMapa()
        {
            if (IsDisposed ||
                 WindowState == FormWindowState.Minimized)
            {
                return;
            }

            // Márgenes adaptados a la escala de pantalla.
            double escala = DeviceDpi / 96.0;
            int margenDerecho =
                (int)Math.Round(25 * escala);

            int separacionInferior =
                (int)Math.Round(12 * escala);

            // Localizar el comienzo de la zona de controles.
            int limiteInferior = Math.Min(
                textBoxHora.Top,
                Math.Min(
                    textBoxMinuto.Top,
                    Math.Min(
                        textBoxSegundo.Top,
                        Math.Min(
                            label3.Top,
                            Math.Min(
                                label4.Top,
                                Math.Min(
                                    trackBarTiempo.Top,
                                    labelTiempoFinal.Top))))));

            if (barraTiempoNueva != null)
            {
                limiteInferior = Math.Min(
                    limiteInferior,
                    barraTiempoNueva.Top);
            }

            int ancho = Math.Max(
                1,
                ClientSize.Width -
                gMapControl1.Left -
                margenDerecho);

            int alto = Math.Max(
                1,
                limiteInferior -
                separacionInferior -
                gMapControl1.Top);

            // Mantener el mapa por encima de los controles.
            gMapControl1.Size = new Size(ancho, alto);

            // Mantener alineadas la tabla y la ayuda.
            AjustarDataGrid();

            pictureBoxContorles.Bounds =
               gMapControl1.Bounds;
        }

        private void trackBarTiempo_MouseUp(object sender, MouseEventArgs e)
        {
            // Guardar si la simulación estaba reproduciéndose
            bool estabaReproduciendo = Reproduciendo;

            // Actualizar la simulación al tiempo seleccionado
            trackBarTiempo_Scroll(sender, EventArgs.Empty);

            // Recuperar el estado de reproducción
            if (estabaReproduciendo)
            {
                Reproduciendo = true;
                pictureBox1.Image = Properties.Resources.botonPausa;
                timerSimulacion.Start();
            }
        }
        private void ActualizarHoraTextBox()
        {
            // No sobrescribir la hora mientras el usuario la está editando
            if (textBoxHora.Focused ||
                textBoxMinuto.Focused ||
                textBoxSegundo.Focused)
            {
                return;
            }

            TimeSpan hora = TimeSpan.FromSeconds(TiempoActual);

            textBoxHora.Text = ((int)hora.TotalHours).ToString("00");
            textBoxMinuto.Text = hora.Minutes.ToString("00");
            textBoxSegundo.Text = hora.Seconds.ToString("00");
        }
        private void HoraTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                buttonSimularDesdeHora_Click(sender, EventArgs.Empty);
                this.ActiveControl = null;
            }
        }

        public bool controles = false;
        private void moToolStripMenuItem_Click(object sender, EventArgs e)
        {

            if (controles == false)
            {
                pictureBoxContorles.BringToFront();
                pictureBoxContorles.Visible = true;
                controles = true;
                moToolStripMenuItem.Checked = true;
            }
            else
            {
                pictureBoxContorles.Visible = false;
                controles = false;
                moToolStripMenuItem.Checked = false;
            }
        }

        private void pictureBoxContorles_Click(object sender, EventArgs e)
        {
            controles = false;
            pictureBoxContorles.Visible = false;
            moToolStripMenuItem.Checked = false;
        }

        private void ConfigurarScrollBarDataGrid()
        {
            // crear la barra personalizada
            barraDataGrid = new ScrollBarASTERIX();

            // colocarla junto al borde derecho del datagrid
            barraDataGrid.Parent = dataGridAviones.Parent;

            barraDataGrid.Height = dataGridAviones.Height;
            barraDataGrid.Left = dataGridAviones.Right - barraDataGrid.Width;
            barraDataGrid.Top = dataGridAviones.Top;

            barraDataGrid.Anchor = AnchorStyles.Top |
                                   AnchorStyles.Bottom |
                                   AnchorStyles.Right;

            // vincular la barra con la tabla
            barraDataGrid.Vincular(dataGridAviones);
            // actualizar la barra cuando se muestre u oculte el datagrid
            dataGridAviones.VisibleChanged += (sender, e) =>
            {
                barraDataGrid.Actualizar();
            };
            barraDataGrid.BringToFront();

            // mantener su posición si cambia el tamaño de la tabla
            dataGridAviones.SizeChanged += (sender, e) =>
            {
                barraDataGrid.Left =
                    dataGridAviones.Right - barraDataGrid.Width;

                barraDataGrid.Top = dataGridAviones.Top;
                barraDataGrid.Height = dataGridAviones.Height;

                barraDataGrid.Actualizar();
            };

            dataGridAviones.LocationChanged += (sender, e) =>
            {
                barraDataGrid.Left =
                    dataGridAviones.Right - barraDataGrid.Width;

                barraDataGrid.Top = dataGridAviones.Top;
            };
        }

        private void guiaToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Form guia = new MenuTutorial();
            guia.Show();
        }

        private void PosicionarLeyendaHeatmap()
        {
            panelLeyendaHeatmap.Location = new Point(
                gMapControl1.Right - panelLeyendaHeatmap.Width - 15,
                gMapControl1.Bottom - panelLeyendaHeatmap.Height - 15
            );

            panelLeyendaHeatmap.BringToFront();
        }

        private void CrearEscalaHeatmap()
        {
            Bitmap imagen = new Bitmap(
                pictureBoxEscalaHeatmap.Width,
                pictureBoxEscalaHeatmap.Height
            );

            using (Graphics g = Graphics.FromImage(imagen))
            {
                for (int x = 0; x < imagen.Width; x++)
                {
                    double intensidad = (double)x / (imagen.Width - 1);

                    Color color;

                    if (intensidad < 0.33)
                    {
                        double t = intensidad / 0.33;

                        color = Color.FromArgb(
                            (int)(255 * t), 220, 0);
                    }
                    else if (intensidad < 0.66)
                    {
                        double t = (intensidad - 0.33) / 0.33;

                        color = Color.FromArgb(
                            255, (int)(220 - 100 * t), 0);
                    }
                    else
                    {
                        double t = (intensidad - 0.66) / 0.34;

                        color = Color.FromArgb(
                            255, (int)(120 * (1 - t)), 0);
                    }

                    using (Pen lapiz = new Pen(color))
                    {
                        g.DrawLine(
                            lapiz,
                            x, 0,
                            x, imagen.Height
                        );
                    }
                }
            }

            Image imagenAnterior = pictureBoxEscalaHeatmap.Image;
            pictureBoxEscalaHeatmap.Image = imagen;
            imagenAnterior?.Dispose();
        }

        private void ActualizarLeyendaHeatmap()
        {
            panelLeyendaHeatmap.Visible =
                mostrarHeatmap || mostrarHeatmapDinamico;

            if (panelLeyendaHeatmap.Visible)
            {
                PosicionarLeyendaHeatmap();
            }
        }

        private void ActualizarNumerosLeyenda(int maximo)
        {
            if (maximo == 0)
            {
                labelHeatmap0.Text = "0";
                labelHeatmap25.Text = "0";
                labelHeatmap50.Text = "0";
                labelHeatmap75.Text = "0";
                labelHeatmap100.Text = "0";
                return;
            }

            labelHeatmap0.Text = "1";

            labelHeatmap25.Text =
                (1 + (int)Math.Round((maximo - 1) * 0.25)).ToString();

            labelHeatmap50.Text =
                (1 + (int)Math.Round((maximo - 1) * 0.50)).ToString();

            labelHeatmap75.Text =
                (1 + (int)Math.Round((maximo - 1) * 0.75)).ToString();

            labelHeatmap100.Text = maximo.ToString();
        }

        //==============================================================================
        //==============================================================================
        //--------------------------PARTE DEL PROYECTO 3--------------------------------
        //==============================================================================
        //==============================================================================



        private void cargarPlanDeVueloToolStripMenuItem_Click(
            object sender, EventArgs e)
        {
            using (OpenFileDialog explorador = new OpenFileDialog())
            {
                explorador.Title = "Cargar planes de vuelo P3";
                explorador.Filter = "Archivos Excel (*.xlsx)|*.xlsx";

                if (explorador.ShowDialog() != DialogResult.OK)
                    return;

                try
                {
                    // ==========================================
                    // 1. CARGAR PLANES DE VUELO
                    // ==========================================

                    planesVueloP3 = EstadisticasP3.CargarPlanesP3(
                        explorador.FileName);

                    // Identificar SID y grupos
                    IdentificarSIDP3();

                    // Asociar radar con los planes
                    AsignarPlanesVueloP3();

                    ValidarTrayectoriasP3();

                    // Asignar precedentes por pista y ATOT
                    AsignarAvionesPrecedentesP3();

                    // Preparar mensajes visibles
                    mensajesVisiblesP3 = avionesP3
                        .SelectMany(a => a.mensajesRadarP3)
                        .ToHashSet();

                    mostrarSoloAvionesP3 = true;

                    // Aplicar el filtro de vuelos asociados.
                    ActualizarFiltros();

                    if (ListaMensajesFiltrados.Count > 0)
                    {
                        // Situar la reproducción al comienzo de los datos filtrados.
                        BuscarTiempoInicial();

                        // Dibujar los aviones de ese instante.
                        ReconstruirAviones(TiempoActual);
                    }
                    else
                    {
                        MessageBox.Show(
                            this,
                            "No quedan detecciones visibles después de aplicar los filtros. " +
                            "Comprueba los filtros activos y la asociación con los despegues.",
                            "Despegues",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }


                    // ==========================================
                    // 2. CONTADORES DE SEPARACIONES
                    // ==========================================

                    int separacionesCalculadas = 0;
                    int separacionesNoCalculadas = 0;
                    int minimasCalculadas = 0;

                    int incumplimientosRadarTWR = 0;
                    int incumplimientosRadarTMA = 0;

                    int incumplimientosEstelaTWR = 0;
                    int incumplimientosTiempoEstelaTWR = 0;
                    int incumplimientosTotalesEstelaTWR = 0;
                    int incumplimientosEstelaTMA = 0;

                    int perdidasRadarTWR = 0;
                    int perdidasRadarTMA = 0;

                    int perdidasEstelaTWR = 0;
                    int perdidasEstelaTMA = 0;

                    int sinAltitudTWR = 0;
                    int sinAltitudTMA = 0;

                    int altitudesTWRCalculadas = 0;
                    int avionesConAltitudesTMA = 0;
                    int totalMuestrasAltitudTMA = 0;

                    double minimaDiferenciaAltitudTWR =
                        double.PositiveInfinity;


                    // ==========================================
                    // 3. CALCULAR SEPARACIONES
                    // ==========================================

                    foreach (AvionSimulacion avion in avionesP3
                        .Where(a =>
                            a.planVuelo != null &&
                            (a.planVuelo.pistaDespegue == "24L" ||
                             a.planVuelo.pistaDespegue == "06R"))
                        .OrderBy(a => a.planVuelo.atot))
                    {
                        if (avion.mensajesRadarP3 == null ||
                            avion.mensajesRadarP3.Count == 0)
                        {
                            avion.separacionTWR = double.NaN;
                            avion.separacionMinimaTMA = double.NaN;
                            avion.tiempoSeparacionMinimaTMA = double.NaN;

                            avion.motivoSeparacionP3 = "SIN DATOS";
                            avion.estadoEstelaP3 = "SIN DATOS";

                            avion.perdidaRadarTWR = null;
                            avion.perdidaRadarTMA = null;

                            avion.perdidaEstelaTWR = null;
                            avion.perdidaEstelaTMA = null;

                            avion.incumplimientoTiempoEstelaTWR = null;
                            avion.tiempoMinimoEstelaTWR = double.NaN;

                            continue;
                        }
                        // Separación TWR
                        avion.separacionTWR =
                            CalcularSeparacionTWRP3(avion);

                        // Estado del cálculo
                        avion.motivoSeparacionP3 =
                            ComprobarEstadoSeparacionP3(avion);

                        // Separación mínima TMA
                        avion.separacionMinimaTMA =
                            CalcularSeparacionMinimaTMAP3(
                                avion,
                                out double tiempoMinimo,
                                out int comparaciones,
                                out double separacionFinal);

                        avion.tiempoSeparacionMinimaTMA =
                            tiempoMinimo;


                        // ======================================
                        // 3.1. INCUMPLIMIENTO RADAR
                        // ======================================

                        bool? incumpleRadarTWR = null;
                        bool? incumpleRadarTMA = null;

                        if (double.IsFinite(avion.separacionTWR))
                        {
                            incumpleRadarTWR =
                                avion.separacionTWR < 3.0;
                        }

                        if (double.IsFinite(avion.separacionMinimaTMA))
                        {
                            incumpleRadarTMA =
                                avion.separacionMinimaTMA < 3.0;
                        }

                        if (incumpleRadarTWR == true)
                            incumplimientosRadarTWR++;

                        if (incumpleRadarTMA == true)
                            incumplimientosRadarTMA++;


                        // ======================================
                        // 3.2. SEPARACIÓN POR ESTELA
                        // ======================================


                        CalcularIncumplimientoEstelaP3(avion);

                        // Incumplimientos por distancia en TWR
                        if (avion.incumplimientoEstelaTWR == true)
                            incumplimientosEstelaTWR++;

                        // Incumplimientos por tiempo en TWR
                        if (avion.incumplimientoTiempoEstelaTWR == true)
                            incumplimientosTiempoEstelaTWR++;

                        // Incumplimiento por distancia OR tiempo.
                        // Contabilizar una única vez cada pareja.

                        if (avion.incumplimientoTotalEstelaTWR == true)
                        {
                            incumplimientosTotalesEstelaTWR++;
                        }

                        // Incumplimientos por distancia en TMA
                        if (avion.incumplimientoEstelaTMA == true)
                            incumplimientosEstelaTMA++;



                        // ======================================
                        // 3.3. PÉRDIDAS OPERATIVAS
                        // ======================================

                        CalcularPerdidasOperativasP3(avion);

                        if (avion.perdidaRadarTWR == true)
                            perdidasRadarTWR++;

                        if (avion.perdidaRadarTMA == true)
                            perdidasRadarTMA++;

                        if (avion.perdidaEstelaTWR == true)
                            perdidasEstelaTWR++;

                        if (avion.perdidaEstelaTMA == true)
                            perdidasEstelaTMA++;


                        // ======================================
                        // 3.4. COMPROBACIÓN DE ALTITUDES
                        // ======================================

                        if (double.IsFinite(avion.diferenciaAltitudTWR))
                        {
                            altitudesTWRCalculadas++;

                            minimaDiferenciaAltitudTWR = Math.Min(
                                minimaDiferenciaAltitudTWR,
                                avion.diferenciaAltitudTWR);
                        }

                        if (avion.muestrasAltitudTMA > 0)
                        {
                            avionesConAltitudesTMA++;

                            totalMuestrasAltitudTMA +=
                                avion.muestrasAltitudTMA;
                        }

                        if (double.IsFinite(avion.separacionTWR) &&
                            !double.IsFinite(avion.diferenciaAltitudTWR))
                        {
                            sinAltitudTWR++;
                        }

                        if (double.IsFinite(avion.separacionMinimaTMA) &&
                            avion.muestrasAltitudTMA == 0)
                        {
                            sinAltitudTMA++;
                        }


                        // ======================================
                        // 3.5. CONTADORES GENERALES
                        // ======================================

                        if (double.IsFinite(avion.separacionTWR))
                            separacionesCalculadas++;
                        else
                            separacionesNoCalculadas++;

                        if (double.IsFinite(avion.separacionMinimaTMA))
                            minimasCalculadas++;


                        // Actualizar estado final
                        if (double.IsFinite(avion.separacionTWR) &&
                            double.IsFinite(avion.separacionMinimaTMA))
                        {
                            avion.motivoSeparacionP3 = "CALCULADA";
                        }
                        else if (avion.motivoSeparacionP3 == "CALCULADA")
                        {
                            avion.motivoSeparacionP3 =
                                "SEPARACIÓN NO CALCULADA";
                        }
                    }


                    // ==========================================
                    // 4. EVALUACIÓN INDEPENDIENTE LoA
                    // ==========================================

                    int loaEvaluadas = 0;
                    int loaIncumplimientos = 0;
                    int loaNoEvaluables = 0;

                    string estadoCalculoLoA = "NO CALCULADA";

                    resultadosLoAP3.Clear();

                    try
                    {
                        // Buscar la tabla junto al ejecutable.
                        string rutaClasificacion = Path.Combine(
                            AppContext.BaseDirectory,
                            "Tabla_Clasificacion_aeronaves.xlsx");

                        if (File.Exists(rutaClasificacion))
                        {
                            AnalizadorLoAP3 analizador =
                                new AnalizadorLoAP3(rutaClasificacion);

                            foreach (AvionSimulacion avion in avionesP3
                                .Where(a =>
                                    a.planVuelo != null &&
                                    a.mensajesRadarP3 != null &&
                                    a.mensajesRadarP3.Count > 0)
                                .OrderBy(a => a.planVuelo.atot))
                            {
                                PlanVueloP3 precedente =
                                    avion.avionPrecedente?.planVuelo;

                                ResultadoLoAP3 resultado =
                                    analizador.Evaluar(
                                        precedente,
                                        avion.planVuelo,
                                        avion.separacionTWR);

                                resultadosLoAP3[avion.planVuelo] = resultado;

                                if (resultado.incumple.HasValue)
                                {
                                    loaEvaluadas++;

                                    if (resultado.incumple.Value)
                                        loaIncumplimientos++;
                                }
                                else
                                {
                                    loaNoEvaluables++;
                                }
                            }

                            estadoCalculoLoA = "CALCULADA";
                        }
                        else
                        {
                            // Informar únicamente dentro del resumen final.
                            estadoCalculoLoA =
                                "NO CALCULADA: falta Tabla_Clasificacion_aeronaves.xlsx";
                        }
                    }
                    catch (Exception ex)
                    {
                        resultadosLoAP3.Clear();

                        loaEvaluadas = 0;
                        loaIncumplimientos = 0;
                        loaNoEvaluables = 0;

                        // El error aparecerá en el resumen final.
                        estadoCalculoLoA = "ERROR: " + ex.Message;
                    }

                    // ==========================================
                    // 5. RESUMEN FINAL
                    // ==========================================

                    var vuelosEstudiados = avionesP3
                        .Where(a =>
                            a.planVuelo != null &&
                            (a.planVuelo.pistaDespegue == "24L" ||
                             a.planVuelo.pistaDespegue == "06R"))
                        .ToList();

                    var resultadosSeparacion = vuelosEstudiados
                        .Select(a => ClasificarSeparacionP3(a))
                        .ToList();

                    int totalAviones = vuelosEstudiados.Count;

                    int totalParejas = vuelosEstudiados.Count(a =>
                        a.avionPrecedente?.planVuelo != null);

                    int precedentesFueraTMA = vuelosEstudiados.Count(a =>
                        a.motivoSeparacionP3 ==
                        "PRECEDENTE FUERA DE TMA");

                    // TWR

                    int cumpleTWR = resultadosSeparacion.Count(r =>
                        r.twr == "CUMPLE");

                    int noCumpleTWR = resultadosSeparacion.Count(r =>
                        r.twr == "NO CUMPLE");

                    int sinDatosTWR = resultadosSeparacion.Count(r =>
                        r.twr == "SIN DATOS");

                    // TMA

                    int cumpleTMA = resultadosSeparacion.Count(r =>
                        r.tma == "CUMPLE");

                    int noCumpleTMA = resultadosSeparacion.Count(r =>
                        r.tma == "NO CUMPLE");

                    int sinDatosTMA = resultadosSeparacion.Count(r =>
                        r.tma == "SIN DATOS");

                    // GLOBAL

                    int cumpleGlobal = resultadosSeparacion.Count(r =>
                        r.global == "CUMPLE");

                    int noCumpleGlobal = resultadosSeparacion.Count(r =>
                        r.global == "NO CUMPLE");

                    int sinDatosGlobal = resultadosSeparacion.Count(r =>
                        r.global == "SIN DATOS");

                    int evaluadosGlobal =
                        cumpleGlobal + noCumpleGlobal;

                    double porcentajeEvaluado = totalAviones > 0
                        ? 100.0 * evaluadosGlobal / totalAviones
                        : 0.0;

                    MessageBox.Show(
                        "SEPARACIONES TWR / TMA\n\n" +

                        "Despegues estudiados: " + totalAviones +
                        "\nParejas consecutivas: " + totalParejas +
                        "\nPrecedente fuera de TMA: " +
                        precedentesFueraTMA +

                        "\n\nSEPARACIÓN TWR\n" +
                        "CUMPLE: " + cumpleTWR +
                        "\nNO CUMPLE: " + noCumpleTWR +
                        "\nSIN DATOS: " + sinDatosTWR +

                        "\n\nSEPARACIÓN TMA\n" +
                        "CUMPLE: " + cumpleTMA +
                        "\nNO CUMPLE: " + noCumpleTMA +
                        "\nSIN DATOS: " + sinDatosTMA +

                        "\n\nRESULTADO GLOBAL\n" +
                        "CUMPLE: " + cumpleGlobal +
                        "\nNO CUMPLE: " + noCumpleGlobal +
                        "\nSIN DATOS: " + sinDatosGlobal +

                        "\n\nPorcentaje evaluado: " +
                        porcentajeEvaluado.ToString("F2") + " %" +

                        "\n\nINCUMPLIMIENTOS\n" +

                        "Radar TWR: " +
                        incumplimientosRadarTWR +

                        "\nRadar TMA: " +
                        incumplimientosRadarTMA +

                        "\nEstela TWR por distancia: " +
                        incumplimientosEstelaTWR +

                        "\nEstela TWR por tiempo: " +
                        incumplimientosTiempoEstelaTWR +

                        "\nEstela TWR total: " +
                        incumplimientosTotalesEstelaTWR +

                        "\nEstela TMA: " +
                        incumplimientosEstelaTMA +

                        "\nLoA TWR: " +
                        loaIncumplimientos +

                        "\n\nPÉRDIDAS OPERATIVAS\n" +

                        "Radar TWR: " +
                        perdidasRadarTWR +

                        "\nRadar TMA: " +
                        perdidasRadarTMA +

                        "\nEstela TWR: " +
                        perdidasEstelaTWR +

                        "\nEstela TMA: " +
                        perdidasEstelaTMA +

                        (estadoCalculoLoA != "CALCULADA"
                            ? "\n\nLoA: " + estadoCalculoLoA
                            : ""),

                        "Resultados separaciones P3",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Error al cargar los planes de vuelo:\n" +
                        ex.Message,
                        "Proyecto 3",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error
                    );
                }
            }
        }

        private Dictionary<Mensaje, string> deteccionesNoAsociadasP3 =
    new Dictionary<Mensaje, string>();

        private void AsignarPlanesVueloP3()
        {
            LimpiarCachesCargaP3();
            avionesP3.Clear();
            coberturaHorizontalTMAP3.Clear();
            coberturaOperativaTMAP3.Clear();
            LimpiarEstudioVirajes24L();
            tiemposSalidaP3.Clear();
            motivosSalidaP3.Clear();
            intervalosP3.Clear();
            deteccionesNoAsociadasP3.Clear();

            // Incorporar las detecciones exteriores para identificar el momento en que cada avión sale de la TMA
            var mensajesParaAsociarP3 = ListaMensajes
                .Concat(mensajesFueraZonaP3.Where(m =>
                    !m.TransFijo &&
                    m.tira is TiraDatosDecod048 d &&
                    d.TrckStatus.CNF != 1));

            var mensajesSinIndicativo = mensajesParaAsociarP3
                 .Where(m =>
                     m.categoria == 48 &&
                     m.tira is TiraDatosDecod048)
                 .Where(m =>
                 {
                     var d = (TiraDatosDecod048)m.tira;

                     return double.IsFinite(d.TimeOfDay) &&
                         string.IsNullOrWhiteSpace(d.AircrftIddent);
                 })
                 .OrderBy(m =>
                     ((TiraDatosDecod048)m.tira).TimeOfDay)
                 .ToList();

            // Agrupar los mensajes CAT48 por indicativo
            var mensajesPorIndicativo = mensajesParaAsociarP3
                .Where(m =>
                    m.categoria == 48 &&
                    m.tira is TiraDatosDecod048)
                .GroupBy(
                    m => ((TiraDatosDecod048)m.tira)
                        .AircrftIddent?.Trim() ?? "",
                    StringComparer.OrdinalIgnoreCase)
                .Where(g => !string.IsNullOrWhiteSpace(g.Key))
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderBy(m =>
                        ((TiraDatosDecod048)m.tira).TimeOfDay)
                        .ToList(),
                    StringComparer.OrdinalIgnoreCase
                );

            // Preparar una sola vez las referencias de todos los indicativos.
            var indiceGlobalCargaP3 = new IndiceReferenciasCargaP3();

            foreach (var grupo in mensajesPorIndicativo)
            {
                foreach (var mensaje in grupo.Value)
                {
                    indiceGlobalCargaP3.Agregar(
                        (TiraDatosDecod048)mensaje.tira,
                        grupo.Key);
                }
            }

            indiceGlobalCargaP3.Ordenar();

            // No volver a calcular la ambigüedad del mismo mensaje.
            var candidatosCargaP3 = new Dictionary<Mensaje, int>();

            // Agrupar los planes por indicativo
            var planesPorIndicativo = planesVueloP3
                .GroupBy(
                    p => p.indicativo.Trim(),
                    StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderBy(p => p.atot).ToList(),
                    StringComparer.OrdinalIgnoreCase
                );

            // Recorrer los planes de vuelo
            foreach (PlanVueloP3 plan in planesVueloP3)
            {
                AvionSimulacion avion = new AvionSimulacion
                {
                    identificador = plan.indicativo,
                    planVuelo = plan
                };

                string indicativo = plan.indicativo.Trim();

                // Obtener los mensajes radar del indicativo
                if (mensajesPorIndicativo.TryGetValue(
                    indicativo,
                    out List<Mensaje> mensajes))
                {
                    // Intervalo inicial de búsqueda
                    double inicio = Math.Max(0, plan.atot - 60);
                    double fin = Math.Min(86400, plan.atot + 1200);

                    // Buscar otros vuelos con el mismo indicativo
                    List<PlanVueloP3> vuelos =
                        planesPorIndicativo[indicativo];

                    int indice = vuelos.IndexOf(plan);

                    // Si existe un vuelo anterior con el mismo indicativo
                    if (indice > 0)
                    {
                        PlanVueloP3 anterior = vuelos[indice - 1];

                        double puntoMedio =
                            (anterior.atot + plan.atot) / 2.0;

                        inicio = Math.Max(inicio, puntoMedio);
                    }

                    // Si existe un vuelo posterior con el mismo indicativo
                    if (indice < vuelos.Count - 1)
                    {
                        PlanVueloP3 siguiente = vuelos[indice + 1];

                        double puntoMedio =
                            (plan.atot + siguiente.atot) / 2.0;

                        fin = Math.Min(fin, puntoMedio);
                    }

                    // Guardar el intervalo correspondiente a este vuelo
                    intervalosP3[plan] = (inicio, fin);

                    // Obtener detecciones dentro del intervalo
                    var mensajesVuelo = mensajes
                        .Where(m =>
                        {
                            double tiempo =
                                ((TiraDatosDecod048)m.tira).TimeOfDay;

                            return double.IsFinite(tiempo) &&
                                   tiempo >= inicio &&
                                   tiempo < fin;
                        })
                        .ToList();

                    // Detecciones originales del vuelo con indicativo
                    // Referencias originales del vuelo.
                    // No incorporar aquí los mensajes recuperados, para mantener
                    // el mismo criterio de asociación que utilizábamos antes.
                    var indiceLocalCargaP3 = new IndiceReferenciasCargaP3();

                    foreach (var mensajeReferencia in mensajesVuelo)
                    {
                        indiceLocalCargaP3.Agregar(
                            (TiraDatosDecod048)mensajeReferencia.tira,
                            indicativo);
                    }

                    indiceLocalCargaP3.Ordenar();

                    // Saltar directamente al inicio del intervalo del vuelo.
                    int inicioSinIndicativo = LimiteInferiorMensajesCargaP3(
                        mensajesSinIndicativo, inicio);

                    for (int i = inicioSinIndicativo;
                         i < mensajesSinIndicativo.Count;
                         i++)
                    {
                        Mensaje mensaje = mensajesSinIndicativo[i];

                        var datos = (TiraDatosDecod048)mensaje.tira;

                        // La lista está ordenada: no hace falta seguir recorriéndola.
                        if (datos.TimeOfDay >= fin)
                            break;

                        if (!indiceLocalCargaP3.TieneReferenciaCercana(datos))
                            continue;

                        if (!candidatosCargaP3.TryGetValue(
                            mensaje, out int candidatos))
                        {
                            candidatos =
                                indiceGlobalCargaP3.ContarIndicativosCercanos(datos);

                            candidatosCargaP3[mensaje] = candidatos;
                        }

                        if (candidatos == 1)
                        {
                            mensajesVuelo.Add(mensaje);
                        }
                        else
                        {
                            deteccionesNoAsociadasP3[mensaje] =
                                "Asociación ambigua";
                        }
                    }
                    // Ordenar todas las detecciones cronológicamente
                    mensajesVuelo = mensajesVuelo
                        .OrderBy(m =>
                            ((TiraDatosDecod048)m.tira).TimeOfDay)
                        .ToList();


                    // Preparar las detecciones del avión dentro de la TMA
                    avion.mensajesRadarP3 = new List<Mensaje>();

                    bool detectadoDentro = false;

                    foreach (Mensaje mensaje in mensajesVuelo)
                    {
                        TiraDatosDecod048 datos =
                            (TiraDatosDecod048)mensaje.tira;

                        bool fueraZona = FueraZonaGeograficaP3(datos);

                        // Comprobar que el avión ha sido detectado
                        // dentro de la zona después del despegue
                        if (!fueraZona && datos.TimeOfDay >= plan.atot)
                            detectadoDentro = true;

                        // No considerar una salida geográfica si antes
                        // no hemos detectado el avión dentro de la zona
                        if (fueraZona && !detectadoDentro)
                            continue;

                        // Comprobar si el avión ha salido de la TMA
                        if (HaSalidoDeTMAP3(datos, plan))
                        {
                            // Guardar el instante de salida
                            tiemposSalidaP3[plan] = datos.TimeOfDay;

                            string motivo = fueraZona
                                ? "LÍMITE GEOGRÁFICO"
                                : "ALTITUD SUPERIOR A 6000 FT";
                            // Guardar el motivo de salida del vuelo
                            motivosSalidaP3[plan] = motivo;

                            // Dejar de guardar detecciones al salir
                            break;
                        }

                        // Conservar únicamente detecciones interiores
                        if (!fueraZona)
                            avion.mensajesRadarP3.Add(mensaje);
                    }

                }

                // Conservar todos los planes, incluso sin radar
                avionesP3.Add(avion);
            }

            // Obtener las detecciones asociadas
            var mensajesAsociados = new HashSet<Mensaje>();

            foreach (AvionSimulacion avion in avionesP3)
            {
                if (avion.mensajesRadarP3 == null)
                    continue;

                foreach (Mensaje mensaje in avion.mensajesRadarP3)
                {
                    mensajesAsociados.Add(mensaje);
                }
            }

            // Registrar las detecciones que no se han asociado
            foreach (Mensaje mensaje in mensajesSinIndicativo)
            {
                // Las detecciones exteriores solo se utilizan
                // para comprobar la salida de TMA
                if (FueraZonaGeograficaP3(
                    (TiraDatosDecod048)mensaje.tira))
                    continue;

                if (!mensajesAsociados.Contains(mensaje) &&
                    !deteccionesNoAsociadasP3.ContainsKey(mensaje))
                {
                    deteccionesNoAsociadasP3[mensaje] =
                        "Sin asociación válida en la trayectoria";
                }
            }

        }

        private void AsignarAvionesPrecedentesP3()
        {
            // Limpiar las relaciones anteriores
            foreach (AvionSimulacion avion in avionesP3)
            {
                avion.avionPrecedente = null;
            }

            // Separar los despegues por pista
            string[] pistas = { "24L", "06R" };

            foreach (string pista in pistas)
            {
                // Obtener los aviones de esa pista
                // y ordenarlos según su hora de despegue
                List<AvionSimulacion> despegues = avionesP3
                    .Where(a =>
                        a.planVuelo != null &&
                        a.planVuelo.pistaDespegue == pista &&
                        double.IsFinite(a.planVuelo.atot))
                    .OrderBy(a => a.planVuelo.atot)
                    .ToList();

                // Asignar a cada avión el despegue anterior
                for (int i = 1; i < despegues.Count; i++)
                {
                    AvionSimulacion avionActual = despegues[i];
                    AvionSimulacion avionAnterior = despegues[i - 1];

                    avionActual.avionPrecedente = avionAnterior;
                }
            }
        }

        private void ComprobarAsignacionesDuplicadasP3()
        {
            // Buscar mensajes radar asignados a más de un vuelo
            var mensajesDuplicados = avionesP3
                .SelectMany(a => a.mensajesRadarP3)
                .GroupBy(m => m)
                .Where(g => g.Count() > 1)
                .ToList();

            // Buscar indicativos repetidos en los planes de vuelo
            var indicativosRepetidos = planesVueloP3
                .GroupBy(
                    p => p.indicativo,
                    StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .ToList();

            string resultado = "";

            foreach (var grupo in indicativosRepetidos)
            {
                resultado +=
                    grupo.Key +
                    " | Vuelos: " + grupo.Count() +
                    "\n";
            }

            MessageBox.Show(
                "Planes cargados: " + planesVueloP3.Count +
                "\nAviones P3: " + avionesP3.Count +
                "\nAviones con radar: " +
                avionesP3.Count(a => a.mensajesRadarP3.Count > 0) +
                "\nIndicativos repetidos: " +
                indicativosRepetidos.Count +
                "\nMensajes asignados varias veces: " +
                mensajesDuplicados.Count +
                "\n\n" + resultado,
                "Comprobación de asignaciones P3"
            );
        }

        private bool BuscarCruce05P3(
            AvionSimulacion avion,
            out double tiempoCruce,
            out double xCruce,
            out double yCruce)
        {
            tiempoCruce = double.NaN;
            xCruce = double.NaN;
            yCruce = double.NaN;

            if (avion?.planVuelo == null ||
                avion.mensajesRadarP3 == null ||
                avion.mensajesRadarP3.Count == 0)
                return false;

            string pista = avion.planVuelo.pistaDespegue;
            double atot = avion.planVuelo.atot;

            if ((pista != "24L" && pista != "06R") ||
                !double.IsFinite(atot))
                return false;

            // Buscar detecciones posteriores al despegue
            var detecciones = avion.mensajesRadarP3
                .Where(m =>
                    m.categoria == 48 &&
                    m.tira is TiraDatosDecod048)
                .Select(m => (TiraDatosDecod048)m.tira)
                .Where(d =>
                    double.IsFinite(d.TimeOfDay) &&
                    d.TimeOfDay >= atot &&
                    d.TimeOfDay <= atot + 1200)
                .OrderBy(d => d.TimeOfDay);

            foreach (TiraDatosDecod048 datos in detecciones)
            {
                // Comprobar posición
                if (datos.PositionCorrectedLatLonAlt == null ||
                    datos.PositionCorrectedLatLonAlt.Count < 2)
                    continue;

                double lat = datos.PositionCorrectedLatLonAlt[0];
                double lon = datos.PositionCorrectedLatLonAlt[1];

                if (!double.IsFinite(lat) ||
                    !double.IsFinite(lon))
                    continue;

                // Filtro geográfico
                if (lat < 40.9 || lat > 41.7 ||
                    lon < 1.5 || lon > 2.6)
                    continue;

                // Solo detecciones en vuelo
                int stat = datos.CommACAScapability.STAT;

                if (stat != 0 && stat != 2)
                    continue;

                // Flight Level válido
                if (!double.IsFinite(datos.FL.FL) ||
                    datos.FL.V == 1)
                    continue;

                // Obtener posición respecto a la pista
                if (!PosicionRespectoPistaP3(
                    datos,
                    pista,
                    out double distanciaEje,
                    out bool fueraDER))
                    continue;

                // El avión tiene que estar fuera de pista
                if (!fueraDER)
                    continue;

                // Calcular distancia DESDE EL DER
                double distanciaDER =
                    CalcularDistanciaDesdeDERP3(datos, pista);

                if (!double.IsFinite(distanciaDER))
                    continue;

                // Los primeros 0,5 NM después del DER
                // tampoco se consideran.
                if (distanciaDER < 0.5)
                    continue;

                // Primera detección válida
                var posicion = ProyectarCoordenadasP3(
                    lat, lon);

                if (!double.IsFinite(posicion.x) ||
                    !double.IsFinite(posicion.y))
                    continue;

                tiempoCruce = datos.TimeOfDay;
                xCruce = posicion.x;
                yCruce = posicion.y;

                return true;
            }

            return false;
        }


        private double CalcularDistanciaDesdeDERP3(
            TiraDatosDecod048 datos,
            string pista)
        {
            // Posición del avión sobre el eje de pista
            if (!PosicionRespectoPistaP3(
                datos, pista,
                out double posicionEje,
                out bool fueraDER))
            {
                return double.NaN;
            }

            // Coordenadas de los extremos de pista
            double lat24L = 41 + 17.0 / 60 + 31.99 / 3600;
            double lon24L = 2 + 6.0 / 60 + 11.81 / 3600;

            double lat06R = 41 + 16.0 / 60 + 56.32 / 3600;
            double lon06R = 2 + 4.0 / 60 + 27.66 / 3600;

            var extremo24L = ProyectarCoordenadasP3(
                lat24L, lon24L);

            var extremo06R = ProyectarCoordenadasP3(
                lat06R, lon06R);

            // Longitud entre los dos extremos
            double dx = extremo24L.x - extremo06R.x;
            double dy = extremo24L.y - extremo06R.y;

            double longitudPista = Math.Sqrt(dx * dx + dy * dy);

            // Distancia longitudinal desde el DER.
            // Negativa: antes de llegar al DER.
            // Positiva: después de superar el DER.
            double distanciaMetros = posicionEje - longitudPista;

            return distanciaMetros / 1852.0;
        }


        private bool PosicionRespectoPistaP3(
            TiraDatosDecod048 datos,
            string pista,
            out double distanciaEjeMetros,
            out bool fueraDER)
        {
            distanciaEjeMetros = double.NaN;
            fueraDER = false;

            if (datos.PositionCorrectedLatLonAlt == null ||
                datos.PositionCorrectedLatLonAlt.Count < 2)
                return false;

            double latAvion = datos.PositionCorrectedLatLonAlt[0];
            double lonAvion = datos.PositionCorrectedLatLonAlt[1];

            if (!double.IsFinite(latAvion) ||
                !double.IsFinite(lonAvion))
                return false;

            // Extremos de la pista
            double lat24L = 41 + 17.0 / 60 + 31.99 / 3600;
            double lon24L = 2 + 6.0 / 60 + 11.81 / 3600;

            double lat06R = 41 + 16.0 / 60 + 56.32 / 3600;
            double lon06R = 2 + 4.0 / 60 + 27.66 / 3600;

            double latTHR, lonTHR;
            double latDER, lonDER;

            if (pista == "24L")
            {
                latTHR = lat24L;
                lonTHR = lon24L;

                latDER = lat06R;
                lonDER = lon06R;
            }
            else if (pista == "06R")
            {
                latTHR = lat06R;
                lonTHR = lon06R;

                latDER = lat24L;
                lonDER = lon24L;
            }
            else
            {
                return false;
            }

            var thr = ProyectarCoordenadasP3(latTHR, lonTHR);
            var der = ProyectarCoordenadasP3(latDER, lonDER);
            var avion = ProyectarCoordenadasP3(latAvion, lonAvion);

            // Vector desde el THR hacia el DER
            double dx = der.x - thr.x;
            double dy = der.y - thr.y;

            double longitudPista = Math.Sqrt(dx * dx + dy * dy);

            if (longitudPista <= 0)
                return false;

            // Vector desde el THR hasta el avión
            double ax = avion.x - thr.x;
            double ay = avion.y - thr.y;

            // Proyección del avión sobre el eje de pista
            distanciaEjeMetros =
                (ax * dx + ay * dy) / longitudPista;

            // Ha sobrepasado el plano perpendicular
            // al eje de pista que pasa por el DER
            fueraDER = distanciaEjeMetros > longitudPista;

            return true;
        }

        private Dictionary<AvionSimulacion, List<MuestraTrayectoriaP3>>
    trayectoriasP3 =
    new Dictionary<AvionSimulacion, List<MuestraTrayectoriaP3>>();
        // Muestra de la trayectoria de un vuelo P3
        public class MuestraTrayectoriaP3
        {
            public double tiempo;
            public double x;
            public double y;
            public double altitud;
            public bool posicionEstimada;
            public bool altitudEstimada;
            // Comprobar si la posición es válida
            public bool posicionValida =>
                double.IsFinite(x) && double.IsFinite(y);

            // Comprobar si la altitud es válida
            public bool altitudValida =>
                double.IsFinite(altitud);
        }

        private double CalcularSeparacionTWRP3(
    AvionSimulacion avion)
        {
            // Comprobar que existe un avión precedente
            if (avion == null || avion.avionPrecedente == null)
                return double.NaN;

            // Obtener el instante y posición del cruce de 0,5 NM
            bool encontrado = BuscarCruce05P3(
                avion,
                out double tiempoCruce,
                out double xPosterior,
                out double yPosterior);

            if (!encontrado)
                return double.NaN;
            // Comprobar si el precedente ya salió de la TMA
            if (avion.avionPrecedente.planVuelo != null &&
                tiemposSalidaP3.TryGetValue(
                    avion.avionPrecedente.planVuelo,
                    out double salidaPrecedente) &&
                tiempoCruce >= salidaPrecedente)
            {
                return double.NaN;
            }

            // Obtener la posición del precedente en el mismo instante
            bool precedenteEncontrado =
                ObtenerPosicionInterpoladaP3(
                    avion.avionPrecedente,
                    tiempoCruce,
                    out double xPrecedente,
                    out double yPrecedente);

            if (!precedenteEncontrado)
                return double.NaN;

            // Calcular separación horizontal
            double dx = xPosterior - xPrecedente;
            double dy = yPosterior - yPrecedente;

            double distanciaMetros = Math.Sqrt(
                dx * dx + dy * dy);

            return distanciaMetros / 1852.0;
        }

        private double CalcularSeparacionMinimaTMAP3(
    AvionSimulacion avion,
    out double tiempoMinimo,
    out int comparaciones,
    out double separacionFinal)
        {
            tiempoMinimo = double.NaN;
            comparaciones = 0;
            separacionFinal = double.NaN;

            var coberturaHorizontal = new CoberturaSeparacionP3();

            if (avion != null)
            {
                coberturaHorizontalTMAP3[avion] =
                    coberturaHorizontal;
            }

            if (avion == null || avion.avionPrecedente == null)
                return double.NaN;

            // Obtener el instante exacto de entrada en TMA
            bool cruceEncontrado = BuscarCruce05P3(
                avion,
                out double inicioTMA,
                out double xCruce,
                out double yCruce);

            if (!cruceEncontrado)
                return double.NaN;

            // Comprobar que el precedente sigue dentro de la TMA
            if (avion.avionPrecedente.planVuelo != null &&
                tiemposSalidaP3.TryGetValue(
                    avion.avionPrecedente.planVuelo,
                    out double salidaPrecedenteInicial) &&
                inicioTMA >= salidaPrecedenteInicial)
            {
                return double.NaN;
            }

            double separacionMinima = double.MaxValue;

            // Obtener detecciones posteriores al cruce
            var detecciones = avion.mensajesRadarP3
                .Where(m =>
                    m.categoria == 48 &&
                    m.tira is TiraDatosDecod048)
                .Select(m => (TiraDatosDecod048)m.tira)
                .Where(d =>
                    double.IsFinite(d.TimeOfDay) &&
                    d.TimeOfDay > inicioTMA)
                .OrderBy(d => d.TimeOfDay);

            foreach (TiraDatosDecod048 datos in detecciones)
            {

                // Detener las comparaciones si el seguidor ha salido de la zona de estudio
                if (avion.planVuelo != null &&
                    tiemposSalidaP3.TryGetValue(
                        avion.planVuelo,
                        out double salidaSeguidor) &&
                    datos.TimeOfDay >= salidaSeguidor)
                {
                    break;
                }

                if (avion.avionPrecedente.planVuelo != null &&
                    tiemposSalidaP3.TryGetValue(
                        avion.avionPrecedente.planVuelo,
                        out double salidaPrecedente))
                {
                    if (datos.TimeOfDay >= salidaPrecedente)
                        break;
                }
                if (datos.PositionCorrectedLatLonAlt == null ||
                    datos.PositionCorrectedLatLonAlt.Count < 2)
                    continue;

                double lat = datos.PositionCorrectedLatLonAlt[0];
                double lon = datos.PositionCorrectedLatLonAlt[1];

                if (!double.IsFinite(lat) || !double.IsFinite(lon))
                    continue;

                // Filtro geográfico del P3
                if (lat < 40.9 || lat > 41.7 ||
                    lon < 1.5 || lon > 2.6)
                    continue;

                // Comprobar estado del avión
                int stat = datos.CommACAScapability.STAT;

                if (stat != 0 && stat != 2)
                    continue;

                // Comprobar Flight Level
                if (!double.IsFinite(datos.FL.FL) ||
                    datos.FL.V == 1)
                    continue;

                // Comprobar altitud
                if (!double.IsFinite(ObtenerAltitudTrabajoP3(datos)))
                    continue;

                // No utilizar detecciones superiores al límite
                if (HaSalidoDeTMAP3(datos, avion.planVuelo))
                    break;

                // Posición del segundo avión
                var posterior = ProyectarCoordenadasP3(
                    lat, lon);

                // Posición del precedente en el mismo instante
                bool encontrado = ObtenerPosicionInterpoladaP3(
                    avion.avionPrecedente,
                    datos.TimeOfDay,
                    out double xAnterior,
                    out double yAnterior);

                if (!encontrado)
                    continue;

                // Calcular distancia horizontal
                double dx = posterior.x - xAnterior;
                double dy = posterior.y - yAnterior;

                double separacion =
                    Math.Sqrt(dx * dx + dy * dy) / 1852.0;

                if (double.IsFinite(separacion))
                {
                    coberturaHorizontal.Registrar(
                        datos.TimeOfDay);
                }

                comparaciones++;

                separacionFinal = separacion;

                // Guardar la separación mínima
                if (separacion < separacionMinima)
                {
                    separacionMinima = separacion;
                    tiempoMinimo = datos.TimeOfDay;
                }
            }

            if (separacionMinima == double.MaxValue)
                return double.NaN;

            return separacionMinima;
        }
        private void AplicarFiltroMensajesP3()
        {
            if (!mostrarSoloAvionesP3)
                return;

            Filtros gestorFiltros = new Filtros();

            ListaMensajesFiltrados =
                gestorFiltros.FiltrarDespeguesP3(
                    ListaMensajesFiltrados,
                    mensajesVisiblesP3);
        }

        private void ActualizarFiltros()
        {
            Filtros gestorFiltros = new Filtros();

            ListaMensajesFiltrados = gestorFiltros.AplicarFiltros(
                ListaMensajes,
                filtroCat48,
                filtroCat21,
                filtroBlancoPuro,
                filtroTransFijo,
                filtroTrayectoria,
                filtroTrayectoriaMin,
                filtroTrayectoriaMax,
                filtroGround,
                filtroAltura,
                filtroAlturaMin,
                filtroAlturaMax,
                mostrarSoloAvionesP3,
                mensajesVisiblesP3
            );

            ReconstruirAviones(TiempoActual);
        }

        private static string InferirSIDPorPuntosP3(
    string pista,
    string ruta)
        {
            // Permite reconocer tanto "DCT BL808"
            // como expresiones del tipo "020(BL808)".

            var familias = new HashSet<string>();

            void Regla(string familia, string patron)
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(
                    ruta, patron))
                {
                    familias.Add(familia);
                }
            }

            // =============================================
            // PISTA 24L
            // =============================================

            if (pista == "24L")
            {
                // Puntos característicos de cada procedimiento.

                Regla("LOTOS", @"\b(?:BL807|BL808)\b");

                Regla("SENIA", @"\b(?:BL806|BL836)\b");

                Regla("DALIN", @"\bBL812\b");

                Regla("DIPES", @"\bBL813\b");

                Regla("AGENA", @"\bBL827\b");

                Regla("OLOXO", @"\bBL816\b");

                // Secuencias probables observadas en los
                // planes de vuelo del Excel.

                // BL811 es compartido por AGENA y DIPES.
                Regla("AGENA",
                    @"\bBL811\b.*?\bBODEQ\b");

                // BL809 es compartido por LARPA y DUNES.
                Regla("LARPA",
                    @"\bBL809\b.*?\b(?:TOLSO|POS)\b");

                // BL814 es compartido por LOBAR y GRAUS.
                Regla("LOBAR",
                    @"\bBL814\b.*?\bLRD\b.*?\bDIRMU\b");
            }

            // =============================================
            // PISTA 06R
            // =============================================

            else if (pista == "06R")
            {
                Regla("DALIN", @"\bFEVIK\b");

                Regla("AGENA", @"\bSALON\b");

                Regla("DIPES", @"\bBL706\b");

                Regla("DUQQI", @"\bBL722\b");

                Regla("LOBAR", @"\bBL714\b");
            }

            // Si hay varias SID posibles, no realizar
            // una asignación arbitraria.

            return familias.Count == 1
                ? familias.Single()
                : "";
        }

        private void IdentificarSIDP3()
        {
            // Grupos de SID según la pista de despegue
            string[][] grupos24L =
            {
        new[] { "OLOXO", "NATPI", "MOPAS", "GRAUS",
                "LOBAR", "MAMUK", "REBUL", "VIBOK", "DUQQI" },

        new[] { "DUNES", "LARPA", "LOTOS", "SENIA" },

        new[] { "DALIN", "AGENA", "DIPES" }
    };

            string[][] grupos06R =
            {
        new[] { "OLOXO", "NATPI", "MOPAS", "LOBAR",
                "GRAUS", "MAMUK", "REBUL", "VIBOK", "DUQQI" },

        new[] { "LARPA", "DUNES", "SENIA", "LOTOS" },

        new[] { "AGENA", "DALIN", "DIPES" }
    };

            foreach (PlanVueloP3 plan in planesVueloP3)
            {
                plan.sidDetectada = "-";
                plan.grupoSID = "-";
                plan.sidInferidaPorPuntos = false;

                string pista = plan.pistaDespegue;
                string ruta = plan.rutaSACTA?.ToUpperInvariant() ?? "";

                // Solo analizar las pistas del P3
                if (pista != "24L" && pista != "06R")
                    continue;

                // Corregir SID LEBL1W cuando la ruta corresponde a LOBAR.
                if (pista == "24L" &&
                    string.Equals(
                        plan.procDesp?.Trim(),
                        "LEBL1W",
                        StringComparison.OrdinalIgnoreCase) &&
                    System.Text.RegularExpressions.Regex.IsMatch(
                        ruta, @"\bLOBAR\b"))
                {
                    plan.sidDetectada = "LOBAR1C";
                    plan.grupoSID = "G1";
                    plan.sidInferidaPorPuntos = true;

                    continue;
                }

                string[][] grupos = pista == "24L"
                    ? grupos24L
                    : grupos06R;

                // 1. Si el Excel ya contiene una SID, utilizarla directamente
                if (!string.IsNullOrWhiteSpace(plan.procDesp) &&
                    plan.procDesp.Trim() != "-")
                {
                    plan.sidDetectada = plan.procDesp.Trim();

                    string procedimiento =
                        plan.procDesp.Trim().ToUpperInvariant();

                    // Determinar el grupo a partir de la SID original
                    for (int i = 0; i < grupos.Length; i++)
                    {
                        if (grupos[i].Any(punto =>
                            System.Text.RegularExpressions.Regex.IsMatch(
                                procedimiento,
                                "^" + punto + @"\d+[A-Z]$")))
                        {
                            plan.grupoSID = "G" + (i + 1);
                            break;
                        }
                    }

                    // No hace falta analizar RutaSACTA
                    continue;
                }

                // 2. Si no hay SID original, buscar puntos en RutaSACTA
                var coincidencias = new List<(string punto, int posicion)>();

                for (int i = 0; i < grupos.Length; i++)
                {
                    foreach (string punto in grupos[i])
                    {
                        var encontrados =
                            System.Text.RegularExpressions.Regex.Matches(
                                ruta,
                                @"\b" + punto + @"\b");

                        foreach (System.Text.RegularExpressions.Match m
                            in encontrados)
                        {
                            coincidencias.Add((punto, m.Index));
                        }
                    }
                }

                // DUQQI y VIBOK pueden ser puntos intermedios.
                // Si existe otro candidato, priorizar ese.
                var candidatos = coincidencias
                    .Where(c => c.punto != "DUQQI" &&
                                c.punto != "VIBOK")
                    .ToList();

                string puntoSID;

                if (candidatos.Count > 0)
                {
                    puntoSID = candidatos
                        .OrderBy(c => c.posicion)
                        .Last().punto;
                }
                else
                {
                    puntoSID = InferirSIDPorPuntosP3(
                        pista,
                        ruta);

                    if (string.IsNullOrEmpty(puntoSID))
                        continue;

                    // Marcar que se ha utilizado el nuevo procedimiento.
                    plan.sidInferidaPorPuntos = true;
                }

                // 3. Determinar el grupo de la SID inferida
                for (int i = 0; i < grupos.Length; i++)
                {
                    if (grupos[i].Contains(puntoSID))
                    {
                        plan.grupoSID = "G" + (i + 1);
                        break;
                    }
                }

                // 4. Buscar una SID conocida de la misma pista
                // y asociada al mismo punto de salida
                string sidConocida = planesVueloP3
                    .Where(p =>
                        p.pistaDespegue == pista &&
                        !string.IsNullOrWhiteSpace(p.procDesp) &&
                        p.procDesp.Trim() != "-" &&
                        System.Text.RegularExpressions.Regex.IsMatch(
                            p.procDesp.Trim(),
                            "^" + puntoSID + @"\d+[A-Z]$",
                            System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    .Select(p => p.procDesp.Trim())
                    .GroupBy(s => s, StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(g => g.Count())
                    .Select(g => g.Key)
                    .FirstOrDefault();

                if (!string.IsNullOrEmpty(sidConocida))
                {
                    // SID probable según los procedimientos del Excel
                    plan.sidDetectada = sidConocida;
                }
                else
                {
                    // Se conoce la familia, pero no la versión exacta
                    plan.sidDetectada = puntoSID +
                        (pista == "24L" ? "-C" : "-R");
                }
            }
        }
        // Obtener la altitud de trabajo para P3
        private double ObtenerAltitudTrabajoP3(TiraDatosDecod048 datos)
        {
            if (datos == null || datos.FL.V != 0)
                return double.NaN;

            // Utilizar la altitud corregida por QNH
            if (double.IsFinite(datos.altitudQNHFt) &&
                datos.altitudQNHFt >= 0)
            {
                return datos.altitudQNHFt;
            }

            // Si no hay QNH, utilizar la altitud de presión
            if (double.IsFinite(datos.altitudPresionFt) &&
                datos.altitudPresionFt >= 0)
            {
                return datos.altitudPresionFt;
            }

            return double.NaN;
        }
        private bool SuperaAltitudMaximaP3(TiraDatosDecod048 datos)
        {
            double altitud = ObtenerAltitudTrabajoP3(datos);

            return double.IsFinite(altitud) && altitud > 6000;
        }


        private bool FueraZonaGeograficaP3(TiraDatosDecod048 datos)
        {
            if (datos == null ||
                datos.PositionCorrectedLatLonAlt == null ||
                datos.PositionCorrectedLatLonAlt.Count < 2)
                return false;

            double lat = datos.PositionCorrectedLatLonAlt[0];
            double lon = datos.PositionCorrectedLatLonAlt[1];

            // Comprobar que las coordenadas son válidas
            if (!double.IsFinite(lat) || !double.IsFinite(lon))
                return false;

            // Comprobar los límites geográficos del P3
            return lat <= 40.9 || lat >= 41.7 ||
                   lon <= 1.5 || lon >= 2.6;
        }


        private bool HaSalidoDeTMAP3(
            TiraDatosDecod048 datos,
            PlanVueloP3 plan)
        {
            if (datos == null || plan == null)
                return false;

            // No declarar la salida antes del despegue.
            if (!double.IsFinite(datos.TimeOfDay) ||
                !double.IsFinite(plan.atot) ||
                datos.TimeOfDay < plan.atot)
            {
                return false;
            }

            // Finalizar por salida de la zona geográfica.
            if (FueraZonaGeograficaP3(datos))
                return true;

            // Finalizar por superar 6000 ft,
            // independientemente de la posición respecto al DER.
            return SuperaAltitudMaximaP3(datos);
        }

        private string ComprobarEstadoSeparacionP3(
    AvionSimulacion avion)
        {
            // Comprobar que existe el avión
            if (avion == null)
                return "AVIÓN NO VÁLIDO";

            // Comprobar que existe un precedente
            if (avion.avionPrecedente == null)
                return "SIN PRECEDENTE";

            // Comprobar detecciones del avión posterior
            if (avion.mensajesRadarP3 == null ||
                avion.mensajesRadarP3.Count == 0)
                return "SIN DETECCIONES RADAR";

            // Buscar el cruce de 0,5 NM
            bool cruceEncontrado = BuscarCruce05P3(
                avion,
                out double tiempoCruce,
                out double x,
                out double y);

            if (!cruceEncontrado)
                return "SIN CRUCE DE 0,5 NM";

            // Obtener el precedente
            AvionSimulacion precedente =
                avion.avionPrecedente;

            // Comprobar si el precedente ha superado
            // los 6000 ft o FL60
            if (precedente.planVuelo != null &&
                tiemposSalidaP3.TryGetValue(
                    precedente.planVuelo,
                    out double tiempoSalida))
            {
                if (tiempoSalida <= tiempoCruce)
                {
                    return "PRECEDENTE FUERA DE TMA";
                }
            }

            // Comprobar detecciones del precedente
            if (precedente.mensajesRadarP3 == null ||
                precedente.mensajesRadarP3.Count == 0)
            {
                return "PRECEDENTE SIN RADAR";
            }

            // Intentar obtener la posición del precedente
            // en el instante en que el posterior entra en TMA
            bool posicionEncontrada =
                ObtenerPosicionInterpoladaP3(
                    precedente,
                    tiempoCruce,
                    out double xPrecedente,
                    out double yPrecedente);

            if (!posicionEncontrada)
            {
                return "SIN POSICIÓN RADAR SUFICIENTE";
            }

            return "CALCULADA";
        }

        private void ValidarSeparacionesP3()
        {
            string[] indicativos =
            {
        "VLG6152",
        "RYR699N",
        "VLG73QE"
    };

            foreach (string indicativo in indicativos)
            {
                AvionSimulacion avion = avionesP3.FirstOrDefault(a =>
                    string.Equals(
                        a.identificador,
                        indicativo,
                        StringComparison.OrdinalIgnoreCase));

                if (avion == null || avion.avionPrecedente == null)
                    continue;

                bool primeraDeteccion = BuscarCruce05P3(
                    avion,
                    out double tiempoPrimera,
                    out double xPrimera,
                    out double yPrimera);

                double twrRecalculada =
                    CalcularSeparacionTWRP3(avion);

                double tmaRecalculada =
                    CalcularSeparacionMinimaTMAP3(
                        avion,
                        out double instanteMinimo,
                        out int comparaciones,
                        out double ultima);

                Debug.WriteLine(
                    "\n====================================");

                Debug.WriteLine("AVIÓN: " + avion.identificador);

                Debug.WriteLine(
                    "PRECEDENTE: " +
                    avion.avionPrecedente.identificador);

                Debug.WriteLine(
                    "PRIMERA DETECCIÓN DESPUÉS DE 0,5 NM DER: " +
                    (primeraDeteccion
                        ? TimeSpan.FromSeconds(tiempoPrimera)
                            .ToString(@"hh\:mm\:ss\.fff")
                        : "NO DISPONIBLE"));

                Debug.WriteLine(
                    "TWR GUARDADA: " + avion.separacionTWR);

                Debug.WriteLine(
                    "TWR RECALCULADA: " + twrRecalculada);

                Debug.WriteLine(
                    "TMA GUARDADA: " + avion.separacionMinimaTMA);

                Debug.WriteLine(
                    "TMA RECALCULADA: " + tmaRecalculada);

                Debug.WriteLine(
                    "MUESTRAS TMA (SIN TWR): " + comparaciones);

                Debug.WriteLine(
                    "INSTANTE MÍNIMO TMA: " +
                    (double.IsFinite(instanteMinimo)
                        ? TimeSpan.FromSeconds(instanteMinimo)
                            .ToString(@"hh\:mm\:ss\.fff")
                        : "N/A"));

                Debug.WriteLine(
                    "====================================\n");
            }
        }

        private bool AvionFueraDeTMAP3(
    string indicativo,
    double tiempoActual)
        {
            if (!mostrarSoloAvionesP3 ||
                string.IsNullOrWhiteSpace(indicativo))
                return false;

            // Buscar los planes del avión
            foreach (AvionSimulacion avion in avionesP3)
            {
                if (!string.Equals(
                    avion.identificador?.Trim(),
                    indicativo.Trim(),
                    StringComparison.OrdinalIgnoreCase))
                    continue;

                PlanVueloP3 plan = avion.planVuelo;

                if (plan == null)
                    continue;

                // Comprobar el intervalo de este vuelo
                if (!intervalosP3.TryGetValue(
                    plan,
                    out var intervalo))
                    continue;

                if (tiempoActual < intervalo.inicio ||
                    tiempoActual >= intervalo.fin)
                    continue;

                // Comprobar si existe un instante de salida
                if (!tiemposSalidaP3.TryGetValue(
                    plan,
                    out double tiempoSalida))
                    return false;

                // El avión ha superado el límite de TMA
                return tiempoActual >= tiempoSalida;
            }

            return false;
        }

        private void CalcularIncumplimientoEstelaP3(
            AvionSimulacion avion)
        {
            if (avion == null)
                return;

            // Reiniciar resultados
            avion.minimaEstelaTWR = double.NaN;
            avion.minimaEstelaTMA = double.NaN;
            avion.tiempoMinimoEstelaTWR = double.NaN;
            avion.tiempoEntreDespeguesP3 = double.NaN;

            avion.incumplimientoEstelaTWR = null;
            avion.incumplimientoTiempoEstelaTWR = null;
            avion.incumplimientoEstelaTMA = null;
            avion.estadoEstelaP3 = "NO CALCULADA";

            if (avion.planVuelo == null ||
                avion.avionPrecedente?.planVuelo == null)
            {
                avion.estadoEstelaP3 = "SIN PRECEDENTE";
                return;
            }

            PlanVueloP3 planSeguidor = avion.planVuelo;
            PlanVueloP3 planPrecedente =
                avion.avionPrecedente.planVuelo;

            // Leer la estela ICAO directamente del Excel
            string categoriaPrecedente =
                planPrecedente.estela;

            string categoriaSeguidor =
                planSeguidor.estela;

            if (!SeparacionesEstela.CategoriaValida(
                    categoriaPrecedente) ||
                !SeparacionesEstela.CategoriaValida(
                    categoriaSeguidor))
            {
                avion.estadoEstelaP3 = "CATEGORÍA DESCONOCIDA";
                return;
            }

            // Consultar los mínimos del documento
            double? minimaTWR = SeparacionesEstela.MinimaTWR(
                categoriaPrecedente, categoriaSeguidor);

            double? minimaTMA = SeparacionesEstela.MinimaTMA(
                categoriaPrecedente, categoriaSeguidor);

            double? tiempoTWR = SeparacionesEstela.TiempoTWR(
                categoriaPrecedente, categoriaSeguidor);

            // No aplica únicamente cuando no hay ningún mínimo:
            // ni distancia TWR, ni distancia TMA, ni tiempo TWR.
            if (!minimaTWR.HasValue &&
                !minimaTMA.HasValue &&
                !tiempoTWR.HasValue)
            {
                avion.estadoEstelaP3 = "NO APLICA";
                return;
            }

            if (minimaTWR.HasValue)
            {
                avion.minimaEstelaTWR = minimaTWR.Value;

                // Comparar distancia medida en TWR
                if (double.IsFinite(avion.separacionTWR))
                {
                    avion.incumplimientoEstelaTWR =
                        avion.separacionTWR < minimaTWR.Value;
                }
            }

            // Intervalo entre las primeras detecciones válidas
            // a 0,5 NM después del DER.
            avion.tiempoEntreDespeguesP3 =
                CalcularIntervaloPasos05P3(
                    avion,
                    out double pasoPrecedente05,
                    out double pasoSeguidor05);

            if (tiempoTWR.HasValue)
            {
                avion.tiempoMinimoEstelaTWR = tiempoTWR.Value;

                if (double.IsFinite(avion.tiempoEntreDespeguesP3) &&
                    avion.tiempoEntreDespeguesP3 >= 0)
                {
                    avion.incumplimientoTiempoEstelaTWR =
                        avion.tiempoEntreDespeguesP3 <
                        tiempoTWR.Value;
                }
            }

            if (minimaTMA.HasValue)
            {
                avion.minimaEstelaTMA = minimaTMA.Value;

                // Comparar la separación mínima obtenida en TMA
                if (double.IsFinite(avion.separacionMinimaTMA))
                {
                    avion.incumplimientoEstelaTMA =
                        avion.separacionMinimaTMA < minimaTMA.Value;
                }
            }

            avion.estadoEstelaP3 = "EVALUADA";
        }

        private double CalcularIntervaloPasos05P3(
    AvionSimulacion avion,
    out double tiempoPrecedente,
    out double tiempoSeguidor)
        {
            tiempoPrecedente = double.NaN;
            tiempoSeguidor = double.NaN;

            if (avion == null || avion.avionPrecedente == null)
                return double.NaN;

            bool precedenteEncontrado = BuscarCruce05P3(
                avion.avionPrecedente,
                out tiempoPrecedente,
                out double xp,
                out double yp);

            bool seguidorEncontrado = BuscarCruce05P3(
                avion,
                out tiempoSeguidor,
                out double xs,
                out double ys);

            if (!precedenteEncontrado ||
                !seguidorEncontrado ||
                !double.IsFinite(tiempoPrecedente) ||
                !double.IsFinite(tiempoSeguidor) ||
                tiempoSeguidor < tiempoPrecedente)
            {
                return double.NaN;
            }

            return tiempoSeguidor - tiempoPrecedente;
        }

        private void CalcularPerdidasOperativasP3(
            AvionSimulacion avion)
        {
            if (avion == null)
                return;

            // Reiniciar los resultados
            avion.diferenciaAltitudTWR = double.NaN;

            avion.perdidaRadarTWR = null;
            avion.perdidaRadarTMA = null;
            avion.perdidaEstelaTWR = null;
            avion.perdidaEstelaTMA = null;

            avion.muestrasAltitudTMA = 0;

            avion.tiempoPrimeraPerdidaRadarTMA = double.NaN;
            avion.distanciaPrimeraPerdidaRadarTMA = double.NaN;
            avion.diferenciaAltitudPrimeraPerdidaRadarTMA = double.NaN;

            avion.tiempoPrimeraPerdidaEstelaTMA = double.NaN;
            avion.distanciaPrimeraPerdidaEstelaTMA = double.NaN;
            avion.diferenciaAltitudPrimeraPerdidaEstelaTMA = double.NaN;

            var coberturaOperativa = new CoberturaSeparacionP3();

            coberturaOperativaTMAP3[avion] =
                coberturaOperativa;

            if (avion.planVuelo == null ||
                avion.avionPrecedente?.planVuelo == null)
                return;

            AvionSimulacion precedente = avion.avionPrecedente;

            // =====================================================
            // 1. ZONA TWR
            // =====================================================

            bool primeraDeteccion = BuscarCruce05P3(
                avion,
                out double tiempoTWR,
                out double xTWR,
                out double yTWR);

            if (!primeraDeteccion)
                return;

            // Comprobar que el precedente sigue dentro de TMA
            if (tiemposSalidaP3.TryGetValue(
                precedente.planVuelo,
                out double salidaPrecedente) &&
                tiempoTWR >= salidaPrecedente)
            {
                return;
            }

            bool altitudSeguidor = ObtenerAltitudPresionInterpoladaP3(
    avion, tiempoTWR, out double hSeguidor);

            bool altitudPrecedente = ObtenerAltitudPresionInterpoladaP3(
                precedente, tiempoTWR, out double hPrecedente);

            // null significa que no conocemos la diferencia vertical.
            bool? verticalInsuficienteTWR = null;

            if (altitudSeguidor && altitudPrecedente)
            {
                double diferencia = Math.Abs(
                    hSeguidor - hPrecedente);

                avion.diferenciaAltitudTWR = diferencia;

                verticalInsuficienteTWR =
                    diferencia < 1000.0;

                // Radar: exige distancia y altura simultáneamente.
                if (double.IsFinite(avion.separacionTWR))
                {
                    avion.perdidaRadarTWR =
                        avion.separacionTWR < 3.0 &&
                        verticalInsuficienteTWR.Value;
                }
            }

            // ==========================================
            // PÉRDIDA OPERATIVA ESTELA TWR
            // ==========================================

            // Incumplimiento:
            // distancia inferior al mínimo
            // OR tiempo inferior al mínimo.
            //
            // Pérdida operativa:
            // incumplimiento AND altura inferior a 1000 ft.

            bool? incumpleEstela =
                avion.incumplimientoTotalEstelaTWR;

            avion.perdidaEstelaTWR = null;

            if (incumpleEstela.HasValue)
            {
                avion.perdidaEstelaTWR =
                    incumpleEstela & verticalInsuficienteTWR;
            }
            // =====================================================
            // 2. ZONA TMA
            // =====================================================

            // Solo detecciones posteriores a la primera TWR
            var detecciones = avion.mensajesRadarP3
                .Where(m =>
                    m.categoria == 48 &&
                    m.tira is TiraDatosDecod048)
                .Select(m => (TiraDatosDecod048)m.tira)
                .Where(d =>
                    double.IsFinite(d.TimeOfDay) &&
                    d.TimeOfDay > tiempoTWR)
                .OrderBy(d => d.TimeOfDay);

            bool perdidaRadar = false;
            bool perdidaEstela = false;

            foreach (TiraDatosDecod048 datos in detecciones)
            {
                double tiempo = datos.TimeOfDay;

                // Detener el estudio si el seguidor ha salido de TMA
                if (avion.planVuelo != null &&
                    tiemposSalidaP3.TryGetValue(
                        avion.planVuelo,
                        out double salidaSeguidor) &&
                    tiempo >= salidaSeguidor)
                {
                    break;
                }


                // No superar la salida del precedente
                if (tiemposSalidaP3.TryGetValue(
                    precedente.planVuelo,
                    out double salida))
                {
                    if (tiempo >= salida)
                        break;
                }

                if (datos.PositionCorrectedLatLonAlt == null ||
                    datos.PositionCorrectedLatLonAlt.Count < 2)
                    continue;

                double lat = datos.PositionCorrectedLatLonAlt[0];
                double lon = datos.PositionCorrectedLatLonAlt[1];

                if (!double.IsFinite(lat) || !double.IsFinite(lon))
                    continue;

                // Filtro geográfico P3
                if (lat < 40.9 || lat > 41.7 ||
                    lon < 1.5 || lon > 2.6)
                    continue;

                int stat = datos.CommACAScapability.STAT;

                if (stat != 0 && stat != 2)
                    continue;

                if (!double.IsFinite(datos.FL.FL) ||
                    datos.FL.V == 1)
                    continue;
                if (!double.IsFinite(ObtenerAltitudTrabajoP3(datos)))
                    continue;

                if (HaSalidoDeTMAP3(datos, avion.planVuelo))
                    break;

                // Posición del seguidor
                var posicion = ProyectarCoordenadasP3(lat, lon);

                // Posición del precedente en el mismo instante
                if (!ObtenerPosicionInterpoladaP3(
                    precedente,
                    tiempo,
                    out double xp,
                    out double yp))
                    continue;

                // Altitud del precedente en el mismo instante
                if (!ObtenerAltitudPresionInterpoladaP3(
                    precedente,
                    tiempo,
                    out double hp))
                    continue;

                double hs = ObtenerAltitudPresionSeparacionP3(datos);

                if (!double.IsFinite(hs))
                    continue;

                double diferenciaAltitud = Math.Abs(hs - hp);

                // Distancia horizontal
                double dx = posicion.x - xp;
                double dy = posicion.y - yp;

                double distancia =
                    Math.Sqrt(dx * dx + dy * dy) / 1852.0;

                if (double.IsFinite(distancia) &&
                    double.IsFinite(diferenciaAltitud))
                {
                    coberturaOperativa.Registrar(tiempo);
                }

                avion.muestrasAltitudTMA++;

                bool verticalInsuficiente =
                    diferenciaAltitud < 1000.0;

                // Pérdida operativa radar:
                // distancia horizontal < 3 NM y diferencia vertical < 1000 ft.
                if (distancia < 3.0 && verticalInsuficiente)
                {
                    // Las detecciones se recorren ordenadas por tiempo.
                    // Guardar únicamente la primera pérdida observada.
                    if (!perdidaRadar)
                    {
                        avion.tiempoPrimeraPerdidaRadarTMA =
                            tiempo;

                        avion.distanciaPrimeraPerdidaRadarTMA =
                            distancia;

                        avion.diferenciaAltitudPrimeraPerdidaRadarTMA =
                            diferenciaAltitud;
                    }

                    perdidaRadar = true;
                }

                // Pérdida operativa por estela:
                // mínimo horizontal aplicable y diferencia vertical < 1000 ft.
                if (double.IsFinite(avion.minimaEstelaTMA) &&
                    distancia < avion.minimaEstelaTMA &&
                    verticalInsuficiente)
                {
                    if (!perdidaEstela)
                    {
                        avion.tiempoPrimeraPerdidaEstelaTMA =
                            tiempo;

                        avion.distanciaPrimeraPerdidaEstelaTMA =
                            distancia;

                        avion.diferenciaAltitudPrimeraPerdidaEstelaTMA =
                            diferenciaAltitud;
                    }

                    perdidaEstela = true;
                }
            }

            // Guardar una sola pérdida por pareja en TMA
            if (avion.muestrasAltitudTMA > 0)
            {
                avion.perdidaRadarTMA = perdidaRadar;

                if (double.IsFinite(avion.minimaEstelaTMA))
                    avion.perdidaEstelaTMA = perdidaEstela;
            }
        }

        private async void exportarResultadosToolStripMenuItem_Click(
    object sender, EventArgs e)
        {
            ExportarResultadosCSV_P3(out string? carpeta);

            if (!string.IsNullOrWhiteSpace(carpeta))
                await GenerarEstudioEnMemoria(false, carpeta);
        }

        private void ExportarResultadosCSV_P3(out string? carpeta)
        {
            carpeta = null;
            if (avionesP3 == null || avionesP3.Count == 0)
            {
                MessageBox.Show(
                    "Primero debes cargar los planes de vuelo P3.");
                return;
            }

            using (SaveFileDialog guardar = new SaveFileDialog())
            {
                guardar.Title = "Exportar resultados del P3";
                guardar.Filter = "Archivo CSV (*.csv)|*.csv";
                guardar.DefaultExt = "csv";
                guardar.FileName = "Resultados_P3.csv";

                if (guardar.ShowDialog() != DialogResult.OK)
                    return;

                try
                {
                    List<Dictionary<string, string>> filas =
                        new List<Dictionary<string, string>>();

                    foreach (AvionSimulacion avion in avionesP3
                    .Where(a =>
                        a.planVuelo != null &&
                        (a.planVuelo.pistaDespegue == "24L" ||
                         a.planVuelo.pistaDespegue == "06R"))
                    .OrderBy(a => a.planVuelo.atot))
                    {
                        PlanVueloP3 seguidor = avion.planVuelo;

                        PlanVueloP3 precedente =
                            avion.avionPrecedente?.planVuelo;

                        // =====================================
                        // 1. TIEMPO TWR
                        // =====================================

                        double tiempoTWR = double.NaN;

                        if (BuscarCruce05P3(
                            avion,
                            out double tiempoPrimeraDeteccion,
                            out double xTWR,
                            out double yTWR))
                        {
                            tiempoTWR = tiempoPrimeraDeteccion;
                        }

                        // =====================================
                        // 2. TIEMPO Y DISTANCIA TMA
                        // =====================================

                        double tiempoTMA =
                            avion.tiempoSeparacionMinimaTMA;

                        double distanciaTMA =
                            avion.separacionMinimaTMA;

                        // =====================================
                        // 3. DIFERENCIA DE ALTITUD TMA
                        // =====================================

                        double diferenciaAltitudTMA = double.NaN;

                        if (avion.avionPrecedente != null &&
                            double.IsFinite(tiempoTMA))
                        {
                            bool altitudSeguidor =
                                ObtenerAltitudPresionInterpoladaP3(
                                    avion,
                                    tiempoTMA,
                                    out double hSeguidor);

                            bool altitudPrecedente =
                                ObtenerAltitudPresionInterpoladaP3(
                                    avion.avionPrecedente,
                                    tiempoTMA,
                                    out double hPrecedente);

                            if (altitudSeguidor && altitudPrecedente)
                            {
                                diferenciaAltitudTMA =
                                    Math.Abs(hSeguidor - hPrecedente);
                            }
                        }

                        // =====================================
                        // 4. INCUMPLIMIENTOS RADAR
                        // =====================================

                        bool? incumpleRadarTWR = null;
                        bool? incumpleRadarTMA = null;

                        if (double.IsFinite(avion.separacionTWR))
                        {
                            incumpleRadarTWR =
                                avion.separacionTWR < 3.0;
                        }

                        if (double.IsFinite(distanciaTMA))
                        {
                            incumpleRadarTMA =
                                distanciaTMA < 3.0;
                        }

                        // =====================================
                        // 5. TIEMPO ENTRE DESPEGUES
                        // =====================================

                        double tiempoEntreDespegues =
                            CalcularIntervaloPasos05P3(
                                avion,
                                out double tiempoPasoPrecedente05,
                                out double tiempoPasoSeguidor05);

                        // =====================================
                        // 6. RESULTADOS LoA
                        // =====================================

                        ResultadoLoAP3 loa = null;

                        resultadosLoAP3.TryGetValue(
                            seguidor, out loa);

                        bool? incumpleLoA = loa?.incumple;
                        bool? mismaAgrupacionSID = loa?.mismaSID;

                        double minimoLoA = loa != null
                            ? loa.minimaNM
                            : double.NaN;

                        var estadoSeparacion =
                            ClasificarSeparacionP3(avion);

                        // =====================================
                        // 7. CREAR FILA DEL CSV
                        // =====================================

                        Dictionary<string, string> fila =
                            new Dictionary<string, string>
                            {
                                ["Precedente"] =
                                ExportarResultadosP3.Texto(
                                    precedente?.indicativo),

                                ["Seguidor"] =
                                ExportarResultadosP3.Texto(
                                    seguidor.indicativo),

                                ["ATOT precedente"] =
                                ExportarResultadosP3.Hora(
                                    precedente?.atot ?? double.NaN),

                                ["ATOT seguidor"] =
                                ExportarResultadosP3.Hora(
                                    seguidor.atot),

                                ["ToD TWR"] =
                                ExportarResultadosP3.Hora(tiempoTWR),

                                ["Distancia TWR NM"] =
                                ExportarResultadosP3.Numero(
                                    avion.separacionTWR),

                                ["Diferencia altitud TWR ft"] =
                                ExportarResultadosP3.Numero(
                                    avion.diferenciaAltitudTWR, 0),

                                ["ToD minima TMA"] =
                                ExportarResultadosP3.Hora(tiempoTMA),

                                ["Distancia minima TMA NM"] =
                                ExportarResultadosP3.Numero(distanciaTMA),

                                ["Diferencia altitud minima TMA ft"] =
                                ExportarResultadosP3.Numero(
                                    diferenciaAltitudTMA, 0),

                                ["Inc Radar TWR"] =
                                    ExportarResultadosP3.Indicador(
                                        avion.incumplimientoRadarTWR),

                                ["Inc Radar TMA"] =
                                    ExportarResultadosP3.Indicador(
                                        avion.incumplimientoRadarTMA),

                                ["Perdida operativa Radar TWR"] =
                                    ExportarResultadosP3.Indicador(
                                        avion.perdidaRadarTWR),

                                ["Perdida operativa Radar TMA"] =
                                    ExportarResultadosP3.Indicador(
                                        avion.perdidaRadarTMA),

                                ["Tiempo entre pasos 0,5 NM s"] =
                                    ExportarResultadosP3.Numero(
                                        tiempoEntreDespegues, 3),

                                ["Tiempo minimo estela TWR s"] =
                                ExportarResultadosP3.Numero(
                                    avion.tiempoMinimoEstelaTWR, 1),

                                ["Min distancia estela TWR NM"] =
                                ExportarResultadosP3.Numero(
                                    avion.minimaEstelaTWR),

                                ["Inc Estela TWR distancia"] =
                                ExportarResultadosP3.Indicador(
                                    avion.incumplimientoEstelaTWR),

                                ["Inc Estela TWR tiempo"] =
                                ExportarResultadosP3.Indicador(
                                    avion.incumplimientoTiempoEstelaTWR),

                                ["Min distancia estela TMA NM"] =
                                ExportarResultadosP3.Numero(
                                    avion.minimaEstelaTMA),

                                ["Inc Estela TMA distancia"] =
                                ExportarResultadosP3.Indicador(
                                    avion.incumplimientoEstelaTMA),

                                ["Perdida operativa Estela TWR"] =
                                ExportarResultadosP3.Indicador(
                                    avion.perdidaEstelaTWR),

                                ["Perdida operativa Estela TMA"] =
                                ExportarResultadosP3.Indicador(
                                    avion.perdidaEstelaTMA),

                                ["Inc LoA"] =
                                ExportarResultadosP3.Indicador(
                                    incumpleLoA),

                                ["Min distancia LoA NM"] =
                                ExportarResultadosP3.Numero(minimoLoA),

                                ["Misma agrupacion SID"] =
                                ExportarResultadosP3.Indicador(
                                    mismaAgrupacionSID),

                                ["Estela precedente"] =
                                ExportarResultadosP3.Texto(
                                    precedente?.estela),

                                ["Estela seguidor"] =
                                ExportarResultadosP3.Texto(
                                    seguidor.estela),

                                ["Clasificacion LoA precedente"] =
                                ExportarResultadosP3.Texto(
                                    loa?.categoriaPrecedente),

                                ["Clasificacion LoA seguidor"] =
                                ExportarResultadosP3.Texto(
                                    loa?.categoriaSeguidor),

                                ["SID precedente"] =
                                ExportarResultadosP3.Texto(
                                    precedente?.sidDetectada),

                                ["SID seguidor"] =
                                ExportarResultadosP3.Texto(
                                    seguidor.sidDetectada),

                                ["Grupo SID precedente"] =
                                ExportarResultadosP3.Texto(
                                    precedente?.grupoSID),

                                ["Grupo SID seguidor"] =
                                ExportarResultadosP3.Texto(
                                    seguidor.grupoSID),

                                ["Modelo precedente"] =
                                ExportarResultadosP3.Texto(
                                    precedente?.tipoAeronave),

                                ["Modelo seguidor"] =
                                ExportarResultadosP3.Texto(
                                    seguidor.tipoAeronave),

                                ["Runway DEP"] =
                                ExportarResultadosP3.Texto(
                                    seguidor.pistaDespegue),

                                ["Estado TWR"] =
                                    estadoSeparacion.twr,

                                ["Estado TMA"] =
                                    estadoSeparacion.tma,

                                ["Estado separacion"] =
                                    estadoSeparacion.global
                            };


                        // Obtener la hora de salida de la TMA del precedente
                        double horaSalidaPrecedente = double.NaN;

                        if (precedente != null &&
                            tiemposSalidaP3.TryGetValue(
                                precedente, out double salidaP))
                        {
                            horaSalidaPrecedente = salidaP;
                        }

                        // Obtener la hora de salida de la TMA del seguidor
                        double horaSalidaSeguidor = double.NaN;

                        if (tiemposSalidaP3.TryGetValue(
                            seguidor, out double salidaS))
                        {
                            horaSalidaSeguidor = salidaS;
                        }

                        // Obtener el motivo de salida del precedente
                        string motivoSalidaPrecedente = "N/A";

                        if (precedente != null &&
                            motivosSalidaP3.TryGetValue(
                                precedente, out string motivoP))
                        {
                            motivoSalidaPrecedente = motivoP;
                        }

                        // Obtener el motivo de salida del seguidor
                        string motivoSalidaSeguidor = "N/A";

                        if (motivosSalidaP3.TryGetValue(
                            seguidor, out string motivoS))
                        {
                            motivoSalidaSeguidor = motivoS;
                        }

                        // Añadir las salidas de TMA al CSV
                        fila["Hora salida TMA precedente"] =
                            ExportarResultadosP3.Hora(horaSalidaPrecedente);

                        fila["Motivo salida TMA precedente"] =
                            ExportarResultadosP3.Texto(motivoSalidaPrecedente);

                        fila["Hora salida TMA seguidor"] =
                            ExportarResultadosP3.Hora(horaSalidaSeguidor);

                        fila["Motivo salida TMA seguidor"] =
                            ExportarResultadosP3.Texto(motivoSalidaSeguidor);

                        fila["Hora paso 0,5 NM precedente"] =
                            ExportarResultadosP3.Hora(
                                tiempoPasoPrecedente05);

                        fila["Hora paso 0,5 NM seguidor"] =
                            ExportarResultadosP3.Hora(
                                tiempoPasoSeguidor05);


                        // Incumplimiento de estela:
                        // (distancia horizontal AND distancia vertical)
                        // OR tiempo insuficiente.

                        fila["Inc Estela TWR total"] =
                            ExportarResultadosP3.Indicador(
                                avion.incumplimientoTotalEstelaTWR);
                        // ==========================================
                        // RECUENTO DE INCUMPLIMIENTOS POR PAREJA
                        // ==========================================

                        int numeroIncumplimientos = 0;

                        if (avion.incumplimientoRadarTWR == true)
                            numeroIncumplimientos++;

                        if (avion.incumplimientoRadarTMA == true)
                            numeroIncumplimientos++;

                        if (avion.incumplimientoTotalEstelaTWR == true)
                            numeroIncumplimientos++;

                        if (avion.incumplimientoEstelaTMA == true)
                            numeroIncumplimientos++;

                        if (loa?.incumple == true)
                            numeroIncumplimientos++;

                        // ==========================================
                        // RECUENTO DE PÉRDIDAS OPERATIVAS
                        // ==========================================

                        int numeroPerdidas = 0;

                        if (avion.perdidaRadarTWR == true)
                            numeroPerdidas++;

                        if (avion.perdidaRadarTMA == true)
                            numeroPerdidas++;

                        if (avion.perdidaEstelaTWR == true)
                            numeroPerdidas++;

                        if (avion.perdidaEstelaTMA == true)
                            numeroPerdidas++;

                        // Exportar recuentos observados.

                        bool hayPareja =
                            avion.avionPrecedente?.planVuelo != null;

                        bool fueraTMA =
                            avion.motivoSeparacionP3 ==
                            "PRECEDENTE FUERA DE TMA";

                        bool hayDatosIncumplimiento =
                            avion.incumplimientoRadarTWR.HasValue ||
                            avion.incumplimientoRadarTMA.HasValue ||
                            avion.incumplimientoTotalEstelaTWR.HasValue ||
                            avion.incumplimientoEstelaTMA.HasValue ||
                            loa?.incumple != null;

                        bool hayDatosOperativos =
                            avion.perdidaRadarTWR.HasValue ||
                            avion.perdidaRadarTMA.HasValue ||
                            avion.perdidaEstelaTWR.HasValue ||
                            avion.perdidaEstelaTMA.HasValue;

                        fila["Numero incumplimientos"] =
                            hayPareja && (hayDatosIncumplimiento || fueraTMA)
                                ? numeroIncumplimientos.ToString()
                                : "N/A";

                        fila["Numero perdidas operativas"] =
                            hayPareja && (hayDatosOperativos ||
                                          (fueraTMA &&
                                           avion.incumplimientoTiempoEstelaTWR != true))
                                ? numeroPerdidas.ToString()
                                : "N/A";

                        AgregarCoberturaSeparacionesCSV_P3(
                            fila, avion);

                        fila["Hora primera perdida operativa Radar TMA"] =
                            ExportarResultadosP3.Hora(
                                avion.tiempoPrimeraPerdidaRadarTMA);

                        fila["Distancia primera perdida operativa Radar TMA NM"] =
                            ExportarResultadosP3.Numero(
                                avion.distanciaPrimeraPerdidaRadarTMA,
                                6);

                        fila["Diferencia altitud primera perdida operativa Radar TMA ft"] =
                            ExportarResultadosP3.Numero(
                                avion.diferenciaAltitudPrimeraPerdidaRadarTMA,
                                6);

                        fila["Hora primera perdida operativa Estela TMA"] =
                            ExportarResultadosP3.Hora(
                                avion.tiempoPrimeraPerdidaEstelaTMA);

                        fila["Distancia primera perdida operativa Estela TMA NM"] =
                            ExportarResultadosP3.Numero(
                                avion.distanciaPrimeraPerdidaEstelaTMA,
                                6);

                        fila["Diferencia altitud primera perdida operativa Estela TMA ft"] =
                            ExportarResultadosP3.Numero(
                                avion.diferenciaAltitudPrimeraPerdidaEstelaTMA,
                                6);

                        fila["Referencia diferencias verticales"] =
                            "ALTITUD DE PRESION: 1013,25 hPa";

                        filas.Add(fila);
                    }

                    // =====================================
                    // 8. ESCRIBIR EL ARCHIVO
                    // =====================================

                    ExportarResultadosP3.Exportar(
                        guardar.FileName, filas);
                    carpeta = System.IO.Path.GetDirectoryName(
                        guardar.FileName);

                    MessageBox.Show(
                        "Resultados P3 exportados correctamente.\n\n" +
                        "Parejas exportadas: " + filas.Count +
                        "\nArchivo: " + guardar.FileName,
                        "Exportación P3",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Error al exportar el CSV:\n" + ex.Message,
                        "Exportación P3",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }
        private void analisisNADPToolStripMenuItem_Click(
            object sender, EventArgs e)
        {
            ControladorNADP.AnalizarYExportar(
                this,
                avionesP3,
                ListaMensajes.Count > 0,
                ObtenerTrayectoriaP3);
        }

        private async void virajes24LToolStripMenuItem_Click(
    object sender, EventArgs e)
        {
            ControladorVirajes24L.AnalizarYExportar(
                this,
                avionesP3,
                ListaMensajes.Count > 0,
                MostrarEstudioVirajes24L,
                out string? carpeta);

            if (!string.IsNullOrWhiteSpace(carpeta))
                await GenerarEstudioEnMemoria(true, carpeta);
        }

        private GMapOverlay? capaEstudioVirajes24L;

        private void LimpiarEstudioVirajes24L()
        {
            if (capaEstudioVirajes24L == null)
                return;

            // Liberar los recursos gráficos de las rutas anteriores.
            foreach (var ruta in capaEstudioVirajes24L.Routes)
            {
                ruta.Stroke?.Dispose();
            }

            foreach (var marcador in capaEstudioVirajes24L.Markers)
            {
                marcador.Dispose();
            }

            capaEstudioVirajes24L.Routes.Clear();
            capaEstudioVirajes24L.Markers.Clear();

            gMapControl1.Refresh();
        }

        private void MostrarEstudioVirajes24L(
            List<ResultadoViraje24L> resultados)
        {
            if (capaEstudioVirajes24L == null)
            {
                capaEstudioVirajes24L =
                    new GMapOverlay("estudioVirajes24L");

                gMapControl1.Overlays.Add(
                    capaEstudioVirajes24L);
            }

            LimpiarEstudioVirajes24L();

            capaEstudioVirajes24L.IsVisibile = true;

            var puntosEncuadre = new List<PointLatLng>();

            foreach (var resultado in resultados)
            {
                Color color;
                GMarkerGoogleType tipoMarcador;

                if (resultado.cruzaRadial234 == true)
                {
                    color = Color.FromArgb(190, Color.Red);
                    tipoMarcador = GMarkerGoogleType.red_small;
                }
                else if (resultado.cruzaRadial234 == false)
                {
                    color = Color.FromArgb(170, Color.ForestGreen);
                    tipoMarcador = GMarkerGoogleType.green_small;
                }
                else
                {
                    color = Color.FromArgb(200, Color.DarkOrange);
                    tipoMarcador = GMarkerGoogleType.yellow_small;
                }

                var trayectoria = resultado.trayectoriaRadial234;

                var segmento = new List<PointLatLng>();
                double tiempoAnterior = double.NaN;
                int numeroSegmento = 0;

                void GuardarSegmento()
                {
                    if (segmento.Count >= 2)
                    {
                        var ruta = new GMapRoute(
                            segmento.ToList(),
                            resultado.plan.indicativo +
                            "_" + resultado.plan.atot +
                            "_" + numeroSegmento++)
                        {
                            Stroke = new Pen(color, 2.0f)
                        };

                        capaEstudioVirajes24L.Routes.Add(ruta);
                    }

                    segmento.Clear();
                }

                foreach (var punto in trayectoria)
                {
                    // No dibujar una unión que atraviese
                    // un hueco temporal excesivo.
                    if (double.IsFinite(tiempoAnterior) &&
                        punto.tiempo - tiempoAnterior >
                            AnalizadorVirajes24L.huecoMaximoRadial234)
                    {
                        GuardarSegmento();
                    }

                    var posicion = new PointLatLng(
                        punto.latitud,
                        punto.longitud);

                    segmento.Add(posicion);
                    puntosEncuadre.Add(posicion);

                    tiempoAnterior = punto.tiempo;
                }

                GuardarSegmento();

                // ==========================================
                // MARCAR EL INICIO DEL VIRAJE
                // ==========================================

                if (resultado.giroDetectado &&
                    double.IsFinite(resultado.latitud) &&
                    double.IsFinite(resultado.longitud))
                {
                    var posicionGiro = new PointLatLng(
                        resultado.latitud,
                        resultado.longitud);

                    puntosEncuadre.Add(posicionGiro);

                    var marcador = new GMarkerGoogle(
                        posicionGiro,
                        tipoMarcador)
                    {
                        ToolTipText =
                            resultado.plan.indicativo +

                            "\nInicio del viraje" +

                            "\nHora: " +
                            TimeSpan.FromSeconds(
                                resultado.tiempoInicioEstimado)
                                .ToString(@"hh\:mm\:ss\.fff") +

                            "\nMétodo: " +
                            resultado.metodo +

                            "\nAltitud QNH: " +
                            (double.IsFinite(resultado.altitudEstimada)
                                ? resultado.altitudEstimada
                                    .ToString("F1") + " ft"
                                : "N/A") +

                            "\nHDG: " +
                            (double.IsFinite(resultado.hdgInicio)
                                ? resultado.hdgInicio
                                    .ToString("F2") + "°"
                                : "N/A")+

                            "\nRA: " +
                            (double.IsFinite(resultado.raInicio)
                                ? resultado.raInicio
                                    .ToString("F2") + "°"
                                : "N/A") +

                            "\n" + resultado.estadoRadial234,

                        ToolTipMode =
                            MarkerTooltipMode.OnMouseOver
                    };

                    capaEstudioVirajes24L.Markers.Add(
                        marcador);
                }

                // Marcar también el punto del cruce detectado.
                if (resultado.cruzaRadial234 == true &&
                    double.IsFinite(resultado.latitudCruceRadial234) &&
                    double.IsFinite(resultado.longitudCruceRadial234))
                {
                    var marcadorCruce = new GMarkerGoogle(
                        new PointLatLng(
                            resultado.latitudCruceRadial234,
                            resultado.longitudCruceRadial234),
                        GMarkerGoogleType.red)
                    {
                        ToolTipText =
                            resultado.plan.indicativo +
                            "\nCruce estimado del radial 234" +
                            "\nHora: " +
                            TimeSpan.FromSeconds(
                                resultado.tiempoCruceRadial234)
                                .ToString(@"hh\:mm\:ss") +
                            "\nIntervalo: " +
                            resultado.intervaloCruceRadial234
                                .ToString("0.000") + " s",

                        ToolTipMode = MarkerTooltipMode.OnMouseOver
                    };

                    capaEstudioVirajes24L.Markers.Add(
                        marcadorCruce);
                }
            }

            // Longitud de dibujo suficiente para cubrir las trayectorias.
            // No limita la distancia a la que se comprueba el cruce.
            double longitudRadial = 20000.0;

            var inicioRadial =
                AnalizadorVirajes24L.ObtenerLineaRadial234(1000.0)[0];

            foreach (var resultado in resultados)
            {
                foreach (var punto in resultado.trayectoriaRadial234)
                {
                    // Estimación conservadora para el encuadre del dibujo.
                    // Se usa únicamente para elegir cuánto radial dibujar.
                    double dLat =
                        (punto.latitud - inicioRadial.latitud) *
                        111320.0;

                    double dLon =
                        (punto.longitud - inicioRadial.longitud) *
                        111320.0 *
                        Math.Cos(inicioRadial.latitud * Math.PI / 180.0);

                    longitudRadial = Math.Max(
                        longitudRadial,
                        Math.Sqrt(dLat * dLat + dLon * dLon) + 1000.0);
                }
            }

            var lineaRadial =
                AnalizadorVirajes24L.ObtenerLineaRadial234(
                    longitudRadial);

            var puntosRadial = lineaRadial
                .Select(p => new PointLatLng(
                    p.latitud,
                    p.longitud))
                .ToList();

            var rutaRadial = new GMapRoute(
                puntosRadial,
                "Radial 234 BCN")
            {
                Stroke = new Pen(Color.Black, 3.0f)
                {
                    DashStyle = DashStyle.Dash
                }
            };

            capaEstudioVirajes24L.Routes.Add(rutaRadial);

            var marcadorVOR = new GMarkerGoogle(
                puntosRadial[0],
                GMarkerGoogleType.blue)
            {
                ToolTipText =
                    "BCN: origen de la recta equivalente al radial 234",

                ToolTipMode = MarkerTooltipMode.OnMouseOver
            };

            capaEstudioVirajes24L.Markers.Add(marcadorVOR);

            puntosEncuadre.AddRange(puntosRadial);

            if (puntosEncuadre.Count > 0)
            {
                double latitudMinima =
                    puntosEncuadre.Min(p => p.Lat);

                double latitudMaxima =
                    puntosEncuadre.Max(p => p.Lat);

                double longitudMinima =
                    puntosEncuadre.Min(p => p.Lng);

                double longitudMaxima =
                    puntosEncuadre.Max(p => p.Lng);

                const double margen = 0.005;

                var encuadre = RectLatLng.FromLTRB(
                    longitudMinima - margen,
                    latitudMaxima + margen,
                    longitudMaxima + margen,
                    latitudMinima - margen);

                gMapControl1.SetZoomToFitRect(encuadre);
            }

            gMapControl1.Refresh();
        }

        private GMapOverlay? capaZonasTHR;

        private void MostrarPoligonosTHR(List<ZonaTHR> zonas)
        {
            if (capaZonasTHR == null)
            {
                capaZonasTHR = new GMapOverlay("zonasTHR");
                gMapControl1.Overlays.Add(capaZonasTHR);
            }

            foreach (var poligono in capaZonasTHR.Polygons)
            {
                poligono.Stroke?.Dispose();
                poligono.Fill?.Dispose();
            }

            foreach (var marcador in capaZonasTHR.Markers)
            {
                marcador.Dispose();
            }

            capaZonasTHR.Polygons.Clear();
            capaZonasTHR.Markers.Clear();

            capaZonasTHR.IsVisibile = true;
            gMapControl1.PolygonsEnabled = true;

            var puntosEncuadre = new List<PointLatLng>();

            foreach (var zona in zonas)
            {
                bool es24L = zona.pistaDespegue == "24L";

                Color color = es24L
                    ? Color.DodgerBlue
                    : Color.DarkOrange;

                var puntos = zona.vertices
                    .Select(v => new PointLatLng(
                        v.latitud,
                        v.longitud))
                    .ToList();

                var poligono = new GMapPolygon(
                    puntos,
                    "Filtro THR DEP " + zona.pistaDespegue)
                {
                    Stroke = new Pen(color, 2.0f),
                    Fill = new SolidBrush(
                        Color.FromArgb(45, color))
                };

                capaZonasTHR.Polygons.Add(poligono);
                puntosEncuadre.AddRange(puntos);

                var marcadorCentro = new GMarkerGoogle(
                    new PointLatLng(
                        zona.centroLatitud,
                        zona.centroLongitud),
                    es24L
                        ? GMarkerGoogleType.blue
                        : GMarkerGoogleType.orange)
                {
                    ToolTipText =
                        "Despegues por " + zona.pistaDespegue +
                        "\nZona: THR " + zona.umbralSobrevolado +
                        "\nFiltro inicial: " +
                        zona.longitudMetros.ToString("0") + " x " +
                        zona.anchuraMetros.ToString("0") + " m",

                    ToolTipMode = MarkerTooltipMode.OnMouseOver
                };

                capaZonasTHR.Markers.Add(marcadorCentro);

                for (int i = 0; i < puntos.Count; i++)
                {
                    var marcadorVertice = new GMarkerGoogle(
                        puntos[i],
                        es24L
                            ? GMarkerGoogleType.blue_small
                            : GMarkerGoogleType.yellow_small)
                    {
                        ToolTipText =
                            "DEP " + zona.pistaDespegue +
                            "\nVertice " + (i + 1) +
                            "\nLatitud: " +
                            zona.vertices[i].latitud.ToString("F8") +
                            "\nLongitud: " +
                            zona.vertices[i].longitud.ToString("F8"),

                        ToolTipMode = MarkerTooltipMode.OnMouseOver
                    };

                    capaZonasTHR.Markers.Add(marcadorVertice);
                }
            }

            if (puntosEncuadre.Count > 0)
            {
                const double margen = 0.002;

                var encuadre = RectLatLng.FromLTRB(
                    puntosEncuadre.Min(p => p.Lng) - margen,
                    puntosEncuadre.Max(p => p.Lat) + margen,
                    puntosEncuadre.Max(p => p.Lng) + margen,
                    puntosEncuadre.Min(p => p.Lat) - margen);

                gMapControl1.SetZoomToFitRect(encuadre);
            }

            gMapControl1.Refresh();
        }

        private void estToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ControladorTHR.AnalizarYExportar(
                this,
                avionesP3,
                ListaMensajes.Count > 0,
                MostrarPoligonosTHR);
        }

        private void inputsGeneralesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            EstadisticasP3.MostrarInputsGenerales(this);
        }

        private void departuresConsecutivosToolStripMenuItem_Click(object sender, EventArgs e)
        {
            EstadisticasP3.MostrarDeparturesConsecutivos(
        this,
        avionesP3,
        avion =>
        {
            if (BuscarCruce05P3(
                avion,
                out double tiempo,
                out double x,
                out double y))
            {
                return tiempo;
            }

            return double.NaN;
        });
        }

        private void nADPToolStripMenuItem_Click(object sender, EventArgs e)
        {
            EstadisticasP3.MostrarEstadisticasNADP(
        this,
        avionesP3,
        ObtenerTrayectoriaP3);
        }

        private void tHRToolStripMenuItem_Click(object sender, EventArgs e)
        {
            EstadisticasP3.MostrarEstadisticasTHR(
        this,
        avionesP3,
        MostrarPoligonosTHR);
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
                        a.mensajesRadarP3 != null &&
                        a.mensajesRadarP3.Count > 0 &&
                        string.Equals(
                            a.planVuelo.pistaDespegue?.Trim(),
                            "24L",
                            StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(
                        ventana,
                        "Primero carga los datos radar y " +
                        "los planes de vuelo de la 24L.",
                        "Estadísticas virajes 24L",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                // Reutilizar el mismo análisis que genera el CSV.
                List<ResultadoViraje24L> resultados =
                    AnalizadorVirajes24L.Analizar(aviones);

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
                        "Hay vuelos duplicados en el estudio de virajes. " +
                        "Revisa las asignaciones.");
                }

                var texto = new StringBuilder();

                texto.AppendLine("VIRAJES 24L");
                texto.AppendLine();

                texto.AppendLine(
                    "Vuelos incluidos en el estudio: " +
                    resultados.Count);

                texto.AppendLine(
                    "Giros detectados: " +
                    resultados.Count(r => r.giroDetectado));

                texto.AppendLine(
                    "Sin datos: " +
                    resultados.Count(r => !r.giroDetectado));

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
                        "VLG2472: NO ENCONTRADO EN EL ESTUDIO.");
                }

                foreach (ResultadoViraje24L resultado in encontrados)
                {
                    texto.AppendLine(
                        "VLG2472 | ATOT: " +
                        HoraEstadisticasVirajes(
                            resultado.plan.atot));

                    double hdgInicio =
                        CalcularHDGInicioEstadisticas(resultado);

                    texto.AppendLine(
                        "HDG en inicio estimado del viraje: " +
                        NumeroEstadisticasVirajes(hdgInicio) +
                        "°");

                    texto.AppendLine(
                        "Hora inicio estimado: " +
                        HoraEstadisticasVirajes(
                            resultado.tiempoInicioEstimado));

                    texto.AppendLine();

                    texto.AppendLine(
                        "HDG anterior: " +
                        NumeroEstadisticasVirajes(
                            resultado.hdgAnterior) +
                        "° | " +
                        HoraEstadisticasVirajes(
                            resultado.tiempoAnterior));

                    texto.AppendLine(
                        "HDG de detección: " +
                        NumeroEstadisticasVirajes(
                            resultado.hdgDeteccion) +
                        "° | " +
                        HoraEstadisticasVirajes(
                            resultado.tiempoDeteccion));

                    texto.AppendLine(
                        "Método del detector: " +
                        resultado.metodo);

                    texto.AppendLine(
                        "Estado: " + resultado.estado);

                    texto.AppendLine(
                        "Observaciones: " +
                        resultado.casosParticulares);

                    texto.AppendLine();
                }

                texto.AppendLine(
                    "El HDG de inicio es interpolado entre " +
                    "las muestras anterior y de detección.");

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
                    "No se han podido obtener las estadísticas " +
                    "de virajes:\n" + ex.Message,
                    "Estadísticas virajes 24L",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static double CalcularHDGInicioEstadisticas(
    ResultadoViraje24L resultado)
        {
            return resultado.hdgDeteccion;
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

        private void virajesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            EstadisticasP3.MostrarEstadisticasVirajes24L(
        this,
        avionesP3);
        }

        private void csvSidsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ComprobacionesP3.ExportarComprobacionSID(
        this,
        planesVueloP3);
        }

        private void thrToolStripMenuItem1_Click(object sender, EventArgs e)
        {
            ComprobacionesP3.ExportarDiagnosticoTHR(
        this,
        avionesP3);
        }

        private void incumplimientoSeparacionToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ComprobacionesP3.MostrarIncumplimientosP3(
                this,
                avionesP3,
                resultadosLoAP3);
        }
        private (string twr, string tma, string global)
    ClasificarSeparacionP3(AvionSimulacion avion)
        {
            const string cumple = "CUMPLE";
            const string noCumple = "NO CUMPLE";
            const string sinDatos = "SIN DATOS";

            if (avion?.planVuelo == null ||
                avion.avionPrecedente?.planVuelo == null)
            {
                return (sinDatos, sinDatos, sinDatos);
            }

            bool precedenteFueraTMA =
                avion.motivoSeparacionP3 ==
                "PRECEDENTE FUERA DE TMA";

            resultadosLoAP3.TryGetValue(
                avion.planVuelo,
                out var loa);

            bool estelaNoAplica =
                avion.estadoEstelaP3 == "NO APLICA";

            bool estelaEvaluada =
                avion.estadoEstelaP3 == "EVALUADA";

            bool estelaConocida =
                estelaNoAplica || estelaEvaluada;

            bool aplicaEstelaTWR =
                double.IsFinite(avion.minimaEstelaTWR) ||
                double.IsFinite(avion.tiempoMinimoEstelaTWR);

            bool aplicaEstelaTMA =
                double.IsFinite(avion.minimaEstelaTMA);

            bool aplicaTiempo =
                double.IsFinite(avion.tiempoMinimoEstelaTWR);

            string estadoTWR;
            string estadoTMA;

            // ======================================
            // 1. INCUMPLIMIENTOS TWR
            // ======================================

            if (avion.incumplimientoRadarTWR == true ||
                avion.incumplimientoTotalEstelaTWR == true ||
                loa?.incumple == true)
            {
                estadoTWR = noCumple;
            }
            else if (!estelaConocida)
            {
                estadoTWR = sinDatos;
            }
            else if (aplicaTiempo &&
                     !avion.incumplimientoTiempoEstelaTWR
                         .HasValue)
            {
                estadoTWR = sinDatos;
            }
            else if (precedenteFueraTMA)
            {
                estadoTWR = cumple;
            }
            else if (!avion.incumplimientoRadarTWR.HasValue ||
                     loa?.incumple == null ||
                     (aplicaEstelaTWR &&
                      !avion.incumplimientoTotalEstelaTWR
                          .HasValue))
            {
                estadoTWR = sinDatos;
            }
            else
            {
                estadoTWR = cumple;
            }

            // ======================================
            // 2. INCUMPLIMIENTOS TMA
            // ======================================

            if (avion.incumplimientoRadarTMA == true ||
                avion.incumplimientoEstelaTMA == true)
            {
                estadoTMA = noCumple;
            }
            else if (precedenteFueraTMA)
            {
                estadoTMA = cumple;
            }
            else if (!avion.incumplimientoRadarTMA.HasValue ||
                     !estelaConocida ||
                     (aplicaEstelaTMA &&
                      !avion.incumplimientoEstelaTMA.HasValue))
            {
                estadoTMA = sinDatos;
            }
            else
            {
                estadoTMA = cumple;
            }

            // ======================================
            // 3. RESULTADO GLOBAL
            // ======================================

            string estadoGlobal;

            if (estadoTWR == noCumple ||
                estadoTMA == noCumple)
            {
                estadoGlobal = noCumple;
            }
            else if (estadoTWR == sinDatos ||
                     estadoTMA == sinDatos)
            {
                estadoGlobal = sinDatos;
            }
            else
            {
                estadoGlobal = cumple;
            }

            return (estadoTWR, estadoTMA, estadoGlobal);
        }
        private void LiberarColeccionesP3()
        {
            mensajesVisiblesP3.Clear();
            mensajesVisiblesP3.TrimExcess();

            avionesP3.Clear();
            avionesP3.TrimExcess();

            resultadosLoAP3.Clear();
            resultadosLoAP3.TrimExcess();

            tiemposSalidaP3.Clear();
            tiemposSalidaP3.TrimExcess();

            motivosSalidaP3.Clear();
            motivosSalidaP3.TrimExcess();

            intervalosP3.Clear();
            intervalosP3.TrimExcess();

            deteccionesNoAsociadasP3.Clear();
            deteccionesNoAsociadasP3.TrimExcess();

            coberturaHorizontalTMAP3.Clear();
            coberturaOperativaTMAP3.Clear();

            LimpiarCachesCargaP3();

            LimpiarEstudioVirajes24L();
        }

        private GraficasSeparaciones.Pareja PrepararParejaGraficas(
    AvionSimulacion a)
        {
            resultadosLoAP3.TryGetValue(a.planVuelo, out var loa);
            // Misma comparación simultánea que en la exportación de separaciones.
            double t = a.tiempoSeparacionMinimaTMA;
            double vertical = double.NaN;
            if (double.IsFinite(t) &&
                ObtenerAltitudPresionInterpoladaP3(a, t, out double hs) &&
                ObtenerAltitudPresionInterpoladaP3(a.avionPrecedente, t, out double hp))
                vertical = Math.Abs(hs - hp);

            // Se calcula para todas las parejas, incluso cuando no se exige tiempo de estela.
            double intervalo = CalcularIntervaloPasos05P3(a, out _, out _);
            return new GraficasSeparaciones.Pareja(
                a.planVuelo.pistaDespegue, a.separacionTWR, a.separacionMinimaTMA,
                a.diferenciaAltitudTWR, vertical, intervalo, a.tiempoMinimoEstelaTWR,
                loa?.minimaNM ?? double.NaN, a.minimaEstelaTWR, a.minimaEstelaTMA,
                loa?.mismaSID, a.incumplimientoTiempoEstelaTWR, a.incumplimientoEstelaTWR,
                new bool?[] { a.incumplimientoRadarTWR, a.incumplimientoRadarTMA,
                a.incumplimientoTotalEstelaTWR, a.incumplimientoEstelaTMA, loa?.incumple },
                new bool?[] { a.perdidaRadarTWR, a.perdidaRadarTMA, a.perdidaEstelaTWR, a.perdidaEstelaTMA },
                ClasificarSeparacionP3(a));
        }

        private async Task GenerarEstudioEnMemoria(
    bool virajes,
    string destino)
        {
            if (generandoGraficasEstudios)
                return;

            if (string.IsNullOrWhiteSpace(destino))
                return;

            string titulo = virajes
                ? "Estadísticas de virajes 24L"
                : "Estadísticas de separaciones";

            generandoGraficasEstudios = true;

            try
            {
                var vuelos = avionesP3
                    .Where(a =>
                        a?.planVuelo?.pistaDespegue is "24L" or "06R")
                    .ToArray();

                if (!vuelos.Any(a =>
                    a.mensajesRadarP3?.Count > 0 &&
                    (!virajes || a.planVuelo.pistaDespegue == "24L")))
                {
                    MessageBox.Show(
                        this,
                        "Primero carga los datos radar y los planes de vuelo.",
                        titulo,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                if (!virajes && !vuelos.Any(a =>
                    a.avionPrecedente?.planVuelo != null))
                {
                    MessageBox.Show(
                        this,
                        "No hay parejas de despegues consecutivos disponibles.",
                        titulo);

                    return;
                }

                UseWaitCursor = true;

                string resumen;

                if (virajes)
                {
                    var resultados =
                        AnalizadorVirajes24L.Analizar(vuelos);

                    resumen = await Task.Run(() =>
                        GraficasVirajes.Generar(
                            resultados,
                            destino));
                }
                else
                {
                    var parejas = vuelos
                        .Where(a =>
                            a.avionPrecedente?.planVuelo != null)
                        .Select(PrepararParejaGraficas)
                        .ToArray();

                    int total = vuelos.Length;

                    resumen = await Task.Run(() =>
                        GraficasSeparaciones.Generar(
                            parejas,
                            total,
                            destino));
                }

                if (!IsDisposed)
                {
                    MessageBox.Show(
                        this,
                        resumen,
                        titulo,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    MessageBox.Show(
                        this,
                        ex.Message,
                        titulo,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
            finally
            {
                generandoGraficasEstudios = false;

                if (!IsDisposed)
                    UseWaitCursor = false;
            }
        }
    }
}

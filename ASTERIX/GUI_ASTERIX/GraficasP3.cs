using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

namespace GUI_ASTERIX
{
    internal static class GraficasP3
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-ES");
        private static readonly Color Azul = Color.FromArgb(37, 78, 112);
        private static readonly Color Verde = Color.FromArgb(45, 156, 149);
        private static readonly Color Rojo = Color.FromArgb(168, 49, 65);
        private static readonly Color Gris = Color.FromArgb(130, 143, 154);
        private static readonly Color Tinta = Color.FromArgb(29, 42, 55);

        private static readonly (string Nombre, string Columna)[] Incumplimientos =
        {
            ("Radar TWR", "Inc Radar TWR"),
            ("Radar TMA", "Inc Radar TMA"),
            ("Estela TWR - distancia", "Inc Estela TWR distancia"),
            ("Estela TWR - tiempo", "Inc Estela TWR tiempo"),
            ("Estela TWR - total", "Inc Estela TWR total"),
            ("Estela TMA - distancia", "Inc Estela TMA distancia"),
            ("LoA TWR", "Inc LoA")
        };

        private static readonly (string Nombre, string Columna)[] Perdidas =
        {
            ("Radar TWR", "Perdida operativa Radar TWR"),
            ("Radar TMA", "Perdida operativa Radar TMA"),
            ("Estela TWR", "Perdida operativa Estela TWR"),
            ("Estela TMA", "Perdida operativa Estela TMA")
        };

        // Esta función se llama desde el menú P3, y pide los dos CSV exportados.
        public static void Generar(IWin32Window ventana)
        {
            string rutaSeparaciones = ElegirCSV(ventana, "Selecciona Resultados_P3.csv");
            if (rutaSeparaciones == "") return;

            string rutaVirajes = ElegirCSV(ventana, "Selecciona Virajes_24L.csv");
            if (rutaVirajes == "") return;

            using var carpeta = new FolderBrowserDialog
            {
                Description = "Selecciona la carpeta donde guardar las gráficas"
            };
            if (carpeta.ShowDialog(ventana) != DialogResult.OK) return;

            try
            {
                CrearGraficas(rutaSeparaciones, rutaVirajes, carpeta.SelectedPath);
                MessageBox.Show(ventana, "¡Se han generado las seis gráficas y los CSV de estadísticas!\n\n"
                    + carpeta.SelectedPath, "Gráficas P3", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ventana, ex.Message, "Error al generar gráficas",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string ElegirCSV(IWin32Window ventana, string titulo)
        {
            using var dialogo = new OpenFileDialog
            {
                Title = titulo,
                Filter = "Archivos CSV (*.csv)|*.csv",
                Multiselect = false
            };
            return dialogo.ShowDialog(ventana) == DialogResult.OK ? dialogo.FileName : "";
        }

        // Lector CSV: respeta las comillas y el separador ; del exportador P3.
        private static List<Dictionary<string, string>> LeerCSV(string ruta)
        {
            var filas = new List<Dictionary<string, string>>();
            using var lector = new TextFieldParser(ruta, Encoding.UTF8);
            lector.SetDelimiters(";");
            lector.HasFieldsEnclosedInQuotes = true;
            string[] cabeceras = lector.ReadFields() ?? throw new Exception("CSV vacío: " + ruta);
            while (!lector.EndOfData)
            {
                string[]? campos = lector.ReadFields();
                if (campos == null) continue;
                if (campos.Length != cabeceras.Length)
                    throw new Exception("Una fila del CSV no tiene el número de columnas esperado.");
                var fila = new Dictionary<string, string>();
                for (int i = 0; i < cabeceras.Length; i++)
                    fila.Add(cabeceras[i].Trim(), campos[i].Trim());
                filas.Add(fila);
            }
            return filas;
        }

        private static double Numero(string valor)
        {
            if (double.TryParse(valor, NumberStyles.Float, Cultura, out double n) ||
                double.TryParse(valor, NumberStyles.Float, CultureInfo.InvariantCulture, out n))
                return double.IsFinite(n) ? n : double.NaN;
            return double.NaN;
        }

        private static double[] Valores(List<Dictionary<string, string>> filas, string columna)
        {
            return filas.Select(f => Numero(f[columna])).Where(double.IsFinite).ToArray();
        }

        private static string F(double valor, int decimales = 2)
        {
            return double.IsFinite(valor) ? valor.ToString("F" + decimales, Cultura) : "N/A";
        }

        private static (int Si, int No, int NA) Contar(List<Dictionary<string, string>> filas, string columna)
        {
            int si = 0, no = 0;
            foreach (var fila in filas)
            {
                if (fila[columna].Equals("True", StringComparison.OrdinalIgnoreCase)) si++;
                else if (fila[columna].Equals("False", StringComparison.OrdinalIgnoreCase)) no++;
            }
            return (si, no, filas.Count - si - no);
        }

        private static double Porcentaje((int Si, int No, int NA) c)
        {
            return c.Si + c.No == 0 ? double.NaN : 100.0 * c.Si / (c.Si + c.No);
        }

        private static void CrearGraficas(string rutaSep, string rutaVir, string carpeta)
        {
            Directory.CreateDirectory(carpeta);
            var sep = LeerCSV(rutaSep).Where(f => f["Runway DEP"] == "24L" || f["Runway DEP"] == "06R").ToList();
            var vir = LeerCSV(rutaVir).Where(f => f["Pista"] == "24L").ToList();

            // Las primeras salidas de cada pista no tienen precedente.
            var parejas = sep.Where(f => !string.IsNullOrWhiteSpace(f["Precedente"]) &&
                !f["Precedente"].Equals("N/A", StringComparison.OrdinalIgnoreCase)).ToList();

            if (parejas.GroupBy(f => (f["Seguidor"], f["ATOT seguidor"], f["Runway DEP"])).Any(g => g.Count() > 1)
                || vir.GroupBy(f => (f["Callsign"], f["ATOT"], f["Pista"])).Any(g => g.Count() > 1))
                throw new Exception("Se han encontrado filas duplicadas en los resultados.");

            Barras(parejas, Incumplimientos, "Incumplimientos de separación", Azul, Path.Combine(carpeta, "01_incumplimientos.png"));
            Barras(parejas, Perdidas, "Pérdidas de separación operativa", Rojo, Path.Combine(carpeta, "02_perdidas_operativas.png"));
            Distancias(parejas, Path.Combine(carpeta, "03_distancias.png"));
            Altitudes(vir, Path.Combine(carpeta, "04_altitud_viraje.png"));
            Posiciones(vir, Path.Combine(carpeta, "05_posicion_viraje.png"));
            Radial(vir, Path.Combine(carpeta, "06_radial_234.png"));

            ExportarIndicadores(parejas, Incumplimientos, Path.Combine(carpeta, "incumplimientos_por_pista.csv"));
            ExportarIndicadores(parejas, Perdidas, Path.Combine(carpeta, "perdidas_por_pista.csv"));
            ExportarEstadisticas(parejas, vir, Path.Combine(carpeta, "estadisticas.csv"));
        }

        // Funciones comunes de dibujo. El tamaño de las imágenes es fijo para la memoria.
        private static void Imagen(string ruta, int ancho, int alto, Action<Graphics> dibujar)
        {
            using var bitmap = new Bitmap(ancho, alto);
            bitmap.SetResolution(300, 300);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.PageUnit = GraphicsUnit.Pixel;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.White);
                dibujar(g);
            }
            bitmap.Save(ruta, ImageFormat.Png);
        }

        private static void Texto(Graphics g, string texto, float x, float y, float tam = 25,
            bool negrita = false, Color? color = null, bool centro = false)
        {
            using var fuente = new Font("Segoe UI", tam, negrita ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            using var pincel = new SolidBrush(color ?? Tinta);
            using var formato = new StringFormat { Alignment = centro ? StringAlignment.Center : StringAlignment.Near };
            g.DrawString(texto, fuente, pincel, new PointF(x, y), formato);
        }

        private static void Rectangulo(Graphics g, Color color, float x, float y, float ancho, float alto)
        {
            if (ancho <= 0 || alto <= 0) return;
            using var pincel = new SolidBrush(color);
            g.FillRectangle(pincel, x, y, ancho, alto);
        }

        private static void Linea(Graphics g, Color color, float x1, float y1, float x2, float y2,
            float grosor = 2, bool discontinua = false)
        {
            using var pen = new Pen(color, grosor);
            if (discontinua) pen.DashStyle = DashStyle.Dash;
            g.DrawLine(pen, x1, y1, x2, y2);
        }

        private static void Barras(List<Dictionary<string, string>> filas,
            (string Nombre, string Columna)[] criterios, string titulo, Color color, string ruta)
        {
            var recuentos = criterios.Select(c => Contar(filas, c.Columna)).ToArray();
            double max = recuentos.Select(Porcentaje).Where(double.IsFinite).DefaultIfEmpty(0).Max();
            double limite = Math.Max(1, Math.Ceiling(max * 1.25));
            int alto = 215 + 83 * criterios.Length;
            Imagen(ruta, 1600, alto, g =>
            {
                Texto(g, titulo, 38, 24, 40, true);
                Texto(g, "Porcentaje calculado sobre los casos evaluables de cada criterio", 38, 80, 24);
                const float izq = 420, ancho = 800, top = 150;
                float fin = top + criterios.Length * 83;
                for (int j = 0; j <= 5; j++)
                {
                    float x = izq + ancho * j / 5;
                    Linea(g, Color.Gainsboro, x, top - 8, x, fin);
                    Texto(g, F(limite * j / 5, 1) + "%", x, fin + 9, 20, centro: true);
                }
                for (int i = 0; i < criterios.Length; i++)
                {
                    var c = recuentos[i];
                    double p = Porcentaje(c);
                    float y = top + i * 83;
                    Texto(g, criterios[i].Nombre, 38, y + 13, 26, true);
                    if (double.IsFinite(p))
                        Rectangulo(g, color, izq, y + 7, (float)(ancho * p / limite), 39);
                    string etiqueta = double.IsFinite(p)
                        ? F(p) + "%  (" + c.Si + "/" + (c.Si + c.No) + ")"
                        : "Sin casos evaluables";
                    Texto(g, etiqueta, izq + (double.IsFinite(p) ? (float)(ancho * p / limite) : 0) + 10, y + 12, 24);
                    Texto(g, "N/A: " + c.NA, 1355, y + 13, 22, color: Gris);
                }
                Texto(g, "N/A no equivale a cumplimiento: puede ser no evaluable o no aplicable.", 38, alto - 34, 20, color: Gris);
            });
        }

        // Histograma común: los intervalos tienen anchura fija y se cuentan los valores.
        private static void Histograma(Graphics g, RectangleF r, double[] datos, double min, double max,
            int intervalos, string titulo, string unidad, (double Valor, Color Color)[] referencias)
        {
            Texto(g, titulo + " (n=" + datos.Length + ")", r.Left + r.Width / 2, r.Top - 55, 27, true, centro: true);
            int[] cuenta = new int[intervalos];
            foreach (double n in datos)
            {
                if (n < min || n > max) continue;
                int i = Math.Min(intervalos - 1, (int)((n - min) / (max - min) * intervalos));
                cuenta[i]++;
            }
            int maxCuenta = Math.Max(1, (int)Math.Ceiling(cuenta.Max() / 4.0) * 4);
            for (int i = 0; i <= 4; i++)
            {
                float y = r.Bottom - r.Height * i / 4;
                Linea(g, Color.Gainsboro, r.Left, y, r.Right, y);
                Texto(g, (maxCuenta * i / 4).ToString(), r.Left - 53, y - 12, 19);
            }
            for (int i = 0; i < intervalos; i++)
            {
                float ancho = r.Width / intervalos;
                float alto = r.Height * cuenta[i] / maxCuenta;
                Rectangulo(g, Azul, r.Left + i * ancho + 1, r.Bottom - alto, ancho - 2, alto);
            }
            for (int i = 0; i <= 5; i++)
            {
                float x = r.Left + r.Width * i / 5;
                Texto(g, F(min + (max - min) * i / 5, unidad == "ft" ? 0 : 1), x, r.Bottom + 10, 20, centro: true);
            }
            foreach (var referencia in referencias)
            {
                if (referencia.Valor < min || referencia.Valor > max) continue;
                float x = r.Left + (float)((referencia.Valor - min) / (max - min)) * r.Width;
                Linea(g, referencia.Color, x, r.Top, x, r.Bottom, 3, true);
            }
            Linea(g, Tinta, r.Left, r.Top, r.Left, r.Bottom);
            Linea(g, Tinta, r.Left, r.Bottom, r.Right, r.Bottom);
            Texto(g, unidad, r.Left + r.Width / 2, r.Bottom + 42, 22, centro: true);
        }

        private static void Distancias(List<Dictionary<string, string>> filas, string ruta)
        {
            double[] twr = Valores(filas, "Distancia TWR NM");
            double[] tma = Valores(filas, "Distancia minima TMA NM");
            double max = Math.Max(4, Math.Ceiling(twr.Concat(tma).DefaultIfEmpty(4).Max()));
            Imagen(ruta, 1600, 850, g =>
            {
                Texto(g, "Distribución de separaciones entre despegues", 40, 25, 40, true);
                Texto(g, "Número de parejas por intervalo · línea roja: mínima radar de 3 NM", 40, 85, 24);
                Histograma(g, new RectangleF(100, 220, 640, 495), twr, 0, max, (int)(max * 2),
                    "TWR: distancia inicial", "NM", new[] { (3.0, Rojo) });
                Histograma(g, new RectangleF(890, 220, 640, 495), tma, 0, max, (int)(max * 2),
                    "TMA: distancia mínima", "NM", new[] { (3.0, Rojo) });
            });
        }

        private static void Altitudes(List<Dictionary<string, string>> filas, string ruta)
        {
            double[] datos = Valores(filas, "Altitud QNH estimada ft");
            double min = Math.Floor(Math.Min(400, datos.DefaultIfEmpty(400).Min()) / 50) * 50;
            double max = Math.Ceiling(Math.Max(550, datos.DefaultIfEmpty(550).Max()) / 50) * 50;
            double media = datos.Length > 0 ? datos.Average() : double.NaN;
            Imagen(ruta, 1500, 880, g =>
            {
                Texto(g, "Altitud estimada al inicio del viraje - RWY 24L", 40, 25, 40, true);
                Texto(g, "Número de aeronaves por intervalo de 50 ft", 40, 85, 24);
                Texto(g, "402 ft (gris)  |  500 ft (rojo)  |  Media: " + F(media, 1) + " ft (verde)", 40, 127, 24);
                Histograma(g, new RectangleF(105, 235, 1320, 480), datos, min, max,
                    Math.Max(1, (int)((max - min) / 50)), "Altitud QNH estimada", "ft",
                    new[] { (402.0, Gris), (500.0, Rojo), (media, Verde) }.Where(a => double.IsFinite(a.Item1)).ToArray());
                Texto(g, "Sin altitud estimada: " + (filas.Count - datos.Length) +
                    ". Referencias SID, no clasificación automática del cumplimiento.", 40, 825, 20, color: Gris);
            });
        }

        private static void Posiciones(List<Dictionary<string, string>> filas, string ruta)
        {
            var puntos = filas.Select(f => (X: Numero(f["X estereografica m"]), Y: Numero(f["Y estereografica m"]),
                    H: Numero(f["Altitud QNH estimada ft"])))
                .Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToArray();
            Imagen(ruta, 1500, 900, g =>
            {
                Texto(g, "Posiciones estimadas de inicio del viraje - 24L", 40, 25, 40, true);
                Texto(g, "Coordenadas estereográficas de los puntos de inicio (n=" + puntos.Length + ")", 40, 85, 24);
                if (puntos.Length == 0) { Texto(g, "Sin posiciones válidas", 80, 200); return; }
                double mx = puntos.Average(p => p.X), my = puntos.Average(p => p.Y);
                double rangoX = Math.Max(100, (puntos.Max(p => p.X) - puntos.Min(p => p.X)) * 1.13);
                double rangoY = Math.Max(100, (puntos.Max(p => p.Y) - puntos.Min(p => p.Y)) * 1.13);
                RectangleF r = new RectangleF(150, 180, 1180, 580);
                double escala = Math.Min(r.Width / rangoX, r.Height / rangoY);
                double cx = (puntos.Min(p => p.X) + puntos.Max(p => p.X)) / 2;
                double cy = (puntos.Min(p => p.Y) + puntos.Max(p => p.Y)) / 2;
                double xmin = cx - r.Width / escala / 2, ymin = cy - r.Height / escala / 2;
                float X(double n) => r.Left + (float)((n - xmin) * escala);
                float Y(double n) => r.Bottom - (float)((n - ymin) * escala);
                for (int i = 0; i <= 5; i++)
                {
                    float x = r.Left + r.Width * i / 5;
                    float y = r.Bottom - r.Height * i / 5;
                    Linea(g, Color.Gainsboro, x, r.Top, x, r.Bottom);
                    Linea(g, Color.Gainsboro, r.Left, y, r.Right, y);
                    Texto(g, F(xmin + r.Width / escala * i / 5, 0), x, r.Bottom + 9, 20, centro: true);
                    Texto(g, F(ymin + r.Height / escala * i / 5, 0), r.Left - 100, y - 11, 20);
                }
                double hmin = puntos.Where(p => double.IsFinite(p.H)).Select(p => p.H).DefaultIfEmpty(0).Min();
                double hmax = puntos.Where(p => double.IsFinite(p.H)).Select(p => p.H).DefaultIfEmpty(1).Max();
                foreach (var p in puntos)
                {
                    double t = double.IsFinite(p.H) ? Math.Clamp((p.H - hmin) / Math.Max(1, hmax - hmin), 0, 1) : 0;
                    Color c = double.IsFinite(p.H)
                        ? Color.FromArgb((int)(37 + 185 * t), (int)(78 + 82 * t), (int)(112 - 65 * t)) : Gris;
                    using var b = new SolidBrush(Color.FromArgb(180, c));
                    g.FillEllipse(b, X(p.X) - 4, Y(p.Y) - 4, 8, 8);
                }
                Linea(g, Rojo, X(mx) - 13, Y(my), X(mx) + 13, Y(my), 4);
                Linea(g, Rojo, X(mx), Y(my) - 13, X(mx), Y(my) + 13, 4);
                Texto(g, "X estereográfica (m)", r.Left + r.Width / 2, r.Bottom + 45, 23, centro: true);
                Texto(g, "Y (m)", 45, 148, 23);
                Texto(g, "Azul: menor altitud   |   Amarillo: mayor altitud   |   Gris: sin altitud   |   + posición media", 40, 845, 23);
            });
        }

        private static void Radial(List<Dictionary<string, string>> filas, string ruta)
        {
            var c = Contar(filas, "Cruza radial 234");
            int[] casos = { c.Si, c.No, c.NA };
            string[] nombres = { "Cruce detectado", "Sin cruce observado", "No concluyente" };
            double[] datos = Valores(filas, "Radial magnetico BCN a inicio estimado deg");
            Imagen(ruta, 1600, 850, g =>
            {
                Texto(g, "Análisis del radial 234 desde el DVOR BCN", 40, 25, 40, true);
                Texto(g, "Cruce observado en la trayectoria y radial magnético estimado en el inicio", 40, 85, 24);
                Texto(g, "Cruce observado (n=" + filas.Count + ")", 40, 164, 28, true);
                for (int i = 0; i < 3; i++)
                {
                    float y = 265 + i * 130;
                    double p = filas.Count == 0 ? 0 : 100.0 * casos[i] / filas.Count;
                    Texto(g, nombres[i], 40, y - 35, 25);
                    Rectangulo(g, i == 0 ? Rojo : i == 1 ? Verde : Gris, 40, y, (float)(520 * p / 100), 36);
                    Texto(g, casos[i] + " (" + F(p, 1) + "%)", 50 + (float)(520 * p / 100), y + 3, 23);
                }
                double min = Math.Min(220, Math.Floor(datos.DefaultIfEmpty(220).Min()));
                double max = Math.Max(235, Math.Ceiling(datos.DefaultIfEmpty(235).Max()));
                Histograma(g, new RectangleF(830, 235, 700, 460), datos, min, max, Math.Max(1, (int)((max - min) * 2)),
                    "Radial en el inicio", "grados", new[] { (234.0, Rojo) });
                Texto(g, "Sin cruce observado no demuestra la ausencia de cruces fuera de la cobertura radar.", 40, 810, 21, color: Gris);
            });
        }

        private static IEnumerable<(string Grupo, List<Dictionary<string, string>> Filas)> Grupos(List<Dictionary<string, string>> filas)
        {
            yield return ("Total", filas);
            foreach (string pista in new[] { "24L", "06R" })
                yield return (pista, filas.Where(f => f["Runway DEP"] == pista).ToList());
        }

        private static void ExportarIndicadores(List<Dictionary<string, string>> filas,
            (string Nombre, string Columna)[] criterios, string ruta)
        {
            using var w = new StreamWriter(ruta, false, new UTF8Encoding(true));
            w.WriteLine("Grupo;Criterio;True;False;N/A;N evaluables;Porcentaje True");
            foreach (var grupo in Grupos(filas))
                foreach (var criterio in criterios)
                {
                    var c = Contar(grupo.Filas, criterio.Columna);
                    w.WriteLine($"{grupo.Grupo};{criterio.Nombre};{c.Si};{c.No};{c.NA};{c.Si + c.No};{F(Porcentaje(c), 6)}");
                }
        }

        private static void EscribirEstadistica(StreamWriter w, string grupo, List<Dictionary<string, string>> filas, string columna, string unidad)
        {
            double[] x = Valores(filas, columna).OrderBy(n => n).ToArray();
            if (x.Length == 0) { w.WriteLine($"{grupo};{columna};{unidad};0;{filas.Count};N/A;N/A;N/A;N/A;N/A;N/A;N/A"); return; }
            double media = x.Average();
            double varianza = x.Average(n => (n - media) * (n - media));
            double Percentil(double p)
            {
                double k = (x.Length - 1) * p; int inferior = (int)Math.Floor(k), superior = (int)Math.Ceiling(k);
                return x[inferior] + (x[superior] - x[inferior]) * (k - inferior);
            }
            w.WriteLine($"{grupo};{columna};{unidad};{x.Length};{filas.Count - x.Length};" +
                $"{F(media, 8)};{F(varianza, 8)};{F(Math.Sqrt(varianza), 8)};{F(Percentil(.5), 8)};{F(Percentil(.95), 8)};{F(x[0], 8)};{F(x[x.Length - 1], 8)}");
        }

        private static void ExportarEstadisticas(List<Dictionary<string, string>> sep, List<Dictionary<string, string>> vir, string ruta)
        {
            using var w = new StreamWriter(ruta, false, new UTF8Encoding(true));
            w.WriteLine("Grupo;Variable;Unidad;N;Sin valor;Media;Varianza poblacional;Desv. estandar poblacional;Mediana;P95;Minimo;Maximo");
            foreach (var grupo in Grupos(sep))
                foreach (var v in new[]{("Distancia TWR NM","NM"),("Distancia minima TMA NM","NM"),
                ("Diferencia altitud TWR ft","ft"),("Diferencia altitud minima TMA ft","ft"),("Tiempo entre pasos 0,5 NM s","s")})
                    EscribirEstadistica(w, grupo.Grupo, grupo.Filas, v.Item1, v.Item2);
            var gruposVir = new List<(string, List<Dictionary<string, string>>)> { ("24L total", vir) };
            gruposVir.AddRange(vir.GroupBy(f => f["SID"]).Select(g => ("SID " + g.Key, g.ToList())));
            foreach (var grupo in gruposVir)
                foreach (var v in new[]{("Altitud QNH estimada ft","ft"),("Latitud estimada","grados"),("Longitud estimada","grados"),
                ("X estereografica m","m"),("Y estereografica m","m"),
                ("Radial magnetico BCN a inicio estimado deg","grados"),("Distancia BCN a inicio NM","NM")})
                    EscribirEstadistica(w, grupo.Item1, grupo.Item2, v.Item1, v.Item2);
        }
    }
}


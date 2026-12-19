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
            ("Estela TWR", "Inc Estela TWR total"),
            ("Estela TMA", "Inc Estela TMA distancia"),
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
            if (cabeceras.Length < 2)
                throw new Exception("El CSV debe tener columnas separadas por punto y coma. Revisa " + Path.GetFileName(ruta));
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

            if (parejas.Count == 0 || vir.Count == 0)
                throw new Exception("Faltan parejas de despegues o virajes de la pista 24L.");
            if (parejas.GroupBy(f => (f["Seguidor"], f["ATOT seguidor"], f["Runway DEP"])).Any(g => g.Count() > 1)
                || vir.GroupBy(f => (f["Callsign"], f["ATOT"], f["Pista"])).Any(g => g.Count() > 1))
                throw new Exception("Se han encontrado filas duplicadas en los resultados.");

            Barras(parejas, Incumplimientos, "Incumplimientos de separación", Azul, Path.Combine(carpeta, "01_incumplimientos.png"));
            Barras(parejas, Perdidas, "Pérdidas de separación operativa", Rojo, Path.Combine(carpeta, "02_perdidas_operativas.png"));
            Distancias(parejas, Path.Combine(carpeta, "03_distancias.png"));
            Altitudes(vir, Path.Combine(carpeta, "04_altitud_viraje.png"));
            Posiciones(vir, Path.Combine(carpeta, "05_posicion_viraje.png"));
            Radial(vir, Path.Combine(carpeta, "06_radial_234.png"));

            Control(sep, vir, carpeta);
            ExportarIndicadores(parejas, Incumplimientos.Concat(new[] {
                ("Estela TWR distancia","Inc Estela TWR distancia"),
                ("Estela TWR tiempo","Inc Estela TWR tiempo") }).ToArray(), Path.Combine(carpeta, "incumplimientos_por_pista.csv"));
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

        private static void Control(List<Dictionary<string, string>> vuelos, List<Dictionary<string, string>> vir, string carpeta)
        {
            using var w = new StreamWriter(Path.Combine(carpeta, "control_separaciones.csv"), false, new UTF8Encoding(true));
            w.WriteLine("Pista;Precedente;Seguidor;ATOT;TWR;TMA;Distancia TWR NM;Distancia minima TMA NM;Hora TWR;Salida precedente;Motivo salida");
            foreach (var f in vuelos)
            {
                bool primera = string.IsNullOrWhiteSpace(f["Precedente"]) || f["Precedente"].Equals("N/A", StringComparison.OrdinalIgnoreCase);
                bool fuera = TimeSpan.TryParse(f["Hora salida TMA precedente"], CultureInfo.InvariantCulture, out var fin)
                    && TimeSpan.TryParse(f["ToD TWR"], CultureInfo.InvariantCulture, out var inicio) && fin <= inicio;
                string Estado(string campo) => primera ? "Sin precedente" :
                    double.IsFinite(Numero(f[campo])) ? "Medida" :
                    fuera ? "Precedente fuera" : "Sin medida: revisar";
                w.WriteLine(string.Join(";", f["Runway DEP"], f["Precedente"], f["Seguidor"], f["ATOT seguidor"],
                    Estado("Distancia TWR NM"), Estado("Distancia minima TMA NM"), f["Distancia TWR NM"],
                    f["Distancia minima TMA NM"], f["ToD TWR"], f["Hora salida TMA precedente"], f["Motivo salida TMA precedente"]));
            }
            using var resumen = new StreamWriter(Path.Combine(carpeta, "cobertura.csv"), false, new UTF8Encoding(true));
            resumen.WriteLine("Grupo;Zona;Despegues;Sin precedente;Parejas;Con distancia;Precedente fuera sin medida;Otras sin medida");
            foreach (var grupo in Grupos(vuelos))
            {
                var pares = grupo.Filas.Where(f => !string.IsNullOrWhiteSpace(f["Precedente"]) && !f["Precedente"].Equals("N/A", StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var zona in new[] { "TWR", "TMA" })
                {
                    string campo = zona == "TWR" ? "Distancia TWR NM" : "Distancia minima TMA NM";
                    var sin = pares.Where(f => !double.IsFinite(Numero(f[campo]))).ToList();
                    int fuera = sin.Count(f => TimeSpan.TryParse(f["Hora salida TMA precedente"], CultureInfo.InvariantCulture, out var fin)
                        && TimeSpan.TryParse(f["ToD TWR"], CultureInfo.InvariantCulture, out var inicio) && fin <= inicio);
                    resumen.WriteLine($"{grupo.Grupo};{zona};{grupo.Filas.Count};{grupo.Filas.Count - pares.Count};{pares.Count};{pares.Count - sin.Count};{fuera};{sin.Count - fuera}");
                }
            }
            var cruce = Contar(vir, "Cruza radial 234");
            File.WriteAllText(Path.Combine(carpeta, "cruces_radial.csv"),
                $"Cruces;Sin cruce observado;Sin determinar{Environment.NewLine}{cruce.Si};{cruce.No};{cruce.NA}", new UTF8Encoding(true));
        }

        private static void EjeY(Graphics g, string texto, RectangleF r)
        {
            var estado = g.Save();
            g.TranslateTransform(r.Left - 100, r.Top + r.Height / 2);
            g.RotateTransform(-90);
            Texto(g, texto, 0, 0, 25, centro: true);
            g.Restore(estado);
        }

        // Cada fila incluye todas las parejas. N/A puede significar que el criterio no aplica.
        private static void Barras(List<Dictionary<string, string>> filas,
            (string Nombre, string Columna)[] criterios, string titulo, Color color, string ruta)
        {
            var datos = criterios.Select(c => Contar(filas, c.Columna)).ToArray();
            int alto = 240 + 78 * datos.Length;
            Imagen(ruta, 1600, alto, g =>
            {
                Texto(g, titulo, 800, 14, 36, true, centro: true);
                string[] nombres = criterios == Perdidas
                    ? new[] { "Con pérdida", "Sin pérdida", "N/A" }
                    : new[] { "No cumplen", "Sí cumplen", "N/A" };
                Color[] colores = { color, Verde, Gris };
                for (int i = 0; i < datos.Length; i++)
                    Texto(g, criterios[i].Nombre, 24, 144 + 78 * i, 24, true);

                for (int j = 0; j < 3; j++)
                {
                    int[] valores = datos.Select(d => j == 0 ? d.Si : j == 1 ? d.No : d.NA).ToArray();
                    float x = 225 + 455 * j;
                    float baseY = 120 + 78 * datos.Length;
                    Texto(g, nombres[j], x + 172, 70, 27, true, centro: true);
                    // Ejes independientes para distinguir incluso un único caso.
                    int paso = Math.Max(1, (int)Math.Ceiling(valores.Max() / 4.0));
                    for (int k = 0; k <= 4; k++)
                    {
                        float marca = x + 86 * k;
                        Linea(g, Color.Gainsboro, marca, 120, marca, baseY);
                        Texto(g, (paso * k).ToString(), marca, baseY + 9, 21, centro: true);
                    }
                    for (int i = 0; i < valores.Length; i++)
                    {
                        float y = 159 + 78 * i;
                        float ancho = 86f * valores[i] / paso;
                        Rectangulo(g, colores[j], x, y - 16, ancho, 32);
                        Texto(g, valores[i].ToString(), x + ancho + 8, y - 14, 22);
                    }
                    Linea(g, Tinta, x, 120, x, baseY);
                    Linea(g, Tinta, x, baseY, x + 344, baseY);
                    Texto(g, "Número de parejas", x + 172, baseY + 47, 22, centro: true);
                }
            });
        }

        private static void Histograma(Graphics g, RectangleF r, double[] datos, double min, double max,
            int intervalos, string titulo, string unidad, int total)
        {
            Texto(g, titulo, r.Left + r.Width / 2, r.Top - 68, 30, true, centro: true);
            EjeY(g, unidad == "NM" ? "Número de parejas" : "Número de aeronaves", r);
            int faltan = total - datos.Length;
            int[] cuenta = new int[intervalos];
            foreach (double n in datos)
            {
                int i = (int)((n - min) / (max - min) * intervalos);
                cuenta[Math.Clamp(i, 0, intervalos - 1)]++;
            }
            if (cuenta.Sum() + faltan != total || faltan < 0)
                throw new InvalidOperationException("Revisa el recuento de " + titulo);

            int paso = Math.Max(1, (int)Math.Ceiling(Math.Max(faltan, cuenta.Max()) / 5.0));
            float escala = r.Height / (5 * paso);
            float ancho = (r.Width - (faltan > 0 ? 125 : 0)) / intervalos;
            float final = r.Left + intervalos * ancho;
            for (int i = 0; i <= 5; i++)
            {
                float y = r.Bottom - i * paso * escala;
                Linea(g, Color.Gainsboro, r.Left, y, r.Right, y);
                Texto(g, (paso * i).ToString(), r.Left - 39, y - 13, 21, centro: true);
            }
            for (int i = 0; i < intervalos; i++)
            {
                float alto = cuenta[i] * escala;
                Rectangulo(g, Azul, r.Left + i * ancho, r.Bottom - alto, ancho * .94f, alto);
            }
            int salto = (int)Math.Ceiling(intervalos / 8.0);
            for (int i = 0; i <= intervalos; i += salto)
            {
                double marca = min + (max - min) * i / intervalos;
                Texto(g, F(marca, marca == Math.Round(marca) ? 0 : 1),
                    r.Left + i * ancho, r.Bottom + 10, 20, centro: true);
            }
            // La categoría sin medida se dibuja fuera de la escala numérica.
            if (faltan > 0)
            {
                float x = r.Right - 43;
                float alto = faltan * escala;
                Rectangulo(g, Gris, x - 23, r.Bottom - alto, 46, alto);
                Texto(g, faltan.ToString(), x, r.Bottom - alto - 32, 21, true, centro: true);
                Texto(g, "N/A", x, r.Bottom + 10, 20, centro: true);
                Linea(g, Tinta, x - 40, r.Bottom, x + 40, r.Bottom);
            }
            Linea(g, Tinta, r.Left, r.Top, r.Left, r.Bottom);
            Linea(g, Tinta, r.Left, r.Bottom, final, r.Bottom);
            string eje = unidad == "NM" ? "Distancia (NM)" :
                unidad == "ft" ? "Altitud QNH (ft)" : "Radial magnético (°)";
            Texto(g, eje, (r.Left + final) / 2, r.Bottom + 46, 23, centro: true);
        }

        private static void Distancias(List<Dictionary<string, string>> filas, string ruta)
        {
            double[] twr = Valores(filas, "Distancia TWR NM");
            double[] tma = Valores(filas, "Distancia minima TMA NM");
            double max = Math.Max(4, 2 * Math.Ceiling(twr.Concat(tma).DefaultIfEmpty(4).Max() / 2));
            Imagen(ruta, 1800, 730, g =>
            {
                Histograma(g, new RectangleF(130, 100, 710, 510), twr, 0, max, (int)(max * 2),
                    "Distancia inicial en TWR", "NM", filas.Count);
                Histograma(g, new RectangleF(1030, 100, 710, 510), tma, 0, max, (int)(max * 2),
                    "Distancia mínima en TMA", "NM", filas.Count);
            });
        }

        private static void Altitudes(List<Dictionary<string, string>> filas, string ruta)
        {
            var datos = Valores(filas, "Altitud QNH estimada ft");
            double min = Math.Floor(datos.DefaultIfEmpty(0).Min() / 50) * 50;
            double max = Math.Max(min + 50, Math.Ceiling(datos.DefaultIfEmpty(0).Max() / 50) * 50);
            Imagen(ruta, 1400, 730, g => Histograma(g, new RectangleF(140, 100, 1190, 510), datos, min, max,
                (int)((max - min) / 50), "Altitud al inicio del viraje en la 24L", "ft", filas.Count));
        }

        private static void Posiciones(List<Dictionary<string, string>> filas, string ruta)
        {
            var puntos = filas.Select(f => (X: Numero(f["X estereografica m"]), Y: Numero(f["Y estereografica m"])))
                .Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToArray();
            Imagen(ruta, 1500, 900, g =>
            {
                Texto(g, "Posición al inicio del viraje en la 24L", 750, 35, 34, true, centro: true);
                if (puntos.Length == 0) { Texto(g, "Sin posiciones válidas", 80, 200); return; }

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
                using var b = new SolidBrush(Color.FromArgb(155, Azul));
                foreach (var p in puntos) g.FillEllipse(b, X(p.X) - 4, Y(p.Y) - 4, 8, 8);
                Linea(g, Tinta, r.Left, r.Top, r.Left, r.Bottom);
                Linea(g, Tinta, r.Left, r.Bottom, r.Right, r.Bottom);
                Texto(g, "X estereográfica (m)", 740, 810, 25, centro: true);
                Texto(g, "Y (m)", 48, 121, 24);
            });
        }

        private static void Radial(List<Dictionary<string, string>> filas, string ruta)
        {
            var datos = Valores(filas, "Radial magnetico BCN a inicio estimado deg");
            double min = Math.Min(220, Math.Floor(datos.DefaultIfEmpty(220).Min()));
            double max = Math.Max(235, Math.Ceiling(datos.DefaultIfEmpty(235).Max()));
            Imagen(ruta, 1400, 730, g => Histograma(g, new RectangleF(140, 100, 1190, 510), datos, min, max,
                (int)((max - min) * 2), "Radial del DVOR BCN al inicio del viraje en la 24L", "grados", filas.Count));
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


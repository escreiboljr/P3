using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;


namespace GUI_ASTERIX;

internal sealed class GraficasInforme
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private readonly string carpeta;
    private readonly List<string> estadisticas = new() {
        "Magnitud;N válido;Media;Desviación poblacional;Desviación muestral;Mínimo;P05;P25;Mediana;P75;P95;Máximo" };
    private readonly List<string> recuentos = new() { "Indicador;Casos;Base válida;Porcentaje" };
    private int figuras;

    private readonly string prefijo;

    public GraficasInforme(string destino, string estudio)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destino);

        if (estudio == "Separaciones" ||
            estudio == "Virajes_24L")
        {
            carpeta = Path.GetFullPath(destino);
            prefijo = estudio + "_";
        }
        else
        {
            carpeta = Path.Combine(
                Path.GetFullPath(destino),
                estudio + "_" +
                DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));

            prefijo = "";
        }
    }

    public static string F(double x) => double.IsFinite(x) ? x.ToString("0.########", Es) : "N/A";
    public static string Media(double[] x) => x.Length == 0 ? "N/A" : x.Average().ToString("F2", Es);
    static double P(double[] a, double p)
    {
        double i = p * (a.Length - 1);
        int j = (int)i;
        return a[j] + (i - j) * (a[(int)Math.Ceiling(i)] - a[j]);
    }

    public double[] Serie(string nombre, IEnumerable<double> datos)
    {
        var a = datos.Where(double.IsFinite).OrderBy(x => x).ToArray();
        if (a.Length == 0)
        {
            estadisticas.Add(nombre + ";0;" + string.Join(";", Enumerable.Repeat("N/A", 10)));
            return a;
        }
        double m = a.Average(), sc = a.Sum(x => (x - m) * (x - m));
        var valores = new[] {m, Math.Sqrt(sc/a.Length), a.Length > 1 ? Math.Sqrt(sc/(a.Length-1)) : double.NaN,
            a[0], P(a,.05), P(a,.25), P(a,.50), P(a,.75), P(a,.95), a[^1]};
        estadisticas.Add($"{nombre};{a.Length};" + string.Join(";", valores.Select(F)));
        return a;
    }

    public double Tasa(string nombre, int casos, int total)
    {
        double p = total > 0 ? 100.0 * casos / total : double.NaN;
        recuentos.Add($"{nombre};{casos};{total};{F(p)}");
        return p;
    }

    void Guardar(ScottPlot.Plot p, string nombre, string titulo, string x, string y)
    {
        Directory.CreateDirectory(carpeta);
        p.Title(titulo);
        if (x != "") p.XLabel(x);
        p.YLabel(y);
        p.SavePng(Path.Combine(carpeta, nombre + ".png"), 1000, 600);
        figuras++;
    }

    public void Barras(string nombre, string titulo, string eje, string[] etiquetas,
        double[] valores, bool porcentajes = false)
    {
        var idx = Enumerable.Range(0, valores.Length).Where(i => double.IsFinite(valores[i])).ToArray();
        if (idx.Length == 0) return;
        using var p = new ScottPlot.Plot();
        var barras = p.Add.Bars(idx.Select((i, j) => new ScottPlot.Bar
        {
            Position = j + 1,
            Value = valores[i],
            FillColor = ScottPlot.Color.FromHex("#1F77B4"),
            Label = porcentajes
        ? valores[i].ToString("F2", Es) + " %"
        : F(valores[i])
        }).ToArray());
        barras.ValueLabelStyle.Bold = true;
        barras.ValueLabelStyle.FontSize = 18;
        p.Axes.Bottom.SetTicks(idx.Select((_, j) => j + 1.0).ToArray(), idx.Select(i => etiquetas[i]).ToArray());
        p.Axes.SetLimitsY(0, Math.Max(1, idx.Max(i => valores[i]) * 1.15));
        Guardar(p, nombre, titulo, "", eje);
    }

    public void Hist(string nombre, string titulo, string eje, double[] a, string unidad,
                     double? referencia = null)
    {
        if (a.Length == 0) return;
        using var p = new ScottPlot.Plot();
        double min = a.Min(), max = a.Max();
        int n = max == min ? 1 : 15;
        double ancho = n == 1 ? 1 : (max - min) / n;
        if (n == 1) min -= .5;
        var conteos = new double[n];
        foreach (double x in a) conteos[Math.Min(n - 1, (int)((x - min) / ancho))]++;
        var barras = p.Add.Bars(Enumerable.Range(0, n).Select(i => min + (i + .5) * ancho).ToArray(), conteos);
        foreach (var b in barras.Bars) b.Size = ancho * .9;
        if (referencia.HasValue) p.Add.VerticalLine(referencia.Value);
        p.Axes.Margins(bottom: 0);
        Guardar(p, nombre, titulo + $" (n = {a.Length})", eje, "Número de " + unidad);
    }

    public void Cajas(string nombre, string titulo, string eje, params (string nombre, double[] datos)[] series)
    {
        var grupos = series.Where(s => s.datos.Length > 0).ToArray();
        if (grupos.Length == 0) return;
        using var p = new ScottPlot.Plot();
        for (int i = 0; i < grupos.Length; i++)
        {
            var a = grupos[i].datos.OrderBy(x => x).ToArray();
            p.Add.Box(new ScottPlot.Box
            {
                Position = i + 1,
                WhiskerMin = a[0],
                BoxMin = P(a, .25),
                BoxMiddle = P(a, .5),
                BoxMax = P(a, .75),
                WhiskerMax = a[^1]
            });
        }
        p.Axes.Bottom.SetTicks(grupos.Select((_, i) => i + 1.0).ToArray(),
            grupos.Select(g => $"{g.nombre} (n = {g.datos.Length})").ToArray());
        Guardar(p, nombre, titulo, "", eje);
    }

    public void Puntos(string nombre, string titulo, string x, string y,
        IEnumerable<(double x, double y)> datos, bool iguales = false)
    {
        var lista = datos.Where(t => double.IsFinite(t.x) && double.IsFinite(t.y)).ToArray();
        if (lista.Length == 0) return;
        using var p = new ScottPlot.Plot();
        var nube = p.Add.ScatterPoints(lista.Select(t => t.x).ToArray(), lista.Select(t => t.y).ToArray());
        nube.MarkerSize = 5;
        if (iguales) p.Axes.SquareUnits();
        Guardar(p, nombre, titulo + $" (n = {lista.Length})", x, y);
    }

    private static string ResumenEstadistico(
    string nombre,
    double[] datos)
    {
        double[] a = datos
            .Where(double.IsFinite)
            .OrderBy(x => x)
            .ToArray();

        if (a.Length == 0)
            return nombre + "\nSIN DATOS";

        double media = a.Average();

        double desviacionMedia = a.Average(
            x => Math.Abs(x - media));

        double desviacionEstandar = Math.Sqrt(
            a.Average(x => Math.Pow(x - media, 2)));

        double minimo = a[0];
        double maximo = a[^1];

        double p05 = P(a, 0.05);
        double mediana = P(a, 0.50);
        double p95 = P(a, 0.95);

        string N(double valor)
        {
            return valor.ToString("F3", Es);
        }

        var texto = new StringBuilder();

        texto.AppendLine($"{nombre} (n = {a.Length})");

        texto.AppendLine(
            $"Media: {N(media)} | Mediana: {N(mediana)}");

        texto.AppendLine(
            $"DMA: {N(desviacionMedia)} | σ: {N(desviacionEstandar)}");

        texto.AppendLine(
            $"Mín: {N(minimo)} | Máx: {N(maximo)}");

        texto.Append(
            $"P05: {N(p05)} | P95: {N(p95)}");

        return texto.ToString();
    }

    public string Terminar(
        params (string nombre, double[] serie)[] magnitudes)
    {
        Directory.CreateDirectory(carpeta);

        File.WriteAllLines(
            Path.Combine(carpeta, "Estadisticas.csv"),
            estadisticas,
            new UTF8Encoding(true));

        File.WriteAllLines(
            Path.Combine(carpeta, "Recuentos.csv"),
            recuentos,
            new UTF8Encoding(true));

        var texto = new StringBuilder();

        foreach (var (nombre, serie) in magnitudes)
        {
            texto.AppendLine(
                ResumenEstadistico(nombre, serie));

            texto.AppendLine();
        }

        return texto.ToString().TrimEnd();
    }
}

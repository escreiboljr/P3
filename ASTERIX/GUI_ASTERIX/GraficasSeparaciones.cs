using System;
using System.IO;
using System.Linq;
using static GUI_ASTERIX.GraficasInforme;

namespace GUI_ASTERIX;

internal static class GraficasSeparaciones
{
    // Copia solo valores escalares. El renderizado no accede al formulario ni a los mensajes.
    internal sealed record Pareja(string pista, double twr, double tma, double verticalTwr,
        double verticalTma, double intervalo, double minimoTiempo, double minimoLoa,
        double estelaTwr, double estelaTma, bool? mismaSid, bool? incTiempo, bool? incDistancia,
        bool?[] incumplimientos, bool?[] perdidas, (string twr, string tma, string global) estado);

    public static string Generar(Pareja[] a, int vuelos, string destino)
    {
        var g = new GraficasInforme(destino, "Separaciones");
        string[] normas = { "Radar TWR", "Radar TMA", "Estela TWR", "Estela TMA", "LoA TWR" };
        if (a.Length == 0) throw new InvalidDataException("No hay parejas con precedente en 24L o 06R.");
        int n = a.Length;
        int afectados = a.Count(r => r.incumplimientos.Contains(true));
        int perdidas = a.Count(r => r.perdidas.Contains(true));
        g.Tasa("Despegues con precedente", n, vuelos);
        g.Tasa("Parejas con incumplimiento observado", afectados, n);
        g.Tasa("Parejas con pérdida observada", perdidas, n);

        double[] Tasas(Func<Pareja, bool?[]> indicadores, string tipo, int cantidad) =>
            Enumerable.Range(0, cantidad).Select(i => g.Tasa(tipo + " " + normas[i],
                a.Count(r => indicadores(r)[i] == true), a.Count(r => indicadores(r)[i].HasValue))).ToArray();
        var ci = Enumerable.Range(0, 5).Select(i => (double)a.Count(r => r.incumplimientos[i] == true)).ToArray();
        var cp = Enumerable.Range(0, 4).Select(i => (double)a.Count(r => r.perdidas[i] == true)).ToArray();
        g.Barras("01_Incumplimientos", "Incumplimientos por criterio y zona", "Número de parejas", normas, ci);
        g.Barras("02_Perdidas", "Pérdidas de separación operativa", "Número de parejas", normas[..4], cp);
        g.Barras("03_Tasas_incumplimiento", "Incumplimientos sobre parejas evaluadas por criterio",
            "Porcentaje (%)", normas, Tasas(r => r.incumplimientos, "Incumplimiento", 5), true);
        g.Barras("04_Tasas_perdida", "Pérdidas operativas sobre parejas evaluadas por criterio",
            "Porcentaje (%)", normas[..4], Tasas(r => r.perdidas, "Pérdida operativa", 4), true);
        static string Estado(Pareja r, string zona) => zona switch
        {
            "Estado TWR" => r.estado.twr,
            "Estado TMA" => r.estado.tma,
            _ => r.estado.global
        };
        foreach (string zona in new[] { "Estado TWR", "Estado TMA", "Estado separacion" })
        {
            string[] estados = { "CUMPLE", "NO CUMPLE", "SIN DATOS" };
            var p = estados.Select(e => g.Tasa(zona + " - " + e, a.Count(r => Estado(r, zona) == e), n)).ToArray();
            if (zona == "Estado separacion") g.Barras("05_Estados", "Resultado global de las parejas con precedente",
                "Porcentaje de parejas (%)", estados, p, true);
        }

        double[] Serie(string titulo, Func<Pareja, double> selector) => g.Serie(titulo, a.Select(selector));
        var d1 = Serie("Distancia TWR (NM)", r => r.twr);
        var d2 = Serie("Distancia mínima TMA (NM)", r => r.tma);
        var h1 = Serie("Diferencia vertical TWR (ft)", r => r.verticalTwr);
        var h2 = Serie("Diferencia vertical al mínimo horizontal TMA (ft)", r => r.verticalTma);
        var intervalo = Serie(
    "Tiempo entre pasos por 0,5 NM (s)",
    r => r.intervalo);
        var margen = g.Serie("Tiempo observado menos mínimo de estela TWR (s)",
            a.Select(r => r.intervalo - r.minimoTiempo));
        var margenLoa = g.Serie("Distancia TWR menos mínimo LoA (NM)", a.Select(r => r.twr - r.minimoLoa));
        g.Hist("06_Distancia_TWR", "Distancia horizontal TWR · referencia de 3 NM", "Distancia (NM)", d1, "parejas", 3);
        g.Hist("07_Minimo_TMA", "Distancia horizontal mínima TMA · referencia de 3 NM", "Distancia (NM)", d2, "parejas", 3);
        g.Cajas("08_Horizontal", "Separación horizontal", "Distancia (NM)", ("TWR", d1), ("Mínimo TMA", d2));
        g.Cajas("09_Vertical", "Diferencia de altitud en el instante de comparación", "Altitud (ft)",
            ("TWR", h1), ("Al mínimo horizontal TMA", h2));
        // Mantener los valores extremos en el último tramo y en los estadísticos.
        if (margen.Length > 0)
        {
            double[] cortes = { 0, 15, 30, 60, 120, 240 };
            var tramos = new double[cortes.Length + 1];
            foreach (double valor in margen) tramos[cortes.Count(c => valor >= c)]++;
            g.Barras("10_Estela_tiempo", $"Margen temporal de estela TWR en segundos (n = {margen.Length})",
                "Número de parejas", new[] { "< 0", "[0, 15)", "[15, 30)", "[30, 60)", "[60, 120)", "[120, 240)", "≥ 240" }, tramos);
        }
        g.Tasa("Inc Estela TWR tiempo", a.Count(r => r.incTiempo == true), a.Count(r => r.incTiempo.HasValue));
        g.Tasa("Inc Estela TWR distancia", a.Count(r => r.incDistancia == true), a.Count(r => r.incDistancia.HasValue));
        g.Hist("11_LoA", "Margen de separación LoA · negativo si incumple",
            "Distancia TWR menos mínimo LoA (NM)", margenLoa, "parejas", 0);
        var grupos = new[] { "Mismo grupo", "Distinto grupo" };
        var tasas = new[] { true, false }.Select((m, i) => {
            var z = a.Where(r => r.mismaSid == m && r.incumplimientos[4].HasValue).ToArray();
            g.Serie("Margen LoA (NM) - " + grupos[i], z.Select(r => r.twr - r.minimoLoa));
            return g.Tasa("LoA - " + grupos[i], z.Count(r => r.incumplimientos[4] == true), z.Length);
        }).ToArray();
        g.Barras("12_LoA_SID", "Incumplimientos LoA por agrupación SID", "Parejas evaluadas (%)", grupos, tasas, true);
        g.Cajas("13_Pistas", "Separación horizontal por pista", "Distancia (NM)",
            (from rw in new[] { "24L", "06R" }
             from k in new[] { "TWR", "TMA" }
             let etiqueta = rw + " " + k
             select (etiqueta, g.Serie("Distancia (NM) - " + etiqueta,
                a.Where(r => r.pista == rw).Select(r => k == "TWR" ? r.twr : r.tma)))).ToArray());
        g.Puntos("14_Comparacion", "Separaciones de las mismas parejas", "Distancia TWR (NM)",
            "Mínimo horizontal TMA (NM)", a.Select(r => (r.twr, r.tma)));
        foreach (string zona in new[] { "TWR", "TMA" })
            g.Serie("Margen horizontal de estela " + zona + " (NM)",
                a.Select(r => zona == "TWR" ? r.twr - r.estelaTwr : r.tma - r.estelaTma));
        var zonas = new[] { "Estado TWR", "Estado TMA" };
        g.Barras("15_Tasas_zona", "Parejas con incumplimiento por zona · sin duplicados",
            "Porcentaje sobre parejas con estado conocido", new[] { "TWR", "TMA" },
            zonas.Select(k => g.Tasa(k + " - Incumplimiento sobre estados conocidos",
                a.Count(r => Estado(r, k) == "NO CUMPLE"), a.Count(r => Estado(r, k) is "CUMPLE" or "NO CUMPLE"))).ToArray(), true);
        return g.Terminar(

    ("DISTANCIA HORIZONTAL TWR (NM)", d1),

    ("DISTANCIA MÍNIMA HORIZONTAL TMA (NM)", d2),

    ("SEPARACIÓN VERTICAL TWR (ft)", h1),

    ("SEPARACIÓN VERTICAL AL MÍNIMO TMA (ft)", h2),

    ("INTERVALO ENTRE DESPEGUES A 0,5 NM (s)", intervalo),

    ("MARGEN TEMPORAL ESTELA TWR (s)", margen),

    ("MARGEN DE SEPARACIÓN LoA (NM)", margenLoa)

);
    }
}

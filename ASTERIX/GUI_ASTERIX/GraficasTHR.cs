using P3;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GUI_ASTERIX;

internal static class GraficasTHR
{
    public static string Generar(IEnumerable<ResultadoTHR> resultados, string destino)
    {
        var g = new GraficasInforme(destino, "THR");
        static string Pista(ResultadoTHR r) => r.plan?.pistaDespegue?.Trim().ToUpperInvariant() ?? "";
        var vuelos = resultados.Where(r => Pista(r) is "24L" or "06R").ToArray();
        if (vuelos.Length == 0) throw new InvalidOperationException("No hay despegues de 24L o 06R.");
        var pasos = vuelos.Where(r => r.pasaPorTHR == true).ToArray();
        string[] pistas = { "24L", "06R" };
        var grupos = pistas.Select(p => pasos.Where(r => Pista(r) == p).ToArray()).ToArray();

        double[][] Series(string nombre, Func<ResultadoTHR, double> selector) =>
            grupos.Select((grupo, i) => g.Serie(nombre + " - " + pistas[i], grupo.Select(selector))).ToArray();

        // Una IAS ausente no descarta la altitud disponible del mismo vuelo.
        var alt = Series("Altitud QNH (ft)", r => r.altitudQNH);
        var ias = Series("IAS (kt)", r => r.ias);
        g.Cajas("01_altitud_QNH", "Altitud QNH al paso por el filtro THR", "Altitud QNH (ft)",
            ("24L", alt[0]), ("06R", alt[1]));
        g.Cajas("02_IAS", "IAS al paso por el filtro THR", "IAS (kt)", ("24L", ias[0]), ("06R", ias[1]));
        string[] estados = { "PASA", "NO PASA", "DATOS INSUFICIENTES" };
        g.Barras("03_estados", $"Resultados del filtro THR (n = {vuelos.Length})", "Porcentaje de vuelos (%)",
            estados, estados.Select(e => g.Tasa(e, vuelos.Count(r => r.estado == e), vuelos.Length)).ToArray(), true);

        var lateral = Series("Desplazamiento lateral absoluto (m)", r => Math.Abs(r.distanciaLateral));
        g.Cajas("04_Lateral", "Distancia al eje del filtro en la muestra seleccionada", "Distancia absoluta (m)",
            ("24L", lateral[0]), ("06R", lateral[1]));
        var muestras = pasos.GroupBy(r => r.muestrasDentroFiltro).OrderBy(z => z.Key).ToArray();
        g.Barras("05_Muestras", $"Muestras por vuelo dentro del filtro · {pasos.Length} pasos",
            "Número de vuelos", muestras.Select(z => z.Key + (z.Key == 1 ? " muestra" : " muestras")).ToArray(),
            muestras.Select(z => (double)z.Count()).ToArray());
        var cobertura = new List<double>();
        var etiquetas = new List<string>();
        for (int i = 0; i < pistas.Length; i++)
        {
            var grupo = grupos[i];
            string p = pistas[i];
            g.Tasa("Pasa " + p, grupo.Length, vuelos.Count(r => Pista(r) == p));
            if (grupo.Length == 0) continue;
            int ambas = grupo.Count(r => double.IsFinite(r.ias) && double.IsFinite(r.altitudQNH));
            etiquetas.AddRange(new[] { p + " IAS", p + " altitud", p + " ambas" });
            cobertura.Add(g.Tasa(p + " IAS", ias[i].Length, grupo.Length));
            cobertura.Add(g.Tasa(p + " altitud", alt[i].Length, grupo.Length));
            cobertura.Add(g.Tasa(p + " ambas", ambas, grupo.Length));
            g.Puntos("07_IAS_altitud_" + p, "IAS y altitud de la misma muestra · " + p,
                "IAS (kt)", "Altitud QNH (ft)", grupo.Select(r => (r.ias, r.altitudQNH)));
            g.Puntos("08_Posicion_" + p, "Posición de la muestra respecto al centro del filtro · " + p,
                "Distancia longitudinal (m)", "Distancia lateral (m)",
                grupo.Select(r => (r.distanciaLongitudinal, r.distanciaLateral)));
        }
        g.Barras("06_Disponibilidad", "Disponibilidad de datos entre los vuelos que pasan por el filtro",
            "Porcentaje de pasos por pista (%)", etiquetas.ToArray(), cobertura.ToArray(), true);
        return g.Terminar(("IAS 24L (kt)", ias[0]), ("IAS 06R (kt)", ias[1]),
            ("Altitud QNH 24L (ft)", alt[0]), ("Altitud QNH 06R (ft)", alt[1]),
            ("Distancia al eje 24L (m)", lateral[0]), ("Distancia al eje 06R (m)", lateral[1]));
    }
}

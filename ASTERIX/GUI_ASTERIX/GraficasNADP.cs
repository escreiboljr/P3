using P3;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GUI_ASTERIX;

internal static class GraficasNADP
{
    // El analizador decide la clasificación. No se recalcula a partir del CSV.
    public static string Generar(IEnumerable<ResultadoNADP> resultados, string destino)
    {
        var g = new GraficasInforme(destino, "NADP_24L");
        var vuelos = resultados.Where(r => string.Equals(r.plan?.pistaDespegue?.Trim(),
            "24L", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (vuelos.Length == 0) throw new InvalidOperationException("No hay despegues de la 24L.");

        var pares = vuelos.Where(r => (r.nadp is "NADP 1" or "NADP 2") &&
            double.IsFinite(r.nivel800.ias) && double.IsFinite(r.nivel3000.ias) &&
            double.IsFinite(r.diferenciaIAS)).ToArray();
        string[] tipos = { "NADP 1", "NADP 2" };
        var porcentajes = tipos.Select(t => g.Tasa(t, pares.Count(r => r.nadp == t), pares.Length)).ToArray();
        g.Tasa("Sin datos sobre el total", vuelos.Length - pares.Length, vuelos.Length);
        var baja = g.Serie("IAS a 800 ft (kt)", pares.Select(r => r.nivel800.ias));
        var alta = g.Serie("IAS a 3000 ft (kt)", pares.Select(r => r.nivel3000.ias));
        var delta = g.Serie("Diferencia de IAS (kt)", pares.Select(r => r.diferenciaIAS));

        g.Barras("01_clasificacion", $"NADP · 24L · {pares.Length} de {vuelos.Length} vuelos clasificados",
            "Porcentaje de vuelos clasificados (%)", tipos, porcentajes, true);
        g.Hist("02_histograma_IAS", $"Variación de IAS · umbral de {AnalizadorNADP.umbralDiferenciaIAS} kt",
            "IAS a 3000 ft menos IAS a 800 ft (kt)", delta, "vuelos", AnalizadorNADP.umbralDiferenciaIAS);
        g.Cajas("03_IAS_800_3000", "IAS por nivel de referencia · 24L", "IAS (kt)",
            ("800 ft", baja), ("3000 ft", alta));

        // Emparejar antes de ordenar las series de estadística.
        g.Puntos("04_IAS_por_vuelo", "IAS del mismo vuelo en ambos niveles · 24L",
            "IAS a 800 ft (kt)", "IAS a 3000 ft (kt)", pares.Select(r => (r.nivel800.ias, r.nivel3000.ias)));
        var grupos = tipos.Select(t => pares.Where(r => r.nadp == t).ToArray()).ToArray();
        g.Cajas("05_IAS_por_NADP", "IAS por procedimiento y nivel · 24L", "IAS (kt)",
            grupos.SelectMany((grupo, i) => new[] {
                (tipos[i] + " · 800 ft", g.Serie(tipos[i] + " IAS800 (kt)", grupo.Select(r => r.nivel800.ias))),
                (tipos[i] + " · 3000 ft", g.Serie(tipos[i] + " IAS3000 (kt)", grupo.Select(r => r.nivel3000.ias)))
            }).ToArray());

        var exceso800 = g.Serie("Exceso sobre 800 ft (ft)", pares.Select(r => r.nivel800.alturaAAL - 800));
        var exceso3000 = g.Serie("Exceso sobre 3000 ft (ft)", pares.Select(r => r.nivel3000.alturaAAL - 3000));
        g.Cajas("06_Exceso_altura", "Altura de la muestra de IAS sobre el nivel de referencia",
            "Exceso de altura (ft)", ("800 ft", exceso800), ("3000 ft", exceso3000));

        static double Intervalo(ResultadoNADP r)
        {
            double dt = r.nivel3000.tiempoIAS - r.nivel800.tiempoIAS;
            if (dt < -43200) dt += 86400;
            return dt >= 0 ? dt : double.NaN;
        }
        var segundos = g.Serie("Intervalo entre muestras IAS (s)", pares.Select(Intervalo));
        g.Cajas("07_Intervalo", "Tiempo entre las muestras de IAS de 800 y 3000 ft", "Intervalo (s)",
            grupos.Select((grupo, i) => (tipos[i], g.Serie(tipos[i] + " intervalo (s)", grupo.Select(Intervalo)))).ToArray());
        var modelos = pares.GroupBy(r => r.plan.tipoAeronave?.Trim().ToUpperInvariant())
            .Where(m => !string.IsNullOrEmpty(m.Key)).OrderByDescending(m => m.Count())
            .ThenBy(m => m.Key).Take(5);
        g.Cajas("08_Diferencia_modelos", "Variación de IAS en los modelos más frecuentes · 24L",
            "Diferencia de IAS (kt)", modelos.Select(m => (m.Key!,
                g.Serie("Diferencia IAS (kt) - " + m.Key, m.Select(r => r.diferenciaIAS)))).ToArray());

        return g.Terminar(("IAS a 800 ft (kt)", baja), ("IAS a 3000 ft (kt)", alta),
            ("Diferencia de IAS (kt)", delta), ("Intervalo entre muestras IAS (s)", segundos),
            ("Exceso sobre 800 ft (ft)", exceso800), ("Exceso sobre 3000 ft (ft)", exceso3000));
    }
}

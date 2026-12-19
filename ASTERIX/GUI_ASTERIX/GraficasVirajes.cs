using System;
using System.IO;
using System.Linq;
using P3;
using System.Collections.Generic;
using static GUI_ASTERIX.GraficasInforme;

namespace GUI_ASTERIX;

internal static class GraficasVirajes
{
    private static double DesdeAtot(ResultadoViraje24L r)
    {
        double segundos = r.tiempoInicioEstimado - r.plan.atot;
        return segundos < -43200 ? segundos + 86400 : segundos;
    }

    public static string Generar(IEnumerable<ResultadoViraje24L> resultados, string destino)
    {
        var g = new GraficasInforme(destino, "Virajes_24L");
        var vuelos = resultados.Where(r => string.Equals(r.plan?.pistaDespegue?.Trim(),
            "24L", StringComparison.OrdinalIgnoreCase)).ToArray();
        var a = vuelos.Where(r => r.giroDetectado).ToArray();
        if (a.Length == 0) throw new InvalidDataException("No hay virajes detectados en la pista 24L.");
        int n = a.Length;
        g.Tasa("Giro detectado en 24L", n, vuelos.Length);
        double[] Serie(string titulo, Func<ResultadoViraje24L, double> selector) => g.Serie(titulo, a.Select(selector));
        var h = Serie("Altitud QNH al inicio (ft)", r => r.altitudEstimada);
        var hf = Serie("Altitud QNH al final (ft)", r => r.altitudFinViraje);
        var d = Serie("Duración del viraje (s)", r => r.duracionViraje);
        var amplitud = Serie("Giro total (°)", r => r.giroTotal);
        var espera = g.Serie("Tiempo desde ATOT al inicio (s)", a.Select(r => DesdeAtot(r)));
        var i = Serie("HDG inicial (°)", r => r.hdgInicio);
        var m = Serie("HDG a partir de 500 ft (°)", r => r.hdg500ft);
        var f = Serie("HDG final estabilizado (°)", r => r.hdgFinal);
        var rad = Serie("Radial magnético estimado al inicio (°)", r => r.radialMagneticoBCNEstimado);
        var bcn = Serie("Distancia al DVOR BCN al inicio (NM)", r => r.distanciaBCNNM);
        Serie("Latitud inicial (°)", r => r.latitud);
        Serie("Longitud inicial (°)", r => r.longitud);
        Serie("X inicial (m)", r => r.xEstereografica);
        Serie("Y inicial (m)", r => r.yEstereografica);
        g.Serie("Altitud ganada durante el viraje (ft)", a.Select(r => r.altitudFinViraje - r.altitudEstimada));
        g.Serie("Velocidad angular media por viraje (°/s)", a.Where(r => r.duracionViraje > 0)
            .Select(r => r.giroTotal / r.duracionViraje));
        int cruces = a.Count(r => r.cruzaRadial234 == true);
        int sinCruce = a.Count(r => r.cruzaRadial234 == false);
        g.Tasa("Cruce del radial 234", cruces, n);
        g.Tasa("Sin cruce observado", sinCruce, n);
        g.Tasa("Radial sin datos", n - cruces - sinCruce, n);

        const string unidad = "aeronaves";
        var metodos = a.GroupBy(r => r.metodo).OrderByDescending(z => z.Count()).ToArray();
        g.Barras("01_Metodos", "Detección del inicio del viraje - RWY 24L", "Aeronaves (%)",
            metodos.Select(z => z.Key.Replace("POSICION", "POSICIÓN")).ToArray(),
            metodos.Select(z => g.Tasa("Método " + z.Key, z.Count(), n)).ToArray(), true);
        g.Puntos("02_Posicion_XY", "Inicio estimado del viraje - RWY 24L", "X estereográfica (m)",
            "Y estereográfica (m)", a.Select(r => (r.xEstereografica, r.yEstereografica)), true);
        g.Hist("03_Altitud_inicio", "Altitud al inicio del viraje · referencia de 500 ft QNH",
            "Altitud QNH (ft)", h, unidad, 500);
        g.Cajas("04_Altitudes", "Altitud QNH durante el viraje - RWY 24L", "Altitud QNH (ft)",
            ("Inicio", h), ("Final", hf));
        g.Hist("05_Desde_ATOT", "Tiempo desde el despegue al inicio estimado", "Tiempo desde ATOT (s)", espera, unidad);
        g.Hist("06_Duracion", "Duración del viraje - RWY 24L", "Duración (s)", d, unidad);
        g.Hist("07_Giro_total", "Variación total de rumbo - RWY 24L", "Giro total (°)", amplitud, unidad);
        g.Cajas("08_HDG", "Rumbo en tres momentos del vuelo - RWY 24L", "HDG (°)",
            ("Inicio", i), ("Desde 500 ft", m), ("Estabilizado", f));
        g.Hist("09_HDG_final", "Rumbo estabilizado después del viraje", "HDG (°)", f, unidad);
        g.Hist("10_Radial_inicio", "Radial estimado al inicio · referencia R-234",
            "Radial magnético del DVOR BCN (°)", rad, unidad, 234);
        g.Hist("11_Distancia_BCN", "Distancia al DVOR BCN al inicio del viraje", "Distancia (NM)", bcn, unidad);
        g.Puntos("12_Duracion_giro", "Duración y cambio de rumbo", "Duración (s)", "Giro total (°)",
            a.Select(r => (r.duracionViraje, r.giroTotal)));
        g.Puntos("13_Tiempo_altitud", "Tiempo y altitud al inicio del viraje", "Tiempo desde ATOT (s)",
            "Altitud QNH (ft)", a.Select(r => (DesdeAtot(r), r.altitudEstimada)));
        var modelos = a.GroupBy(r => r.plan.tipoAeronave).Where(z => z.Key != "" && z.Key != "N/A")
            .OrderByDescending(z => z.Count()).ThenBy(z => z.Key).Take(5).ToArray();
        g.Cajas("14_Altitud_modelos", "Altitud inicial por modelo · los más frecuentes de la 24L",
            "Altitud QNH (ft)", modelos.Select(z => (z.Key, g.Serie("Altitud inicial (ft) - " + z.Key,
                z.Select(r => r.altitudEstimada)))).ToArray());
        g.Cajas("15_Duracion_modelos", "Duración por modelo · los más frecuentes de la 24L",
            "Duración (s)", modelos.Select(z => (z.Key, g.Serie("Duración (s) - " + z.Key,
                z.Select(r => r.duracionViraje)))).ToArray());
        g.Tasa("HDG inicial disponible", i.Length, n);
        g.Tasa("HDG desde 500 ft disponible", m.Length, n);
        g.Tasa("HDG final disponible", f.Length, n);
        g.Tasa("Altitud inicial QNH inferior a 500 ft (descriptivo)", h.Count(v => v < 500), h.Length);
        return g.Terminar(

    ("ALTITUD INICIAL DEL VIRAJE (ft QNH)", h),

    ("ALTITUD FINAL DEL VIRAJE (ft QNH)", hf),

    ("TIEMPO DESDE ATOT HASTA EL VIRAJE (s)", espera),

    ("DURACIÓN DEL VIRAJE (s)", d),

    ("GIRO TOTAL (°)", amplitud),

    ("HDG INICIAL (°)", i),

    ("HDG A PARTIR DE 500 FT (°)", m),

    ("HDG FINAL ESTABILIZADO (°)", f),

    ("RADIAL BCN AL INICIO DEL VIRAJE (°)", rad)

);
    }
}

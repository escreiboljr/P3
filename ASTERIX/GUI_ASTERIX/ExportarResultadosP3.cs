
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace P3
{
    public static class ExportarResultadosP3
    {
        // Columnas del CSV, en el orden deseado.
        public static readonly string[] columnas =
        {
            "Precedente",
            "Seguidor",
            "ATOT precedente",
            "ATOT seguidor",

            "ToD TWR",
            "Distancia TWR NM",
            "Diferencia altitud TWR ft",

            "ToD minima TMA",
            "Distancia minima TMA NM",
            "Diferencia altitud minima TMA ft",

            "Inc Radar TWR",
            "Inc Radar TMA",
            "Perdida operativa Radar TWR",
            "Perdida operativa Radar TMA",

            "Hora paso 0,5 NM precedente",
            "Hora paso 0,5 NM seguidor",
            "Tiempo entre pasos 0,5 NM s",
            "Tiempo minimo estela TWR s",

            "Min distancia estela TWR NM",
            "Inc Estela TWR distancia",
            "Inc Estela TWR tiempo",

            "Min distancia estela TMA NM",
            "Inc Estela TMA distancia",

            "Perdida operativa Estela TWR",
            "Perdida operativa Estela TMA",

            "Inc LoA",
            "Min distancia LoA NM",
            "Misma agrupacion SID",

            "Estela precedente",
            "Estela seguidor",

            "Clasificacion LoA precedente",
            "Clasificacion LoA seguidor",

            "SID precedente",
            "SID seguidor",
            "Grupo SID precedente",
            "Grupo SID seguidor",

            "Modelo precedente",
            "Modelo seguidor",


            "Runway DEP",
            "Estado TWR",
            "Estado TMA",
            "Estado separacion",

            "Inc Estela TWR total",
            "Numero incumplimientos",
            "Numero perdidas operativas",
            "Hora salida TMA precedente",
            "Motivo salida TMA precedente",
            "Hora salida TMA seguidor",
            "Motivo salida TMA seguidor",

            "Horizontal TMA instantes comparados",
            "Horizontal TMA primera comparacion",
            "Horizontal TMA ultima comparacion",
            "Horizontal TMA duracion observada s",
            "Horizontal TMA hueco maximo s",
            "Horizontal TMA huecos superiores a 12,5 s",
            "Horizontal TMA estado cobertura",

            "Operativa TMA instantes comparados",
            "Operativa TMA primera comparacion",
            "Operativa TMA ultima comparacion",
            "Operativa TMA duracion observada s",
            "Operativa TMA hueco maximo s",
            "Operativa TMA huecos superiores a 12,5 s",
            "Operativa TMA estado cobertura",
            "Hora primera perdida operativa Radar TMA",
            "Distancia primera perdida operativa Radar TMA NM",
            "Diferencia altitud primera perdida operativa Radar TMA ft",

            "Hora primera perdida operativa Estela TMA",
            "Distancia primera perdida operativa Estela TMA NM",
            "Diferencia altitud primera perdida operativa Estela TMA ft",
            "Referencia diferencias verticales"

        };

        public static void Exportar(
            string ruta,
            IEnumerable<Dictionary<string, string>> filas)
        {
            using (StreamWriter escritor = new StreamWriter(
                ruta, false, new UTF8Encoding(true)))
            {
                // Encabezados
                escritor.WriteLine(string.Join(
                    ";", columnas.Select(Escapar)));

                foreach (Dictionary<string, string> fila in filas)
                {
                    List<string> valores = new List<string>();

                    foreach (string columna in columnas)
                    {
                        string valor;

                        if (!fila.TryGetValue(columna, out valor))
                            valor = "N/A";

                        valores.Add(Escapar(valor));
                    }

                    escritor.WriteLine(
                        string.Join(";", valores));
                }
            }
        }

        // Escapar caracteres especiales de CSV
        private static string Escapar(string valor)
        {
            valor = valor ?? "";

            if (valor.Contains(";") ||
                valor.Contains("\"") ||
                valor.Contains("\n") ||
                valor.Contains("\r"))
            {
                return "\"" + valor.Replace("\"", "\"\"") + "\"";
            }

            return valor;
        }

        public static string Numero(double valor, int decimales = 3)
        {
            if (!double.IsFinite(valor))
                return "N/A";

            return valor.ToString(
                "F" + decimales,
                CultureInfo.GetCultureInfo("es-ES"));
        }

        public static string Hora(double segundos)
        {
            if (!double.IsFinite(segundos) || segundos < 0)
                return "N/A";

            return TimeSpan.FromSeconds(segundos)
                .ToString(@"hh\:mm\:ss\.fff");
        }

        public static string Indicador(bool? valor)
        {
            if (!valor.HasValue)
                return "N/A";

            return valor.Value ? "True" : "False";
        }

        public static string Texto(string valor)
        {
            return string.IsNullOrWhiteSpace(valor)
                ? "N/A"
                : valor.Trim();
        }
    }
}

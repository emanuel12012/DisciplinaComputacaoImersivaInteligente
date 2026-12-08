using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// Grava cada partida em arquivos para a análise do mestrado:
///   <persistentDataPath>/Telemetria/partidas.csv   (uma linha por partida)
///   <persistentDataPath>/Telemetria/partidas.jsonl (um objeto JSON por linha)
/// No Quest: /sdcard/Android/data/<pacote>/files/Telemetria/. No PC/Editor: Application.persistentDataPath.
/// Tempo real e tempo com penalidade ficam em colunas separadas.
public static class TelemetriaExportador
{
    [Serializable]
    private class RegistroPartida
    {
        public string idPartida;
        public int seed;
        public string dataHora;
        public string status;                     // concluida | abandonada
        public string dificuldade;
        public float tempoRealSegundos;           // cronômetro real (sem penalidade)
        public int dicasUsadas;
        public float penalidadeTotalSegundos;
        public float tempoComPenalidadeSegundos;  // tempo real + penalidades
        public float hesitacaoSegundos;
        public int becosSemSaida;                 // becos DISTINTOS em que o jogador entrou
        public int entradasEmBecos;               // total de entradas (conta repetições)
        public int becosVisitadosComPista;        // dos distintos, quantos tinham placa (visita necessária)
        public int becosNoMapa;                   // estrutura do mapa
        public int errosSenha;
        public int puxadasSemEnergia;
        public string origemMapa;
        public string origemCharada;
    }

    private const string Cabecalho =
        "dataHora,status,dificuldade,tempoRealSegundos,dicasUsadas,penalidadeTotalSegundos,tempoComPenalidadeSegundos," +
        "hesitacaoSegundos,becosSemSaida,errosSenha,puxadasSemEnergia,origemMapa,origemCharada," +
        "idPartida,seed,entradasEmBecos,becosVisitadosComPista,becosNoMapa";

    public static string Pasta { get { return Path.Combine(Application.persistentDataPath, "Telemetria"); } }

    public static void Exportar(TelemetriaManager t, string status)
    {
        if (t == null) return;

        try
        {
            RegistroPartida r = new RegistroPartida
            {
                idPartida = t.idPartida,
                seed = t.seedAtual,
                dataHora = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                status = status,
                dificuldade = t.dificuldadeAtual,
                tempoRealSegundos = Arredondar(t.tempoTotalSegundos),
                dicasUsadas = t.dicasUsadas,
                penalidadeTotalSegundos = Arredondar(t.penalidadeTotalSegundos),
                tempoComPenalidadeSegundos = Arredondar(t.tempoTotalSegundos + t.penalidadeTotalSegundos),
                hesitacaoSegundos = Arredondar(t.tempoParadoSegundos),
                becosSemSaida = t.becosSemSaidaVisitados,
                entradasEmBecos = t.entradasEmBecos,
                becosVisitadosComPista = t.becosVisitadosComPista,
                becosNoMapa = t.becosNoMapa,
                errosSenha = t.errosCharada,
                puxadasSemEnergia = t.puxadasSemEnergia,
                origemMapa = t.origemMapa,
                origemCharada = t.origemCharada
            };

            Directory.CreateDirectory(Pasta);
            UTF8Encoding utf8 = new UTF8Encoding(false);

            string csv = Path.Combine(Pasta, "partidas.csv");

            CultureInfo ci = CultureInfo.InvariantCulture;
            string linha = string.Join(",", new[]
            {
                r.dataHora, r.status, r.dificuldade,
                r.tempoRealSegundos.ToString("0.0", ci), r.dicasUsadas.ToString(ci),
                r.penalidadeTotalSegundos.ToString("0.0", ci), r.tempoComPenalidadeSegundos.ToString("0.0", ci),
                r.hesitacaoSegundos.ToString("0.0", ci), r.becosSemSaida.ToString(ci), r.errosSenha.ToString(ci),
                r.puxadasSemEnergia.ToString(ci), Limpar(r.origemMapa), Limpar(r.origemCharada),
                r.idPartida, r.seed.ToString(ci), r.entradasEmBecos.ToString(ci), r.becosVisitadosComPista.ToString(ci), r.becosNoMapa.ToString(ci)
            });
            LogGeracao.AcrescentarCsv(csv, Cabecalho, linha);   // arquivo no formato antigo é preservado com outro nome
            File.AppendAllText(Path.Combine(Pasta, "partidas.jsonl"), JsonUtility.ToJson(r) + "\n", utf8);

            Debug.Log($"[Telemetria] Partida exportada ({status}) em {Pasta}");
        }
        catch (Exception e)
        {
            // Falha de disco nunca pode interromper o jogo.
            Debug.LogWarning($"[Telemetria] Não foi possível exportar a partida: {e.Message}");
        }
    }

    private static float Arredondar(float v) { return Mathf.Round(v * 10f) / 10f; }
    private static string Limpar(string s) { return string.IsNullOrEmpty(s) ? "-" : s.Replace(",", ";"); }
}

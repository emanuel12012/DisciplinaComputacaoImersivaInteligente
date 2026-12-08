using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Registro completo das gerações de labirinto (jogo e lote experimental) e métricas estruturais.
// As mesmas funções medem LLM, condição aleatória e fallback: a comparação usa uma régua só.

/// Indicadores de um mapa, medidos no grafo de salas (células ímpares) da matriz 0/1.
[Serializable]
public class MetricasMapa
{
    public bool medido;
    public bool conectado;            // todas as salas alcançáveis a partir da entrada
    public bool saidaAlcancavel;
    public int salas, salasAlcancaveis, componentes, passagens, horizontais, verticais;
    public int caminhoSalas = -1;     // menor caminho entrada -> saída, em salas (-1 = não há)
    public int becos;                 // salas de grau 1 (inclui entrada/saída: é a conta usada no filtro)
    public int becosExcetoExtremos;   // sem contar entrada e saída: é a conta usada na telemetria do jogador
    public int bifurcacoes;           // salas de grau >= 3
    public int lacos;                 // ciclos independentes
    public int maiorReta;

    public static MetricasMapa Medir(string[] mapa)
    {
        MetricasMapa m = new MetricasMapa();
        if (mapa == null || mapa.Length < 5) return m;

        int n = mapa.Length, r = (n - 1) / 2, total = r * r;
        List<int>[] viz = new List<int>[total];
        for (int i = 0; i < total; i++) viz[i] = new List<int>();

        for (int y = 0; y < r; y++)
            for (int x = 0; x < r; x++)
            {
                int a = y * r + x;
                if (x + 1 < r && mapa[2 * y + 1][2 * x + 2] == '0') { viz[a].Add(a + 1); viz[a + 1].Add(a); m.horizontais++; }
                if (y + 1 < r && mapa[2 * y + 2][2 * x + 1] == '0') { viz[a].Add(a + r); viz[a + r].Add(a); m.verticais++; }
            }

        m.medido = true;
        m.salas = total;
        m.passagens = m.horizontais + m.verticais;

        int[] dist = new int[total];
        for (int i = 0; i < total; i++) dist[i] = -1;
        for (int inicio = 0; inicio < total; inicio++)
        {
            if (dist[inicio] >= 0) continue;
            m.componentes++;
            int alcancadas = 0;
            Queue<int> fila = new Queue<int>();
            fila.Enqueue(inicio); dist[inicio] = 0;
            while (fila.Count > 0)
            {
                int u = fila.Dequeue();
                alcancadas++;
                foreach (int v in viz[u]) if (dist[v] < 0) { dist[v] = dist[u] + 1; fila.Enqueue(v); }
            }
            if (inicio == 0)
            {
                m.salasAlcancaveis = alcancadas;
                m.saidaAlcancavel = dist[total - 1] >= 0;
                if (m.saidaAlcancavel) m.caminhoSalas = dist[total - 1] + 1;
            }
        }

        m.conectado = m.componentes == 1;
        m.lacos = m.passagens - total + m.componentes;

        for (int i = 0; i < total; i++)
        {
            if (viz[i].Count == 1)
            {
                m.becos++;
                if (i != 0 && i != total - 1) m.becosExcetoExtremos++;
            }
            if (viz[i].Count >= 3) m.bifurcacoes++;
        }

        for (int y = 0; y < r; y++)
            for (int x = 0, seq = 0; x + 1 < r; x++)
            {
                seq = mapa[2 * y + 1][2 * x + 2] == '0' ? seq + 1 : 0;
                m.maiorReta = Math.Max(m.maiorReta, seq);
            }
        for (int x = 0; x < r; x++)
            for (int y = 0, seq = 0; y + 1 < r; y++)
            {
                seq = mapa[2 * y + 2][2 * x + 1] == '0' ? seq + 1 : 0;
                m.maiorReta = Math.Max(m.maiorReta, seq);
            }

        return m;
    }
}

[Serializable]
public class RegistroTentativa
{
    public int numero;
    public int seedRequisicao;          // seed enviada ao Ollama (LLM) ou do sorteio (aleatório)
    public string prompt = "";
    public string correcaoEnviada = "";
    public int httpCodigo;
    public float tempoHttpMs, tempoOllamaMs, tempoCargaMs;   // http inclui a carga do modelo
    public int tokens;
    public string doneReason = "";
    public string erro = "";
    public bool falhaComunicacao;
    public string propostaBruta = "";   // resposta do modelo ANTES de qualquer tratamento do C#

    // Solicitadas = o que a proposta pediu. Abertas = o que foi executado dela. O resto é do C#.
    public int kPareado;                // k herdado do LLM (só na condição aleatória)
    public int passagensSolicitadas;
    public int passagensAbertas;        // árvore + laços
    public int passagensArvore, passagensLaco, passagensIgnoradas;
    public int passagensCompletadasCS;
    public int tuneisRecebidos, tuneisDistintos, tuneisCopiadosDoExemplo;
    public float cobertura;             // passagens de árvore da proposta / (salas - 1)

    public bool aprovado;               // resultado do filtro
    public string motivo = "";
    public string[] mapaBruto;          // só o que a proposta abriu, antes de o C# completar
    public string[] mapaCandidato;      // depois de completado, antes do veredito do filtro
    public MetricasMapa metBruto = new MetricasMapa();
    public MetricasMapa metCandidato = new MetricasMapa();
}

[Serializable]
public class RegistroGeracao
{
    public string idGeracao = "";
    public string dataHora = "";        // só identificação do registro: nunca entra na geração
    public string contexto = "jogo";    // jogo | lote
    public string condicao = "LLM";     // LLM | aleatorio_letras | aleatorio_posicoes
    public int seed;
    public string dificuldade = "";
    public int dimensao;
    public string modelo = "";
    public float temperatura;
    public int numCtx;
    public int limiteTentativas;
    public int passagensPedidasMin, passagensPedidasMax;   // o que o PROMPT pede
    public float tempoGeracaoMs;        // do mapa (todas as tentativas, inclui filtro)
    public float tempoDescontadoMs;     // descarga/carga forçada no lote, já fora de tempoGeracaoMs
    public float tempoCharadaMs;        // no lote com estado limpo inclui a carga do modelo
    public int numeroTentativas;
    public string desfecho = "";        // aceito | fallback_rejeicao | fallback_comunicacao | fallback_forcado | fallback_construcao
    public int tentativaAceita;         // 0 = nenhuma
    public bool parValido = true;       // aleatório: o LLM forneceu k na 1ª tentativa
    public string senha = "";
    public string[] pistas;
    public string charadaBruta = "";
    public string charadaFinal = "";
    public string charadaOrigem = "local";
    public string[] mapaFinal;          // o que o jogador percorre (inclui fallback)
    public MetricasMapa metFinal = new MetricasMapa();
    public List<RegistroTentativa> tentativas = new List<RegistroTentativa>();

    public RegistroTentativa Primeira() { return tentativas.Count > 0 ? tentativas[0] : null; }
    public RegistroTentativa Ultima() { return tentativas.Count > 0 ? tentativas[tentativas.Count - 1] : null; }
}

public static class LogGeracao
{
    public static readonly CultureInfo CI = CultureInfo.InvariantCulture;
    public static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    public static string N(float v) { return v.ToString("0.###", CI); }
    public static string N(int v) { return v.ToString(CI); }
    public static string B(bool v) { return v ? "1" : "0"; }

    public static string Q(string s)
    {
        s = (s ?? "").Replace("\r", "").Replace("\n", "\\n");
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    public static string Mapa(string[] m) { return m == null ? "" : string.Join("/", m); }

    private const string ColMet =
        "conectado,saidaAlcancavel,salasAlcancaveis,componentes,passagens,horizontais,verticais,caminhoSalas,becos,becosExcetoExtremos,bifurcacoes,lacos,maiorReta";

    public static string CabecalhoMetricas(string prefixo)
    {
        return prefixo + ColMet.Replace(",", "," + prefixo);
    }

    // Mapa não medido (proposta ilegível) fica VAZIO na tabela, nunca zero.
    public static string LinhaMetricas(MetricasMapa m)
    {
        if (m == null || !m.medido) return new string(',', ColMet.Split(',').Length - 1);
        return string.Join(",", new[]
        {
            B(m.conectado), B(m.saidaAlcancavel), N(m.salasAlcancaveis), N(m.componentes), N(m.passagens), N(m.horizontais),
            N(m.verticais), m.caminhoSalas < 0 ? "" : N(m.caminhoSalas), N(m.becos), N(m.becosExcetoExtremos),
            N(m.bifurcacoes), N(m.lacos), N(m.maiorReta)
        });
    }

    public static readonly string CabecalhoGeracoes =
        "idGeracao,dataHora,contexto,condicao,seed,dificuldade,dimensao,modelo,temperatura,numCtx,limiteTentativas,numeroTentativas," +
        "desfecho,tentativaAceita,aprovadoT1,parValido,tempoGeracaoMs,tempoDescontadoMs,tempoCharadaMs,passagensPedidasMin,passagensPedidasMax," +
        "kPareadoT1,solicitadasT1,abertasT1,ignoradasT1,completadasCsT1,coberturaT1,motivoT1," +
        CabecalhoMetricas("brutoT1_") + "," + CabecalhoMetricas("candidatoT1_") + "," + CabecalhoMetricas("final_") +
        ",senha,pistas,charadaOrigem,charadaBruta,charadaFinal,propostaBrutaT1,propostaBrutaUltima,mapaBrutoT1,mapaCandidatoT1,mapaFinal";

    public static string LinhaGeracao(RegistroGeracao g)
    {
        RegistroTentativa t = g.Primeira() ?? new RegistroTentativa();
        RegistroTentativa u = g.Ultima() ?? t;
        return string.Join(",", new[]
        {
            Q(g.idGeracao), Q(g.dataHora), g.contexto, g.condicao, N(g.seed), g.dificuldade, N(g.dimensao), Q(g.modelo), N(g.temperatura), N(g.numCtx),
            N(g.limiteTentativas), N(g.numeroTentativas), g.desfecho, N(g.tentativaAceita), B(t.aprovado), B(g.parValido),
            N(g.tempoGeracaoMs), N(g.tempoDescontadoMs), N(g.tempoCharadaMs), N(g.passagensPedidasMin), N(g.passagensPedidasMax),
            N(t.kPareado), N(t.passagensSolicitadas), N(t.passagensAbertas), N(t.passagensIgnoradas), N(t.passagensCompletadasCS), N(t.cobertura), Q(t.motivo),
            LinhaMetricas(t.metBruto), LinhaMetricas(t.metCandidato), LinhaMetricas(g.metFinal),
            Q(g.senha), Q(g.pistas == null ? "" : string.Join(" ", g.pistas)), g.charadaOrigem, Q(g.charadaBruta), Q(g.charadaFinal),
            Q(t.propostaBruta), Q(u.propostaBruta), Q(Mapa(t.mapaBruto)), Q(Mapa(t.mapaCandidato)), Q(Mapa(g.mapaFinal))
        });
    }

    public static readonly string CabecalhoTentativas =
        "idGeracao,condicao,seed,dificuldade,tentativa,seedRequisicao,httpCodigo,tempoHttpMs,tempoOllamaMs,tempoCargaMs,tokens,doneReason,erro,falhaComunicacao," +
        "kPareado,solicitadas,abertas,arvore,lacosProposta,ignoradas,completadasCs,cobertura,tuneisRecebidos,tuneisDistintos,tuneisCopiados,aprovado,motivo," +
        CabecalhoMetricas("bruto_") + "," + CabecalhoMetricas("candidato_") + ",correcaoEnviada,prompt,propostaBruta,mapaBruto,mapaCandidato";

    public static string LinhaTentativa(RegistroGeracao g, RegistroTentativa t)
    {
        return string.Join(",", new[]
        {
            Q(g.idGeracao), g.condicao, N(g.seed), g.dificuldade, N(t.numero), N(t.seedRequisicao), N(t.httpCodigo), N(t.tempoHttpMs), N(t.tempoOllamaMs), N(t.tempoCargaMs),
            N(t.tokens), t.doneReason, Q(t.erro), B(t.falhaComunicacao), N(t.kPareado), N(t.passagensSolicitadas), N(t.passagensAbertas), N(t.passagensArvore),
            N(t.passagensLaco), N(t.passagensIgnoradas), N(t.passagensCompletadasCS), N(t.cobertura), N(t.tuneisRecebidos), N(t.tuneisDistintos),
            N(t.tuneisCopiadosDoExemplo), B(t.aprovado), Q(t.motivo), LinhaMetricas(t.metBruto), LinhaMetricas(t.metCandidato),
            Q(t.correcaoEnviada), Q(t.prompt), Q(t.propostaBruta), Q(Mapa(t.mapaBruto)), Q(Mapa(t.mapaCandidato))
        });
    }

    /// Acrescenta uma linha; se o arquivo existente tem outro cabeçalho, ele é preservado com outro nome.
    public static void AcrescentarCsv(string caminho, string cabecalho, string linha)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(caminho));

        if (File.Exists(caminho))
        {
            string atual;
            using (StreamReader sr = new StreamReader(caminho, Utf8)) atual = sr.ReadLine();
            if (atual != cabecalho)
                File.Move(caminho, Path.Combine(Path.GetDirectoryName(caminho),
                    Path.GetFileNameWithoutExtension(caminho) + "_formato_antigo_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CI) + ".csv"));
        }

        if (!File.Exists(caminho)) File.WriteAllText(caminho, cabecalho + "\n", Utf8);
        File.AppendAllText(caminho, linha + "\n", Utf8);
    }

    public static void Salvar(RegistroGeracao g, string pasta)
    {
        try
        {
            Directory.CreateDirectory(pasta);
            AcrescentarCsv(Path.Combine(pasta, "geracoes.csv"), CabecalhoGeracoes, LinhaGeracao(g));
            foreach (RegistroTentativa t in g.tentativas)
                AcrescentarCsv(Path.Combine(pasta, "tentativas.csv"), CabecalhoTentativas, LinhaTentativa(g, t));
            File.AppendAllText(Path.Combine(pasta, "geracoes.jsonl"), JsonUtility.ToJson(g) + "\n", Utf8);
        }
        catch (Exception e)
        {
            // Falha de disco nunca pode interromper o jogo.
            Debug.LogWarning($"[LogGeracao] Não foi possível gravar a geração: {e.Message}");
        }
    }
}

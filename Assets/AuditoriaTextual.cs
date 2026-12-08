using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

/// Valores reais da partida, congelados no fim dela.
[Serializable]
public class FatosPartida
{
    public string idPartida = "";
    public int seed;
    public string dificuldade = "";
    public float tempoRealSegundos, tempoComPenalidadeSegundos, penalidadeSegundos, hesitacaoSegundos;
    public int dicas, becos, erros, alavanca;
}

[Serializable]
public class AfirmacaoNumerica
{
    public string trecho;
    public string metrica;   // tempo, dicas, becos, erros, alavanca, hesitacao, penalidade, sem_referencia
    public float citado;
    public string real;
    public bool fiel;
}

[Serializable]
public class ResultadoAuditoria
{
    public string status;    // FIEL | ALUCINACAO_NUMERICA | SEM_NUMEROS | SEM_RESPOSTA
    public List<AfirmacaoNumerica> afirmacoes = new List<AfirmacaoNumerica>();

    public string Detalhe()
    {
        List<string> p = new List<string>();
        foreach (AfirmacaoNumerica a in afirmacoes)
            p.Add($"{a.metrica}: citado {LogGeracao.N(a.citado)}, real {a.real} ({(a.fiel ? "ok" : "DIVERGE")})");
        return string.Join(" | ", p.ToArray());
    }
}

/// <summary>
/// Confere os números de um comentário (algarismos, por extenso e negações: "nenhuma dica", "sem becos")
/// com os valores da telemetria. É regra fixa em C#, sem IA. Só audita NÚMEROS: adjetivos como
/// "rápido" ou "muitas dicas" não são avaliados.
/// </summary>
public static class AuditoriaTextual
{
    private static readonly Dictionary<string, int> Extenso = new Dictionary<string, int>
    {
        {"zero",0},{"dois",2},{"duas",2},{"tres",3},{"quatro",4},{"cinco",5},{"seis",6},{"sete",7},{"oito",8},{"nove",9},{"dez",10},
        {"onze",11},{"doze",12},{"treze",13},{"quatorze",14},{"catorze",14},{"quinze",15},{"dezesseis",16},{"dezessete",17},{"dezoito",18},{"dezenove",19},
        {"vinte",20},{"trinta",30},{"quarenta",40},{"cinquenta",50},{"sessenta",60},{"setenta",70},{"oitenta",80},{"noventa",90},{"cem",100}
    };

    private const string Nomes = @"(?:dicas?|becos?|erros?|senhas?|tentativas?|puxadas?|vez(?:es)?|minutos?|segundos?)\b";

    private static readonly string[] Categorias = { "dicas", "becos", "erros", "alavanca", "hesitacao", "penalidade" };
    private static readonly Regex[] PadroesCategoria =
    {
        new Regex(@"\bdicas?\b|\btotem\b|\bajudas?\b"),
        new Regex(@"\bbecos?\b"),
        new Regex(@"\berros?\b|\berr(?:ou|ar|ad[oa]s?)\b|\bsenhas?\b|\bteclado\b|\btentativas?\b"),
        new Regex(@"\balavancas?\b|\bpux\w+"),
        new Regex(@"\bparad[oa]s?\b|\bhesit\w+|\bimovel\b"),
        new Regex(@"\bpenali\w+")
    };

    private static readonly Regex PadraoDuracao = new Regex(
        @"(?<m>\d+)\s*(?:minutos?|min)\b(?:\s*(?:e|,)?\s*(?<s>\d+)\s*(?:segundos?|seg|s)\b)?" +
        @"|(?<m>\d+)\s*m\s*(?<s>\d+)\s*s?\b|\b(?<m>\d+):(?<s>\d\d)\b|(?<m>\d+)m\b" +
        @"|(?<s>\d+(?:[.,]\d+)?)\s*(?:segundos?|seg|s)\b");

    public static ResultadoAuditoria Auditar(string texto, FatosPartida f)
    {
        ResultadoAuditoria res = new ResultadoAuditoria();
        string t = NumerosPorExtenso(Normalizar(texto));

        // 1) durações; depois de lidas viram espaço, para o mesmo número não ser contado duas vezes
        char[] resto = t.ToCharArray();
        foreach (Match x in PadraoDuracao.Matches(t))
        {
            bool soMinutos = !x.Groups["s"].Success;
            float seg = (x.Groups["m"].Success ? 60f * Num(x.Groups["m"].Value) : 0f) + (soMinutos ? 0f : Num(x.Groups["s"].Value));
            AvaliarDuracao(res, x.Value.Trim(), seg, soMinutos, MaisProxima(t, x.Index, x.Length, 4), f);
            for (int i = x.Index; i < x.Index + x.Length; i++) resto[i] = ' ';
        }
        t = new string(resto);

        // 2) quantidades (ordinais como "1º" não contam)
        foreach (Match x in Regex.Matches(t, @"(?<![\d.,])(\d+(?:[.,]\d+)?)(?![\d])(\s*%)?(?!\s*[ºª°])"))
        {
            float v = Num(x.Groups[1].Value);
            string cat = x.Groups[2].Success ? null : MaisProxima(t, x.Index, x.Length, 0);
            bool contavel = cat == "dicas" || cat == "becos" || cat == "erros" || cat == "alavanca";
            int real = cat == "dicas" ? f.dicas : cat == "becos" ? f.becos : cat == "erros" ? f.erros : f.alavanca;

            res.afirmacoes.Add(new AfirmacaoNumerica
            {
                trecho = x.Value, metrica = contavel ? cat : "sem_referencia", citado = v,
                real = contavel ? LogGeracao.N(real) : "-", fiel = contavel && Mathf.Approximately(v, real)
            });
        }

        res.status = res.afirmacoes.Count == 0 ? "SEM_NUMEROS"
                   : res.afirmacoes.TrueForAll(a => a.fiel) ? "FIEL" : "ALUCINACAO_NUMERICA";
        return res;
    }

    private static void AvaliarDuracao(ResultadoAuditoria res, string trecho, float seg, bool soMinutos, string cat, FatosPartida f)
    {
        // Tolerância de 1 s (arredondamento); "2 minutos" sem segundos vale truncado ou arredondado.
        Func<float, bool> bate = r => soMinutos
            ? Mathf.Floor(r / 60f) * 60f == seg || Mathf.Round(r / 60f) * 60f == seg
            : Mathf.Abs(r - seg) <= 1f;

        string metrica = cat ?? "tempo";
        bool ok;
        string valor;
        if (metrica == "hesitacao") { ok = bate(f.hesitacaoSegundos); valor = LogGeracao.N(f.hesitacaoSegundos) + "s"; }
        else if (metrica == "penalidade") { ok = bate(f.penalidadeSegundos); valor = LogGeracao.N(f.penalidadeSegundos) + "s"; }
        else
        {
            ok = bate(f.tempoRealSegundos) || bate(f.tempoComPenalidadeSegundos);
            valor = LogGeracao.N(f.tempoRealSegundos) + "s (com penalidade " + LogGeracao.N(f.tempoComPenalidadeSegundos) + "s)";
        }
        res.afirmacoes.Add(new AfirmacaoNumerica { trecho = trecho, metrica = metrica, citado = seg, real = valor, fiel = ok });
    }

    private static float Num(string s)
    {
        float v;
        return float.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float, LogGeracao.CI, out v) ? v : -1f;
    }

    // Categoria cuja palavra-chave está mais perto do número, na mesma frase. Vírgula e dois-pontos
    // pesam (separam enumerações); em empate vale a palavra depois do número ("3 dicas").
    private static string MaisProxima(string t, int pos, int tam, int primeira)
    {
        char[] fins = { '.', '!', '?', ';', '\n' };
        int ini = (pos > 0 ? t.LastIndexOfAny(fins, pos - 1) : -1) + 1;
        int fim = t.IndexOfAny(fins, pos);
        if (fim < 0) fim = t.Length;

        string melhor = null;
        int melhorDist = int.MaxValue;

        for (int c = primeira; c < Categorias.Length; c++)
            foreach (Match m in PadroesCategoria[c].Matches(t))
            {
                if (m.Index < ini || m.Index >= fim) continue;
                bool depois = m.Index >= pos;
                int a = depois ? pos + tam : m.Index + m.Length;
                int b = depois ? m.Index : pos;
                int dist = Math.Max(0, b - a) + (depois ? 0 : 2);
                for (int i = a; i < b; i++) if (t[i] == ',' || t[i] == ':') dist += 40;
                if (dist < melhorDist) { melhorDist = dist; melhor = Categorias[c]; }
            }
        return melhor;
    }

    // Minúsculas e sem acento, preservando º/ª (FormD não os altera).
    private static string Normalizar(string s)
    {
        StringBuilder sb = new StringBuilder();
        foreach (char c in (s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    private static string NumerosPorExtenso(string t)
    {
        // Negações viram zero explícito.
        t = Regex.Replace(t, @"\b(?:nem\s+(?:sequer\s+|mesmo\s+)?(?:um|uma)|nenhuma?)(?:\s+(?:so|unic[oa]))?(?=\s+" + Nomes + ")", "0");
        t = Regex.Replace(t, @"\bsem\s+(?:(?:pedir|usar|cometer|visitar|entrar\s+em|cair\s+em|precisar\s+de)\s+)?(?:qualquer\s+|nenhuma?\s+|0\s+)?(?=(?:dicas?|becos?|erros?)\b)", "0 ");
        t = Regex.Replace(t, @"\bsem\s+errar\b", "0 erros");
        t = Regex.Replace(t, @"\b(?:nao|nunca)\s+(?:pediu|usou|visitou|cometeu)\s+(?:nenhuma?\s+|0\s+)?(?=(?:dicas?|becos?|erros?)\b)", "0 ");

        // "trinta e dois" -> 32; depois as palavras soltas.
        t = Regex.Replace(t, @"\b(vinte|trinta|quarenta|cinquenta|sessenta|setenta|oitenta|noventa)\s+e\s+(um|uma|dois|duas|tres|quatro|cinco|seis|sete|oito|nove)\b",
            m => (Extenso[m.Groups[1].Value] + (m.Groups[2].Value.StartsWith("um") ? 1 : Extenso[m.Groups[2].Value])).ToString());
        t = Regex.Replace(t, @"\b[a-z]+\b", m => Extenso.ContainsKey(m.Value) ? Extenso[m.Value].ToString() : m.Value);

        // "um/uma" só é número quando conta algo da telemetria; "uma vez" só com verbo de contagem seria ambíguo, e é contado.
        return Regex.Replace(t, @"\b(?:um|uma)(?=\s+(?:unic[oa]\s+)?" + Nomes + ")", "1");
    }

    // ------------------------------------------------------------------ log

    [Serializable]
    private class RegistroComentario
    {
        public FatosPartida fatos;
        public string prompt, respostaBruta, textoAvaliado, motivoRejeicao, textoExibido, origemExibido;
        public ResultadoAuditoria auditoriaIA, auditoriaExibido;
    }

    private const string Cabecalho =
        "idPartida,seed,dificuldade,tempoReal,tempoComPenalidade,dicas,becos,erros,alavanca,hesitacao,penalidade," +
        "origemExibido,statusIA,detalheIA,motivoRejeicao,statusExibido,detalheExibido,respostaBrutaIA,textoExibido";

    /// Audita a resposta CRUA da IA (mesmo a rejeitada pelo filtro) e o texto que o jogador viu.
    public static void Registrar(FatosPartida f, string prompt, string respostaBruta, string candidato, string motivoRejeicao, string exibido, bool daIA)
    {
        try
        {
            ResultadoAuditoria ia = string.IsNullOrWhiteSpace(respostaBruta)
                ? new ResultadoAuditoria { status = "SEM_RESPOSTA" }
                : Auditar(respostaBruta, f);
            ResultadoAuditoria ex = Auditar(exibido, f);
            string pasta = TelemetriaExportador.Pasta;

            LogGeracao.AcrescentarCsv(Path.Combine(pasta, "comentarios.csv"), Cabecalho, string.Join(",", new[]
            {
                f.idPartida, LogGeracao.N(f.seed), f.dificuldade, LogGeracao.N(f.tempoRealSegundos), LogGeracao.N(f.tempoComPenalidadeSegundos),
                LogGeracao.N(f.dicas), LogGeracao.N(f.becos), LogGeracao.N(f.erros), LogGeracao.N(f.alavanca),
                LogGeracao.N(f.hesitacaoSegundos), LogGeracao.N(f.penalidadeSegundos),
                daIA ? "IA" : "local", ia.status, LogGeracao.Q(ia.Detalhe()), LogGeracao.Q(motivoRejeicao), ex.status, LogGeracao.Q(ex.Detalhe()),
                LogGeracao.Q(respostaBruta), LogGeracao.Q(exibido)
            }));

            RegistroComentario r = new RegistroComentario
            {
                fatos = f, prompt = prompt, respostaBruta = respostaBruta, textoAvaliado = candidato, motivoRejeicao = motivoRejeicao,
                textoExibido = exibido, origemExibido = daIA ? "IA" : "local", auditoriaIA = ia, auditoriaExibido = ex
            };
            File.AppendAllText(Path.Combine(pasta, "comentarios.jsonl"), JsonUtility.ToJson(r) + "\n", LogGeracao.Utf8);
            Debug.Log($"[Auditoria] Comentário exibido: {ex.status} {ex.Detalhe()} | IA crua: {ia.status} {ia.Detalhe()}");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Auditoria] Falha ao auditar o comentário: {e.Message}");
        }
    }
}

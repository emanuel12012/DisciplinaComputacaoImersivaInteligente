// Ferramenta EXCLUSIVA DE EDITOR (pasta Assets/Editor: não entra no build Android nem PC).
// Executa gerações reais em sequência pelo método público OllamaMazeManager.SolicitarNovoLabirinto,
// ou seja, pelo mesmo fluxo do jogo (narrativa, pedido ao Ollama, túneis, DungeonGrid, segunda
// tentativa e fallback). Não gera nada sozinha: só escolhe a seed (Random.InitState), escuta os
// registros do Console e mede o mapa FINAL que o DungeonGrid construiu.
// Resultados: <projeto>/ResultadosTestes/... (fora de Assets).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

public static class BateriaLabirintos
{
    [Serializable]
    public class Tentativa
    {
        public int numero;
        public float tempoHttp = -1f;
        public int httpCodigo = 200;
        public string done = "";
        public int tokens;
        public string respostaBruta = "";
        public bool aprovado;
        public string motivo = "";
        public string correcaoEnviada = "";
        public string resumo = "";
        public int tuneisRecebidos, tuneisDistintos, tuneisCopiados, letras, letrasUsadas, letrasIgnoradas;
        public int escavadasIA, lacosIA, completadasCS;
        public float cobertura;
    }

    [Serializable]
    public class Geracao
    {
        public string rotulo, dificuldade;
        public int indice, seedInit, seed, dimensao;
        public string origem = "";           // IA_t1, IA_t2, fallback
        public float tempoTotal, tempoNarrativa, tempoFallback = -1f, momentoInicio;
        public bool erroJson;
        public List<Tentativa> tentativas = new List<Tentativa>();
        // métricas do mapa final (grafo de salas)
        public int salas, salasAcessiveis, horizontais, verticais, becos, becosExcetoExtremos, bifurcacoes;
        public int retasLongas, maiorReta, caminhosAlternativos, caminhoSalas, caminhoCelulas;
        public int bifurcacoesNoCaminho, salasForaDoCaminho, celulasAnomalas;
        public float proporcaoH, profundidadeMediaBecos; public int profundidadeMaxBecos;
        public string posicoesBifurcacoesNoCaminho = "";
        public string[] mapa;
        public List<string> logs = new List<string>();
    }

    static readonly Queue<KeyValuePair<string, int>> fila = new Queue<KeyValuePair<string, int>>();
    static Geracao atual;
    static Tentativa tentativaAtual;
    static string rotuloLote = "";
    static int indiceGlobal;
    static float momentoUltimoSinal;
    static bool ligado, aguardandoAquecimento;
    static string estado = "parado";

    public static string Pasta
    {
        get
        {
            string p = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "ResultadosTestes", "Labirintos_2026-11-22");
            Directory.CreateDirectory(p);
            return p;
        }
    }

    public static string Estado() { return estado + " | fila=" + fila.Count + (atual != null ? " | atual=" + atual.dificuldade + "#" + atual.indice : ""); }

    /// Enfileira 'quantidade' gerações. seedInit determina a seed sorteada pelo próprio OllamaMazeManager.
    public static string Iniciar(string rotulo, string dificuldade, int quantidade, int seedInitBase, int indiceInicial)
    {
        if (!EditorApplication.isPlaying) return "Entre no Play Mode primeiro.";
        if (fila.Count > 0 || atual != null) return "Já há um lote em andamento: " + Estado();
        rotuloLote = rotulo;
        indiceGlobal = indiceInicial;
        for (int i = 0; i < quantidade; i++) fila.Enqueue(new KeyValuePair<string, int>(dificuldade, seedInitBase + i * 7907));
        if (!ligado)
        {
            Application.logMessageReceived += AoRegistrar;
            EditorApplication.update += Atualizar;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingPlayMode) Desligar("interrompido (saiu do Play Mode)"); };
            ligado = true;
        }
        estado = "rodando " + rotulo;
        EscreverStatus();
        return "Lote enfileirado: " + rotulo + " " + dificuldade + " x" + quantidade;
    }

    static void Desligar(string motivo)
    {
        Application.logMessageReceived -= AoRegistrar;
        EditorApplication.update -= Atualizar;
        ligado = false; fila.Clear(); atual = null;
        estado = motivo; EscreverStatus();
    }

    static OllamaMazeManager Gerente() { return UnityEngine.Object.FindAnyObjectByType<OllamaMazeManager>(); }

    static bool EmAndamento(OllamaMazeManager m)
    {
        FieldInfo f = typeof(OllamaMazeManager).GetField("requisicaoEmAndamento", BindingFlags.NonPublic | BindingFlags.Instance);
        return f != null && (bool)f.GetValue(m);
    }

    static void Atualizar()
    {
        if (!EditorApplication.isPlaying) return;
        OllamaMazeManager m = Gerente();
        if (m == null) return;
        float agora = Time.realtimeSinceStartup;

        if (atual == null)
        {
            if (fila.Count == 0)
            {
                estado = "FIM " + rotuloLote; EscreverStatus();
                Application.logMessageReceived -= AoRegistrar; EditorApplication.update -= Atualizar; ligado = false;
                return;
            }
            if (EmAndamento(m)) return;
            KeyValuePair<string, int> job = fila.Dequeue();
            atual = new Geracao { rotulo = rotuloLote, dificuldade = job.Key, seedInit = job.Value, indice = ++indiceGlobal, momentoInicio = agora };
            tentativaAtual = null;
            momentoUltimoSinal = agora;
            UnityEngine.Random.InitState(job.Value);
            estado = "rodando " + rotuloLote; EscreverStatus();
            // Mesma seed que o gerente sorteava depois do InitState.
            m.SolicitarLabirintoComSeed(job.Key, UnityEngine.Random.Range(1000, 999999));
            return;
        }

        if (agora - atual.momentoInicio < 0.5f || EmAndamento(m))
        {
            if (agora - atual.momentoInicio > 420f) { atual.logs.Add("!! TEMPO LIMITE DA FERRAMENTA"); Finalizar(m, agora); }
            return;
        }
        Finalizar(m, agora);
    }

    static void Finalizar(OllamaMazeManager m, float agora)
    {
        Geracao g = atual;
        g.tempoTotal = agora - g.momentoInicio;
        if (g.tempoFallback >= 0f) g.tempoFallback = agora - g.tempoFallback;
        if (string.IsNullOrEmpty(g.origem)) g.origem = "fallback";
        DungeonGrid dg = UnityEngine.Object.FindAnyObjectByType<DungeonGrid>();
        FieldInfo fm = typeof(DungeonGrid).GetField("map", BindingFlags.NonPublic | BindingFlags.Instance);
        int[,] mapa = dg != null && fm != null ? fm.GetValue(dg) as int[,] : null;
        if (mapa != null) Medir(g, mapa);
        Salvar(g);
        atual = null; tentativaAtual = null;
    }

    // ------------------------------------------------------------------ registros
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;

    static void AoRegistrar(string msg, string pilha, LogType tipo)
    {
        if (atual == null || msg == null || !msg.StartsWith("[OLLAMA")) return;
        float agora = Time.realtimeSinceStartup;
        atual.logs.Add(((agora - atual.momentoInicio).ToString("0.0", CI)) + "s " + tipo + ": " + msg);
        Match x;

        if ((x = Regex.Match(msg, @"^\[OLLAMA\]\[TÚNEIS\] Dificuldade=\w+; seed=(\d+); tentativa (\d)/\d; modelo=[^;]+; (\d+)x")).Success)
        {
            atual.seed = int.Parse(x.Groups[1].Value); atual.dimensao = int.Parse(x.Groups[3].Value);
            tentativaAtual = new Tentativa { numero = int.Parse(x.Groups[2].Value) };
            Match c = Regex.Match(msg, @"correção enviada: (.*)$");
            if (c.Success) tentativaAtual.correcaoEnviada = c.Groups[1].Value;
            atual.tentativas.Add(tentativaAtual);
        }
        else if (tentativaAtual != null && (x = Regex.Match(msg, @"^\[OLLAMA\]\[TÚNEIS\] HTTP (\d+) em ([\d.,]+)s; done=([^;]*); tokens=(\d+); resposta: (.*)$", RegexOptions.Singleline)).Success)
        {
            tentativaAtual.httpCodigo = int.Parse(x.Groups[1].Value);
            tentativaAtual.tempoHttp = float.Parse(x.Groups[2].Value.Replace(',', '.'), CI);
            tentativaAtual.done = x.Groups[3].Value; tentativaAtual.tokens = int.Parse(x.Groups[4].Value);
            tentativaAtual.respostaBruta = x.Groups[5].Value;
        }
        else if (tentativaAtual != null && (x = Regex.Match(msg, @"^\[OLLAMA\]\[TÚNEIS\] HTTP (\d+) em ([\d.,]+)s:", RegexOptions.Singleline)).Success)
        {
            tentativaAtual.httpCodigo = int.Parse(x.Groups[1].Value);
            tentativaAtual.tempoHttp = float.Parse(x.Groups[2].Value.Replace(',', '.'), CI);
            atual.erroJson = true;
        }
        else if (tentativaAtual != null && (x = Regex.Match(msg, @"^\[OLLAMA\]\[TÚNEIS\] Avaliação tentativa \d: (APROVADO|REJEITADO \((.*?)\)) \| (.*)$", RegexOptions.Singleline)).Success)
        {
            Tentativa t = tentativaAtual;
            t.aprovado = x.Groups[1].Value == "APROVADO";
            t.motivo = x.Groups[2].Value; t.resumo = x.Groups[3].Value;
            string r = t.resumo;
            t.tuneisRecebidos = Num(r, @"túneis=(\d+)"); t.tuneisDistintos = Num(r, @"distintos (\d+)"); t.tuneisCopiados = Num(r, @"descartados (\d+)");
            t.letras = Num(r, @"letras=(\d+)"); t.letrasUsadas = Num(r, @"usadas (\d+)"); t.letrasIgnoradas = Num(r, @"ignoradas (\d+)");
            t.escavadasIA = Num(r, @"IA escavou (\d+)"); t.lacosIA = Num(r, @"\+ (\d+) laços"); t.completadasCS = Num(r, @"C# completou (\d+)");
            t.cobertura = Num(r, @"cobertura IA=(\d+)") / 100f;
            if (t.motivo.StartsWith("formato") && t.tuneisRecebidos == 0) atual.erroJson = true;
            if (t.aprovado) atual.origem = "IA_t" + t.numero;
        }
        else if (msg.StartsWith("[OLLAMA][TÚNEIS] Nenhuma resposta aprovada") || msg.StartsWith("[OLLAMA] Utilizando fallback"))
        {
            if (atual.tempoFallback < 0f) atual.tempoFallback = agora;
            atual.origem = "fallback";
        }
        else if (msg.StartsWith("[OLLAMA] Mapa da IA construído"))
        {
            atual.origem = "IA_matriz";   // fluxo antigo do Fácil
        }
        else if ((x = Regex.Match(msg, @"^\[OLLAMA\] Prompt genérico respondido em ([\d.,]+)s")).Success && atual.tentativas.Count == 0)
            atual.tempoNarrativa = float.Parse(x.Groups[1].Value.Replace(',', '.'), CI);
        else if ((x = Regex.Match(msg, @"^\[OLLAMA\] HTTP (\d+) em ([\d.,]+)s")).Success)
        {
            // Fácil (fluxo antigo): registra a chamada do labirinto como tentativa
            atual.tentativas.Add(tentativaAtual = new Tentativa { numero = atual.tentativas.Count + 1, httpCodigo = int.Parse(x.Groups[1].Value), tempoHttp = float.Parse(x.Groups[2].Value.Replace(',', '.'), CI) });
        }
        else if (tentativaAtual != null && msg.StartsWith("[OLLAMA] Resposta bruta: ")) tentativaAtual.respostaBruta = msg.Substring(25);
        else if (tentativaAtual != null && atual.dimensao == 0 && msg.StartsWith("[OLLAMA] ") && msg.Contains("propost")) tentativaAtual.resumo = msg;
    }

    static int Num(string s, string padrao) { Match m = Regex.Match(s, padrao); return m.Success ? int.Parse(m.Groups[1].Value) : -1; }

    // ------------------------------------------------------------------ métricas do mapa final
    static void Medir(Geracao g, int[,] map)
    {
        int n = map.GetLength(0);
        g.dimensao = n;
        g.mapa = new string[n];
        for (int z = 0; z < n; z++) { var sb = new StringBuilder(); for (int x = 0; x < n; x++) sb.Append(map[z, x] == 0 ? '0' : '1'); g.mapa[z] = sb.ToString(); }

        int r = (n - 1) / 2, total = r * r;
        g.salas = total;
        var viz = new List<int>[total];
        for (int i = 0; i < total; i++) viz[i] = new List<int>();
        int H = 0, V = 0;
        for (int j = 0; j < r; j++)
            for (int i = 0; i < r; i++)
            {
                int a = j * r + i;
                if (i + 1 < r && map[2 * j + 1, 2 * i + 2] == 0) { viz[a].Add(a + 1); viz[a + 1].Add(a); H++; }
                if (j + 1 < r && map[2 * j + 2, 2 * i + 1] == 0) { viz[a].Add(a + r); viz[a + r].Add(a); V++; }
            }
        g.horizontais = H; g.verticais = V; g.proporcaoH = H + V > 0 ? (float)H / (H + V) : 0f;

        // células de chão que não são sala nem passagem (ex.: porta de saída na borda)
        int anom = 0;
        for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            if (map[z, x] == 0 && !((z % 2 == 1) && (x % 2 == 1)) && !((z % 2 == 1) != (x % 2 == 1) && z > 0 && x > 0 && z < n - 1 && x < n - 1)) anom++;
        g.celulasAnomalas = anom;

        int ent = 0, sai = total - 1;
        int[] dist = Bfs(viz, ent, total, out int[] pai);
        int alc = 0; foreach (int d in dist) if (d >= 0) alc++;
        g.salasAcessiveis = alc;
        g.caminhoSalas = dist[sai] >= 0 ? dist[sai] + 1 : -1;
        int arestas = H + V;
        g.caminhosAlternativos = arestas - (alc - 1);

        int becos = 0, becosX = 0, bif = 0;
        for (int a = 0; a < total; a++)
        {
            int gr = viz[a].Count;
            if (gr == 1) { becos++; if (a != ent && a != sai) becosX++; }
            if (gr >= 3) bif++;
        }
        g.becos = becos; g.becosExcetoExtremos = becosX; g.bifurcacoes = bif;

        // caminho mínimo e decisões sobre ele
        var noCaminho = new HashSet<int>();
        var ordem = new List<int>();
        if (dist[sai] >= 0) { for (int c = sai; c != -1; c = pai[c]) { noCaminho.Add(c); ordem.Add(c); } ordem.Reverse(); }
        int bifCam = 0; var pos = new List<string>();
        for (int k = 0; k < ordem.Count - 1; k++)
        {
            int a = ordem[k];
            int saidas = viz[a].Count - (k == 0 ? 0 : 1);   // opções ao chegar na sala
            if (saidas >= 2) { bifCam++; pos.Add(((float)k / (ordem.Count - 1)).ToString("0.00", CI)); }
        }
        g.bifurcacoesNoCaminho = bifCam;
        g.posicoesBifurcacoesNoCaminho = string.Join(";", pos.ToArray());
        g.salasForaDoCaminho = alc - noCaminho.Count;

        // profundidade dos becos: salas desde o beco até a primeira junção (grau>=3) ou caminho principal
        int somaProf = 0, maxProf = 0, nb = 0;
        for (int a = 0; a < total; a++)
        {
            if (viz[a].Count != 1 || a == ent || a == sai) continue;
            int prof = 0, ant = -1, cur = a;
            while (true)
            {
                prof++;
                if (noCaminho.Contains(cur) || viz[cur].Count >= 3 && cur != a) break;
                int prox = -1; foreach (int v in viz[cur]) if (v != ant) { prox = v; break; }
                if (prox < 0) break;
                ant = cur; cur = prox;
                if (prof > total) break;
            }
            prof -= 1;   // a junção não pertence ao ramo
            somaProf += prof; maxProf = Math.Max(maxProf, prof); nb++;
        }
        g.profundidadeMediaBecos = nb > 0 ? (float)somaProf / nb : 0f; g.profundidadeMaxBecos = maxProf;

        // corredores retos: sequências máximas de passagens colineares
        int retas = 0, maior = 0;
        for (int j = 0; j < r; j++) { int run = 0; for (int i = 0; i + 1 < r; i++) { if (map[2 * j + 1, 2 * i + 2] == 0) run++; else { Reta(run, ref retas, ref maior); run = 0; } } Reta(run, ref retas, ref maior); }
        for (int i = 0; i < r; i++) { int run = 0; for (int j = 0; j + 1 < r; j++) { if (map[2 * j + 2, 2 * i + 1] == 0) run++; else { Reta(run, ref retas, ref maior); run = 0; } } Reta(run, ref retas, ref maior); }
        g.retasLongas = retas; g.maiorReta = maior;

        // caminho em células (o que o jogador anda), do (1,1) ao (n-2,n-2)
        g.caminhoCelulas = BfsCelulas(map, n);
    }

    static void Reta(int run, ref int retas, ref int maior) { if (run >= 3) retas++; if (run > maior) maior = run; }

    static int[] Bfs(List<int>[] viz, int o, int total, out int[] pai)
    {
        int[] d = new int[total]; pai = new int[total];
        for (int i = 0; i < total; i++) { d[i] = -1; pai[i] = -1; }
        var q = new Queue<int>(); q.Enqueue(o); d[o] = 0;
        while (q.Count > 0) { int a = q.Dequeue(); foreach (int b in viz[a]) if (d[b] < 0) { d[b] = d[a] + 1; pai[b] = a; q.Enqueue(b); } }
        return d;
    }

    static int BfsCelulas(int[,] map, int n)
    {
        int[,] d = new int[n, n];
        for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) d[z, x] = -1;
        var q = new Queue<Vector2Int>(); q.Enqueue(new Vector2Int(1, 1)); d[1, 1] = 0;
        int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
        while (q.Count > 0)
        {
            Vector2Int p = q.Dequeue();
            for (int k = 0; k < 4; k++)
            {
                int x = p.x + dx[k], z = p.y + dz[k];
                if (x < 0 || z < 0 || x >= n || z >= n || map[z, x] != 0 || d[z, x] >= 0) continue;
                d[z, x] = d[p.y, p.x] + 1; q.Enqueue(new Vector2Int(x, z));
            }
        }
        return d[n - 2, n - 2];
    }

    // ------------------------------------------------------------------ arquivos
    static void Salvar(Geracao g)
    {
        string pasta = Pasta;
        File.AppendAllText(Path.Combine(pasta, "geracoes.jsonl"), JsonUtility.ToJson(g) + "\n", new UTF8Encoding(false));

        string csv = Path.Combine(pasta, "geracoes.csv");
        if (!File.Exists(csv))
            File.WriteAllText(csv,
                "rotulo,indice,dificuldade,seedInit,seed,origem,tentativas,t1_aprovado,t1_motivo,t2_aprovado,t2_motivo," +
                "tuneisPropostos,tuneisDistintos,tuneisCopiados,letras,letrasUsadas,letrasIgnoradas,escavadasIA,lacosIA,completadasCS,coberturaIA," +
                "H,V,proporcaoH,becos,becosExcetoExtremos,bifurcacoes,retasLongas,maiorReta,caminhosAlternativos,salasAcessiveis,salas," +
                "caminhoSalas,caminhoCelulas,bifurcacoesNoCaminho,salasForaDoCaminho,profMediaBecos,profMaxBecos,celulasAnomalas," +
                "erroJson,tempoNarrativa,tempoHttpT1,tempoHttpT2,tempoFallback,tempoTotal\n", new UTF8Encoding(false));

        Tentativa t1 = g.tentativas.Count > 0 ? g.tentativas[0] : null;
        Tentativa t2 = g.tentativas.Count > 1 ? g.tentativas[1] : null;
        Tentativa usada = null; foreach (Tentativa t in g.tentativas) if (t.aprovado) usada = t;
        if (usada == null && g.tentativas.Count > 0) usada = g.tentativas[g.tentativas.Count - 1];
        Func<float, string> F = v => v.ToString("0.###", CI);
        Func<string, string> Q = s => "\"" + (s ?? "").Replace("\"", "'") + "\"";
        var c = new List<string>
        {
            g.rotulo, g.indice.ToString(), g.dificuldade, g.seedInit.ToString(), g.seed.ToString(), g.origem, g.tentativas.Count.ToString(),
            t1 != null ? t1.aprovado.ToString() : "", Q(t1 != null ? t1.motivo : ""), t2 != null ? t2.aprovado.ToString() : "", Q(t2 != null ? t2.motivo : ""),
            usada != null ? usada.tuneisRecebidos.ToString() : "", usada != null ? usada.tuneisDistintos.ToString() : "", usada != null ? usada.tuneisCopiados.ToString() : "",
            usada != null ? usada.letras.ToString() : "", usada != null ? usada.letrasUsadas.ToString() : "", usada != null ? usada.letrasIgnoradas.ToString() : "",
            usada != null ? usada.escavadasIA.ToString() : "", usada != null ? usada.lacosIA.ToString() : "", usada != null ? usada.completadasCS.ToString() : "", usada != null ? F(usada.cobertura) : "",
            g.horizontais.ToString(), g.verticais.ToString(), F(g.proporcaoH), g.becos.ToString(), g.becosExcetoExtremos.ToString(), g.bifurcacoes.ToString(),
            g.retasLongas.ToString(), g.maiorReta.ToString(), g.caminhosAlternativos.ToString(), g.salasAcessiveis.ToString(), g.salas.ToString(),
            g.caminhoSalas.ToString(), g.caminhoCelulas.ToString(), g.bifurcacoesNoCaminho.ToString(), g.salasForaDoCaminho.ToString(),
            F(g.profundidadeMediaBecos), g.profundidadeMaxBecos.ToString(), g.celulasAnomalas.ToString(),
            g.erroJson.ToString(), F(g.tempoNarrativa), t1 != null ? F(t1.tempoHttp) : "", t2 != null ? F(t2.tempoHttp) : "", F(g.tempoFallback), F(g.tempoTotal)
        };
        File.AppendAllText(csv, string.Join(",", c.ToArray()) + "\n", new UTF8Encoding(false));
        EscreverStatus();
    }

    static void EscreverStatus()
    {
        try { File.WriteAllText(Path.Combine(Pasta, "status.txt"), DateTime.Now.ToString("HH:mm:ss") + " " + Estado() + "\n"); } catch (Exception) { }
    }
}

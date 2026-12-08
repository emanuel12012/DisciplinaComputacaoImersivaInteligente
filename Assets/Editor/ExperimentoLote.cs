// Ferramenta EXCLUSIVA DE EDITOR: experimento em lote LLM x aleatório pareado.
// Roda fora do Play Mode, sem construir cena: chama OllamaMazeManager.GerarProposta (o MESMO fluxo do
// jogo) e OllamaMazeManager.GerarPareado (mesmo filtro, sem IA). Grava a cada seed e retoma de onde parou.
// Resultados: <projeto>/ResultadosTestes/Experimentos/<nome>/ (fora de Assets).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ExperimentoLote : EditorWindow
{
    public static readonly string[] Niveis = { "facil", "medio", "dificil" };
    private const string CenaPadrao = "Assets/Scenes/SampleScene.unity";

    private string nome = "lote_01";
    private int seedsPorNivel = 30;
    private int seedBase = 10007;
    private bool facil = true, medio = true, dificil = true, charada = true, limpo = true;

    // ------------------------------------------------------------------ estado do lote (estático: a janela pode fechar)
    private static Queue<KeyValuePair<string, int>> fila;
    private static Stack<IEnumerator> pilha;
    private static GameObject objeto;
    private static OllamaMazeManager gerente;
    private static string pastaAtual = "", estado = "parado";
    private static int total, feitos;
    private static bool comCharada;

    public static bool Rodando { get { return pilha != null; } }
    public static string Estado { get { return estado; } }

    [MenuItem("Ferramentas/Experimento/Executar lote LLM x Aleatório...")]
    private static void Abrir()
    {
        GetWindow<ExperimentoLote>("Experimento em lote").minSize = new Vector2(420, 330);
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("LLM x aleatório pareado", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Fora do Play Mode, com o Ollama rodando. Não altere scripts durante o lote. " +
                                "Repetir o mesmo nome continua de onde parou.", MessageType.Info);

        using (new EditorGUI.DisabledScope(Rodando))
        {
            nome = EditorGUILayout.TextField("Nome do lote", nome);
            seedsPorNivel = EditorGUILayout.IntField("Seeds por nível", seedsPorNivel);
            seedBase = EditorGUILayout.IntField("Primeira seed", seedBase);
            facil = EditorGUILayout.Toggle("Fácil", facil);
            medio = EditorGUILayout.Toggle("Médio", medio);
            dificil = EditorGUILayout.Toggle("Difícil", dificil);
            charada = EditorGUILayout.Toggle("Gerar charada", charada);
            limpo = EditorGUILayout.Toggle(new GUIContent("Estado limpo (reproduzível)", "Descarrega o modelo antes de cada pedido. Mais lento, mas a mesma seed dá a mesma resposta."), limpo);
        }

        if (seedsPorNivel < 30) EditorGUILayout.HelpBox("O protocolo pede pelo menos 30 seeds por nível.", MessageType.Warning);

        if (!Rodando)
        {
            if (GUILayout.Button("Executar lote", GUILayout.Height(30)))
            {
                List<string> niveis = new List<string>();
                if (facil) niveis.Add("facil");
                if (medio) niveis.Add("medio");
                if (dificil) niveis.Add("dificil");
                string r = Iniciar(nome, seedsPorNivel, seedBase, niveis.ToArray(), charada, limpo);
                if (r != "ok") EditorUtility.DisplayDialog("Experimento em lote", r, "OK");
            }
        }
        else if (GUILayout.Button("Parar (mantém o que foi gravado)", GUILayout.Height(30))) Encerrar("interrompido por quem opera");

        if (GUILayout.Button("Refazer tabelas do lote")) estado = Consolidar(PastaDe(nome));
        if (GUILayout.Button("Abrir pasta") && Directory.Exists(PastaDe(nome))) EditorUtility.RevealInFinder(PastaDe(nome));

        EditorGUI.ProgressBar(GUILayoutUtility.GetRect(18, 22), total > 0 ? (float)feitos / total : 0f, feitos + " / " + total);
        EditorGUILayout.LabelField(estado, EditorStyles.wordWrappedLabel);
    }

    private void OnInspectorUpdate() { Repaint(); }

    // ------------------------------------------------------------------ execução

    public static string PastaDe(string nomeLote)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) nomeLote = nomeLote.Replace(c, '_');
        return Path.Combine(Directory.GetParent(Application.dataPath).FullName, "ResultadosTestes", "Experimentos", nomeLote);
    }

    /// Seeds fixas: a mesma lista em todos os níveis e em todas as execuções.
    public static int[] Seeds(int quantidade, int primeira)
    {
        int[] s = new int[quantidade];
        for (int i = 0; i < quantidade; i++) s[i] = primeira + i * 7907;
        return s;
    }

    public static string Iniciar(string nomeLote, int quantidade, int primeiraSeed, string[] niveis, bool gerarCharada, bool estadoLimpo)
    {
        if (Rodando) return "Já há um lote em andamento.";
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "Saia do Play Mode antes de rodar o lote.";
        if (string.IsNullOrWhiteSpace(nomeLote) || quantidade < 1 || niveis.Length == 0) return "Preencha nome, seeds e níveis.";

        string erro = CriarGerente();
        if (erro != null) return erro;

        pastaAtual = PastaDe(nomeLote);
        Directory.CreateDirectory(pastaAtual);

        // O protocolo fica gravado; retomar com outros parâmetros misturaria condições.
        // Começar maior e terminar depois é permitido: seeds extras só acrescentam linhas.
        string protocolo = JsonUtility.ToJson(new Protocolo
        {
            modelo = gerente.modelName, temperatura = gerente.temperatura, numCtx = gerente.numCtx, tentativasIA = gerente.tentativasIA,
            proporcaoLacos = gerente.proporcaoLacos, primeiraSeed = primeiraSeed, passoSeed = 7907, charada = gerarCharada, estadoLimpo = estadoLimpo, ollamaUrl = gerente.ollamaUrl,
            unity = Application.unityVersion, cpu = SystemInfo.processorType, gpu = SystemInfo.graphicsDeviceName, ramMB = SystemInfo.systemMemorySize
        }, true);
        string arqProtocolo = Path.Combine(pastaAtual, "protocolo.json");
        if (File.Exists(arqProtocolo) && File.ReadAllText(arqProtocolo) != protocolo)
        {
            DestruirGerente();
            return "O lote '" + nomeLote + "' já existe com outros parâmetros (ver protocolo.json). Use outro nome.";
        }
        File.WriteAllText(arqProtocolo, protocolo, LogGeracao.Utf8);

        HashSet<string> prontos = new HashSet<string>();
        foreach (RegistroGeracao g in Ler(pastaAtual)) if (g.condicao == "LLM") prontos.Add(g.dificuldade + g.seed);

        fila = new Queue<KeyValuePair<string, int>>();
        total = 0;
        foreach (string nivel in niveis)
            foreach (int s in Seeds(quantidade, primeiraSeed))
            {
                total++;
                if (!prontos.Contains(nivel + s)) fila.Enqueue(new KeyValuePair<string, int>(nivel, s));
            }
        feitos = total - fila.Count;

        comCharada = gerarCharada;
        gerente.estadoLimpoPorPedido = estadoLimpo;
        pilha = new Stack<IEnumerator>();
        pilha.Push(Rotina());
        EditorApplication.update += Passo;
        EditorApplication.playModeStateChanged += AoMudarModo;
        AssemblyReloadEvents.beforeAssemblyReload += AntesDeRecarregar;
        estado = "aquecendo o modelo...";
        return "ok";
    }

    [Serializable]
    private class Protocolo
    {
        public string modelo;
        public float temperatura, proporcaoLacos;
        public int numCtx, tentativasIA, primeiraSeed, passoSeed, ramMB;
        public bool charada, estadoLimpo;
        public string ollamaUrl;
        public string unity, cpu, gpu;
    }

    // Cópia invisível do gerente da cena, com os mesmos valores do Inspector. A cena não é tocada.
    private static string CriarGerente()
    {
        Scene previa = default(Scene);
        OllamaMazeManager origem = UnityEngine.Object.FindAnyObjectByType<OllamaMazeManager>(FindObjectsInactive.Include);

        if (origem == null)
        {
            if (!File.Exists(CenaPadrao)) return "OllamaMazeManager não encontrado na cena aberta nem em " + CenaPadrao;
            previa = EditorSceneManager.OpenPreviewScene(CenaPadrao);
            foreach (GameObject raiz in previa.GetRootGameObjects())
            {
                origem = raiz.GetComponentInChildren<OllamaMazeManager>(true);
                if (origem != null) break;
            }
        }

        string erro = null;
        if (origem == null) erro = "OllamaMazeManager não encontrado.";
        else
        {
            objeto = new GameObject("ExperimentoLote (temporário)") { hideFlags = HideFlags.HideAndDontSave };
            gerente = objeto.AddComponent<OllamaMazeManager>();
            EditorUtility.CopySerialized(origem, gerente);
            gerente.dungeonGrid = null;
        }

        if (previa.IsValid()) EditorSceneManager.ClosePreviewScene(previa);
        return erro;
    }

    private static void DestruirGerente()
    {
        if (objeto != null) DestroyImmediate(objeto);
        objeto = null;
        gerente = null;
    }

    private static IEnumerator Rotina()
    {
        if (!gerente.estadoLimpoPorPedido) yield return gerente.WarmUpModel();

        while (fila.Count > 0)
        {
            KeyValuePair<string, int> job = fila.Dequeue();
            estado = $"{job.Key}, seed {job.Value} ({feitos + 1} de {total})";

            OllamaMazeManager.ResultadoGeracao res = null;
            yield return gerente.GerarProposta(job.Key, job.Value, true, comCharada, r => res = r);

            RegistroGeracao llm = res.registro;
            llm.contexto = "lote";

            // Servidor fora do ar não é resultado do modelo: para sem gravar e o lote pode ser retomado.
            // Timeout (modelo lento) é resultado e é gravado.
            RegistroTentativa ult = llm.Ultima();
            if (ult.falhaComunicacao && ult.tempoHttpMs < 1000f * (gerente.tempoLimiteTimeout - 2))
            {
                Encerrar("PARADO: sem comunicação com o Ollama (" + ult.erro + "). Execute de novo para continuar.");
                yield break;
            }

            // Os pares vão antes do LLM: a linha do LLM marca a seed como completa na retomada.
            List<RegistroGeracao> linhas = new List<RegistroGeracao>();
            foreach (string condicao in gerente.CondicoesPareadas(job.Key)) linhas.Add(gerente.GerarPareado(condicao, llm));
            linhas.Add(llm);

            StringBuilder sb = new StringBuilder();
            foreach (RegistroGeracao g in linhas) sb.Append(JsonUtility.ToJson(g)).Append('\n');
            File.AppendAllText(Path.Combine(pastaAtual, "registros.jsonl"), sb.ToString(), LogGeracao.Utf8);
            feitos++;
        }

        Encerrar("FIM. " + Consolidar(pastaAtual));
    }

    // Executa as corrotinas fora do Play Mode: aninhadas (IEnumerator) e operações assíncronas (HTTP).
    private static void Passo()
    {
        if (pilha == null) return;
        try
        {
            while (pilha != null && pilha.Count > 0)
            {
                IEnumerator topo = pilha.Peek();
                AsyncOperation op = topo.Current as AsyncOperation;
                if (op != null && !op.isDone) return;

                bool andou = topo.MoveNext();
                if (pilha == null) return;               // a própria rotina encerrou o lote
                if (!andou) { pilha.Pop(); continue; }

                IEnumerator interna = topo.Current as IEnumerator;
                if (interna != null) { pilha.Push(interna); continue; }
                if (topo.Current == null) return;
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Encerrar("ERRO: " + e.Message);
        }
    }

    private static void AoMudarModo(PlayModeStateChange s) { if (s == PlayModeStateChange.ExitingEditMode) Encerrar("interrompido (Play Mode). Execute de novo para continuar."); }
    private static void AntesDeRecarregar() { Encerrar("interrompido (recompilação). Execute de novo para continuar."); }

    private static void Encerrar(string motivo)
    {
        EditorApplication.update -= Passo;
        EditorApplication.playModeStateChanged -= AoMudarModo;
        AssemblyReloadEvents.beforeAssemblyReload -= AntesDeRecarregar;
        if (pilha != null)
            foreach (IEnumerator i in pilha)
            {
                IDisposable d = i as IDisposable;
                try { if (d != null && motivo.StartsWith("interrompido")) d.Dispose(); } catch (Exception) { }
            }
        pilha = null;
        DestruirGerente();
        estado = motivo;
        Debug.Log("[Experimento] " + motivo);
    }

    // ------------------------------------------------------------------ tabelas

    private static List<RegistroGeracao> Ler(string pasta)
    {
        List<RegistroGeracao> lista = new List<RegistroGeracao>();
        string arq = Path.Combine(pasta, "registros.jsonl");
        if (!File.Exists(arq)) return lista;

        Dictionary<string, int> pos = new Dictionary<string, int>();
        foreach (string linha in File.ReadAllLines(arq, LogGeracao.Utf8))
        {
            if (string.IsNullOrWhiteSpace(linha)) continue;
            RegistroGeracao g;
            try { g = JsonUtility.FromJson<RegistroGeracao>(linha); }
            catch (Exception) { continue; }   // linha cortada por queda de energia
            int i;
            if (pos.TryGetValue(g.idGeracao, out i)) lista[i] = g;   // vale a última
            else { pos[g.idGeracao] = lista.Count; lista.Add(g); }
        }
        return lista;
    }

    /// Refaz todas as tabelas a partir de registros.jsonl (fonte única).
    public static string Consolidar(string pasta)
    {
        List<RegistroGeracao> todos = Ler(pasta);
        if (todos.Count == 0) return "Nada para consolidar em " + pasta;

        Dictionary<string, RegistroGeracao> llm = new Dictionary<string, RegistroGeracao>();
        foreach (RegistroGeracao g in todos) if (g.condicao == "LLM") llm[g.dificuldade + g.seed] = g;
        todos.RemoveAll(g => !llm.ContainsKey(g.dificuldade + g.seed));

        // 1) formato longo: uma linha por seed x condição; 2) uma linha por tentativa
        StringBuilder longo = new StringBuilder(LogGeracao.CabecalhoGeracoes + "\n");
        StringBuilder tent = new StringBuilder(LogGeracao.CabecalhoTentativas + "\n");
        foreach (RegistroGeracao g in todos)
        {
            longo.Append(LogGeracao.LinhaGeracao(g)).Append('\n');
            foreach (RegistroTentativa t in g.tentativas) tent.Append(LogGeracao.LinhaTentativa(g, t)).Append('\n');
        }
        Gravar(pasta, "geracoes.csv", longo);
        Gravar(pasta, "tentativas.csv", tent);

        // 3) formato pareado: LLM e aleatório lado a lado, 1ª tentativa (sem correção nem fallback)
        StringBuilder par = new StringBuilder("dificuldade,seed,condicaoAleatoria,parValido,k,");
        string[] lados = { "llm", "alea" };
        foreach (string l in lados)
            par.Append($"{l}_aprovadoT1,{l}_aceito,{l}_tentativaAceita,{l}_motivoT1,{l}_solicitadasT1,{l}_abertasT1,{l}_completadasCsT1,{l}_coberturaT1,")
               .Append(LogGeracao.CabecalhoMetricas(l + "_bruto_")).Append(',').Append(LogGeracao.CabecalhoMetricas(l + "_candidato_"))
               .Append(',').Append(LogGeracao.CabecalhoMetricas(l + "_final_")).Append(l == "llm" ? "," : "\n");

        foreach (RegistroGeracao a in todos)
        {
            if (a.condicao == "LLM") continue;
            RegistroGeracao m = llm[a.dificuldade + a.seed];
            RegistroTentativa ta = a.Primeira() ?? new RegistroTentativa();
            par.Append(string.Join(",", new[] { a.dificuldade, LogGeracao.N(a.seed), a.condicao, LogGeracao.B(a.parValido), LogGeracao.N(ta.kPareado), Lado(m), Lado(a) })).Append('\n');
        }
        Gravar(pasta, "pareado.csv", par);

        // 4) resumo descritivo + McNemar exato
        StringBuilder res = new StringBuilder(
            "dificuldade,condicao,n,aprovadosT1,taxaT1,ic95inf,ic95sup,aceitosFinal,taxaFinal,fallbackRejeicao,fallbackComunicacao,paresValidos," +
            "soLLM_T1,soAleatorio_T1,pMcNemarT1,tempoMedioMs,mediaSolicitadasT1,mediaAbertasT1,mediaCoberturaT1,brutoConectadoT1_taxa,brutoSaidaAlcancavelT1_taxa," +
            "candBecosT1,candBifurcacoesT1,candCaminhoT1,candLacosT1,candMedidosT1\n");

        foreach (string nivel in Niveis)
            foreach (string cond in new[] { "LLM", OllamaMazeManager.AleatorioPosicoes, OllamaMazeManager.AleatorioLetras })
            {
                List<RegistroGeracao> g = todos.FindAll(x => x.dificuldade == nivel && x.condicao == cond);
                if (g.Count == 0) continue;

                int ap = 0, ac = 0, rej = 0, com = 0, validos = 0, b = 0, c = 0, brutos = 0, conec = 0, saida = 0, cand = 0;
                float tempo = 0, sol = 0, abe = 0, cob = 0, becos = 0, bif = 0, cam = 0, lac = 0;
                foreach (RegistroGeracao x in g)
                {
                    RegistroTentativa t = x.Primeira() ?? new RegistroTentativa();
                    if (t.aprovado) ap++;
                    if (x.desfecho == "aceito") ac++;
                    if (x.desfecho == "fallback_rejeicao") rej++;
                    if (x.desfecho == "fallback_comunicacao") com++;
                    tempo += x.tempoGeracaoMs; sol += t.passagensSolicitadas; abe += t.passagensAbertas; cob += t.cobertura;
                    if (t.metBruto.medido) { brutos++; if (t.metBruto.conectado) conec++; if (t.metBruto.saidaAlcancavel) saida++; }
                    if (t.metCandidato.medido) { cand++; becos += t.metCandidato.becos; bif += t.metCandidato.bifurcacoes; cam += t.metCandidato.caminhoSalas; lac += t.metCandidato.lacos; }
                    if (cond != "LLM" && x.parValido)
                    {
                        validos++;
                        RegistroTentativa tl = llm[nivel + x.seed].Primeira() ?? new RegistroTentativa();
                        if (tl.aprovado && !t.aprovado) b++;
                        if (!tl.aprovado && t.aprovado) c++;
                    }
                }

                int n = g.Count;
                float inf, sup;
                Wilson(ap, n, out inf, out sup);
                Func<float, float, string> media = (soma, q) => q > 0 ? LogGeracao.N(soma / q) : "";
                bool al = cond != "LLM";
                res.Append(string.Join(",", new[]
                {
                    nivel, cond, LogGeracao.N(n), LogGeracao.N(ap), media(ap, n), LogGeracao.N(inf), LogGeracao.N(sup), LogGeracao.N(ac), media(ac, n),
                    LogGeracao.N(rej), LogGeracao.N(com), al ? LogGeracao.N(validos) : "", al ? LogGeracao.N(b) : "", al ? LogGeracao.N(c) : "",
                    al ? McNemar(b, c).ToString("0.#####", LogGeracao.CI) : "", media(tempo, n), media(sol, n), media(abe, n), media(cob, n),
                    media(conec, brutos), media(saida, brutos), media(becos, cand), media(bif, cand), media(cam, cand), media(lac, cand), LogGeracao.N(cand)
                })).Append('\n');
            }
        Gravar(pasta, "resumo.csv", res);
        return llm.Count + " seeds x nível consolidadas em " + pasta;
    }

    private static string Lado(RegistroGeracao g)
    {
        RegistroTentativa t = g.Primeira() ?? new RegistroTentativa();
        return string.Join(",", new[]
        {
            LogGeracao.B(t.aprovado), LogGeracao.B(g.desfecho == "aceito"), LogGeracao.N(g.tentativaAceita), LogGeracao.Q(t.motivo),
            LogGeracao.N(t.passagensSolicitadas), LogGeracao.N(t.passagensAbertas), LogGeracao.N(t.passagensCompletadasCS), LogGeracao.N(t.cobertura),
            LogGeracao.LinhaMetricas(t.metBruto), LogGeracao.LinhaMetricas(t.metCandidato), LogGeracao.LinhaMetricas(g.metFinal)
        });
    }

    private static void Gravar(string pasta, string arquivo, StringBuilder sb)
    {
        File.WriteAllText(Path.Combine(pasta, arquivo), sb.ToString(), LogGeracao.Utf8);
    }

    private static void Wilson(int x, int n, out float inf, out float sup)
    {
        double z = 1.959964, p = (double)x / n, d = 1 + z * z / n;
        double centro = (p + z * z / (2 * n)) / d, meia = z * Math.Sqrt(p * (1 - p) / n + z * z / (4.0 * n * n)) / d;
        inf = (float)Math.Max(0, centro - meia);
        sup = (float)Math.Min(1, centro + meia);
    }

    /// McNemar exato bilateral (binomial 0,5) sobre os pares discordantes.
    private static double McNemar(int b, int c)
    {
        int n = b + c, k = Math.Min(b, c);
        if (n == 0) return 1;
        double termo = Math.Pow(0.5, n), soma = termo;
        for (int i = 1; i <= k; i++) { termo *= (double)(n - i + 1) / i; soma += termo; }
        return Math.Min(1, 2 * soma);
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// Resposta externa da API do Ollama (inclui métricas para diagnóstico).
[Serializable]
public class OllamaResponseData
{
    public string response;
    public bool done;
    public string done_reason;   // "stop" = terminou; "length" = cortada por num_predict
    public string error;
    public long total_duration;  // nanossegundos
    public long load_duration;   // nanossegundos (carregar o modelo na memória)
    public int eval_count;       // tokens gerados
}

[Serializable]
public class OllamaGenerateRequest
{
    public string model;
    public string prompt;
    public bool stream;
    public string format;
    public string keep_alive;
    public OllamaGenerateOptions options;
}

[Serializable]
public class OllamaGenerateOptions
{
    public int num_predict;
    public float temperature;
    public int num_ctx;
    public int seed;   // sempre derivada da seed da geração
}

// Requisição sem prompt: só carrega o modelo na memória.
[Serializable]
public class OllamaLoadRequest
{
    public string model;
    public bool stream;
    public string keep_alive;
    public OllamaLoadOptions options;
}

[Serializable]
public class OllamaLoadOptions
{
    public int num_ctx;
}

public class OllamaMazeManager : MonoBehaviour
{
    [Header("Configurações do Ollama")]
    [Tooltip("Use 127.0.0.1 em vez de localhost (no Windows, localhost pode resolver para IPv6).")]
    public string ollamaUrl = "http://127.0.0.1:11434/api/generate";
    public string modelName = "qwen2.5:1.5b";

    [Tooltip("Tempo máximo de espera de CADA requisição, em segundos.")]
    public int tempoLimiteTimeout = 120;
    [Tooltip("Timeout exclusivo do aquecimento (carga a frio do modelo), em segundos.")]
    public int tempoLimiteWarmUp = 240;

    [Tooltip("Quantas vezes pedir à IA se ela responder, mas o mapa for inútil. Timeout/conexão não gera nova tentativa.")]
    public int tentativasIA = 2;

    [Tooltip("Quanto tempo o Ollama mantém o modelo na memória.")]
    public string keepAlive = "15m";

    [Tooltip("Contexto do modelo. Menor = cabe mais na GPU. Mude só aqui: o aquecimento usa o mesmo valor.")]
    public int numCtx = 2048;

    [Range(0f, 1.5f)]
    public float temperatura = 0.8f;

    [Header("Aquecimento")]
    [Tooltip("Carrega o modelo na memória ao iniciar a cena, para a primeira partida não esperar a carga.")]
    public bool aquecerAoIniciar = true;

    [Header("Charada da senha (C# garante a resposta, a IA só narra)")]
    [Tooltip("Pede à IA a frase de abertura da charada. Se desligado (ou se a IA falhar), usa um texto local.")]
    public bool usarIAParaCharada = true;

    [Tooltip("Limite de tokens da frase de abertura.")]
    public int charadaMaxTokens = 60;

    [Tooltip("Tempo máximo de espera da frase, em segundos. Passou disso, usa o texto local.")]
    public int charadaTimeout = 20;

    [Header("Testes")]
    [Tooltip("Ignora a IA e usa o gerador local. Serve para testar dificuldades rapidamente e separar bugs da IA de bugs do DungeonGrid.")]
    public bool forcarFallbackLocal = false;

    [Header("Reprodutibilidade")]
    [Tooltip("Se maior que zero, TODA geração usa esta seed. Zero = sequência (seedBase + contador gravado no aparelho).")]
    public int seedFixa = 0;
    [Tooltip("Início da sequência de seeds. A seed de cada geração vem de seedBase e do contador, sem relógio.")]
    public int seedBase = 2026;
    private const string ChaveContador = "OllamaMaze_ContadorSeed";

    [Header("Regras do labirinto da IA")]
    [Tooltip("Proporção de passagens extras (laços) toleradas além do caminho mínimo. 0 = labirinto perfeito (sem laços).")]
    [Range(0f, 0.5f)]
    public float proporcaoLacos = 0.15f;

    [Header("Relatório pós-jogo (prompt genérico)")]
    [Tooltip("Limite de tokens do relatório. Mantém o texto curto.")]
    public int relatorioMaxTokens = 150;

    [Range(0f, 1.5f)]
    public float relatorioTemperatura = 0.7f;

    [Header("Referências")]
    public DungeonGrid dungeonGrid;

    private bool requisicaoEmAndamento;

    // ------------------------------------------------------------------
    // Ciclo de vida e aquecimento
    // ------------------------------------------------------------------

    private void Awake()
    {
        AplicarServidorGravado();
    }

    /// Há uma geração em andamento (o painel não troca o servidor no meio dela).
    public bool Gerando { get { return requisicaoEmAndamento; } }

    // Servidor e modelo gravados no aparelho valem sobre os da cena.
    private void AplicarServidorGravado()
    {
        string host, modelo;
        int porta;
        if (!ConfiguracaoServidor.Ler(out host, out porta, out modelo)) return;

        ollamaUrl = ConfiguracaoServidor.UrlGerar(host, porta);
        modelName = modelo;
        Debug.Log($"[OLLAMA] Servidor gravado no aparelho: {ollamaUrl}; modelo {modelName}.");
    }

    /// Usa a configuração recém-gravada e carrega o modelo no novo servidor.
    public void RecarregarServidor()
    {
        AplicarServidorGravado();
        StartCoroutine(Reaquecer());
    }

    private IEnumerator Reaquecer()
    {
        // Um aquecimento preso no servidor antigo é cancelado.
        if (requisicaoAquecimento != null) requisicaoAquecimento.Abort();
        while (aquecendo) yield return null;
        yield return WarmUpModel();
    }

    // Voltou do repouso do headset: se o modelo não chegou a ser carregado, tenta de novo.
    private void OnApplicationPause(bool pausado)
    {
        if (!pausado && aquecerAoIniciar && !aquecido && !aquecendo && Time.timeSinceLevelLoad > 1f)
            StartCoroutine(WarmUpModel());
    }

    private void Start()
    {
        // O lobby está nesta cena: o modelo carrega enquanto o jogador ainda não tocou nos totens.
        if (aquecerAoIniciar)
            StartCoroutine(WarmUpModel());
    }

    private bool aquecendo;
    private bool aquecido;
    private UnityWebRequest requisicaoAquecimento;

    /// Carrega o modelo na memória do Ollama (pedido sem prompt: não gera tokens).
    /// Falhas só geram aviso no Console: não travam o jogador, não tocam na telemetria
    /// nem no UnityEngine.Random (a seed das gerações não muda).
    public IEnumerator WarmUpModel()
    {
        if (aquecendo || string.IsNullOrWhiteSpace(ollamaUrl) || string.IsNullOrWhiteSpace(modelName))
            yield break;
        aquecendo = true;
        aquecido = false;

        OllamaLoadRequest load = new OllamaLoadRequest
        {
            model = modelName,
            stream = false,
            keep_alive = keepAlive,
            options = new OllamaLoadOptions { num_ctx = numCtx }
        };

        byte[] corpo = Encoding.UTF8.GetBytes(JsonUtility.ToJson(load));
        float inicio = Time.realtimeSinceStartup;

        Debug.Log("[OLLAMA] Aquecendo o modelo em segundo plano...");

        using (UnityWebRequest www = new UnityWebRequest(ollamaUrl, "POST"))
        {
            www.uploadHandler = new UploadHandlerRaw(corpo);
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("Content-Type", "application/json");
            www.timeout = Mathf.Max(1, tempoLimiteWarmUp);
            requisicaoAquecimento = www;

            yield return www.SendWebRequest();
            requisicaoAquecimento = null;
            aquecido = www.result == UnityWebRequest.Result.Success;

            float duracao = Time.realtimeSinceStartup - inicio;

            if (www.result == UnityWebRequest.Result.Success)
                Debug.Log($"[OLLAMA] Modelo pronto na memória ({duracao:0.0}s).");
            else
                Debug.LogWarning(
                    $"[OLLAMA] Aquecimento falhou após {duracao:0.0}s: {www.error}. " +
                    "O Ollama está rodando e o modelo está instalado?"
                );
        }
        aquecendo = false;
    }

    // ------------------------------------------------------------------
    // API pública
    // ------------------------------------------------------------------

    public void SolicitarNovoLabirinto(string dificuldade)
    {
        if (requisicaoEmAndamento)   // não gasta uma seed da sequência
        {
            RegistrarLog("[OLLAMA] Já existe uma geração em andamento. Aguarde.");
            return;
        }

        SolicitarLabirintoComSeed(dificuldade, ProximaSeed());
    }

    // A variação entre partidas vem de um contador persistente (não do relógio): a seed fica no log e
    // qualquer geração pode ser refeita com SolicitarLabirintoComSeed.
    private int ProximaSeed()
    {
        if (seedFixa > 0) return seedFixa;

        int contador = PlayerPrefs.GetInt(ChaveContador, 0) + 1;
        PlayerPrefs.SetInt(ChaveContador, contador);
        PlayerPrefs.Save();
        return 1000 + new System.Random(unchecked(seedBase * 486187739 + contador * 7919)).Next(998999);
    }

    public void SolicitarLabirintoComSeed(string dificuldade, int seed)
    {
        if (requisicaoEmAndamento)
        {
            RegistrarLog("[OLLAMA] Já existe uma geração em andamento. Aguarde.");
            return;
        }

        if (dungeonGrid == null)
            dungeonGrid = FindAnyObjectByType<DungeonGrid>();

        if (dungeonGrid == null)
        {
            Debug.LogError("[OLLAMA] DungeonGrid não foi encontrado na cena.");
            return;
        }

        if (string.IsNullOrWhiteSpace(ollamaUrl))
        {
            Debug.LogError("[OLLAMA] A URL do servidor está vazia.");
            return;
        }

        if (string.IsNullOrWhiteSpace(modelName))
        {
            Debug.LogError("[OLLAMA] O nome do modelo está vazio.");
            return;
        }

        string nivel = string.IsNullOrWhiteSpace(dificuldade)
            ? "facil"
            : dificuldade.Trim().ToLowerInvariant();

        // Prepara as métricas da telemetria para a nova partida
        if (TelemetriaManager.Instance != null)
        {
            TelemetriaManager.Instance.PrepararNovaPartida(nivel);
            TelemetriaManager.Instance.RegistrarSeed(seed);
        }

        RegistrarLog($"[OLLAMA] Solicitando labirinto nível: {nivel.ToUpperInvariant()}");
        StartCoroutine(EnviarRequisicaoOllama(nivel, seed));
    }

    public void GerarLabirinto(string dificuldade) { SolicitarNovoLabirinto(dificuldade); }
    public void GerarFacil()   { SolicitarNovoLabirinto("facil"); }
    public void GerarMedio()   { SolicitarNovoLabirinto("medio"); }
    public void GerarDificil() { SolicitarNovoLabirinto("dificil"); }

    // ------------------------------------------------------------------
    // Requisição
    // ------------------------------------------------------------------

    private IEnumerator EnviarRequisicaoOllama(string dificuldade, int seed)
    {
        requisicaoEmAndamento = true;

        // Sem servidor, vai direto ao fallback em vez de esperar os timeouts da charada e do mapa.
        bool usarIA = !forcarFallbackLocal;
        string falhaServidor = null;
        if (usarIA)
        {
            yield return TesteConexaoOllama.Verificar(ollamaUrl.Replace("/api/generate", ""), t => falhaServidor = t.ok ? null : t.mensagem);
            if (falhaServidor != null)
            {
                usarIA = false;
                RegistrarLog("[OLLAMA] " + falhaServidor);
            }
        }

        ResultadoGeracao res = null;
        yield return GerarProposta(dificuldade, seed, usarIA, usarIAParaCharada, r => res = r);
        if (falhaServidor != null) res.registro.desfecho = "fallback_comunicacao";

        RegistroGeracao reg = res.registro;
        GeradorSenha.Definir(res.puzzle);

        if (TelemetriaManager.Instance != null)
        {
            TelemetriaManager.Instance.RegistrarOrigemCharada(reg.charadaOrigem);
            reg.idGeracao = TelemetriaManager.Instance.idPartida;   // liga a geração à partida
        }

        int dimensao;
        float luz;
        ObterParametrosDificuldade(dificuldade, out dimensao, out luz);

        if (res.mapa != null && ConstruirMapaAprovado(res.mapa, dimensao, luz, seed, res.puzzle.senha))
        {
            RegistrarLog("[OLLAMA] Labirinto gerado pela IA com sucesso.");
        }
        else
        {
            if (res.mapa != null)   // aprovado no filtro, mas a construção da cena falhou
            {
                reg.desfecho = "fallback_construcao";
                reg.tentativaAceita = 0;
                reg.mapaFinal = DungeonGrid.MapaEmLinhas(DungeonGrid.GerarMapaFallback(dimensao, dimensao, seed));
                reg.metFinal = MetricasMapa.Medir(reg.mapaFinal);
            }
            GerarFallbackLocal(dimensao, luz, seed, res.puzzle.senha);
        }

        LogGeracao.Salvar(reg, TelemetriaExportador.Pasta);
        requisicaoEmAndamento = false;
    }

    public class ResultadoGeracao
    {
        public RegistroGeracao registro;
        public PuzzleSenha puzzle;
        public string[] mapa;   // aprovado pelo filtro; null = fallback
    }

    /// <summary>
    /// Puzzle, charada e mapa de uma geração, SEM construir nada na cena. É o fluxo único do jogo e do
    /// lote experimental. Tudo no C# depende só de 'seed'; cada pedido ao modelo leva uma seed derivada dela.
    /// </summary>
    public IEnumerator GerarProposta(string dificuldade, int seed, bool usarIA, bool comCharada, Action<ResultadoGeracao> fim)
    {
        int n;
        float luz;
        ObterParametrosDificuldade(dificuldade, out n, out luz);

        // A senha nasce de um puzzle gerado em C#: resposta sempre correta e resolvível.
        PuzzleSenha puzzle = GeradorSenha.Gerar(dificuldade, seed);
        RegistroGeracao reg = NovoRegistro("LLM", dificuldade, n, seed);
        ResultadoGeracao res = new ResultadoGeracao { registro = reg, puzzle = puzzle };

        if (forcarFallbackLocal) RegistrarLog("[OLLAMA] Modo de teste: ignorando a IA e usando o gerador local.");

        // Charada: a IA escreve só a frase de abertura (sem números). As pistas lógicas são do C#.
        // Isso acontece ANTES do mapa ser construído, então a espera não entra no tempo líquido.
        if (usarIA && comCharada)
        {
            RegistrarLog("[OLLAMA] Escrevendo a charada do cofre...");

            string narrativa = null;
            System.Diagnostics.Stopwatch relogioCharada = System.Diagnostics.Stopwatch.StartNew();
            yield return RotinaEnviarPrompt(GeradorSenha.MontarPromptNarrativa(puzzle), r => narrativa = r,
                charadaMaxTokens, 0.9f, charadaTimeout, seed);

            reg.tempoCharadaMs = (float)relogioCharada.Elapsed.TotalMilliseconds;
            reg.charadaBruta = narrativa ?? "";
            bool aceita = GeradorSenha.TentarAceitarNarrativa(puzzle, narrativa);
            if (aceita) reg.charadaOrigem = "IA";

            Debug.Log(
                $"[OLLAMA] Charada {(aceita ? "da IA aceita" : "da IA indisponível ou rejeitada: usando texto local")}: " +
                puzzle.charada
            );
        }

        reg.senha = puzzle.senha;
        reg.pistas = puzzle.pistas;
        reg.charadaFinal = puzzle.charada;

        System.Diagnostics.Stopwatch relogio = System.Diagnostics.Stopwatch.StartNew();
        cargaMs = 0f;
        bool falhaComunicacao = false;

        if (usarIA)
        {
            // Médio e Difícil: a IA descreve túneis. O Fácil continua no formato de matriz original.
            bool tuneis = n >= 9;
            PerfilTuneis perfil = tuneis ? ObterPerfilTuneis(n) : null;
            string correcao = null;

            for (int tentativa = 1; tentativa <= reg.limiteTentativas; tentativa++)
            {
                RegistroTentativa rt = new RegistroTentativa
                {
                    numero = tentativa,
                    seedRequisicao = unchecked(seed + tentativa * 7919),
                    correcaoEnviada = correcao ?? "",
                    prompt = tuneis ? MontarPromptTuneis(n, perfil, seed, tentativa, correcao) : MontarPrompt(n)
                };
                reg.tentativas.Add(rt);

                OllamaPedidoLabirinto pedido = new OllamaPedidoLabirinto
                {
                    model = modelName,
                    prompt = rt.prompt,
                    stream = false,
                    format = "json",
                    keep_alive = keepAlive,
                    options = new OllamaOpcoesLabirinto
                    {
                        num_predict = tuneis ? perfil.maxTokens : 500,
                        temperature = reg.temperatura,
                        num_ctx = numCtx,
                        seed = rt.seedRequisicao
                    }
                };

                if (tuneis)
                    Debug.Log(
                        $"[OLLAMA][TÚNEIS] Dificuldade={dificuldade}; seed={seed}; tentativa {tentativa}/{reg.limiteTentativas}; " +
                        $"modelo={modelName}; {n}x{n}; timeout={tempoLimiteTimeout}s" +
                        (correcao != null ? $"; correção enviada: {correcao}" : "")
                    );
                else
                    Debug.Log(
                        $"[OLLAMA] Tentativa {tentativa}/{reg.limiteTentativas}. Modelo: {modelName}; seed={seed}; " +
                        $"Dimensão: {n}x{n}; Timeout: {tempoLimiteTimeout}s; URL: {ollamaUrl}"
                    );
                RegistrarLog($"[OLLAMA] Gerando labirinto com IA (tentativa {tentativa})...");

                yield return EnviarPedidoMapa(pedido, tuneis, rt);

                // Timeout ou servidor fora do ar: repetir só atrasaria o jogador.
                if (rt.falhaComunicacao)
                {
                    falhaComunicacao = true;
                    rt.motivo = "comunicação";
                    break;
                }

                AvaliacaoLabirinto av = tuneis
                    ? AvaliarTuneis(rt.propostaBruta, rt.doneReason, n, perfil, seed + tentativa, ExemplosDe(seed, tentativa, perfil))
                    : AvaliarMatriz(rt.propostaBruta, rt.doneReason, n, seed);
                Anotar(rt, av);

                if (tuneis)
                    Debug.Log(
                        $"[OLLAMA][TÚNEIS] Avaliação tentativa {tentativa}: " +
                        (av.aprovado ? "APROVADO" : "REJEITADO (" + av.motivo + ")") + " | " + av.Resumo()
                    );
                else if (av.aprovado)
                    RegistrarLog(
                        $"[OLLAMA] IA propôs {rt.passagensSolicitadas} passagens: {av.escavadasIA} aproveitadas, " +
                        $"{av.lacosIA} laços mantidos, {av.letrasIgnoradas} descartadas. Unity completou {av.completadasCS}."
                    );
                else
                    Debug.LogWarning($"[OLLAMA] Não foi possível utilizar a resposta da IA: {av.motivo}");

                if (av.aprovado)
                {
                    reg.tentativaAceita = tentativa;
                    res.mapa = av.mapa;
                    break;
                }

                correcao = av.correcao;
                if (tentativa < reg.limiteTentativas)
                    RegistrarLog("[OLLAMA] Labirinto da IA rejeitado: pedindo nova versão...");
            }

            if (tuneis && res.mapa == null)
                Debug.LogWarning($"[OLLAMA][TÚNEIS] Nenhuma resposta aprovada para {dificuldade} (seed {seed}): usando fallback matemático.");
        }

        // No lote com estado limpo, a carga forçada do modelo não é tempo de geração.
        reg.tempoDescontadoMs = estadoLimpoPorPedido ? cargaMs : 0f;
        reg.tempoGeracaoMs = (float)relogio.Elapsed.TotalMilliseconds - reg.tempoDescontadoMs;
        reg.numeroTentativas = reg.tentativas.Count;
        reg.desfecho = res.mapa != null ? "aceito" : !usarIA ? "fallback_forcado" : falhaComunicacao ? "fallback_comunicacao" : "fallback_rejeicao";
        reg.mapaFinal = res.mapa ?? DungeonGrid.MapaEmLinhas(DungeonGrid.GerarMapaFallback(n, n, seed));
        reg.metFinal = MetricasMapa.Medir(reg.mapaFinal);
        fim(res);
    }

    private RegistroGeracao NovoRegistro(string condicao, string dificuldade, int n, int seed)
    {
        int r = (n - 1) / 2;
        PerfilTuneis p = n >= 9 ? ObterPerfilTuneis(n) : null;
        int abrirMin = r * r - 1;

        return new RegistroGeracao
        {
            idGeracao = condicao + "_" + dificuldade + "_" + seed,
            dataHora = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
            condicao = condicao,
            seed = seed,
            dificuldade = dificuldade,
            dimensao = n,
            modelo = condicao == "LLM" ? modelName : "-",
            temperatura = p != null ? Mathf.Max(temperatura, 0.9f) : temperatura,
            numCtx = numCtx,
            limiteTentativas = p != null ? Mathf.Clamp(tentativasIA, 1, 2) : Mathf.Max(1, tentativasIA),
            passagensPedidasMin = p != null ? p.quantidade * p.letrasMin : abrirMin,
            passagensPedidasMax = p != null ? p.quantidade * p.letrasMax : abrirMin + Mathf.Max(1, r * r / 6)
        };
    }

    private static void Anotar(RegistroTentativa rt, AvaliacaoLabirinto av)
    {
        rt.passagensSolicitadas = av.solicitadas;
        rt.passagensArvore = av.escavadasIA;
        rt.passagensLaco = av.lacosIA;
        rt.passagensAbertas = av.escavadasIA + av.lacosIA;
        rt.passagensIgnoradas = Mathf.Max(0, av.solicitadas - rt.passagensAbertas);
        rt.passagensCompletadasCS = av.completadasCS;
        rt.tuneisRecebidos = av.tuneisRecebidos;
        rt.tuneisDistintos = av.tuneisDistintos;
        rt.tuneisCopiadosDoExemplo = av.tuneisCopiados;
        rt.cobertura = av.cobertura;
        rt.aprovado = av.aprovado;
        rt.motivo = av.motivo;
        rt.mapaBruto = av.mapaBruto;
        rt.mapaCandidato = av.mapa;
        rt.metBruto = MetricasMapa.Medir(av.mapaBruto);
        rt.metCandidato = MetricasMapa.Medir(av.mapa);
    }

    /// Só o lote liga. Com o modelo carregado, o cache de prompt do Ollama faz a MESMA seed responder
    /// diferente conforme o pedido anterior; descarregar antes de cada pedido elimina esse estado.
    [NonSerialized] public bool estadoLimpoPorPedido;
    private float cargaMs;   // espera de descarga + carga, descontada do tempo de geração

    private IEnumerator DescarregarModelo()
    {
        System.Diagnostics.Stopwatch relogio = System.Diagnostics.Stopwatch.StartNew();
        string corpo = JsonUtility.ToJson(new OllamaLoadRequest { model = modelName, stream = false, keep_alive = "0s", options = new OllamaLoadOptions { num_ctx = numCtx } });

        using (UnityWebRequest www = new UnityWebRequest(ollamaUrl, "POST"))
        {
            www.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(corpo));
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("Content-Type", "application/json");
            www.timeout = 30;
            yield return www.SendWebRequest();
        }

        // Espera sair da memória de fato (no máximo 15 s).
        bool carregado = true;
        while (carregado && relogio.Elapsed.TotalSeconds < 15)
        {
            using (UnityWebRequest ps = UnityWebRequest.Get(ollamaUrl.Replace("/api/generate", "/api/ps")))
            {
                ps.timeout = 5;
                yield return ps.SendWebRequest();
                carregado = ps.result == UnityWebRequest.Result.Success && ps.downloadHandler.text.Contains("\"" + modelName + "\"");
            }
        }
        if (carregado) Debug.LogWarning("[OLLAMA] O modelo não foi descarregado a tempo: esta geração pode não ser reproduzível.");
        cargaMs += (float)relogio.Elapsed.TotalMilliseconds;
    }

    private IEnumerator EnviarPedidoMapa(OllamaPedidoLabirinto pedido, bool tuneis, RegistroTentativa rt)
    {
        if (estadoLimpoPorPedido) yield return DescarregarModelo();

        string etiqueta = tuneis ? "[OLLAMA][TÚNEIS]" : "[OLLAMA]";
        System.Diagnostics.Stopwatch relogio = System.Diagnostics.Stopwatch.StartNew();

        using (UnityWebRequest www = new UnityWebRequest(ollamaUrl, "POST"))
        {
            www.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(pedido)));
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("Content-Type", "application/json");
            www.timeout = Mathf.Max(1, tempoLimiteTimeout);

            yield return www.SendWebRequest();

            rt.tempoHttpMs = (float)relogio.Elapsed.TotalMilliseconds;
            rt.httpCodigo = (int)www.responseCode;
            float duracao = rt.tempoHttpMs / 1000f;
            string corpo = www.downloadHandler != null ? www.downloadHandler.text : "";

            if (www.result == UnityWebRequest.Result.Success)
            {
                try
                {
                    OllamaResponseData envelope = JsonUtility.FromJson<OllamaResponseData>(corpo);
                    if (envelope == null) throw new Exception("envelope vazio");

                    rt.propostaBruta = envelope.response ?? "";
                    rt.doneReason = envelope.done_reason ?? "";
                    rt.tokens = envelope.eval_count;
                    rt.tempoOllamaMs = envelope.total_duration / 1e6f;
                    rt.tempoCargaMs = envelope.load_duration / 1e6f;
                    cargaMs += rt.tempoCargaMs;
                    rt.erro = envelope.error ?? "";

                    if (tuneis)
                        Debug.Log(
                            $"{etiqueta} HTTP {www.responseCode} em {duracao:0.0}s; done={rt.doneReason}; " +
                            $"tokens={rt.tokens}; resposta: {rt.propostaBruta}"
                        );
                    else
                    {
                        Debug.Log($"{etiqueta} HTTP {www.responseCode} em {duracao:0.0}s.");
                        Debug.Log($"{etiqueta} Resposta bruta: {corpo}");
                    }
                }
                catch (Exception e)
                {
                    rt.erro = "envelope ilegível: " + e.Message;
                    rt.propostaBruta = corpo;
                    Debug.LogWarning($"{etiqueta} Envelope ilegível: {e.Message}");
                }
            }
            else if (tuneis && www.result == UnityWebRequest.Result.ProtocolError)
            {
                // O servidor respondeu, mas com erro (ex.: HTTP 500 quando o JSON é cortado no meio).
                // É uma falha da resposta, não da conexão: vale a tentativa corretiva.
                rt.erro = corpo;
                Debug.LogWarning($"{etiqueta} HTTP {www.responseCode} em {duracao:0.0}s: {corpo}");
            }
            else
            {
                rt.erro = www.error + " " + corpo;
                rt.falhaComunicacao = true;
                Debug.LogError(
                    $"{etiqueta} Falha de comunicação após {duracao:0.0}s. " +
                    $"Resultado: {www.result}; HTTP: {www.responseCode}; Erro: {www.error}; Resposta: {corpo}"
                );
            }
        }
    }

    // ------------------------------------------------------------------
    // Condição aleatória pareada (baseline do experimento)
    // ------------------------------------------------------------------

    public const string AleatorioLetras = "aleatorio_letras";
    public const string AleatorioPosicoes = "aleatorio_posicoes";

    /// Condições possíveis para o nível (o Fácil não usa letras: a proposta já é um conjunto de posições).
    public string[] CondicoesPareadas(string dificuldade)
    {
        int n;
        float luz;
        ObterParametrosDificuldade(dificuldade, out n, out luz);
        return n >= 9 ? new[] { AleatorioPosicoes, AleatorioLetras } : new[] { AleatorioPosicoes };
    }

    /// <summary>
    /// Par aleatório de uma geração do LLM: mesma seed, mesmo k, mesmo número máximo de tentativas,
    /// mesma seed de complemento do C# e mesmo filtro. Sem IA e sem rede.
    ///  - posições: k passagens sorteadas na grade (k = as que o LLM abriu nos túneis, ou propôs na matriz);
    ///  - letras:   mesmos túneis e tamanhos do LLM, com F/E/D sorteados, lidos pela MESMA função do LLM.
    /// Se o LLM não teve a tentativa t, usa o k da última que ele fez.
    /// </summary>
    public RegistroGeracao GerarPareado(string condicao, RegistroGeracao llm)
    {
        int n = llm.dimensao, r = (n - 1) / 2, seed = llm.seed;
        bool tuneis = n >= 9;
        PerfilTuneis perfil = tuneis ? ObterPerfilTuneis(n) : null;

        RegistroGeracao reg = NovoRegistro(condicao, llm.dificuldade, n, seed);
        reg.limiteTentativas = llm.limiteTentativas;
        reg.contexto = llm.contexto;
        reg.senha = llm.senha;
        reg.pistas = llm.pistas;
        reg.charadaFinal = llm.charadaFinal;
        reg.charadaOrigem = llm.charadaOrigem;

        System.Diagnostics.Stopwatch relogio = System.Diagnostics.Stopwatch.StartNew();
        string[] mapa = null;

        for (int tentativa = 1; tentativa <= reg.limiteTentativas && llm.tentativas.Count > 0; tentativa++)
        {
            RegistroTentativa refLLM = llm.tentativas[Mathf.Min(tentativa, llm.tentativas.Count) - 1];
            RegistroTentativa rt = new RegistroTentativa
            {
                numero = tentativa,
                seedRequisicao = unchecked(seed * 486187739 + tentativa * 7919 + (condicao == AleatorioLetras ? 101 : 211))
            };
            reg.tentativas.Add(rt);
            System.Random rng = new System.Random(rt.seedRequisicao);
            AvaliacaoLabirinto av;

            if (condicao == AleatorioLetras)
            {
                List<string> modelo = tuneis ? ExtrairTuneis(refLLM.propostaBruta) : new List<string>();
                List<string> sorteados = new List<string>();
                foreach (string t in modelo)
                {
                    char[] c = new char[t.Length];
                    for (int i = 0; i < c.Length; i++) c[i] = "FED"[rng.Next(3)];
                    sorteados.Add(new string(c));
                    rt.kPareado += c.Length;
                }
                if (rt.kPareado == 0) { rt.motivo = "sem k: proposta do LLM ilegível"; continue; }

                rt.propostaBruta = "{\"tuneis\":[\"" + string.Join("\",\"", sorteados.ToArray()) + "\"]}";
                av = AvaliarTuneis(rt.propostaBruta, "stop", n, perfil, seed + tentativa, ExemplosDe(seed, tentativa, perfil));
            }
            else
            {
                int k = tuneis ? refLLM.passagensAbertas : refLLM.passagensSolicitadas;
                rt.kPareado = k;
                if (k == 0) { rt.motivo = "sem k: proposta do LLM ilegível"; continue; }

                List<Abertura> todas = TodasAsPassagens(r);
                EmbaralharPassagens(todas, rng);
                List<Abertura> sorteadas = todas.GetRange(0, Mathf.Min(k, todas.Count));

                HashSet<long> chaves = new HashSet<long>();
                foreach (Abertura a in sorteadas) chaves.Add(Chave(a.a, a.b));
                rt.propostaBruta = "{\"mapa\":[\"" + string.Join("\",\"", MontarMapa(n, chaves)) + "\"]}";

                av = tuneis
                    ? AvaliarPosicoes(sorteadas, n, perfil, seed + tentativa)
                    : AvaliarMatriz(rt.propostaBruta, "stop", n, seed);
            }

            Anotar(rt, av);
            if (!av.aprovado) continue;

            reg.tentativaAceita = tentativa;
            mapa = av.mapa;
            break;
        }

        reg.tempoGeracaoMs = (float)relogio.Elapsed.TotalMilliseconds;
        reg.numeroTentativas = reg.tentativas.Count;
        reg.parValido = reg.tentativas.Count > 0 && reg.tentativas[0].kPareado > 0;
        reg.desfecho = mapa != null ? "aceito" : "fallback_rejeicao";
        reg.mapaFinal = mapa ?? DungeonGrid.MapaEmLinhas(DungeonGrid.GerarMapaFallback(n, n, seed));
        reg.metFinal = MetricasMapa.Medir(reg.mapaFinal);
        return reg;
    }

    // Executa posições soltas no lugar das letras (mesmo limite de laços) e segue para as MESMAS etapas
    // de complemento, métricas e critérios dos túneis. O critério de túneis repetidos não se aplica.
    private AvaliacaoLabirinto AvaliarPosicoes(List<Abertura> posicoes, int n, PerfilTuneis perfil, int seedCompletar)
    {
        AvaliacaoLabirinto av = new AvaliacaoLabirinto();
        int r = (n - 1) / 2;
        int[] pai = new int[r * r];
        for (int i = 0; i < pai.Length; i++) pai[i] = i;
        HashSet<long> abertas = new HashSet<long>();
        HashSet<long> brutas = new HashSet<long>();   // tudo que foi sorteado, antes de qualquer regra
        av.solicitadas = posicoes.Count;

        foreach (Abertura p in posicoes)
        {
            brutas.Add(Chave(p.a, p.b));
            int ra = Raiz(pai, p.a), rb = Raiz(pai, p.b);
            if (ra != rb) { pai[ra] = rb; abertas.Add(Chave(p.a, p.b)); av.escavadasIA++; }
            else if (av.lacosIA < perfil.lacosIA) { abertas.Add(Chave(p.a, p.b)); av.lacosIA++; }
            else av.letrasIgnoradas++;
        }

        av.mapaBruto = MontarMapa(n, brutas);
        CompletarEAvaliar(av, abertas, n, perfil, seedCompletar);
        return av;
    }

    private static List<Abertura> TodasAsPassagens(int r)
    {
        List<Abertura> lista = new List<Abertura>();
        for (int y = 0; y < r; y++)
            for (int x = 0; x < r; x++)
            {
                int s = y * r + x;
                if (x < r - 1) lista.Add(new Abertura { a = s, b = s + 1 });
                if (y < r - 1) lista.Add(new Abertura { a = s, b = s + r });
            }
        return lista;
    }

    private static void EmbaralharPassagens(List<Abertura> lista, System.Random rng)
    {
        for (int i = lista.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            Abertura tmp = lista[i]; lista[i] = lista[j]; lista[j] = tmp;
        }
    }

    // Matriz com as salas e só as passagens dadas (0 = chão, 1 = parede, como o DungeonGrid lê).
    private static string[] MontarMapa(int n, HashSet<long> abertas)
    {
        int r = (n - 1) / 2;
        char[][] g = new char[n][];
        for (int y = 0; y < n; y++)
        {
            g[y] = new char[n];
            for (int x = 0; x < n; x++) g[y][x] = '1';
        }
        for (int s = 0; s < r * r; s++) g[2 * (s / r) + 1][2 * (s % r) + 1] = '0';
        foreach (long k in abertas)
        {
            int a = (int)(k / ChaveBase), b = (int)(k % ChaveBase);
            g[(a / r) + (b / r) + 1][(a % r) + (b % r) + 1] = '0';
        }

        string[] mapa = new string[n];
        for (int y = 0; y < n; y++) mapa[y] = new string(g[y]);
        return mapa;
    }

    private void ObterParametrosDificuldade(string dificuldade, out int dimensao, out float luz)
    {
        switch (dificuldade)
        {
            case "medio":
            case "normal":
                dimensao = 9;  luz = 0.25f; break;
            case "dificil":
                dimensao = 11; luz = 0.15f; break;
            case "facil":
            default:
                dimensao = 7;  luz = 0.35f; break;
        }
    }

    // ------------------------------------------------------------------
    // Prompt
    // ------------------------------------------------------------------

    private string MontarPrompt(int n)
    {
        int r = (n - 1) / 2;
        int totalPassagens = 2 * r * (r - 1);
        int abrirMin = r * r - 1;
        int abrirMax = abrirMin + Mathf.Max(1, r * r / 6);

        return
            $"Complete o labirinto {n}x{n} abaixo trocando cada ? por 0 (passagem aberta) " +
            "ou 1 (parede). Não altere os outros caracteres. " +
            "Os 0 que já existem são salas: use os ? para ligar as salas entre si, " +
            "formando um caminho da primeira sala até a última, com curvas e becos " +
            "sem saída. " +
            $"Existem {totalPassagens} símbolos ?: troque entre {abrirMin} e {abrirMax} deles por 0 " +
            "e todos os demais por 1. " +
            "Responda somente com JSON, sem markdown, neste formato, mantendo " +
            $"{n} strings de {n} caracteres e sem nenhum ? restante: " +
            MontarModeloComInterrogacoes(n);
    }

    private string MontarModeloComInterrogacoes(int n)
    {
        string[] linhas = new string[n];

        for (int y = 0; y < n; y++)
        {
            char[] c = new char[n];

            for (int x = 0; x < n; x++)
            {
                bool borda = (y == 0 || y == n - 1 || x == 0 || x == n - 1);

                if (borda) c[x] = '1';
                else if (y % 2 == 1 && x % 2 == 1) c[x] = '0';   // sala
                else if (y % 2 == 0 && x % 2 == 0) c[x] = '1';   // pilar
                else c[x] = '?';                                  // passagem
            }

            linhas[y] = new string(c);
        }

        return "{\"mapa\":[\"" + string.Join("\",\"", linhas) + "\"]}";
    }

    // ------------------------------------------------------------------
    // Processamento da resposta
    // ------------------------------------------------------------------

    public AvaliacaoLabirinto AvaliarMatriz(string textoIA, string doneReason, int n, int seed)
    {
        AvaliacaoLabirinto av = new AvaliacaoLabirinto();

        try
        {
            if (string.IsNullOrWhiteSpace(textoIA))
                throw new Exception("A resposta da API não contém o campo response.");

            if (doneReason == "length")
                throw new Exception("Resposta cortada por num_predict (JSON incompleto).");

            MazeConfig lido = JsonUtility.FromJson<MazeConfig>(ExtrairObjetoJson(textoIA));
            av.mapa = ConstruirMapaPelaIA(lido.mapa, n, seed, av);
            av.aprovado = true;
        }
        catch (Exception e)
        {
            av.motivo = e.Message;
        }

        return av;
    }

    private string ExtrairObjetoJson(string texto)
    {
        string t = texto.Trim();
        int ini = t.IndexOf('{');
        int fim = t.LastIndexOf('}');

        if (ini < 0 || fim <= ini)
            throw new Exception("A resposta não contém um objeto JSON.");

        return t.Substring(ini, fim - ini + 1);
    }

    private struct Passagem
    {
        public int salaA;
        public int salaB;
        public int x;
        public int y;
    }

    private string[] ConstruirMapaPelaIA(string[] mapaIA, int n, int seed, AvaliacaoLabirinto av)
    {
        if (mapaIA == null || mapaIA.Length != n)
            throw new Exception(
                $"Quantidade de linhas incorreta. Esperado {n}; recebido {(mapaIA == null ? 0 : mapaIA.Length)}."
            );

        for (int y = 0; y < n; y++)
        {
            if (string.IsNullOrEmpty(mapaIA[y]) || mapaIA[y].Length != n)
                throw new Exception($"A linha {y} possui tamanho incorreto.");
        }

        int r = (n - 1) / 2;
        int totalSalas = r * r;

        int[] pai = new int[totalSalas];
        for (int i = 0; i < totalSalas; i++) pai[i] = i;

        List<Passagem> passagens = new List<Passagem>();

        for (int j = 0; j < r; j++)
        {
            for (int i = 0; i < r; i++)
            {
                int sala = j * r + i;

                if (i < r - 1)
                    passagens.Add(new Passagem { salaA = sala, salaB = sala + 1, x = 2 * i + 2, y = 2 * j + 1 });

                if (j < r - 1)
                    passagens.Add(new Passagem { salaA = sala, salaB = sala + r, x = 2 * i + 1, y = 2 * j + 2 });
            }
        }

        List<int> propostasIA = new List<int>();
        List<int> restantes = new List<int>();

        for (int k = 0; k < passagens.Count; k++)
        {
            Passagem p = passagens[k];

            if (mapaIA[p.y][p.x] == '0') propostasIA.Add(k);
            else restantes.Add(k);
        }

        av.solicitadas = propostasIA.Count;
        HashSet<long> brutas = new HashSet<long>();
        foreach (int k in propostasIA) brutas.Add(Chave(passagens[k].salaA, passagens[k].salaB));
        av.mapaBruto = MontarMapa(n, brutas);

        int minimo = Mathf.Max(2, totalSalas / 3);
        if (propostasIA.Count < minimo)
        {
            int naoPreenchidas = 0;
            foreach (int k in restantes)
            {
                if (mapaIA[passagens[k].y][passagens[k].x] == '?') naoPreenchidas++;
            }

            throw new Exception(
                $"A IA abriu só {propostasIA.Count} de {passagens.Count} passagens " +
                $"(mínimo {minimo}); {naoPreenchidas} continuaram como '?'. Proposta pobre demais."
            );
        }

        System.Random rng = new System.Random(seed);
        Embaralhar(propostasIA, rng);
        Embaralhar(restantes, rng);

        int orcamentoLacos = Mathf.Max(1, Mathf.RoundToInt(totalSalas * proporcaoLacos));
        bool[] aberta = new bool[passagens.Count];
        int daArvore = 0, lacos = 0, descartadas = 0, completadas = 0;

        foreach (int k in propostasIA)
        {
            Passagem p = passagens[k];
            int ra = Raiz(pai, p.salaA);
            int rb = Raiz(pai, p.salaB);

            if (ra != rb)
            {
                pai[ra] = rb;
                aberta[k] = true;
                daArvore++;
            }
            else if (lacos < orcamentoLacos)
            {
                aberta[k] = true;
                lacos++;
            }
            else
            {
                descartadas++;
            }
        }

        foreach (int k in restantes)
        {
            Passagem p = passagens[k];
            int ra = Raiz(pai, p.salaA);
            int rb = Raiz(pai, p.salaB);

            if (ra != rb)
            {
                pai[ra] = rb;
                aberta[k] = true;
                completadas++;
            }
        }

        char[][] g = new char[n][];
        for (int y = 0; y < n; y++)
        {
            g[y] = new char[n];
            for (int x = 0; x < n; x++) g[y][x] = '1';
        }

        for (int j = 0; j < r; j++)
            for (int i = 0; i < r; i++)
                g[2 * j + 1][2 * i + 1] = '0';

        for (int k = 0; k < passagens.Count; k++)
        {
            if (aberta[k]) g[passagens[k].y][passagens[k].x] = '0';
        }

        ConfirmarConectividade(g, n);

        string[] resultado = new string[n];
        for (int y = 0; y < n; y++) resultado[y] = new string(g[y]);

        av.escavadasIA = daArvore;
        av.lacosIA = lacos;
        av.letrasIgnoradas = descartadas;
        av.completadasCS = completadas;
        av.cobertura = (float)daArvore / (totalSalas - 1);

        return resultado;
    }

    private static int Raiz(int[] pai, int a)
    {
        while (pai[a] != a)
        {
            pai[a] = pai[pai[a]];
            a = pai[a];
        }
        return a;
    }

    private static void Embaralhar(List<int> lista, System.Random rng)
    {
        for (int i = lista.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            int tmp = lista[i];
            lista[i] = lista[j];
            lista[j] = tmp;
        }
    }

    private void ConfirmarConectividade(char[][] g, int n)
    {
        bool[,] visitado = new bool[n, n];
        Queue<int> fila = new Queue<int>();
        visitado[1, 1] = true;
        fila.Enqueue(1 * n + 1);

        int[] dx = { 1, -1, 0, 0 };
        int[] dy = { 0, 0, 1, -1 };
        int alcancadas = 1;

        while (fila.Count > 0)
        {
            int atual = fila.Dequeue();
            int cy = atual / n;
            int cx = atual % n;

            for (int d = 0; d < 4; d++)
            {
                int nx = cx + dx[d];
                int ny = cy + dy[d];

                if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                if (visitado[ny, nx] || g[ny][nx] != '0') continue;

                visitado[ny, nx] = true;
                alcancadas++;
                fila.Enqueue(ny * n + nx);
            }
        }

        int livres = 0;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if (g[y][x] == '0') livres++;

        if (!visitado[n - 2, n - 2] || alcancadas != livres)
            throw new Exception("Falha interna: o mapa final não está totalmente conectado.");
    }

    // ------------------------------------------------------------------
    // Geração por túneis (Médio e Difícil)
    // ------------------------------------------------------------------
    //
    // Por que não a matriz com '?': nas linhas ímpares do molde só há passagens horizontais e
    // nas pares só verticais. Linhas iguais no molde levam o modelo de 1,5B a copiar o padrão
    // ("tudo 0" nas ímpares, "tudo 1" nas pares): o resultado é um pente de corredores retos.
    //
    // Aqui a IA escreve uma lista de túneis curtos com direções RELATIVAS
    // (F = frente, E = esquerda, D = direita). O C# executa as letras na grade de salas:
    //  - cada letra abre a passagem para a sala indicada, se ela ainda não foi escavada;
    //  - se a letra aponta para uma sala já escavada, vira um laço (até o limite do perfil)
    //    ou é ignorada;
    //  - cada túnel novo nasce duas salas antes do fim do anterior (gera bifurcações);
    //  - quando a sala atual não tem vizinhas livres, recua até a mais recente que tenha.
    // Direções relativas evitam "voltar para trás", que o modelo produz muito.
    // O C# só completa as salas que a IA não alcançou, e isso é medido e limitado.

    private const int SalasPorLadoMinimo = 2;

    [Serializable]
    private class OllamaOpcoesLabirinto
    {
        public int num_predict;
        public float temperature;
        public int num_ctx;
        public int seed;   // seed da Unity + tentativa: variação reprodutível entre gerações
    }

    [Serializable]
    private class OllamaPedidoLabirinto
    {
        public string model;
        public string prompt;
        public bool stream;
        public string format;
        public string keep_alive;
        public OllamaOpcoesLabirinto options;
    }

    [Serializable]
    private class RespostaTuneis
    {
        public string[] tuneis;
    }

    private class PerfilTuneis
    {
        public int quantidade;      // túneis pedidos
        public int letrasMin;
        public int letrasMax;
        public int lacosIA;         // passagens extras (caminhos alternativos) que a IA pode abrir
        public float coberturaMin;  // fração mínima da árvore escavada pela IA
        public int becosMin;
        public int bifurcacoesMin;
        public int maxTokens;
        public string orientacao;
    }

    private struct Abertura { public int a; public int b; }

    public class AvaliacaoLabirinto
    {
        public int letras, letrasUsadas, letrasIgnoradas;
        public int tuneisRecebidos, tuneisDistintos, tuneisCopiados;
        public int escavadasIA, lacosIA, completadasCS;
        public int horizontais, verticais;
        public int becos, bifurcacoes, caminho, corredoresInteiros, maiorReta;
        public float cobertura;
        public bool aprovado;
        public string motivo = "";
        public string correcao = "";
        public string[] mapa;
        public int solicitadas;      // passagens pedidas pela proposta (todas as letras, ou os 0 da matriz)
        public string[] mapaBruto;   // só o que a proposta abriu, antes do complemento do C#

        public string Resumo()
        {
            return
                $"túneis={tuneisRecebidos} (distintos {tuneisDistintos}; copiados do exemplo e descartados {tuneisCopiados}); letras={letras} " +
                $"(usadas {letrasUsadas}, ignoradas {letrasIgnoradas}); " +
                $"IA escavou {escavadasIA} + {lacosIA} laços; C# completou {completadasCS}; " +
                $"cobertura IA={cobertura:P0}; H={horizontais} V={verticais}; " +
                $"becos={becos}; bifurcações={bifurcacoes}; caminho entrada→saída={caminho} salas; " +
                $"maior reta={maiorReta}; corredores de ponta a ponta={corredoresInteiros}";
        }
    }

    private PerfilTuneis ObterPerfilTuneis(int n)
    {
        if (n >= 11)
        {
            return new PerfilTuneis
            {
                // "Mais curvas do que retas" foi testado e piorou: curvas seguidas para o mesmo lado
                // batem em salas já escavadas e a IA cobria menos da metade do labirinto.
                // Bateria de 20 gerações (22/11/2026): com 14 túneis o modelo entra em repetição
                // ("FEDD" x13). Lista menor e túneis mais longos (mesmo total de letras): nas mesmas
                // 20 seeds, rejeições por repetição caíram de 13 para 3 e o fallback de 60% para 45%.
                quantidade = 10, letrasMin = 6, letrasMax = 8, lacosIA = 2,
                coberturaMin = 0.65f, becosMin = 6, bifurcacoesMin = 4, maxTokens = 300,
                orientacao = "Nível difícil: faça túneis longos que alternem reta e curva (por exemplo F, curva, F), " +
                             "misturando E e D, para criar muitas bifurcações e decisões."
            };
        }

        return new PerfilTuneis
        {
            quantidade = 8, letrasMin = 3, letrasMax = 6, lacosIA = 1,
            coberturaMin = 0.65f, becosMin = 4, bifurcacoesMin = 2, maxTokens = 220,
            orientacao = "Nível médio: equilibre trechos retos e curvas."
        };
    }

    private string MontarPromptTuneis(int n, PerfilTuneis p, int seed, int tentativa, string correcao)
    {
        string texto =
            $"Você projeta um labirinto escavando {p.quantidade} túneis curtos. " +
            $"Cada túnel é uma palavra de {p.letrasMin} a {p.letrasMax} letras: " +
            "F = seguir em frente, E = virar à esquerda, D = virar à direita. " +
            "Cada túnel deve ser diferente dos outros, ter pelo menos uma letra F e alternar trechos retos " +
            "e curvas para os dois lados. " +
            p.orientacao + "\n" +
            $"Labirinto {n}x{n}, código de variação {seed}-{tentativa}.\n";

        if (!string.IsNullOrEmpty(correcao))
            texto += "ATENÇÃO, sua resposta anterior foi rejeitada: " + correcao + "\n";

        // Exemplo de formato sorteado pela seed: sem exemplo concreto o modelo responde com letras soltas,
        // e com um exemplo fixo todo labirinto começaria igual (o modelo copia os primeiros túneis).
        string[] ex = ExemplosDe(seed, tentativa, p);

        return texto + $"Responda só com JSON, por exemplo: {{\"tuneis\":[\"{ex[0]}\",\"{ex[1]}\", ...]}}";
    }

    private static string[] ExemplosDe(int seed, int tentativa, PerfilTuneis p)
    {
        System.Random rng = new System.Random(seed + tentativa);
        string ex1 = TunelExemplo(rng, p), ex2 = TunelExemplo(rng, p);
        return new[] { ex1, ex2 };
    }

    private static string TunelExemplo(System.Random rng, PerfilTuneis p)
    {
        const string letras = "FED";
        int tamanho = rng.Next(p.letrasMin, p.letrasMax + 1);
        char[] c = new char[tamanho];
        for (int i = 0; i < tamanho; i++) c[i] = letras[rng.Next(3)];
        return new string(c);
    }

    private List<string> ExtrairTuneis(string texto)
    {
        List<string> lista = new List<string>();
        if (string.IsNullOrWhiteSpace(texto)) return lista;

        string[] brutos = null;

        try
        {
            RespostaTuneis r = JsonUtility.FromJson<RespostaTuneis>(ExtrairObjetoJson(texto));
            if (r != null) brutos = r.tuneis;
        }
        catch (Exception) { /* JSON cortado: tenta a leitura tolerante abaixo */ }

        if (brutos == null || brutos.Length == 0)
        {
            List<string> achados = new List<string>();
            foreach (System.Text.RegularExpressions.Match m in
                     System.Text.RegularExpressions.Regex.Matches(texto, "\"([FEDfed ]+)\""))
                achados.Add(m.Groups[1].Value);
            brutos = achados.ToArray();
        }

        foreach (string b in brutos)
        {
            if (string.IsNullOrEmpty(b)) continue;

            StringBuilder sb = new StringBuilder();
            foreach (char c in b.ToUpperInvariant())
                if (c == 'F' || c == 'E' || c == 'D') sb.Append(c);

            if (sb.Length > 0) lista.Add(sb.ToString());
        }

        return lista;
    }

    private static readonly int[] VX = { 1, 0, -1, 0 };   // 0 = leste, 1 = sul, 2 = oeste, 3 = norte
    private static readonly int[] VY = { 0, 1, 0, -1 };

    private AvaliacaoLabirinto AvaliarTuneis(string textoIA, string doneReason, int n, PerfilTuneis perfil, int seedCompletar, string[] exemplos)
    {
        AvaliacaoLabirinto av = new AvaliacaoLabirinto();
        int r = (n - 1) / 2;
        int salas = r * r;

        List<string> tuneis = ExtrairTuneis(textoIA);
        foreach (string bruto in tuneis) av.solicitadas += bruto.Length;   // cada letra pede uma passagem

        // Túneis idênticos ao exemplo do prompt foram copiados, não criados: não contam como IA.
        av.tuneisCopiados = tuneis.RemoveAll(t => Array.IndexOf(exemplos, t) >= 0);
        av.tuneisRecebidos = tuneis.Count;
        av.tuneisDistintos = new HashSet<string>(tuneis).Count;

        if (r < SalasPorLadoMinimo || tuneis.Count < 3)
        {
            av.motivo = "formato";
            av.correcao = doneReason == "length"
                ? "a resposta ficou longa demais e foi cortada. Escreva túneis curtos."
                : "a resposta não trouxe a lista de túneis. Responda só com o JSON pedido.";
            return av;
        }

        // --- 1) Execução das letras da IA ---
        bool[] visitada = new bool[salas];
        HashSet<long> abertas = new HashSet<long>();
        List<int> ordem = new List<int>();     // salas na ordem em que foram escavadas
        List<int> rumo = new List<int>();      // direção com que se chegou em cada sala
        visitada[0] = true;
        ordem.Add(0);
        rumo.Add(1);   // começa olhando para dentro do labirinto (sul)

        Func<int, bool> temLivre = s =>
        {
            int x = s % r, y = s / r;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + VX[d], ny = y + VY[d];
                if (nx >= 0 && ny >= 0 && nx < r && ny < r && !visitada[ny * r + nx]) return true;
            }
            return false;
        };

        Func<int, int> recuar = i =>
        {
            int j = Mathf.Clamp(i, 0, ordem.Count - 1);
            while (j >= 0 && !temLivre(ordem[j])) j--;
            if (j < 0)
            {
                // Nada livre antes do ponto pedido: procura a partir da sala mais recente.
                j = ordem.Count - 1;
                while (j >= 0 && !temLivre(ordem[j])) j--;
            }
            return j;
        };

        int escavadas = 0;

        for (int t = 0; t < tuneis.Count && escavadas < salas - 1; t++)
        {
            int atual = recuar(ordem.Count - 1 - (t == 0 ? 0 : 2));
            if (atual < 0) break;

            foreach (char ch in tuneis[t])
            {
                av.letras++;
                if (escavadas >= salas - 1) { av.letrasIgnoradas++; continue; }

                if (!temLivre(ordem[atual]))
                {
                    int volta = recuar(atual);
                    if (volta >= 0) atual = volta;
                }

                int s = ordem[atual];
                int h = rumo[atual];
                int nh = ch == 'F' ? h : ch == 'E' ? (h + 3) % 4 : (h + 1) % 4;
                int nx = s % r + VX[nh], ny = s / r + VY[nh];

                if (nx < 0 || ny < 0 || nx >= r || ny >= r) { av.letrasIgnoradas++; continue; }

                int alvo = ny * r + nx;
                long chave = Chave(s, alvo);

                if (!visitada[alvo])
                {
                    visitada[alvo] = true;
                    abertas.Add(chave);
                    ordem.Add(alvo);
                    rumo.Add(nh);
                    atual = ordem.Count - 1;
                    escavadas++;
                    av.letrasUsadas++;
                }
                else if (!abertas.Contains(chave) && av.lacosIA < perfil.lacosIA)
                {
                    abertas.Add(chave);   // caminho alternativo proposto pela IA
                    av.lacosIA++;
                    av.letrasUsadas++;
                }
                else
                {
                    av.letrasIgnoradas++;
                }
            }
        }

        av.escavadasIA = escavadas;
        av.mapaBruto = MontarMapa(n, abertas);

        CompletarEAvaliar(av, abertas, n, perfil, seedCompletar);
        return av;
    }

    // Etapas 2 a 5, comuns ao LLM e à condição aleatória.
    private void CompletarEAvaliar(AvaliacaoLabirinto av, HashSet<long> abertas, int n, PerfilTuneis perfil, int seedCompletar)
    {
        int r = (n - 1) / 2;
        int salas = r * r;

        // --- 2) Correção do C#: liga as salas que a IA não alcançou ---
        int[] pai = new int[salas];
        for (int i = 0; i < salas; i++) pai[i] = i;
        foreach (long k in abertas)
        {
            int ra = Raiz(pai, (int)(k / ChaveBase)), rb = Raiz(pai, (int)(k % ChaveBase));
            if (ra != rb) pai[ra] = rb;
        }

        List<Abertura> candidatas = TodasAsPassagens(r);
        EmbaralharPassagens(candidatas, new System.Random(seedCompletar));

        foreach (Abertura c in candidatas)
        {
            int ra = Raiz(pai, c.a), rb = Raiz(pai, c.b);
            if (ra == rb) continue;
            pai[ra] = rb;
            abertas.Add(Chave(c.a, c.b));
            av.completadasCS++;
        }

        // --- 3) Métricas do labirinto final ---
        int[] grau = new int[salas];
        List<int>[] adj = new List<int>[salas];
        for (int i = 0; i < salas; i++) adj[i] = new List<int>();

        foreach (long k in abertas)
        {
            int a = (int)(k / ChaveBase), b = (int)(k % ChaveBase);
            grau[a]++; grau[b]++;
            adj[a].Add(b); adj[b].Add(a);
            if (b - a == 1) av.horizontais++; else av.verticais++;
        }

        for (int i = 0; i < salas; i++)
        {
            if (grau[i] == 1) av.becos++;
            if (grau[i] >= 3) av.bifurcacoes++;
        }

        int[] dist = new int[salas];
        for (int i = 0; i < salas; i++) dist[i] = -1;
        Queue<int> fila = new Queue<int>();
        dist[0] = 0; fila.Enqueue(0);
        while (fila.Count > 0)
        {
            int u = fila.Dequeue();
            foreach (int v in adj[u]) if (dist[v] < 0) { dist[v] = dist[u] + 1; fila.Enqueue(v); }
        }
        av.caminho = dist[salas - 1] + 1;

        // Retas: sequências de passagens na mesma direção.
        for (int y = 0; y < r; y++)
        {
            int seq = 0;
            for (int x = 0; x < r - 1; x++)
            {
                seq = abertas.Contains(Chave(y * r + x, y * r + x + 1)) ? seq + 1 : 0;
                av.maiorReta = Mathf.Max(av.maiorReta, seq);
            }
            if (seq == r - 1) av.corredoresInteiros++;
        }
        for (int x = 0; x < r; x++)
        {
            int seq = 0;
            for (int y = 0; y < r - 1; y++)
            {
                seq = abertas.Contains(Chave(y * r + x, (y + 1) * r + x)) ? seq + 1 : 0;
                av.maiorReta = Mathf.Max(av.maiorReta, seq);
            }
            if (seq == r - 1) av.corredoresInteiros++;
        }

        av.cobertura = (float)av.escavadasIA / (salas - 1);

        // --- 4) Critérios de qualidade (do mais grave para o mais leve) ---
        int totalAbertas = av.horizontais + av.verticais;
        float fracaoH = totalAbertas > 0 ? (float)av.horizontais / totalAbertas : 0f;

        if (av.cobertura < perfil.coberturaMin)
        {
            av.motivo = $"dependência do C# ({av.completadasCS} ligações completadas; IA cobriu {av.cobertura:P0})";
            av.correcao = $"os túneis alcançaram poucas salas e a Unity precisaria completar {av.completadasCS} ligações. " +
                          "Use mais letras F nos túneis e evite virar duas vezes para o mesmo lado seguidas.";
        }
        else if (av.tuneisDistintos * 2 < av.tuneisRecebidos)
        {
            av.motivo = $"túneis repetidos ({av.tuneisDistintos} distintos de {av.tuneisRecebidos})";
            av.correcao = "muitos túneis eram iguais. Cada túnel deve ter uma sequência de letras diferente.";
        }
        else if (fracaoH < 0.30f || fracaoH > 0.70f)
        {
            string dir = fracaoH > 0.5f ? "horizontais" : "verticais";
            av.motivo = $"desequilíbrio de direções (H={av.horizontais}, V={av.verticais})";
            av.correcao = $"quase todas as passagens ficaram {dir}. Coloque mais curvas (E e D) entre os F.";
        }
        // Uma ou duas retas de ponta a ponta são normais numa grade de 4x4 ou 5x5 salas (bordas);
        // o "pente" que motivou esta regra tinha uma em cada linha.
        else if (av.corredoresInteiros > r / 2)
        {
            av.motivo = $"{av.corredoresInteiros} corredores retos de ponta a ponta";
            av.correcao = "havia corredores retos atravessando o labirinto inteiro. Coloque curvas entre os F.";
        }
        else if (av.becos < perfil.becosMin)
        {
            av.motivo = $"poucos becos sem saída ({av.becos}, mínimo {perfil.becosMin})";
            av.correcao = "o labirinto teve poucos becos sem saída. Faça túneis mais curtos e mais numerosos.";
        }
        else if (av.bifurcacoes < perfil.bifurcacoesMin)
        {
            av.motivo = $"poucas bifurcações ({av.bifurcacoes}, mínimo {perfil.bifurcacoesMin})";
            av.correcao = "o labirinto teve poucas bifurcações. Faça túneis curtos e diferentes entre si.";
        }
        else
        {
            av.aprovado = true;
        }

        // --- 5) Matriz final (0 = chão, 1 = parede, como o DungeonGrid lê) ---
        av.mapa = MontarMapa(n, abertas);

        if (av.aprovado)
        {
            char[][] g = new char[n][];
            for (int y = 0; y < n; y++) g[y] = av.mapa[y].ToCharArray();

            try { ConfirmarConectividade(g, n); }
            catch (Exception e) { av.aprovado = false; av.motivo = e.Message; av.correcao = "a estrutura ficou desconectada."; }
        }
    }

    // Passagem entre duas salas: (menor, maior) codificado em base 1000 (até 1000 salas).
    private const int ChaveBase = 1000;

    private static long Chave(int a, int b)
    {
        int menor = Mathf.Min(a, b), maior = Mathf.Max(a, b);
        return (long)menor * ChaveBase + maior;
    }

    private bool ConstruirMapaAprovado(string[] mapa, int n, float luz, int seed, string senha)
    {
        if (dungeonGrid == null) dungeonGrid = FindAnyObjectByType<DungeonGrid>();
        if (dungeonGrid == null)
        {
            Debug.LogError("[OLLAMA] DungeonGrid não foi encontrado na cena.");
            return false;
        }

        try
        {
            dungeonGrid.ConstruirComConfiguracao(new MazeConfig
            {
                largura = n, altura = n, luzAmbiente = luz, seed = seed, senha = senha, mapa = mapa
            });

            if (TelemetriaManager.Instance != null)
            {
                TelemetriaManager.Instance.RegistrarOrigemMapa("IA");
                TelemetriaManager.Instance.IniciarCronometro();
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[OLLAMA] Falha ao construir o labirinto da IA: {e}");
            return false;
        }

        Debug.Log((n >= 9 ? "[OLLAMA][TÚNEIS] " : "[OLLAMA] ") + $"Mapa da IA construído ({n}x{n}):\n" + string.Join("\n", mapa));
        return true;
    }

    // ------------------------------------------------------------------
    // Fallback e log
    // ------------------------------------------------------------------

    private void GerarFallbackLocal(int dimensao, float luz, int seed, string senha)
    {
        Debug.LogWarning("[OLLAMA] Utilizando fallback matemático local.");
        RegistrarLog("[OLLAMA] IA indisponível ou resposta inválida. Gerando labirinto local.");

        if (dungeonGrid == null)
            dungeonGrid = FindAnyObjectByType<DungeonGrid>();

        if (dungeonGrid == null)
        {
            Debug.LogError("[OLLAMA] Não foi possível gerar o fallback: DungeonGrid não encontrado.");
            return;
        }

        MazeConfig config = new MazeConfig
        {
            largura = dimensao,
            altura = dimensao,
            luzAmbiente = luz,
            seed = seed,
            senha = senha,
            mapa = null
        };

        dungeonGrid.ConstruirComConfiguracao(config);

        // Inicia a contagem do tempo líquido do jogo após a construção do fallback
        if (TelemetriaManager.Instance != null)
        {
            TelemetriaManager.Instance.RegistrarOrigemMapa("fallback local");
            TelemetriaManager.Instance.IniciarCronometro();
        }
    }

    private void RegistrarLog(string mensagem)
    {
        Debug.Log(mensagem);

        if (TerminalConsole.Instance != null)
            TerminalConsole.Instance.EscreverLog(mensagem);
    }

    // ------------------------------------------------------------------
    // Prompt genérico (relatório de telemetria, pistas, etc.)
    // ------------------------------------------------------------------

    // IMPORTANTE: o JsonUtility só serializa classes [Serializable] com campos públicos.
    // Tipos anônimos (new { ... }) viram "{}" e o Ollama recebe um corpo vazio.
    [Serializable]
    private class OllamaPromptRequest
    {
        public string model;
        public string prompt;
        public bool stream;
        public string keep_alive;
        public OllamaGenerateOptions options;
    }

    [Serializable]
    private class OllamaResponseSimple
    {
        public string response;
    }

    /// <summary>
    /// Envia um prompt de texto livre ao Ollama.
    /// O callback recebe o texto da resposta, ou NULL se a requisição falhou
    /// (quem chamou decide o fallback).
    /// </summary>
    public void EnviarPromptGenerico(string prompt, Action<string> callbackResposta, int seed = 0)
    {
        StartCoroutine(RotinaEnviarPrompt(prompt, callbackResposta, seed: seed));
    }

    // maxTokens, temperaturaPrompt e timeoutSegundos são opcionais: valores <= 0 usam os do relatório.
    private IEnumerator RotinaEnviarPrompt(
        string prompt,
        Action<string> callbackResposta,
        int maxTokens = -1,
        float temperaturaPrompt = -1f,
        int timeoutSegundos = -1,
        int seed = 0)
    {
        if (estadoLimpoPorPedido) yield return DescarregarModelo();

        OllamaPromptRequest payload = new OllamaPromptRequest
        {
            model = modelName,
            prompt = prompt,
            stream = false,
            keep_alive = keepAlive,
            options = new OllamaGenerateOptions
            {
                num_predict = Mathf.Max(32, maxTokens > 0 ? maxTokens : relatorioMaxTokens),
                temperature = temperaturaPrompt >= 0f ? temperaturaPrompt : relatorioTemperatura,
                num_ctx = numCtx,   // mesmo valor do aquecimento: evita recarregar o modelo
                seed = seed
            }
        };

        string jsonPayload = JsonUtility.ToJson(payload);
        string url = ollamaUrl;

        Debug.Log($"[OLLAMA] Enviando prompt genérico: {jsonPayload}");

        float inicio = Time.realtimeSinceStartup;

        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonPayload));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = Mathf.Max(1, timeoutSegundos > 0 ? timeoutSegundos : tempoLimiteTimeout);

            yield return request.SendWebRequest();

            float duracao = Time.realtimeSinceStartup - inicio;
            string resposta = null;

            if (request.result == UnityWebRequest.Result.Success)
            {
                try
                {
                    resposta = JsonUtility
                        .FromJson<OllamaResponseSimple>(request.downloadHandler.text)
                        .response;

                    Debug.Log($"[OLLAMA] Prompt genérico respondido em {duracao:0.0}s.");
                }
                catch (Exception e)
                {
                    Debug.LogError(
                        $"[OLLAMA] Resposta ilegível no prompt genérico: {e.Message}\n" +
                        request.downloadHandler.text
                    );
                }
            }
            else
            {
                string corpoErro = request.downloadHandler != null ? request.downloadHandler.text : "";
                Debug.LogError(
                    $"[OLLAMA] Falha no prompt genérico após {duracao:0.0}s. " +
                    $"Resultado: {request.result}; HTTP: {request.responseCode}; " +
                    $"Erro: {request.error}; Resposta: {corpoErro}"
                );
            }

            // null = falhou ou veio vazio; o chamador usa o fallback dele.
            callbackResposta?.Invoke(string.IsNullOrWhiteSpace(resposta) ? null : resposta.Trim());
        }
    }
}
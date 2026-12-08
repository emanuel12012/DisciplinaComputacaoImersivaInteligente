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

    private void Start()
    {
        if (aquecerAoIniciar)
            StartCoroutine(AquecerModelo());
    }

    private IEnumerator AquecerModelo()
    {
        if (string.IsNullOrWhiteSpace(ollamaUrl) || string.IsNullOrWhiteSpace(modelName))
            yield break;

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
            www.timeout = Mathf.Max(1, tempoLimiteTimeout);

            yield return www.SendWebRequest();

            float duracao = Time.realtimeSinceStartup - inicio;

            if (www.result == UnityWebRequest.Result.Success)
                Debug.Log($"[OLLAMA] Modelo pronto na memória ({duracao:0.0}s).");
            else
                Debug.LogWarning(
                    $"[OLLAMA] Aquecimento falhou após {duracao:0.0}s: {www.error}. " +
                    "O Ollama está rodando e o modelo está instalado?"
                );
        }
    }

    // ------------------------------------------------------------------
    // API pública
    // ------------------------------------------------------------------

    public void SolicitarNovoLabirinto(string dificuldade)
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
        }

        RegistrarLog($"[OLLAMA] Solicitando labirinto nível: {nivel.ToUpperInvariant()}");
        StartCoroutine(EnviarRequisicaoOllama(nivel));
    }

    public void GerarLabirinto(string dificuldade) { SolicitarNovoLabirinto(dificuldade); }
    public void GerarFacil()   { SolicitarNovoLabirinto("facil"); }
    public void GerarMedio()   { SolicitarNovoLabirinto("medio"); }
    public void GerarDificil() { SolicitarNovoLabirinto("dificil"); }

    // ------------------------------------------------------------------
    // Requisição
    // ------------------------------------------------------------------

    private IEnumerator EnviarRequisicaoOllama(string dificuldade)
    {
        requisicaoEmAndamento = true;

        // Seed, senha, luz e dimensão são decididos pela Unity, nunca pela IA.
        int seed = UnityEngine.Random.Range(1000, 999999);
        // A senha nasce de um puzzle gerado em C#: resposta sempre correta e resolvível.
        PuzzleSenha puzzle = GeradorSenha.Gerar(dificuldade, seed);
        GeradorSenha.Definir(puzzle);
        string senha = puzzle.senha;

        // Por padrão a charada é local; vira "IA" se a frase da IA for aceita.
        if (TelemetriaManager.Instance != null) TelemetriaManager.Instance.RegistrarOrigemCharada("local");

        int dimensao;
        float luz;
        ObterParametrosDificuldade(dificuldade, out dimensao, out luz);

        if (forcarFallbackLocal)
        {
            RegistrarLog("[OLLAMA] Modo de teste: ignorando a IA e usando o gerador local.");
            GerarFallbackLocal(dimensao, luz, seed, senha);
            requisicaoEmAndamento = false;
            yield break;
        }

        // Charada: a IA escreve só a frase de abertura (sem números). As pistas lógicas são do C#.
        // Isso acontece ANTES do mapa ser construído, então a espera não entra no tempo líquido.
        if (usarIAParaCharada)
        {
            RegistrarLog("[OLLAMA] Escrevendo a charada do cofre...");

            string narrativa = null;
            yield return StartCoroutine(RotinaEnviarPrompt(
                GeradorSenha.MontarPromptNarrativa(puzzle),
                r => narrativa = r,
                charadaMaxTokens,
                0.9f,
                charadaTimeout
            ));

            bool aceita = GeradorSenha.TentarAceitarNarrativa(puzzle, narrativa);

            if (aceita && TelemetriaManager.Instance != null)
                TelemetriaManager.Instance.RegistrarOrigemCharada("IA");

            Debug.Log(
                $"[OLLAMA] Charada {(aceita ? "da IA aceita" : "da IA indisponível ou rejeitada: usando texto local")}: " +
                puzzle.charada
            );
        }

        // Médio e Difícil: a IA descreve túneis (ver seção "Geração por túneis").
        // O Fácil continua no formato de matriz original, que já produz bons resultados.
        if (dimensao >= 9)
        {
            bool sucessoTuneis = false;
            yield return StartCoroutine(GerarPorTuneis(dificuldade, dimensao, luz, seed, senha, ok => sucessoTuneis = ok));

            if (sucessoTuneis)
                RegistrarLog("[OLLAMA] Labirinto gerado pela IA com sucesso.");
            else
                GerarFallbackLocal(dimensao, luz, seed, senha);

            requisicaoEmAndamento = false;
            yield break;
        }

        OllamaGenerateRequest payload = new OllamaGenerateRequest
        {
            model = modelName,
            prompt = MontarPrompt(dimensao),
            stream = false,
            format = "json",
            keep_alive = keepAlive,
            options = new OllamaGenerateOptions
            {
                num_predict = 500,
                temperature = temperatura,
                num_ctx = numCtx
            }
        };

        byte[] bodyRaw = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));

        int totalTentativas = Mathf.Max(1, tentativasIA);
        bool sucessoIA = false;

        for (int tentativa = 1; tentativa <= totalTentativas; tentativa++)
        {
            Debug.Log(
                $"[OLLAMA] Tentativa {tentativa}/{totalTentativas}. Modelo: {modelName}; " +
                $"Dimensão: {dimensao}x{dimensao}; Timeout: {tempoLimiteTimeout}s; URL: {ollamaUrl}"
            );
            RegistrarLog($"[OLLAMA] Gerando labirinto com IA (tentativa {tentativa})...");

            float inicio = Time.realtimeSinceStartup;
            bool falhaDeComunicacao = false;

            using (UnityWebRequest www = new UnityWebRequest(ollamaUrl, "POST"))
            {
                www.uploadHandler = new UploadHandlerRaw(bodyRaw);
                www.downloadHandler = new DownloadHandlerBuffer();
                www.SetRequestHeader("Content-Type", "application/json");
                www.timeout = Mathf.Max(1, tempoLimiteTimeout);

                yield return www.SendWebRequest();

                float duracao = Time.realtimeSinceStartup - inicio;

                if (www.result == UnityWebRequest.Result.Success)
                {
                    string resposta = www.downloadHandler.text;
                    Debug.Log($"[OLLAMA] HTTP {www.responseCode} em {duracao:0.0}s.");
                    Debug.Log($"[OLLAMA] Resposta bruta: {resposta}");

                    sucessoIA = ProcessarRespostaOllama(resposta, dimensao, luz, seed, senha);
                }
                else
                {
                    string corpoErro = www.downloadHandler != null ? www.downloadHandler.text : "";
                    Debug.LogError(
                        $"[OLLAMA] Falha na requisição após {duracao:0.0}s. " +
                        $"Resultado: {www.result}; HTTP: {www.responseCode}; " +
                        $"Erro: {www.error}; Resposta: {corpoErro}"
                    );
                    falhaDeComunicacao = true;
                }
            }

            if (sucessoIA) break;

            // Timeout ou conexão: repetir só gastaria mais tempo.
            if (falhaDeComunicacao) break;
        }

        if (sucessoIA)
            RegistrarLog("[OLLAMA] Labirinto gerado pela IA com sucesso.");
        else
            GerarFallbackLocal(dimensao, luz, seed, senha);

        requisicaoEmAndamento = false;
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

    private bool ProcessarRespostaOllama(
        string jsonBruto,
        int dimensao,
        float luz,
        int seed,
        string senha
    )
    {
        string[] mapaFinal;

        try
        {
            if (string.IsNullOrWhiteSpace(jsonBruto))
                throw new Exception("O servidor retornou uma resposta vazia.");

            OllamaResponseData envelope = JsonUtility.FromJson<OllamaResponseData>(jsonBruto);

            if (envelope == null)
                throw new Exception("Não foi possível ler o envelope da API.");

            Debug.Log(
                $"[OLLAMA] done={envelope.done}; motivo={envelope.done_reason}; " +
                $"tokens={envelope.eval_count}; " +
                $"carga do modelo={envelope.load_duration / 1e9:0.0}s; " +
                $"total={envelope.total_duration / 1e9:0.0}s."
            );

            if (!string.IsNullOrEmpty(envelope.error))
                throw new Exception("Erro do Ollama: " + envelope.error);

            if (string.IsNullOrWhiteSpace(envelope.response))
                throw new Exception("A resposta da API não contém o campo response.");

            if (envelope.done_reason == "length")
                throw new Exception("Resposta cortada por num_predict (JSON incompleto).");

            string conteudo = ExtrairObjetoJson(envelope.response);
            MazeConfig lido = JsonUtility.FromJson<MazeConfig>(conteudo);

            string relatorio;
            mapaFinal = ConstruirMapaPelaIA(lido.mapa, dimensao, seed, out relatorio);

            RegistrarLog("[OLLAMA] " + relatorio);
        }
        catch (Exception e)
        {
            Debug.LogError($"[OLLAMA] Não foi possível utilizar a resposta da IA: {e.Message}");
            return false;
        }

        if (dungeonGrid == null)
            dungeonGrid = FindAnyObjectByType<DungeonGrid>();

        if (dungeonGrid == null)
        {
            Debug.LogError("[OLLAMA] DungeonGrid não foi encontrado na cena.");
            return false;
        }

        MazeConfig config = new MazeConfig
        {
            largura = dimensao,
            altura = dimensao,
            luzAmbiente = luz,
            seed = seed,
            senha = senha,
            mapa = mapaFinal
        };

        try
        {
            dungeonGrid.ConstruirComConfiguracao(config);

            // Inicia a contagem do tempo líquido do jogo após a construção concluída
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

        Debug.Log($"[OLLAMA] Mapa da IA construído: {dimensao}x{dimensao}.");
        return true;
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

    private string[] ConstruirMapaPelaIA(string[] mapaIA, int n, int seed, out string relatorio)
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

        relatorio =
            $"IA propôs {propostasIA.Count} passagens: {daArvore} aproveitadas, " +
            $"{lacos} laços mantidos, {descartadas} descartadas. " +
            $"Unity completou {completadas}.";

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

    private class AvaliacaoLabirinto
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
        System.Random rng = new System.Random(seed + tentativa);
        string ex1 = TunelExemplo(rng, p), ex2 = TunelExemplo(rng, p);
        ultimosExemplos = new[] { ex1, ex2 };

        return texto + $"Responda só com JSON, por exemplo: {{\"tuneis\":[\"{ex1}\",\"{ex2}\", ...]}}";
    }

    private string[] ultimosExemplos = new string[0];

    private static string TunelExemplo(System.Random rng, PerfilTuneis p)
    {
        const string letras = "FED";
        int tamanho = rng.Next(p.letrasMin, p.letrasMax + 1);
        char[] c = new char[tamanho];
        for (int i = 0; i < tamanho; i++) c[i] = letras[rng.Next(3)];
        return new string(c);
    }

    private IEnumerator GerarPorTuneis(string dificuldade, int n, float luz, int seed, string senha, Action<bool> concluido)
    {
        PerfilTuneis perfil = ObterPerfilTuneis(n);
        int totalTentativas = Mathf.Clamp(tentativasIA, 1, 2);   // inicial + no máximo 1 corretiva
        string correcao = null;

        for (int tentativa = 1; tentativa <= totalTentativas; tentativa++)
        {
            OllamaPedidoLabirinto pedido = new OllamaPedidoLabirinto
            {
                model = modelName,
                prompt = MontarPromptTuneis(n, perfil, seed, tentativa, correcao),
                stream = false,
                format = "json",
                keep_alive = keepAlive,
                options = new OllamaOpcoesLabirinto
                {
                    num_predict = perfil.maxTokens,
                    temperature = Mathf.Max(temperatura, 0.9f),
                    num_ctx = numCtx,
                    seed = seed + tentativa * 7919
                }
            };

            Debug.Log(
                $"[OLLAMA][TÚNEIS] Dificuldade={dificuldade}; seed={seed}; tentativa {tentativa}/{totalTentativas}; " +
                $"modelo={modelName}; {n}x{n}; timeout={tempoLimiteTimeout}s" +
                (correcao != null ? $"; correção enviada: {correcao}" : "")
            );
            RegistrarLog($"[OLLAMA] Gerando labirinto com IA (tentativa {tentativa})...");

            float inicio = Time.realtimeSinceStartup;
            string textoIA = null;
            string doneReason = null;
            bool falhaDeComunicacao = false;

            using (UnityWebRequest www = new UnityWebRequest(ollamaUrl, "POST"))
            {
                www.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(pedido)));
                www.downloadHandler = new DownloadHandlerBuffer();
                www.SetRequestHeader("Content-Type", "application/json");
                www.timeout = Mathf.Max(1, tempoLimiteTimeout);

                yield return www.SendWebRequest();

                float duracao = Time.realtimeSinceStartup - inicio;
                string corpo = www.downloadHandler != null ? www.downloadHandler.text : "";

                if (www.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        OllamaResponseData envelope = JsonUtility.FromJson<OllamaResponseData>(corpo);
                        textoIA = envelope != null ? envelope.response : null;
                        doneReason = envelope != null ? envelope.done_reason : null;
                        Debug.Log(
                            $"[OLLAMA][TÚNEIS] HTTP {www.responseCode} em {duracao:0.0}s; done={doneReason}; " +
                            $"tokens={(envelope != null ? envelope.eval_count : 0)}; resposta: {textoIA}"
                        );
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[OLLAMA][TÚNEIS] Envelope ilegível: {e.Message}");
                    }
                }
                else if (www.result == UnityWebRequest.Result.ProtocolError)
                {
                    // O servidor respondeu, mas com erro (ex.: HTTP 500 quando o JSON é cortado no meio).
                    // É uma falha da resposta, não da conexão: vale a tentativa corretiva.
                    Debug.LogWarning($"[OLLAMA][TÚNEIS] HTTP {www.responseCode} em {duracao:0.0}s: {corpo}");
                }
                else
                {
                    Debug.LogError(
                        $"[OLLAMA][TÚNEIS] Falha de comunicação após {duracao:0.0}s. " +
                        $"Resultado: {www.result}; Erro: {www.error}"
                    );
                    falhaDeComunicacao = true;
                }
            }

            // Timeout ou servidor fora do ar: repetir só atrasaria o jogador.
            if (falhaDeComunicacao) break;

            AvaliacaoLabirinto av = AvaliarTuneis(textoIA, doneReason, n, perfil, seed + tentativa);

            Debug.Log(
                $"[OLLAMA][TÚNEIS] Avaliação tentativa {tentativa}: " +
                (av.aprovado ? "APROVADO" : "REJEITADO (" + av.motivo + ")") + " | " + av.Resumo()
            );

            if (av.aprovado && ConstruirLabirintoAvaliado(av, n, luz, seed, senha))
            {
                RegistrarLog(
                    $"[OLLAMA] IA escavou {av.escavadasIA + av.lacosIA} passagens; Unity completou {av.completadasCS}."
                );
                concluido(true);
                yield break;
            }

            correcao = av.correcao;
            if (tentativa < totalTentativas)
                RegistrarLog("[OLLAMA] Labirinto da IA rejeitado: pedindo nova versão...");
        }

        Debug.LogWarning($"[OLLAMA][TÚNEIS] Nenhuma resposta aprovada para {dificuldade} (seed {seed}): usando fallback matemático.");
        concluido(false);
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

    private AvaliacaoLabirinto AvaliarTuneis(string textoIA, string doneReason, int n, PerfilTuneis perfil, int seedCompletar)
    {
        AvaliacaoLabirinto av = new AvaliacaoLabirinto();
        int r = (n - 1) / 2;
        int salas = r * r;

        List<string> tuneis = ExtrairTuneis(textoIA);

        // Túneis idênticos ao exemplo do prompt foram copiados, não criados: não contam como IA.
        av.tuneisCopiados = tuneis.RemoveAll(t => Array.IndexOf(ultimosExemplos, t) >= 0);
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

        // --- 2) Correção do C#: liga as salas que a IA não alcançou ---
        int[] pai = new int[salas];
        for (int i = 0; i < salas; i++) pai[i] = i;
        foreach (long k in abertas)
        {
            int ra = Raiz(pai, (int)(k / ChaveBase)), rb = Raiz(pai, (int)(k % ChaveBase));
            if (ra != rb) pai[ra] = rb;
        }

        List<Abertura> candidatas = new List<Abertura>();
        for (int y = 0; y < r; y++)
            for (int x = 0; x < r; x++)
            {
                int s = y * r + x;
                if (x < r - 1) candidatas.Add(new Abertura { a = s, b = s + 1 });
                if (y < r - 1) candidatas.Add(new Abertura { a = s, b = s + r });
            }

        System.Random rng = new System.Random(seedCompletar);
        for (int i = candidatas.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            Abertura tmp = candidatas[i]; candidatas[i] = candidatas[j]; candidatas[j] = tmp;
        }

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
        char[][] g = new char[n][];
        for (int y = 0; y < n; y++)
        {
            g[y] = new char[n];
            for (int x = 0; x < n; x++) g[y][x] = '1';
        }
        for (int s = 0; s < salas; s++) g[2 * (s / r) + 1][2 * (s % r) + 1] = '0';
        foreach (long k in abertas)
        {
            int a = (int)(k / ChaveBase), b = (int)(k % ChaveBase);
            g[(a / r) + (b / r) + 1][(a % r) + (b % r) + 1] = '0';
        }

        av.mapa = new string[n];
        for (int y = 0; y < n; y++) av.mapa[y] = new string(g[y]);

        if (av.aprovado)
        {
            try { ConfirmarConectividade(g, n); }
            catch (Exception e) { av.aprovado = false; av.motivo = e.Message; av.correcao = "a estrutura ficou desconectada."; }
        }

        return av;
    }

    // Passagem entre duas salas: (menor, maior) codificado em base 1000 (até 1000 salas).
    private const int ChaveBase = 1000;

    private static long Chave(int a, int b)
    {
        int menor = Mathf.Min(a, b), maior = Mathf.Max(a, b);
        return (long)menor * ChaveBase + maior;
    }

    private bool ConstruirLabirintoAvaliado(AvaliacaoLabirinto av, int n, float luz, int seed, string senha)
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
                largura = n, altura = n, luzAmbiente = luz, seed = seed, senha = senha, mapa = av.mapa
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

        Debug.Log($"[OLLAMA][TÚNEIS] Mapa da IA construído ({n}x{n}):\n" + string.Join("\n", av.mapa));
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
    public void EnviarPromptGenerico(string prompt, Action<string> callbackResposta)
    {
        StartCoroutine(RotinaEnviarPrompt(prompt, callbackResposta));
    }

    // maxTokens, temperaturaPrompt e timeoutSegundos são opcionais: valores <= 0 usam os do relatório.
    private IEnumerator RotinaEnviarPrompt(
        string prompt,
        Action<string> callbackResposta,
        int maxTokens = -1,
        float temperaturaPrompt = -1f,
        int timeoutSegundos = -1)
    {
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
                num_ctx = numCtx   // mesmo valor do aquecimento: evita recarregar o modelo
            }
        };

        string jsonPayload = JsonUtility.ToJson(payload);
        string url = string.IsNullOrWhiteSpace(ollamaUrl)
            ? "http://127.0.0.1:11434/api/generate"
            : ollamaUrl;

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
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

public class TelemetriaManager : MonoBehaviour
{
    public static TelemetriaManager Instance { get; private set; }

    [Header("Métricas da Partida Atual")]
    public string dificuldadeAtual = "facil";
    public float tempoTotalSegundos = 0f;
    public float tempoParadoSegundos = 0f; // Mede a hesitação
    public int dicasUsadas = 0;
    public float penalidadeTotalSegundos = 0f; // soma das penalidades de dica (não entra em tempoTotalSegundos, que é o tempo real)
    public int becosSemSaidaVisitados = 0; // becos DISTINTOS em que o jogador entrou
    public int entradasEmBecos = 0;        // total de entradas (conta repetições)
    public int becosVisitadosComPista = 0; // dos distintos, quantos têm placa (visita necessária)
    public int becosNoMapa = 0;            // estrutura do mapa construído
    public int seedAtual = 0;
    public string idPartida = "-";
    public int errosCharada = 0; // Armazena os erros de senha da porta
    public int puxadasSemEnergia = 0; // Puxou a alavanca antes de acertar a senha

    [Header("Origem dos componentes (IA ou fallback)")]
    public string origemMapa = "-";
    public string origemCharada = "-";

    [Header("Referência e Sensibilidade de Hesitação")]
    public Transform playerTransform;
    [Tooltip("Velocidade mínima (m/s) no plano horizontal para considerar movimento real. Tolerante a ruídos de VR.")]
    public float limiarVelocidadeHesitacao = 0.6f;
    [Tooltip("Depois de uma interação (tecla do teclado, alavanca, totem), ficar parado por este tempo (s) NÃO conta como hesitação.")]
    public float janelaInteracaoSegundos = 6f;
    private float ateQuandoAtivo;

    [Header("Estado do Jogo")]
    public bool cronometroAtivo = false;
    private bool partidaEmAndamento = false;
    private Vector3 ultimaPosicaoJogador;

    [Header("Tempo de referência por dificuldade (segundos)")]
    [Tooltip("Tempo considerado 'esperado' para um jogador médio. Ajuste conforme seus testes.")]
    public float tempoReferenciaFacil = 90f;
    public float tempoReferenciaMedio = 150f;
    public float tempoReferenciaDificil = 240f;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        TentarEncontrarJogador();
    }

    private void Update()
    {
        if (cronometroAtivo)
        {
            tempoTotalSegundos += Time.deltaTime;

            // Rastreia a hesitação (tempo parado)
            ConferirHesitacao();
            ConferirBecos();
        }
    }

    // Entrada em beco: a CABEÇA do jogador (câmera XR ou PC) muda para uma célula sem outra saída.
    private DungeonGrid grid;
    private Vector2Int celulaAnterior;
    private readonly HashSet<Vector2Int> becosVisitados = new HashSet<Vector2Int>();

    private void ConferirBecos()
    {
        if (grid == null) grid = FindAnyObjectByType<DungeonGrid>();
        Camera cam = Camera.main;
        if (grid == null || cam == null) return;

        Vector2Int celula = grid.CelulaDe(cam.transform.position);
        if (celula == celulaAnterior) return;
        celulaAnterior = celula;

        if (!grid.EhBecoSemSaida(celula)) return;

        entradasEmBecos++;
        if (!becosVisitados.Add(celula)) return;

        if (grid.TemPista(celula)) becosVisitadosComPista++;
        RegistrarBecoSemSaida();
    }

    private void ConferirHesitacao()
    {
        if (playerTransform == null)
        {
            TentarEncontrarJogador();
            if (playerTransform == null) return;
        }

        // Calcula a distância apenas no plano XZ (chão), ignorando oscilações de altura do VR/cabeça
        Vector2 posAtualXZ = new Vector2(playerTransform.position.x, playerTransform.position.z);
        Vector2 posAntigaXZ = new Vector2(ultimaPosicaoJogador.x, ultimaPosicaoJogador.z);

        float distXZ = Vector2.Distance(posAtualXZ, posAntigaXZ);
        float velocidadeAtual = distXZ / Mathf.Max(Time.deltaTime, 0.0001f);

        // Se a velocidade horizontal for menor que o limiar, acumula tempo de hesitação
        if (velocidadeAtual < limiarVelocidadeHesitacao && Time.time >= ateQuandoAtivo)
        {
            tempoParadoSegundos += Time.deltaTime;
        }

        ultimaPosicaoJogador = playerTransform.position;
    }

    private void TentarEncontrarJogador()
    {
        if (playerTransform != null) return;

        // 1. Busca por Tag "Player"
        GameObject p = GameObject.FindWithTag("Player");

        // 2. Busca por nome do GameObject
        if (p == null) p = GameObject.Find("Player");

        // 3. Busca por CharacterController ativo na cena
        if (p == null)
        {
            CharacterController cc = FindAnyObjectByType<CharacterController>();
            if (cc != null) p = cc.gameObject;
        }

        // 4. Busca pela Câmera Principal
        if (p == null && Camera.main != null)
        {
            p = Camera.main.gameObject;
        }

        if (p != null)
        {
            playerTransform = p.transform;
            ultimaPosicaoJogador = playerTransform.position;
            Debug.Log($"[Telemetria] Jogador conectado com sucesso para telemetria: '{p.name}'");
        }
        else
        {
            Debug.LogWarning("[Telemetria] Jogador ainda não encontrado na cena. Verifique se o Player possui a Tag 'Player' ou um CharacterController.");
        }
    }

    // --- CONTROLE DE PARTIDA ---

    public void PrepararNovaPartida(string dificuldade)
    {
        dificuldadeAtual = dificuldade;
        tempoTotalSegundos = 0f;
        tempoParadoSegundos = 0f;
        dicasUsadas = 0;
        penalidadeTotalSegundos = 0f;
        becosSemSaidaVisitados = 0;
        entradasEmBecos = 0;
        becosVisitadosComPista = 0;
        becosNoMapa = 0;
        becosVisitados.Clear();
        celulaAnterior = new Vector2Int(int.MinValue, int.MinValue);
        puxadasSemEnergia = 0;
        ateQuandoAtivo = 0f;
        origemMapa = "-";
        origemCharada = "-";
        errosCharada = 0;
        cronometroAtivo = false;
        partidaEmAndamento = true;

        TentarEncontrarJogador();

        Debug.Log($"[Telemetria] Métricas resetadas para a dificuldade: {dificuldade}. Aguardando labirinto carregar...");
    }

    private System.Random rngTexto = new System.Random(0);

    /// Seed da partida: identifica o registro e fixa os sorteios de texto do comentário.
    /// O relógio entra só no nome do registro, nunca em sorteio.
    public void RegistrarSeed(int seed)
    {
        seedAtual = seed;
        idPartida = System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture) + "_" + seed;
        rngTexto = new System.Random(unchecked(seed * 31 + 23));
    }

    public void IniciarCronometro()
    {
        if (partidaEmAndamento)
        {
            if (grid == null) grid = FindAnyObjectByType<DungeonGrid>();
            if (grid != null) becosNoMapa = grid.ContarBecosNoMapa();

            TentarEncontrarJogador();
            if (playerTransform != null)
            {
                ultimaPosicaoJogador = playerTransform.position;
            }

            cronometroAtivo = true;
            Debug.Log($"[Telemetria] Cronômetro INICIADO para o labirinto ({dificuldadeAtual}).");
        }
    }

    public void IniciarPartida(string dificuldade)
    {
        PrepararNovaPartida(dificuldade);
        IniciarCronometro();
    }

    public void PararCronometro()
    {
        cronometroAtivo = false;
    }

    /// <summary>
    /// Partida abandonada no meio (botão "Sair da Partida"): para o cronômetro e encerra a partida
    /// SEM emitir relatório. Os eventos registrados depois disso são ignorados.
    /// </summary>
    public void AbandonarPartida()
    {
        bool estavaEmAndamento = partidaEmAndamento;

        PararCronometro();
        partidaEmAndamento = false;

        if (estavaEmAndamento)
            TelemetriaExportador.Exportar(this, "abandonada");

        if (estavaEmAndamento)
            Debug.Log($"[Telemetria] Partida ABANDONADA ({dificuldadeAtual}) após {tempoTotalSegundos:0.0}s. Nenhum relatório emitido.");
    }

    // --- REGISTRO DE EVENTOS ---

    public void RegistrarDicaUsada()
    {
        if (partidaEmAndamento)
        {
            dicasUsadas++;
            Debug.Log($"[Telemetria] Dica registrada! Total: {dicasUsadas}");
        }
    }

    public void RegistrarPenalidade(float segundos)
    {
        if (partidaEmAndamento) penalidadeTotalSegundos += segundos;
    }

    public void RegistrarBecoSemSaida()
    {
        if (partidaEmAndamento)
        {
            becosSemSaidaVisitados++;
            Debug.Log($"[Telemetria] Beco sem saída registrado! Total: {becosSemSaidaVisitados}");
        }
    }

    public void RegistrarErroSenha()
    {
        if (partidaEmAndamento)
        {
            errosCharada++;
            Debug.Log($"[Telemetria] Erro de senha registrado! Total: {errosCharada}");
        }
    }

    public void RegistrarErroCharada()
    {
        RegistrarErroSenha();
    }

    public void RegistrarPuxadaSemEnergia()
    {
        if (partidaEmAndamento)
        {
            puxadasSemEnergia++;
            Debug.Log($"[Telemetria] Puxada de alavanca sem energia registrada! Total: {puxadasSemEnergia}");
        }
    }

    // Chamado pelo teclado, pela alavanca e pelo totem: o jogador está resolvendo o puzzle, não hesitando.
    public void RegistrarInteracao()
    {
        if (partidaEmAndamento) ateQuandoAtivo = Time.time + janelaInteracaoSegundos;
    }

    // --- ORIGEM DOS COMPONENTES (chamado pelo OllamaMazeManager) ---

    public void RegistrarOrigemMapa(string origem)
    {
        if (partidaEmAndamento) origemMapa = origem;
    }

    public void RegistrarOrigemCharada(string origem)
    {
        if (partidaEmAndamento) origemCharada = origem;
    }

    // --- INTERPRETAÇÃO DOS NÚMEROS (C#) ---
    // O C# decide O QUE merece comentário (o "destaque" da partida). A IA só escolhe as palavras,
    // e o C# confere se o texto fala do que aconteceu. Se não, usa um texto local específico.

    private enum Categoria { Perfeito, Dicas, Senha, Alavanca, Becos, RitmoRapido, RitmoLento, Hesitacao }

    private struct Destaque
    {
        public Categoria categoria;
        public float peso;        // 0 a 1: o quanto isso merece ser o assunto do comentário
        public bool elogio;       // true = positivo
        public string fato;       // frase factual, já interpretada pelo C#
        public int quantidade;    // dicas, erros, puxadas ou becos; 0 nas demais
    }

    private Destaque destaquePrincipal;
    private bool temSecundario;
    private Destaque destaqueSecundario;

    private float TempoReferencia()
    {
        switch (dificuldadeAtual)
        {
            case "medio":
            case "normal":
                return tempoReferenciaMedio;
            case "dificil":
                return tempoReferenciaDificil;
            default:
                return tempoReferenciaFacil;
        }
    }

    // Só conta como hesitação se for MUITO tempo parado (e fora das interações com o puzzle).
    private bool Hesitou()
    {
        float proporcao = tempoParadoSegundos / Mathf.Max(1f, tempoTotalSegundos);
        return tempoParadoSegundos >= 25f && proporcao >= 0.35f;
    }

    private static string Contar(int n, string singular, string plural)
    {
        return n == 1 ? "1 " + singular : n + " " + plural;
    }

    private static Destaque Novo(Categoria categoria, float peso, bool elogio, string fato, int quantidade)
    {
        Destaque d = new Destaque();
        d.categoria = categoria;
        d.peso = peso;
        d.elogio = elogio;
        d.fato = fato;
        d.quantidade = quantidade;
        return d;
    }

    private List<Destaque> CalcularDestaques()
    {
        List<Destaque> lista = new List<Destaque>();

        float razao = tempoTotalSegundos / Mathf.Max(1f, TempoReferencia());
        float proporcaoParado = tempoParadoSegundos / Mathf.Max(1f, tempoTotalSegundos);

        if (dicasUsadas > 0)
        {
            float peso = dicasUsadas >= 5 ? 1f : dicasUsadas >= 3 ? 0.85f : dicasUsadas == 2 ? 0.6f : 0.45f;
            string extra = dicasUsadas >= 3 ? ", bem mais do que o esperado" : "";

            lista.Add(Novo(Categoria.Dicas, peso, false,
                $"O jogador pediu {Contar(dicasUsadas, "dica", "dicas")} no totem de ajuda{extra}.", dicasUsadas));
        }

        if (errosCharada > 0)
        {
            float peso = errosCharada >= 3 ? 0.9f : errosCharada == 2 ? 0.7f : 0.5f;

            lista.Add(Novo(Categoria.Senha, peso, false,
                $"O jogador errou a senha no teclado {Contar(errosCharada, "vez", "vezes")} antes de acertar.", errosCharada));
        }

        if (puxadasSemEnergia > 0)
        {
            float peso = puxadasSemEnergia >= 3 ? 0.7f : puxadasSemEnergia == 2 ? 0.5f : 0.35f;

            lista.Add(Novo(Categoria.Alavanca, peso, false,
                $"O jogador puxou a alavanca {Contar(puxadasSemEnergia, "vez", "vezes")} antes de ela ter energia, ou seja, antes de acertar a senha.", puxadasSemEnergia));
        }

        if (becosSemSaidaVisitados > 0)
        {
            float peso = becosSemSaidaVisitados >= 3 ? 0.7f : becosSemSaidaVisitados == 2 ? 0.5f : 0.3f;

            lista.Add(Novo(Categoria.Becos, peso, false,
                $"O jogador entrou em {Contar(becosSemSaidaVisitados, "beco sem saída", "becos sem saída")}.", becosSemSaidaVisitados));
        }

        if (razao < 0.7f)
            lista.Add(Novo(Categoria.RitmoRapido, 0.7f, true, "O jogador terminou bem mais rápido do que o esperado.", 0));
        else if (razao >= 1.6f)
            lista.Add(Novo(Categoria.RitmoLento, 0.7f, false, "O jogador demorou muito mais do que o esperado para sair.", 0));
        else if (razao >= 1.1f)
            lista.Add(Novo(Categoria.RitmoLento, 0.4f, false, "O jogador levou um pouco mais de tempo do que o esperado.", 0));

        if (Hesitou())
            lista.Add(Novo(Categoria.Hesitacao, proporcaoParado >= 0.5f ? 0.8f : 0.6f, false,
                "O jogador passou boa parte do tempo parado, sem interagir com nada.", 0));

        bool algumaFalha = dicasUsadas > 0 || errosCharada > 0 || puxadasSemEnergia > 0
                           || becosSemSaidaVisitados > 0 || Hesitou() || razao >= 1.1f;

        if (!algumaFalha)
            lista.Add(Novo(Categoria.Perfeito, 0.9f, true,
                "O jogador completou o labirinto sem errar a senha, sem pedir dicas e sem entrar em becos sem saída.", 0));

        if (lista.Count == 0)
            lista.Add(Novo(Categoria.Perfeito, 0.5f, true, "O jogador completou o labirinto.", 0));

        lista.Sort((a, b) => b.peso.CompareTo(a.peso));
        return lista;
    }

    private void EscolherDestaques()
    {
        List<Destaque> destaques = CalcularDestaques();

        destaquePrincipal = destaques[0];

        temSecundario = destaques.Count > 1
                        && destaques[1].peso >= 0.4f
                        && destaques[1].categoria != destaquePrincipal.categoria;

        if (temSecundario) destaqueSecundario = destaques[1];
    }

    private string LinhaDeEstatisticas()
    {
        int min = (int)(tempoTotalSegundos / 60);
        int seg = (int)(tempoTotalSegundos % 60);
        int segParado = (int)tempoParadoSegundos;

        return $"Tempo: {min}m{seg:00}s ({dificuldadeAtual}) | Hesitação: {segParado}s | Dicas: {dicasUsadas} | " +
               $"Becos: {becosSemSaidaVisitados} | Erros de senha: {errosCharada} | Alavanca sem energia: {puxadasSemEnergia}\n" +
               $"Mapa: {origemMapa} | Charada: {origemCharada}";
    }

    // --- PROMPT DA IA ---

    private static readonly string[] EstilosCritica =
    {
        "sarcástico e seco, como um computador de testes frio",
        "irônico, como um professor que já viu esse erro mil vezes",
        "dramático, como um narrador de documentário exagerando uma tragédia pequena",
        "debochado, mas educado, como um mordomo"
    };

    private static readonly string[] EstilosElogio =
    {
        "impressionado, mas com frieza científica",
        "empolgado, como um narrador esportivo",
        "elogio contido, quase desconfiado"
    };

    private struct Exemplo
    {
        public Categoria categoria;
        public bool elogio;
        public string fato;
        public string frase;

        public Exemplo(Categoria categoria, bool elogio, string fato, string frase)
        {
            this.categoria = categoria;
            this.elogio = elogio;
            this.fato = fato;
            this.frase = frase;
        }
    }

    // O exemplo é SEMPRE de outro assunto: o modelo aprende o estilo sem poder copiar o conteúdo.
    private static readonly Exemplo[] Exemplos =
    {
        new Exemplo(Categoria.Dicas, false, "O jogador pediu 4 dicas no totem de ajuda, bem mais do que o esperado.",
            "Quatro dicas no totem: o labirinto começou a duvidar da sua autoestima."),
        new Exemplo(Categoria.Senha, false, "O jogador errou a senha no teclado 3 vezes antes de acertar.",
            "Três tentativas no teclado: a porta já decorou o seu desespero."),
        new Exemplo(Categoria.Alavanca, false, "O jogador puxou a alavanca 2 vezes antes de ela ter energia, ou seja, antes de acertar a senha.",
            "Puxou a alavanca sem energia duas vezes: otimismo admirável, física nem tanto."),
        new Exemplo(Categoria.Becos, false, "O jogador entrou em 3 becos sem saída.",
            "Três becos sem saída visitados: turismo completo pelo labirinto."),
        new Exemplo(Categoria.RitmoLento, false, "O jogador demorou muito mais do que o esperado para sair.",
            "Demorou bem mais que o esperado, mas chegou: a paciência do labirinto agradece."),
        new Exemplo(Categoria.Hesitacao, false, "O jogador passou boa parte do tempo parado, sem interagir com nada.",
            "Passou metade do tempo parado: o labirinto estranhou tanta contemplação."),
        new Exemplo(Categoria.Perfeito, true, "O jogador completou o labirinto sem errar a senha, sem pedir dicas e sem entrar em becos sem saída.",
            "Uau, impressionante! Nenhum erro, nenhuma dica: o labirinto está quase constrangido."),
        new Exemplo(Categoria.RitmoRapido, true, "O jogador terminou bem mais rápido do que o esperado.",
            "Saiu tão rápido que o labirinto nem teve tempo de ser misterioso.")
    };

    private Exemplo EscolherExemplo(Destaque principal)
    {
        List<Exemplo> candidatos = new List<Exemplo>();

        foreach (Exemplo e in Exemplos)
        {
            if (e.categoria != principal.categoria && e.elogio == principal.elogio)
                candidatos.Add(e);
        }

        if (candidatos.Count == 0) return Exemplos[0];

        return candidatos[rngTexto.Next(candidatos.Count)];
    }

    private string MontarPrompt()
    {
        Destaque p = destaquePrincipal;

        string[] estilos = p.elogio ? EstilosElogio : EstilosCritica;
        string estilo = estilos[rngTexto.Next(estilos.Length)];

        Exemplo ex = EscolherExemplo(p);
        string segundo = temSecundario ? $"DESTAQUE 2: {destaqueSecundario.fato}\n" : "";

        return
            "Você escreve o comentário final de um jogo de labirinto.\n" +
            "Escreva UMA frase em português do Brasil, com no máximo 22 palavras.\n" +
            $"ESTILO: {estilo}.\n" +
            "O comentário deve ser SOBRE o destaque abaixo e só sobre ele. Não mencione nada que não esteja nos destaques. " +
            "Se citar uma quantidade, use algarismos. Sem aspas, sem título, sem lista.\n\n" +
            "EXEMPLO (outro jogador, outro assunto):\n" +
            $"DESTAQUE 1: {ex.fato}\n" +
            $"Frase: {ex.frase}\n\n" +
            "AGORA:\n" +
            $"DESTAQUE 1: {p.fato}\n" +
            segundo +
            "Frase:";
    }

    // --- PROCESSAMENTO DA IA (OLLAMA) ---

    public void FinalizarPartidaEEmitirRelatorio()
    {
        Debug.Log($"[Telemetria] Finalizar chamado. partidaEmAndamento = {partidaEmAndamento}");

        if (!partidaEmAndamento) return;

        PararCronometro();
        partidaEmAndamento = false;

        TelemetriaExportador.Exportar(this, "concluida");

        EscolherDestaques();

        Debug.Log(
            $"[Telemetria] Destaque principal: {destaquePrincipal.categoria} (peso {destaquePrincipal.peso:0.00}) | " +
            $"secundário: {(temSecundario ? destaqueSecundario.categoria.ToString() : "nenhum")} | {destaquePrincipal.fato}"
        );

        string promptTelemetria = MontarPrompt();

        // Congela os valores agora: a resposta da IA pode chegar depois de outra partida ter começado.
        FatosPartida fatos = new FatosPartida
        {
            idPartida = idPartida, seed = seedAtual, dificuldade = dificuldadeAtual,
            tempoRealSegundos = tempoTotalSegundos, penalidadeSegundos = penalidadeTotalSegundos,
            tempoComPenalidadeSegundos = tempoTotalSegundos + penalidadeTotalSegundos, hesitacaoSegundos = tempoParadoSegundos,
            dicas = dicasUsadas, becos = becosSemSaidaVisitados, erros = errosCharada, alavanca = puxadasSemEnergia
        };
        string estatisticas = LinhaDeEstatisticas();

        if (TerminalConsole.Instance != null)
        {
            TerminalConsole.Instance.EscreverLog("[TELEMETRIA] Partida concluída! Enviando métricas para análise da IA...");
        }

        OllamaMazeManager manager = FindAnyObjectByType<OllamaMazeManager>();
        if (manager != null)
        {
            manager.EnviarPromptGenerico(promptTelemetria,
                r => ExibirRelatorioNoTerminal(r, fatos, estatisticas, promptTelemetria), unchecked(seedAtual + 500009));
        }
        else
        {
            Debug.LogError("[TelemetriaManager] OllamaMazeManager não encontrado na cena!");
            ExibirRelatorioNoTerminal(null, fatos, estatisticas, promptTelemetria);
        }
    }

    private void ExibirRelatorioNoTerminal(string respostaIA, FatosPartida fatos, string estatisticas, string prompt)
    {
        string texto = null;
        bool veioDaIA = false;
        string candidato = "", motivo = "";

        if (!string.IsNullOrWhiteSpace(respostaIA))
        {
            candidato = CortarNaUltimaFrase(respostaIA);

            if (RelatorioValido(candidato, out motivo))
            {
                texto = candidato;
                veioDaIA = true;
            }
            else
            {
                Debug.LogWarning($"[Telemetria] Frase da IA rejeitada ({motivo}): \"{candidato}\". Usando o texto local.");
            }
        }

        if (texto == null) texto = GerarRelatorioTemplate();

        AuditoriaTextual.Registrar(fatos, prompt, respostaIA, candidato, motivo, texto, veioDaIA);

        Debug.Log($"[Telemetria] Relatório ({(veioDaIA ? "IA" : "template local")}): {texto}");

        if (TerminalConsole.Instance != null)
        {
            TerminalConsole.Instance.MostrarRelatorio(
                veioDaIA ? "=== RELATÓRIO DE DESEMPENHO (IA) ===" : "=== RELATÓRIO DE DESEMPENHO (LOCAL) ===",
                estatisticas + "\n" + texto);
        }
        else
        {
            Debug.LogWarning("[Telemetria] TerminalConsole.Instance é NULO: o relatório só aparece no Console da Unity.");
        }
    }

    // --- VALIDAÇÃO DA FRASE DA IA ---

    private static Regex Padrao(string expressao)
    {
        return new Regex(expressao, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static readonly Dictionary<Categoria, Regex> Padroes = new Dictionary<Categoria, Regex>
    {
        { Categoria.Dicas, Padrao("\\bdicas?\\b|\\btotem\\b|\\bajud|\\bmuleta") },
        { Categoria.Senha, Padrao("\\bsenhas?\\b|\\bteclado|\\bc[óo]digo") },
        { Categoria.Alavanca, Padrao("\\balavanca|\\benergia|\\bpux") },
        { Categoria.Becos, Padrao("\\bbeco") },
        { Categoria.RitmoRapido, Padrao("\\brápid|\\brapid|\\blent[oa]s?\\b|\\bdemor|\\bveloz|\\bpressa\\b|\\bdevagar\\b|\\britmo\\b|\\bágil\\b|\\bagil\\b|\\bacelerad") },
        { Categoria.RitmoLento, Padrao("\\brápid|\\brapid|\\blent[oa]s?\\b|\\bdemor|\\bveloz|\\bpressa\\b|\\bdevagar\\b|\\britmo\\b|\\bágil\\b|\\bagil\\b|\\bacelerad") },
        { Categoria.Hesitacao, Padrao("\\bparad[oa]s?\\b|\\bhesit|\\bparalis|\\btravou|\\bdúvida|\\bpausa|\\bimóvel|\\bimovel") }
    };

    private static readonly Regex PadraoLamento = Padrao("pena que|infelizmente|decepcion|\\blament|tropeç|tropec|\\bfalhou\\b");

    // Confere se a frase fala do destaque, não inventa assuntos e só usa números que existem.
    private bool RelatorioValido(string texto, out string motivo)
    {
        motivo = "";

        if (string.IsNullOrWhiteSpace(texto)) { motivo = "vazia"; return false; }
        if (texto.Length < 15 || texto.Length > 220) { motivo = "tamanho fora do esperado"; return false; }

        HashSet<Categoria> permitidas = new HashSet<Categoria>();
        AdicionarPermitidas(permitidas, destaquePrincipal);
        if (temSecundario) AdicionarPermitidas(permitidas, destaqueSecundario);

        // 1) não pode falar de algo que não aconteceu
        foreach (KeyValuePair<Categoria, Regex> par in Padroes)
        {
            if (permitidas.Contains(par.Key)) continue;

            if (par.Value.IsMatch(texto))
            {
                motivo = "fala de " + par.Key + ", que não é um destaque";
                return false;
            }
        }

        // 1b) num jogo perfeito, nada de lamento nem acusação
        if (destaquePrincipal.categoria == Categoria.Perfeito && PadraoLamento.IsMatch(texto))
        {
            motivo = "critica um jogo perfeito";
            return false;
        }

        // 2) precisa falar do destaque principal
        if (destaquePrincipal.categoria != Categoria.Perfeito &&
            !Padroes[destaquePrincipal.categoria].IsMatch(texto))
        {
            motivo = "não fala do destaque principal (" + destaquePrincipal.categoria + ")";
            return false;
        }

        // 3) números: só os que vieram dos fatos
        HashSet<string> numerosOk = new HashSet<string>();
        if (destaquePrincipal.quantidade > 0) numerosOk.Add(destaquePrincipal.quantidade.ToString());
        if (temSecundario && destaqueSecundario.quantidade > 0) numerosOk.Add(destaqueSecundario.quantidade.ToString());

        foreach (Match m in Regex.Matches(texto, @"\d+"))
        {
            if (!numerosOk.Contains(m.Value))
            {
                motivo = "número inventado (" + m.Value + ")";
                return false;
            }
        }

        return true;
    }

    private static void AdicionarPermitidas(HashSet<Categoria> permitidas, Destaque d)
    {
        permitidas.Add(d.categoria);

        // Ritmo rápido e lento compartilham vocabulário.
        if (d.categoria == Categoria.RitmoRapido) permitidas.Add(Categoria.RitmoLento);
        if (d.categoria == Categoria.RitmoLento) permitidas.Add(Categoria.RitmoRapido);

        // Estes fatos citam a senha, as dicas e os becos na própria descrição.
        if (d.categoria == Categoria.Alavanca) permitidas.Add(Categoria.Senha);

        if (d.categoria == Categoria.Perfeito)
        {
            permitidas.Add(Categoria.Senha);
            permitidas.Add(Categoria.Dicas);
            permitidas.Add(Categoria.Becos);
            permitidas.Add(Categoria.Alavanca);
        }
    }

    private string CortarNaUltimaFrase(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";

        texto = texto.Trim();

        // O modelo às vezes repete o "Frase:" do exemplo: fica só o que vem depois do último.
        int idx = texto.LastIndexOf("Frase:", System.StringComparison.OrdinalIgnoreCase);
        if (idx >= 0) texto = texto.Substring(idx + 6).Trim();

        // Só a primeira linha com conteúdo (o modelo pode continuar "conversando").
        foreach (string linha in texto.Split('\n'))
        {
            string l = linha.Trim().Trim('"', '\u201C', '\u201D');
            if (l.Length == 0) continue;

            if (l.StartsWith("DESTAQUE", System.StringComparison.OrdinalIgnoreCase) ||
                l.StartsWith("EXEMPLO", System.StringComparison.OrdinalIgnoreCase) ||
                l.StartsWith("AGORA", System.StringComparison.OrdinalIgnoreCase) ||
                l.StartsWith("ESTILO", System.StringComparison.OrdinalIgnoreCase))
                continue;

            texto = l;
            break;
        }

        if (texto.Length == 0) return texto;

        char ultimo = texto[texto.Length - 1];
        if (ultimo == '.' || ultimo == '!' || ultimo == '?' || ultimo == '\u2026') return texto;

        int corte = texto.LastIndexOfAny(new[] { '.', '!', '?', '\u2026' });
        if (corte > 15) return texto.Substring(0, corte + 1);

        return texto;
    }

    // --- TEXTO LOCAL (quando a IA falha ou a frase não passa na validação) ---

    private string GerarRelatorioTemplate()
    {
        Destaque d = destaquePrincipal;
        int n = d.quantidade;
        string[] opcoes;

        switch (d.categoria)
        {
            case Categoria.Dicas:
                opcoes = new[]
                {
                    $"Pediu {Contar(n, "dica", "dicas")} ao totem: confiar no próprio raciocínio claramente não é o seu forte.",
                    $"{Contar(n, "dica", "dicas")} no totem. O labirinto agradece a visita; a autoestima, nem tanto.",
                    $"O totem de ajuda ganhou um cliente fiel: {Contar(n, "dica", "dicas")} nesta partida."
                };
                break;

            case Categoria.Senha:
                opcoes = new[]
                {
                    $"Errou a senha {Contar(n, "vez", "vezes")} no teclado: a porta já está se acostumando com você.",
                    $"{Contar(n, "tentativa errada", "tentativas erradas")} no teclado: a porta anda impressionada com a sua persistência."
                };
                break;

            case Categoria.Alavanca:
                opcoes = new[]
                {
                    $"Puxou a alavanca {Contar(n, "vez", "vezes")} sem energia: otimismo admirável, lógica nem tanto.",
                    $"A alavanca sem energia foi puxada {Contar(n, "vez", "vezes")}: ela não funciona só com força de vontade."
                };
                break;

            case Categoria.Becos:
                opcoes = new[]
                {
                    $"Visitou {Contar(n, "beco sem saída", "becos sem saída")}: turismo completo pelo labirinto.",
                    $"{Contar(n, "beco sem saída", "becos sem saída")} no currículo: quem não se perde também não descobre atalhos."
                };
                break;

            case Categoria.RitmoRapido:
                opcoes = new[]
                {
                    "Saiu bem mais rápido do que o esperado: impressionante, quase suspeito.",
                    "Tão rápido que o labirinto nem teve tempo de parecer difícil."
                };
                break;

            case Categoria.RitmoLento:
                opcoes = new[]
                {
                    "Demorou mais do que o esperado, mas chegou: a paciência também é uma estratégia.",
                    "Sem pressa nenhuma: o labirinto aproveitou a companhia por mais tempo que o previsto."
                };
                break;

            case Categoria.Hesitacao:
                opcoes = new[]
                {
                    "Passou boa parte do tempo parado: o labirinto também precisa de quem pense, mas aqui exagerou.",
                    "Muito tempo parado olhando as paredes: elas não têm as respostas."
                };
                break;

            default:
                opcoes = new[]
                {
                    "Uau, impressionante! Sem erros, sem dicas e sem becos: o labirinto está quase constrangido.",
                    "Sensacional! Nem uma dica, nem um erro: o computador central anotou o seu nome."
                };
                break;
        }

        return opcoes[rngTexto.Next(opcoes.Length)];
    }
}
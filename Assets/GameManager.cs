using System.Collections.Generic;
using UnityEngine;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    [Header("Referências de UI")]
    public GameObject victoryPanel;
    public TextMeshProUGUI timeText;
    public TextMeshProUGUI hudTimerText;

    [Header("Botão Sair/Abandonar Partida (VR)")]
    [Tooltip("Canvas World Space no controle esquerdo com o botão que chama RetornarLobby(). Fica visível durante toda a partida (inclusive na tela de vitória) até voltar ao lobby.")]
    public GameObject botaoAbandonar;

    [Header("Configurações do Lobby")]
    public Transform lobbySpawnPoint;
    [Tooltip("Raiz do jogador: o XR Origin (XR Rig) no Quest ou o FPSController no PC.")]
    public GameObject player;

    [Header("Ajuste de Altura do Retorno")]
    [Tooltip("Usado só se não houver chão (collider) abaixo do SpawnPoint. Com chão, o jogador é colocado exatamente sobre ele.")]
    public float alturaExtraTeleporte = 2.5f;

    [Tooltip("Folga acima do chão encontrado, em metros (evita nascer dentro do piso).")]
    public float folgaSobreChao = 0.02f;

    private float tempoDecorrido = 0f;
    private bool partidaRodando = false;
    private bool emLabirinto = false;      // do início da partida até voltar ao lobby (inclui a vitória)
    private bool vitoriaDisparada = false;

    // Último segundo escrito no HUD: o texto só é refeito quando o segundo muda (antes era a cada
    // quadro, gerando uma string nova e regenerando a malha do TextMeshPro 72 vezes por segundo).
    private int segundoExibido = -1;

    // Locomotion providers do XR Origin desligados na vitória (reativados em RetornarLobby).
    private readonly List<LocomotionProvider> locomocaoBloqueada = new List<LocomotionProvider>();

    public bool PartidaRodando => partidaRodando;
    /// Cronômetro mostrado ao jogador (tempo real + penalidades de dica).
    public float TempoDecorrido => tempoDecorrido;
    /// Disparado a cada penalidade de dica, com os segundos somados (usado pelo visor de pulso).
    public static event System.Action<float> AoPenalizar;
    public bool EmLabirinto => emLabirinto;

    void Awake()
    {
        if (Instance == null) Instance = this;
    }

    void Start()
    {
        AtualizarBotaoAbandonar();
    }

    void Update()
    {
        if (partidaRodando)
        {
            tempoDecorrido += Time.deltaTime;

            if (Mathf.FloorToInt(tempoDecorrido) != segundoExibido)
                AtualizarRelogioNaTela();
        }
    }

    public void IniciarPartida()
    {
        tempoDecorrido = 0f;
        partidaRodando = true;
        emLabirinto = true;
        vitoriaDisparada = false;

        LiberarLocomocao();

        if (victoryPanel != null)
            victoryPanel.SetActive(false);

        AtualizarBotaoAbandonar();
    }

    public void FinalizarPartida()
    {
        Vitoria();
    }

    public void Vitoria()
    {
        if (vitoriaDisparada) return; // vários gatilhos (soleira, porta) não repetem som/tempo
        if (!partidaRodando) return;  // no lobby ou durante a geração não há partida para vencer
        vitoriaDisparada = true;

        partidaRodando = false;
        AtualizarBotaoAbandonar(); // o botão Sair continua visível até voltar ao lobby

        // Bloqueia o jogador na hora: ele já saiu e só pode escolher "Retornar ao Lobby".
        // No VR isso impede andar/teleportar para o vazio além da porta.
        BloquearLocomocao();

        FPSController fpsJogador = ObterJogador();
        if (fpsJogador != null) fpsJogador.BloquearMovimento(true);
        GerenciadorSom.Tocar(TipoSom.Vitoria);

        int minutos = Mathf.FloorToInt(tempoDecorrido / 60F);
        int segundos = Mathf.FloorToInt(tempoDecorrido % 60F);

        if (timeText != null)
        {
            timeText.text = $"Parabéns! Você escapou em {minutos:00}:{segundos:00}";
        }

        if (victoryPanel != null)
            victoryPanel.SetActive(true);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (TerminalConsole.Instance != null)
            TerminalConsole.Instance.EscreverLog($"[JOGO] Vitória! Tempo final: {minutos:00}:{segundos:00}");
    }

    private FPSController ObterJogador()
    {
        if (player != null)
        {
            FPSController fps = player.GetComponent<FPSController>();
            if (fps != null && fps.isActiveAndEnabled) return fps;
        }

        return FindAnyObjectByType<FPSController>();
    }

    private void AtualizarRelogioNaTela()
    {
        segundoExibido = Mathf.FloorToInt(tempoDecorrido);

        if (hudTimerText != null)
        {
            int minutos = Mathf.FloorToInt(tempoDecorrido / 60F);
            int segundos = Mathf.FloorToInt(tempoDecorrido % 60F);
            hudTimerText.text = $"Tempo: {minutos:00}:{segundos:00}";
        }
    }

    private void AtualizarBotaoAbandonar()
    {
        if (botaoAbandonar != null)
            botaoAbandonar.SetActive(emLabirinto);

        AtualizarVisibilidadeRelogio();
    }

    // No VR o tempo aparece só no visor do controle (VisorTempoPulso). No PC não há controle:
    // o relógio da tela aparece, mas apenas durante a partida.
    private void AtualizarVisibilidadeRelogio()
    {
        if (hudTimerText == null) return;

        XROrigin xr = ObterXROrigin();
        bool emVR = xr != null && xr.isActiveAndEnabled;
        hudTimerText.gameObject.SetActive(emLabirinto && !emVR);
    }

    // ------------------------------------------------------------------
    // Locomoção do XR Origin
    // ------------------------------------------------------------------

    /// <summary>
    /// Desliga movimento contínuo, teleporte, grab move, escalada e pulo. Giro (snap) e gravidade
    /// continuam: o jogador pode olhar em volta e não flutua.
    /// </summary>
    private void BloquearLocomocao()
    {
        XROrigin xr = ObterXROrigin();
        if (xr == null) return;

        foreach (LocomotionProvider p in xr.GetComponentsInChildren<LocomotionProvider>(true))
        {
            if (p == null || !p.enabled) continue;

            string tipo = p.GetType().Name;
            if (tipo.Contains("Turn") || tipo.Contains("Gravity")) continue;

            p.enabled = false;
            locomocaoBloqueada.Add(p);
        }

        if (locomocaoBloqueada.Count > 0)
            Debug.Log($"[GameManager] Vitória: locomoção bloqueada ({locomocaoBloqueada.Count} provider(s)).");
    }

    private void LiberarLocomocao()
    {
        foreach (LocomotionProvider p in locomocaoBloqueada)
            if (p != null) p.enabled = true;

        locomocaoBloqueada.Clear();
    }

    private XROrigin ObterXROrigin()
    {
        XROrigin xr = null;

        if (player != null)
        {
            xr = player.GetComponentInChildren<XROrigin>();
            if (xr == null) xr = player.GetComponentInParent<XROrigin>();
        }

        return xr != null ? xr : FindAnyObjectByType<XROrigin>();
    }

    /// <summary>Atalho para o botão "Sair da Partida": mesmo efeito de RetornarLobby().</summary>
    public void AbandonarPartida()
    {
        RetornarLobby();
    }

    /// <summary>
    /// Volta ao lobby. Funciona tanto depois da vitória quanto com a partida abandonada no meio:
    /// para os dois cronômetros (GameManager e Telemetria), limpa o labirinto e leva o XR Origin
    /// (ou o FPSController no PC) até o LobbySpawnPoint.
    /// </summary>
    public void RetornarLobby()
    {
        bool abandonou = partidaRodando;

        // 1. Encerra os cronômetros e devolve a locomoção (bloqueada na vitória).
        partidaRodando = false;
        emLabirinto = false;
        vitoriaDisparada = false;
        AtualizarBotaoAbandonar();
        LiberarLocomocao();

        if (TelemetriaManager.Instance != null)
        {
            // Abandono: encerra sem relatório. Depois da vitória a telemetria já foi finalizada,
            // e AbandonarPartida() só garante que o cronômetro está parado.
            TelemetriaManager.Instance.AbandonarPartida();
        }

        if (victoryPanel != null) victoryPanel.SetActive(false);

        // 2. Limpa o labirinto antigo (e restaura a luz do lobby).
        DungeonGrid grid = FindAnyObjectByType<DungeonGrid>();
        if (grid != null) grid.ClearDungeon();

        // A alavanca é um objeto da cena (não é filha do labirinto): volta ao estado inicial.
        AlavancaController alavanca = FindAnyObjectByType<AlavancaController>(FindObjectsInactive.Include);
        if (alavanca != null) alavanca.Resetar();

        // 3. Leva o jogador ao lobby.
        if (player != null && lobbySpawnPoint != null)
        {
            Vector3 destino = ProcurarChao(lobbySpawnPoint.position, player, alturaExtraTeleporte, folgaSobreChao);
            PosicionarJogador(player, destino, lobbySpawnPoint.eulerAngles.y, false);
        }
        else
        {
            Debug.LogWarning("[GameManager] LobbySpawnPoint ou Player não atribuídos no Inspector!");
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        tempoDecorrido = 0f;
        AtualizarRelogioNaTela();

        if (TerminalConsole.Instance != null)
        {
            TerminalConsole.Instance.EscreverLog(abandonou
                ? "[JOGO] Partida abandonada. Retornou ao Lobby."
                : "[JOGO] Retornou ao Lobby com sucesso!");
        }
    }

    // Adiciona tempo de penalidade ao cronômetro quando o jogador usa o totem de ajuda
    public void AplicarPenalidadeTempo(float segundosExtras)
    {
        tempoDecorrido += segundosExtras;
        AtualizarRelogioNaTela();

        if (TelemetriaManager.Instance != null)
            TelemetriaManager.Instance.RegistrarPenalidade(segundosExtras);

        if (AoPenalizar != null) AoPenalizar(segundosExtras);

        if (TerminalConsole.Instance != null)
        {
            TerminalConsole.Instance.EscreverLog($"[AJUDA] Totem consultado! Penalidade aplicada: +{segundosExtras}s");
        }
    }

    // ------------------------------------------------------------------
    // Teletransporte do jogador (XR Origin no Quest, FPSController no PC)
    // ------------------------------------------------------------------

    /// <summary>
    /// Procura o chão logo abaixo de 'ponto' (ignorando triggers e os colliders do próprio jogador).
    /// Retorna o ponto sobre o chão + folga; sem chão, retorna 'ponto' + alturaSemChao.
    /// </summary>
    public static Vector3 ProcurarChao(Vector3 ponto, GameObject jogador, float alturaSemChao, float folga = 0.02f)
    {
        Physics.SyncTransforms();

        Vector3 origem = ponto + Vector3.up * 1.5f;
        RaycastHit[] hits = Physics.RaycastAll(origem, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);

        float melhorDist = float.MaxValue;
        bool achou = false;
        Vector3 chao = ponto;

        foreach (RaycastHit h in hits)
        {
            if (jogador != null && h.collider.transform.IsChildOf(jogador.transform)) continue;

            if (h.distance < melhorDist)
            {
                melhorDist = h.distance;
                chao = h.point;
                achou = true;
            }
        }

        if (achou) return new Vector3(ponto.x, chao.y + folga, ponto.z);

        return ponto + Vector3.up * alturaSemChao;
    }

    /// <summary>
    /// Coloca o jogador com os PÉS em 'posicaoPes', olhando para 'yaw'.
    /// No XR Origin (Tracking Origin = Floor) quem se move é o rig, de modo que a CABEÇA (câmera)
    /// fique exatamente sobre o ponto, mantendo a altura real do jogador.
    /// </summary>
    public static void PosicionarJogador(GameObject jogador, Vector3 posicaoPes, float yaw, bool travarCursor)
    {
        if (jogador == null) return;

        XROrigin xrOrigin = jogador.GetComponentInChildren<XROrigin>();
        if (xrOrigin == null) xrOrigin = jogador.GetComponentInParent<XROrigin>();

        if (xrOrigin != null && xrOrigin.isActiveAndEnabled)
        {
            CharacterController ccXR = xrOrigin.GetComponent<CharacterController>();
            if (ccXR != null) ccXR.enabled = false;

            Transform rig = xrOrigin.Origin != null ? xrOrigin.Origin.transform : xrOrigin.transform;
            rig.position = posicaoPes;

            if (xrOrigin.Camera != null)
            {
                // Gira em torno da cabeça para olhar na direção pedida...
                xrOrigin.MatchOriginUpCameraForward(Vector3.up, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);

                // ...e desloca o rig para a cabeça ficar sobre o ponto (o jogador pode estar fora do centro do guardião).
                Vector3 cabeca = posicaoPes + Vector3.up * xrOrigin.CameraInOriginSpaceHeight;
                xrOrigin.MoveCameraToWorldLocation(cabeca);

                // MoveCameraToWorldLocation pode mexer no Y: garante os pés no chão.
                Vector3 p = rig.position;
                rig.position = new Vector3(p.x, posicaoPes.y, p.z);
            }
            else
            {
                rig.rotation = Quaternion.Euler(0f, yaw, 0f);
            }

            Physics.SyncTransforms();
            if (ccXR != null) ccXR.enabled = true;
            return;
        }

        FPSController fps = jogador.GetComponent<FPSController>();
        if (fps != null)
        {
            fps.Teleportar(posicaoPes, yaw, travarCursor);
            return;
        }

        CharacterController cc = jogador.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        jogador.transform.position = posicaoPes;
        jogador.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        Physics.SyncTransforms();

        if (cc != null) cc.enabled = true;
    }
}

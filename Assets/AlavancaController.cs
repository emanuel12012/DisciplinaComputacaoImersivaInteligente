using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Attachment;

/// <summary>
/// Alavanca da porta de saída.
/// Fluxo: sem energia (LED vermelho) -> senha correta no teclado energiza (LED verde pulsando)
/// -> o jogador puxa a alavanca -> as portas abrem (LED verde fixo).
///
/// Coloque este script no objeto do CABO (o que tem o Collider), porque o OnMouseDown só chega
/// ao script que está no mesmo objeto do Collider. É o mesmo padrão do BotaoTotem.
///
/// VR (Meta Quest): puxada FÍSICA. O Cabo tem um XR Grab Interactable que NÃO move o cabo
/// (sem rastrear posição/rotação e sem desanexar do Pivo). Enquanto o jogador segura, o script lê
/// a posição da mão (attach do interactor) e gira o Pivo ao longo do arco de puxada. Ao chegar ao
/// limite (anguloDaPuxada, 45°) chama Interagir(), vibra o controle e trava a alavanca na posição
/// ativada. Se soltar antes, ela volta suavemente ao repouso.
/// Toda distância é medida a partir da Camera.main (a cabeça do XR Origin), nunca do FPSController.
/// </summary>
public class AlavancaController : MonoBehaviour, IInteragivel
{
    [Header("Partes da alavanca")]
    [Tooltip("Objeto que gira. Precisa ficar na BASE do cabo, que é o ponto de articulação.")]
    public Transform pivo;

    [Tooltip("Esfera do LED. Se vazio, o código procura um objeto chamado 'Indicador' dentro da alavanca.")]
    public Renderer indicador;

    [Tooltip("Luz opcional (Point Light filha do Indicador) para o LED iluminar a parede. Se vazio, procura nos filhos do Indicador.")]
    public Light luzIndicador;

    [Header("Movimento")]
    [Tooltip("Eixo local do pivô. Z (0,0,1) inclina o cabo de lado, no plano da placa: bem visível de frente. X (1,0,0) o aproxima ou afasta de quem olha: de frente quase não se nota.")]
    public Vector3 eixoDaPuxada = new Vector3(0f, 0f, 1f);

    [Tooltip("Ângulo (graus) da alavanca puxada, em relação ao repouso. É também o limite da puxada física no VR. Girou para o lado errado? Troque o sinal.")]
    public float anguloDaPuxada = 45f;

    [Tooltip("Duração da puxada animada (PC), em segundos.")]
    public float duracaoPuxada = 0.35f;

    [Header("Retorno")]
    [Tooltip("PC: depois de puxada e com a porta aberta, a alavanca volta à posição de repouso. Desmarque para ela ficar puxada. (No VR a alavanca ativada sempre fica travada.)")]
    public bool retornarAposPuxar = true;

    [Tooltip("Tempo (s) que a alavanca fica puxada antes de voltar.")]
    public float pausaAntesDeRetornar = 0.3f;

    [Tooltip("Duração (s) da volta ao repouso.")]
    public float duracaoRetorno = 0.5f;

    [Header("LED")]
    public Color corSemEnergia = new Color(1f, 0.1f, 0.05f);
    public Color corEnergizada = new Color(0.1f, 1f, 0.2f);

    [Header("Interação")]
    [Tooltip("Distância máxima do jogador para puxar (PC).")]
    public float distanciaMaxima = 4f;

    [Tooltip("Tecla alternativa para puxar, mirando na alavanca.")]
    public KeyCode teclaInteracao = KeyCode.E;

    [Header("VR (XR Interaction Toolkit)")]
    [Tooltip("Garante no Cabo o interactable do XR (Grab para puxada física, ou Simple se a puxada física estiver desligada) e liga os eventos por código.")]
    public bool configurarXRAutomaticamente = true;

    [Tooltip("VR: agarrar e puxar o cabo com a mão (XR Grab Interactable). Desmarque para voltar ao clique pelo raio (XR Simple Interactable).")]
    public bool puxadaFisicaVR = true;

    [Tooltip("Distância máxima da cabeça (Camera.main) até a alavanca para Interagir() valer.")]
    public float distanciaMaximaVR = 6f;

    [Tooltip("Fração do curso (0 a 1) que conta como puxada completa.")]
    [Range(0.5f, 1f)] public float limiarConclusao = 0.97f;

    [Tooltip("Suavização do cabo seguindo a mão (maior = segue mais rápido).")]
    public float suavizacaoMao = 18f;

    [Header("VR: vibração (amplitude 0-1, duração s)")]
    public Vector2 hapticAoAgarrar = new Vector2(0.15f, 0.04f);
    public Vector2 hapticAtivada = new Vector2(0.9f, 0.3f);
    public Vector2 hapticSemEnergia = new Vector2(0.5f, 0.12f);

    [Header("Seta de orientação")]
    [Tooltip("Mostra um arco com seta ao lado do cabo, no sentido da puxada (do repouso até o fim do curso). Some depois de puxada.")]
    public bool mostrarSeta = true;
    public Color corSeta = new Color(1f, 0.72f, 0.1f);
    [Tooltip("Raio do arco a partir do Pivo, em metros. Maior que o cabo (0,35 m), para não ficar sob a mão.")]
    public float raioSeta = 0.42f;
    [Tooltip("Largura da faixa do arco, em metros.")]
    public float larguraSeta = 0.03f;

    [Header("Diagnóstico")]
    [Tooltip("Mostra no Console os cliques recebidos e para onde o raio apontou.")]
    public bool logDiagnostico = true;

    public bool Energizada { get; private set; }
    public bool Puxada { get; private set; }
    public bool Segurada => interactorSegurando != null;

    private Quaternion rotRepouso = Quaternion.identity;
    private bool emAnimacao;
    private bool iniciado;
    private Material materialLed;
    private Transform raizAlavanca;
    private float anguloAtual;

    // Modo de compatibilidade: peças visíveis (Haste, Bola...) que NÃO estão dentro do Pivo.
    private readonly List<Transform> pecasSoltas = new List<Transform>();
    private readonly List<Vector3> pecasPosRepouso = new List<Vector3>();
    private readonly List<Quaternion> pecasRotRepouso = new List<Quaternion>();
    private float intensidadeLuzBase = 1f;

    // VR
    private XRSimpleInteractable interactableXR;
    private XRGrabInteractable grabXR;
    private IXRSelectInteractor interactorSegurando;
    private Vector3 vetorNoAgarre;
    private float anguloNoAgarre;
    private bool limiteNesteAgarre;
    private bool capturarReferencia;
    private bool concluindoPuxadaFisica;
    private Coroutine rotinaRetorno;

    private void Awake()
    {
        Iniciar();
    }

    private void Iniciar()
    {
        if (iniciado) return;
        iniciado = true;

        // O campo Pivo não estava atribuído no Inspector (e a alavanca ficava parada).
        // Procura um objeto chamado "Pivo" acima do Cabo; se não houver, usa o pai direto.
        if (pivo == null)
        {
            Transform t = transform.parent;
            while (t != null && t.name != "Pivo") t = t.parent;

            pivo = t != null ? t : transform.parent;

            if (pivo != null && logDiagnostico)
                Debug.Log($"[Alavanca] O campo 'Pivo' estava vazio no Inspector: usando '{pivo.name}' automaticamente.");
        }

        if (pivo != null)
            rotRepouso = pivo.localRotation;
        else
            Debug.LogWarning("[Alavanca] Não achei o Pivo: o script deve ficar no Cabo, que é filho do Pivo.");

        raizAlavanca = (pivo != null && pivo.parent != null) ? pivo.parent : transform.root;

        // Erros de montagem comuns, avisados de forma clara.
        if (pivo != null && !transform.IsChildOf(pivo))
            Debug.LogWarning("[Alavanca] O objeto com este script (o Cabo) precisa ser FILHO do Pivo. Do jeito que está, o Pivo gira, mas o cabo não acompanha.");

        if (GetComponent<Collider>() == null)
            Debug.LogWarning("[Alavanca] O objeto com este script não tem Collider. O clique (OnMouseDown) não vai chegar. Adicione um Box Collider no Cabo.");

        if (Application.isPlaying) ConfigurarXR();

        // Procura o LED dentro da alavanca (o pai do Pivo é a raiz "Alavanca").
        if (indicador == null)
        {
            Transform raiz = (pivo != null && pivo.parent != null) ? pivo.parent : transform.root;

            foreach (Renderer r in raiz.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == "Indicador")
                {
                    indicador = r;
                    break;
                }
            }
        }

        if (indicador != null)
        {
            // Material SEM iluminação: a cor aparece sempre, mesmo no escuro do labirinto.
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");

            if (sh != null)
            {
                materialLed = new Material(sh);
                indicador.material = materialLed;
            }
            else
            {
                materialLed = indicador.material;
            }

            if (luzIndicador == null)
                luzIndicador = indicador.GetComponentInChildren<Light>(true);
        }
        else
        {
            Debug.LogWarning("[Alavanca] Nenhum LED encontrado. Atribua o campo 'Indicador' ou nomeie a esfera como 'Indicador'.");
        }

        if (luzIndicador != null)
            intensidadeLuzBase = Mathf.Max(0.1f, luzIndicador.intensity);

        int renderersSobPivo = pivo != null ? pivo.GetComponentsInChildren<Renderer>(true).Length : 0;

        // Montagem errada comum: Haste e Bola fora do Pivo. Em vez de a alavanca ficar parada,
        // as peças soltas (filhas diretas da raiz) passam a girar em torno do ponto do Pivo.
        if (pivo != null && renderersSobPivo == 0 && raizAlavanca != null)
        {
            foreach (Transform filho in raizAlavanca)
            {
                if (filho == pivo) continue;

                string n = filho.name.ToLowerInvariant();
                if (n.Contains("base") || n.Contains("indicador") || n.Contains("led") ||
                    n.Contains("placa") || n.Contains("suporte"))
                    continue;

                if (filho.GetComponentInChildren<Renderer>(true) == null) continue;

                pecasSoltas.Add(filho);
                pecasPosRepouso.Add(filho.localPosition);
                pecasRotRepouso.Add(filho.localRotation);
            }

            Debug.LogWarning(
                "[Alavanca] Nenhuma parte visível dentro do Pivo (a Haste e a Bola deveriam ser filhas dele). " +
                $"Modo de compatibilidade ativado: {pecasSoltas.Count} peça(s) solta(s) vão girar em torno do Pivo."
            );
        }

        if (logDiagnostico)
        {
            Collider col = GetComponent<Collider>();

            Debug.Log(
                $"[Alavanca] Montagem: script em '{name}' | raiz '{(raizAlavanca != null ? raizAlavanca.name : "?")}' | " +
                $"pivo '{(pivo != null ? pivo.name : "NULO")}' (renderers dentro do pivo: {renderersSobPivo}) | " +
                $"collider: {(col != null ? col.GetType().Name : "NENHUM")} | " +
                $"LED: {(indicador != null ? indicador.name : "NULO")} | ângulo {anguloDaPuxada} | eixo {eixoDaPuxada} | " +
                $"VR: {(grabXR != null ? "Grab (puxada física)" : interactableXR != null ? "Simple (clique)" : "nenhum")}"
            );
        }

        MostrarCor(corSemEnergia, 1f);

        if (Application.isPlaying) CriarSeta();
    }

    private void Update()
    {
        // Energizada e ainda não puxada: o LED verde pulsa para chamar a atenção.
        if (Energizada && !Puxada)
        {
            float onda = (Mathf.Sin(Time.time * 6f) + 1f) * 0.5f; // 0 a 1
            MostrarCor(corEnergizada, Mathf.Lerp(0.35f, 1f, onda));
        }

        AtualizarSeta();

        // Entrada por raio a partir da câmera: não depende do OnMouseDown (que pode falhar com o
        // cursor travado ou com o Collider no objeto errado) e também aceita a tecla de interação.
        bool clique = EntradaCompat.MouseBotaoPressionado(0);
        bool tecla = EntradaCompat.TeclaPressionada(teclaInteracao);

        // Com o PlayerInteractor ativo, ele cuida do clique; este raio fica só como reserva.
        // Com o headset ativo quem cuida é o XR Interaction Toolkit (evita puxada dupla no simulador).
        if ((clique || tecla) && !PlayerInteractor.Ativo && !UnityEngine.XR.XRSettings.isDeviceActive)
            ConferirRaio(clique);
    }

    private void LateUpdate()
    {
        if (interactorSegurando != null) SeguirMao();
    }

    // ------------------------------------------------------------------
    // VR: configuração
    // ------------------------------------------------------------------

    private void ConfigurarXR()
    {
        grabXR = GetComponent<XRGrabInteractable>();
        interactableXR = GetComponent<XRSimpleInteractable>();

        // O raio do Near-Far Interactor usa "Raycast Trigger Interaction = Ignore": um collider
        // Trigger no Cabo nunca seria atingido. Collider sólido resolve (o Cabo é pequeno e fica na parede).
        Collider col = GetComponent<Collider>();
        if (col != null && col.isTrigger) col.isTrigger = false;

        if (puxadaFisicaVR)
        {
            if (grabXR == null && configurarXRAutomaticamente)
            {
                // Um collider não pode pertencer a dois interactables: o Simple sai antes de o Grab entrar.
                if (interactableXR != null)
                {
                    DestroyImmediate(interactableXR);
                    interactableXR = null;
                }

                Rigidbody rb = GetComponent<Rigidbody>();
                if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;

                grabXR = gameObject.AddComponent<XRGrabInteractable>();
            }

            if (grabXR != null)
            {
                AjustarGrab(grabXR);
                grabXR.selectEntered.AddListener(AoAgarrar);
                grabXR.selectExited.AddListener(AoSoltar);
                return;
            }
        }

        // Modo clique (puxada física desligada ou sem Grab).
        if (interactableXR == null && grabXR == null && configurarXRAutomaticamente)
            interactableXR = gameObject.AddComponent<XRSimpleInteractable>();

        if (interactableXR == null || !configurarXRAutomaticamente || TemListenerPersistente(interactableXR.selectEntered)) return;

        interactableXR.selectEntered.AddListener(AoSelecionarXR);
    }

    /// <summary>Grab que não move o objeto: só serve para "segurar" o cabo. Usado também pela ferramenta de Editor.</summary>
    public static void AjustarGrab(XRGrabInteractable g)
    {
        g.trackPosition = false;
        g.trackRotation = false;
        g.trackScale = false;
        g.throwOnDetach = false;
        g.unparentTransformOnGrab = false; // senão o Cabo sai do Pivo ao ser agarrado
        g.retainTransformParent = true;
        g.movementType = XRBaseInteractable.MovementType.Kinematic;
        g.useDynamicAttach = true;          // o ponto agarrado é onde a mão tocou
        g.farAttachMode = InteractableFarAttachMode.Far; // pelo raio, o ponto fica no cabo (não vem para a mão)
        g.selectMode = InteractableSelectMode.Single;

        Rigidbody rb = g.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }
    }

    // Verdadeiro se o Inspector já chama Interagir() deste componente no evento.
    private bool TemListenerPersistente(SelectEnterEvent evento)
    {
        for (int i = 0; i < evento.GetPersistentEventCount(); i++)
        {
            if (evento.GetPersistentTarget(i) == this && evento.GetPersistentMethodName(i) == nameof(Interagir))
                return true;
        }

        return false;
    }

    private void AoSelecionarXR(SelectEnterEventArgs args)
    {
        Interagir();
    }

    private void OnDestroy()
    {
        if (interactableXR != null)
            interactableXR.selectEntered.RemoveListener(AoSelecionarXR);

        if (grabXR != null)
        {
            grabXR.selectEntered.RemoveListener(AoAgarrar);
            grabXR.selectExited.RemoveListener(AoSoltar);
        }

        if (malhaSeta != null) Destroy(malhaSeta);
        if (materialSeta != null) Destroy(materialSeta);
    }

    // ------------------------------------------------------------------
    // VR: puxada física
    // ------------------------------------------------------------------

    private Vector3 EixoMundo()
    {
        Vector3 eixo = eixoDaPuxada.sqrMagnitude > 0.0001f ? eixoDaPuxada.normalized : Vector3.right;
        Quaternion paiRot = pivo.parent != null ? pivo.parent.rotation : Quaternion.identity;
        return paiRot * rotRepouso * eixo; // a rotação em torno do próprio eixo não muda o eixo
    }

    private Vector3 PosicaoMao()
    {
        Transform attach = interactorSegurando.GetAttachTransform(grabXR);
        return attach != null ? attach.position : interactorSegurando.transform.position;
    }

    private void AoAgarrar(SelectEnterEventArgs args)
    {
        if (pivo == null || emAnimacao) return;

        interactorSegurando = args.interactorObject;

        if (rotinaRetorno != null)
        {
            StopCoroutine(rotinaRetorno);
            rotinaRetorno = null;
        }

        // O attach do interactor pode estar um quadro defasado no evento: a referência é
        // capturada no primeiro LateUpdate com a mão no cabo.
        capturarReferencia = true;
        anguloNoAgarre = anguloAtual;
        limiteNesteAgarre = false;

        Vibrar(interactorSegurando, hapticAoAgarrar);

        if (logDiagnostico) Debug.Log($"[Alavanca] Agarrada por '{interactorSegurando.transform.name}'.");
    }

    private void AoSoltar(SelectExitEventArgs args)
    {
        if (args.interactorObject != interactorSegurando) return;

        interactorSegurando = null;

        // Ativada: fica travada. Senão volta suavemente ao repouso.
        if (!Puxada && Mathf.Abs(anguloAtual) > 0.01f)
        {
            GerenciadorSom.TocarEm(TipoSom.AlavancaRetornar, transform.position);
            rotinaRetorno = StartCoroutine(RetornarAoRepouso());
        }
    }

    private void SeguirMao()
    {
        if (pivo == null || Puxada) return; // travada na posição ativada

        Vector3 eixo = EixoMundo();
        Vector3 atual = Vector3.ProjectOnPlane(PosicaoMao() - pivo.position, eixo);

        if (capturarReferencia)
        {
            vetorNoAgarre = atual;
            anguloNoAgarre = anguloAtual;
            capturarReferencia = false;
            return;
        }

        if (atual.sqrMagnitude < 0.0004f || vetorNoAgarre.sqrMagnitude < 0.0004f) return;

        float delta = Vector3.SignedAngle(vetorNoAgarre, atual, eixo);
        float minimo = Mathf.Min(0f, anguloDaPuxada);
        float maximo = Mathf.Max(0f, anguloDaPuxada);
        float alvo = Mathf.Clamp(anguloNoAgarre + delta, minimo, maximo);

        float suave = Mathf.Lerp(anguloAtual, alvo, 1f - Mathf.Exp(-suavizacaoMao * Time.deltaTime));
        AplicarAngulo(suave);

        float progresso = Mathf.Approximately(anguloDaPuxada, 0f) ? 0f : anguloAtual / anguloDaPuxada;

        if (!limiteNesteAgarre && progresso >= limiarConclusao)
        {
            limiteNesteAgarre = true;

            // Puxada completa: o mesmo ponto de entrada dos outros modos.
            concluindoPuxadaFisica = true;
            Interagir();
            concluindoPuxadaFisica = false;
        }
        else if (limiteNesteAgarre && progresso < limiarConclusao * 0.6f)
        {
            limiteNesteAgarre = false; // sem energia: voltou o suficiente, pode tentar de novo sem soltar
        }
    }

    private void ConcluirPuxadaFisica()
    {
        if (TelemetriaManager.Instance != null) TelemetriaManager.Instance.RegistrarInteracao();

        if (!Energizada)
        {
            GerenciadorSom.TocarEm(TipoSom.AlavancaSemEnergia, transform.position, 0.8f);
            Vibrar(interactorSegurando, hapticSemEnergia);

            if (TerminalConsole.Instance != null)
                TerminalConsole.Instance.EscreverLog("[ALAVANCA] Sem energia. Acerte a senha no teclado primeiro.");

            if (TelemetriaManager.Instance != null)
                TelemetriaManager.Instance.RegistrarPuxadaSemEnergia();

            return; // ao soltar, volta ao repouso
        }

        if (Puxada) return;

        Puxada = true;
        AplicarAngulo(anguloDaPuxada); // trava no fim do curso
        MostrarCor(corEnergizada, 1f);
        GerenciadorSom.TocarEm(TipoSom.AlavancaPuxar, transform.position);
        Vibrar(interactorSegurando, hapticAtivada);

        AbrirPortas();

        if (TerminalConsole.Instance != null)
            TerminalConsole.Instance.EscreverLog("[ALAVANCA] Alavanca acionada! Porta destravada.");

        AvisarPortaAberta();

        if (logDiagnostico) Debug.Log("[Alavanca] Puxada física completa: alavanca travada e porta aberta.");
    }

    private IEnumerator RetornarAoRepouso()
    {
        yield return StartCoroutine(MoverAngulo(anguloAtual, 0f, duracaoRetorno));
        rotinaRetorno = null;
    }

    private static void Vibrar(IXRSelectInteractor interactor, Vector2 haptic)
    {
        if (interactor == null || haptic.x <= 0f || haptic.y <= 0f) return;

        if (interactor is XRBaseInputInteractor entrada && entrada.SendHapticImpulse(haptic.x, haptic.y))
            return;

        HapticImpulsePlayer player = interactor.transform.GetComponentInParent<HapticImpulsePlayer>();
        if (player != null) player.SendHapticImpulse(haptic.x, haptic.y);
    }

    // ------------------------------------------------------------------
    // PC: raio da câmera
    // ------------------------------------------------------------------

    private void ConferirRaio(bool porMouse)
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        // Com o cursor travado, o clique vale para o centro da tela (a mira).
        Vector3 pontoTela = (porMouse && Cursor.lockState != CursorLockMode.Locked)
            ? EntradaCompat.PosicaoMouse()
            : new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f);

        Ray raio = cam.ScreenPointToRay(pontoTela);

        if (!Physics.Raycast(raio, out RaycastHit hit, distanciaMaxima, ~0, QueryTriggerInteraction.Collide))
        {
            return;
        }

        // Qualquer collider dentro da alavanca (Cabo, Base...) conta como alavanca.
        bool ehAlavanca = raizAlavanca != null && hit.collider.transform.IsChildOf(raizAlavanca);

        if (logDiagnostico && Vector3.Distance(hit.point, transform.position) < 1.2f)
        {
            Debug.Log(
                $"[Alavanca] Raio atingiu '{hit.collider.name}' (é a alavanca: {ehAlavanca}) | " +
                $"energizada: {Energizada} | puxada: {Puxada} | animando: {emAnimacao}"
            );
        }

        if (ehAlavanca) TentarPuxar();
    }

    // Teste pelo Inspector (em Play): botão direito no componente > "Testar: energizar e puxar".
    // Se a alavanca se mexer, a animação está certa e o problema é o clique. Se não, é o Pivo.
    [ContextMenu("Testar: energizar e puxar")]
    private void TestarEnergizarEPuxar()
    {
        Iniciar();
        Energizar();
        TentarPuxar();
    }

    // ------------------------------------------------------------------
    // Estado (chamado pelo teclado e pelo DungeonGrid)
    // ------------------------------------------------------------------

    /// <summary>Chamado pelo teclado quando a senha está correta.</summary>
    public void Energizar()
    {
        Iniciar();

        if (Puxada || Energizada) return;

        Energizada = true;
        MostrarCor(corEnergizada, 1f);
        Debug.Log("[Alavanca] Energizada: pronta para ser puxada.");
    }

    /// <summary>Volta ao estado inicial. O DungeonGrid chama a cada novo labirinto (e o GameManager ao voltar ao lobby).</summary>
    public void Resetar()
    {
        Iniciar();

        StopAllCoroutines();
        rotinaRetorno = null;

        // Solta a mão que estiver segurando.
        if (grabXR != null && grabXR.isSelected && grabXR.interactionManager != null)
            grabXR.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grabXR);

        interactorSegurando = null;
        limiteNesteAgarre = false;

        Energizada = false;
        Puxada = false;
        emAnimacao = false;

        AplicarAngulo(0f);

        MostrarCor(corSemEnergia, 1f);
    }

    // ------------------------------------------------------------------
    // Interação
    // ------------------------------------------------------------------

    // Puxada completa. VR: chamado quando o cabo segurado chega ao limite do curso.
    // PC / PlayerInteractor / XR Simple Interactable: dispara a puxada animada.
    // A distância é medida da Camera.main: no Quest é a cabeça do XR Origin (o FPSController fica desativado).
    public void Interagir()
    {
        // Puxada física: quem segura o cabo já está ao alcance (inclusive pelo raio), sem checar distância.
        if (concluindoPuxadaFisica)
        {
            ConcluirPuxadaFisica();
            return;
        }

        Camera cam = Camera.main;
        if (cam != null && Vector3.Distance(cam.transform.position, transform.position) > distanciaMaximaVR)
        {
            if (logDiagnostico) Debug.Log("[Alavanca] Interagir ignorado: jogador longe demais.");
            return;
        }

        if (Segurada) return; // com a mão no cabo, quem manda é a puxada física

        TentarPuxar();
    }

    // Clique do mouse no PC (também funciona com o cursor travado, mirando no centro da tela).
    private void OnMouseDown()
    {
        if (PlayerInteractor.Ativo) return;

        if (logDiagnostico) Debug.Log("[Alavanca] OnMouseDown recebido.");

        if (Camera.main != null &&
            Vector3.Distance(Camera.main.transform.position, transform.position) > distanciaMaxima)
        {
            return;
        }

        TentarPuxar();
    }

    private void TentarPuxar()
    {
        if (emAnimacao || Segurada) return;

        if (TelemetriaManager.Instance != null) TelemetriaManager.Instance.RegistrarInteracao();

        if (!Energizada)
        {
            // Sem energia (LED vermelho): a alavanca se move e volta, mas nada acontece.
            if (TerminalConsole.Instance != null)
                TerminalConsole.Instance.EscreverLog("[ALAVANCA] Sem energia. Acerte a senha no teclado primeiro.");

            if (TelemetriaManager.Instance != null)
                TelemetriaManager.Instance.RegistrarPuxadaSemEnergia();

            StartCoroutine(AnimarPuxada(false));
            return;
        }

        // Energizada (LED verde): só vale uma vez por partida.
        if (Puxada) return;

        StartCoroutine(AnimarPuxada(true));
    }

    // ------------------------------------------------------------------
    // Animações
    // ------------------------------------------------------------------

    // efetiva = true: a puxada vale e abre a porta. false: só o movimento, sem efeito nenhum.
    private IEnumerator AnimarPuxada(bool efetiva)
    {
        emAnimacao = true;

        GerenciadorSom.TocarEm(TipoSom.AlavancaPuxar, transform.position);
        if (!efetiva) GerenciadorSom.TocarEm(TipoSom.AlavancaSemEnergia, transform.position, 0.8f);

        if (logDiagnostico)
            Debug.Log($"[Alavanca] Puxando (efetiva: {efetiva}): pivo='{(pivo != null ? pivo.name : "NULO")}' | ângulo {anguloDaPuxada} | eixo {eixoDaPuxada}");

        yield return StartCoroutine(MoverAngulo(0f, anguloDaPuxada, duracaoPuxada));

        if (efetiva)
        {
            // Puxada completa com energia: a porta abre e o LED fica verde fixo.
            Puxada = true;
            MostrarCor(corEnergizada, 1f);

            AbrirPortas();

            if (TerminalConsole.Instance != null)
                TerminalConsole.Instance.EscreverLog("[ALAVANCA] Alavanca acionada! Porta destravada.");

            AvisarPortaAberta();
        }

        // Sem energia a alavanca sempre volta (para poder ser puxada de novo).
        // Com energia, volta só se "Retornar Apos Puxar" estiver marcado.
        if (!efetiva || retornarAposPuxar)
        {
            yield return new WaitForSeconds(Mathf.Max(0f, pausaAntesDeRetornar));
            GerenciadorSom.TocarEm(TipoSom.AlavancaRetornar, transform.position);
            yield return StartCoroutine(MoverAngulo(anguloDaPuxada, 0f, duracaoRetorno));
        }

        emAnimacao = false;
    }

    private IEnumerator MoverAngulo(float de, float para, float duracao)
    {
        float t = 0f;
        float d = Mathf.Max(0.05f, duracao);

        while (t < 1f)
        {
            t += Time.deltaTime / d;
            float suave = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            AplicarAngulo(Mathf.Lerp(de, para, suave));
            yield return null;
        }

        AplicarAngulo(para);
    }

    private void AplicarAngulo(float graus)
    {
        anguloAtual = graus;

        if (pivo == null) return;

        Vector3 eixo = eixoDaPuxada.sqrMagnitude > 0.0001f ? eixoDaPuxada.normalized : Vector3.right;
        pivo.localRotation = rotRepouso * Quaternion.AngleAxis(graus, eixo);

        // Peças fora do Pivo: voltam ao repouso e giram em torno do ponto do Pivo.
        if (pecasSoltas.Count > 0)
        {
            Vector3 eixoMundo = pivo.TransformDirection(eixo);

            for (int i = 0; i < pecasSoltas.Count; i++)
            {
                Transform peca = pecasSoltas[i];
                if (peca == null) continue;

                peca.localPosition = pecasPosRepouso[i];
                peca.localRotation = pecasRotRepouso[i];
                peca.RotateAround(pivo.position, eixoMundo, graus);
            }
        }
    }

    private void AbrirPortas()
    {
        DoorController[] todasAsPortas =
            FindObjectsByType<DoorController>(
                FindObjectsInactive.Exclude
            );

        // Abre só a porta de saída do labirinto (filha do DungeonGrid). A porta decorativa do lobby
        // abria à toa e, como o som de porta repetido em menos de 0,12 s é descartado, às vezes
        // era ela que tocava (longe do jogador) e a do labirinto ficava muda.
        bool abriuDoLabirinto = false;

        foreach (DoorController porta in todasAsPortas)
        {
            if (porta != null && porta.GetComponentInParent<DungeonGrid>() != null)
            {
                porta.AbrirPorta();
                abriuDoLabirinto = true;
            }
        }

        if (abriuDoLabirinto) return;

        // Sem porta dentro do labirinto (montagem diferente): comportamento antigo, abre todas.
        foreach (DoorController porta in todasAsPortas)
        {
            if (porta != null)
            {
                porta.AbrirPorta();
            }
        }
    }

    // Aviso na tela junto com o som da porta (tocado pelo DoorController). Aparece mesmo com as
    // legendas desligadas, por alguns segundos, na caixa de legenda do HUD.
    private void AvisarPortaAberta()
    {
        LegendasAcessibilidade.MostrarAviso("A porta de saída foi aberta!", 3.5f);
    }

    // ------------------------------------------------------------------
    // Seta de orientação: arco no plano da puxada, do repouso até perto do fim do curso,
    // com a ponta no sentido do gesto. Fica na raiz da alavanca (não gira com o cabo).
    // ------------------------------------------------------------------

    private GameObject seta;
    private Material materialSeta;
    private Mesh malhaSeta;

    private void CriarSeta()
    {
        if (!mostrarSeta || seta != null || pivo == null || raizAlavanca == null || pivo.parent != raizAlavanca) return;
        if (Mathf.Abs(anguloDaPuxada) < 1f) return;

        Vector3 eixo = eixoDaPuxada.sqrMagnitude > 0.0001f ? eixoDaPuxada.normalized : Vector3.right;
        Vector3 centro = pivo.localPosition - (rotRepouso * eixo) * 0.012f; // um pouco à frente do cabo
        float a0 = 6f * Mathf.Sign(anguloDaPuxada);
        float a1 = anguloDaPuxada * 0.9f;
        float aPonta = anguloDaPuxada * 1.1f;
        float w = larguraSeta * 0.5f;
        float hw = larguraSeta * 1.4f;

        List<Vector3> v = new List<Vector3>();
        List<int> tri = new List<int>();
        const int segmentos = 16;

        for (int i = 0; i <= segmentos; i++)
        {
            float a = Mathf.Lerp(a0, a1, i / (float)segmentos);
            v.Add(PontoDoArco(centro, eixo, a, raioSeta - w));
            v.Add(PontoDoArco(centro, eixo, a, raioSeta + w));

            if (i > 0)
            {
                int b = 2 * i;
                TrianguloDuplo(tri, b - 2, b - 1, b + 1);
                TrianguloDuplo(tri, b - 2, b + 1, b);
            }
        }

        int h = v.Count;
        v.Add(PontoDoArco(centro, eixo, a1, raioSeta - hw));
        v.Add(PontoDoArco(centro, eixo, a1, raioSeta + hw));
        v.Add(PontoDoArco(centro, eixo, aPonta, raioSeta));
        TrianguloDuplo(tri, h, h + 1, h + 2);

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        if (sh == null) return;

        malhaSeta = new Mesh { name = "SetaAlavanca" };
        malhaSeta.SetVertices(v);
        malhaSeta.SetTriangles(tri, 0);
        malhaSeta.RecalculateNormals();
        malhaSeta.RecalculateBounds();

        materialSeta = new Material(sh) { name = "SetaAlavanca (runtime)" };

        // Sem collider: não intercepta o raio dos controles nem a mão.
        seta = new GameObject("SetaAlavanca");
        seta.transform.SetParent(raizAlavanca, false);
        seta.AddComponent<MeshFilter>().sharedMesh = malhaSeta;
        MeshRenderer mr = seta.AddComponent<MeshRenderer>();
        mr.sharedMaterial = materialSeta;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        CorDaSeta(0.6f);
    }

    // Mesma rotação que AplicarAngulo usa no Pivo: o arco segue o caminho da ponta do cabo.
    private Vector3 PontoDoArco(Vector3 centro, Vector3 eixo, float graus, float raio)
    {
        return centro + rotRepouso * (Quaternion.AngleAxis(graus, eixo) * (Vector3.up * raio));
    }

    // As duas faces: a seta aparece de qualquer lado, sem depender do culling do shader.
    private static void TrianguloDuplo(List<int> tri, int a, int b, int c)
    {
        tri.Add(a); tri.Add(b); tri.Add(c);
        tri.Add(a); tri.Add(c); tri.Add(b);
    }

    // Visível enquanto a alavanca não foi puxada; pulsa junto com o LED quando energizada.
    private void AtualizarSeta()
    {
        if (seta == null) return;

        bool mostrar = !Puxada;
        if (seta.activeSelf != mostrar) seta.SetActive(mostrar);
        if (!mostrar) return;

        float brilho = Energizada ? Mathf.Lerp(0.6f, 1f, (Mathf.Sin(Time.time * 6f) + 1f) * 0.5f) : 0.6f;
        CorDaSeta(brilho);
    }

    private void CorDaSeta(float brilho)
    {
        if (materialSeta == null) return;

        Color c = new Color(corSeta.r * brilho, corSeta.g * brilho, corSeta.b * brilho, 1f);
        if (materialSeta.HasProperty(IdBaseColor)) materialSeta.SetColor(IdBaseColor, c);
        if (materialSeta.HasProperty(IdColor)) materialSeta.SetColor(IdColor, c);
    }

    // ------------------------------------------------------------------
    // LED
    // ------------------------------------------------------------------

    // IDs em cache: o LED pulsa a cada quadro enquanto a alavanca está energizada.
    private static readonly int IdBaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int IdColor = Shader.PropertyToID("_Color");

    private void MostrarCor(Color cor, float brilho)
    {
        Color c = new Color(cor.r * brilho, cor.g * brilho, cor.b * brilho, 1f);

        if (materialLed != null)
        {
            // Cobre os shaders mais comuns (URP usa _BaseColor; o legado usa _Color).
            if (materialLed.HasProperty(IdBaseColor)) materialLed.SetColor(IdBaseColor, c);
            if (materialLed.HasProperty(IdColor)) materialLed.SetColor(IdColor, c);
        }

        if (luzIndicador != null)
        {
            luzIndicador.color = cor;
            luzIndicador.intensity = intensidadeLuzBase * brilho;
        }
    }
}

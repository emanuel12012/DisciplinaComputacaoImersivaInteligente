using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Contrato de tudo que o jogador pode acionar com o ponteiro (botão do totem, alavanca, totem de dicas...).
/// Em VR, o gatilho do controle chamaria o mesmo método.
/// </summary>
public interface IInteragivel
{
    void Interagir();
}

/// <summary>
/// Ponteiro em estilo VR para o jogador no PC. Fica na câmera e simula os controles:
///   - Laser da "mão" até o ponto mirado, com uma mira que muda de cor sobre algo interativo.
///   - GATILHO (mouse esquerdo ou E): chama Interagir() no objeto mirado.
///   - TELEPORTE (segure o mouse direito ou Q para mirar um arco; solte para ir).
///
/// O FPSController adiciona este componente sozinho na câmera.
/// </summary>
public class PlayerInteractor : MonoBehaviour
{
    /// <summary>True enquanto houver um PlayerInteractor ativo. Os scripts antigos (OnMouseDown) se desligam.</summary>
    public static bool Ativo { get; private set; }

    [Header("Interação (gatilho)")]
    public float distanciaInteracao = 4f;
    public LayerMask camadas = ~0;
    [Tooltip("Botão do mouse que aciona (0 = esquerdo).")]
    public int botaoGatilho = 0;
    public KeyCode teclaGatilho = KeyCode.E;

    [Header("Teleporte (segure para mirar, solte para ir)")]
    public bool permitirTeleporte = true;
    [Tooltip("Botão do mouse do teleporte (1 = direito).")]
    public int botaoTeleporte = 1;
    public KeyCode teclaTeleporte = KeyCode.Q;
    [Tooltip("Distância horizontal máxima do teleporte, em metros.")]
    public float alcanceTeleporte = 6f;
    [Tooltip("Velocidade inicial do arco: maior = arco mais longo.")]
    public float velocidadeArco = 8f;
    public float gravidadeArco = 12f;
    [Tooltip("Inclinação mínima (normal.y) para o ponto contar como chão.")]
    [Range(0.5f, 1f)] public float inclinacaoMinimaChao = 0.85f;

    [Header("Visual do ponteiro")]
    public bool mostrarLaser = true;
    [Tooltip("Origem do laser. Se vazio, cria uma 'mão virtual' filha da câmera.")]
    public Transform mao;
    public Vector3 deslocamentoMao = new Vector3(0.22f, -0.18f, 0.3f);
    public float larguraLaser = 0.006f;
    public Color corLaser = new Color(1f, 1f, 1f, 0.55f);
    public Color corAlvo = new Color(0.25f, 1f, 0.35f, 0.9f);
    public Color corTeleporteValido = new Color(0.3f, 0.8f, 1f, 0.9f);
    public Color corTeleporteInvalido = new Color(1f, 0.3f, 0.25f, 0.9f);

    [Header("Botões de UI (teclado numérico)")]
    [Tooltip("Clica nos botões de UI mirados com o cursor travado. Deixe DESLIGADO se o seu teclado já responde ao clique no centro da tela: ligar dobraria cada tecla.")]
    public bool cliqueManualNaUI = false;

    private Camera cam;
    private FPSController fps;

    private LineRenderer laser;
    private LineRenderer arco;
    private GameObject reticulo;
    private GameObject marcador;
    private Material matReticulo;
    private Material matMarcador;

    private readonly RaycastHit[] bufferRaios = new RaycastHit[32];
    private readonly Collider[] bufferColisores = new Collider[16];
    private readonly List<Vector3> pontosArco = new List<Vector3>();
    private readonly List<RaycastResult> resultadosUI = new List<RaycastResult>();
    private PointerEventData pointerData;
    private GameObject hoverUI;

    private bool teleportando;
    private bool destinoValido;
    private Vector3 destino;

    private sealed class ComparadorDistancia : IComparer<RaycastHit>
    {
        public static readonly ComparadorDistancia Instancia = new ComparadorDistancia();
        public int Compare(RaycastHit a, RaycastHit b) { return a.distance.CompareTo(b.distance); }
    }

    // ------------------------------------------------------------------
    // Ciclo de vida
    // ------------------------------------------------------------------

    private void Awake()
    {
        cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;

        fps = GetComponentInParent<FPSController>();

        if (mao == null)
        {
            GameObject go = new GameObject("MaoVirtual");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = deslocamentoMao;
            mao = go.transform;
        }

        laser = CriarLinha("Laser");
        arco = CriarLinha("ArcoTeleporte");

        reticulo = CriarPrimitiva("Reticulo", PrimitiveType.Sphere, new Vector3(0.03f, 0.03f, 0.03f), out matReticulo);
        marcador = CriarPrimitiva("MarcadorTeleporte", PrimitiveType.Cylinder, new Vector3(0.6f, 0.005f, 0.6f), out matMarcador);

        EsconderTudo();
    }

    private void OnEnable()
    {
        Ativo = true;
    }

    private void OnDisable()
    {
        Ativo = false;
        teleportando = false;
        destinoValido = false;

        LimparHoverUI();

        if (laser != null) EsconderTudo();
    }

    // ------------------------------------------------------------------
    // Loop principal
    // ------------------------------------------------------------------

    private void Update()
    {
        if (cam == null) return;

        // Tela de vitória: o jogador está travado, o ponteiro some.
        if (fps != null && fps.MovimentoBloqueado)
        {
            teleportando = false;
            destinoValido = false;
            LimparHoverUI();
            EsconderTudo();
            return;
        }

        bool quer = permitirTeleporte && (EntradaCompat.MouseBotaoSegurado(botaoTeleporte) || EntradaCompat.TeclaSegurada(teclaTeleporte));

        if (quer)
        {
            if (!teleportando)
            {
                teleportando = true;
                LimparHoverUI();
            }

            AtualizarTeleporte();
            return;
        }

        if (teleportando)
        {
            teleportando = false;
            FinalizarTeleporte();
        }

        AtualizarPonteiro();
    }

    // ------------------------------------------------------------------
    // Ponteiro e interação
    // ------------------------------------------------------------------

    private void AtualizarPonteiro()
    {
        arco.enabled = false;
        marcador.SetActive(false);

        // Com o cursor travado a mira é o centro da tela; solto, segue o mouse.
        bool travado = Cursor.lockState == CursorLockMode.Locked;
        Vector2 ponto = travado
            ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)
            : (Vector2)EntradaCompat.PosicaoMouse();

        Ray raio = cam.ScreenPointToRay(ponto);

        IInteragivel alvo;
        RaycastHit hit;
        bool acertou = SondarFisico(raio, out hit, out alvo);

        GameObject botaoUI = null;
        float distUI = 0f;

        if (cliqueManualNaUI && travado)
            botaoUI = SondarUI(ponto, acertou ? hit.distance : float.MaxValue, out distUI);

        AtualizarHoverUI(botaoUI);

        bool gatilho = EntradaCompat.MouseBotaoPressionado(botaoGatilho) || EntradaCompat.TeclaPressionada(teclaGatilho);

        if (gatilho)
        {
            if (botaoUI != null)
                ExecuteEvents.Execute(botaoUI, pointerData, ExecuteEvents.pointerClickHandler);
            else if (alvo != null)
                alvo.Interagir();
        }

        Vector3 pontoAlvo;
        bool temPonto = true;

        if (botaoUI != null) pontoAlvo = raio.origin + raio.direction * distUI;
        else if (acertou) pontoAlvo = hit.point;
        else
        {
            pontoAlvo = raio.origin + raio.direction * distanciaInteracao;
            temPonto = false;
        }

        AtualizarVisualPonteiro(pontoAlvo, temPonto, botaoUI != null || alvo != null);
    }

    // Procura o que o raio atinge. Gatilhos invisíveis sem nada interativo (como o da porta de saída)
    // e os colliders do próprio jogador são ignorados.
    private bool SondarFisico(Ray raio, out RaycastHit melhor, out IInteragivel alvo)
    {
        melhor = default(RaycastHit);
        alvo = null;

        int n = Physics.RaycastNonAlloc(raio, bufferRaios, distanciaInteracao, camadas, QueryTriggerInteraction.Collide);
        if (n == 0) return false;

        System.Array.Sort(bufferRaios, 0, n, ComparadorDistancia.Instancia);

        for (int i = 0; i < n; i++)
        {
            RaycastHit h = bufferRaios[i];

            if (fps != null && h.collider.transform.IsChildOf(fps.transform)) continue;

            IInteragivel candidato = h.collider.GetComponentInParent<IInteragivel>();

            if (h.collider.isTrigger && candidato == null) continue;

            melhor = h;
            alvo = candidato;
            return true;
        }

        return false;
    }

    private GameObject SondarUI(Vector2 ponto, float limiteFisico, out float distancia)
    {
        distancia = 0f;

        if (EventSystem.current == null) return null;
        if (pointerData == null) pointerData = new PointerEventData(EventSystem.current);

        pointerData.position = ponto;
        resultadosUI.Clear();
        EventSystem.current.RaycastAll(pointerData, resultadosUI);

        foreach (RaycastResult r in resultadosUI)
        {
            if (r.gameObject == null) continue;

            GameObject manipulador = ExecuteEvents.GetEventHandler<IPointerClickHandler>(r.gameObject);
            if (manipulador == null) continue;

            if (r.distance > distanciaInteracao) return null;
            if (r.distance > limiteFisico + 0.02f) return null; // algo sólido na frente do botão

            distancia = r.distance;
            return manipulador;
        }

        return null;
    }

    private void AtualizarHoverUI(GameObject novo)
    {
        if (novo == hoverUI) return;

        if (hoverUI != null && pointerData != null)
            ExecuteEvents.Execute(hoverUI, pointerData, ExecuteEvents.pointerExitHandler);

        hoverUI = novo;

        if (hoverUI != null && pointerData != null)
            ExecuteEvents.Execute(hoverUI, pointerData, ExecuteEvents.pointerEnterHandler);
    }

    private void LimparHoverUI()
    {
        AtualizarHoverUI(null);
    }

    private void AtualizarVisualPonteiro(Vector3 pontoAlvo, bool temPonto, bool sobreAlgo)
    {
        Color cor = sobreAlgo ? corAlvo : corLaser;

        if (mostrarLaser)
        {
            laser.enabled = true;
            laser.SetPosition(0, mao.position);
            laser.SetPosition(1, pontoAlvo);
            laser.startColor = cor;
            laser.endColor = cor;
        }
        else
        {
            laser.enabled = false;
        }

        if (temPonto)
        {
            reticulo.SetActive(true);
            reticulo.transform.position = pontoAlvo;

            float d = Vector3.Distance(cam.transform.position, pontoAlvo);
            reticulo.transform.localScale = Vector3.one * Mathf.Clamp(d * 0.012f, 0.012f, 0.05f);

            DefinirCor(matReticulo, cor);
        }
        else
        {
            reticulo.SetActive(false);
        }
    }

    // ------------------------------------------------------------------
    // Teleporte em arco (como o dos controles de VR)
    // ------------------------------------------------------------------

    private void AtualizarTeleporte()
    {
        laser.enabled = false;
        reticulo.SetActive(false);

        Vector3 pos = mao.position;
        Vector3 vel = cam.transform.forward * velocidadeArco;
        const float dt = 0.04f;

        pontosArco.Clear();
        pontosArco.Add(pos);

        bool atingiu = false;
        RaycastHit hit = default(RaycastHit);

        for (int i = 0; i < 60; i++)
        {
            vel += Vector3.down * gravidadeArco * dt;
            Vector3 proximo = pos + vel * dt;

            if (Physics.Linecast(pos, proximo, out hit, camadas, QueryTriggerInteraction.Ignore))
            {
                // O próprio jogador não conta como obstáculo.
                if (fps != null && hit.collider.transform.IsChildOf(fps.transform))
                {
                    pontosArco.Add(proximo);
                    pos = proximo;
                    continue;
                }

                pontosArco.Add(hit.point);
                atingiu = true;
                break;
            }

            pontosArco.Add(proximo);
            pos = proximo;
        }

        destinoValido = false;

        if (atingiu)
        {
            Vector3 origemJogador = fps != null ? fps.transform.position : cam.transform.position;
            Vector3 horizontal = hit.point - origemJogador;
            horizontal.y = 0f;

            bool ehChao = hit.normal.y >= inclinacaoMinimaChao;
            bool noAlcance = horizontal.magnitude <= alcanceTeleporte;

            destino = hit.point;
            destinoValido = ehChao && noAlcance && EspacoLivre(hit.point);
        }

        Color cor = destinoValido ? corTeleporteValido : corTeleporteInvalido;

        arco.enabled = true;
        arco.positionCount = pontosArco.Count;
        arco.SetPositions(pontosArco.ToArray());
        arco.startColor = cor;
        arco.endColor = cor;

        if (atingiu)
        {
            marcador.SetActive(true);
            marcador.transform.position = hit.point + Vector3.up * 0.01f;
            DefinirCor(matMarcador, cor);
        }
        else
        {
            marcador.SetActive(false);
        }
    }

    // Há espaço para o corpo do jogador no destino? (evita teleportar para dentro de uma parede)
    private bool EspacoLivre(Vector3 pePos)
    {
        Vector3 baixo = pePos + Vector3.up * 0.35f;
        Vector3 cima = pePos + Vector3.up * 1.2f;

        int n = Physics.OverlapCapsuleNonAlloc(baixo, cima, 0.28f, bufferColisores, camadas, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < n; i++)
        {
            if (fps != null && bufferColisores[i].transform.IsChildOf(fps.transform)) continue;
            return false;
        }

        return true;
    }

    private void FinalizarTeleporte()
    {
        arco.enabled = false;
        marcador.SetActive(false);

        if (!destinoValido) return;
        destinoValido = false;

        Vector3 pos = destino + Vector3.up * 0.05f;

        GerenciadorSom.Tocar(TipoSom.Teleporte);

        if (fps != null)
        {
            // Mantém a direção em que o jogador estava olhando.
            fps.Teleportar(pos, fps.transform.eulerAngles.y, true);
            return;
        }

        CharacterController cc = GetComponentInParent<CharacterController>();
        Transform raiz = cc != null ? cc.transform : transform.root;

        if (cc != null) cc.enabled = false;
        raiz.position = pos;
        Physics.SyncTransforms();
        if (cc != null) cc.enabled = true;
    }

    // ------------------------------------------------------------------
    // Criação dos elementos visuais (tudo em código, sem prefab)
    // ------------------------------------------------------------------

    private LineRenderer CriarLinha(string nome)
    {
        GameObject go = new GameObject(nome);
        go.transform.SetParent(transform, false);

        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.widthMultiplier = larguraLaser;
        lr.numCapVertices = 4;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;

        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");

        lr.material = new Material(sh);
        lr.enabled = false;
        return lr;
    }

    private GameObject CriarPrimitiva(string nome, PrimitiveType tipo, Vector3 escala, out Material material)
    {
        GameObject go = GameObject.CreatePrimitive(tipo);
        go.name = nome;
        go.transform.SetParent(transform, false);
        go.transform.localScale = escala;

        // Sem collider: o reticulo nunca pode bloquear o próprio raio.
        Collider c = go.GetComponent<Collider>();
        if (c != null)
        {
            c.enabled = false;
            Destroy(c);
        }

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");

        material = new Material(sh);
        go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    private static void DefinirCor(Material m, Color cor)
    {
        if (m == null) return;

        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", cor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", cor);
    }

    private void EsconderTudo()
    {
        if (laser != null) laser.enabled = false;
        if (arco != null) arco.enabled = false;
        if (reticulo != null) reticulo.SetActive(false);
        if (marcador != null) marcador.SetActive(false);
    }
}
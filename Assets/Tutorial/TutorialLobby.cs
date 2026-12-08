using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>
/// Tela "COMO JOGAR" do lobby. Abre sozinha uma vez por sessão do aplicativo e pode ser reaberta
/// pela placa COMO JOGAR. Enquanto está aberta bloqueia a locomoção e as interações com objetos do
/// jogo, sem desligar os raios (a UI continua respondendo) nem o rastreamento da cabeça e das mãos.
/// Ao fechar, devolve exatamente o que estava ligado antes. Não inicia partida nem escolhe dificuldade.
///
/// Fonte e alto contraste são aplicados pelo ConfiguracoesAcessibilidade, como em todo texto do jogo.
/// A cena é montada por Ferramentas > Tutorial > Criar tutorial do lobby.
/// </summary>
public class TutorialLobby : MonoBehaviour
{
    [Header("Painel")]
    [Tooltip("Canvas do tutorial (com PainelSegueOlhar).")]
    public GameObject painel;
    public GameObject[] paginas;
    public Button botaoVoltar;
    public Button botaoAvancar;
    public Button botaoEntendi;
    public TextMeshProUGUI textoPagina;
    public Image[] indicadores;

    [Header("Placa do lobby")]
    public Button botaoComoJogar;

    [Header("Totem de dicas (valores lidos na abertura)")]
    public TextMeshProUGUI textoTotem;
    public DungeonGrid grid;

    [Header("Abertura")]
    public bool abrirAoIniciar = true;
    [Tooltip("Espera inicial para o rastreamento da cabeça estabilizar.")]
    public float atrasoAbertura = 0.5f;

    [Header("Cores")]
    public Color corAcao = new Color(0.16f, 0.36f, 0.62f);
    public Color corPrincipal = new Color(1f, 0.82f, 0.1f);
    public Color corIndicador = new Color(0.45f, 0.48f, 0.54f);

    public bool Aberto { get; private set; }
    public int PaginaAtual { get; private set; }

    private static bool jaMostrado; // por sessão: voltar ao lobby não reabre

    private float ultimoClique = -10f;
    private Coroutine abertura;
    private readonly List<LocomotionProvider> locomocao = new List<LocomotionProvider>();
    private readonly Dictionary<XRBaseInteractor, InteractionLayerMask> mascaras = new Dictionary<XRBaseInteractor, InteractionLayerMask>();
    private readonly List<PhysicsRaycaster> raycasters = new List<PhysicsRaycaster>();
    private FPSController fps;
    private CursorLockMode cursorAntes;
    private bool cursorVisivelAntes;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void NovaSessao()
    {
        jaMostrado = false;
    }

    private void Awake()
    {
        Ligar(botaoVoltar, () => MostrarPagina(PaginaAtual - 1));
        Ligar(botaoAvancar, () => MostrarPagina(PaginaAtual + 1));
        Ligar(botaoEntendi, Fechar);
        Ligar(botaoComoJogar, Abrir);

        Pintar(botaoVoltar, corAcao);
        Pintar(botaoAvancar, corAcao);
        Pintar(botaoEntendi, corPrincipal);
        Pintar(botaoComoJogar, corAcao);

        if (painel != null) painel.SetActive(false);
    }

    private void Start()
    {
        if (abrirAoIniciar && !jaMostrado) abertura = StartCoroutine(AbrirQuandoPronto());
    }

    private IEnumerator AbrirQuandoPronto()
    {
        yield return new WaitForSecondsRealtime(atrasoAbertura);
        while (Camera.main == null) yield return null;
        abertura = null;
        Abrir();
    }

    private void Update()
    {
        // Segurança: se uma partida começar por qualquer caminho, o tutorial nunca segura o jogador.
        if (Aberto && GameManager.Instance != null && GameManager.Instance.EmLabirinto) Fechar();
    }

    private void OnDisable()
    {
        abertura = null;
        Fechar();
    }

    // ------------------------------------------------------------------
    // Abrir, fechar e páginas
    // ------------------------------------------------------------------

    public void Abrir()
    {
        if (Aberto || painel == null) return;
        if (GameManager.Instance != null && GameManager.Instance.EmLabirinto) return;

        if (abertura != null)
        {
            StopCoroutine(abertura);
            abertura = null;
        }

        Aberto = true;
        jaMostrado = true;

        Canvas canvas = painel.GetComponent<Canvas>();
        if (canvas != null) canvas.worldCamera = Camera.main; // XR ou PC

        AtualizarTextoTotem();
        painel.SetActive(true);
        MostrarPagina(0);
        Bloquear();
    }

    public void Fechar()
    {
        if (!Aberto) return;
        Aberto = false;

        if (painel != null) painel.SetActive(false);
        Liberar();
    }

    public void MostrarPagina(int indice)
    {
        if (paginas == null || paginas.Length == 0) return;

        PaginaAtual = Mathf.Clamp(indice, 0, paginas.Length - 1);

        for (int i = 0; i < paginas.Length; i++)
            if (paginas[i] != null) paginas[i].SetActive(i == PaginaAtual);

        if (indicadores != null)
        {
            for (int i = 0; i < indicadores.Length; i++)
            {
                if (indicadores[i] == null) continue;

                bool atual = i == PaginaAtual;
                indicadores[i].color = atual ? corPrincipal : corIndicador;
                indicadores[i].rectTransform.localScale = Vector3.one * (atual ? 1.5f : 1f); // não depende só da cor
            }
        }

        if (textoPagina != null) textoPagina.text = (PaginaAtual + 1) + " de " + paginas.Length;

        // Nas pontas o botão some (em vez de ficar morto).
        if (botaoVoltar != null) botaoVoltar.gameObject.SetActive(PaginaAtual > 0);
        if (botaoAvancar != null) botaoAvancar.gameObject.SetActive(PaginaAtual < paginas.Length - 1);
    }

    // Disponibilidade e penalidade vêm do DungeonGrid e do TotemDicas: nada fixo aqui.
    private void AtualizarTextoTotem()
    {
        if (textoTotem == null) return;

        if (grid == null) grid = FindAnyObjectByType<DungeonGrid>();

        TotemDicas totem = null;
        if (grid != null && grid.totemPrefab != null)
        {
            // Quem recebe o raio é o TotemDicas que tem o interactable (BotaoVermelho).
            foreach (TotemDicas t in grid.totemPrefab.GetComponentsInChildren<TotemDicas>(true))
            {
                if (totem == null) totem = t;
                if (t.GetComponent<XRBaseInteractable>() != null)
                {
                    totem = t;
                    break;
                }
            }
        }

        if (totem == null)
        {
            textoTotem.text = "Oferece dicas, mas cada uma soma tempo ao cronômetro. Use só quando precisar.";
            return;
        }

        int facil = Mathf.RoundToInt(totem.penalidadeFacilSegundos);
        int outros = Mathf.RoundToInt(totem.penalidadeSegundos);
        string penalidade;

        if (!grid.totemNoFacil)
            penalidade = "Cada dica soma <b>" + outros + " s</b> ao tempo. Disponível no Médio e no Difícil.";
        else if (facil == outros)
            penalidade = "Cada dica soma <b>" + outros + " s</b> ao tempo, em todas as dificuldades.";
        else
            penalidade = "Cada dica soma <b>" + facil + " s</b> no Fácil e <b>" + outros + " s</b> no Médio e no Difícil.";

        textoTotem.text = "Fica perto da saída e ajuda com a senha. " + penalidade + " Use só quando precisar.";
    }

    // ------------------------------------------------------------------
    // Bloqueio do jogo
    // ------------------------------------------------------------------

    private void Bloquear()
    {
        XROrigin xr = FindAnyObjectByType<XROrigin>();
        if (xr != null)
        {
            // Tudo menos a gravidade: andar, teleporte, giro, pulo, escalada.
            foreach (LocomotionProvider p in xr.GetComponentsInChildren<LocomotionProvider>(true))
            {
                if (p == null || !p.enabled || p.GetType().Name.Contains("Gravity")) continue;

                p.enabled = false;
                locomocao.Add(p);
            }

            // Sem camada de interação os raios não selecionam objetos nem áreas de teleporte,
            // mas continuam clicando na UI (que não usa essas camadas).
            foreach (XRBaseInteractor i in xr.GetComponentsInChildren<XRBaseInteractor>(true))
            {
                if (i == null || mascaras.ContainsKey(i)) continue;

                mascaras.Add(i, i.interactionLayers);
                i.interactionLayers = 0;
            }
        }

        // PC: trava o FPSController (o PlayerInteractor para junto) e solta o mouse para clicar.
        fps = FindAnyObjectByType<FPSController>();
        if (fps != null)
        {
            cursorAntes = Cursor.lockState;
            cursorVisivelAntes = Cursor.visible;
            fps.BloquearMovimento(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // Os totens têm EventTrigger: sem PhysicsRaycaster o mouse não os aciona através do painel.
        foreach (PhysicsRaycaster r in FindObjectsByType<PhysicsRaycaster>(FindObjectsInactive.Exclude))
        {
            if (!r.enabled) continue;

            r.enabled = false;
            raycasters.Add(r);
        }
    }

    private void Liberar()
    {
        foreach (LocomotionProvider p in locomocao)
            if (p != null) p.enabled = true;
        locomocao.Clear();

        foreach (KeyValuePair<XRBaseInteractor, InteractionLayerMask> par in mascaras)
            if (par.Key != null) par.Key.interactionLayers = par.Value;
        mascaras.Clear();

        foreach (PhysicsRaycaster r in raycasters)
            if (r != null) r.enabled = true;
        raycasters.Clear();

        if (fps != null)
        {
            fps.BloquearMovimento(false);
            Cursor.lockState = cursorAntes;
            Cursor.visible = cursorVisivelAntes;
            fps = null;
        }
    }

    // ------------------------------------------------------------------
    // Botões
    // ------------------------------------------------------------------

    private void Ligar(Button b, UnityEngine.Events.UnityAction acao)
    {
        if (b == null) return;

        b.onClick.AddListener(() =>
        {
            // Um clique, uma ação: ignora o segundo evento do mesmo aperto (raio + toque, duas mãos).
            if (Time.unscaledTime - ultimoClique < 0.25f) return;
            ultimoClique = Time.unscaledTime;

            GerenciadorSom.TocarEm(TipoSom.TecladoTecla, b.transform.position);
            acao();
        });
    }

    private static void Pintar(Button b, Color fundo)
    {
        if (b == null) return;

        ColorBlock c = b.colors;
        c.normalColor = fundo;
        c.selectedColor = fundo;
        c.highlightedColor = Color.Lerp(fundo, Color.white, 0.35f);
        c.pressedColor = Color.Lerp(fundo, Color.black, 0.3f);
        c.colorMultiplier = 1f;
        b.colors = c;
    }
}

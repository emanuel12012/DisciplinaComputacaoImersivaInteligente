using UnityEngine;
using TMPro;
using System.Collections;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// VR (Meta Quest): no prefab TotemAjuda, o BotaoVermelho tem um XR Simple Interactable cujo
// "Select Entered" chama Interagir(). Se o evento não estiver no Inspector, o script liga o listener sozinho.
public class TotemDicas : MonoBehaviour, IInteragivel
{
    [Header("VR (XR Interaction Toolkit)")]
    [Tooltip("Garante um XR Simple Interactable neste objeto e liga o Select Entered a Interagir() se o Inspector não fizer isso.")]
    public bool configurarXRAutomaticamente = true;

    [Header("Configurações da Ajuda")]
    [Tooltip("Penalidade aplicada ao utilizar uma dica.")]
    public float penalidadeSegundos = 60f;

    [Tooltip("Penalidade no Fácil (pode ser ajustada separadamente dos outros níveis).")]
    public float penalidadeFacilSegundos = 60f;

    [Tooltip("Tempo que a dica permanece na tela.")]
    public float tempoExibicaoDica = 6f;

    [Header("Texto da dica na tela")]
    public TextMeshProUGUI textoHUD;

    private int indiceDicaAtual = 0;
    private Coroutine coroutineEsconder;
    private float ultimoPedido = -10f;
    private XRSimpleInteractable interactableXR;

    private void Awake()
    {
        ConfigurarXR();
    }

    private void ConfigurarXR()
    {
        interactableXR = GetComponent<XRSimpleInteractable>();

        if (interactableXR == null && configurarXRAutomaticamente)
        {
            // Só cria quando este objeto é o alvo do raio: tem collider próprio, nenhum interactable
            // acima/abaixo dele e nenhum outro TotemDicas filho (no TotemAjuda quem recebe é o BotaoVermelho).
            bool temColliderProprio = GetComponent<Collider>() != null;
            bool jaTemInteractable = GetComponentInParent<XRBaseInteractable>(true) != null ||
                                     GetComponentInChildren<XRBaseInteractable>(true) != null;
            bool temTotemFilho = false;

            foreach (TotemDicas t in GetComponentsInChildren<TotemDicas>(true))
            {
                if (t != this) { temTotemFilho = true; break; }
            }

            if (temColliderProprio && !jaTemInteractable && !temTotemFilho)
                interactableXR = gameObject.AddComponent<XRSimpleInteractable>();
        }

        if (interactableXR == null || !configurarXRAutomaticamente) return;

        // O raio do XRI ignora colliders Trigger.
        Collider col = GetComponent<Collider>();
        if (col != null && col.isTrigger) col.isTrigger = false;

        for (int i = 0; i < interactableXR.selectEntered.GetPersistentEventCount(); i++)
        {
            if (interactableXR.selectEntered.GetPersistentTarget(i) == this &&
                interactableXR.selectEntered.GetPersistentMethodName(i) == nameof(Interagir))
                return; // O Inspector já chama Interagir().
        }

        interactableXR.selectEntered.AddListener(AoSelecionarXR);
    }

    private void AoSelecionarXR(SelectEnterEventArgs args)
    {
        Interagir();
    }

    private void OnDestroy()
    {
        if (interactableXR != null)
            interactableXR.selectEntered.RemoveListener(AoSelecionarXR);
    }

    private void Start()
    {
        EncontrarTextoHUD();

        if (textoHUD != null)
        {
            textoHUD.text = "";
            textoHUD.gameObject.SetActive(false);

            Debug.Log("[TotemDicas] Texto HUD conectado: " + textoHUD.gameObject.name);
        }
        else
        {
            Debug.LogError("[TotemDicas] Não foi possível encontrar TextoDicaHUD. Verifique se ele existe dentro de HUD_Canvas.");
        }
    }

    private void EncontrarTextoHUD()
    {
        if (textoHUD != null)
            return;

        GameObject hud = GameObject.Find("HUD_Canvas");

        if (hud != null)
        {
            Transform[] filhos = hud.GetComponentsInChildren<Transform>(true);

            foreach (Transform filho in filhos)
            {
                if (filho.name == "TextoDicaHUD")
                {
                    textoHUD = filho.GetComponent<TextMeshProUGUI>();
                    if (textoHUD != null)
                        return;
                }
            }
        }

        TextMeshProUGUI[] todosOsTextos = Resources.FindObjectsOfTypeAll<TextMeshProUGUI>();

        foreach (TextMeshProUGUI texto in todosOsTextos)
        {
            if (texto.gameObject.scene.IsValid() && texto.gameObject.name == "TextoDicaHUD")
            {
                textoHUD = texto;
                return;
            }
        }
    }

    // Chamado pelo XR Simple Interactable (Select Entered) e pelo PlayerInteractor (gatilho do ponteiro).
    public void Interagir()
    {
        PedirDicaSenha();
    }

    public void PedirDicaSenha()
    {
        // Evita pedido duplicado (dois gatilhos no mesmo clique cobrariam a penalidade duas vezes).
        if (Time.unscaledTime - ultimoPedido < 0.5f) return;
        ultimoPedido = Time.unscaledTime;

        if (textoHUD == null)
            EncontrarTextoHUD();

        if (textoHUD == null)
        {
            Debug.LogError("[TotemDicas] TextoDicaHUD não encontrado. Verifique o nome do objeto e o HUD_Canvas.");
            return;
        }

        DungeonGrid grid = FindAnyObjectByType<DungeonGrid>();

        if (grid == null || string.IsNullOrEmpty(grid.SenhaAtual))
        {
            MostrarMensagem("Nenhuma senha disponível!", 3f);
            return;
        }

        // Sem partida em andamento (após a vitória ou no lobby): nem dica, nem contagem, nem penalidade.
        if (GameManager.Instance != null && !GameManager.Instance.PartidaRodando)
            return;

        // Telemetria: conta a dica para o relatório pós-jogo.
        if (TelemetriaManager.Instance != null)
        {
            TelemetriaManager.Instance.RegistrarDicaUsada();
        }

        GerenciadorSom.TocarEm(TipoSom.DicaTotem, transform.position);

        if (GameManager.Instance != null)
        {
            GameManager.Instance.AplicarPenalidadeTempo(PenalidadeAtual());
        }

        string dica = GerarDicaProgressiva(grid.SenhaAtual);

        MostrarMensagem(dica, tempoExibicaoDica);

        if (TerminalConsole.Instance != null)
        {
            TerminalConsole.Instance.EscreverLog($"[TOTEM] Dica resgatada! ({dica})");
        }

        Debug.Log($"[TotemDicas] Dica exibida: {dica} | Objeto: {textoHUD.gameObject.name}");
    }

    // O Fácil tem campo próprio; hoje os dois valores são iguais (60 s).
    private float PenalidadeAtual()
    {
        bool facil = TelemetriaManager.Instance != null && TelemetriaManager.Instance.dificuldadeAtual == "facil";
        return facil ? penalidadeFacilSegundos : penalidadeSegundos;
    }

    private void MostrarMensagem(string mensagem, float duracao)
    {
        if (textoHUD == null)
            return;

        if (coroutineEsconder != null)
        {
            StopCoroutine(coroutineEsconder);
            coroutineEsconder = null;
        }

        textoHUD.gameObject.SetActive(true);
        textoHUD.enabled = true;
        textoHUD.text = mensagem;
        textoHUD.color = Color.white;

        coroutineEsconder = StartCoroutine(EsconderTextoAposTempo(duracao));
    }

    private IEnumerator EsconderTextoAposTempo(float segundos)
    {
        yield return new WaitForSeconds(segundos);

        if (textoHUD != null)
        {
            textoHUD.text = "";
            textoHUD.gameObject.SetActive(false);
        }

        coroutineEsconder = null;
    }

    private string GerarDicaProgressiva(string senha)
    {
        if (string.IsNullOrEmpty(senha))
            return "Sem senha disponível.";

        int comprimento = senha.Length;

        if (indiceDicaAtual == 0 && comprimento >= 1)
        {
            indiceDicaAtual++;
            return $"Dica 1/4: O 1º dígito é '{senha[0]}'.";
        }

        if (indiceDicaAtual == 1 && comprimento >= 2)
        {
            indiceDicaAtual++;
            return $"Dica 2/4: O 2º dígito é '{senha[1]}'.";
        }

        if (indiceDicaAtual == 2 && comprimento >= 2)
        {
            indiceDicaAtual++;
            return $"Dica 3/4: O penúltimo dígito é '{senha[comprimento - 2]}'.";
        }

        return $"Dica Final: A senha completa é {senha}.";
    }

    private void OnDisable()
    {
        if (coroutineEsconder != null)
        {
            StopCoroutine(coroutineEsconder);
            coroutineEsconder = null;
        }
    }
}
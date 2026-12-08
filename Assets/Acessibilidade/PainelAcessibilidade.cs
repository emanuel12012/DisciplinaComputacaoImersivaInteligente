using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Painel de ACESSIBILIDADE do lobby (Canvas World Space). Só liga os botões ao
/// ConfiguracoesAcessibilidade e mostra qual opção está ativa; não guarda estado próprio.
///
/// Funciona com o raio dos controles (TrackedDeviceGraphicRaycaster + XRUIInputModule) e com o
/// mouse / PlayerInteractor no PC, porque tudo passa pelo onClick dos Buttons.
/// A cena é montada por Ferramentas > Acessibilidade > Criar painel e legendas.
/// </summary>
public class PainelAcessibilidade : MonoBehaviour
{
    [Header("Abrir / fechar")]
    public GameObject grupoFechado;
    public GameObject grupoAberto;
    public Button botaoAbrir;
    public Button botaoVoltar;

    [Header("Opções (ordem: Normal, Grande, Muito grande)")]
    public Button[] botoesFonte = new Button[3];
    public Button contrasteDesligado;
    public Button contrasteLigado;
    public Button legendasDesligadas;
    public Button legendasLigadas;

    [Header("Volume")]
    public Button volumeGeralMenos;
    public Button volumeGeralMais;
    public TextMeshProUGUI volumeGeralValor;
    public Button volumeEfeitosMenos;
    public Button volumeEfeitosMais;
    public TextMeshProUGUI volumeEfeitosValor;

    [Header("Posição de jogo (somente VR)")]
    public Button posicaoEmPe;
    public Button posicaoSentado;
    public Button alturaMenos;
    public Button alturaMais;
    public TextMeshProUGUI alturaValor;

    [Header("Restaurar padrões")]
    public Button botaoRestaurar;
    public GameObject grupoConfirmacao;
    public Button confirmarRestaurar;
    public Button cancelarRestaurar;
    [Tooltip("Mensagem curta no rodapé (restauração concluída, avisos).")]
    public TextMeshProUGUI textoStatus;
    public float duracaoStatus = 3f;

    [Header("Cores dos botões de opção")]
    public Color corSelecionado = new Color(1f, 0.82f, 0.1f);
    public Color corNormal = new Color(0.2f, 0.22f, 0.26f);
    public Color corAcao = new Color(0.16f, 0.36f, 0.62f);

    private const string Marca = "► ";

    private void Awake()
    {
        Ligar(botaoAbrir, () => Abrir(true));
        Ligar(botaoVoltar, () => Abrir(false));

        for (int i = 0; i < botoesFonte.Length; i++)
        {
            TamanhoFonte valor = (TamanhoFonte)i;
            Ligar(botoesFonte[i], () => Config()?.DefinirFonte(valor));
        }

        Ligar(contrasteDesligado, () => Config()?.DefinirAltoContraste(false));
        Ligar(contrasteLigado, () => Config()?.DefinirAltoContraste(true));
        Ligar(legendasDesligadas, () => Config()?.DefinirLegendas(false));
        Ligar(legendasLigadas, () => Config()?.DefinirLegendas(true));

        Ligar(volumeGeralMenos, () => Config()?.AjustarVolumeGeral(-1));
        Ligar(volumeGeralMais, () => Config()?.AjustarVolumeGeral(+1));
        Ligar(volumeEfeitosMenos, () => Config()?.AjustarVolumeEfeitos(-1));
        Ligar(volumeEfeitosMais, () => Config()?.AjustarVolumeEfeitos(+1));

        Ligar(posicaoEmPe, () => Config()?.DefinirPosicao(PosicaoJogo.EmPe));
        Ligar(posicaoSentado, () => Config()?.DefinirPosicao(PosicaoJogo.Sentado));
        Ligar(alturaMenos, () => Config()?.AjustarAlturaSentado(-1));
        Ligar(alturaMais, () => Config()?.AjustarAlturaSentado(+1));

        // Restaurar: pede confirmação antes de mexer em qualquer coisa.
        Ligar(botaoRestaurar, () => MostrarConfirmacao(true));
        Ligar(cancelarRestaurar, () => MostrarConfirmacao(false));
        Ligar(confirmarRestaurar, Restaurar);

        // Botões de ação têm cor fixa.
        foreach (Button b in new[] { botaoAbrir, botaoVoltar, volumeGeralMenos, volumeGeralMais, volumeEfeitosMenos, volumeEfeitosMais,
                                     alturaMenos, alturaMais, botaoRestaurar, cancelarRestaurar })
            Pintar(b, corAcao, Color.white);
        Pintar(confirmarRestaurar, new Color(0.7f, 0.18f, 0.12f), Color.white);
    }

    private void OnEnable()
    {
        ConfiguracoesAcessibilidade.Mudou += Atualizar;
        Abrir(false);
        Atualizar();
    }

    private void MostrarConfirmacao(bool mostrar)
    {
        if (grupoConfirmacao != null) grupoConfirmacao.SetActive(mostrar);
    }

    private void Restaurar()
    {
        MostrarConfirmacao(false);

        ConfiguracoesAcessibilidade c = Config();
        if (c == null) return;

        c.RestaurarPadroes(); // dispara Mudou -> Atualizar() redesenha os botões
        MostrarStatus("Padrões restaurados.");
    }

    private void MostrarStatus(string mensagem)
    {
        if (textoStatus == null) return;

        textoStatus.text = mensagem;
        textoStatus.gameObject.SetActive(true);
        CancelInvoke(nameof(EsconderStatus));
        Invoke(nameof(EsconderStatus), duracaoStatus);
    }

    private void EsconderStatus()
    {
        if (textoStatus != null) textoStatus.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        ConfiguracoesAcessibilidade.Mudou -= Atualizar;
    }

    private static ConfiguracoesAcessibilidade Config()
    {
        return ConfiguracoesAcessibilidade.Instance;
    }

    private static void Ligar(Button b, UnityEngine.Events.UnityAction acao)
    {
        if (b == null) return;

        b.onClick.AddListener(acao);
        b.onClick.AddListener(() => GerenciadorSom.TocarEm(TipoSom.TecladoTecla, b.transform.position));
    }

    private void Abrir(bool aberto)
    {
        if (grupoAberto != null) grupoAberto.SetActive(aberto);
        if (grupoFechado != null) grupoFechado.SetActive(!aberto);
        MostrarConfirmacao(false);
        if (!aberto) EsconderStatus();
        if (aberto) Atualizar();
    }

    private void Atualizar()
    {
        ConfiguracoesAcessibilidade c = Config();
        if (c == null) return;

        for (int i = 0; i < botoesFonte.Length; i++)
            Marcar(botoesFonte[i], (int)c.Fonte == i);

        Marcar(contrasteDesligado, !c.AltoContraste);
        Marcar(contrasteLigado, c.AltoContraste);
        Marcar(legendasDesligadas, !c.Legendas);
        Marcar(legendasLigadas, c.Legendas);

        float vg = c.VolumeGeral >= 0f ? c.VolumeGeral : (GerenciadorSom.Instance != null ? GerenciadorSom.Instance.volumeGeral : 1f);
        float ve = c.VolumeEfeitos >= 0f ? c.VolumeEfeitos : (GerenciadorSom.Instance != null ? GerenciadorSom.Instance.volumeEfeitos : 1f);
        if (volumeGeralValor != null) volumeGeralValor.text = Mathf.RoundToInt(vg * 100f) + "%";
        if (volumeEfeitosValor != null) volumeEfeitosValor.text = Mathf.RoundToInt(ve * 100f) + "%";

        Interativo(volumeGeralMenos, vg > 0.001f);
        Interativo(volumeGeralMais, vg < 0.999f);
        Interativo(volumeEfeitosMenos, ve > 0.001f);
        Interativo(volumeEfeitosMais, ve < 0.999f);

        // Posição de jogo: só existe para o XR Origin (no modo PC fica desabilitada).
        bool disponivel = c.PosicaoDisponivel;
        bool sentado = c.Posicao == PosicaoJogo.Sentado;
        Marcar(posicaoEmPe, !sentado);
        Marcar(posicaoSentado, sentado);
        Interativo(posicaoEmPe, disponivel);
        Interativo(posicaoSentado, disponivel);

        if (alturaValor != null)
            alturaValor.text = !disponivel ? "Só no VR" : sentado ? c.AlturaSentado.ToString("0.00") + " m" : "Pelo headset";
        Interativo(alturaMenos, disponivel && sentado && c.AlturaSentado > c.alturaMinima + 0.001f);
        Interativo(alturaMais, disponivel && sentado && c.AlturaSentado < c.alturaMaxima - 0.001f);

        if (disponivel && !c.PosicaoSuportada)
            MostrarStatus("Este headset não aceitou o modo Sentado.");
    }

    // Selecionado: fundo amarelo, texto preto e a marca "►" (não depende só da cor).
    private void Marcar(Button b, bool selecionado)
    {
        if (b == null) return;

        TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>(true);
        if (t != null)
        {
            string nome = t.text.StartsWith(Marca) ? t.text.Substring(Marca.Length) : t.text;
            t.text = selecionado ? Marca + nome : nome;
            t.fontStyle = selecionado ? FontStyles.Bold : FontStyles.Normal;
        }

        Pintar(b, selecionado ? corSelecionado : corNormal, selecionado ? Color.black : Color.white);
    }

    private static void Interativo(Button b, bool valor)
    {
        if (b != null) b.interactable = valor;
    }

    // A cor fica no ColorBlock (o Image é branco) para o realce do raio continuar visível.
    // "Selected" = "Normal": depois do clique o botão não fica preso numa cor de foco.
    private static void Pintar(Button b, Color fundo, Color corTexto)
    {
        if (b == null) return;

        ColorBlock cores = b.colors;
        cores.normalColor = fundo;
        cores.selectedColor = fundo;
        cores.highlightedColor = Color.Lerp(fundo, Color.white, 0.35f);
        cores.pressedColor = Color.Lerp(fundo, Color.black, 0.3f);
        cores.disabledColor = new Color(0.32f, 0.32f, 0.34f, 1f); // cinza: desabilitado bem distinto do azul/amarelo
        cores.colorMultiplier = 1f;
        b.colors = cores;

        if (b.targetGraphic != null) b.targetGraphic.color = Color.white;

        TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>(true);
        if (t == null) return;

        t.color = corTexto;
        if (Config() != null) Config().Reajustar(t);
    }
}

using TMPro;
using UnityEngine;

/// <summary>
/// Legendas no HUD para os avisos importantes do jogo (senha incorreta, alavanca energizada, porta
/// destravada, totem consultado, vitória...). Não cria textos novos: mostra as mensagens que os
/// scripts já escrevem no TerminalConsole, filtradas pelo prefixo e sem a etiqueta "[TAG]".
///
/// Fica num objeto sempre ativo dentro do HUD_Canvas; só a 'caixa' liga e desliga.
/// Só aparece com "Legendas" ligado no painel de Acessibilidade. Não usa Update.
/// </summary>
public class LegendasAcessibilidade : MonoBehaviour
{
    [Header("Referências")]
    public GameObject caixa;
    public TextMeshProUGUI texto;

    [Header("Exibição")]
    [Tooltip("Segundos que cada legenda fica na tela.")]
    public float duracao = 4f;

    [Tooltip("Só as mensagens que começam com um destes prefixos viram legenda.")]
    public string[] prefixos =
    {
        "[ENIGMA]",                  // senha correta / incorreta, alavanca energizada, porta destravada
        "[ALAVANCA]",                // sem energia / alavanca acionada, porta destravada
        "[AJUDA]",                   // totem consultado e penalidade
        "[JOGO]",                    // vitória, retorno ao lobby
        "[OLLAMA] Solicitando"       // botão de dificuldade acionado
    };

    private static LegendasAcessibilidade ativa;

    /// <summary>
    /// Aviso importante do jogo (ex.: porta de saída aberta). Usa a mesma caixa das legendas, mas
    /// aparece mesmo com as legendas desligadas, pelo tempo informado.
    /// </summary>
    public static void MostrarAviso(string mensagem, float segundos)
    {
        if (ativa == null || ativa.texto == null || string.IsNullOrEmpty(mensagem)) return;

        ativa.texto.text = mensagem;
        if (ativa.caixa != null) ativa.caixa.SetActive(true);

        ativa.CancelInvoke(nameof(Esconder));
        ativa.Invoke(nameof(Esconder), Mathf.Max(0.5f, segundos));
    }

    private void OnEnable()
    {
        ativa = this;
        TerminalConsole.MensagemEscrita += AoReceberMensagem;
        ConfiguracoesAcessibilidade.Mudou += AoMudarConfiguracao;
        Esconder();
    }

    private void OnDisable()
    {
        if (ativa == this) ativa = null;
        TerminalConsole.MensagemEscrita -= AoReceberMensagem;
        ConfiguracoesAcessibilidade.Mudou -= AoMudarConfiguracao;
        CancelInvoke(nameof(Esconder));
    }

    private void AoMudarConfiguracao()
    {
        if (!LegendasLigadas()) Esconder();
    }

    private static bool LegendasLigadas()
    {
        return ConfiguracoesAcessibilidade.Instance != null && ConfiguracoesAcessibilidade.Instance.Legendas;
    }

    private void AoReceberMensagem(string mensagem)
    {
        if (!LegendasLigadas() || string.IsNullOrEmpty(mensagem) || texto == null) return;
        if (!Aceita(mensagem)) return;

        texto.text = SemEtiqueta(mensagem);
        if (caixa != null) caixa.SetActive(true);

        CancelInvoke(nameof(Esconder));
        Invoke(nameof(Esconder), duracao);
    }

    private bool Aceita(string mensagem)
    {
        if (prefixos == null) return false;

        foreach (string p in prefixos)
            if (!string.IsNullOrEmpty(p) && mensagem.StartsWith(p, System.StringComparison.Ordinal))
                return true;

        return false;
    }

    // "[ENIGMA] Senha correta!" -> "Senha correta!"
    private static string SemEtiqueta(string mensagem)
    {
        if (mensagem.Length > 0 && mensagem[0] == '[')
        {
            int fim = mensagem.IndexOf("] ", System.StringComparison.Ordinal);
            if (fim > 0 && fim + 2 < mensagem.Length) return mensagem.Substring(fim + 2);
        }

        return mensagem;
    }

    private void Esconder()
    {
        if (caixa != null) caixa.SetActive(false);
    }
}

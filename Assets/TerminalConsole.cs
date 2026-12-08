using UnityEngine;
using TMPro;
using System.Collections.Generic;

public class TerminalConsole : MonoBehaviour
{
    public static TerminalConsole Instance { get; private set; }

    /// <summary>Cada mensagem escrita (sem o horário). Usado pelas legendas de acessibilidade.</summary>
    public static event System.Action<string> MensagemEscrita;

    [Header("Referências")]
    public TextMeshProUGUI consoleText;

    [Header("Configurações")]
    public int maxLinhas = 6;

    [Header("Ajuste de texto")]
    [Tooltip("Reduz a fonte automaticamente para o texto caber na caixa (evita o relatório ser cortado).")]
    public bool autoAjustarTamanho = true;
    public float tamanhoMinimo = 6f;
    public float tamanhoMaximo = 24f;

    [Header("Diagnóstico")]
    [Tooltip("Mostra no Console da Unity onde e como cada linha está sendo escrita.")]
    public bool logDiagnostico = true;

    private List<string> historicoLogs = new List<string>();

    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            // Antes o código destruía o GameObject inteiro, o que podia apagar justamente
            // o terminal visível na tela. Agora só avisa e remove o componente duplicado.
            Debug.LogError(
                $"[TerminalConsole] Existe MAIS DE UM TerminalConsole na cena. " +
                $"Em uso: '{Caminho(Instance.gameObject)}'. Ignorado: '{Caminho(gameObject)}'. " +
                "Se o texto aparece no terminal errado, apague o componente duplicado."
            );
            Destroy(this);
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        LimparLogs();
    }

    public void EscreverLog(string mensagem)
    {
        string hora = System.DateTime.Now.ToString("HH:mm:ss");
        string logFormatado = $"[{hora}] {mensagem}";

        historicoLogs.Add(logFormatado);

        while (historicoLogs.Count > maxLinhas)
        {
            historicoLogs.RemoveAt(0);
        }

        if (logDiagnostico) DiagnosticarEscrita(mensagem);

        AtualizarUI();

        MensagemEscrita?.Invoke(mensagem);
    }

    public void LimparLogs()
    {
        if (logDiagnostico)
            Debug.Log($"[TerminalConsole] LimparLogs() chamado em '{Caminho(gameObject)}'.");

        historicoLogs.Clear();
        string hora = System.DateTime.Now.ToString("HH:mm:ss");
        historicoLogs.Add($"[{hora}] Terminal pronto. Aguardando seleção...");
        AtualizarUI();
    }

    /// <summary>
    /// Mostra um texto longo (como o relatório da IA) ocupando o terminal inteiro:
    /// substitui o histórico e não usa timestamp, para o texto não ser empurrado
    /// para fora da caixa pelas linhas antigas.
    /// </summary>
    public void MostrarRelatorio(string titulo, string texto)
    {
        historicoLogs.Clear();
        historicoLogs.Add(titulo);
        historicoLogs.Add(SanitizarTexto(texto));

        if (logDiagnostico)
        {
            Debug.Log(
                $"[TerminalConsole] MostrarRelatorio em '{Caminho(gameObject)}' | " +
                $"{texto.Length} caracteres | consoleText nulo: {consoleText == null}"
            );
        }

        AtualizarUI();
    }

    private void AtualizarUI()
    {
        if (consoleText == null)
        {
            Debug.LogWarning("[TerminalConsole] O campo 'consoleText' não está arrastado no Inspector!");
            return;
        }

        if (autoAjustarTamanho)
        {
            consoleText.enableAutoSizing = true;
            consoleText.fontSizeMin = tamanhoMinimo;
            consoleText.fontSizeMax = tamanhoMaximo;
        }

        // Garante que nenhum efeito ou script deixou parte do texto escondida.
        consoleText.maxVisibleCharacters = 99999;

        consoleText.text = string.Join("\n", historicoLogs);
        consoleText.ForceMeshUpdate();

        if (logDiagnostico)
        {
            Debug.Log(
                $"[TerminalConsole] UI atualizada | caracteres no texto: {consoleText.text.Length} | " +
                $"na malha: {consoleText.textInfo.characterCount} | " +
                $"fonte: {consoleText.fontSize:0.0} | caixa: {consoleText.rectTransform.rect.size} | " +
                $"altura necessária: {consoleText.preferredHeight:0} | " +
                $"estourando: {consoleText.isTextOverflowing} | " +
                $"autoSize: {consoleText.enableAutoSizing} | overflow: {consoleText.overflowMode}"
            );
        }
    }

    /// <summary>
    /// Remove do texto da IA o que o TextMeshPro não renderiza bem: tags (&lt; &gt;),
    /// markdown, caracteres de controle e alfabetos fora do latino (o qwen às vezes
    /// vaza ideogramas chineses no meio do português).
    /// </summary>
    private static string SanitizarTexto(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return "";

        System.Text.StringBuilder sb = new System.Text.StringBuilder(texto.Length);

        foreach (char c in texto)
        {
            if (c == '\n') { sb.Append('\n'); continue; }
            if (c == '<') { sb.Append('('); continue; }
            if (c == '>') { sb.Append(')'); continue; }
            if (c == '*' || c == '#') continue;      // markdown
            if (char.IsControl(c)) continue;

            bool latim = c <= '\u024F';                      // ASCII + latino estendido (acentos)
            bool pontuacao = c >= '\u2010' && c <= '\u2026'; // travessões, aspas curvas, reticências

            if (latim || pontuacao) sb.Append(c);
        }

        return sb.ToString().Trim();
    }

    private void DiagnosticarEscrita(string mensagem)
    {
        string resumo = mensagem.Length > 40 ? mensagem.Substring(0, 40) + "..." : mensagem;

        if (consoleText == null)
        {
            Debug.LogWarning($"[TerminalConsole] Escrevendo \"{resumo}\" mas consoleText é NULO.");
            return;
        }

        Debug.Log(
            $"[TerminalConsole] Escrevendo \"{resumo}\" | terminal: '{Caminho(gameObject)}' | " +
            $"texto: '{Caminho(consoleText.gameObject)}' | " +
            $"ativo na hierarquia: {consoleText.gameObject.activeInHierarchy} | " +
            $"componente habilitado: {consoleText.enabled} | " +
            $"alpha da cor: {consoleText.color.a:0.00} | " +
            $"overflow: {consoleText.overflowMode} | linhas guardadas: {historicoLogs.Count}"
        );
    }

    private static string Caminho(GameObject go)
    {
        string caminho = go.name;
        Transform t = go.transform.parent;

        while (t != null)
        {
            caminho = t.name + "/" + caminho;
            t = t.parent;
        }

        return caminho;
    }
}
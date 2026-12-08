using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Visor de tempo diegético no controle esquerdo (VR). Mostra o mesmo cronômetro do GameManager
/// (tempo real + penalidades) e pisca em vermelho com "+XXs" quando uma dica é cobrada.
/// Fica visível só dentro do labirinto.
public class VisorTempoPulso : MonoBehaviour
{
    [Header("Referências")]
    public GameObject conteudo;          // filho com fundo e textos (ligado/desligado)
    public Image fundo;
    public TextMeshProUGUI textoTempo;
    public TextMeshProUGUI textoPenalidade;

    [Header("Aparência")]
    public Color corFundo = new Color(0.05f, 0.07f, 0.1f, 0.85f);
    public Color corTexto = Color.white;
    public Color corAlerta = new Color(1f, 0.25f, 0.2f, 1f);
    [Tooltip("Duração do alerta de penalidade, em segundos.")]
    public float duracaoAlerta = 1.6f;

    private int segundoExibido = -1;
    private Coroutine alerta;

    private void OnEnable()  { GameManager.AoPenalizar += AoPenalizar; }
    private void OnDisable() { GameManager.AoPenalizar -= AoPenalizar; }

    private void Start()
    {
        if (fundo != null) fundo.color = corFundo;
        if (textoTempo != null) textoTempo.color = corTexto;
        if (textoPenalidade != null) textoPenalidade.text = "";
        if (conteudo != null) conteudo.SetActive(false);
    }

    private void Update()
    {
        GameManager gm = GameManager.Instance;
        bool mostrar = gm != null && gm.EmLabirinto;

        if (conteudo != null && conteudo.activeSelf != mostrar) conteudo.SetActive(mostrar);
        if (!mostrar || textoTempo == null) return;

        int s = Mathf.FloorToInt(gm.TempoDecorrido);
        if (s == segundoExibido) return;
        segundoExibido = s;
        textoTempo.text = $"{s / 60:00}:{s % 60:00}";
    }

    private void AoPenalizar(float segundos)
    {
        segundoExibido = -1;   // atualiza o número na hora
        if (alerta != null) StopCoroutine(alerta);
        if (isActiveAndEnabled) alerta = StartCoroutine(Alerta(segundos));
    }

    private IEnumerator Alerta(float segundos)
    {
        if (textoPenalidade != null)
        {
            textoPenalidade.text = $"+{Mathf.RoundToInt(segundos)}s";
            textoPenalidade.color = corAlerta;
        }

        for (float t = 0f; t < duracaoAlerta; t += Time.unscaledDeltaTime)
        {
            // pisca 3 vezes e depois volta suavemente ao normal
            float k = t / duracaoAlerta;
            float pulso = Mathf.Abs(Mathf.Sin(k * Mathf.PI * 3f)) * (1f - k);
            if (textoTempo != null) textoTempo.color = Color.Lerp(corTexto, corAlerta, Mathf.Max(pulso, 1f - k));
            if (fundo != null) fundo.color = Color.Lerp(corFundo, new Color(0.45f, 0.05f, 0.05f, 0.9f), pulso);
            yield return null;
        }

        if (textoTempo != null) textoTempo.color = corTexto;
        if (fundo != null) fundo.color = corFundo;
        if (textoPenalidade != null) textoPenalidade.text = "";
        alerta = null;
    }
}

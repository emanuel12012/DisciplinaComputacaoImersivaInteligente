using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

public enum TamanhoFonte { Normal = 0, Grande = 1, MuitoGrande = 2 }

public enum PosicaoJogo { EmPe = 0, Sentado = 1 }

/// <summary>
/// Sistema ÚNICO de configurações de acessibilidade (tamanho da fonte, alto contraste, legendas e
/// volumes). Salva tudo em PlayerPrefs e aplica:
///   - Fonte e contraste a TODOS os textos TextMeshPro (HUD, dicas, terminal, teclado, vitória,
///     placas do lobby, painel...). Os textos criados durante o jogo também são pegos: o TMP avisa
///     cada texto regenerado (TMPro_EventManager.TEXT_CHANGED_EVENT) e ele é ajustado no LateUpdate.
///   - Volumes no GerenciadorSom (volumeGeral e volumeEfeitos, que já existiam).
///
/// Se um script do jogo mudar a cor ou o tamanho de um texto, o novo valor passa a ser a "base" e o
/// ajuste é reaplicado por cima (ex.: o TerminalConsole redefine fontSizeMax a cada linha).
///
/// Textos que já nascem no tamanho certo (as placas de pista do DungeonGrid, que medem a placa
/// pelo texto) se registram com TextoJaAjustado() e não são mexidos.
///
/// Alto contraste: só textos e fundos de painéis de UI. Não mexe na iluminação nem no cenário.
///
/// Posição de jogo (somente VR, XR Origin):
///   - Em pé: Tracking Origin = Floor. A altura vem do headset; nenhum deslocamento é aplicado.
///   - Sentado: Tracking Origin = Device, com a altura virtual em XROrigin.CameraYOffset (o
///     mecanismo do próprio XR Origin, que move o "Camera Offset"; câmera e controles são filhos
///     dele e continuam alinhados). A Main Camera nunca é movida por este script.
///   Se o runtime não suportar Device, o XROrigin volta ao modo atual e a opção é marcada como
///   indisponível (PosicaoSuportada = false), sem forçar nada.
///   Sem XR ativo (Editor com o XR Device Simulator) não há XRInputSubsystem: a altura é simulada
///   no Camera Offset, só para testes no Editor.
///
/// PlayerPrefs usados (todas as chaves começam com "acess_"): acess_fonte, acess_alto_contraste,
/// acess_legendas, acess_volume_geral, acess_volume_efeitos, acess_posicao, acess_altura_sentado.
/// RestaurarPadroes() só mexe nessas chaves.
/// </summary>
[DefaultExecutionOrder(-50)]
public class ConfiguracoesAcessibilidade : MonoBehaviour
{
    public static ConfiguracoesAcessibilidade Instance { get; private set; }

    /// <summary>Disparado depois de qualquer mudança (o painel usa para atualizar os botões).</summary>
    public static event Action Mudou;

    private const string ChaveFonte = "acess_fonte";
    private const string ChaveContraste = "acess_alto_contraste";
    private const string ChaveLegendas = "acess_legendas";
    private const string ChaveVolumeGeral = "acess_volume_geral";
    private const string ChaveVolumeEfeitos = "acess_volume_efeitos";
    private const string ChavePosicao = "acess_posicao";
    private const string ChaveAlturaSentado = "acess_altura_sentado";

    [Header("Tamanho da fonte (Normal, Grande, Muito grande)")]
    public float[] fatoresFonte = { 1f, 1.25f, 1.5f };

    [Header("Alto contraste")]
    [Tooltip("Contorno preto nos textos (fração da espessura do glifo).")]
    [Range(0f, 0.4f)] public float larguraContorno = 0.2f;
    [Tooltip("Fundos de painéis de UI mais escuros que isto ficam opacos e pretos.")]
    [Range(0f, 1f)] public float limiteFundoEscuro = 0.35f;

    [Header("Volume")]
    [Range(0.05f, 0.5f)] public float passoVolume = 0.1f;

    [Header("Posição de jogo: altura virtual no modo Sentado (m)")]
    [Tooltip("Altura dos olhos no jogo quando sentado. 1,36 m é o padrão do XR Origin.")]
    public float alturaSentadoPadrao = 1.36f;
    public float alturaMinima = 1.0f;
    public float alturaMaxima = 1.8f;
    [Range(0.01f, 0.2f)] public float passoAltura = 0.05f;

    public TamanhoFonte Fonte { get; private set; } = TamanhoFonte.Normal;
    public bool AltoContraste { get; private set; }
    public bool Legendas { get; private set; }
    public float VolumeGeral { get; private set; } = -1f;   // -1: usa o valor do GerenciadorSom
    public float VolumeEfeitos { get; private set; } = -1f;
    public PosicaoJogo Posicao { get; private set; } = PosicaoJogo.EmPe;
    public float AlturaSentado { get; private set; }

    /// <summary>False se o runtime XR recusou o modo Device (Sentado).</summary>
    public bool PosicaoSuportada { get; private set; } = true;

    /// <summary>False no modo PC (FPSController): a posição de jogo só vale para o XR Origin.</summary>
    public bool PosicaoDisponivel
    {
        get
        {
            XROrigin o = Origem();
            return o != null && o.isActiveAndEnabled;
        }
    }

    // Volumes de fábrica (do Inspector do GerenciadorSom), lidos antes de aplicar o PlayerPrefs.
    private float volumeGeralPadrao = -1f;
    private float volumeEfeitosPadrao = -1f;

    // Altura do Camera Offset na cena: usada para simular "Em pé" no Editor sem XR.
    private float offsetOriginalSimulacao = float.NaN;
    private XROrigin origemCache;
    private Coroutine conferirModo;
    private static readonly List<XRInputSubsystem> subsistemas = new List<XRInputSubsystem>();

    /// <summary>Multiplicador da fonte atual (1 sem o sistema na cena).</summary>
    public static float FatorFonte
    {
        get
        {
            if (Instance == null || Instance.fatoresFonte == null || Instance.fatoresFonte.Length == 0) return 1f;
            int i = Mathf.Clamp((int)Instance.Fonte, 0, Instance.fatoresFonte.Length - 1);
            return Instance.fatoresFonte[i];
        }
    }

    private static readonly HashSet<TMP_Text> ignorados = new HashSet<TMP_Text>();

    /// <summary>Texto que já foi criado com FatorFonte aplicado: o sistema não mexe nele.</summary>
    public static void TextoJaAjustado(TMP_Text texto)
    {
        if (texto == null) return;
        if (ignorados.Count > 256) ignorados.RemoveWhere(t => t == null);
        ignorados.Add(texto);
    }

    private class EstadoTexto
    {
        public float baseTamanho, baseMin, baseMax;
        public Color baseCor;
        public Material baseMaterial;

        public float aplTamanho, aplMin, aplMax;
        public Color aplCor;
        public Material aplMaterial;
    }

    private class EstadoFundo
    {
        public Color baseCor;
        public Color aplCor;
    }

    private readonly Dictionary<TMP_Text, EstadoTexto> textos = new Dictionary<TMP_Text, EstadoTexto>();
    private readonly Dictionary<Image, EstadoFundo> fundos = new Dictionary<Image, EstadoFundo>();
    private readonly Dictionary<Material, Material> materiaisContraste = new Dictionary<Material, Material>();
    private readonly List<TMP_Text> pendentes = new List<TMP_Text>();
    private readonly HashSet<TMP_Text> pendentesSet = new HashSet<TMP_Text>();
    private readonly List<TMP_Text> paraRemover = new List<TMP_Text>();

    // ------------------------------------------------------------------
    // Ciclo de vida
    // ------------------------------------------------------------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CriarSeNecessario()
    {
        if (Instance == null)
            new GameObject("ConfiguracoesAcessibilidade").AddComponent<ConfiguracoesAcessibilidade>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        Carregar();
    }

    private void OnEnable()
    {
        TMPro_EventManager.TEXT_CHANGED_EVENT.Add(AoRegenerarTexto);
    }

    private void OnDisable()
    {
        TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(AoRegenerarTexto);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;

        foreach (Material m in materiaisContraste.Values)
            if (m != null) Destroy(m);
    }

    private void Start()
    {
        // O GerenciadorSom é criado no AfterSceneLoad: no Start ele já existe.
        if (GerenciadorSom.Instance != null)
        {
            volumeGeralPadrao = GerenciadorSom.Instance.volumeGeral;
            volumeEfeitosPadrao = GerenciadorSom.Instance.volumeEfeitos;
            if (VolumeGeral < 0f) VolumeGeral = volumeGeralPadrao;
            if (VolumeEfeitos < 0f) VolumeEfeitos = volumeEfeitosPadrao;
        }

        XROrigin o = Origem();
        if (o != null && o.CameraFloorOffsetObject != null)
            offsetOriginalSimulacao = o.CameraFloorOffsetObject.transform.localPosition.y;

        Aplicar();
    }

    private void LateUpdate()
    {
        if (pendentes.Count == 0) return;

        // Copia antes: ajustar um texto pode regenerá-lo e disparar o evento de novo.
        for (int i = 0; i < pendentes.Count; i++)
            AjustarTexto(pendentes[i]);

        pendentes.Clear();
        pendentesSet.Clear();
    }

    private void AoRegenerarTexto(UnityEngine.Object obj)
    {
        TMP_Text t = obj as TMP_Text;
        if (t == null || pendentesSet.Contains(t)) return;

        pendentesSet.Add(t);
        pendentes.Add(t);
    }

    // ------------------------------------------------------------------
    // API usada pelo painel
    // ------------------------------------------------------------------

    public void DefinirFonte(TamanhoFonte valor)
    {
        Fonte = valor;
        SalvarEAplicar();
    }

    public void DefinirAltoContraste(bool valor)
    {
        AltoContraste = valor;
        SalvarEAplicar();
    }

    public void DefinirLegendas(bool valor)
    {
        Legendas = valor;
        SalvarEAplicar();
    }

    public void AjustarVolumeGeral(int passos)
    {
        VolumeGeral = Arredondar(Mathf.Clamp01(Mathf.Max(0f, VolumeGeral) + passos * passoVolume));
        SalvarEAplicar();
    }

    public void AjustarVolumeEfeitos(int passos)
    {
        VolumeEfeitos = Arredondar(Mathf.Clamp01(Mathf.Max(0f, VolumeEfeitos) + passos * passoVolume));
        SalvarEAplicar();
    }

    public void DefinirPosicao(PosicaoJogo valor)
    {
        Posicao = valor;
        SalvarEAplicar();
    }

    public void AjustarAlturaSentado(int passos)
    {
        AlturaSentado = Arredondar(Mathf.Clamp(AlturaSentado + passos * passoAltura, alturaMinima, alturaMaxima));
        SalvarEAplicar();
    }

    /// <summary>
    /// Volta TODAS as opções de acessibilidade ao padrão e grava os padrões no PlayerPrefs.
    /// Só as chaves "acess_*" são tocadas: partidas, telemetria e demais configurações ficam.
    /// </summary>
    public void RestaurarPadroes()
    {
        Fonte = TamanhoFonte.Normal;
        AltoContraste = false;
        Legendas = false;
        VolumeGeral = volumeGeralPadrao;
        VolumeEfeitos = volumeEfeitosPadrao;
        Posicao = PosicaoJogo.EmPe;
        AlturaSentado = AlturaPadraoValida();

        Debug.Log("[Acessibilidade] Configurações restauradas para o padrão.");
        SalvarEAplicar();
    }

    private float AlturaPadraoValida()
    {
        return Mathf.Clamp(alturaSentadoPadrao, alturaMinima, alturaMaxima);
    }

    private static float Arredondar(float v)
    {
        return Mathf.Round(v * 100f) / 100f;
    }

    // ------------------------------------------------------------------
    // Persistência
    // ------------------------------------------------------------------

    private void Carregar()
    {
        Fonte = (TamanhoFonte)Mathf.Clamp(PlayerPrefs.GetInt(ChaveFonte, 0), 0, 2);
        AltoContraste = PlayerPrefs.GetInt(ChaveContraste, 0) == 1;
        Legendas = PlayerPrefs.GetInt(ChaveLegendas, 0) == 1;
        VolumeGeral = PlayerPrefs.GetFloat(ChaveVolumeGeral, -1f);
        VolumeEfeitos = PlayerPrefs.GetFloat(ChaveVolumeEfeitos, -1f);
        Posicao = PlayerPrefs.GetInt(ChavePosicao, 0) == 1 ? PosicaoJogo.Sentado : PosicaoJogo.EmPe;
        AlturaSentado = Mathf.Clamp(PlayerPrefs.GetFloat(ChaveAlturaSentado, AlturaPadraoValida()), alturaMinima, alturaMaxima);
    }

    private void SalvarEAplicar()
    {
        PlayerPrefs.SetInt(ChaveFonte, (int)Fonte);
        PlayerPrefs.SetInt(ChaveContraste, AltoContraste ? 1 : 0);
        PlayerPrefs.SetInt(ChaveLegendas, Legendas ? 1 : 0);
        if (VolumeGeral >= 0f) PlayerPrefs.SetFloat(ChaveVolumeGeral, VolumeGeral);
        else PlayerPrefs.DeleteKey(ChaveVolumeGeral);
        if (VolumeEfeitos >= 0f) PlayerPrefs.SetFloat(ChaveVolumeEfeitos, VolumeEfeitos);
        else PlayerPrefs.DeleteKey(ChaveVolumeEfeitos);
        PlayerPrefs.SetInt(ChavePosicao, (int)Posicao);
        PlayerPrefs.SetFloat(ChaveAlturaSentado, AlturaSentado);
        PlayerPrefs.Save();

        Aplicar();
    }

    // ------------------------------------------------------------------
    // Aplicação
    // ------------------------------------------------------------------

    /// <summary>Reaplica tudo (chamado na partida e a cada mudança; não roda por quadro).</summary>
    public void Aplicar()
    {
        AplicarAudio();
        AplicarPosicao();

        foreach (TMP_Text t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
            AjustarTexto(t);

        paraRemover.Clear();
        foreach (TMP_Text t in textos.Keys)
            if (t == null) paraRemover.Add(t);
        foreach (TMP_Text t in paraRemover)
            textos.Remove(t);

        ignorados.RemoveWhere(t => t == null);

        foreach (Image img in FindObjectsByType<Image>(FindObjectsInactive.Include))
            AjustarFundo(img);

        Mudou?.Invoke();
    }

    // ------------------------------------------------------------------
    // Posição de jogo (XR Origin)
    // ------------------------------------------------------------------

    private XROrigin Origem()
    {
        if (origemCache == null) origemCache = FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
        return origemCache;
    }

    private static bool XRRodando()
    {
        SubsystemManager.GetSubsystems(subsistemas);
        foreach (XRInputSubsystem s in subsistemas)
            if (s != null && s.running) return true;
        return false;
    }

    private void AplicarPosicao()
    {
        XROrigin o = Origem();
        if (o == null || !o.isActiveAndEnabled) return; // modo PC (FPSController): não se aplica

        bool sentado = Posicao == PosicaoJogo.Sentado;

        if (XRRodando())
        {
            // Mecanismo do próprio XR Origin: CameraYOffset só é usado em Device.
            o.CameraYOffset = AlturaSentado;

            XROrigin.TrackingOriginMode desejado = sentado ? XROrigin.TrackingOriginMode.Device : XROrigin.TrackingOriginMode.Floor;
            if (o.RequestedTrackingOriginMode != desejado)
                o.RequestedTrackingOriginMode = desejado; // reinicializa a câmera (Device também recentraliza)

            if (conferirModo != null) StopCoroutine(conferirModo);
            conferirModo = StartCoroutine(ConferirModo(o, desejado));
        }
        else if (o.CameraFloorOffsetObject != null)
        {
            // Editor sem XR (XR Device Simulator): não existe tracking origin real; simula a altura
            // no Camera Offset, como o XR Origin faria. Câmera e controles seguem por serem filhos dele.
            if (float.IsNaN(offsetOriginalSimulacao))
                offsetOriginalSimulacao = o.CameraFloorOffsetObject.transform.localPosition.y;

            Transform offset = o.CameraFloorOffsetObject.transform;
            Vector3 p = offset.localPosition;
            p.y = sentado ? AlturaSentado : offsetOriginalSimulacao;
            offset.localPosition = p;
            PosicaoSuportada = true;
        }
    }

    // O XR Origin pode recusar o modo (runtime sem suporte): ele volta a NotSpecified e mantém o
    // modo atual. Aqui só se registra o resultado; nada é forçado.
    private IEnumerator ConferirModo(XROrigin o, XROrigin.TrackingOriginMode desejado)
    {
        for (int i = 0; i < 30; i++) // até ~0,5 s: a troca pode levar alguns quadros
        {
            yield return null;
            if (o == null) yield break;

            if (o.RequestedTrackingOriginMode != desejado)
            {
                PosicaoSuportada = false;
                Debug.LogWarning($"[Acessibilidade] O runtime XR não aceitou o Tracking Origin {desejado}. " +
                                 $"Modo atual mantido: {o.CurrentTrackingOriginMode}.");
                Mudou?.Invoke();
                yield break;
            }

            if (o.CurrentTrackingOriginMode != TrackingOriginModeFlags.Unknown)
                break;
        }

        bool antes = PosicaoSuportada;
        PosicaoSuportada = true;
        Debug.Log($"[Acessibilidade] Posição de jogo: {Posicao} | Tracking Origin {o.CurrentTrackingOriginMode} | " +
                  $"Camera Offset y = {(o.CameraFloorOffsetObject != null ? o.CameraFloorOffsetObject.transform.localPosition.y : 0f):0.00} m");
        if (!antes) Mudou?.Invoke();
        conferirModo = null;
    }

    private void AplicarAudio()
    {
        GerenciadorSom som = GerenciadorSom.Instance;
        if (som == null) return;

        if (VolumeGeral >= 0f) som.volumeGeral = VolumeGeral;
        if (VolumeEfeitos >= 0f) som.volumeEfeitos = VolumeEfeitos;
    }

    /// <summary>Reajusta um texto cuja cor/fundo mudou sem regenerar a malha (ex.: botão do painel).</summary>
    public void Reajustar(TMP_Text t)
    {
        AjustarTexto(t);
    }

    private void AjustarTexto(TMP_Text t)
    {
        if (t == null || ignorados.Contains(t)) return;

        if (!textos.TryGetValue(t, out EstadoTexto e))
        {
            e = new EstadoTexto
            {
                baseTamanho = t.fontSize,
                baseMin = t.fontSizeMin,
                baseMax = t.fontSizeMax,
                baseCor = t.color,
                baseMaterial = t.fontSharedMaterial
            };
            e.aplTamanho = e.baseTamanho;
            e.aplMin = e.baseMin;
            e.aplMax = e.baseMax;
            e.aplCor = e.baseCor;
            e.aplMaterial = e.baseMaterial;
            textos.Add(t, e);
        }
        else
        {
            // Algum script mudou o valor desde o último ajuste: ele vira a nova base.
            if (!t.enableAutoSizing && !Mathf.Approximately(t.fontSize, e.aplTamanho)) e.baseTamanho = t.fontSize;
            if (!Mathf.Approximately(t.fontSizeMin, e.aplMin)) e.baseMin = t.fontSizeMin;
            if (!Mathf.Approximately(t.fontSizeMax, e.aplMax)) e.baseMax = t.fontSizeMax;
            if (t.color != e.aplCor) e.baseCor = t.color;
            if (t.fontSharedMaterial != e.aplMaterial) e.baseMaterial = t.fontSharedMaterial;
        }

        float f = FatorFonte;

        if (t.enableAutoSizing)
        {
            SetSeDiferente(t, e.baseMin * f, e.baseMax * f);
        }
        else
        {
            float tamanho = e.baseTamanho * f;
            if (!Mathf.Approximately(t.fontSize, tamanho)) t.fontSize = tamanho;
        }
        e.aplTamanho = t.fontSize;
        e.aplMin = t.fontSizeMin;
        e.aplMax = t.fontSizeMax;

        Color cor = AltoContraste ? CorAltoContraste(t, e.baseCor) : e.baseCor;
        if (t.color != cor) t.color = cor;
        e.aplCor = t.color;

        Material mat = AltoContraste ? MaterialComContorno(e.baseMaterial) : e.baseMaterial;
        if (mat != null && t.fontSharedMaterial != mat) t.fontSharedMaterial = mat;
        e.aplMaterial = t.fontSharedMaterial;
    }

    private static void SetSeDiferente(TMP_Text t, float min, float max)
    {
        if (!Mathf.Approximately(t.fontSizeMin, min)) t.fontSizeMin = min;
        if (!Mathf.Approximately(t.fontSizeMax, max)) t.fontSizeMax = max;
    }

    // Texto sobre botão/fundo claro fica preto; nos demais casos, textos escuros ficam brancos e os
    // claros (amarelo, ciano, verde...) mantêm a cor, que já carrega significado, mas ficam opacos.
    private static Color CorAltoContraste(TMP_Text t, Color baseCor)
    {
        if (CorDoFundo(t.transform, out Color fundo))
        {
            if (Luminancia(fundo) > 0.5f) return Color.black;
        }

        if (Luminancia(baseCor) < 0.6f) return Color.white;

        baseCor.a = 1f;
        return baseCor;
    }

    // Procura o primeiro Image visível acima do texto (o fundo dele), considerando a cor do botão.
    private static bool CorDoFundo(Transform t, out Color cor)
    {
        for (Transform p = t.parent; p != null; p = p.parent)
        {
            Image img = p.GetComponent<Image>();
            if (img == null || !img.enabled || img.color.a < 0.3f) continue;

            cor = img.color;

            Selectable sel = p.GetComponent<Selectable>();
            if (sel != null && sel.transition == Selectable.Transition.ColorTint && sel.targetGraphic == img)
                cor *= sel.colors.normalColor;

            return true;
        }

        cor = Color.clear;
        return false;
    }

    private static float Luminancia(Color c)
    {
        return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
    }

    private Material MaterialComContorno(Material original)
    {
        if (original == null) return null;
        if (materiaisContraste.TryGetValue(original, out Material pronto) && pronto != null) return pronto;

        // Um material por fonte (não por texto): os textos continuam no mesmo lote de desenho.
        Material m = new Material(original) { name = original.name + " (Alto Contraste)" };
        m.EnableKeyword(ShaderUtilities.Keyword_Outline);
        m.SetFloat(ShaderUtilities.ID_OutlineWidth, larguraContorno);
        m.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
        materiaisContraste[original] = m;
        return m;
    }

    // Fundos escuros e translúcidos de painéis (teclado, vitória, HUD) ficam pretos e opacos.
    // Botões não são alterados: eles mantêm as cores de estado (e a indicação de selecionado).
    private void AjustarFundo(Image img)
    {
        if (img == null) return;

        if (!fundos.TryGetValue(img, out EstadoFundo e))
        {
            if (img.GetComponent<Selectable>() != null) return;
            if (img.GetComponentInParent<Canvas>(true) == null) return;
            if (Luminancia(img.color) > limiteFundoEscuro) return;

            e = new EstadoFundo { baseCor = img.color, aplCor = img.color };
            fundos.Add(img, e);
        }
        else if (img.color != e.aplCor)
        {
            e.baseCor = img.color;
        }

        Color cor = e.baseCor;
        if (AltoContraste && cor.a > 0.05f) cor = new Color(0f, 0f, 0f, 1f);

        if (img.color != cor) img.color = cor;
        e.aplCor = img.color;
    }
}

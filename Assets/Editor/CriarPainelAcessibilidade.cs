using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Monta na cena aberta:
///   1. O objeto "ConfiguracoesAcessibilidade" (sistema único de configurações).
///   2. O painel "PainelAcessibilidade" no lobby (pedestal + Canvas World Space), à esquerda dos
///      totens, virado para o ponto de nascimento.
///   3. A caixa de legendas "Legenda" no HUD_Canvas (parte de baixo).
///   4. Alarga a caixa do cronômetro do HUD para caber nas fontes maiores.
/// Pode ser executado de novo: recria o painel e a legenda.
/// </summary>
public static class CriarPainelAcessibilidade
{
    private const string NomePainel = "PainelAcessibilidade";
    private const string NomeLegenda = "Legenda";

    // Lobby: sala de 12 x 12 m (x 4..16, z -26..-14). Totens em x 9..11 e maquete em x 14.
    private static readonly Vector3 PosicaoPainel = new Vector3(6.0f, 0.1f, -17.0f);
    private const float AlturaCentroCanvas = 1.25f;    // de 0,70 m a 1,80 m: alcançável em pé e sentado
    private const float AlturaCanvas = 1100f;
    private const float EscalaCanvas = 0.001f;         // 1000 x 1100 unidades = 1,0 m x 1,1 m

    private static TMP_FontAsset fonte;
    private static Sprite spriteBotao;
    private static Sprite spriteFundo;
    private static int camadaUI;

    [MenuItem("Ferramentas/Acessibilidade/Criar painel e legendas")]
    public static void Criar()
    {
        fonte = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        spriteBotao = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        spriteFundo = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
        camadaUI = LayerMask.NameToLayer("UI") >= 0 ? LayerMask.NameToLayer("UI") : 0;

        var relatorio = new System.Text.StringBuilder("[Acessibilidade] ");

        // 1. Sistema de configurações
        var config = Object.FindAnyObjectByType<ConfiguracoesAcessibilidade>(FindObjectsInactive.Include);
        if (config == null)
        {
            var go = new GameObject("ConfiguracoesAcessibilidade");
            Undo.RegisterCreatedObjectUndo(go, "Acessibilidade");
            config = go.AddComponent<ConfiguracoesAcessibilidade>();
            relatorio.Append("ConfiguracoesAcessibilidade criado. ");
        }

        Camera camXR = null;
        var origin = Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
        if (origin != null) camXR = origin.Camera;

        // 2. Painel
        CriarPainel(camXR);
        relatorio.Append("Painel criado. ");

        // 3 e 4. HUD
        relatorio.Append(ConfigurarHUD());

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log(relatorio.ToString());
    }

    // ------------------------------------------------------------------
    // Painel
    // ------------------------------------------------------------------

    private static void CriarPainel(Camera camXR)
    {
        var antigo = GameObject.Find(NomePainel);
        if (antigo != null) Undo.DestroyObjectImmediate(antigo);

        Transform pai = GameObject.Find("Lobby") != null ? GameObject.Find("Lobby").transform : null;

        var raiz = new GameObject(NomePainel);
        Undo.RegisterCreatedObjectUndo(raiz, "Acessibilidade");
        if (pai != null) raiz.transform.SetParent(pai, true);

        // Virado para o ponto de nascimento do lobby (o jogador vê o painel ao entrar).
        Vector3 alvo = new Vector3(10.45f, 0f, -24.26f);
        var spawn = GameObject.Find("LobbySpawnPoint");
        if (spawn != null) alvo = spawn.transform.position;
        Vector3 frente = PosicaoPainel - alvo;
        frente.y = 0f;

        raiz.transform.position = PosicaoPainel;
        raiz.transform.rotation = Quaternion.LookRotation(frente.normalized, Vector3.up);

        // Pedestal (mesmo material das placas da maquete).
        Material moldura = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materiais/Mat_PlacaMoldura.mat");
        Cubo(raiz.transform, "Base", new Vector3(0f, 0.02f, 0.05f), new Vector3(0.5f, 0.04f, 0.35f), moldura);
        Cubo(raiz.transform, "Haste", new Vector3(0f, 0.38f, 0.08f), new Vector3(0.08f, 0.72f, 0.08f), moldura);

        // Canvas
        var canvasGO = new GameObject("Canvas_Acessibilidade", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                                      typeof(GraphicRaycaster), typeof(TrackedDeviceGraphicRaycaster));
        canvasGO.layer = camadaUI;
        canvasGO.transform.SetParent(raiz.transform, false);

        var rt = (RectTransform)canvasGO.transform;
        rt.sizeDelta = new Vector2(1000f, AlturaCanvas);
        rt.localScale = Vector3.one * EscalaCanvas;
        rt.localPosition = new Vector3(0f, AlturaCentroCanvas - PosicaoPainel.y, 0f);
        rt.localRotation = Quaternion.identity;

        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camXR;
        canvasGO.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

        var painel = raiz.AddComponent<PainelAcessibilidade>();

        // --- Fechado: só o botão ACESSIBILIDADE ---
        var fechado = Grupo(rt, "Fechado", new Vector2(920f, 300f), new Vector2(0f, -100f));
        Fundo(fechado, 0.92f);
        painel.botaoAbrir = Botao(fechado, "Botao_Acessibilidade", "ACESSIBILIDADE", new Vector2(0f, 0f), new Vector2(840f, 220f), 90f);

        // --- Aberto: título, opções, restaurar e voltar ---
        var aberto = Grupo(rt, "Aberto", new Vector2(1000f, AlturaCanvas), Vector2.zero);
        Fundo(aberto, 0.94f);

        Texto(aberto, "Titulo", "ACESSIBILIDADE", new Vector2(0f, 495f), new Vector2(940f, 80f), 54f, TextAlignmentOptions.Center, true);

        const float xRotulo = -300f;
        const float largRotulo = 360f;
        const float xOpcoes = 190f;     // centro da área de opções (580 de largura)
        const float altBotao = 84f;
        float y = 395f;
        const float passo = 100f;

        Texto(aberto, "Rotulo_Fonte", "Tamanho da fonte", new Vector2(xRotulo, y), new Vector2(largRotulo, 96f), 34f, TextAlignmentOptions.MidlineLeft, false);
        painel.botoesFonte = new[]
        {
            Botao(aberto, "Fonte_Normal", "Normal", new Vector2(xOpcoes - 200f, y), new Vector2(180f, altBotao), 30f),
            Botao(aberto, "Fonte_Grande", "Grande", new Vector2(xOpcoes, y), new Vector2(180f, altBotao), 30f),
            Botao(aberto, "Fonte_MuitoGrande", "Muito grande", new Vector2(xOpcoes + 200f, y), new Vector2(180f, altBotao), 30f)
        };

        y -= passo;
        Texto(aberto, "Rotulo_Contraste", "Alto contraste", new Vector2(xRotulo, y), new Vector2(largRotulo, 96f), 34f, TextAlignmentOptions.MidlineLeft, false);
        painel.contrasteDesligado = Botao(aberto, "Contraste_Desligado", "Desligado", new Vector2(xOpcoes - 150f, y), new Vector2(280f, altBotao), 32f);
        painel.contrasteLigado = Botao(aberto, "Contraste_Ligado", "Ligado", new Vector2(xOpcoes + 150f, y), new Vector2(280f, altBotao), 32f);

        y -= passo;
        Texto(aberto, "Rotulo_Legendas", "Legendas", new Vector2(xRotulo, y), new Vector2(largRotulo, 96f), 34f, TextAlignmentOptions.MidlineLeft, false);
        painel.legendasDesligadas = Botao(aberto, "Legendas_Desligadas", "Desligadas", new Vector2(xOpcoes - 150f, y), new Vector2(280f, altBotao), 32f);
        painel.legendasLigadas = Botao(aberto, "Legendas_Ligadas", "Ligadas", new Vector2(xOpcoes + 150f, y), new Vector2(280f, altBotao), 32f);

        y -= passo;
        Texto(aberto, "Rotulo_VolumeGeral", "Volume geral", new Vector2(xRotulo, y), new Vector2(largRotulo, 96f), 34f, TextAlignmentOptions.MidlineLeft, false);
        painel.volumeGeralMenos = Botao(aberto, "VolumeGeral_Menos", "−", new Vector2(xOpcoes - 225f, y), new Vector2(130f, altBotao), 48f);
        painel.volumeGeralValor = Texto(aberto, "VolumeGeral_Valor", "80%", new Vector2(xOpcoes, y), new Vector2(280f, altBotao), 40f, TextAlignmentOptions.Center, true);
        painel.volumeGeralMais = Botao(aberto, "VolumeGeral_Mais", "+", new Vector2(xOpcoes + 225f, y), new Vector2(130f, altBotao), 48f);

        y -= passo;
        Texto(aberto, "Rotulo_VolumeEfeitos", "Efeitos sonoros", new Vector2(xRotulo, y), new Vector2(largRotulo, 96f), 34f, TextAlignmentOptions.MidlineLeft, false);
        painel.volumeEfeitosMenos = Botao(aberto, "VolumeEfeitos_Menos", "−", new Vector2(xOpcoes - 225f, y), new Vector2(130f, altBotao), 48f);
        painel.volumeEfeitosValor = Texto(aberto, "VolumeEfeitos_Valor", "100%", new Vector2(xOpcoes, y), new Vector2(280f, altBotao), 40f, TextAlignmentOptions.Center, true);
        painel.volumeEfeitosMais = Botao(aberto, "VolumeEfeitos_Mais", "+", new Vector2(xOpcoes + 225f, y), new Vector2(130f, altBotao), 48f);

        y -= passo;
        Texto(aberto, "Rotulo_Posicao", "Posição de jogo", new Vector2(xRotulo, y), new Vector2(largRotulo, 96f), 34f, TextAlignmentOptions.MidlineLeft, false);
        painel.posicaoEmPe = Botao(aberto, "Posicao_EmPe", "Em pé", new Vector2(xOpcoes - 150f, y), new Vector2(280f, altBotao), 32f);
        painel.posicaoSentado = Botao(aberto, "Posicao_Sentado", "Sentado", new Vector2(xOpcoes + 150f, y), new Vector2(280f, altBotao), 32f);

        y -= passo;
        Texto(aberto, "Rotulo_Altura", "Altura (sentado)", new Vector2(xRotulo, y), new Vector2(largRotulo, 96f), 34f, TextAlignmentOptions.MidlineLeft, false);
        painel.alturaMenos = Botao(aberto, "Altura_Menos", "−", new Vector2(xOpcoes - 225f, y), new Vector2(130f, altBotao), 48f);
        painel.alturaValor = Texto(aberto, "Altura_Valor", "Pelo headset", new Vector2(xOpcoes, y), new Vector2(280f, altBotao), 36f, TextAlignmentOptions.Center, true);
        painel.alturaMais = Botao(aberto, "Altura_Mais", "+", new Vector2(xOpcoes + 225f, y), new Vector2(130f, altBotao), 48f);

        Texto(aberto, "Aviso", "As opções são salvas automaticamente.", new Vector2(0f, -290f), new Vector2(900f, 50f), 26f, TextAlignmentOptions.Center, false)
            .color = new Color(0.8f, 0.8f, 0.8f);

        painel.botaoRestaurar = Botao(aberto, "Botao_Restaurar", "RESTAURAR PADRÕES", new Vector2(-250f, -375f), new Vector2(460f, 90f), 34f);
        painel.botaoVoltar = Botao(aberto, "Botao_Voltar", "VOLTAR AO LOBBY", new Vector2(250f, -375f), new Vector2(460f, 90f), 34f);

        var status = Texto(aberto, "Status", "", new Vector2(0f, -470f), new Vector2(900f, 70f), 34f, TextAlignmentOptions.Center, true);
        status.color = new Color(0.55f, 1f, 0.55f);
        status.gameObject.SetActive(false);
        painel.textoStatus = status;

        // --- Confirmação: cobre o painel inteiro (o fundo bloqueia o raio nos botões de trás) ---
        var conf = Grupo(aberto, "Confirmacao", new Vector2(1000f, AlturaCanvas), Vector2.zero);
        Fundo(conf, 1f);
        Texto(conf, "Pergunta", "Restaurar todas as opções de acessibilidade para o padrão?",
              new Vector2(0f, 150f), new Vector2(880f, 180f), 44f, TextAlignmentOptions.Center, true);
        Texto(conf, "Detalhe", "Partidas, telemetria e outras configurações do jogo não serão apagadas.",
              new Vector2(0f, 20f), new Vector2(880f, 100f), 30f, TextAlignmentOptions.Center, false)
            .color = new Color(0.85f, 0.85f, 0.85f);
        painel.confirmarRestaurar = Botao(conf, "Confirmar_Sim", "SIM, RESTAURAR", new Vector2(-220f, -130f), new Vector2(400f, 100f), 36f);
        painel.cancelarRestaurar = Botao(conf, "Confirmar_Cancelar", "CANCELAR", new Vector2(220f, -130f), new Vector2(400f, 100f), 36f);
        conf.gameObject.SetActive(false);
        painel.grupoConfirmacao = conf.gameObject;

        painel.grupoFechado = fechado.gameObject;
        painel.grupoAberto = aberto.gameObject;
        aberto.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------
    // HUD: legenda e cronômetro
    // ------------------------------------------------------------------

    private static string ConfigurarHUD()
    {
        var hud = GameObject.Find("HUD_Canvas");
        if (hud == null) return "ATENÇÃO: HUD_Canvas não encontrado (legendas não criadas). ";

        var antigo = hud.transform.Find(NomeLegenda);
        if (antigo != null) Undo.DestroyObjectImmediate(antigo.gameObject);

        // Raiz sempre ativa (recebe as mensagens); a caixa liga e desliga.
        var raiz = new GameObject(NomeLegenda, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(raiz, "Acessibilidade");
        raiz.layer = hud.layer;
        raiz.transform.SetParent(hud.transform, false);
        var rtRaiz = (RectTransform)raiz.transform;
        rtRaiz.anchorMin = rtRaiz.anchorMax = new Vector2(0.5f, 0f);
        rtRaiz.pivot = new Vector2(0.5f, 0f);
        rtRaiz.anchoredPosition = new Vector2(0f, 20f);
        rtRaiz.sizeDelta = new Vector2(920f, 140f);

        var caixa = new GameObject("Caixa", typeof(RectTransform), typeof(Image));
        caixa.layer = hud.layer;
        caixa.transform.SetParent(raiz.transform, false);
        Esticar((RectTransform)caixa.transform, Vector2.zero);
        var img = caixa.GetComponent<Image>();
        img.sprite = spriteFundo;
        img.type = Image.Type.Sliced;
        img.color = new Color(0f, 0f, 0f, 0.85f);
        img.raycastTarget = false; // o HUD não pode bloquear o raio dos controles

        var textoGO = new GameObject("Texto", typeof(RectTransform), typeof(TextMeshProUGUI));
        textoGO.layer = hud.layer;
        textoGO.transform.SetParent(caixa.transform, false);
        Esticar((RectTransform)textoGO.transform, new Vector2(20f, 10f));
        var t = textoGO.GetComponent<TextMeshProUGUI>();
        t.font = fonte;
        t.text = "";
        t.color = Color.white;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.enableAutoSizing = true;
        t.fontSizeMin = 22f;
        t.fontSizeMax = 38f;
        t.raycastTarget = false;

        var legenda = raiz.AddComponent<LegendasAcessibilidade>();
        legenda.caixa = caixa;
        legenda.texto = t;
        caixa.SetActive(false);

        // Cronômetro: caixa mais larga para a fonte "Muito grande" não quebrar a linha.
        string extra = "";
        var timer = hud.transform.Find("Temporizador") as RectTransform;
        if (timer != null && timer.sizeDelta.x < 400f)
        {
            Undo.RecordObject(timer, "Acessibilidade");
            float direita = timer.anchoredPosition.x + timer.sizeDelta.x * (1f - timer.pivot.x);
            timer.sizeDelta = new Vector2(400f, Mathf.Max(timer.sizeDelta.y, 70f));
            timer.anchoredPosition = new Vector2(direita - timer.sizeDelta.x * (1f - timer.pivot.x), timer.anchoredPosition.y);
            extra = "Caixa do cronômetro alargada. ";
        }

        return "Legenda criada no HUD_Canvas. " + extra;
    }

    // ------------------------------------------------------------------
    // Utilitários de UI
    // ------------------------------------------------------------------

    private static RectTransform Grupo(RectTransform pai, string nome, Vector2 tamanho, Vector2 posicao)
    {
        var go = new GameObject(nome, typeof(RectTransform));
        go.layer = camadaUI;
        go.transform.SetParent(pai, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = tamanho;
        rt.anchoredPosition = posicao;
        return rt;
    }

    private static void Fundo(RectTransform pai, float alfa)
    {
        var go = new GameObject("Fundo", typeof(RectTransform), typeof(Image));
        go.layer = camadaUI;
        go.transform.SetParent(pai, false);
        Esticar((RectTransform)go.transform, Vector2.zero);
        var img = go.GetComponent<Image>();
        img.sprite = spriteFundo;
        img.type = Image.Type.Sliced;
        img.color = new Color(0.03f, 0.04f, 0.06f, alfa);
    }

    private static TextMeshProUGUI Texto(RectTransform pai, string nome, string texto, Vector2 pos, Vector2 tamanho,
                                         float fonteTam, TextAlignmentOptions alinhamento, bool negrito)
    {
        var go = new GameObject(nome, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = camadaUI;
        go.transform.SetParent(pai, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = tamanho;
        rt.anchoredPosition = pos;

        var t = go.GetComponent<TextMeshProUGUI>();
        t.font = fonte;
        t.text = texto;
        t.fontSize = fonteTam;
        t.color = Color.white;
        t.alignment = alinhamento;
        t.fontStyle = negrito ? FontStyles.Bold : FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.raycastTarget = false;
        return t;
    }

    private static Button Botao(RectTransform pai, string nome, string rotulo, Vector2 pos, Vector2 tamanho, float fonteMax)
    {
        var go = new GameObject(nome, typeof(RectTransform), typeof(Image), typeof(Button));
        go.layer = camadaUI;
        go.transform.SetParent(pai, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = tamanho;
        rt.anchoredPosition = pos;

        var img = go.GetComponent<Image>();
        img.sprite = spriteBotao;
        img.type = Image.Type.Sliced;
        img.color = Color.white;

        var b = go.GetComponent<Button>();
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        var cores = b.colors;
        cores.normalColor = new Color(0.2f, 0.22f, 0.26f);
        cores.selectedColor = cores.normalColor;
        b.colors = cores;

        var tgo = new GameObject("Texto", typeof(RectTransform), typeof(TextMeshProUGUI));
        tgo.layer = camadaUI;
        tgo.transform.SetParent(go.transform, false);
        Esticar((RectTransform)tgo.transform, new Vector2(10f, 6f));

        var t = tgo.GetComponent<TextMeshProUGUI>();
        t.font = fonte;
        t.text = rotulo;
        t.color = Color.white;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.enableAutoSizing = true;
        t.fontSizeMin = 16f;
        t.fontSizeMax = fonteMax;
        t.raycastTarget = false;
        return b;
    }

    private static void Esticar(RectTransform rt, Vector2 margem)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = margem;
        rt.offsetMax = -margem;
    }

    private static void Cubo(Transform pai, string nome, Vector3 pos, Vector3 escala, Material mat)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = nome;
        c.transform.SetParent(pai, false);
        c.transform.localPosition = pos;
        c.transform.localScale = escala;
        if (mat != null) c.GetComponent<Renderer>().sharedMaterial = mat;
        c.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}

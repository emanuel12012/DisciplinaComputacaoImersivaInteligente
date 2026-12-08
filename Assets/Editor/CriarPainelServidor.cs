using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// Monta o painel SERVIDOR IA no lobby (recria só ele). Não salva a cena.
public static class CriarPainelServidor
{
    private const string Nome = "PainelServidor";
    private static readonly Vector3 Posicao = new Vector3(14.4f, 0.1f, -20f);   // lado direito, área livre
    private static TMP_FontAsset fonte;
    private static Sprite spriteBotao, spriteFundo;
    private static int ui;

    [MenuItem("Ferramentas/Servidor IA/Criar painel")]
    public static void Criar()
    {
        fonte = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        spriteBotao = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        spriteFundo = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
        ui = Mathf.Max(0, LayerMask.NameToLayer("UI"));

        PainelServidor antigo = Object.FindAnyObjectByType<PainelServidor>(FindObjectsInactive.Include);
        if (antigo != null) Undo.DestroyObjectImmediate(antigo.gameObject);

        GameObject raiz = new GameObject(Nome);
        Undo.RegisterCreatedObjectUndo(raiz, "Painel servidor");
        GameObject lobby = GameObject.Find("Lobby");
        if (lobby != null) raiz.transform.SetParent(lobby.transform, true);
        GameObject spawn = GameObject.Find("LobbySpawnPoint");
        Vector3 frente = Posicao - (spawn != null ? spawn.transform.position : new Vector3(10.45f, 0f, -24.26f));
        frente.y = 0f;
        raiz.transform.SetPositionAndRotation(Posicao, Quaternion.LookRotation(frente.normalized, Vector3.up));

        Material mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materiais/Mat_PlacaMoldura.mat");
        Cubo(raiz.transform, "Base", new Vector3(0f, 0.02f, 0.05f), new Vector3(0.5f, 0.04f, 0.35f), mat);
        Cubo(raiz.transform, "Haste", new Vector3(0f, 0.38f, 0.08f), new Vector3(0.08f, 0.72f, 0.08f), mat);

        GameObject cg = new GameObject("Canvas_Servidor", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                                       typeof(GraphicRaycaster), typeof(TrackedDeviceGraphicRaycaster));
        cg.layer = ui;
        cg.transform.SetParent(raiz.transform, false);
        RectTransform rt = (RectTransform)cg.transform;
        rt.sizeDelta = new Vector2(1000f, 1100f);
        rt.localScale = Vector3.one * 0.001f;
        rt.localPosition = new Vector3(0f, 1.25f - Posicao.y, 0f);
        Canvas canvas = cg.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        XROrigin xr = Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
        if (xr != null) canvas.worldCamera = xr.Camera;
        cg.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

        PainelServidor p = raiz.AddComponent<PainelServidor>();

        RectTransform f = Grupo(rt, "Fechado", new Vector2(920f, 300f), new Vector2(0f, -100f));
        p.botaoAbrir = Botao(f, "Botao_Servidor", "SERVIDOR IA", Vector2.zero, new Vector2(840f, 220f), 90f);

        RectTransform a = Grupo(rt, "Aberto", new Vector2(1000f, 1100f), Vector2.zero);
        Texto(a, "Titulo", "SERVIDOR IA (OLLAMA)", new Vector2(0f, 495f), new Vector2(940f, 70f), 50f);

        p.campoIP = Botao(a, "Campo_IP", "IP:", new Vector2(-150f, 400f), new Vector2(620f, 90f), 44f);
        p.campoPorta = Botao(a, "Campo_Porta", "Porta:", new Vector2(325f, 400f), new Vector2(310f, 90f), 36f);
        p.textoIP = p.campoIP.GetComponentInChildren<TextMeshProUGUI>(true);
        p.textoPorta = p.campoPorta.GetComponentInChildren<TextMeshProUGUI>(true);

        // Teclado à esquerda (1 a 9; ponto, 0, apagar) e LIMPAR embaixo.
        p.teclas = new Button[13];
        for (int n = 1; n <= 9; n++)
            p.teclas[n] = Botao(a, "Tecla_" + n, n.ToString(), new Vector2(-400f + (n - 1) % 3 * 150f, 285f - (n - 1) / 3 * 105f), new Vector2(140f, 95f), 50f);
        p.teclas[10] = Botao(a, "Tecla_Ponto", ".", new Vector2(-400f, -30f), new Vector2(140f, 95f), 60f);
        p.teclas[0] = Botao(a, "Tecla_0", "0", new Vector2(-250f, -30f), new Vector2(140f, 95f), 50f);
        p.teclas[11] = Botao(a, "Tecla_Apagar", "APAGAR", new Vector2(-100f, -30f), new Vector2(140f, 95f), 28f);
        p.teclas[12] = Botao(a, "Tecla_Limpar", "LIMPAR", new Vector2(-250f, -135f), new Vector2(440f, 90f), 34f);

        Texto(a, "Rotulo_Recentes", "Servidores recentes", new Vector2(245f, 315f), new Vector2(470f, 50f), 30f);
        p.recentes = new Button[ConfiguracaoServidor.MaxRecentes];
        for (int i = 0; i < p.recentes.Length; i++)
            p.recentes[i] = Botao(a, "Recente_" + (i + 1), "-", new Vector2(245f, 240f - i * 90f), new Vector2(470f, 80f), 34f);

        Texto(a, "Rotulo_Modelo", "Modelo", new Vector2(245f, -45f), new Vector2(470f, 45f), 30f);
        p.modeloAnterior = Botao(a, "Modelo_Anterior", "<", new Vector2(50f, -125f), new Vector2(80f, 90f), 50f);
        p.textoModelo = Texto(a, "Modelo", "-", new Vector2(245f, -125f), new Vector2(290f, 90f), 34f);
        p.modeloProximo = Botao(a, "Modelo_Proximo", ">", new Vector2(440f, -125f), new Vector2(80f, 90f), 50f);

        p.textoStatus = Texto(a, "Status", "", new Vector2(0f, -275f), new Vector2(920f, 150f), 36f);

        p.botaoTestar = Botao(a, "Botao_Testar", "TESTAR", new Vector2(-310f, -430f), new Vector2(290f, 110f), 40f);
        p.botaoSalvar = Botao(a, "Botao_Salvar", "SALVAR", new Vector2(0f, -430f), new Vector2(290f, 110f), 40f);
        p.botaoVoltar = Botao(a, "Botao_Voltar", "VOLTAR", new Vector2(310f, -430f), new Vector2(290f, 110f), 40f);

        p.grupoFechado = f.gameObject;
        p.grupoAberto = a.gameObject;
        a.gameObject.SetActive(false);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Servidor IA] Painel criado.");
    }

    private static RectTransform Grupo(RectTransform pai, string nome, Vector2 tam, Vector2 pos)
    {
        RectTransform g = Novo(pai, nome, tam, pos);
        Image img = Novo(g, "Fundo", tam, Vector2.zero).gameObject.AddComponent<Image>();
        img.sprite = spriteFundo;
        img.type = Image.Type.Sliced;
        img.color = new Color(0.03f, 0.04f, 0.06f, 0.94f);
        return g;
    }

    private static RectTransform Novo(RectTransform pai, string nome, Vector2 tam, Vector2 pos)
    {
        GameObject go = new GameObject(nome, typeof(RectTransform));
        go.layer = ui;
        go.transform.SetParent(pai, false);
        RectTransform r = (RectTransform)go.transform;
        r.sizeDelta = tam;
        r.anchoredPosition = pos;
        return r;
    }

    private static TextMeshProUGUI Texto(RectTransform pai, string nome, string s, Vector2 pos, Vector2 tam, float max)
    {
        TextMeshProUGUI t = Novo(pai, nome, tam, pos).gameObject.AddComponent<TextMeshProUGUI>();
        t.font = fonte;
        t.text = s;
        t.color = Color.white;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.enableAutoSizing = true;
        t.fontSizeMin = 16f;
        t.fontSizeMax = max;
        t.raycastTarget = false;
        return t;
    }

    private static Button Botao(RectTransform pai, string nome, string s, Vector2 pos, Vector2 tam, float max)
    {
        RectTransform r = Novo(pai, nome, tam, pos);
        Image img = r.gameObject.AddComponent<Image>();
        img.sprite = spriteBotao;
        img.type = Image.Type.Sliced;
        Button b = r.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        Texto(r, "Texto", s, Vector2.zero, tam - new Vector2(20f, 12f), max);
        return b;
    }

    private static void Cubo(Transform pai, string nome, Vector3 pos, Vector3 escala, Material mat)
    {
        GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = nome;
        c.transform.SetParent(pai, false);
        c.transform.localPosition = pos;
        c.transform.localScale = escala;
        if (mat != null) c.GetComponent<Renderer>().sharedMaterial = mat;
        c.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}

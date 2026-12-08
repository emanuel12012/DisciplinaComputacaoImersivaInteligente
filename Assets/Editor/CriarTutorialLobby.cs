using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Monta o "TutorialLobby" na cena aberta: o painel COMO JOGAR (6 páginas) e a placa que o reabre.
/// Pode ser executado de novo: recria só o objeto TutorialLobby.
/// </summary>
public static class CriarTutorialLobby
{
    private const string Nome = "TutorialLobby";
    private const string PastaIcones = "Assets/Tutorial/Icones";
    private const float Larg = 1400f, Alt = 1000f;
    private const float Escala = 0.00085f;   // 1,19 x 0,85 m a 1,3 m dos olhos
    private static readonly Vector3 PosPlaca = new Vector3(5.2f, 0.1f, -20f);

    private static readonly Color Verde = new Color(0.35f, 1f, 0.4f);
    private static readonly Color Laranja = new Color(1f, 0.735f, 0.1f);
    private static readonly Color Vermelho = new Color(1f, 0.48f, 0.42f);
    private static readonly Color Amarelo = new Color(1f, 0.82f, 0.1f);
    private static readonly Color Azul = new Color(0.45f, 0.8f, 1f);
    private static readonly Color FundoCartao = new Color(0.12f, 0.14f, 0.18f, 1f);

    private static TMP_FontAsset fonte;
    private static Sprite spriteBotao, spritePonto;
    private static int camada;

    [MenuItem("Ferramentas/Tutorial/Criar tutorial do lobby")]
    public static void Criar()
    {
        fonte = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        spriteBotao = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        spritePonto = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        camada = Mathf.Max(0, LayerMask.NameToLayer("UI"));
        PrepararIcones();

        GameObject antigo = GameObject.Find(Nome);
        if (antigo != null) Undo.DestroyObjectImmediate(antigo);

        XROrigin xr = Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
        Camera cam = xr != null ? xr.Camera : null;

        GameObject raiz = new GameObject(Nome);
        Undo.RegisterCreatedObjectUndo(raiz, "Tutorial");
        GameObject lobby = GameObject.Find("Lobby");
        if (lobby != null) raiz.transform.SetParent(lobby.transform, true);

        TutorialLobby tut = raiz.AddComponent<TutorialLobby>();
        tut.grid = Object.FindAnyObjectByType<DungeonGrid>(FindObjectsInactive.Include);

        CriarPainel(raiz.transform, tut, cam);
        CriarPlaca(raiz.transform, tut, cam);

        EditorUtility.SetDirty(tut);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Tutorial] TutorialLobby criado: " + tut.paginas.Length + " páginas e placa COMO JOGAR.");
    }

    // ------------------------------------------------------------------
    // Painel
    // ------------------------------------------------------------------

    private static void CriarPainel(Transform raiz, TutorialLobby tut, Camera cam)
    {
        RectTransform c = NovoCanvas(raiz, "Canvas_Tutorial", new Vector2(Larg, Alt), Escala, cam);
        c.position = new Vector3(10.45f, 1.5f, -22.9f);
        c.GetComponent<Canvas>().sortingOrder = 20; // acima do HUD (10)
        c.gameObject.AddComponent<PainelSegueOlhar>();
        tut.painel = c.gameObject;

        Fundo(c, new Color(0.03f, 0.04f, 0.06f, 1f));
        Texto(c, "Titulo", "COMO JOGAR", new Vector2(0, 445), new Vector2(900, 80), 54, 30, TextAlignmentOptions.Center, true).color = Amarelo;
        Caixa(c, "LinhaTitulo", new Vector2(0, 398), new Vector2(1280, 4), Amarelo);

        var pags = new List<GameObject>();

        // 1. Bem-vindo
        RectTransform p = Pagina(c, pags, "Pagina1_BemVindo", "Bem-vindo ao Escape Room!");
        Icone(p, "Alvo", new Vector2(-500, 130), 170, Amarelo);
        Texto(p, "Intro", "Seu objetivo é explorar o labirinto, encontrar pistas, resolver o enigma da senha e escapar no menor tempo possível.",
              new Vector2(110, 130), new Vector2(980, 230), 40, 22, TextAlignmentOptions.MidlineLeft, false);
        Passo(p, "Lupa", "Explore", -450);
        Passo(p, "Teclado", "Digite a senha", -150);
        Passo(p, "Alavanca", "Puxe a alavanca", 150);
        Passo(p, "Saida", "Escape", 450);

        // 2. Movimentação
        p = Pagina(c, pags, "Pagina2_Movimentacao", "Movimentação e controles");
        Cartao(p, "Teleporte", "TELEPORTE (recomendado)", "Analógico DIREITO para a frente: mire o arco no chão e solte para ir. É a forma mais confortável em VR.", 205, 166, Verde);
        Cartao(p, "Joystick", "JOYSTICK (caminhada contínua)", "Analógico ESQUERDO. Pode causar tontura ou enjoo: se você for sensível, prefira o teleporte.", 30, 166, Laranja);
        Cartao(p, "Giro", "GIRAR POR ETAPAS", "Analógico DIREITO para os lados: gira " + GrausDoGiro() + " graus por vez.", -125, 126, Azul);
        Cartao(p, "Gatilho", "APONTAR E USAR", "Gatilho do indicador, em qualquer mão: telas, totens, miniatura e alavanca.", -267, 140, Azul);

        // 3. Dificuldade
        p = Pagina(c, pags, "Pagina3_Dificuldade", "Escolha da dificuldade");
        Cartao(p, "LabirintoFacil", "FÁCIL", "Labirinto menor e percurso mais simples. Ideal para conhecer o jogo.", 195, 160, Verde);
        Cartao(p, "LabirintoMedio", "MÉDIO", "Labirinto maior, com mais bifurcações e caminhos alternativos para explorar.", 25, 160, Laranja);
        Cartao(p, "LabirintoDificil", "DIFÍCIL", "Ainda maior e mais complexo: mais caminhos, becos sem saída e decisões.", -145, 160, Vermelho);
        Texto(p, "Nota", "Escolha nos totens do lobby. A dificuldade muda o tamanho e a complexidade do labirinto.",
              new Vector2(0, -285), new Vector2(1240, 96), 32, 18, TextAlignmentOptions.Center, false);

        // 4. Pistas e totem
        p = Pagina(c, pags, "Pagina4_Pistas", "Pistas e ajuda");
        Cartao(p, "Lupa", "EXPLORE", "Percorra os corredores e observe as placas com pistas espalhadas pelo cenário.", 195, 160, Azul);
        Cartao(p, "Placa", "DESCUBRA A SENHA", "São quatro dígitos. Não é preciso adivinhar: com raciocínio lógico, as pistas levam à solução.", 20, 166, Azul);
        tut.textoTotem = Cartao(p, "Totem", "TOTEM DE DICAS", "", -190, 230, Vermelho);

        // 5. Sequência
        p = Pagina(c, pags, "Pagina5_Saida", "Da senha até a saída");
        string[] ic = { "Lupa", "Teclado", "Energia", "Alavanca", "Porta", "Saida" };
        string[] tx =
        {
            "Encontre as pistas e descubra a senha.", "Digite os quatro números no teclado.",
            "Com a senha correta, a alavanca é energizada.", "Segure a alavanca com o gatilho e puxe na direção da seta.",
            "A porta se abre.", "Passe pela porta para concluir a partida."
        };
        for (int i = 0; i < 6; i++)
        {
            Vector2 pos = new Vector2(i % 2 == 0 ? -315 : 315, 180 - (i / 2) * 180);
            RectTransform cx = Caixa(p, "Passo" + (i + 1), pos, new Vector2(610, 166), FundoCartao);
            Icone(cx, ic[i], new Vector2(-232, 0), 96, Amarelo);
            Texto(cx, "Texto", "<b>" + (i + 1) + ".</b> " + tx[i], new Vector2(58, 0), new Vector2(460, 154), 34, 18, TextAlignmentOptions.MidlineLeft, false);
        }

        // 6. Acessibilidade
        p = Pagina(c, pags, "Pagina6_Acessibilidade", "Acessibilidade");
        Icone(p, "Acessibilidade", new Vector2(-500, 180), 160, Azul);
        Texto(p, "Intro", "No pedestal ACESSIBILIDADE, no lobby, você pode:", new Vector2(110, 180), new Vector2(980, 150), 40, 22, TextAlignmentOptions.MidlineLeft, true);
        string[] ac =
        {
            "Aumentar o tamanho dos textos", "Ativar alto contraste", "Habilitar legendas",
            "Ajustar volumes", "Jogar sentado ou em pé", "Ajustar a altura (sentado)"
        };
        for (int i = 0; i < 6; i++)
        {
            Vector2 pos = new Vector2(i % 2 == 0 ? -315 : 315, 15 - (i / 2) * 124);
            RectTransform cx = Caixa(p, "Opcao" + (i + 1), pos, new Vector2(610, 112), FundoCartao);
            Caixa(cx, "Faixa", new Vector2(-299, 0), new Vector2(12, 112), Azul);
            Texto(cx, "Texto", ac[i], new Vector2(10, 0), new Vector2(550, 104), 34, 18, TextAlignmentOptions.MidlineLeft, false);
        }

        tut.paginas = pags.ToArray();

        // Rodapé
        tut.botaoVoltar = Botao(c, "Botao_Voltar", "VOLTAR", new Vector2(-560, -430), new Vector2(230, 100), 36, Color.white);
        tut.botaoAvancar = Botao(c, "Botao_Avancar", "AVANÇAR", new Vector2(560, -430), new Vector2(230, 100), 36, Color.white);
        tut.botaoEntendi = Botao(c, "Botao_Entendi", "ENTENDI — IR PARA O LOBBY", new Vector2(0, -440), new Vector2(820, 90), 42, Color.black);

        tut.indicadores = new Image[pags.Count];
        for (int i = 0; i < pags.Count; i++)
        {
            RectTransform d = Caixa(c, "Indicador" + (i + 1), new Vector2(-190 + i * 44, -366), new Vector2(20, 20), Color.gray);
            Image im = d.GetComponent<Image>();
            im.sprite = spritePonto;
            tut.indicadores[i] = im;
        }
        tut.textoPagina = Texto(c, "TextoPagina", "1 de 6", new Vector2(170, -366), new Vector2(200, 50), 30, 18, TextAlignmentOptions.Center, false);

        for (int i = 1; i < pags.Count; i++) pags[i].SetActive(false);
        c.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------
    // Placa que reabre o tutorial
    // ------------------------------------------------------------------

    private static void CriarPlaca(Transform raiz, TutorialLobby tut, Camera cam)
    {
        GameObject placa = new GameObject("Placa_ComoJogar");
        placa.transform.SetParent(raiz, false);

        Vector3 alvo = new Vector3(10.45f, 0f, -24.26f);
        GameObject spawn = GameObject.Find("LobbySpawnPoint");
        if (spawn != null) alvo = spawn.transform.position;
        Vector3 f = PosPlaca - alvo;
        f.y = 0f;
        placa.transform.SetPositionAndRotation(PosPlaca, Quaternion.LookRotation(f.normalized, Vector3.up));

        Material m = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materiais/Mat_PlacaMoldura.mat");
        Cubo(placa.transform, "Base", new Vector3(0, 0.02f, 0.05f), new Vector3(0.4f, 0.04f, 0.3f), m);
        Cubo(placa.transform, "Haste", new Vector3(0, 0.5f, 0.06f), new Vector3(0.06f, 0.96f, 0.06f), m);

        RectTransform c = NovoCanvas(placa.transform, "Canvas_ComoJogar", new Vector2(640, 200), 0.001f, cam);
        c.localPosition = new Vector3(0, 1.05f, 0);
        Fundo(c, new Color(0.03f, 0.04f, 0.06f, 0.92f));
        tut.botaoComoJogar = Botao(c, "Botao_ComoJogar", "COMO JOGAR", Vector2.zero, new Vector2(590, 150), 66, Color.white);
    }

    // ------------------------------------------------------------------
    // Utilitários
    // ------------------------------------------------------------------

    private static int GrausDoGiro()
    {
        SnapTurnProvider s = Object.FindAnyObjectByType<SnapTurnProvider>(FindObjectsInactive.Include);
        return s != null ? Mathf.RoundToInt(s.turnAmount) : 45;
    }

    private static void PrepararIcones()
    {
        AssetDatabase.Refresh();
        foreach (string g in AssetDatabase.FindAssets("t:Texture2D", new[] { PastaIcones }))
        {
            var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g)) as TextureImporter;
            if (ti == null) continue;
            if (ti.textureType == TextureImporterType.Sprite && ti.spriteImportMode == SpriteImportMode.Single && ti.mipmapEnabled) continue;

            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true; // sem cintilação no headset
            ti.SaveAndReimport();
        }
    }

    private static RectTransform NovoCanvas(Transform pai, string nome, Vector2 tam, float escala, Camera cam)
    {
        var go = new GameObject(nome, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                                typeof(GraphicRaycaster), typeof(TrackedDeviceGraphicRaycaster));
        go.layer = camada;
        go.transform.SetParent(pai, false);

        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

        var rt = (RectTransform)go.transform;
        rt.sizeDelta = tam;
        rt.localScale = Vector3.one * escala;
        return rt;
    }

    private static RectTransform Pagina(RectTransform pai, List<GameObject> lista, string nome, string titulo)
    {
        RectTransform rt = Grupo(pai, nome, Vector2.zero, new Vector2(Larg, Alt));
        Texto(rt, "Subtitulo", titulo, new Vector2(0, 342), new Vector2(1280, 90), 46, 26, TextAlignmentOptions.Center, true);
        lista.Add(rt.gameObject);
        return rt;
    }

    private static TextMeshProUGUI Cartao(RectTransform pai, string icone, string titulo, string corpo, float y, float alt, Color cor)
    {
        RectTransform cx = Caixa(pai, "Cartao_" + icone, new Vector2(0, y), new Vector2(1260, alt), FundoCartao);
        Caixa(cx, "Faixa", new Vector2(-624, 0), new Vector2(12, alt), cor);
        Icone(cx, icone, new Vector2(-540, 0), Mathf.Min(alt - 24, 120), cor);

        float topo = Mathf.Clamp(alt * 0.34f, 46f, 60f);
        Texto(cx, "Titulo", titulo, new Vector2(75, (alt - topo) / 2f - 2), new Vector2(1070, topo), 36, 20, TextAlignmentOptions.MidlineLeft, true).color = cor;
        return Texto(cx, "Texto", corpo, new Vector2(75, -topo / 2f + 2), new Vector2(1070, alt - topo - 8), 32, 17, TextAlignmentOptions.MidlineLeft, false);
    }

    private static void Passo(RectTransform pai, string icone, string rotulo, float x)
    {
        RectTransform cx = Caixa(pai, "Resumo_" + icone, new Vector2(x, -155), new Vector2(285, 270), FundoCartao);
        Icone(cx, icone, new Vector2(0, 45), 130, Azul);
        Texto(cx, "Texto", rotulo, new Vector2(0, -85), new Vector2(270, 90), 34, 18, TextAlignmentOptions.Center, true);
    }

    private static RectTransform Grupo(RectTransform pai, string nome, Vector2 pos, Vector2 tam)
    {
        var go = new GameObject(nome, typeof(RectTransform));
        go.layer = camada;
        go.transform.SetParent(pai, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = tam;
        rt.anchoredPosition = pos;
        return rt;
    }

    private static RectTransform Caixa(RectTransform pai, string nome, Vector2 pos, Vector2 tam, Color cor)
    {
        RectTransform rt = Grupo(pai, nome, pos, tam);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = cor;
        img.raycastTarget = false;
        return rt;
    }

    private static void Icone(RectTransform pai, string nome, Vector2 pos, float lado, Color cor)
    {
        RectTransform rt = Caixa(pai, "Icone_" + nome, pos, new Vector2(lado, lado), cor);
        var img = rt.GetComponent<Image>();
        img.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PastaIcones + "/" + nome + ".png");
        img.preserveAspect = true;
        if (img.sprite == null) Debug.LogWarning("[Tutorial] Ícone não encontrado: " + nome);
    }

    private static void Fundo(RectTransform pai, Color cor)
    {
        RectTransform rt = Caixa(pai, "Fundo", Vector2.zero, Vector2.zero, cor);
        Esticar(rt, Vector2.zero);
        var img = rt.GetComponent<Image>();
        img.raycastTarget = true; // opaco (sem sprite) e segura o raio: nenhuma UI atrás do painel é acionada
    }

    private static TextMeshProUGUI Texto(RectTransform pai, string nome, string texto, Vector2 pos, Vector2 tam,
                                         float max, float min, TextAlignmentOptions alinhamento, bool negrito)
    {
        RectTransform rt = Grupo(pai, nome, pos, tam);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = fonte;
        t.text = texto;
        t.color = Color.white;
        t.alignment = alinhamento;
        t.fontStyle = negrito ? FontStyles.Bold : FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.enableAutoSizing = true;
        t.fontSizeMin = min;
        t.fontSizeMax = max;
        t.raycastTarget = false;
        return t;
    }

    private static Button Botao(RectTransform pai, string nome, string rotulo, Vector2 pos, Vector2 tam, float max, Color corTexto)
    {
        RectTransform rt = Grupo(pai, nome, pos, tam);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = spriteBotao;
        img.type = Image.Type.Sliced;

        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.navigation = new Navigation { mode = Navigation.Mode.None };

        TextMeshProUGUI t = Texto(rt, "Texto", rotulo, Vector2.zero, Vector2.zero, max, 16, TextAlignmentOptions.Center, true);
        Esticar(t.rectTransform, new Vector2(10, 6));
        t.color = corTexto;
        return b;
    }

    private static void Esticar(RectTransform rt, Vector2 margem)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = margem;
        rt.offsetMax = -margem;
    }

    private static void Cubo(Transform pai, string nome, Vector3 pos, Vector3 esc, Material m)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = nome;
        c.transform.SetParent(pai, false);
        c.transform.localPosition = pos;
        c.transform.localScale = esc;
        if (m != null) c.GetComponent<Renderer>().sharedMaterial = m;
        c.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}

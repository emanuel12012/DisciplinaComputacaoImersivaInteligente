using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Menu: Ferramentas > Meta Quest > Criar Maquete no Lobby
/// Monta a mesa "MesaMaqueteLabirinto" (Modo Deus) no canto frente-direita do Lobby:
/// pedestal de 0,9 m, tampo escuro 1,2 x 1,2 m, placa de título, botões GERAR / LIMPAR
/// (XR Simple Interactable) e a MaqueteLabirintoController. Pode ser executado de novo.
/// </summary>
public static class CriarMaqueteLobby
{
    private const string NomeMesa = "MesaMaqueteLabirinto";
    private const string Pasta = "Assets/Materiais";

    // Canto frente-direita do Lobby (interior x 4,25..15,75 / z -25,75..-14,25; piso em y = 0,1).
    private static readonly Vector3 Posicao = new Vector3(14.0f, 0.1f, -17.0f);

    [MenuItem("Ferramentas/Meta Quest/Criar Maquete no Lobby")]
    public static void Criar()
    {
        GameObject antiga = GameObject.Find(NomeMesa);
        if (antiga != null) Undo.DestroyObjectImmediate(antiga);

        // Materiais
        Material escuro = Lit("Mat_PlacaFundo", new Color(0.07f, 0.07f, 0.08f), 0.6f, 0.35f);
        Material bronze = Lit("Mat_PlacaMoldura", new Color(0.62f, 0.45f, 0.2f), 0.9f, 0.55f);
        Material botaoGerar = Lit("Mat_Maquete_BotaoGerar", new Color(0.1f, 0.75f, 0.9f), 0.2f, 0.6f);
        Material botaoLimpar = Lit("Mat_Maquete_BotaoLimpar", new Color(0.85f, 0.15f, 0.12f), 0.2f, 0.6f);

        // Holograma ciano com sombreamento (Simple Lit, barato): topo e laterais ficam em tons diferentes,
        // e o brilho (emissão) mantém o ciano vivo mesmo com pouca luz.
        Material mParede = SimpleLitEmissivo("Mat_Maquete_Parede", new Color(0.1f, 0.75f, 0.95f), new Color(0.02f, 0.25f, 0.33f));
        Material mBase = Unlit("Mat_Maquete_Base", new Color(0.05f, 0.06f, 0.08f));
        Material mInicio = Unlit("Mat_Maquete_Inicio", new Color(0.15f, 0.35f, 1f));
        Material mAlavanca = Unlit("Mat_Maquete_AlavancaTeclado", new Color(1f, 0.85f, 0.1f));
        Material mSaida = Unlit("Mat_Maquete_Saida", new Color(0.15f, 1f, 0.3f));

        // Raiz (frente da mesa = -Z, voltada para o spawn do lobby)
        var raiz = new GameObject(NomeMesa);
        Undo.RegisterCreatedObjectUndo(raiz, "Criar maquete");
        GameObject lobby = GameObject.Find("Lobby");
        if (lobby != null) raiz.transform.SetParent(lobby.transform, true);
        raiz.transform.SetPositionAndRotation(Posicao, Quaternion.identity);

        // Estrutura (com collider: o jogador não atravessa a mesa)
        Cubo(raiz.transform, "Pedestal", new Vector3(0f, 0.42f, 0f), new Vector3(0.45f, 0.84f, 0.45f), escuro, true);
        Cubo(raiz.transform, "Borda", new Vector3(0f, 0.865f, 0f), new Vector3(1.26f, 0.03f, 1.26f), bronze, false);
        Cubo(raiz.transform, "Tampo", new Vector3(0f, 0.88f, 0f), new Vector3(1.2f, 0.04f, 1.2f), escuro, true);   // topo em 0,90 m
        Cubo(raiz.transform, "PainelBotoes", new Vector3(0f, 0.86f, -0.71f), new Vector3(1.2f, 0.04f, 0.22f), escuro, true);

        // Container da miniatura: centro da face de cima do tampo
        var container = new GameObject("ContainerMaquete").transform;
        container.SetParent(raiz.transform, false);
        container.localPosition = new Vector3(0f, 0.9f, 0f);

        // Placa de título na borda de trás
        Cubo(raiz.transform, "Poste_E", new Vector3(-0.52f, 1.17f, 0.64f), new Vector3(0.03f, 0.55f, 0.03f), bronze, false);
        Cubo(raiz.transform, "Poste_D", new Vector3(0.52f, 1.17f, 0.64f), new Vector3(0.03f, 0.55f, 0.03f), bronze, false);
        Cubo(raiz.transform, "PlacaTitulo_Moldura", new Vector3(0f, 1.45f, 0.655f), new Vector3(1.2f, 0.25f, 0.02f), bronze, false);
        Cubo(raiz.transform, "PlacaTitulo", new Vector3(0f, 1.45f, 0.64f), new Vector3(1.15f, 0.2f, 0.03f), escuro, false);
        Texto(raiz.transform, "Titulo", "MINIATURA DO LABIRINTO", new Vector3(0f, 1.45f, 0.605f), Quaternion.identity,
              new Vector2(1.08f, 0.16f), 0.9f, new Color(0.55f, 0.95f, 1f));

        // Controller
        var ctrl = raiz.AddComponent<MaqueteLabirintoController>();
        ctrl.container = container;
        ctrl.tamanhoMaximo = 1.0f;
        ctrl.alturaParede = 0.6f;
        ctrl.materialParede = mParede;
        ctrl.materialBase = mBase;
        ctrl.materialInicio = mInicio;
        ctrl.materialAlavanca = mAlavanca;
        ctrl.materialSaida = mSaida;

        Quaternion inclinado = Quaternion.Euler(50f, 0f, 0f); // rótulos deitados, voltados para quem está em frente
        ctrl.textoStatus = Texto(raiz.transform, "TextoStatus", "Toque em GERAR MINIATURA", new Vector3(0f, 0.905f, -0.77f), inclinado,
                                 new Vector2(0.4f, 0.06f), 0.35f, Color.white);

        Botao(raiz.transform, ctrl, BotaoMaquete.Acao.GerarMiniatura, "Botao_GerarMiniatura", -0.38f, botaoGerar, "GERAR MINIATURA", new Color(0.55f, 0.95f, 1f), inclinado);
        Botao(raiz.transform, ctrl, BotaoMaquete.Acao.LimparMiniatura, "Botao_LimparMiniatura", 0.38f, botaoLimpar, "LIMPAR MINIATURA", new Color(1f, 0.6f, 0.55f), inclinado);

        EditorUtility.SetDirty(raiz);
        var cena = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(cena);
        EditorSceneManager.SaveScene(cena);
        AssetDatabase.SaveAssets();

        Debug.Log($"[Maquete] '{NomeMesa}' criada em {Posicao} (tampo a 0,9 m, 1,2 x 1,2 m) com botões GERAR/LIMPAR.");
    }

    private static void Botao(Transform pai, MaqueteLabirintoController ctrl, BotaoMaquete.Acao acao, string nome, float x,
                              Material mat, string rotulo, Color corRotulo, Quaternion rotRotulo)
    {
        Cubo(pai, nome + "_Base", new Vector3(x, 0.885f, -0.67f), new Vector3(0.16f, 0.01f, 0.16f), AssetDatabase.LoadAssetAtPath<Material>($"{Pasta}/Mat_PlacaMoldura.mat"), false);

        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        b.name = nome;
        b.transform.SetParent(pai, false);
        b.transform.localPosition = new Vector3(x, 0.9f, -0.67f);
        b.transform.localScale = new Vector3(0.11f, 0.015f, 0.11f);
        b.GetComponent<Renderer>().sharedMaterial = mat;

        // Alvo mais generoso para o raio e para o toque da mão.
        Object.DestroyImmediate(b.GetComponent<Collider>());
        BoxCollider box = b.AddComponent<BoxCollider>();
        box.size = new Vector3(1.25f, 3f, 1.25f);

        var botao = b.AddComponent<BotaoMaquete>();
        botao.acao = acao;
        botao.maquete = ctrl;

        var inter = b.AddComponent<XRSimpleInteractable>();
        inter.colliders.Add(box);
        UnityEventTools.AddVoidPersistentListener(inter.selectEntered, botao.Interagir);

        Texto(pai, nome + "_Rotulo", rotulo, new Vector3(x, 0.905f, -0.77f), rotRotulo, new Vector2(0.3f, 0.06f), 0.4f, corRotulo);
    }

    private static GameObject Cubo(Transform pai, string nome, Vector3 pos, Vector3 escala, Material mat, bool comCollider)
    {
        GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = nome;
        c.transform.SetParent(pai, false);
        c.transform.localPosition = pos;
        c.transform.localScale = escala;
        if (mat != null) c.GetComponent<Renderer>().sharedMaterial = mat;
        if (!comCollider) Object.DestroyImmediate(c.GetComponent<Collider>());
        return c;
    }

    private static TextMeshPro Texto(Transform pai, string nome, string texto, Vector3 pos, Quaternion rot, Vector2 tamanho, float fonteMax, Color cor)
    {
        var go = new GameObject(nome);
        go.transform.SetParent(pai, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;

        var t = go.AddComponent<TextMeshPro>();
        t.text = texto;
        t.rectTransform.sizeDelta = tamanho;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.1f;
        t.fontSizeMax = fonteMax;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.color = cor;
        return t;
    }

    private static Material Lit(string nome, Color cor, float metalico, float suavidade)
    {
        Material m = Carregar(nome, "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", cor);
        m.SetFloat("_Metallic", metalico);
        m.SetFloat("_Smoothness", suavidade);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material SimpleLitEmissivo(string nome, Color cor, Color emissao)
    {
        Material m = Carregar(nome, "Universal Render Pipeline/Simple Lit");
        m.SetColor("_BaseColor", cor);
        m.SetColor("_EmissionColor", emissao);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material Unlit(string nome, Color cor)
    {
        Material m = Carregar(nome, "Universal Render Pipeline/Unlit");
        m.SetColor("_BaseColor", cor);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material Carregar(string nome, string shader)
    {
        if (!AssetDatabase.IsValidFolder(Pasta)) AssetDatabase.CreateFolder("Assets", "Materiais");

        string caminho = $"{Pasta}/{nome}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
        if (m == null)
        {
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, caminho);
        }
        else if (m.shader.name != shader)
        {
            m.shader = Shader.Find(shader);
        }
        return m;
    }
}

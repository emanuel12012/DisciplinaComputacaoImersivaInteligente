using System.Collections.Generic;
using System.Text;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Menu: Ferramentas > Meta Quest > Configurar cena VR
/// Aplica na cena aberta e nos prefabs a configuração do Quest (pode ser executado várias vezes).
///  1. XR Origin: Tracking Origin Mode = Floor, apoiado no chão do Lobby.
///  2. Giro: Continuous Turn Provider desativado, Snap Turn Provider ativo (45°).
///  3. Teleporte: Teleportation Provider e Teleport Interactors ativos; Teleportation Area no
///     chão do Lobby e no prefab Assets/FloorPrefab.
///  4. Cabo da Alavanca com XR Grab Interactable (puxada física, sem arrancar o cabo do Pivo) e
///     XR Simple Interactable no BotaoVermelho do prefab Assets/TotemAjuda (Select Entered -> Interagir()).
///  5. Botão World Space "SAIR DA PARTIDA" no controle esquerdo -> GameManager.RetornarLobby().
///  Locomoção: andar pelo analógico esquerdo (Smooth Motion ligado), CharacterController com radius 0.28.
///  Saída: gatilho de vitória da PortaMedieval cobrindo toda a área da porta (soleira até a parede preta).
///  Placas: materiais URP de placa escura e moldura de bronze no DungeonGrid.
///  Desempenho: SSAO desligado nos renderers URP e Motion Blur desligado nos Volume Profiles.
/// </summary>
public static class ConfigurarQuestVR
{
    private const string CaminhoFloorPrefab = "Assets/FloorPrefab.prefab";
    private const string CaminhoTotemPrefab = "Assets/TotemAjuda.prefab";
    private const string CaminhoPortaPrefab = "Assets/PortaMedieval.prefab";
    private const string PastaMateriais = "Assets/Materiais";
    private const string NomeMenuSair = "MenuSair_Canvas";
    private const float RaioCharacterController = 0.28f;

    private static StringBuilder relatorio;

    [MenuItem("Ferramentas/Meta Quest/Configurar cena VR")]
    public static void Configurar()
    {
        relatorio = new StringBuilder();

        XROrigin origin = Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
        if (origin == null)
        {
            Debug.LogError("[Quest VR] Nenhum XR Origin encontrado na cena aberta.");
            return;
        }

        GameManager gm = Object.FindAnyObjectByType<GameManager>(FindObjectsInactive.Include);

        ConfigurarAltura(origin, gm);
        ConfigurarGiro(origin);
        TeleportationProvider provider = ConfigurarTeleporte(origin);
        ConfigurarChaoLobby(provider);
        ConfigurarFloorPrefab();
        ConfigurarAlavancas();
        ConfigurarTotemPrefab();
        ConfigurarEventSystem();
        ConfigurarMenuSair(origin, gm);
        ConfigurarHUD(origin, gm);
        ConfigurarConforto(origin);
        ConfigurarPortaPrefab();
        ConfigurarPlacas();
        ConfigurarDesempenho();

        var cena = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(cena);
        EditorSceneManager.SaveScene(cena);
        AssetDatabase.SaveAssets();

        // Sem caixa de diálogo: o menu também é executado por automação (MCP), e um diálogo modal travaria o Editor.
        Debug.Log("[Quest VR] Configuração concluída:\n" + relatorio);
    }

    // ------------------------------------------------------------------
    // 1. Altura
    // ------------------------------------------------------------------

    private static void ConfigurarAltura(XROrigin origin, GameManager gm)
    {
        Undo.RecordObject(origin, "Quest VR: Tracking Origin");
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
        if (origin.CameraYOffset < 0.5f) origin.CameraYOffset = 1.36144f; // só usado se o headset cair em modo Device
        PrefabUtility.RecordPrefabInstancePropertyModifications(origin);

        // Rig com os pés no chão do lobby (em Floor, a altura vem do headset; o rig não pode flutuar).
        if (gm != null && gm.lobbySpawnPoint != null)
        {
            Vector3 pes = GameManager.ProcurarChao(gm.lobbySpawnPoint.position, origin.gameObject, 0f, gm.folgaSobreChao);

            Undo.RecordObject(origin.transform, "Quest VR: posição do XR Origin");
            origin.transform.SetPositionAndRotation(pes, Quaternion.Euler(0f, gm.lobbySpawnPoint.eulerAngles.y, 0f));
            PrefabUtility.RecordPrefabInstancePropertyModifications(origin.transform);

            relatorio.AppendLine($"1. Tracking Origin = Floor; XR Origin apoiado no chão do lobby em {pes}.");
        }
        else
        {
            relatorio.AppendLine("1. Tracking Origin = Floor (GameManager/LobbySpawnPoint não encontrado: posição não ajustada).");
        }

        if (gm != null && gm.player != origin.gameObject)
        {
            Undo.RecordObject(gm, "Quest VR: player");
            gm.player = origin.gameObject;
            relatorio.AppendLine("   GameManager.player apontado para o XR Origin.");
        }

        DungeonGrid grid = Object.FindAnyObjectByType<DungeonGrid>(FindObjectsInactive.Include);
        if (grid != null && grid.player != origin.gameObject)
        {
            Undo.RecordObject(grid, "Quest VR: player");
            grid.player = origin.gameObject;
            relatorio.AppendLine("   DungeonGrid.player apontado para o XR Origin.");
        }
    }

    // ------------------------------------------------------------------
    // 2. Giro
    // ------------------------------------------------------------------

    private static void ConfigurarGiro(XROrigin origin)
    {
        int continuos = 0, snaps = 0;

        foreach (ContinuousTurnProvider c in origin.GetComponentsInChildren<ContinuousTurnProvider>(true))
        {
            Undo.RecordObject(c, "Quest VR: Continuous Turn");
            c.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            continuos++;
        }

        foreach (SnapTurnProvider s in origin.GetComponentsInChildren<SnapTurnProvider>(true))
        {
            Undo.RecordObject(s, "Quest VR: Snap Turn");
            s.enabled = true;
            s.turnAmount = 45f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(s);

            if (!s.gameObject.activeSelf)
            {
                Undo.RecordObject(s.gameObject, "Quest VR: Snap Turn");
                s.gameObject.SetActive(true);
            }

            snaps++;
        }

        // Os Starter Assets escolhem entre snap e smooth turn pelo ControllerInputActionManager de cada mão.
        int gerenciadores = 0;
        foreach (MonoBehaviour mb in origin.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null || mb.GetType().Name != "ControllerInputActionManager") continue;

            var so = new SerializedObject(mb);
            SerializedProperty p = so.FindProperty("m_SmoothTurnEnabled");
            if (p != null)
            {
                p.boolValue = false;
                so.ApplyModifiedProperties();
                gerenciadores++;
            }
        }

        relatorio.AppendLine($"2. Continuous Turn desativado ({continuos}); Snap Turn 45° ativo ({snaps}); Smooth Turn desligado em {gerenciadores} controle(s).");
    }

    // ------------------------------------------------------------------
    // 3. Teleporte
    // ------------------------------------------------------------------

    private static int MascaraTeleporte()
    {
        int mask = InteractionLayerMask.GetMask("Teleport");
        return mask != 0 ? mask : (1 << 31); // camada 31 = "Teleport" nos Starter Assets
    }

    private static TeleportationProvider ConfigurarTeleporte(XROrigin origin)
    {
        TeleportationProvider provider = origin.GetComponentInChildren<TeleportationProvider>(true);

        if (provider != null)
        {
            Undo.RecordObject(provider, "Quest VR: Teleportation Provider");
            provider.enabled = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(provider);

            if (!provider.gameObject.activeSelf)
            {
                Undo.RecordObject(provider.gameObject, "Quest VR: Teleportation Provider");
                provider.gameObject.SetActive(true);
            }
        }

        int raios = 0;
        foreach (XRRayInteractor ray in origin.GetComponentsInChildren<XRRayInteractor>(true))
        {
            if (!ray.gameObject.name.Contains("Teleport")) continue;

            Undo.RecordObject(ray, "Quest VR: Teleport Interactor");
            ray.enabled = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(ray);

            if (!ray.gameObject.activeSelf)
            {
                Undo.RecordObject(ray.gameObject, "Quest VR: Teleport Interactor");
                ray.gameObject.SetActive(true);
            }

            raios++;
        }

        relatorio.AppendLine(provider != null
            ? $"3. Teleportation Provider ativo; {raios} raio(s) de teleporte ativo(s)."
            : "3. ATENÇÃO: nenhum Teleportation Provider dentro do XR Origin.");

        return provider;
    }

    private static void ConfigurarChaoLobby(TeleportationProvider provider)
    {
        GameObject lobby = GameObject.Find("Lobby");
        var chaos = new List<Collider>();

        if (lobby != null)
        {
            foreach (Collider c in lobby.GetComponentsInChildren<Collider>(true))
            {
                string n = c.gameObject.name.ToLowerInvariant();
                if (n.Contains("floor") || n.Contains("chao") || n.Contains("chão")) chaos.Add(c);
            }
        }

        if (chaos.Count == 0)
        {
            GameObject f = GameObject.Find("Lobby_Floor");
            if (f != null && f.GetComponent<Collider>() != null) chaos.Add(f.GetComponent<Collider>());
        }

        foreach (Collider c in chaos)
        {
            TeleportationArea area = c.GetComponent<TeleportationArea>();
            if (area == null) area = Undo.AddComponent<TeleportationArea>(c.gameObject);

            Undo.RecordObject(area, "Quest VR: Teleportation Area");
            area.interactionLayers = MascaraTeleporte();
            area.teleportationProvider = provider;
            if (!area.colliders.Contains(c)) area.colliders.Add(c);
            EditorUtility.SetDirty(area);

            relatorio.AppendLine($"   Teleportation Area em '{c.gameObject.name}'.");
        }

        if (chaos.Count == 0)
            relatorio.AppendLine("   ATENÇÃO: chão do Lobby não encontrado (esperado 'Lobby_Floor').");
    }

    private static void ConfigurarFloorPrefab()
    {
        GameObject raiz = PrefabUtility.LoadPrefabContents(CaminhoFloorPrefab);
        try
        {
            TeleportationArea area = raiz.GetComponent<TeleportationArea>();
            if (area == null) area = raiz.AddComponent<TeleportationArea>();

            area.interactionLayers = MascaraTeleporte();
            area.teleportationProvider = null; // prefab: o provider é localizado na cena em tempo de execução

            Collider col = raiz.GetComponent<Collider>();
            if (col != null && !area.colliders.Contains(col)) area.colliders.Add(col);

            PrefabUtility.SaveAsPrefabAsset(raiz, CaminhoFloorPrefab);
            relatorio.AppendLine($"   Teleportation Area no prefab {CaminhoFloorPrefab}.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }
    }

    // ------------------------------------------------------------------
    // 4. Alavanca e Totem
    // ------------------------------------------------------------------

    private static void ConfigurarAlavancas()
    {
        AlavancaController[] alavancas = Object.FindObjectsByType<AlavancaController>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (AlavancaController a in alavancas)
        {
            GameObject cabo = a.gameObject;

            // Curso de 45° e puxada física ligada.
            Undo.RecordObject(a, "Quest VR: alavanca");
            a.anguloDaPuxada = Mathf.Sign(a.anguloDaPuxada == 0f ? 1f : a.anguloDaPuxada) * 45f;
            a.puxadaFisicaVR = true;
            EditorUtility.SetDirty(a);

            // Collider sólido e maior: fácil de agarrar com a mão (o raio também ignora Triggers).
            BoxCollider box = cabo.GetComponent<BoxCollider>();
            if (box != null)
            {
                Undo.RecordObject(box, "Quest VR: collider do Cabo");
                box.isTrigger = false;
                box.size = new Vector3(Mathf.Max(box.size.x, 0.22f), Mathf.Max(box.size.y, 0.48f), Mathf.Max(box.size.z, 0.22f));
                box.center = new Vector3(box.center.x, Mathf.Max(box.center.y, 0.2f), box.center.z);
            }

            // O clique simples sai: um collider não pode ficar em dois interactables.
            XRSimpleInteractable simples = cabo.GetComponent<XRSimpleInteractable>();
            if (simples != null) Undo.DestroyObjectImmediate(simples);

            Rigidbody rb = cabo.GetComponent<Rigidbody>();
            if (rb == null) rb = Undo.AddComponent<Rigidbody>(cabo);
            Undo.RecordObject(rb, "Quest VR: Rigidbody do Cabo");
            rb.isKinematic = true;
            rb.useGravity = false;

            XRGrabInteractable grab = cabo.GetComponent<XRGrabInteractable>();
            if (grab == null) grab = Undo.AddComponent<XRGrabInteractable>(cabo);
            Undo.RecordObject(grab, "Quest VR: Grab do Cabo");
            AlavancaController.AjustarGrab(grab);
            grab.interactionLayers = 1; // Default: a mesma camada dos Near-Far Interactors

            grab.colliders.Clear();
            foreach (Collider c in cabo.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) grab.colliders.Add(c);

            // Select Entered = agarrar, não "puxada completa": o Interagir() é chamado pelo script no fim do curso.
            RemoverChamadasQuebradas(grab.selectEntered);
            for (int i = grab.selectEntered.GetPersistentEventCount() - 1; i >= 0; i--)
                if (grab.selectEntered.GetPersistentMethodName(i) == nameof(AlavancaController.Interagir))
                    UnityEventTools.RemovePersistentListener(grab.selectEntered, i);

            EditorUtility.SetDirty(grab);

            relatorio.AppendLine($"4. Cabo '{cabo.name}': XR Grab Interactable (sem rastrear posição/rotação, sem desanexar), " +
                                 $"Rigidbody cinemático, {grab.colliders.Count} collider(s); puxada física de 45° -> Interagir().");
        }

        // Near-Far Interactor = mão: o modo "near" (agarre direto) precisa estar ligado.
        foreach (NearFarInteractor nf in Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(nf, "Quest VR: Near-Far");
            nf.enableNearCasting = true;
            nf.enableFarCasting = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(nf);
        }

        if (alavancas.Length == 0)
            relatorio.AppendLine("4. ATENÇÃO: nenhum AlavancaController na cena.");
    }

    private static void ConfigurarTotemPrefab()
    {
        GameObject raiz = PrefabUtility.LoadPrefabContents(CaminhoTotemPrefab);
        try
        {
            int ligados = 0;

            foreach (TotemDicas totem in raiz.GetComponentsInChildren<TotemDicas>(true))
            {
                GameObject alvo = totem.gameObject;
                Collider col = alvo.GetComponent<Collider>();
                if (col == null) continue; // o alvo do raio é o objeto com collider (BotaoVermelho)

                if (col.isTrigger) col.isTrigger = false;

                XRSimpleInteractable inter = alvo.GetComponent<XRSimpleInteractable>();
                if (inter == null) inter = alvo.AddComponent<XRSimpleInteractable>();

                // Alvo maior para o VR: o botão e o corpo do totem respondem ao raio.
                if (!inter.colliders.Contains(col)) inter.colliders.Add(col);
                foreach (Collider corpo in raiz.GetComponents<Collider>())
                    if (!corpo.isTrigger && !inter.colliders.Contains(corpo)) inter.colliders.Add(corpo);

                RemoverChamadasQuebradas(inter.firstSelectEntered);
                RemoverChamadasQuebradas(inter.selectEntered);
                LigarInteragir(inter.selectEntered, totem, totem.Interagir);
                ligados++;

                relatorio.AppendLine($"   Totem: XR Simple Interactable em '{alvo.name}' ({CaminhoTotemPrefab}), Select Entered -> TotemDicas.Interagir().");
            }

            if (ligados == 0)
                relatorio.AppendLine($"   ATENÇÃO: nenhum TotemDicas com Collider em {CaminhoTotemPrefab}.");

            PrefabUtility.SaveAsPrefabAsset(raiz, CaminhoTotemPrefab);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }
    }

    // Remove chamadas sem alvo, sem método ou apontando para o ASSET do script (não para o componente).
    private static int RemoverChamadasQuebradas(UnityEventBase evento)
    {
        int removidos = 0;

        for (int i = evento.GetPersistentEventCount() - 1; i >= 0; i--)
        {
            Object alvo = evento.GetPersistentTarget(i);
            string metodo = evento.GetPersistentMethodName(i);

            if (alvo == null || alvo is MonoScript || string.IsNullOrEmpty(metodo))
            {
                UnityEventTools.RemovePersistentListener(evento, i);
                removidos++;
            }
        }

        return removidos;
    }

    private static void LigarInteragir(UnityEventBase evento, Object alvo, UnityEngine.Events.UnityAction metodo)
    {
        for (int i = 0; i < evento.GetPersistentEventCount(); i++)
        {
            if (evento.GetPersistentTarget(i) == alvo && evento.GetPersistentMethodName(i) == metodo.Method.Name)
                return;
        }

        UnityEventTools.AddVoidPersistentListener(evento, metodo);
    }

    // ------------------------------------------------------------------
    // 5. Botão Sair/Abandonar Partida
    // ------------------------------------------------------------------

    private static void ConfigurarEventSystem()
    {
        EventSystem es = Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);
        if (es == null)
        {
            relatorio.AppendLine("5. ATENÇÃO: nenhum EventSystem na cena.");
            return;
        }

        // O InputSystemUIInputModule não entende os raios dos controles: a UI World Space no VR
        // precisa do XRUIInputModule (que também aceita mouse no PC).
        if (es.GetComponent<XRUIInputModule>() == null)
            Undo.AddComponent<XRUIInputModule>(es.gameObject);

        foreach (BaseInputModule m in es.GetComponents<BaseInputModule>())
        {
            if (m is XRUIInputModule) continue;
            Undo.RecordObject(m, "Quest VR: input module");
            m.enabled = false;
        }

        relatorio.AppendLine("5. EventSystem usando XRUIInputModule (outros módulos de UI desativados).");
    }

    // ------------------------------------------------------------------
    // Conforto, saída, placas e desempenho
    // ------------------------------------------------------------------

    private static void ConfigurarConforto(XROrigin origin)
    {
        foreach (MonoBehaviour mb in origin.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null || mb.GetType().Name != "ControllerInputActionManager" || mb.name != "Left Controller") continue;

            var so = new SerializedObject(mb);
            SerializedProperty p = so.FindProperty("m_SmoothMotionEnabled");
            if (p != null)
            {
                p.boolValue = true; // analógico esquerdo anda (movimento contínuo); o direito teleporta e gira
                so.ApplyModifiedProperties();
            }
        }

        CharacterController cc = origin.GetComponent<CharacterController>();
        if (cc != null)
        {
            Undo.RecordObject(cc, "Quest VR: CharacterController");
            cc.radius = RaioCharacterController;
            PrefabUtility.RecordPrefabInstancePropertyModifications(cc);
        }

        relatorio.AppendLine($"Locomoção: andar pelo analógico esquerdo (Smooth Motion ligado), teleporte e snap turn no direito; CharacterController radius = {RaioCharacterController}.");
    }

    private static void ConfigurarPortaPrefab()
    {
        GameObject raiz = PrefabUtility.LoadPrefabContents(CaminhoPortaPrefab);
        try
        {
            Transform gatilho = null;
            foreach (DoorExitTrigger d in raiz.GetComponentsInChildren<DoorExitTrigger>(true)) { gatilho = d.transform; break; }

            if (gatilho == null)
            {
                relatorio.AppendLine($"Saída: ATENÇÃO, nenhum DoorExitTrigger em {CaminhoPortaPrefab}.");
                return;
            }

            // A área inteira da porta finaliza a partida: da soleira (lado de dentro, z = -0,75) até
            // antes da parede preta do fundo (z = +0,98). Andando ou teleportando para qualquer ponto
            // da passagem com a porta aberta, a vitória dispara (nunca é preciso "atravessar" o preto).
            gatilho.localPosition = new Vector3(0f, 1f, 0.115f);
            gatilho.localScale = new Vector3(1.9f, 2f, 1.73f);

            Collider col = gatilho.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            Renderer ren = gatilho.GetComponent<Renderer>();
            if (ren != null) ren.enabled = false; // gatilho invisível

            PrefabUtility.SaveAsPrefabAsset(raiz, CaminhoPortaPrefab);
            relatorio.AppendLine($"Saída: gatilho de vitória cobrindo toda a área da porta (z de -0,75 a +0,98 m, 1,9 m de largura) em {CaminhoPortaPrefab}.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }
    }

    private static Material CriarOuAtualizarMaterial(string nome, Color cor, float metalico, float suavidade)
    {
        if (!AssetDatabase.IsValidFolder(PastaMateriais))
            AssetDatabase.CreateFolder("Assets", "Materiais");

        string caminho = $"{PastaMateriais}/{nome}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(caminho);

        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, caminho);
        }

        m.SetColor("_BaseColor", cor);
        m.SetFloat("_Metallic", metalico);
        m.SetFloat("_Smoothness", suavidade);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static void ConfigurarPlacas()
    {
        DungeonGrid grid = Object.FindAnyObjectByType<DungeonGrid>(FindObjectsInactive.Include);
        if (grid == null) return;

        Material fundo = CriarOuAtualizarMaterial("Mat_PlacaFundo", new Color(0.07f, 0.07f, 0.08f), 0.6f, 0.35f);
        Material borda = CriarOuAtualizarMaterial("Mat_PlacaMoldura", new Color(0.62f, 0.45f, 0.2f), 0.9f, 0.55f);

        Undo.RecordObject(grid, "Quest VR: placas");
        grid.materialPlacaFundo = fundo;
        grid.materialPlacaBorda = borda;
        EditorUtility.SetDirty(grid);

        relatorio.AppendLine($"Placas: {PastaMateriais}/Mat_PlacaFundo e Mat_PlacaMoldura (URP Lit) ligados ao DungeonGrid.");
    }

    private static void ConfigurarDesempenho()
    {
        int ssao = 0, blur = 0;

        foreach (string g in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets" }))
        {
            var dados = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.ScriptableRendererData>(AssetDatabase.GUIDToAssetPath(g));
            if (dados == null) continue;

            foreach (var f in dados.rendererFeatures)
            {
                if (f == null || !f.GetType().Name.Contains("ScreenSpaceAmbientOcclusion") || !f.isActive) continue;
                f.SetActive(false);
                EditorUtility.SetDirty(f);
                EditorUtility.SetDirty(dados);
                ssao++;
            }
        }

        foreach (string g in AssetDatabase.FindAssets("t:VolumeProfile", new[] { "Assets/Settings" }))
        {
            var perfil = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(AssetDatabase.GUIDToAssetPath(g));
            if (perfil == null) continue;

            foreach (var c in perfil.components)
            {
                if (!(c is UnityEngine.Rendering.Universal.MotionBlur mb)) continue;
                mb.active = false;
                mb.intensity.overrideState = true;
                mb.intensity.value = 0f;
                EditorUtility.SetDirty(mb);
                EditorUtility.SetDirty(perfil);
                blur++;
            }
        }

        relatorio.AppendLine($"Desempenho: SSAO desligado em {ssao} renderer(s); Motion Blur desligado em {blur} perfil(is).");
    }

    // ------------------------------------------------------------------
    // HUD (cronômetro, dica do totem e painel de vitória) seguindo a cabeça
    // ------------------------------------------------------------------

    private static void ConfigurarHUD(XROrigin origin, GameManager gm)
    {
        GameObject hud = GameObject.Find("HUD_Canvas");
        if (hud == null)
        {
            relatorio.AppendLine("   ATENÇÃO: HUD_Canvas não encontrado.");
            return;
        }

        Canvas canvas = hud.GetComponent<Canvas>();
        Undo.RecordObject(canvas, "Quest VR: HUD");
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = origin.Camera;
        canvas.sortingOrder = 10;

        // 1000 x 600 unidades * 0,0012 = 1,2 m x 0,72 m a 1,4 m dos olhos (~46° de largura).
        const float escala = 0.0012f;
        var rt = (RectTransform)hud.transform;
        Undo.RecordObject(rt, "Quest VR: HUD");
        rt.sizeDelta = new Vector2(1000f, 600f);
        rt.localScale = Vector3.one * escala;

        // Posição inicial no editor: à frente do spawn do lobby (em jogo o HUDSegueCamera assume).
        if (gm != null && gm.lobbySpawnPoint != null)
        {
            Vector3 frente = Quaternion.Euler(0f, gm.lobbySpawnPoint.eulerAngles.y, 0f) * Vector3.forward;
            Vector3 olhos = origin.transform.position + Vector3.up * 1.6f;
            rt.position = olhos + frente * 1.4f + Vector3.up * -0.12f;
            rt.rotation = Quaternion.LookRotation(frente, Vector3.up);
        }

        HUDSegueCamera segue = hud.GetComponent<HUDSegueCamera>();
        if (segue == null) segue = Undo.AddComponent<HUDSegueCamera>(hud);
        Undo.RecordObject(segue, "Quest VR: HUD");
        segue.distancia = 1.4f;
        segue.escalaNaDistancia = escala;

        // Textos não bloqueiam o raio dos controles (o HUD fica entre o jogador e a alavanca/teclado).
        foreach (TextMeshProUGUI t in hud.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            if (t.GetComponentInParent<Button>(true) != null) continue; // texto de botão: o botão continua clicável
            Undo.RecordObject(t, "Quest VR: HUD");
            t.raycastTarget = false;
        }

        // Dica do totem: legível no escuro do labirinto.
        foreach (TextMeshProUGUI t in hud.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            if (t.name != "TextoDicaHUD") continue;
            Undo.RecordObject(t, "Quest VR: HUD");
            t.fontSize = 40f;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.Normal;
            ((RectTransform)t.transform).sizeDelta = new Vector2(800f, 200f);
        }

        relatorio.AppendLine("   HUD_Canvas: 1,2 m x 0,72 m, seguindo a cabeça (HUDSegueCamera, 1,4 m, aproxima perto de paredes).");
    }

    private static void ConfigurarMenuSair(XROrigin origin, GameManager gm)
    {
        if (gm == null)
        {
            relatorio.AppendLine("   ATENÇÃO: GameManager não encontrado: botão Sair não criado.");
            return;
        }

        Transform mao = null;
        foreach (Transform t in origin.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Left Controller") { mao = t; break; }
        }

        if (mao == null)
        {
            relatorio.AppendLine("   ATENÇÃO: 'Left Controller' não encontrado no XR Origin: botão Sair não criado.");
            return;
        }

        Transform existente = mao.Find(NomeMenuSair);
        if (existente != null) Undo.DestroyObjectImmediate(existente.gameObject);

        // Canvas no dorso do controle esquerdo, inclinado para o rosto do jogador.
        var canvasGO = new GameObject(NomeMenuSair, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(TrackedDeviceGraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(canvasGO, "Quest VR: botão Sair");
        canvasGO.layer = LayerMask.NameToLayer("UI") >= 0 ? LayerMask.NameToLayer("UI") : 0;
        canvasGO.transform.SetParent(mao, false);

        var rtCanvas = (RectTransform)canvasGO.transform;
        rtCanvas.sizeDelta = new Vector2(240f, 80f);
        rtCanvas.localScale = Vector3.one * 0.0006f; // 14,4 cm x 4,8 cm
        rtCanvas.localPosition = new Vector3(0f, 0.06f, -0.02f);
        rtCanvas.localRotation = Quaternion.Euler(45f, 0f, 0f);

        Canvas canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = origin.Camera;
        canvasGO.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

        var botaoGO = new GameObject("BotaoSair", typeof(RectTransform), typeof(Image), typeof(Button));
        botaoGO.layer = canvasGO.layer;
        botaoGO.transform.SetParent(canvasGO.transform, false);
        var rtBotao = (RectTransform)botaoGO.transform;
        rtBotao.anchorMin = Vector2.zero;
        rtBotao.anchorMax = Vector2.one;
        rtBotao.offsetMin = Vector2.zero;
        rtBotao.offsetMax = Vector2.zero;

        Image img = botaoGO.GetComponent<Image>();
        img.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        img.type = Image.Type.Sliced;
        img.color = new Color(0.75f, 0.12f, 0.1f, 0.95f);

        Button botao = botaoGO.GetComponent<Button>();
        ColorBlock cores = botao.colors;
        cores.highlightedColor = new Color(1f, 0.75f, 0.7f);
        cores.pressedColor = new Color(0.6f, 0.6f, 0.6f);
        botao.colors = cores;
        UnityEventTools.AddVoidPersistentListener(botao.onClick, gm.RetornarLobby);

        var textoGO = new GameObject("Texto", typeof(RectTransform), typeof(TextMeshProUGUI));
        textoGO.layer = canvasGO.layer;
        textoGO.transform.SetParent(botaoGO.transform, false);
        var rtTexto = (RectTransform)textoGO.transform;
        rtTexto.anchorMin = Vector2.zero;
        rtTexto.anchorMax = Vector2.one;
        rtTexto.offsetMin = new Vector2(8f, 4f);
        rtTexto.offsetMax = new Vector2(-8f, -4f);

        TextMeshProUGUI texto = textoGO.GetComponent<TextMeshProUGUI>();
        texto.text = "SAIR DA PARTIDA";
        texto.alignment = TextAlignmentOptions.Center;
        texto.color = Color.white;
        texto.fontStyle = FontStyles.Bold;
        texto.enableAutoSizing = true;
        texto.fontSizeMin = 12f;
        texto.fontSizeMax = 40f;
        texto.raycastTarget = false;

        Undo.RecordObject(gm, "Quest VR: botão Sair");
        gm.botaoAbandonar = canvasGO;
        EditorUtility.SetDirty(gm);

        canvasGO.SetActive(false); // o GameManager mostra o botão só durante a partida

        relatorio.AppendLine("   Botão 'SAIR DA PARTIDA' no Left Controller -> GameManager.RetornarLobby() (visível só durante a partida).");
    }
}

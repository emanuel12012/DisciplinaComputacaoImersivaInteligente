using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Maquete / "Modo Deus" do lobby: mostra em miniatura um labirinto de prévia sobre a mesa.
///
/// Isolada da partida real: gera a matriz com DungeonGrid.GerarMatrizPrevia (estática, com
/// System.Random próprio) e desenha tudo dentro do próprio 'container'. Não chama o DungeonGrid da
/// partida, não teleporta o XR Origin, não mexe no cronômetro (GameManager/Telemetria) e o
/// ClearDungeon() da partida não a afeta (ele só apaga os filhos do DungeonGrid).
///
/// Leve para o Meta Quest: os blocos de cada cor são combinados em UMA malha (no máximo 5 draw
/// calls), sem Collider, sem Rigidbody e sem sombras.
/// </summary>
public class MaqueteLabirintoController : MonoBehaviour
{
    [System.Serializable]
    public struct NivelPrevia
    {
        public string nome;
        public int dimensao;
    }

    [Header("Onde desenhar")]
    [Tooltip("Objeto vazio no centro do tampo da mesa (a face de cima). Os blocos ficam dentro dele.")]
    public Transform container;

    [Tooltip("Lado máximo da maquete, em metros.")]
    public float tamanhoMaximo = 1.0f;

    [Tooltip("Altura das paredes em relação ao tamanho da célula (1 = cubos). Mais baixas deixam ver os corredores de cima.")]
    public float alturaParede = 0.6f;

    [Header("Níveis (o botão GERAR alterna em sequência)")]
    public NivelPrevia[] niveis =
    {
        new NivelPrevia { nome = "FÁCIL", dimensao = 7 },
        new NivelPrevia { nome = "MÉDIO", dimensao = 9 },
        new NivelPrevia { nome = "DIFÍCIL", dimensao = 11 },
    };

    [Header("Materiais (URP Unlit). Se vazios, são criados em tempo de execução.")]
    public Material materialParede;   // holograma ciano
    public Material materialBase;     // piso escuro
    public Material materialInicio;   // azul
    public Material materialAlavanca; // amarelo (alavanca e teclado)
    public Material materialSaida;    // verde (porta de saída)

    [Header("Texto de estado (opcional)")]
    public TextMeshPro textoStatus;

    public bool TemMiniatura => blocos.Count > 0;

    private int proximoNivel;
    private readonly List<GameObject> blocos = new List<GameObject>();
    private static Mesh malhaCubo;

    private void Start()
    {
        AtualizarStatus("Toque em GERAR MINIATURA");
    }

    // ------------------------------------------------------------------
    // Botões
    // ------------------------------------------------------------------

    private int previasGeradas;

    /// <summary>Gera a prévia do próximo nível (Fácil -> Médio -> Difícil -> Fácil...).</summary>
    public void GerarMiniatura()
    {
        if (niveis == null || niveis.Length == 0) return;

        NivelPrevia nivel = niveis[proximoNivel % niveis.Length];
        proximoNivel = (proximoNivel + 1) % niveis.Length;

        int seed = unchecked(nivel.dimensao * 7919 + (++previasGeradas) * 104729); // sem relógio
        int[,] mapa = DungeonGrid.GerarMatrizPrevia(nivel.dimensao, nivel.dimensao, seed);

        Desenhar(mapa);

        int alt = mapa.GetLength(0), larg = mapa.GetLength(1);
        AtualizarStatus($"Prévia: {nivel.nome} {larg}x{alt}");
        Debug.Log($"[Maquete] Prévia {nivel.nome} {larg}x{alt} gerada (sem afetar a partida).");
    }

    /// <summary>Apaga os blocos da maquete (só os dela).</summary>
    public void LimparMiniatura()
    {
        foreach (GameObject b in blocos)
        {
            if (b == null) continue;

            MeshFilter mf = b.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh); // malha combinada é criada por nós

            Destroy(b);
        }

        blocos.Clear();
        AtualizarStatus("Maquete vazia");
    }

    // ------------------------------------------------------------------
    // Desenho
    // ------------------------------------------------------------------

    private void Desenhar(int[,] mapa)
    {
        LimparMiniatura();

        Transform pai = container != null ? container : transform;

        int alt = mapa.GetLength(0), larg = mapa.GetLength(1);
        float s = tamanhoMaximo / Mathf.Max(larg, alt);   // lado de uma célula
        float hParede = s * alturaParede;

        DungeonGrid.CalcularSaidaPrevia(mapa, out Vector2Int fim, out Vector2Int porta, out Vector2Int lateral);

        var paredes = new List<CombineInstance>();
        var inicio = new List<CombineInstance>();
        var alavanca = new List<CombineInstance>();
        var saida = new List<CombineInstance>();
        var piso = new List<CombineInstance>();

        // Base escura sob o labirinto inteiro.
        piso.Add(Bloco(Vector3.up * 0.002f, new Vector3(larg * s, 0.004f, alt * s)));

        for (int z = 0; z < alt; z++)
        {
            for (int x = 0; x < larg; x++)
            {
                Vector3 centro = new Vector3((x - (larg - 1) * 0.5f) * s, 0f, (z - (alt - 1) * 0.5f) * s);
                Vector2Int c = new Vector2Int(x, z);

                if (c == porta)
                {
                    saida.Add(Bloco(centro + Vector3.up * (hParede * 0.6f), new Vector3(s * 0.9f, hParede * 1.2f, s * 0.9f)));
                }
                else if (c == lateral && mapa[z, x] == 1)
                {
                    alavanca.Add(Bloco(centro + Vector3.up * (hParede * 0.55f), new Vector3(s * 0.9f, hParede * 1.1f, s * 0.9f)));
                }
                else if (mapa[z, x] == 1)
                {
                    paredes.Add(Bloco(centro + Vector3.up * (hParede * 0.5f), new Vector3(s, hParede, s)));
                }
                else if (x == 1 && z == 1)
                {
                    // Mais alto que as paredes, para o início ser visto de qualquer ângulo.
                    inicio.Add(Bloco(centro + Vector3.up * (hParede * 0.65f), new Vector3(s * 0.6f, hParede * 1.3f, s * 0.6f)));
                }
                else if (c == fim)
                {
                    // Pastilha verde na célula final, para ligar visualmente a saída.
                    saida.Add(Bloco(centro + Vector3.up * (s * 0.04f), new Vector3(s * 0.7f, s * 0.08f, s * 0.7f)));
                }
            }
        }

        CriarCamada(pai, "Maquete_Base", piso, ObterMaterial(ref materialBase, new Color(0.05f, 0.06f, 0.08f)));
        CriarCamada(pai, "Maquete_Paredes", paredes, ObterMaterial(ref materialParede, new Color(0.1f, 0.85f, 1f)));
        CriarCamada(pai, "Maquete_Inicio", inicio, ObterMaterial(ref materialInicio, new Color(0.15f, 0.35f, 1f)));
        CriarCamada(pai, "Maquete_AlavancaTeclado", alavanca, ObterMaterial(ref materialAlavanca, new Color(1f, 0.85f, 0.1f)));
        CriarCamada(pai, "Maquete_Saida", saida, ObterMaterial(ref materialSaida, new Color(0.15f, 1f, 0.3f)));
    }

    private static CombineInstance Bloco(Vector3 posLocal, Vector3 escala)
    {
        return new CombineInstance
        {
            mesh = MalhaCubo(),
            transform = Matrix4x4.TRS(posLocal, Quaternion.identity, escala),
        };
    }

    private void CriarCamada(Transform pai, string nome, List<CombineInstance> partes, Material mat)
    {
        if (partes.Count == 0) return;

        var malha = new Mesh { name = nome };
        malha.CombineMeshes(partes.ToArray(), true, true);

        // Só MeshFilter + MeshRenderer: nada de Collider ou Rigidbody.
        var go = new GameObject(nome, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(pai, false);
        go.GetComponent<MeshFilter>().sharedMesh = malha;

        MeshRenderer r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        blocos.Add(go);
    }

    private static Mesh MalhaCubo()
    {
        if (malhaCubo != null) return malhaCubo;

        // Pega a malha do cubo primitivo e descarta o objeto (com o collider dele) na hora.
        GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        malhaCubo = temp.GetComponent<MeshFilter>().sharedMesh;
        DestroyImmediate(temp);
        return malhaCubo;
    }

    private static Material ObterMaterial(ref Material campo, Color cor)
    {
        if (campo != null) return campo;

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        if (sh == null) return null;

        campo = new Material(sh);
        if (campo.HasProperty("_BaseColor")) campo.SetColor("_BaseColor", cor);
        if (campo.HasProperty("_Color")) campo.SetColor("_Color", cor);
        return campo;
    }

    private void AtualizarStatus(string texto)
    {
        if (textoStatus != null) textoStatus.text = texto;
    }

    private void OnDestroy()
    {
        foreach (GameObject b in blocos)
        {
            if (b == null) continue;
            MeshFilter mf = b.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
        }
    }
}

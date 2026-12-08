using TMPro;
using UnityEngine;

[System.Serializable]
public struct MazeConfig
{
    public int largura;
    public int altura;
    public float luzAmbiente;
    public int seed;
    public string senha;
    public string[] mapa; // Array recebido da IA
}

public class DungeonGrid : MonoBehaviour
{
    [Header("Prefabs dos Blocos")]
    public GameObject wallPrefab;
    public GameObject floorPrefab;
    public GameObject ceilingPrefab;
    public GameObject startMarkerPrefab;
    public GameObject endMarkerPrefab;
    public GameObject totemPrefab; 

    [Header("Referência do Jogador")]
    public GameObject player;

    [Header("Configurações da Grade")]
    public float tileSize = 2.0f;

    [Header("Referências da UI")]
    public Transform keypadCanvasTransform;
    [Header("Teclado na parede")]
    [Tooltip("Posição do teclado na parede lateral, em metros a partir do centro da célula final (positivo = em direção à porta).")]
    public float tecladoAoLongoDaParede = 0.45f;
    [Tooltip("Ajuste fino do teclado, relativo à parede: X = ao longo da parede, Y = altura, Z = distância da parede (positivo encosta mais).")]
    public Vector3 tecladoDeslocamento = Vector3.zero;

    [Header("Alavanca da porta (opcional)")]
    [Tooltip("Objeto raiz 'Alavanca' da cena. Se vazio, o código procura um objeto ATIVO chamado Alavanca.")]
    public Transform alavancaTransform;
    [Tooltip("Altura da alavanca na parede, em metros.")]
    public float alavancaAltura = 1.0f;
    [Tooltip("Ajuste fino, relativo à parede onde a alavanca está: X = ao longo da parede, Y = altura, Z = distância da parede (positivo encosta mais).")]
    public Vector3 alavancaDeslocamento = Vector3.zero;
    [Tooltip("Posição da alavanca na parede lateral, em metros a partir do centro da célula final (negativo = em direção ao jogador, longe da porta).")]
    public float alavancaAoLongoDaParede = -0.45f;

    [Header("Totem de ajuda")]
    [Tooltip("Se marcado, o totem de dicas também aparece no Fácil (7x7). Desmarque para ele existir só no Médio e no Difícil.")]
    public bool totemNoFacil = true;
    [Tooltip("Multiplica a intensidade das luzes do totem de dicas (1 = original). Baixe se estiver forte demais.")]
    [Range(0f, 1.5f)] public float intensidadeLuzTotem = 0.35f;
    [Tooltip("Multiplica o alcance das luzes do totem de dicas (1 = original).")]
    [Range(0.2f, 1.5f)] public float alcanceLuzTotem = 0.8f;

    [Header("Placas do puzzle (texto 3D nas paredes)")]
    [Tooltip("Tamanho da fonte das placas de pista. Regra prática: tamanho / 10 = altura da letra, em metros.")]
    public float tamanhoFontePista = 1.5f;
    [Tooltip("Quebra de linha manual das pistas (caracteres por linha).")]
    public int caracteresPorLinhaPista = 22;
    public float tamanhoFonteCharada = 1.0f;
    public int caracteresPorLinhaCharada = 34;

    [Header("Placas 3D atrás dos textos")]
    [Tooltip("Material da placa (pedra/metal escuro, URP Lit). Se vazio, é criado em tempo de execução.")]
    public Material materialPlacaFundo;
    [Tooltip("Material da moldura destacada (bronze, URP Lit). Se vazio, é criado em tempo de execução.")]
    public Material materialPlacaBorda;
    [Tooltip("Margem interna (m) entre o texto e a borda da placa: X = laterais, Y = topo/base.")]
    public Vector2 margemPlaca = new Vector2(0.08f, 0.06f);
    [Tooltip("Largura da moldura visível em volta da placa (m).")]
    public float larguraMoldura = 0.025f;
    [Tooltip("Tamanho máximo da placa (m). Textos maiores têm a fonte reduzida para caber na parede.")]
    public Vector2 tamanhoMaximoPlaca = new Vector2(1.7f, 1.2f);
    [Tooltip("Distância do texto à frente da placa (evita z-fighting).")]
    public float textoAFrenteDaPlaca = 0.02f;

    public string SenhaAtual { get; private set; }
    private int[,] map;
    private System.Random rngPistas = new System.Random(0);
    private readonly System.Collections.Generic.HashSet<Vector2Int> celulasComPista = new System.Collections.Generic.HashSet<Vector2Int>();

    // Iluminação ambiente original (a do lobby). O labirinto usa exatamente a mesma (constante em todas as dificuldades).
    private float ambientIntensityPadrao = 1f;
    private bool ambientePadraoSalvo = false;

    private void Awake()
    {
        SalvarAmbientePadrao();
    }

    private void SalvarAmbientePadrao()
    {
        if (ambientePadraoSalvo) return;

        ambientIntensityPadrao = RenderSettings.ambientIntensity;
        ambientePadraoSalvo = true;
    }

    private void RestaurarAmbientePadrao()
    {
        if (!ambientePadraoSalvo) return;

        if (Mathf.Approximately(RenderSettings.ambientIntensity, ambientIntensityPadrao)) return;

        RenderSettings.ambientIntensity = ambientIntensityPadrao;
        DynamicGI.UpdateEnvironment();

        Debug.Log($"[DungeonGrid] Iluminação do lobby restaurada (ambientIntensity = {ambientIntensityPadrao:0.00}).");
    }

    public void ConstruirComConfiguracao(MazeConfig config)
    {
        SenhaAtual = config.senha;

        LimparLabirinto();

        // Tudo que é sorteado aqui depende SÓ da seed informada (nada de relógio nem do Random global,
        // que os prefabs instanciados poderiam consumir). As pistas têm gerador próprio: a posição delas
        // não muda conforme o consumo de sorteios do mapa.
        rngPistas = new System.Random(unchecked(config.seed * 31 + 7));
        celulasComPista.Clear();

        // Conforto em VR: a iluminação NÃO muda com a dificuldade (antes o ambiente caía para
        // 0,35 / 0,25 / 0,15 no Fácil / Médio / Difícil). O labirinto usa a mesma luz do lobby.
        // config.luzAmbiente continua no MazeConfig só por compatibilidade e é ignorado.
        SalvarAmbientePadrao();
        RestaurarAmbientePadrao();

        // --- A NOVA LÓGICA DE DECISÃO DA ARQUITETURA ---
        if (config.mapa != null && config.mapa.Length > 0)
        {
            Debug.Log("[DungeonGrid] Construindo labirinto usando a Matriz desenhada pela IA.");
            if (TerminalConsole.Instance != null) TerminalConsole.Instance.EscreverLog("[GERADOR] Matriz recebida do Ollama validada.");
            GerarMapaPelaIA(config.mapa);
        }
        else
        {
            Debug.LogWarning("[DungeonGrid] Matriz da IA ausente. Ativando Fallback Algorítmico (CarveMaze).");
            if (TerminalConsole.Instance != null) TerminalConsole.Instance.EscreverLog("[GERADOR] Usando Fallback Algorítmico C#.");
            map = GerarMapaFallback(config.largura, config.altura, config.seed);
        }

        GenerateDungeon();
        
        // Passamos a usar a dimensão real do mapa gerado
        InstanciarMarcadores(map.GetLength(1)); 
        GerarPistasNasParedes(config.senha);
        TeleportarJogadorParaInicio();
    }

    public void ClearDungeon()
    {
        LimparLabirinto();
        RestaurarAmbientePadrao();
    }

    public void LimparLabirinto()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Destroy(transform.GetChild(i).gameObject);
        }
    }

    // --- NOVO MÉTODO: LÊ A MATRIZ DO OLLAMA ---
    private void GerarMapaPelaIA(string[] mapaIA)
    {
        int alturaReal = mapaIA.Length;
        int larguraReal = mapaIA[0].Length;

        map = new int[alturaReal, larguraReal];

        for (int z = 0; z < alturaReal; z++)
        {
            for (int x = 0; x < larguraReal; x++)
            {
                // Verifica se a string tem tamanho suficiente (proteção contra respostas cortadas da IA)
                if (x < mapaIA[z].Length)
                {
                    char bloco = mapaIA[z][x];
                    // Se for '0', é chão. Qualquer outro caractere (incluindo erros da IA), vira parede '1'.
                    map[z, x] = (bloco == '0') ? 0 : 1; 
                }
                else
                {
                    map[z, x] = 1; 
                }
            }
        }

        // Trava de Segurança Espacial para RV:
        // Modelos de linguagem podem bloquear a origem ou o fim sem querer. 
        // Forçamos o bloco do jogador (1,1) e o bloco da porta (largura-2, altura-2) a serem caminhos ('0')
        if (alturaReal > 2 && larguraReal > 2)
        {
            map[1, 1] = 0;
            map[alturaReal - 2, larguraReal - 2] = 0;
        }
    }

    // --- MÉTODOS MATEMÁTICOS MANTIDOS COMO FALLBACK DE EMERGÊNCIA ---
    /// Mapa do fallback (1 = parede, 0 = chão), função pura: mesma seed, mesmo mapa. Também usada pelo log e pelo lote.
    public static int[,] GerarMapaFallback(int width, int height, int seed)
    {
        if (width % 2 == 0) width++;
        if (height % 2 == 0) height++;

        System.Random rng = new System.Random(seed);
        int[,] m = new int[height, width];
        for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
                m[z, x] = 1;

        CarveMaze(m, rng, 1, 1, width, height);
        AdicionarRotasAlternativas(m, rng, width, height);
        return m;
    }

    private static void CarveMaze(int[,] m, System.Random rng, int x, int z, int width, int height)
    {
        m[z, x] = 0;

        int[] directions = { 0, 1, 2, 3 };
        for (int i = 0; i < directions.Length; i++)
        {
            int rnd = rng.Next(i, directions.Length);
            int temp = directions[rnd];
            directions[rnd] = directions[i];
            directions[i] = temp;
        }

        foreach (int dir in directions)
        {
            int dx = 0, dz = 0;
            if (dir == 0) dz = -2; else if (dir == 1) dz = 2; else if (dir == 2) dx = -2; else if (dir == 3) dx = 2;

            int newX = x + dx;
            int newZ = z + dz;

            if (newX > 0 && newX < width - 1 && newZ > 0 && newZ < height - 1)
            {
                if (m[newZ, newX] == 1)
                {
                    m[z + dz / 2, x + dx / 2] = 0;
                    CarveMaze(m, rng, newX, newZ, width, height);
                }
            }
        }
    }

    private static void AdicionarRotasAlternativas(int[,] m, System.Random rng, int width, int height)
    {
        const double chanceDeAbrirBeco = 0.40;
        for (int z = 1; z < height - 1; z++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                if (m[z, x] == 0)
                {
                    int paredesAoRedor = (m[z - 1, x] == 1 ? 1 : 0) + (m[z + 1, x] == 1 ? 1 : 0) +
                                         (m[z, x - 1] == 1 ? 1 : 0) + (m[z, x + 1] == 1 ? 1 : 0);

                    if (paredesAoRedor >= 3 && rng.NextDouble() <= chanceDeAbrirBeco)
                    {
                        if (m[z - 1, x] == 1 && z > 1) { m[z - 1, x] = 0; }
                        else if (m[z, x + 1] == 1 && x < width - 2) { m[z, x + 1] = 0; }
                        else if (m[z + 1, x] == 1 && z < height - 2) { m[z + 1, x] = 0; }
                        else if (m[z, x - 1] == 1 && x > 1) { m[z, x - 1] = 0; }
                    }
                }
            }
        }
    }

    /// Converte a matriz para o formato de linhas "0/1" usado nas métricas e nos logs.
    public static string[] MapaEmLinhas(int[,] m)
    {
        if (m == null) return null;
        string[] linhas = new string[m.GetLength(0)];
        for (int z = 0; z < linhas.Length; z++)
        {
            char[] c = new char[m.GetLength(1)];
            for (int x = 0; x < c.Length; x++) c[x] = m[z, x] == 0 ? '0' : '1';
            linhas[z] = new string(c);
        }
        return linhas;
    }

    // ------------------------------------------------------------------
    // Becos sem saída (telemetria)
    // ------------------------------------------------------------------

    /// Célula da grade em que um ponto do mundo está (as peças são criadas em x*tileSize, z*tileSize do mundo).
    public Vector2Int CelulaDe(Vector3 mundo)
    {
        return new Vector2Int(Mathf.RoundToInt(mundo.x / tileSize), Mathf.RoundToInt(mundo.z / tileSize));
    }

    /// Beco = chão com uma única célula de chão vizinha. Entrada e saída não contam.
    public bool EhBecoSemSaida(Vector2Int c)
    {
        if (map == null || !IsWalkable(c.x, c.y)) return false;
        if (c.x == 1 && c.y == 1) return false;
        if (c.x == map.GetLength(1) - 2 && c.y == map.GetLength(0) - 2) return false;

        int vizinhos = (IsWalkable(c.x + 1, c.y) ? 1 : 0) + (IsWalkable(c.x - 1, c.y) ? 1 : 0) +
                       (IsWalkable(c.x, c.y + 1) ? 1 : 0) + (IsWalkable(c.x, c.y - 1) ? 1 : 0);
        return vizinhos == 1;
    }

    public bool TemPista(Vector2Int c) { return celulasComPista.Contains(c); }

    public int ContarBecosNoMapa()
    {
        if (map == null) return 0;
        int total = 0;
        for (int z = 0; z < map.GetLength(0); z++)
            for (int x = 0; x < map.GetLength(1); x++)
                if (EhBecoSemSaida(new Vector2Int(x, z))) total++;
        return total;
    }

    void GenerateDungeon()
    {
        int height = map.GetLength(0);
        int width = map.GetLength(1);

        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                Vector3 position = new Vector3(x * tileSize, 0, z * tileSize);

                if (floorPrefab != null) Instantiate(floorPrefab, position, Quaternion.identity, transform);

                if (map[z, x] == 1)
                {
                    if (wallPrefab != null) Instantiate(wallPrefab, position + Vector3.up * (tileSize / 2f), Quaternion.identity, transform);
                }
                else
                {
                    if (ceilingPrefab != null) Instantiate(ceilingPrefab, position + Vector3.up * tileSize, Quaternion.Euler(180, 0, 0), transform);
                }
            }
        }
    }

    public bool IsWalkable(int gridX, int gridZ)
    {
        int height = map.GetLength(0);
        int width = map.GetLength(1);
        if (gridX < 0 || gridX >= width || gridZ < 0 || gridZ >= height) return false;
        return map[gridZ, gridX] == 0;
    }

    private void TeleportarJogadorParaInicio()
    {
        if (player != null)
        {
            Vector3 posicaoLocal = new Vector3(1 * tileSize, 0.1f, 1 * tileSize);
            Vector3 entradaMundo = transform.TransformPoint(posicaoLocal);

            float anguloOlhar = 0f;
            if (IsWalkable(2, 1)) anguloOlhar = 90f;
            else if (IsWalkable(1, 2)) anguloOlhar = 0f;

            float yawFinal = transform.eulerAngles.y + anguloOlhar;

            // Pés sobre o piso recém-criado. No XR Origin (Floor) a cabeça fica na altura real do
            // jogador; no FPSController o comportamento é o mesmo de antes.
            Vector3 pes = GameManager.ProcurarChao(entradaMundo, player, 0f);
            GameManager.PosicionarJogador(player, pes, yawFinal, true);

            if (GameManager.Instance != null) GameManager.Instance.IniciarPartida();
        }
    }

    private void InstanciarMarcadores(int larguraMapa)
    {
        int height = map.GetLength(0);
        int width = map.GetLength(1);

        if (startMarkerPrefab != null)
        {
            Vector3 posInicio = new Vector3(1 * tileSize, 0.01f, 1 * tileSize);
            GameObject marcadorInicio = Instantiate(startMarkerPrefab, posInicio, Quaternion.identity, transform);
            marcadorInicio.transform.localScale = new Vector3(0.8f, 0.02f, 0.8f);
            Collider col = marcadorInicio.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        if (endMarkerPrefab != null)
        {
            int endX = width - 2;
            int endZ = height - 2;
            Vector3 posFim = new Vector3(endX * tileSize, 0f, endZ * tileSize);

            Vector3 posExit = posFim;
            Vector3 posFundoEscuro = posFim;
            Vector3 posTeclado = posFim;
            Quaternion rotPorta = Quaternion.identity;
            Quaternion rotTeclado = Quaternion.identity;

            if (map[endZ + 1, endX] == 1)
            {
                posExit = new Vector3(endX * tileSize, 0f, (endZ + 1) * tileSize);
                rotPorta = Quaternion.Euler(0, 0, 0);
                posFundoEscuro = posExit + new Vector3(0, tileSize * 0.8f, tileSize * 0.51f);
                posTeclado = posFim + new Vector3(-0.5f, 1.1f, tileSize * 0.495f);
                rotTeclado = Quaternion.Euler(0, 0, 0);
            }
            else if (map[endZ - 1, endX] == 1)
            {
                posExit = new Vector3(endX * tileSize, 0f, (endZ - 1) * tileSize);
                rotPorta = Quaternion.Euler(0, 180, 0);
                posFundoEscuro = posExit + new Vector3(0, tileSize * 0.8f, -tileSize * 0.51f);
                posTeclado = posFim + new Vector3(0.5f, 1.1f, -tileSize * 0.495f);
                rotTeclado = Quaternion.Euler(0, 180, 0);
            }
            else if (map[endZ, endX + 1] == 1)
            {
                posExit = new Vector3((endX + 1) * tileSize, 0f, endZ * tileSize);
                rotPorta = Quaternion.Euler(0, 90, 0);
                posFundoEscuro = posExit + new Vector3(tileSize * 0.51f, tileSize * 0.8f, 0);
                posTeclado = posFim + new Vector3(tileSize * 0.495f, 1.1f, -0.5f);
                rotTeclado = Quaternion.Euler(0, -90, 0);
            }
            else if (map[endZ, endX - 1] == 1)
            {
                posExit = new Vector3((endX - 1) * tileSize, 0f, endZ * tileSize);
                rotPorta = Quaternion.Euler(0, -90, 0);
                posFundoEscuro = posExit + new Vector3(-tileSize * 0.51f, tileSize * 0.8f, 0);
                posTeclado = posFim + new Vector3(-tileSize * 0.495f, 1.1f, 0.5f);
                rotTeclado = Quaternion.Euler(0, 90, 0);
            }

// O totem de ajuda aparece no Médio (9x9) e no Difícil (11x11); no Fácil (7x7) só se "Totem No Facil" estiver marcado.
            // Se o campo aponta para um objeto da cena (e não para um prefab do Project), o original
            // é desativado para não ficar parado em posição fixa (inclusive no Fácil).
            if (totemPrefab != null && totemPrefab.scene.IsValid())
                totemPrefab.SetActive(false);

            if (totemPrefab != null && (larguraMapa >= 9 || totemNoFacil))
            {
                // O totem vai para uma célula CAMINHÁVEL vizinha da célula final, encostado na parede
                // externa. (Antes era sempre a célula de cima, que pode ser parede no mapa da IA.)
                bool achouLugar = true;
                Vector3 posTotemLocal = Vector3.zero;

                if (IsWalkable(endX, endZ - 1))
                {
                    posTotemLocal = new Vector3(endX * tileSize + tileSize * 0.38f, 0f, (endZ - 1) * tileSize);
                }
                else if (IsWalkable(endX - 1, endZ))
                {
                    posTotemLocal = new Vector3((endX - 1) * tileSize, 0f, endZ * tileSize + tileSize * 0.38f);
                }
                else
                {
                    achouLugar = false;
                    Debug.LogWarning("[DungeonGrid] Nenhuma célula livre ao lado da saída para o totem de ajuda.");
                }

                if (achouLugar)
                {
                    GameObject totemInstanciado = Instantiate(totemPrefab, posTotemLocal, Quaternion.identity, transform);
                    totemInstanciado.name = "TotemDicas_Ativo";
                    totemInstanciado.SetActive(true);

                    // O totem traz a própria luz, forte demais num corredor estreito. Como cada clone nasce do
                    // original (que nunca é alterado), o multiplicador não se acumula entre partidas.
                    foreach (Light luzTotem in totemInstanciado.GetComponentsInChildren<Light>(true))
                    {
                        luzTotem.intensity *= intensidadeLuzTotem;
                        luzTotem.range *= alcanceLuzTotem;
                    }
                }
            }

            Vector3 posParedeCentrada = posExit + Vector3.up * (tileSize / 2f);
            foreach (Transform child in transform)
            {
                if (child.gameObject.name.Contains("Wall") && Vector3.Distance(child.position, posParedeCentrada) < 0.9f)
                {
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }
            }

            if (floorPrefab != null) Instantiate(floorPrefab, posExit, Quaternion.identity, transform);
            if (ceilingPrefab != null) Instantiate(ceilingPrefab, posExit + Vector3.up * tileSize, Quaternion.Euler(180, 0, 0), transform);

            GameObject objetoPorta = Instantiate(endMarkerPrefab, posExit, rotPorta, transform);
            if (objetoPorta != null)
            {
                objetoPorta.SetActive(true);
                GoalTrigger gt = objetoPorta.GetComponent<GoalTrigger>();
                if (gt != null) Destroy(gt);
            }

            GameObject fundoEscuro = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fundoEscuro.name = "FundoEscuroLimbo";
            fundoEscuro.transform.SetParent(transform);
            fundoEscuro.transform.position = posFundoEscuro;
            fundoEscuro.transform.rotation = rotPorta;
            fundoEscuro.transform.localScale = new Vector3(tileSize * 1.2f, tileSize * 2.5f, 0.1f);

            Renderer renFundo = fundoEscuro.GetComponent<Renderer>();
            if (renFundo != null)
            {
                // Um só material para todas as partidas (antes, dois novos por partida nunca liberados).
                if (materialFundoEscuro == null)
                    materialFundoEscuro = new Material(Shader.Find("Unlit/Color")) { name = "FundoEscuroLimbo (runtime)", color = Color.black };
                renFundo.sharedMaterial = materialFundoEscuro;
            }
            // O collider fica: é a barreira no fim da passagem da porta. Sem ele, o jogador podia
            // andar além do piso e cair no limbo. (Sem Teleportation Area, o raio de teleporte também é barrado.)

            // Parede LATERAL da célula final (de quem olha para a porta). A parede do fundo é ocupada
            // pela porta e não serve de apoio; a lateral é sólida e é onde ficam o teclado e a alavanca.
            // Prefere a direita; se ela for passagem, usa a esquerda.
            Vector3 paraPorta = posExit - posFim;
            int pdx = Mathf.Abs(paraPorta.x) > 0.01f ? (int)Mathf.Sign(paraPorta.x) : 0;
            int pdz = Mathf.Abs(paraPorta.z) > 0.01f ? (int)Mathf.Sign(paraPorta.z) : 0;

            int latX = pdz, latZ = -pdx;       // direita
            int esqX = -pdz, esqZ = pdx;       // esquerda

            if (map[endZ + latZ, endX + latX] != 1 && map[endZ + esqZ, endX + esqX] == 1)
            {
                latX = esqX;
                latZ = esqZ;
            }

            if (map[endZ + latZ, endX + latX] != 1)
                Debug.LogWarning("[DungeonGrid] Nenhuma parede lateral livre na célula final para o teclado e a alavanca.");

            Vector3 haciaParede = new Vector3(latX, 0f, latZ);                        // da célula para a parede
            Vector3 haciaPorta = new Vector3(pdx, 0f, pdz);                           // da célula para a porta
            Quaternion rotParede = Quaternion.LookRotation(haciaParede, Vector3.up);  // +Z local entra na parede
            Vector3 posNaParede = posFim + haciaParede * (tileSize * 0.495f);

            // Teclado: na parede lateral, mais perto da porta.
            posTeclado = posNaParede + haciaPorta * tecladoAoLongoDaParede;
            posTeclado.y = 1.1f;
            posTeclado += rotParede * tecladoDeslocamento;
            rotTeclado = rotParede;

            if (keypadCanvasTransform == null)
            {
                GameObject keypadObj = GameObject.Find("Keypad_Canvas");
                if (keypadObj != null) keypadCanvasTransform = keypadObj.transform;
            }

            if (keypadCanvasTransform != null)
            {
                keypadCanvasTransform.gameObject.SetActive(true);
                keypadCanvasTransform.position = posTeclado;
                keypadCanvasTransform.rotation = rotTeclado;

                keypadCanvasTransform.SendMessage("ResetarTeclado", SendMessageOptions.DontRequireReceiver);
            }

            // Alavanca (opcional): na mesma parede, mais perto do jogador.
            if (alavancaTransform == null)
            {
                GameObject alavancaObj = GameObject.Find("Alavanca");
                if (alavancaObj != null) alavancaTransform = alavancaObj.transform;
            }

            if (alavancaTransform != null)
            {
                Vector3 posAlavanca = posNaParede + haciaPorta * alavancaAoLongoDaParede;
                posAlavanca.y = alavancaAltura;
                posAlavanca += rotParede * alavancaDeslocamento;

                alavancaTransform.gameObject.SetActive(true);
                alavancaTransform.position = posAlavanca;
                alavancaTransform.rotation = rotParede;

                // O controller fica no cabo (filho), por isso a busca é nos filhos.
                AlavancaController controleAlavanca = alavancaTransform.GetComponentInChildren<AlavancaController>(true);
                if (controleAlavanca != null) controleAlavanca.Resetar();
                else Debug.LogWarning("[DungeonGrid] O objeto Alavanca não tem um AlavancaController (ele deve ficar no cabo).");
            }
        }
    }

    private void GerarPistasNasParedes(string senha)
    {
        if (string.IsNullOrEmpty(senha)) return;

        int width = map.GetLength(1);
        int height = map.GetLength(0);

        // Puzzle da partida (gerado em C#): uma pista lógica por dígito + frase de abertura.
        PuzzleSenha puzzle = GeradorSenha.Atual;
        bool usarPuzzle = puzzle != null
                          && puzzle.senha == senha
                          && puzzle.pistas != null
                          && puzzle.pistas.Length >= senha.Length;

        System.Collections.Generic.List<Vector3Int> celulasValidas = new System.Collections.Generic.List<Vector3Int>();

        for (int z = 1; z < height - 1; z++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                bool livre = map[z, x] == 0;
                bool inicio = (x == 1 && z == 1);
                bool fim = (x == width - 2 && z == height - 2);

                // Células reservadas ao totem de ajuda (ao lado da saída).
                bool celulaTotem = (x == width - 2 && z == height - 3) || (x == width - 3 && z == height - 2);

                // A placa só pode ir em célula com parede ao lado. Sem isso, ela ficava
                // flutuando no meio do corredor (comum nas salas do mapa da IA).
                bool temParede = map[z + 1, x] == 1 || map[z - 1, x] == 1 || map[z, x + 1] == 1 || map[z, x - 1] == 1;

                if (livre && !inicio && !fim && !celulaTotem && temParede)
                {
                    celulasValidas.Add(new Vector3Int(x, 0, z));
                }
            }
        }

        for (int i = 0; i < celulasValidas.Count; i++)
        {
            int rnd = rngPistas.Next(i, celulasValidas.Count);
            Vector3Int temp = celulasValidas[rnd];
            celulasValidas[rnd] = celulasValidas[i];
            celulasValidas[i] = temp;
        }

        // Placa da charada: na célula válida mais próxima do início, para o jogador ver logo.
        if (usarPuzzle && celulasValidas.Count > senha.Length)
        {
            int idx = 0;
            int melhor = int.MaxValue;

            for (int i = 0; i < celulasValidas.Count; i++)
            {
                int dist = Mathf.Abs(celulasValidas[i].x - 1) + Mathf.Abs(celulasValidas[i].z - 1);
                if (dist < melhor)
                {
                    melhor = dist;
                    idx = i;
                }
            }

            Vector3Int c = celulasValidas[idx];
            celulasValidas.RemoveAt(idx);

            string textoCharada = "CHARADA\n" + QuebrarLinhas(puzzle.charada, caracteresPorLinhaCharada);
            CriarPlaca("Placa_Charada", c.x, c.z, textoCharada, tamanhoFonteCharada, new Color(0.6f, 0.9f, 1f));
        }

        // Uma placa por dígito, com a pista lógica (ou o dígito, se não houver puzzle).
        for (int i = 0; i < senha.Length && i < celulasValidas.Count; i++)
        {
            string texto = usarPuzzle
                ? $"[PISTA {i + 1}]\n" + QuebrarLinhas(puzzle.pistas[i], caracteresPorLinhaPista)
                : $"[PISTA {i + 1}]\nDígito: {senha[i]}";

            CriarPlaca($"Pista_Digito_{i + 1}", celulasValidas[i].x, celulasValidas[i].z, texto, tamanhoFontePista, Color.yellow);
        }
    }

    // Cria um texto 3D encostado na parede da célula (x, z). A célula precisa ter parede ao lado.
    private void CriarPlaca(string nome, int x, int z, string texto, float tamanhoFonte, Color cor)
    {
        celulasComPista.Add(new Vector2Int(x, z));

        Vector3 posPista = new Vector3(x * tileSize, 1.3f, z * tileSize);
        Quaternion rotPista = Quaternion.identity;

        if (map[z + 1, x] == 1) { posPista += new Vector3(0, 0, tileSize * 0.44f); rotPista = Quaternion.Euler(0, 0, 0); }
        else if (map[z - 1, x] == 1) { posPista += new Vector3(0, 0, -tileSize * 0.44f); rotPista = Quaternion.Euler(0, 180, 0); }
        else if (map[z, x + 1] == 1) { posPista += new Vector3(tileSize * 0.44f, 0, 0); rotPista = Quaternion.Euler(0, 90, 0); }
        else if (map[z, x - 1] == 1) { posPista += new Vector3(-tileSize * 0.44f, 0, 0); rotPista = Quaternion.Euler(0, -90, 0); }

        // Raiz da placa: o texto fica nela; placa e moldura ficam atrás (+Z local aponta para a parede).
        GameObject obj = new GameObject(nome);
        obj.transform.SetParent(transform);
        obj.transform.position = posPista;
        obj.transform.rotation = rotPista;

        // Acessibilidade: a fonte já nasce no tamanho escolhido (a placa é medida pelo texto logo abaixo).
        tamanhoFonte *= ConfiguracoesAcessibilidade.FatorFonte;

        TextMeshPro text3D = obj.AddComponent<TextMeshPro>();
        ConfiguracoesAcessibilidade.TextoJaAjustado(text3D);
        text3D.text = texto;
        text3D.fontSize = tamanhoFonte;
        text3D.fontStyle = FontStyles.Bold;
        text3D.alignment = TextAlignmentOptions.Center;
        text3D.textWrappingMode = TextWrappingModes.NoWrap; // as linhas já vêm quebradas
        text3D.color = cor;

        // Contorno escuro: contraste alto em VR. Mudar o contorno faz o TMP criar uma cópia do material;
        // só a primeira placa faz isso e as demais, inclusive de outras partidas, reaproveitam a cópia.
        if (materialTextoPlaca == null)
        {
            text3D.outlineWidth = 0.18f;
            text3D.outlineColor = new Color32(0, 0, 0, 255);
            materialTextoPlaca = text3D.fontSharedMaterial;
        }
        else
        {
            text3D.fontSharedMaterial = materialTextoPlaca;
        }

        // Tamanho real do texto; se não couber na parede, a fonte diminui.
        Vector2 tam = text3D.GetPreferredValues(texto, float.PositiveInfinity, float.PositiveInfinity);
        float limiteW = Mathf.Max(0.2f, tamanhoMaximoPlaca.x - 2f * margemPlaca.x);
        float limiteH = Mathf.Max(0.2f, tamanhoMaximoPlaca.y - 2f * margemPlaca.y);
        float reduzir = Mathf.Min(1f, limiteW / Mathf.Max(0.01f, tam.x), limiteH / Mathf.Max(0.01f, tam.y));
        if (reduzir < 1f)
        {
            text3D.fontSize = tamanhoFonte * reduzir;
            tam *= reduzir;
        }
        text3D.rectTransform.sizeDelta = tam;

        float largura = tam.x + 2f * margemPlaca.x;
        float altura = tam.y + 2f * margemPlaca.y;

        const float espessuraPlaca = 0.03f;
        const float espessuraMoldura = 0.02f;

        // Placa escura: a face da frente fica 'textoAFrenteDaPlaca' atrás do texto.
        CriarPecaPlaca(obj.transform, "Placa_Fundo",
            new Vector3(0f, 0f, textoAFrenteDaPlaca + espessuraPlaca * 0.5f),
            new Vector3(largura, altura, espessuraPlaca), MaterialPlacaFundo());

        // Moldura destacada: um pouco maior e mais funda, aparece só na borda.
        CriarPecaPlaca(obj.transform, "Placa_Moldura",
            new Vector3(0f, 0f, textoAFrenteDaPlaca + espessuraPlaca + espessuraMoldura * 0.5f - 0.005f),
            new Vector3(largura + 2f * larguraMoldura, altura + 2f * larguraMoldura, espessuraMoldura), MaterialPlacaBorda());
    }

    private static void CriarPecaPlaca(Transform pai, string nome, Vector3 posLocal, Vector3 escala, Material mat)
    {
        GameObject peca = GameObject.CreatePrimitive(PrimitiveType.Cube);
        peca.name = nome;

        // Sem collider: a placa não pode barrar o teleporte nem o raio dos controles.
        Collider col = peca.GetComponent<Collider>();
        if (col != null) Destroy(col);

        peca.transform.SetParent(pai, false);
        peca.transform.localPosition = posLocal;
        peca.transform.localRotation = Quaternion.identity;
        peca.transform.localScale = escala;

        Renderer r = peca.GetComponent<Renderer>();
        if (mat != null) r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private Material materialFundoEscuro;
    private Material materialTextoPlaca;

    private void OnDestroy()
    {
        if (materialFundoEscuro != null) Destroy(materialFundoEscuro);
        if (materialTextoPlaca != null) Destroy(materialTextoPlaca);
    }

    private Material MaterialPlacaFundo()
    {
        if (materialPlacaFundo == null)
            materialPlacaFundo = CriarMaterialLit("Placa_Fundo (runtime)", new Color(0.07f, 0.07f, 0.08f), 0.6f, 0.35f);
        return materialPlacaFundo;
    }

    private Material MaterialPlacaBorda()
    {
        if (materialPlacaBorda == null)
            materialPlacaBorda = CriarMaterialLit("Placa_Moldura (runtime)", new Color(0.62f, 0.45f, 0.2f), 0.9f, 0.55f);
        return materialPlacaBorda;
    }

    private static Material CriarMaterialLit(string nome, Color cor, float metalico, float suavidade)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        if (sh == null) return null;

        Material m = new Material(sh) { name = nome };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", cor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", cor);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metalico);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", suavidade);
        return m;
    }

    // ------------------------------------------------------------------
    // PRÉVIA (maquete do lobby): funções estáticas, sem efeito colateral.
    // Não mexem no labirinto real, no 'map' da partida, no UnityEngine.Random,
    // no jogador, no GameManager nem na Telemetria.
    // ------------------------------------------------------------------

    /// <summary>
    /// Gera uma matriz (1 = parede, 0 = chão) com o mesmo algoritmo do fallback da partida
    /// (CarveMaze + rotas alternativas). Usa System.Random próprio: o estado global não muda.
    /// </summary>
    public static int[,] GerarMatrizPrevia(int largura, int altura, int seed)
    {
        if (largura % 2 == 0) largura++;
        if (altura % 2 == 0) altura++;
        largura = Mathf.Max(5, largura);
        altura = Mathf.Max(5, altura);

        var rng = new System.Random(seed);
        int[,] m = new int[altura, largura];

        for (int z = 0; z < altura; z++)
            for (int x = 0; x < largura; x++)
                m[z, x] = 1;

        // Mesmo "escavador" da partida, em versão iterativa (pilha explícita).
        var pilha = new System.Collections.Generic.Stack<Vector2Int>();
        m[1, 1] = 0;
        pilha.Push(new Vector2Int(1, 1));
        int[] dx = { 0, 0, -2, 2 };
        int[] dz = { -2, 2, 0, 0 };

        while (pilha.Count > 0)
        {
            Vector2Int c = pilha.Peek();
            var vizinhos = new System.Collections.Generic.List<int>(4);

            for (int d = 0; d < 4; d++)
            {
                int nx = c.x + dx[d], nz = c.y + dz[d];
                if (nx > 0 && nx < largura - 1 && nz > 0 && nz < altura - 1 && m[nz, nx] == 1)
                    vizinhos.Add(d);
            }

            if (vizinhos.Count == 0) { pilha.Pop(); continue; }

            int dir = vizinhos[rng.Next(vizinhos.Count)];
            m[c.y + dz[dir] / 2, c.x + dx[dir] / 2] = 0;
            m[c.y + dz[dir], c.x + dx[dir]] = 0;
            pilha.Push(new Vector2Int(c.x + dx[dir], c.y + dz[dir]));
        }

        // Rotas alternativas (mesma regra: 40% dos becos ganham uma abertura).
        for (int z = 1; z < altura - 1; z++)
        {
            for (int x = 1; x < largura - 1; x++)
            {
                if (m[z, x] != 0) continue;

                int paredes = (m[z - 1, x] == 1 ? 1 : 0) + (m[z + 1, x] == 1 ? 1 : 0) +
                              (m[z, x - 1] == 1 ? 1 : 0) + (m[z, x + 1] == 1 ? 1 : 0);

                if (paredes >= 3 && rng.NextDouble() <= 0.40)
                {
                    if (m[z - 1, x] == 1 && z > 1) m[z - 1, x] = 0;
                    else if (m[z, x + 1] == 1 && x < largura - 2) m[z, x + 1] = 0;
                    else if (m[z + 1, x] == 1 && z < altura - 2) m[z + 1, x] = 0;
                    else if (m[z, x - 1] == 1 && x > 1) m[z, x - 1] = 0;
                }
            }
        }

        m[1, 1] = 0;
        m[altura - 2, largura - 2] = 0;
        return m;
    }

    /// <summary>
    /// Mesmas regras de InstanciarMarcadores: célula da porta de saída (parede vizinha da célula
    /// final, na ordem z+1, z-1, x+1, x-1) e parede lateral onde ficam o teclado e a alavanca.
    /// </summary>
    public static void CalcularSaidaPrevia(int[,] m, out Vector2Int celulaFinal, out Vector2Int porta, out Vector2Int paredeLateral)
    {
        int altura = m.GetLength(0), largura = m.GetLength(1);
        int endX = largura - 2, endZ = altura - 2;
        celulaFinal = new Vector2Int(endX, endZ);

        porta = celulaFinal;
        if (m[endZ + 1, endX] == 1) porta = new Vector2Int(endX, endZ + 1);
        else if (m[endZ - 1, endX] == 1) porta = new Vector2Int(endX, endZ - 1);
        else if (m[endZ, endX + 1] == 1) porta = new Vector2Int(endX + 1, endZ);
        else if (m[endZ, endX - 1] == 1) porta = new Vector2Int(endX - 1, endZ);

        int pdx = porta.x - endX, pdz = porta.y - endZ;
        int latX = pdz, latZ = -pdx;   // direita de quem olha para a porta
        int esqX = -pdz, esqZ = pdx;   // esquerda

        if (m[endZ + latZ, endX + latX] != 1 && m[endZ + esqZ, endX + esqX] == 1)
        {
            latX = esqX;
            latZ = esqZ;
        }

        paredeLateral = new Vector2Int(endX + latX, endZ + latZ);
    }

    // Quebra o texto em linhas de até maxCaracteres, sem depender de API de wrapping do TMP.
    private static string QuebrarLinhas(string texto, int maxCaracteres)
    {
        if (string.IsNullOrEmpty(texto) || maxCaracteres < 8) return texto;

        string[] palavras = texto.Split(' ');
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        int linha = 0;

        foreach (string palavra in palavras)
        {
            if (linha > 0 && linha + 1 + palavra.Length > maxCaracteres)
            {
                sb.Append('\n');
                linha = 0;
            }

            if (linha > 0)
            {
                sb.Append(' ');
                linha++;
            }

            sb.Append(palavra);
            linha += palavra.Length;
        }

        return sb.ToString();
    }
}
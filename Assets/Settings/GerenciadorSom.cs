using System.Collections.Generic;
using UnityEngine;

public enum TipoSom
{
    Passo,
    AlavancaPuxar,
    AlavancaRetornar,
    AlavancaSemEnergia,
    PortaAbrir,
    BotaoTotem,
    TecladoTecla,
    SenhaCorreta,
    SenhaErrada,
    DicaTotem,
    Vitoria,
    Teleporte
}

/// <summary>
/// Central de áudio do jogo. Funciona sem nenhum arquivo de som: se um clipe não for atribuído no
/// Inspector, o código sintetiza um som provisório. Para trocar por um som real, arraste o clipe
/// no campo correspondente.
///
/// Uso a partir de qualquer script:
///   GerenciadorSom.Tocar(TipoSom.Passo);                              // som 2D
///   GerenciadorSom.TocarEm(TipoSom.PortaAbrir, transform.position);   // som 3D, vem da posição
///
/// Se não houver um GerenciadorSom na cena, ele é criado sozinho ao iniciar.
/// </summary>
public class GerenciadorSom : MonoBehaviour
{
    public static GerenciadorSom Instance { get; private set; }

    [Header("Volumes")]
    [Range(0f, 1f)] public float volumeGeral = 0.8f;
    [Range(0f, 1f)] public float volumePassos = 0.5f;
    [Range(0f, 1f)] public float volumeEfeitos = 1f;

    [Header("Clipes opcionais (vazio = som gerado pelo código)")]
    [Tooltip("Vários clipes de passo: um é sorteado a cada passo.")]
    public AudioClip[] clipesPasso;
    public AudioClip clipeAlavancaPuxar;
    public AudioClip clipeAlavancaRetornar;
    public AudioClip clipeAlavancaSemEnergia;
    public AudioClip clipePortaAbrir;
    public AudioClip clipeBotaoTotem;
    public AudioClip clipeTecladoTecla;
    public AudioClip clipeSenhaCorreta;
    public AudioClip clipeSenhaErrada;
    public AudioClip clipeDicaTotem;
    public AudioClip clipeVitoria;
    public AudioClip clipeTeleporte;

    [Header("Som 3D")]
    public float distanciaMinima = 1.5f;
    public float distanciaMaxima = 25f;

    [Tooltip("Intervalo mínimo (s) entre dois sons do mesmo tipo. Evita duplicatas, como a vitória, que dispara duas vezes por travessia.")]
    public float intervaloMinimo = 0.12f;

    private const int Taxa = 44100;
    private const int TamanhoPool = 12;

    private readonly Dictionary<TipoSom, AudioClip[]> gerados = new Dictionary<TipoSom, AudioClip[]>();
    private readonly Dictionary<TipoSom, float> ultimoTocado = new Dictionary<TipoSom, float>();
    private AudioSource[] fontes;
    private int proximaFonte;

    // ------------------------------------------------------------------
    // Ciclo de vida
    // ------------------------------------------------------------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CriarSeNecessario()
    {
        if (Instance == null)
            new GameObject("GerenciadorSom").AddComponent<GerenciadorSom>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        fontes = new AudioSource[TamanhoPool];

        for (int i = 0; i < TamanhoPool; i++)
        {
            GameObject go = new GameObject("Fonte_" + i);
            go.transform.SetParent(transform, false);

            AudioSource fonte = go.AddComponent<AudioSource>();
            fonte.playOnAwake = false;
            fonte.rolloffMode = AudioRolloffMode.Logarithmic;
            fonte.minDistance = distanciaMinima;
            fonte.maxDistance = distanciaMaxima;
            fontes[i] = fonte;
        }

        GerarSonsProcedurais();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------------
    // API pública
    // ------------------------------------------------------------------

    /// <summary>Som 2D (UI, passos).</summary>
    public static void Tocar(TipoSom tipo, float volume = 1f)
    {
        if (Instance != null) Instance.Reproduzir(tipo, null, volume);
    }

    /// <summary>Som 3D: o jogador ouve de onde ele vem.</summary>
    public static void TocarEm(TipoSom tipo, Vector3 posicao, float volume = 1f)
    {
        if (Instance != null) Instance.Reproduzir(tipo, posicao, volume);
    }

    // ------------------------------------------------------------------
    // Reprodução
    // ------------------------------------------------------------------

    private void Reproduzir(TipoSom tipo, Vector3? posicao, float volume)
    {
        float agora = Time.unscaledTime;

        if (ultimoTocado.TryGetValue(tipo, out float ultimo) && agora - ultimo < intervaloMinimo)
            return;

        ultimoTocado[tipo] = agora;

        AudioClip clip = EscolherClip(tipo);
        if (clip == null) return;

        AudioSource fonte = ProximaFonte();

        fonte.clip = clip;
        fonte.volume = Mathf.Clamp01(volume * volumeGeral * (tipo == TipoSom.Passo ? volumePassos : volumeEfeitos));
        fonte.pitch = tipo == TipoSom.Passo ? Random.Range(0.9f, 1.1f) : 1f;

        if (posicao.HasValue)
        {
            fonte.spatialBlend = 1f;
            fonte.transform.position = posicao.Value;
        }
        else
        {
            fonte.spatialBlend = 0f;
        }

        fonte.Play();
    }

    private AudioSource ProximaFonte()
    {
        // Prefere uma fonte ociosa; se todas estiverem tocando, reaproveita a mais antiga.
        for (int i = 0; i < fontes.Length; i++)
        {
            int idx = (proximaFonte + i) % fontes.Length;

            if (!fontes[idx].isPlaying)
            {
                proximaFonte = (idx + 1) % fontes.Length;
                return fontes[idx];
            }
        }

        AudioSource reaproveitada = fontes[proximaFonte];
        proximaFonte = (proximaFonte + 1) % fontes.Length;
        return reaproveitada;
    }

    private AudioClip EscolherClip(TipoSom tipo)
    {
        if (tipo == TipoSom.Passo && clipesPasso != null && clipesPasso.Length > 0)
        {
            AudioClip sorteado = clipesPasso[Random.Range(0, clipesPasso.Length)];
            if (sorteado != null) return sorteado;
        }

        AudioClip manual = ClipeManual(tipo);
        if (manual != null) return manual;

        if (gerados.TryGetValue(tipo, out AudioClip[] opcoes) && opcoes.Length > 0)
            return opcoes[Random.Range(0, opcoes.Length)];

        return null;
    }

    private AudioClip ClipeManual(TipoSom tipo)
    {
        switch (tipo)
        {
            case TipoSom.AlavancaPuxar: return clipeAlavancaPuxar;
            case TipoSom.AlavancaRetornar: return clipeAlavancaRetornar;
            case TipoSom.AlavancaSemEnergia: return clipeAlavancaSemEnergia;
            case TipoSom.PortaAbrir: return clipePortaAbrir;
            case TipoSom.BotaoTotem: return clipeBotaoTotem;
            case TipoSom.TecladoTecla: return clipeTecladoTecla;
            case TipoSom.SenhaCorreta: return clipeSenhaCorreta;
            case TipoSom.SenhaErrada: return clipeSenhaErrada;
            case TipoSom.DicaTotem: return clipeDicaTotem;
            case TipoSom.Vitoria: return clipeVitoria;
            case TipoSom.Teleporte: return clipeTeleporte;
            default: return null;
        }
    }

    // ------------------------------------------------------------------
    // Síntese dos sons provisórios
    // ------------------------------------------------------------------

    private void GerarSonsProcedurais()
    {
        gerados[TipoSom.Passo] = new[]
        {
            CriarClip("passo_1", SintetizarPasso(1), 0.6f),
            CriarClip("passo_2", SintetizarPasso(2), 0.6f),
            CriarClip("passo_3", SintetizarPasso(3), 0.6f)
        };

        gerados[TipoSom.AlavancaPuxar] = new[] { CriarClip("alavanca_puxar", SintetizarAlavancaPuxar(), 0.9f) };
        gerados[TipoSom.AlavancaRetornar] = new[] { CriarClip("alavanca_retornar", SintetizarAlavancaRetornar(), 0.7f) };
        gerados[TipoSom.AlavancaSemEnergia] = new[] { CriarClip("alavanca_sem_energia", SintetizarSemEnergia(), 0.55f) };
        gerados[TipoSom.PortaAbrir] = new[] { CriarClip("porta_abrir", SintetizarPortaAbrir(), 0.9f) };
        gerados[TipoSom.BotaoTotem] = new[] { CriarClip("botao_totem", SintetizarBotaoTotem(), 0.8f) };
        gerados[TipoSom.TecladoTecla] = new[] { CriarClip("teclado_tecla", SintetizarTecla(), 0.5f) };
        gerados[TipoSom.SenhaCorreta] = new[] { CriarClip("senha_correta", SintetizarSenhaCorreta(), 0.6f) };
        gerados[TipoSom.SenhaErrada] = new[] { CriarClip("senha_errada", SintetizarSenhaErrada(), 0.6f) };
        gerados[TipoSom.DicaTotem] = new[] { CriarClip("dica_totem", SintetizarDica(), 0.6f) };
        gerados[TipoSom.Vitoria] = new[] { CriarClip("vitoria", SintetizarVitoria(), 0.7f) };
        gerados[TipoSom.Teleporte] = new[] { CriarClip("teleporte", SintetizarTeleporte(), 0.7f) };
    }

    private static float Env(float t, float decaimento)
    {
        return Mathf.Exp(-t * decaimento);
    }

    private static float Seno(float freq, float t)
    {
        return Mathf.Sin(2f * Mathf.PI * freq * t);
    }

    private static float Ruido(System.Random rng)
    {
        return (float)(rng.NextDouble() * 2.0 - 1.0);
    }

    // Passo em piso de pedra: ruído abafado + um "baque" grave curto. Três variações.
    private static float[] SintetizarPasso(int variante)
    {
        System.Random rng = new System.Random(100 + variante);
        int n = (int)(0.16f * Taxa);
        float[] s = new float[n];

        float a = variante == 1 ? 0.12f : (variante == 2 ? 0.18f : 0.09f); // filtro passa-baixa
        float freqBaque = 60f + 12f * variante;
        float y = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;
            y += a * (Ruido(rng) - y);

            s[i] = y * 3f * Env(t, 30f) + Seno(freqBaque, t) * 0.8f * Env(t, 38f);
        }

        return s;
    }

    // Tecla do teclado numérico: clique agudo e curto.
    private static float[] SintetizarTecla()
    {
        System.Random rng = new System.Random(7);
        int n = (int)(0.06f * Taxa);
        float[] s = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;
            s[i] = Seno(1600f, t) * 0.7f * Env(t, 90f) + Ruido(rng) * 0.25f * Env(t, 250f);
        }

        return s;
    }

    // Botão do totem: "tum" grave e seco.
    private static float[] SintetizarBotaoTotem()
    {
        System.Random rng = new System.Random(11);
        int n = (int)(0.2f * Taxa);
        float[] s = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;
            s[i] = Seno(170f, t) * Env(t, 20f)
                 + Seno(340f, t) * 0.5f * Env(t, 28f)
                 + Ruido(rng) * 0.35f * Env(t, 140f);
        }

        return s;
    }

    // Alavanca puxada: batida metálica com parciais inarmônicos + um rangido curto.
    private static float[] SintetizarAlavancaPuxar()
    {
        System.Random rng = new System.Random(13);
        int n = (int)(0.55f * Taxa);
        float[] s = new float[n];

        float[] freqs = { 150f, 310f, 570f, 910f };
        float[] decaim = { 8f, 12f, 16f, 20f };
        float[] amps = { 0.8f, 0.45f, 0.3f, 0.2f };

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;

            float soma = 0f;
            for (int k = 0; k < freqs.Length; k++)
                soma += Seno(freqs[k], t) * amps[k] * Env(t, decaim[k]);

            // Rangido: seno com modulação de frequência (vibrato rápido).
            float rangido = Mathf.Sin(2f * Mathf.PI * 380f * t + 2.6f * Mathf.Sin(2f * Mathf.PI * 17f * t))
                          * 0.12f * Mathf.Clamp01(t / 0.05f) * Env(t, 5f);

            float clique = Ruido(rng) * 0.5f * Env(t, 90f);

            s[i] = soma + rangido + clique;
        }

        return s;
    }

    // Alavanca voltando: mais leve e curta.
    private static float[] SintetizarAlavancaRetornar()
    {
        System.Random rng = new System.Random(17);
        int n = (int)(0.3f * Taxa);
        float[] s = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;

            s[i] = Seno(190f, t) * 0.6f * Env(t, 14f)
                 + Seno(420f, t) * 0.35f * Env(t, 22f)
                 + Ruido(rng) * 0.35f * Env(t, 110f);
        }

        return s;
    }

    // Sem energia: zumbido grave e abafado, de "negado".
    private static float[] SintetizarSemEnergia()
    {
        int n = (int)(0.3f * Taxa);
        float[] s = new float[n];
        float y = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;

            float quadrada = Mathf.Sign(Seno(95f, t)) * 0.5f * Env(t, 8f);
            y += 0.25f * (quadrada - y);

            s[i] = y + Seno(190f, t) * 0.3f * Env(t, 10f);
        }

        return s;
    }

    // Porta de pedra: rumor grave + rangido de dobradiça + baque quando termina de abrir.
    private static float[] SintetizarPortaAbrir()
    {
        System.Random rng = new System.Random(21);
        int n = (int)(1.1f * Taxa);
        float[] s = new float[n];

        float rumor = 0f;
        float rangido = 0f;
        float fase = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;

            rumor += 0.02f * (Ruido(rng) - rumor);
            float envRumor = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.6f));

            float freq = 105f + 40f * Seno(0.9f, t) + 20f * Seno(2.7f, t);
            fase += freq / Taxa;
            fase -= Mathf.Floor(fase);

            float serra = fase * 2f - 1f;
            rangido += 0.12f * (serra - rangido);

            float envRangido = Mathf.Clamp01(t / 0.08f) * Mathf.Clamp01((0.55f - t) / 0.15f);
            float tremolo = 1f + 0.5f * Seno(7f, t);

            float tb = t - 0.55f;
            float baque = tb > 0f ? Seno(58f, tb) * Env(tb, 14f) : 0f;

            s[i] = rumor * 9f * envRumor + rangido * 0.5f * envRangido * tremolo + baque * 0.9f;
        }

        return s;
    }

    // Senha correta: duas notas subindo.
    private static float[] SintetizarSenhaCorreta()
    {
        int n = (int)(0.5f * Taxa);
        float[] s = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;
            float t2 = t - 0.15f;

            float nota1 = Seno(660f, t) * Env(t, 9f) * 0.7f;
            float nota2 = t2 > 0f ? Seno(990f, t2) * Env(t2, 7f) : 0f;

            s[i] = nota1 + nota2;
        }

        return s;
    }

    // Senha errada: tom descendo, áspero.
    private static float[] SintetizarSenhaErrada()
    {
        int n = (int)(0.4f * Taxa);
        float[] s = new float[n];

        float fase = 0f;
        float y = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;

            float freq = 240f - 110f * (t / 0.4f);
            fase += freq / Taxa;
            fase -= Mathf.Floor(fase);

            float serra = fase * 2f - 1f;
            y += 0.2f * (serra - y);

            s[i] = y * Mathf.Clamp01((0.4f - t) / 0.1f);
        }

        return s;
    }

    // Dica do totem: sino suave.
    private static float[] SintetizarDica()
    {
        int n = (int)(0.8f * Taxa);
        float[] s = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;

            s[i] = Seno(880f, t) * Env(t, 5f)
                 + Seno(1320f, t) * 0.5f * Env(t, 7f)
                 + Seno(1760f, t) * 0.25f * Env(t, 9f);
        }

        return s;
    }

    // Vitória: arpejo ascendente.
    private static float[] SintetizarVitoria()
    {
        int n = (int)(1.2f * Taxa);
        float[] s = new float[n];

        float[] notas = { 523.25f, 659.25f, 783.99f, 1046.5f };

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;
            float soma = 0f;

            for (int k = 0; k < notas.Length; k++)
            {
                float tk = t - k * 0.16f;
                if (tk <= 0f) continue;

                soma += Seno(notas[k], tk) * 0.6f * Env(tk, 4.5f)
                      + Seno(notas[k] * 2f, tk) * 0.2f * Env(tk, 7f);
            }

            s[i] = soma;
        }

        return s;
    }

    // Teleporte: "whoosh" (ruído filtrado que abre e fecha) com um tom subindo.
    private static float[] SintetizarTeleporte()
    {
        System.Random rng = new System.Random(31);
        int n = (int)(0.35f * Taxa);
        float[] s = new float[n];

        float y = 0f;
        float fase = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Taxa;
            float u = t / 0.35f;                        // 0 a 1
            float janela = Mathf.Sin(Mathf.PI * u);     // sobe e desce

            float a = 0.04f + 0.4f * janela;            // o filtro abre e fecha
            y += a * (Ruido(rng) - y);

            float freq = 250f + 700f * u;
            fase += freq / Taxa;
            fase -= Mathf.Floor(fase);

            s[i] = y * 2.5f * Mathf.Pow(Mathf.Max(janela, 0f), 0.7f) + Mathf.Sin(2f * Mathf.PI * fase) * 0.25f * janela;
        }

        return s;
    }

    // Normaliza o pico, aplica um fade curto no início e no fim (evita estalos) e cria o clipe.
    private static AudioClip CriarClip(string nome, float[] amostras, float ganho)
    {
        float pico = 0.0001f;

        for (int i = 0; i < amostras.Length; i++)
        {
            float v = Mathf.Abs(amostras[i]);
            if (v > pico) pico = v;
        }

        float escala = 0.9f * ganho / pico;
        int fade = Mathf.Min((int)(0.003f * Taxa), amostras.Length / 2);

        for (int i = 0; i < amostras.Length; i++)
        {
            float v = amostras[i] * escala;

            if (i < fade) v *= i / (float)fade;

            int resto = amostras.Length - 1 - i;
            if (resto < fade) v *= resto / (float)fade;

            amostras[i] = v;
        }

        AudioClip clip = AudioClip.Create(nome, amostras.Length, 1, Taxa, false);
        clip.SetData(amostras, 0);
        return clip;
    }
}
using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Acompanhamento suave do olhar para painéis de LEITURA (tutorial). Usa a mesma ideia do
/// HUDSegueCamera (zona morta + aproximação quando há parede), com uma diferença: a posição também é
/// suavizada e o painel fica PARADO no mundo enquanto a cabeça se mexe pouco. Assim o texto não
/// balança e os botões ficam firmes para o raio. Só volta para a frente quando o jogador gira além
/// da zona morta ou se afasta. Segue só o giro horizontal; nunca inclina para os lados.
/// </summary>
[DisallowMultipleComponent]
public class PainelSegueOlhar : MonoBehaviour
{
    [Header("Posição")]
    [Tooltip("Distância dos olhos (m). Menor que a do HUD (1,4 m), para o painel ficar à frente dele.")]
    public float distancia = 1.3f;
    public float distanciaMinima = 0.6f;
    public float alturaRelativa = -0.08f;
    public float folgaParede = 0.08f;

    [Header("Acompanhamento")]
    [Tooltip("Giro (graus) antes de o painel vir atrás. Maior que meia largura do painel, para dar para olhar as bordas.")]
    public float anguloZonaMorta = 30f;
    [Tooltip("Deslocamento da cabeça (m) antes de o painel vir atrás.")]
    public float deslocamentoZonaMorta = 0.2f;
    [Tooltip("Tempo de suavização (s). Maior = mais lento.")]
    public float tempoSuavizacao = 0.45f;
    [Tooltip("Deslocamento (m) num único quadro tratado como teleporte: o painel reposiciona na hora.")]
    public float limiteTeleporte = 0.8f;

    private Vector3 direcao, direcaoAlvo;
    private Vector3 ancora, ancoraAlvo;   // posição da cabeça "congelada"
    private Vector3 velAncora;
    private float velAngulo, velDistancia;
    private float distanciaAtual;
    private bool seguindo, iniciado;
    private Vector3 ultimaCabeca;
    private float escalaBase;
    private int mascara;
    private readonly RaycastHit[] hits = new RaycastHit[16];

    private void Awake()
    {
        escalaBase = transform.localScale.x;
        mascara = ~(1 << 2); // Ignore Raycast
        int ui = LayerMask.NameToLayer("UI");
        if (ui >= 0) mascara &= ~(1 << ui);
    }

    private void OnEnable()
    {
        iniciado = false;
    }

    private void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 cabeca = cam.transform.position;
        Vector3 frente = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);

        // Olhando quase reto para cima/baixo não há direção horizontal confiável: mantém a atual.
        bool valida = frente.sqrMagnitude > 0.02f;
        frente = valida ? frente.normalized : (iniciado ? direcao : Vector3.forward);

        bool saltou = iniciado && (cabeca - ultimaCabeca).sqrMagnitude > limiteTeleporte * limiteTeleporte;
        ultimaCabeca = cabeca;

        if (!iniciado || saltou)
        {
            direcao = direcaoAlvo = frente;
            ancora = ancoraAlvo = cabeca;
            velAncora = Vector3.zero;
            velAngulo = velDistancia = 0f;
            distanciaAtual = DistanciaLivre(cabeca, frente, cam);
            iniciado = true;
            seguindo = false;
        }

        float angulo = Vector3.Angle(direcao, frente);
        float desloc = Vector3.Distance(ancora, cabeca);

        if (angulo > anguloZonaMorta || desloc > deslocamentoZonaMorta) seguindo = true;
        else if (angulo < 1.5f && desloc < 0.02f) seguindo = false;

        if (seguindo)
        {
            direcaoAlvo = frente;
            ancoraAlvo = cabeca;
        }

        float dt = Time.unscaledDeltaTime;
        if (dt > 0f)
        {
            float falta = Vector3.SignedAngle(direcao, direcaoAlvo, Vector3.up);
            float passo = Mathf.SmoothDamp(0f, falta, ref velAngulo, tempoSuavizacao, 180f, dt);
            direcao = (Quaternion.AngleAxis(passo, Vector3.up) * direcao).normalized;
            ancora = Vector3.SmoothDamp(ancora, ancoraAlvo, ref velAncora, tempoSuavizacao, Mathf.Infinity, dt);

            // Aproximar (parede) é mais rápido que afastar.
            float livre = DistanciaLivre(ancora, direcao, cam);
            float tempo = livre < distanciaAtual ? 0.12f : tempoSuavizacao;
            distanciaAtual = Mathf.SmoothDamp(distanciaAtual, livre, ref velDistancia, tempo, Mathf.Infinity, dt);
        }

        // Mais perto = menor na mesma proporção: o tamanho aparente do texto não muda.
        float fator = distanciaAtual / Mathf.Max(0.01f, distancia);
        Vector3 pos = ancora + direcao * distanciaAtual + Vector3.up * (alturaRelativa * fator);
        transform.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - ancora, Vector3.up));
        transform.localScale = Vector3.one * (escalaBase * fator);
    }

    private float DistanciaLivre(Vector3 origem, Vector3 dir, Camera cam)
    {
        int n = Physics.SphereCastNonAlloc(origem, 0.2f, dir, hits, distancia, mascara, QueryTriggerInteraction.Ignore);

        XROrigin xr = cam.GetComponentInParent<XROrigin>();
        Transform rig = xr != null ? xr.transform : cam.transform.root;

        float livre = distancia;
        for (int i = 0; i < n; i++)
        {
            if (hits[i].distance <= 0f) continue;                    // já começa dentro
            if (hits[i].collider.transform.IsChildOf(rig)) continue; // corpo e mãos do jogador
            livre = Mathf.Min(livre, hits[i].distance - folgaParede);
        }

        return Mathf.Max(distanciaMinima, livre);
    }
}

using UnityEngine;

/// <summary>
/// HUD em VR (Canvas World Space) que acompanha a cabeça do jogador de forma suave ("lazy follow"):
/// fica parado enquanto o jogador olha ao redor e só volta para a frente quando sai da zona morta.
/// Se houver parede entre a cabeça e o HUD (corredores de 2 m), ele se aproxima e diminui na mesma
/// proporção, mantendo o mesmo tamanho aparente e sem atravessar a parede.
/// Coloque no HUD_Canvas. Usa sempre a Camera.main (a câmera do XR Origin).
/// </summary>
[DisallowMultipleComponent]
public class HUDSegueCamera : MonoBehaviour
{
    [Header("Posição")]
    [Tooltip("Distância normal do HUD à frente dos olhos, em metros.")]
    public float distancia = 1.4f;

    [Tooltip("Deslocamento vertical (m) na distância normal. Negativo = um pouco abaixo da linha dos olhos.")]
    public float alturaRelativa = -0.12f;

    [Tooltip("Distância mínima quando há parede na frente.")]
    public float distanciaMinima = 0.35f;

    [Tooltip("Folga entre o HUD e a parede.")]
    public float folgaParede = 0.06f;

    [Header("Acompanhamento")]
    [Tooltip("Ângulo (graus) que a cabeça pode girar antes de o HUD vir atrás.")]
    public float anguloZonaMorta = 22f;

    [Tooltip("Velocidade do acompanhamento (maior = mais rápido).")]
    public float velocidade = 4f;

    [Tooltip("Se a cabeça andar mais que isso (m) num quadro, foi teleporte: o HUD reposiciona na hora.")]
    public float limiteTeleporte = 0.8f;

    [Header("Escala")]
    [Tooltip("Escala do Canvas na distância normal. 0 = usa a escala atual do objeto.")]
    public float escalaNaDistancia = 0f;

    private Vector3 direcaoAtual;
    private float distanciaAtual;
    private bool movendo;
    private bool iniciado;
    private Vector3 ultimaPosCabeca;
    private int mascaraParedes;

    private void Start()
    {
        if (escalaNaDistancia <= 0f) escalaNaDistancia = transform.localScale.x;

        int ui = LayerMask.NameToLayer("UI");
        mascaraParedes = ~0;
        if (ui >= 0) mascaraParedes &= ~(1 << ui);
        mascaraParedes &= ~(1 << 2); // Ignore Raycast
    }

    private void OnEnable()
    {
        iniciado = false;
    }

    private void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        Transform cabeca = cam.transform;
        Vector3 frente = Vector3.ProjectOnPlane(cabeca.forward, Vector3.up);
        if (frente.sqrMagnitude < 0.0001f) frente = Vector3.ProjectOnPlane(cabeca.up, Vector3.up);
        frente.Normalize();

        bool teleportou = iniciado && (cabeca.position - ultimaPosCabeca).sqrMagnitude > limiteTeleporte * limiteTeleporte;
        ultimaPosCabeca = cabeca.position;

        float dt = Time.unscaledDeltaTime;

        if (!iniciado || teleportou)
        {
            direcaoAtual = frente;
            distanciaAtual = DistanciaLivre(cabeca.position, frente);
            iniciado = true;
        }
        else
        {
            float angulo = Vector3.Angle(direcaoAtual, frente);
            if (angulo > anguloZonaMorta) movendo = true;
            else if (angulo < 2f) movendo = false;

            if (movendo)
                direcaoAtual = Vector3.Slerp(direcaoAtual, frente, 1f - Mathf.Exp(-velocidade * dt)).normalized;

            float alvo = DistanciaLivre(cabeca.position, direcaoAtual);

            // Aproximar é imediato (não atravessa a parede); afastar é suave.
            distanciaAtual = alvo < distanciaAtual
                ? alvo
                : Mathf.Lerp(distanciaAtual, alvo, 1f - Mathf.Exp(-velocidade * dt));
        }

        float fator = Mathf.Clamp(distanciaAtual / Mathf.Max(0.01f, distancia), 0.05f, 1f);

        Vector3 pos = cabeca.position + direcaoAtual * distanciaAtual + Vector3.up * (alturaRelativa * fator);
        transform.position = pos;
        transform.rotation = Quaternion.LookRotation(pos - cabeca.position, Vector3.up); // UI legível de frente
        transform.localScale = Vector3.one * (escalaNaDistancia * fator);
    }

    private float DistanciaLivre(Vector3 origem, Vector3 direcao)
    {
        if (Physics.Raycast(origem, direcao, out RaycastHit hit, distancia, mascaraParedes, QueryTriggerInteraction.Ignore))
            return Mathf.Max(distanciaMinima, hit.distance - folgaParede);

        return distancia;
    }
}

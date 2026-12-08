using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Botão da mesa da maquete. Funciona pelo raio/mão do VR (XR Simple Interactable -> Select
/// Entered -> Interagir()), pelo PlayerInteractor e pelo clique do mouse no PC.
/// Só chama a MaqueteLabirintoController: não toca na partida.
/// </summary>
public class BotaoMaquete : MonoBehaviour, IInteragivel
{
    public enum Acao { GerarMiniatura, LimparMiniatura }

    public Acao acao = Acao.GerarMiniatura;
    public MaqueteLabirintoController maquete;

    [Header("Animação")]
    public float afundamento = 0.012f;
    public float duracao = 0.12f;

    private Vector3 posOriginal;
    private float ultimoToque = -10f;
    private XRSimpleInteractable interactableXR;

    private void Awake()
    {
        posOriginal = transform.localPosition;

        if (maquete == null) maquete = GetComponentInParent<MaqueteLabirintoController>();

        interactableXR = GetComponent<XRSimpleInteractable>();
        if (interactableXR == null) return;

        for (int i = 0; i < interactableXR.selectEntered.GetPersistentEventCount(); i++)
        {
            if (interactableXR.selectEntered.GetPersistentTarget(i) == this &&
                interactableXR.selectEntered.GetPersistentMethodName(i) == nameof(Interagir))
                return; // o Inspector já chama Interagir()
        }

        interactableXR.selectEntered.AddListener(AoSelecionar);
    }

    private void OnDestroy()
    {
        if (interactableXR != null) interactableXR.selectEntered.RemoveListener(AoSelecionar);
    }

    private void AoSelecionar(SelectEnterEventArgs args)
    {
        Interagir();
    }

    private void OnMouseDown()
    {
        if (PlayerInteractor.Ativo) return;
        Interagir();
    }

    public void Interagir()
    {
        // Evita disparo duplo (raio + poke no mesmo toque).
        if (Time.unscaledTime - ultimoToque < 0.3f) return;
        ultimoToque = Time.unscaledTime;

        if (maquete == null)
        {
            Debug.LogWarning("[BotaoMaquete] Sem MaqueteLabirintoController.");
            return;
        }

        GerenciadorSom.TocarEm(TipoSom.BotaoTotem, transform.position);
        StopAllCoroutines();
        StartCoroutine(Pressionar());

        if (acao == Acao.GerarMiniatura) maquete.GerarMiniatura();
        else maquete.LimparMiniatura();
    }

    private IEnumerator Pressionar()
    {
        Vector3 baixo = posOriginal - Vector3.up * afundamento;
        float t = 0f;

        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(0.01f, duracao);
            transform.localPosition = Vector3.Lerp(posOriginal, baixo, Mathf.PingPong(t * 2f, 1f));
            yield return null;
        }

        transform.localPosition = posOriginal;
    }
}

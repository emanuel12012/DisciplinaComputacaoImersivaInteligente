using System.Collections;
using UnityEngine;

public class DoorController : MonoBehaviour
{
    [Header("Referências")]
    public Transform pivoDobradica; // Objeto pai que vai girar (dobradiça)

    [Header("Configurações da Abertura")]
    public float anguloAbertura = -90f; // Ângulo de rotação (ajuste conforme o lado da parede)
    public float velocidadeAbertura = 2f;

    private bool estaAberta = false;

    /// <summary>Verdadeiro depois que a alavanca abriu a porta (o gatilho de saída só vale assim).</summary>
    public bool EstaAberta => estaAberta;
    private Quaternion rotacaoFechada;
    private Quaternion rotacaoAberta;

    void Start()
    {
        if (pivoDobradica != null)
        {
            rotacaoFechada = pivoDobradica.localRotation;
            rotacaoAberta = rotacaoFechada * Quaternion.Euler(0, anguloAbertura, 0);
        }
    }

    public void AbrirPorta()
    {
        if (!estaAberta)
        {
            estaAberta = true;
            GerenciadorSom.TocarEm(TipoSom.PortaAbrir, transform.position);
            StartCoroutine(AnimarAbertura());
        }
    }

    private IEnumerator AnimarAbertura()
    {
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime * velocidadeAbertura;
            if (pivoDobradica != null)
            {
                pivoDobradica.localRotation = Quaternion.Slerp(rotacaoFechada, rotacaoAberta, t);
            }
            yield return null;
        }
    }
}
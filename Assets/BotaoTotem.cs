using UnityEngine;
using System.Collections;

public class BotaoTotem : MonoBehaviour, IInteragivel
{
    [Header("Configuração da Dificuldade")]
    [Tooltip("Digite exatamente: facil, medio ou dificil")]
    public string dificuldade = "facil";

    [Header("Animação do Botão")]
    [Tooltip("Distância que o botão afunda no eixo Y local")]
    public float afundamento = 0.04f;
    [Tooltip("Velocidade da animação de clique")]
    public float velocidadeAnimacao = 12f;

    private Vector3 posicaoOriginal;
    private bool emAnimacao = false;

    private void Start()
    {
        // Salva a posição inicial do cilindro no topo do totem
        posicaoOriginal = transform.localPosition;
    }

    // Chamado pelo Raycast do VR / PlayerInteractor / Event Trigger
    public void Interagir()
    {
        DispararAcao();
    }

    // Chamado pelo clique do mouse no PC
    private void OnMouseDown()
    {
        // Com o PlayerInteractor ativo, ele cuida do clique (evita acionar duas vezes).
        if (PlayerInteractor.Ativo) return;

        DispararAcao();
    }

    private void DispararAcao()
    {
        if (emAnimacao) return; // Evita reativar enquanto o botão está afundando

        GerenciadorSom.TocarEm(TipoSom.BotaoTotem, transform.position);

        // 1. Inicia o movimento físico do botão
        StartCoroutine(EfeitoPressionar());

        // 2. Chama a lógica do Ollama
        OllamaMazeManager manager = FindAnyObjectByType<OllamaMazeManager>();
        if (manager != null)
        {
            manager.SolicitarNovoLabirinto(dificuldade);
        }
        else
        {
            Debug.LogError("[BotaoTotem] OllamaMazeManager não foi encontrado na cena!");
        }
    }

    private IEnumerator EfeitoPressionar()
    {
        emAnimacao = true;
        Vector3 posicaoAfundada = posicaoOriginal - new Vector3(0, afundamento, 0);

        // Desce o botão (Afunda)
        while (Vector3.Distance(transform.localPosition, posicaoAfundada) > 0.001f)
        {
            transform.localPosition = Vector3.Lerp(transform.localPosition, posicaoAfundada, Time.deltaTime * velocidadeAnimacao);
            yield return null;
        }

        yield return new WaitForSeconds(0.1f); // Pausa curta afundado

        // Sobe o botão (Retorna à posição original)
        while (Vector3.Distance(transform.localPosition, posicaoOriginal) > 0.001f)
        {
            transform.localPosition = Vector3.Lerp(transform.localPosition, posicaoOriginal, Time.deltaTime * velocidadeAnimacao);
            yield return null;
        }

        transform.localPosition = posicaoOriginal;
        emAnimacao = false;
    }
}
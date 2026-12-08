using UnityEngine;

public class SaidaLabirinto : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        // Chão, paredes, folha da porta e outros triggers também entram neste collider (ele tem um
        // Rigidbody cinemático). Só o jogador interessa: o resto é ignorado sem registrar nada.
        if (other.isTrigger || !EhOJogador(other)) return;

        // Este gatilho fica na porta decorativa, que invade um canto do lobby: sem partida em andamento,
        // ele encerrava a telemetria da partida que ainda estava sendo gerada.
        if (GameManager.Instance != null && !GameManager.Instance.PartidaRodando) return;

        Debug.Log($"[Saida] O jogador cruzou a saída do labirinto! ({other.name})");

        // Não há trava aqui de propósito: o TelemetriaManager já ignora chamadas
        // repetidas (partidaEmAndamento), e uma trava local nunca era resetada,
        // o que impedia o relatório de aparecer a partir da segunda partida.
        if (TelemetriaManager.Instance != null)
        {
            TelemetriaManager.Instance.FinalizarPartidaEEmitirRelatorio();
        }
        else
        {
            Debug.LogError("[Saida] TelemetriaManager.Instance é NULO na cena!");
        }
    }

    private bool EhOJogador(Collider col)
    {
        if (col.CompareTag("Player")) return true;
        if (col.GetComponent<CharacterController>() != null) return true;
        if (col.GetComponentInParent<CharacterController>() != null) return true;

        string nome = col.name.ToLower();
        if (nome.Contains("fps") || nome.Contains("player")) return true;

        return false;
    }

    private void Start()
    {
        Debug.Log($"[Saida] Script ativo em '{name}'");
    }

    // Mantido só por compatibilidade, caso algum script ainda chame. Não faz mais nada.
    public void ResetarGatilho() { }
}
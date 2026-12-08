using UnityEngine;
using Unity.XR.CoreUtils;

/// <summary>
/// Gatilho de vitória da PortaMedieval. Cobre TODA a área da porta: da soleira (lado de dentro do
/// labirinto) até antes da parede preta do fundo. Andando ou teleportando para qualquer ponto da
/// passagem, a vitória dispara, sem ser preciso atravessar o preto (e sem risco de queda no limbo).
/// Como começa antes da porta, só vale com a porta ABERTA (pela alavanca).
/// </summary>
public class DoorExitTrigger : MonoBehaviour
{
    private DoorController porta;
    private bool disparado;

    private void Awake()
    {
        porta = GetComponentInParent<DoorController>();
    }

    private void OnEnable()
    {
        disparado = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        Conferir(other);
    }

    // Se o jogador já estava parado na soleira quando a porta abriu, o Enter não se repete.
    private void OnTriggerStay(Collider other)
    {
        Conferir(other);
    }

    private void Conferir(Collider other)
    {
        if (disparado) return;
        if (porta != null && !porta.EstaAberta) return;
        if (!EhOJogador(other)) return;

        // Só vale com partida em andamento (a porta decorativa da cena invade um canto do lobby).
        if (GameManager.Instance != null && !GameManager.Instance.PartidaRodando) return;

        disparado = true;

        Debug.Log($"[DoorExit] Jogador chegou à soleira da porta de saída ({other.name}).");

        // 1) Telemetria PRIMEIRO: para o cronometro e dispara o relatorio da IA
        //    antes de a Vitoria() mexer na cena. Chamadas repetidas sao ignoradas
        //    pelo proprio TelemetriaManager (partidaEmAndamento).
        if (TelemetriaManager.Instance != null)
        {
            TelemetriaManager.Instance.FinalizarPartidaEEmitirRelatorio();
        }
        else
        {
            Debug.LogWarning("[DoorExit] TelemetriaManager.Instance e nulo na cena.");
        }

        // 2) Vitória: o GameManager bloqueia a locomoção na hora.
        if (GameManager.Instance != null)
        {
            GameManager.Instance.Vitoria();
        }
    }

    private static bool EhOJogador(Collider other)
    {
        if (other.CompareTag("Player")) return true;
        if (other.GetComponent<FPSController>() != null) return true;
        if (other.GetComponentInParent<XROrigin>() != null) return true;
        return false;
    }
}

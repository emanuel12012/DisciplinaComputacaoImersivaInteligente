using UnityEngine;
using TMPro;

public class KeypadController : MonoBehaviour
{
    [Header("Visor do Teclado")]
    public TextMeshProUGUI visorText;

    [Header("Referências")]
    public DungeonGrid dungeonGrid;

    private string inputAtual = "";
    private bool bloqueado = false;
    private bool exibindoErro = false; // enquanto "ERRO" está no visor, nenhuma tecla é aceita

    void Start()
    {
        if (dungeonGrid == null)
        {
            dungeonGrid = FindAnyObjectByType<DungeonGrid>();
        }

        AtualizarVisor();
    }

    // Chamado pelos botões de números (0 a 9)
    public void PressionarNumero(string numero)
    {
        if (bloqueado || exibindoErro || string.IsNullOrEmpty(numero))
            return;

        if (inputAtual.Length + numero.Length <= 6)
        {
            inputAtual += numero;
            GerenciadorSom.TocarEm(TipoSom.TecladoTecla, transform.position);
            if (TelemetriaManager.Instance != null) TelemetriaManager.Instance.RegistrarInteracao();
            AtualizarVisor();
        }
    }

    // Chamado pelo botão C ou Apagar
    public void Apagar()
    {
        if (bloqueado || exibindoErro)
            return;

        if (inputAtual.Length > 0)
        {
            inputAtual = inputAtual.Substring(0, inputAtual.Length - 1);
            GerenciadorSom.TocarEm(TipoSom.TecladoTecla, transform.position);
            if (TelemetriaManager.Instance != null) TelemetriaManager.Instance.RegistrarInteracao();
            AtualizarVisor();
        }
    }

    // Chamado pelo botão INTRO / ENTER
    public void Confirmar()
    {
        if (bloqueado || exibindoErro)
            return;

        if (TelemetriaManager.Instance != null) TelemetriaManager.Instance.RegistrarInteracao();

        // Enter sem nada digitado não é uma tentativa: não conta erro.
        if (string.IsNullOrEmpty(inputAtual))
            return;
        
        string senhaCorreta = dungeonGrid != null
            ? dungeonGrid.SenhaAtual
            : "";

        if (!string.IsNullOrEmpty(senhaCorreta) &&
            inputAtual == senhaCorreta)
        {
            bloqueado = true;
            GerenciadorSom.TocarEm(TipoSom.SenhaCorreta, transform.position);

            // Se houver uma alavanca ativa na cena, a senha só a ENERGIZA: a porta abre quando
            // o jogador puxar a alavanca. Sem alavanca, mantém o comportamento original
            // (a senha abre a porta direto), então o jogo nunca fica sem saída.
            AlavancaController alavanca = FindAnyObjectByType<AlavancaController>();

            if (alavanca != null)
            {
                if (visorText != null)
                {
                    visorText.text = "<color=green>OK</color>";
                }

                alavanca.Energizar();

                if (TerminalConsole.Instance != null)
                {
                    TerminalConsole.Instance.EscreverLog(
                        "[ENIGMA] Senha correta! Alavanca energizada: puxe-a para abrir a porta."
                    );
                }
            }
            else
            {
                if (visorText != null)
                {
                    visorText.text = "<color=green>OPEN</color>";
                }

                AbrirTodasAsPortas();

                if (TerminalConsole.Instance != null)
                {
                    TerminalConsole.Instance.EscreverLog(
                        "[ENIGMA] Senha correta! Porta destravada."
                    );
                }
            }
        }
        else
        {
            exibindoErro = true;

            if (visorText != null)
            {
                visorText.text = "<color=red>ERRO</color>";
            }

            GerenciadorSom.TocarEm(TipoSom.SenhaErrada, transform.position);

            // Registra a tentativa incorreta no TelemetriaManager
            if (TelemetriaManager.Instance != null)
            {
                TelemetriaManager.Instance.RegistrarErroSenha();
            }

            if (TerminalConsole.Instance != null)
            {
                TerminalConsole.Instance.EscreverLog(
                    $"[ENIGMA] Tentativa incorreta de senha: '{inputAtual}'"
                );
            }

            CancelInvoke(nameof(ResetarAposErro));
            Invoke(nameof(ResetarAposErro), 1.2f);
        }
    }

    private void AbrirTodasAsPortas()
    {
        // Busca todas as portas ativas na cena.
        DoorController[] todasAsPortas =
            FindObjectsByType<DoorController>(
                FindObjectsInactive.Exclude
            );

        foreach (DoorController porta in todasAsPortas)
        {
            if (porta != null)
            {
                porta.AbrirPorta();
            }
        }
    }

    private void ResetarAposErro()
    {
        exibindoErro = false;

        if (bloqueado)
            return;

        inputAtual = "";
        AtualizarVisor();
    }

    public void ResetarTeclado()
    {
        CancelInvoke(nameof(ResetarAposErro));

        inputAtual = "";
        bloqueado = false;
        exibindoErro = false;

        if (visorText != null)
        {
            visorText.text = "----";
        }
    }

    private void AtualizarVisor()
    {
        if (visorText != null)
        {
            visorText.text = string.IsNullOrEmpty(inputAtual)
                ? "____"
                : inputAtual;
        }
    }
}
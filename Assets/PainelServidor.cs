using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Painel SERVIDOR IA do lobby: edita IP, porta e modelo do Ollama dentro do VR, testa e grava.
/// Montado por Ferramentas > Servidor IA > Criar painel.
/// </summary>
public class PainelServidor : MonoBehaviour
{
    public GameObject grupoFechado, grupoAberto;
    public Button botaoAbrir, botaoVoltar, botaoTestar, botaoSalvar;
    public Button campoIP, campoPorta;
    public TextMeshProUGUI textoIP, textoPorta, textoModelo, textoStatus;
    public Button modeloAnterior, modeloProximo;
    public Button[] recentes;
    [Tooltip("Ordem: 0 a 9, ponto, apagar, limpar.")]
    public Button[] teclas;

    private static readonly Color CorAcao = new Color(0.16f, 0.36f, 0.62f);
    private static readonly Color CorTecla = new Color(0.2f, 0.22f, 0.26f);
    private static readonly Color CorSalvar = new Color(0.1f, 0.45f, 0.2f);
    private static readonly Color CorOk = new Color(0.55f, 1f, 0.55f);
    private static readonly Color CorErro = new Color(1f, 0.6f, 0.5f);

    private string ip = "", porta = "", modelo = "";
    private bool editandoPorta, testando;
    private List<string> modelos = new List<string>();
    private OllamaMazeManager gerente;

    private void Awake()
    {
        Ligar(botaoAbrir, Abrir, CorAcao);
        Ligar(botaoVoltar, Fechar, CorAcao);
        Ligar(botaoTestar, Testar, CorAcao);
        Ligar(botaoSalvar, Salvar, CorSalvar);
        Ligar(campoIP, () => { editandoPorta = false; Atualizar(); }, CorTecla);
        Ligar(campoPorta, () => { editandoPorta = true; Atualizar(); }, CorTecla);
        Ligar(modeloAnterior, () => TrocarModelo(-1), CorAcao);
        Ligar(modeloProximo, () => TrocarModelo(1), CorAcao);

        for (int i = 0; i < teclas.Length; i++)
        {
            int n = i;
            Ligar(teclas[i], () => Tecla(n), CorTecla);
        }
        for (int i = 0; i < recentes.Length; i++)
        {
            int n = i;
            Ligar(recentes[i], () => UsarRecente(n), CorTecla);
        }
        Fechar();
    }

    private void OnDisable()
    {
        testando = false;   // a corrotina do teste morre com o objeto
    }

    private void Abrir()
    {
        gerente = FindAnyObjectByType<OllamaMazeManager>();
        string h;
        int p;
        if (gerente != null && ConfiguracaoServidor.Separar(gerente.ollamaUrl, out h, out p))
        {
            ip = h;
            porta = p.ToString();
        }
        modelo = gerente != null ? gerente.modelName : "";
        modelos.Clear();
        editandoPorta = false;
        grupoFechado.SetActive(false);
        grupoAberto.SetActive(true);
        Status("Digite o IP do notebook e toque em TESTAR.", Color.white);
        Atualizar();
    }

    private void Fechar()
    {
        grupoAberto.SetActive(false);
        grupoFechado.SetActive(true);
    }

    private void Tecla(int n)
    {
        string v = editandoPorta ? porta : ip;
        if (n == 12) v = "";
        else if (n == 11) v = v.Length > 0 ? v.Substring(0, v.Length - 1) : v;
        else if (n == 10) { if (!editandoPorta && v.Length < 15) v += "."; }
        else if (v.Length < (editandoPorta ? 5 : 15)) v += n;

        if (editandoPorta) porta = v; else ip = v;
        modelos.Clear();   // outro endereço: a lista anterior não vale
        Atualizar();
    }

    private void UsarRecente(int i)
    {
        List<string> r = ConfiguracaoServidor.Recentes();
        string h;
        int p;
        if (i >= r.Count || !ConfiguracaoServidor.Separar("http://" + r[i], out h, out p)) return;
        ip = h;
        porta = p.ToString();
        modelos.Clear();
        Atualizar();
    }

    private void TrocarModelo(int passo)
    {
        if (modelos.Count == 0) { Status("Toque em TESTAR para buscar os modelos.", CorErro); return; }
        int i = modelos.IndexOf(modelo);
        modelo = modelos[i < 0 ? 0 : (i + passo + modelos.Count) % modelos.Count];
        Status("Toque em SALVAR para usar este modelo.", Color.white);
        Atualizar();
    }

    private bool Ler(out int p)
    {
        p = 0;
        if (!ConfiguracaoServidor.HostValido(ip)) { Status("IP inválido. Exemplo: 192.168.0.10", CorErro); return false; }
        if (!int.TryParse(porta, out p) || !ConfiguracaoServidor.PortaValida(p)) { Status("Porta inválida. O padrão é 11434.", CorErro); return false; }
        return true;
    }

    private void Testar()
    {
        IniciarTeste("");
    }

    private void IniciarTeste(string prefixo)
    {
        int p;
        if (testando || !Ler(out p)) return;
        testando = true;
        string alvo = ip + ":" + porta;
        Status(prefixo + "Testando " + alvo + "...", Color.white);
        StartCoroutine(TesteConexaoOllama.Completo(ip, p, r =>
        {
            testando = false;
            if (alvo != ip + ":" + porta) { Status("O endereço mudou: teste de novo.", CorErro); return; }
            modelos = r.modelos;
            bool falta = modelos.Count > 0 && !modelos.Contains(modelo);
            Status(prefixo + r.mensagem + (falta ? " O modelo " + modelo + " não está neste servidor: escolha outro." : ""),
                   r.ok && !falta && modelos.Count > 0 ? CorOk : CorErro);
            Atualizar();
        }));
    }

    private void Salvar()
    {
        int p;
        if (!Ler(out p)) return;
        if (modelo.Length == 0) { Status("Escolha um modelo.", CorErro); return; }
        if (modelos.Count > 0 && !modelos.Contains(modelo)) { Status("O modelo " + modelo + " não está neste servidor: escolha outro.", CorErro); return; }
        if (gerente == null) { Status("OllamaMazeManager não encontrado.", CorErro); return; }
        if (gerente.Gerando) { Status("Aguarde a geração do labirinto terminar.", CorErro); return; }

        ConfiguracaoServidor.Gravar(ip, p, modelo);
        gerente.RecarregarServidor();
        Atualizar();
        Status("Salvo.", CorOk);
        IniciarTeste("Salvo. ");
    }

    private void Atualizar()
    {
        textoIP.text = "IP: " + ip + (editandoPorta ? "" : "_");
        textoPorta.text = "Porta: " + porta + (editandoPorta ? "_" : "");
        textoModelo.text = modelo;
        Pintar(campoIP, editandoPorta ? CorTecla : CorAcao);
        Pintar(campoPorta, editandoPorta ? CorAcao : CorTecla);

        List<string> r = ConfiguracaoServidor.Recentes();
        for (int i = 0; i < recentes.Length; i++)
        {
            recentes[i].gameObject.SetActive(i < r.Count);
            if (i < r.Count) recentes[i].GetComponentInChildren<TextMeshProUGUI>(true).text = r[i];
        }
    }

    private void Status(string s, Color cor)
    {
        textoStatus.text = s;
        textoStatus.color = cor;
    }

    private static void Ligar(Button b, UnityEngine.Events.UnityAction acao, Color cor)
    {
        b.onClick.AddListener(acao);
        b.onClick.AddListener(() => GerenciadorSom.TocarEm(TipoSom.TecladoTecla, b.transform.position));
        Pintar(b, cor);
    }

    private static void Pintar(Button b, Color fundo)
    {
        ColorBlock c = b.colors;
        c.normalColor = fundo;
        c.selectedColor = fundo;
        c.highlightedColor = Color.Lerp(fundo, Color.white, 0.35f);
        c.pressedColor = Color.Lerp(fundo, Color.black, 0.3f);
        c.colorMultiplier = 1f;
        b.colors = c;
    }
}

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>
/// Puzzle da senha do cofre. A senha e as pistas lógicas nascem em C# (sempre corretas e resolvíveis).
/// A IA só escreve a frase de abertura (a "charada" narrativa), que nunca contém números.
/// </summary>
[Serializable]
public class PuzzleSenha
{
    public string senha;           // ex.: "3697"
    public string[] pistas;        // uma frase lógica por dígito, ex.: "O 2º dígito é o 1º mais 3."
    public string tema;            // só dá sabor à narrativa
    public string charada;         // frase de abertura mostrada ao jogador (IA ou texto local)
    public bool narrativaPelaIA;

    /// <summary>Charada + todas as pistas, para exibir de uma vez (terminal, keypad, etc.).</summary>
    public string TextoCompleto()
    {
        return charada + "\n" + string.Join("\n", pistas);
    }
}

public static class GeradorSenha
{
    /// <summary>Puzzle da partida atual. Lido por DungeonGrid, Keypad, TotemDicas, terminal...</summary>
    public static PuzzleSenha Atual { get; private set; }

    public static void Definir(PuzzleSenha puzzle) { Atual = puzzle; }
    public static void Limpar() { Atual = null; }

    private static readonly string[] Temas =
    {
        "uma biblioteca esquecida",
        "um relógio quebrado",
        "um laboratório abandonado",
        "uma masmorra antiga",
        "um observatório em ruínas",
        "uma sala de testes sem janelas"
    };

    // Texto local usado quando a IA está fora do ar, demora ou responde algo inaceitável.
    private static readonly string[] AberturasLocais =
    {
        "O cofre exige um código de quatro dígitos e não aceita palpites: só raciocínio.",
        "Quatro dígitos separam você da saída, e cada pista abaixo é verdadeira.",
        "Este mecanismo só se abre para quem souber seguir a lógica das pistas.",
        "O código existe, é de quatro dígitos e está escondido em pistas honestas.",
        "A porta pede quatro dígitos. A sorte não ajuda; a atenção, sim.",
        "Cada pista a seguir diz a verdade. Junte todas e o cofre cede."
    };

    // ------------------------------------------------------------------
    // Geração do puzzle (100% em C#)
    // ------------------------------------------------------------------

    public static PuzzleSenha Gerar(string dificuldade, int seed)
    {
        System.Random rng = new System.Random(unchecked(seed * 31 + 17));
        int nivel = NivelDe(dificuldade);

        int[] d = new int[4];
        string[] pistas = new string[4];

        for (int tentativa = 0; tentativa < 20; tentativa++)
        {
            GerarCadeia(rng, nivel, d, pistas);

            // Evita senhas como "5555", que dispensam o raciocínio.
            bool todosIguais = d[0] == d[1] && d[1] == d[2] && d[2] == d[3];
            if (!todosIguais) break;
        }

        PuzzleSenha p = new PuzzleSenha();
        p.senha = d[0].ToString() + d[1] + d[2] + d[3];
        p.pistas = pistas;
        p.tema = Temas[rng.Next(Temas.Length)];
        p.charada = AberturasLocais[rng.Next(AberturasLocais.Length)];
        p.narrativaPelaIA = false;
        return p;
    }

    private static int NivelDe(string dificuldade)
    {
        string n = string.IsNullOrWhiteSpace(dificuldade) ? "facil" : dificuldade.Trim().ToLowerInvariant();

        if (n == "dificil") return 2;
        if (n == "medio" || n == "normal") return 1;
        return 0;
    }

    private struct Relacao
    {
        public int valor;
        public string texto;
        public Relacao(int v, string t) { valor = v; texto = t; }
    }

    // Cada dígito é definido por uma relação com os anteriores. Como depende só de dígitos já
    // conhecidos, a resposta é sempre única. A complexidade cresce com a dificuldade:
    //   fácil   (0): "mais" e "menos" com passos de 1 a 3
    //   médio   (1): passos de 1 a 5 e "o dobro de"
    //   difícil (2): tudo isso + complemento para 10, somas e diferenças com dígitos não adjacentes
    private static void GerarCadeia(System.Random rng, int nivel, int[] d, string[] pistas)
    {
        d[0] = rng.Next(1, 10);
        pistas[0] = $"O 1º dígito é {d[0]}.";

        for (int i = 1; i < 4; i++)
        {
            int atual = i + 1;   // posição (1 a 4) do dígito que está sendo definido
            int ant = i;         // posição do dígito anterior
            int prev = d[i - 1];

            List<Relacao> c = new List<Relacao>();

            // Sempre existe pelo menos uma opção: (prev + 1 <= 9) ou (prev - 1 >= 0).
            int kMax = nivel == 0 ? 3 : 5;
            for (int k = 1; k <= kMax; k++)
            {
                if (prev + k <= 9) c.Add(new Relacao(prev + k, $"O {atual}º dígito é o {ant}º mais {k}."));
                if (prev - k >= 0) c.Add(new Relacao(prev - k, $"O {atual}º dígito é o {ant}º menos {k}."));
            }

            if (nivel >= 1 && prev >= 1 && prev * 2 <= 9)
                c.Add(new Relacao(prev * 2, $"O {atual}º dígito é o dobro do {ant}º."));

            if (nivel >= 2)
            {
                if (prev >= 1)
                    c.Add(new Relacao(10 - prev, $"O {atual}º dígito é quanto falta ao {ant}º para chegar a 10."));

                // Relações com dígitos não adjacentes (o difícil exige juntar pistas distantes).
                for (int j = 0; j < i - 1; j++)
                {
                    int pos = j + 1;

                    if (d[j] + prev <= 9)
                        c.Add(new Relacao(d[j] + prev, $"O {atual}º dígito é a soma do {pos}º com o {ant}º."));

                    c.Add(new Relacao(Math.Abs(d[j] - prev), $"O {atual}º dígito é a diferença entre o {pos}º e o {ant}º."));
                }
            }

            Relacao escolhida = c[rng.Next(c.Count)];
            d[i] = escolhida.valor;
            pistas[i] = escolhida.texto;
        }
    }

    // ------------------------------------------------------------------
    // Narrativa da IA (opcional): só a frase de abertura, sem números
    // ------------------------------------------------------------------

    public static string MontarPromptNarrativa(PuzzleSenha p)
    {
        return
            "Você é o computador central de um teste psicológico em um labirinto. " +
            "Escreva UMA única frase curta em português do Brasil, misteriosa e levemente sarcástica, " +
            "apresentando um cofre trancado por um código. " +
            "Não use números nem algarismos, não revele nenhum código, sem título e sem aspas.\n\n" +
            "Exemplo:\n" +
            "Tema: uma biblioteca esquecida\n" +
            "Frase: Este cofre guarda o silêncio de uma biblioteca esquecida e só cede a quem souber ler o que as paredes sussurram.\n\n" +
            "Agora é a sua vez:\n" +
            $"Tema: {p.tema}\n" +
            "Frase:";
    }

    /// <summary>
    /// Tenta usar o texto da IA. Retorna false (e mantém o texto local) se vier nulo, longo demais,
    /// com algarismos, com números por extenso ou com caracteres fora do alfabeto latino.
    /// </summary>
    public static bool TentarAceitarNarrativa(PuzzleSenha p, string bruto)
    {
        string t = LimparNarrativa(bruto);

        if (!NarrativaValida(t)) return false;

        p.charada = t;
        p.narrativaPelaIA = true;
        return true;
    }

    private static string LimparNarrativa(string bruto)
    {
        if (string.IsNullOrWhiteSpace(bruto)) return null;

        string t = bruto.Trim();

        // O modelo às vezes repete o "Frase:" do exemplo.
        if (t.StartsWith("Frase:", StringComparison.OrdinalIgnoreCase)) t = t.Substring(6).Trim();

        t = t.Trim('"', '\'', '\u201C', '\u201D');

        // Só a primeira linha: o modelo pode continuar "conversando".
        int quebra = t.IndexOf('\n');
        if (quebra > 0) t = t.Substring(0, quebra).Trim();

        if (t.Length == 0) return null;

        // Se foi cortado no meio de uma frase, descarta o pedaço incompleto.
        char ultimo = t[t.Length - 1];
        if (ultimo != '.' && ultimo != '!' && ultimo != '?' && ultimo != '\u2026')
        {
            int corte = t.LastIndexOfAny(new[] { '.', '!', '?', '\u2026' });
            if (corte > 20) t = t.Substring(0, corte + 1);
        }

        return t;
    }

    private static bool NarrativaValida(string t)
    {
        if (string.IsNullOrWhiteSpace(t)) return false;
        if (t.Length < 20 || t.Length > 240) return false;

        // A narrativa nunca pode carregar números: nenhum dígito...
        if (Regex.IsMatch(t, @"\d")) return false;

        // ...nem número por extenso. "um", "uma" e "quatro" ficam liberados (são comuns e inofensivos).
        if (Regex.IsMatch(t, @"\b(zero|dois|duas|tr[eê]s|cinco|seis|sete|oito|nove|dez)\b", RegexOptions.IgnoreCase))
            return false;

        if (t.IndexOf('<') >= 0 || t.IndexOf('>') >= 0 || t.IndexOf('*') >= 0 || t.IndexOf('#') >= 0)
            return false;

        // Rejeita ideogramas e outros alfabetos que modelos pequenos às vezes vazam.
        foreach (char c in t)
        {
            bool latim = c <= '\u024F';
            bool pontuacao = c >= '\u2010' && c <= '\u2026';
            if (!latim && !pontuacao) return false;
        }

        return true;
    }
}
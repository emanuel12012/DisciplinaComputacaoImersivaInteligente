using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Endereço, porta e modelo do Ollama, gravados no aparelho (PlayerPrefs "ollama_*").
/// Sem nada gravado valem os valores do OllamaMazeManager na cena.
/// </summary>
public static class ConfiguracaoServidor
{
    private const string ChaveHost = "ollama_host";
    private const string ChavePorta = "ollama_porta";
    private const string ChaveModelo = "ollama_modelo";
    private const string ChaveRecentes = "ollama_recentes";   // "host:porta|host:porta"
    public const int MaxRecentes = 3;

    public static string Base(string host, int porta) { return "http://" + host + ":" + porta; }

    public static string UrlGerar(string host, int porta) { return Base(host, porta) + "/api/generate"; }

    /// Configuração gravada; false se não há nenhuma válida.
    public static bool Ler(out string host, out int porta, out string modelo)
    {
        host = PlayerPrefs.GetString(ChaveHost, "");
        porta = PlayerPrefs.GetInt(ChavePorta, 11434);
        modelo = PlayerPrefs.GetString(ChaveModelo, "");
        return HostValido(host) && PortaValida(porta) && modelo.Length > 0;
    }

    public static void Gravar(string host, int porta, string modelo)
    {
        PlayerPrefs.SetString(ChaveHost, host);
        PlayerPrefs.SetInt(ChavePorta, porta);
        PlayerPrefs.SetString(ChaveModelo, modelo);

        List<string> r = Recentes();
        string atual = host + ":" + porta;
        r.Remove(atual);
        r.Insert(0, atual);
        if (r.Count > MaxRecentes) r.RemoveRange(MaxRecentes, r.Count - MaxRecentes);
        PlayerPrefs.SetString(ChaveRecentes, string.Join("|", r.ToArray()));
        PlayerPrefs.Save();
    }

    public static List<string> Recentes()
    {
        List<string> lista = new List<string>();
        foreach (string s in PlayerPrefs.GetString(ChaveRecentes, "").Split('|'))
        {
            string h;
            int p;
            if (Separar("http://" + s, out h, out p)) lista.Add(s);
        }
        return lista;
    }

    /// "http://host:porta/..." -> host e porta.
    public static bool Separar(string url, out string host, out int porta)
    {
        Match m = Regex.Match(url ?? "", @"^http://([^/:|\s]+):(\d{1,5})(/|$)");
        host = m.Success ? m.Groups[1].Value : "";
        porta = m.Success ? int.Parse(m.Groups[2].Value) : 0;
        return m.Success && HostValido(host) && PortaValida(porta);
    }

    public static bool PortaValida(int p) { return p >= 1 && p <= 65535; }

    /// IPv4 completo (0 a 255 em cada parte) ou nome de máquina.
    public static bool HostValido(string h)
    {
        if (string.IsNullOrEmpty(h)) return false;

        if (Regex.IsMatch(h, @"^[\d.]+$"))
        {
            string[] p = h.Split('.');
            if (p.Length != 4) return false;
            foreach (string s in p)
            {
                int v;
                if (s.Length > 3 || !int.TryParse(s, out v) || v > 255) return false;
            }
            return true;
        }

        return Regex.IsMatch(h, @"^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$");
    }
}

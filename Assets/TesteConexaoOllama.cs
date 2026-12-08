using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Diagnóstico do servidor: GET / ("Ollama is running") e GET /api/tags (modelos instalados).
/// Não gera texto nem carrega modelo.
/// </summary>
public static class TesteConexaoOllama
{
    public const int TimeoutSegundos = 5;

    public class Resultado
    {
        public bool ok;
        public string mensagem = "";
        public List<string> modelos = new List<string>();
    }

    [Serializable]
    private class RespostaTags { public Modelo[] models; }

    [Serializable]
    private class Modelo { public string name; }

    /// Só a disponibilidade, usada antes de cada geração.
    public static IEnumerator Verificar(string baseUrl, Action<Resultado> fim)
    {
        Resultado r = new Resultado();
        using (UnityWebRequest www = UnityWebRequest.Get(baseUrl + "/"))
        {
            www.timeout = TimeoutSegundos;
            yield return www.SendWebRequest();

            if (www.result != UnityWebRequest.Result.Success) r.mensagem = Explicar(www, baseUrl);
            else if (!www.downloadHandler.text.Contains("Ollama is running")) r.mensagem = "Há um servidor nesse endereço, mas não é o Ollama.";
            else { r.ok = true; r.mensagem = "Ollama conectado."; }
        }
        fim(r);
    }

    public static IEnumerator Completo(string host, int porta, Action<Resultado> fim)
    {
        Resultado r = null;
        string baseUrl = ConfiguracaoServidor.Base(host, porta);
        yield return Verificar(baseUrl, x => r = x);

        if (r.ok)
        {
            using (UnityWebRequest www = UnityWebRequest.Get(baseUrl + "/api/tags"))
            {
                www.timeout = TimeoutSegundos;
                yield return www.SendWebRequest();

                if (www.result != UnityWebRequest.Result.Success) r.mensagem = "Conectado, mas a lista de modelos falhou: " + Explicar(www, baseUrl);
                else
                {
                    try
                    {
                        RespostaTags t = JsonUtility.FromJson<RespostaTags>(www.downloadHandler.text);
                        if (t != null && t.models != null)
                            foreach (Modelo m in t.models) if (!string.IsNullOrEmpty(m.name)) r.modelos.Add(m.name);
                        r.mensagem = r.modelos.Count > 0
                            ? "Ollama conectado: " + r.modelos.Count + " modelo(s)."
                            : "Ollama conectado, mas sem modelos instalados.";
                    }
                    catch (Exception) { r.mensagem = "Conectado, mas a lista de modelos veio ilegível."; }
                }
            }
        }
        fim(r);
    }

    private static string Explicar(UnityWebRequest www, string baseUrl)
    {
        if (www.result == UnityWebRequest.Result.ProtocolError)
            return "O servidor respondeu com erro HTTP " + www.responseCode + ".";

        string e = (www.error ?? "").ToLowerInvariant();
        if (e.Contains("insecure") || e.Contains("cleartext")) return "O aparelho bloqueou HTTP sem criptografia.";
        if (Application.internetReachability == NetworkReachability.NotReachable && !baseUrl.Contains("127.0.0.1"))
            return "Sem rede: ligue o Wi-Fi.";
        if (e.Contains("timeout") || e.Contains("timed out")) return "Sem resposta: confira o IP, a rede Wi-Fi e o Firewall.";
        if (e.Contains("resolve")) return "Endereço não encontrado na rede.";
        if (e.Contains("connect")) return "Não conectou: confira o IP, a porta e se o Ollama está aberto.";
        return "Falha de rede: " + www.error;
    }
}

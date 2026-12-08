using System;

// 1. Dados que o seu gerador 3D vai usar
//[Serializable]
//public class MazeConfig
//{
//    public int largura;          // Ex: 10 a 25
//    public int altura;           // Ex: 10 a 25
//    public float luzAmbiente;    // Ex: 0.1 a 1.0
 //   public int seed;             // Número inteiro para aleatoriedade
//}

// 2. Dados enviados na requisição para o Ollama
[Serializable]
public class OllamaRequest
{
    public string model;
    public string prompt;
    public string system;
    public bool stream = false;
    public string format = "json";
}

// 3. Estrutura da resposta vinda do Ollama
[Serializable]
public class OllamaResponse
{
    public string response;
}
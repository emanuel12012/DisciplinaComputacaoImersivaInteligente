# Geração Procedural de Labirintos com Modelos de Linguagem Locais para um Escape Room em RV

Projeto Unity (Escape Room em Realidade Virtual para o Meta Quest 3S) em que um modelo de linguagem local, executado pelo Ollama, propõe a topologia do labirinto. O código em C# executa, valida e completa a proposta e aciona um algoritmo de *fallback* quando necessário. Este repositório acompanha o artigo de mesmo título (Emanuel C. A. Floriano, PPGCAP/UDESC).

## Requisitos
- Unity 6000.5.10f1
- Ollama 0.40.21, com os modelos `qwen2.5:1.5b` (padrão do jogo) e `qwen2.5:3b` (usado apenas nos lotes)
- Meta Quest 3S (para executar o jogo em RV)

## Estrutura
- `Assets/`: cena, *scripts* C# e recursos do jogo. Principais *scripts*: `OllamaMazeManager.cs` (requisição ao Ollama, **prompts** dos três níveis, filtro e *fallback*), `DungeonGrid.cs` (construção do labirinto), `GeradorSenha.cs`, `TelemetriaManager.cs`, `AuditoriaTextual.cs`, `GameManager.cs`.
- `Assets/Editor/ExperimentoLote.cs`: executa os lotes de geração (LLM x aleatório por posições x aleatório por letras). No Editor: menu **Ferramentas > Experimento > Executar lote LLM x Aleatório...**
- `ResultadosTestes/Experimentos/lote_oficial_30seeds1/`: lote oficial com o `qwen2.5:1.5b` (30 *seeds* por nível).
- `ResultadosTestes/Experimentos/lote_oficial_qwen25_3b/`: lote oficial com o `qwen2.5:3b`.
- `ResultadosTestes/Experimentos/piloto_A` a `piloto_D`: execuções piloto.
- `ResultadosTestes/Labirintos_2026-11-22/`: bateria de validação de 22/11/2026 com o `qwen2.5:1.5b` (ver o `LEIA-ME.md` da pasta).
- `1. Video Scape Room/ScapeRoom_VR.mp4`: vídeo do jogo.

## Arquivos de cada lote
| Arquivo | Conteúdo |
|---|---|
| `protocolo.json` | modelo, temperatura, `num_ctx`, tentativas, *seeds* e ambiente |
| `geracoes.csv` | uma linha por geração |
| `tentativas.csv` | uma linha por tentativa (motivo de rejeição, cobertura) |
| `pareado.csv` | comparações pareadas por *seed* (teste exato de McNemar) |
| `resumo.csv` | aprovação em T1 e final, intervalos de Wilson, tempo médio e demais indicadores por nível e condição |
| `registros.jsonl` | registros brutos |

## Como reproduzir os lotes
1. Instale o Ollama e baixe os modelos: `ollama pull qwen2.5:1.5b` e `ollama pull qwen2.5:3b`.
2. Abra o projeto na Unity 6000.5.10f1.
3. Execute o menu de lote indicado acima, com o modelo desejado e as *seeds* do protocolo (`10007 + 7907·i`, com `i = 0..29`).

## Licença
[definir licença]

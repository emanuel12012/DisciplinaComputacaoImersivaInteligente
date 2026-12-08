# Validação estatística da geração de labirintos — 22/11/2026

Modelo `qwen2.5:1.5b` (Q4_K_M, 1,08 GB, só CPU), `num_ctx` 1024, timeout 120 s, temperatura dos túneis 0,9,
`num_predict` 220 (Médio) / 300 (Difícil), keep_alive 15m, `tentativasIA` 2. Cena `Assets/Scenes/SampleScene.unity`.
Carga a frio do modelo (aquecimento): 45,1 s; ele **não** estava carregado antes dos testes.

## Arquivos
- `geracoes.csv`: uma linha por geração (86 gerações).
- `geracoes.jsonl`: detalhes (tentativas, respostas brutas, correções enviadas, registros, mapa final).
- `resumo_estatistico.txt` / `resumo_*.json`: estatísticas por grupo (`analisar.py`).
- `backup_linha_base/`: scripts antes desta etapa (prompts, critérios e parâmetros da linha de base estão neles).
- `OllamaMazeManager_final.cs`: versão adotada.

Grupos: `base_*` = implementação anterior; `v1_medio` = túneis de 5–7 letras (rejeitado, revertido);
`v1_dificil` = 10 túneis de 6–8 letras (adotado); `final_facil` = regressão com o código final.
As seeds de `v1_*` são as mesmas de `base_*` (comparação pareada).

Ferramenta: `Assets/Editor/BateriaLabirintos.cs` (só Editor). Chama `OllamaMazeManager.SolicitarNovoLabirinto`
(fluxo real), escuta os registros e mede o mapa que o DungeonGrid construiu.
Métricas de grafo: salas em coordenadas ímpares; bifurcação = grau ≥ 3; beco = grau 1 sem contar entrada/saída;
caminho mínimo por BFS; caminhos alternativos = ligações − (salas acessíveis − 1).

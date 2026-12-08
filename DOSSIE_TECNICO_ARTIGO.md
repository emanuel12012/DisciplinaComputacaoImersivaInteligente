# DOSSIÊ TÉCNICO — Escape Room VR com geração procedural híbrida (LLM + C#)

Auditoria somente leitura em 24/11/2026. Fonte: cópia de trabalho (último commit `338a640`, **com alterações não commitadas** em scripts, cena, prefabs e configurações). Para citar o artefato de forma reprodutível, é preciso commitar essas alterações e citar o novo hash.

Convenções: **[calc]** = calculado para este dossiê a partir dos arquivos brutos; **[não registrado]** = não há dado no repositório. Valores de componentes são os **serializados na `SampleScene`**, que prevalecem sobre os padrões do código; campos ainda não serializados (ex.: `seedBase`) usam o padrão do código.

## 0. Pontos que exigem atenção antes de citar

1. **Há duas campanhas experimentais**, que não podem ser somadas: a *bateria* de 22/11 (linha de base × v1) e o *lote pareado* de 23/11 (LLM × aleatório).
2. **No lote, o LLM não supera o aleatório.** No Difícil, o aleatório foi aprovado mais vezes na 1ª tentativa (p = 0,03516 e p = 0,00052). Após até 2 tentativas, também foi mais aceito no Médio por posições (p = 0,00049) e no Difícil (p = 0,00391 e p = 0,02246); no Médio por letras, p = 0,05737 (seção 5.4). Isso restringe o que se pode afirmar sobre a contribuição do LLM.
3. **Linha de base × v1:** o ganho da v1 no Difícil (fallback 60% → 45%) **não é estatisticamente significativo** com n = 20 (seção 5.2). A v1 do Médio foi testada e revertida.
4. **O Fácil tem n = 3** por grupo na bateria (não 20), e "0% de aprovação" no `resumo_estatistico.txt` é artefato de rótulo (origem `IA_matriz`): os 3 mapas vieram da IA.
5. **Penalidade de dica:** 60 s em todos os níveis vale na cópia de trabalho. No código do commit `338a640` o padrão era 30 s (Fácil) e 120 s (demais). Verifique a versão usada em cada coleta.
6. **`num_ctx` efetivo = 1024** (cena e protocolo do lote); 2048 é só o padrão do código.
7. **Endpoint `127.0.0.1`:** num APK no Quest aponta para o próprio headset. Sem redirecionamento (ex.: `adb reverse`) ou outro servidor, o jogo usa o fallback.
8. **Hardware:** o lote registrou um i5-8500; a bateria não registrou a máquina (seção 5.6).
9. **Vinheta de conforto:** nenhuma encontrada na cena nem nos prefabs do Starter Assets. Não a cite.
10. O `resumo_estatistico.txt` imprime "(pedido 3–6)" em todos os grupos por defeito do `analisar.py`. Pedidos reais: Difícil base 14 túneis de 4–7; Difícil v1 10 de 6–8; Médio base 8 de 3–6; Médio v1 5–7 letras (`LEIA-ME.md`).
11. **Os nomes de pastas pedidos não existem:** não há `Assets/Scripts/`.

## 1. Stack tecnológico, ambiente e build

### 1.1 Versões

| Item | Valor |
|---|---|
| Unity | 6000.5.10f1 (revisão 3bd4f66ad299) |
| URP | 17.5.0 |
| OpenXR Plugin | 1.17.1 |
| XR Interaction Toolkit | 3.5.1 (samples Starter Assets e XR Device Simulator) |
| XR Management / XR Hands | 4.6.1 / 1.8.1 |
| XR Core Utils (dependência) | 2.6.0 |
| Input System | 1.20.0 |
| uGUI | 2.5.0 |
| AI Navigation / AI Inference | 2.0.14 / 2.6.1 (declarados no manifest) |
| Ferramenta de desenvolvimento | `com.coplaydev.unity-mcp` (git, sem versão fixada no manifest) |

O manifest declara ainda Timeline 1.8.13, Visual Scripting 1.9.12, Test Framework 1.7.0, Collab Proxy 2.13.6, Multiplayer Center 1.0.1, IDE Rider 3.0.38, IDE Visual Studio 2.0.26 e `com.unity.pipeline` 0.8.0-exp.1, além dos módulos internos.

### 1.2 Build Android / Meta Quest

| Configuração | Valor |
|---|---|
| Plataforma ativa | Android (lida no Editor em 22/11/2026; não relida nesta auditoria) |
| Scripting backend | IL2CPP (`Android: 1`) |
| Arquitetura | ARM64 (`AndroidTargetArchitectures: 2`) |
| minSdk / targetSdk | 29 / 0 (automático) |
| API gráfica | Vulkan (`15000000`), automático desligado |
| Espaço de cor | Linear (`m_ActiveColorSpace: 1`) |
| Renderização multithread móvel | ligada |
| Entrada | Input System novo (`activeInputHandler: 1`) |
| HTTP sem TLS | `insecureHttpOption: 2` (sempre permitido) |
| Pacote / versão | `com.UnityTechnologies.com.unity.template.urpblank` (ainda o do template) / 0.1.0, código 1 |
| Produto / empresa | My project (2) / Emanuel |
| Cena no build | `Assets/Scenes/SampleScene.unity` (única) |

XR no Android: OpenXRLoader, `InitManagerOnStart = 1`, `m_renderMode = 1` (Single Pass Instanced/Multiview), `latencyOptimization = 1`, `depthSubmissionMode = 0`, `foveatedRenderingApi = 1`, `optimizeBufferDiscards = 1`. Habilitados: Meta Quest Support, Foveated Rendering e Oculus Touch Controller Profile. Desabilitados: perfis Touch Plus e Touch Pro, rastreamento de mãos, SpaceWarp e resolução dinâmica automática. Dispositivos-alvo marcados: Quest, Quest 2, Quest Pro, Quest 3 e Quest 3S. Em Standalone a lista de loaders está vazia (sem XR no PC).

`Mobile_RPAsset` (nível "Mobile", padrão no Android): escala de renderização 0,8; MSAA 1; HDR desligado; texturas de profundidade e opaca desligadas; sombra principal 1024, distância 50, 1 cascata; sombras suaves e de luzes adicionais desligadas; até 4 luzes adicionais por objeto; SRP Batcher ligado; `m_RenderingMode: 0` (Forward). `DesempenhoQuest` aplica foveação fixa no nível 0,33. `ConfigurarQuestVR` desliga SSAO e Motion Blur. Nenhuma medição de FPS ou térmica foi encontrada.

### 1.3 Estrutura e scripts

Raiz de `Assets/` (a maioria dos scripts), `Assets/Acessibilidade`, `Assets/Tutorial`, `Assets/Settings`, `Assets/Editor`, `Assets/Scenes`, `Assets/XR`, `Assets/Samples`. Resultados em `ResultadosTestes/`.

| Script | Responsabilidade |
|---|---|
| OllamaMazeManager | Comunicação com o Ollama, prompts, execução e avaliação das propostas, retentativa, fallback, condição aleatória pareada e aquecimento |
| DungeonGrid | Constrói o labirinto 3D; fallback matemático; porta, totem, teclado, alavanca, placas e detecção de becos |
| GeradorSenha (`PuzzleSenha`) | Senha de 4 dígitos e pistas em C#; prompt e validação da frase narrativa |
| ExperimentoGeracao (`MetricasMapa`, `RegistroTentativa`, `RegistroGeracao`, `LogGeracao`) | Métricas estruturais e log completo das gerações |
| AuditoriaTextual | Confere por regra os números dos comentários gerados |
| GameManager | Ciclo da partida, cronômetro, penalidade, vitória, retorno ao lobby e posicionamento do jogador |
| TelemetriaManager | Métricas da partida e relatório pós-jogo |
| TelemetriaExportador | Grava CSV e JSONL por partida |
| TotemDicas | Dicas progressivas da senha com penalidade |
| VisorTempoPulso | Cronômetro diegético no controle esquerdo |
| TutorialLobby / PainelSegueOlhar | Tutorial de 6 páginas / acompanhamento suave do olhar |
| HUDSegueCamera | HUD World Space que segue a cabeça |
| KeypadController / AlavancaController / DoorController | Teclado da senha / alavanca com puxada física / abertura da porta |
| DoorExitTrigger / SaidaLabirinto / GoalTrigger | Vitória na soleira / encerra a telemetria na saída / gatilho antigo (removido da porta em execução) |
| BotaoTotem | Escolha de dificuldade |
| BotaoMaquete / MaqueteLabirintoController | Botões e prévia em miniatura no lobby, isolada da partida |
| PlayerInteractor / FPSController / EntradaCompat | Modo PC: ponteiro, movimento e leitura de entrada |
| ConfiguracoesAcessibilidade / PainelAcessibilidade / LegendasAcessibilidade | Fonte, contraste, volumes e posição / painel / legendas |
| GerenciadorSom (`Assets/Settings`) | Áudio 2D e 3D; sintetiza som se não houver clipe |
| TerminalConsole | Terminal de mensagens e relatório |
| DesempenhoQuest | Foveação fixa |
| DebugVRCursor | Depuração: tecla C alterna o cursor (usa a classe `Input` antiga, incompatível com `activeInputHandler: 1` se estiver ativo na cena) |
| MonoBehavior.cs | Classes de dados antigas do Ollama |
| Readme / ReadmeEditor | Arquivos do template Unity |
| Editor/BateriaLabirintos | Bateria automatizada em Play Mode |
| Editor/ExperimentoLote | Lote LLM × aleatório fora do Play Mode |
| Editor/ConfigurarQuestVR | Configuração da cena e dos prefabs para VR |
| Editor/CriarTutorialLobby, CriarMaqueteLobby, CriarPainelAcessibilidade | Montagem de objetos do lobby |
| Editor/ModoTesteXR | Liga/desliga o XR Device Simulator |

## 2. Geração procedural híbrida

### 2.1 Divisão de responsabilidades

| Decisão | LLM | C# |
|---|---|---|
| Topologia (Médio/Difícil) | Lista de túneis em letras F/E/D | Executa as letras, ancora túneis, limita laços, completa a conexão |
| Topologia (Fácil) | Preenche a matriz 7×7 trocando `?` por 0/1 | União-busca, limite de laços, completa a conexão |
| Dimensão, entrada, saída e perfis | — | Fixos em C# |
| Validação e aprovação | — | Sim |
| Senha e pistas | — | `GeradorSenha` |
| Frase narrativa da charada | Uma frase, sem números | Valida; tem texto local alternativo |
| Comentário pós-jogo | Redige a frase | Escolhe o fato, valida, tem modelo local |
| Placas, totem, teclado, alavanca e porta | — | `DungeonGrid` |

### 2.2 Comunicação com o modelo

| Parâmetro | Valor efetivo |
|---|---|
| Modelo | `qwen2.5:1.5b` (Q4_K_M, 1,08 GB, segundo o `LEIA-ME.md`) |
| Endpoint | `http://127.0.0.1:11434/api/generate` |
| `stream` / `format` (mapa) | false / "json" |
| `keep_alive` | 15m |
| `num_ctx` | 1024 |
| Temperatura | Fácil 0,8; Médio e Difícil 0,9 (`max(0,8; 0,9)`); charada 0,9; relatório 0,7 |
| `num_predict` | Fácil 500; Médio 220; Difícil 300; charada 60; relatório 150 |
| Timeout do mapa e do relatório | 120 s por requisição |
| Timeout da charada | 20 s |
| Timeout do aquecimento | 240 s (`tempoLimiteWarmUp`) |
| Tentativas de mapa | 2 |
| Seed do pedido de mapa | `seed + tentativa × 7919` |
| Seed da charada / do relatório | `seed` / `seed + 500009` |

`WarmUpModel()` envia um pedido sem prompt (carrega o modelo, não gera tokens) no `Start()`, com trava `aquecendo`; a falha só gera aviso. A seed da partida vem de `seedBase` (2026) e de um contador persistente em PlayerPrefs, sem relógio, na faixa de 1000 a 999998; `seedFixa > 0` fixa a seed.

**Prompt de túneis (variáveis entre chaves):**

```
Você projeta um labirinto escavando {quantidade} túneis curtos. Cada túnel é uma palavra de {letrasMin} a {letrasMax} letras: F = seguir em frente, E = virar à esquerda, D = virar à direita. Cada túnel deve ser diferente dos outros, ter pelo menos uma letra F e alternar trechos retos e curvas para os dois lados. {orientacao}
Labirinto {n}x{n}, código de variação {seed}-{tentativa}.
[só na 2ª tentativa] ATENÇÃO, sua resposta anterior foi rejeitada: {correcao}
Responda só com JSON, por exemplo: {"tuneis":["{ex1}","{ex2}", ...]}
```

Os dois exemplos são sorteados por `System.Random(seed + tentativa)`, com tamanho entre `letrasMin` e `letrasMax` e letras sorteadas uniformemente em F/E/D. Túneis idênticos aos exemplos são descartados. Orientação do Médio: "Nível médio: equilibre trechos retos e curvas." Do Difícil: "Nível difícil: faça túneis longos que alternem reta e curva (por exemplo F, curva, F), misturando E e D, para criar muitas bifurcações e decisões."

**Prompt do Fácil:**

```
Complete o labirinto {n}x{n} abaixo trocando cada ? por 0 (passagem aberta) ou 1 (parede). Não altere os outros caracteres. Os 0 que já existem são salas: use os ? para ligar as salas entre si, formando um caminho da primeira sala até a última, com curvas e becos sem saída. Existem {total} símbolos ?: troque entre {abrirMin} e {abrirMax} deles por 0 e todos os demais por 1. Responda somente com JSON, sem markdown, neste formato, mantendo {n} strings de {n} caracteres e sem nenhum ? restante: {modelo}
```

Para n = 7: 12 símbolos `?`, `abrirMin` = 8, `abrirMax` = 9.

Leitura da resposta de túneis: JSON; se não houver lista, expressão regular tolerante sobre cadeias com F/E/D. Só essas letras são mantidas.

### 2.3 Perfis de dificuldade

| Parâmetro | Fácil | Médio | Difícil v1 |
|---|---|---|---|
| Matriz | 7×7 | 9×9 | 11×11 |
| Salas | 3×3 = 9 | 4×4 = 16 | 5×5 = 25 |
| Formato da proposta | matriz | túneis | túneis |
| Túneis pedidos | — | 8 | 10 |
| Letras por túnel | — | 3–6 | 6–8 |
| Laços da IA (máx.) | 1 [`max(1, round(9×0,15))`] | 1 | 2 |
| Cobertura mínima | — | 0,65 | 0,65 |
| Becos mínimos (grau 1, inclui extremos) | — | 4 | 6 |
| Bifurcações mínimas (grau ≥ 3) | — | 2 | 4 |
| `num_predict` | 500 | 220 | 300 |
| Passagens pedidas | 8–9 | 24–48 letras | 60–80 letras |
| Passagens mínimas na proposta | 3 [`max(2, 9/3)`] | — | — |

A linha de base do Difícil (`backup_linha_base/`) pedia 14 túneis de 4–7 letras. Célula de 2 m (`tileSize`). `luzAmbiente` (0,35 / 0,25 / 0,15) permanece por compatibilidade, mas **é ignorada**: a iluminação não varia com a dificuldade.

A alternância de reta e curva é **só instrução do prompt**; nenhum critério C# a verifica. O mesmo vale para "pelo menos uma letra F" e para os limites de letras e de quantidade (só se exigem ao menos 3 túneis).

### 2.4 Execução determinística dos túneis

1. Início na sala 0, olhando para o sul. F mantém o rumo, E gira 90° à esquerda, D à direita.
2. **Ancoragem:** cada túnel após o primeiro nasce duas salas antes do fim da ordem de escavação, recuando até a sala mais recente com vizinha livre.
3. Sala nova: abre a passagem. Sala já escavada: vira laço até o limite do perfil; senão a letra é ignorada. Fora da grade: ignorada.
4. Sala atual sem vizinha livre: recua para a mais recente que tenha.
5. O C# liga as salas não alcançadas, com candidatas embaralhadas por `seed + tentativa` e união-busca.

### 2.5 Validação, em ordem exata

Médio e Difícil (o primeiro critério violado define o motivo):

| # | Critério de rejeição | Motivo registrado |
|---|---|---|
| 0 | Menos de 3 túneis legíveis (após descartar cópias do exemplo) | `formato` |
| 1 | Cobertura = passagens de árvore da IA / (salas − 1) < 0,65 | `dependência do C#` |
| 2 | `distintos × 2 < recebidos` | `túneis repetidos` |
| 3 | Fração horizontal < 0,30 ou > 0,70 | `desequilíbrio de direções` |
| 4 | Corredores de ponta a ponta > `r / 2` (divisão inteira: limite 2) | `N corredores retos de ponta a ponta` |
| 5 | Becos < mínimo do perfil | `poucos becos sem saída` |
| 6 | Bifurcações < mínimo do perfil | `poucas bifurcações` |
| 7 | Conectividade por busca em largura nas células (saída alcançável e todo o chão alcançado) | falha interna |

Os critérios 3 a 7 avaliam o mapa **após o complemento do C#**.

Fácil: rejeita JSON ilegível, resposta cortada (`length`), número ou tamanho de linhas incorreto, menos de 3 passagens propostas ou desconexão interna. **Não há filtro de qualidade**; a taxa de aprovação não é comparável à dos outros níveis.

**Segunda tentativa:** no Médio e no Difícil, reenvia o prompt com a mensagem corretiva do critério violado, nova seed e novos exemplos. No Fácil, repete o mesmo prompt com outra seed. Timeout ou servidor indisponível não gera nova tentativa. Nos túneis, erro HTTP do servidor (ex.: 500) conta como falha de resposta e permite a correção.

**Fallback:** `DungeonGrid.GerarMapaFallback`, função pura da seed: escavação recursiva em profundidade a partir de (1,1), com direções embaralhadas, e abertura de becos com chance 0,40. Desfechos no log: `aceito`, `fallback_rejeicao`, `fallback_comunicacao`, `fallback_forcado`, `fallback_construcao`.

### 2.6 Outros usos da IA

- **Charada:** prompt com tema sorteado (6 temas) e um exemplo. Aceita 20–240 caracteres, sem algarismos, sem números por extenso (exceto um, uma e quatro), sem `< > * #` e só alfabeto latino. Senão, usa uma de 6 frases locais.
- **Senha (sem IA):** `System.Random(seed×31+17)`; 4 dígitos, o primeiro de 1 a 9. Fácil: mais/menos 1–3. Médio: mais/menos 1–5 e dobro. Difícil: também complemento para 10, soma e diferença com dígitos não adjacentes. Sorteia de novo se os quatro forem iguais (até 20 vezes).
- **Relatório pós-jogo:** o C# ordena destaques por peso e a IA escreve uma frase de até 22 palavras (pedido no prompt). Exige 15–220 caracteres, tratar do destaque e não conter número inventado; senão entra um modelo local. Tempos de referência: 90 / 150 / 240 s.
- **Auditoria textual:** regras fixas classificam a resposta bruta e o texto exibido em `FIEL`, `ALUCINACAO_NUMERICA`, `SEM_NUMEROS` ou `SEM_RESPOSTA`. Só números são avaliados.
- **As dicas do totem não usam IA.**

Geradores independentes: senha (`seed×31+17`), placas (`seed×31+7`), textos do comentário (`seed×31+23`), fallback e Fácil (`seed`), complemento e exemplos dos túneis (`seed + tentativa`).

## 3. Gameplay, interação e ergonomia

### 3.1 Fluxo

1. Lobby: aquecimento do modelo e abertura do tutorial 0,5 s após iniciar (uma vez por sessão).
2. Os totens Fácil/Médio/Difícil chamam `SolicitarNovoLabirinto`. Um pedido durante outra geração é recusado.
3. Senha e charada, proposta e validação, construção (ou fallback), teleporte para a célula (1,1). Os cronômetros começam após a construção: a espera da IA não entra no tempo.
4. Exploração: uma placa de charada perto do início e uma placa de pista por dígito.
5. Teclado: senha correta energiza a alavanca (LED verde). Erro: conta e limpa após 1,2 s. Até 6 caracteres digitáveis.
6. Alavanca: puxada física de 45° (limiar 0,97), vibração e abertura da porta. Sem energia: volta ao repouso e conta `puxadasSemEnergia`.
7. Vitória: gatilho na área da porta, válido só com a porta aberta. Bloqueia a locomoção (exceto giro e gravidade) e emite o relatório.
8. Abandono: botão "SAIR DA PARTIDA" no controle esquerdo; volta ao lobby sem relatório, com registro `abandonada`.

### 3.2 Controles VR

| Ação | Entrada |
|---|---|
| Selecionar/agarrar objetos, totens, alavanca | Grip (`Select` → GripButton) |
| Botões de interface | Gatilho (`UI Press` → TriggerButton) |
| Andar (contínuo) | Analógico esquerdo; 2,5 m/s e strafe ligado (valores do prefab Starter Assets) |
| Teleporte | Analógico direito para a frente; cancelar com grip |
| Giro | Analógico direito, snap de 45°; giro contínuo desligado |
| Pulo | O mapa de ações associa o botão primário direito a `Jump` (altura 1,25 no prefab); disponibilidade no jogo [não verificada em execução] |

Tracking Origin = Floor (valor 2). CharacterController radius 0,28. Teleportation Area no chão do lobby e no `FloorPrefab`. Vinheta não encontrada. Vibração da alavanca (amplitude; s): agarrar 0,15; 0,04 — ativada 0,9; 0,3 — sem energia 0,5; 0,12. A página 2 do tutorial recomenda teleporte e avisa que a caminhada contínua pode causar tontura ou enjoo.

**PC (padrões do código):** WASD a 3,5 m/s, mouse (sensibilidade 2,0), E ou botão esquerdo para interagir (4 m), Q ou botão direito para teleporte em arco (6 m), altura dos olhos 1,25 m.

### 3.3 Dicas e penalidade

- **60 s em todos os níveis** (`penalidadeFacilSegundos` e `penalidadeSegundos`, na cena e no prefab). O totem existe nos três níveis (`totemNoFacil = 1`).
- Sequência: 1º dígito; 2º dígito; penúltimo dígito; senha completa. O texto fica 6 s no HUD.
- Duplo acionamento: pedidos a menos de 0,5 s do anterior são ignorados.
- Bloqueios: sem texto de HUD ou sem senha, não há cobrança. **Não há limite de dicas:** repetir a dica final continua cobrando 60 s.
- Cada dica soma 60 s ao cronômetro do `GameManager` e à `penalidadeTotalSegundos`, e dispara `AoPenalizar` (visor).

### 3.4 Visor de pulso

`XR Origin (XR Rig)/Camera Offset/Left Controller/VisorTempo_Canvas`: Canvas World Space de 220 × 56 unidades, escala 0,0005, ou seja **11 × 2,8 cm**. Posição local (0,04; 0,015; −0,06) m; rotação local ≈ (0°, −90°, −20°). Fundo (0,05; 0,07; 0,1; α 0,85); tempo em TMP 32, penalidade em TMP 20. Visível só com `EmLabirinto` (inclui a tela de vitória). Mostra tempo + penalidades em `mm:ss`. Penalidade: "+XXs" em vermelho (1; 0,25; 0,2), três pulsos em 1,6 s. O relógio do HUD fica oculto em VR e visível no PC durante a partida.

Botão "SAIR": canvas 240 × 80, escala 0,0006 (14,4 × 4,8 cm), posição (0; 0,06; −0,02), inclinação 45°.

### 3.5 Tutorial e acompanhamento do olhar

Canvas 1400 × 1000, escala 0,00085 (1,19 × 0,85 m). Páginas: (1) objetivo; (2) movimentação e controles; (3) escolha da dificuldade; (4) pistas e ajuda; (5) da senha até a saída; (6) acessibilidade. A página 4 lê a penalidade em tempo de execução.

| Parâmetro de `PainelSegueOlhar` | Valor |
|---|---|
| Distância / mínima | 1,3 m / 0,6 m |
| Altura relativa | −0,08 m |
| Folga da parede | 0,08 m |
| Zona morta angular / de deslocamento | 30° / 0,2 m |
| Suavização | 0,45 s (0,12 s ao se aproximar por parede) |
| Teleporte (reposição imediata) | 0,8 m num quadro |
| Velocidade angular máxima | 180°/s |
| Fim do acompanhamento | < 1,5° e < 0,02 m |
| Detecção de parede | SphereCast de raio 0,2 m |

Segue só o giro horizontal. Perto de paredes, a escala cai na proporção da distância (mesmo tamanho aparente). Com o painel aberto, desliga todos os provedores de locomoção menos a gravidade, zera as camadas de interação dos interactors (totens não respondem) e desliga os PhysicsRaycasters; a interface continua ativa. Ao fechar, restaura o estado anterior. No PC, trava o FPSController e libera o cursor. A placa COMO JOGAR reabre o painel (não dentro do labirinto). Intervalo mínimo entre cliques: 0,25 s. A fonte serializada é 36; o tamanho renderizado pode diferir e não foi medido.

### 3.6 Acessibilidade

Fontes ×1 / ×1,25 / ×1,5; alto contraste (contorno 0,2; só textos e fundos de UI); legendas de 4 s para os prefixos `[ENIGMA] [ALAVANCA] [AJUDA] [JOGO] [OLLAMA] Solicitando`; volumes geral e de efeitos em passos de 0,1; posição em pé (Floor) ou sentado (Device; 1,36 m, faixa 1,0–1,8, passo 0,05). Persistência em PlayerPrefs `acess_*`. O indicador de página usa tamanho além da cor. HUD: 1,4 m, altura −0,12 m, mínima 0,35 m, zona morta 22°. Modo PC disponível.

## 4. Telemetria

### 4.1 Arquivos

Pasta `Application.persistentDataPath/Telemetria/`:
- PC: `C:\Users\<usuário>\AppData\LocalLow\Emanuel\My project (2)\Telemetria\`
- Quest (com o identificador atual): `/sdcard/Android/data/com.UnityTechnologies.com.unity.template.urpblank/files/Telemetria/` (muda se o identificador mudar; não verificado em headset)

| Arquivo | Conteúdo |
|---|---|
| `partidas.csv` / `partidas.jsonl` | Uma linha por partida |
| `geracoes.csv` / `geracoes.jsonl` / `tentativas.csv` | Cada geração e cada tentativa (prompt, resposta, métricas) |
| `comentarios.csv` / `comentarios.jsonl` | Auditoria dos comentários |

Se o cabeçalho mudar, o CSV antigo é renomeado `*_formato_antigo_<data>.csv`. Falha de disco só gera aviso. A pasta do PC auditado não tem arquivos de participantes.

### 4.2 `partidas.csv` (18 colunas, nesta ordem) e `partidas.jsonl` (mesmos campos)

| Coluna | Cálculo |
|---|---|
| dataHora | Hora local da exportação |
| status | `concluida` ou `abandonada` |
| dificuldade | facil / medio / dificil |
| tempoRealSegundos | Soma de `Time.deltaTime` da construção até o fim; 1 casa decimal |
| dicasUsadas | Pedidos aceitos no totem |
| penalidadeTotalSegundos | Soma das penalidades |
| tempoComPenalidadeSegundos | tempo real + penalidade |
| hesitacaoSegundos | Tempo com velocidade horizontal do objeto jogador < 0,6 m/s, fora da janela de 6 s após interação |
| becosSemSaida | Becos distintos em que a câmera entrou (célula com uma só vizinha de chão, exceto entrada e saída) |
| errosSenha | Confirmações incorretas no teclado |
| puxadasSemEnergia | Puxadas antes da senha |
| origemMapa | `IA` ou `fallback local` (indicador de fallback) |
| origemCharada | `IA` ou `local` |
| idPartida | data_hora_ms_seed |
| seed | Seed da geração |
| entradasEmBecos | Total de entradas, com repetições |
| becosVisitadosComPista | Dos distintos, os que têm placa (visita necessária) |
| becosNoMapa | Becos da estrutura construída |

No JSONL a ordem difere (`idPartida` e `seed` primeiro). Ligação com a geração: `geracoes.idGeracao = partidas.idPartida`.

### 4.3 `geracoes.csv` e `tentativas.csv`

`geracoes.csv`: idGeracao, dataHora, contexto, condicao, seed, dificuldade, dimensao, modelo, temperatura, numCtx, limiteTentativas, numeroTentativas, desfecho, tentativaAceita, aprovadoT1, parValido, tempoGeracaoMs, tempoDescontadoMs, tempoCharadaMs, passagensPedidasMin, passagensPedidasMax, kPareadoT1, solicitadasT1, abertasT1, ignoradasT1, completadasCsT1, coberturaT1, motivoT1; métricas `brutoT1_`, `candidatoT1_` e `final_`; senha, pistas, charadaOrigem, charadaBruta, charadaFinal, propostaBrutaT1, propostaBrutaUltima, mapaBrutoT1, mapaCandidatoT1, mapaFinal.

Métricas: conectado, saidaAlcancavel, salasAlcancaveis, componentes, passagens, horizontais, verticais, caminhoSalas, becos, becosExcetoExtremos, bifurcacoes, lacos, maiorReta. Bruto = só a proposta; candidato = após o C# completar; final = o que o jogador percorre. Mapa não medido fica vazio, nunca zero.

`tentativas.csv`: idGeracao, condicao, seed, dificuldade, tentativa, seedRequisicao, httpCodigo, tempoHttpMs, tempoOllamaMs, tempoCargaMs, tokens, doneReason, erro, falhaComunicacao, kPareado, solicitadas, abertas, arvore, lacosProposta, ignoradas, completadasCs, cobertura, tuneisRecebidos, tuneisDistintos, tuneisCopiados, aprovado, motivo; métricas `bruto_` e `candidato_`; correcaoEnviada, prompt, propostaBruta, mapaBruto, mapaCandidato.

### 4.4 `comentarios.csv`

idPartida, seed, dificuldade, tempoReal, tempoComPenalidade, dicas, becos, erros, alavanca, hesitacao, penalidade, origemExibido, statusIA, detalheIA, motivoRejeicao, statusExibido, detalheExibido, respostaBrutaIA, textoExibido.

## 5. Resultados experimentais

### 5.1 Bateria de 22/11/2026: protocolo

`BateriaLabirintos.cs` (só Editor, em Play Mode) chama o fluxo real do jogo, escuta o Console e mede o mapa construído; limite de 420 s por geração. `seedInit` avança 7907 por geração. 86 gerações: Fácil 3 + 3; Médio 20 + 20; Difícil 20 + 20 (lotes de 5 no Médio e no Difícil). As seeds de base e v1 são as mesmas no Médio e no Difícil [calc]; no Fácil o CSV não captura a seed (valor 0) e o pareamento é por `seedInit`. Os números são do código daquele momento (`backup_linha_base/` e `OllamaMazeManager_final.cs`), refatorado depois.

Carga a frio do modelo: **45,1 s** (aquecimento, separado das gerações, `LEIA-ME.md`). Uma carga de 127,3 s foi vista no Console em outra execução de 22/11, sem arquivo que a registre. A maior geração do Fácil (25,722 s) foi a primeira da série; a causa não está registrada.

"Becos" = exceto entrada e saída; "decisões" = escolhas no caminho mínimo; valores de letras, cobertura e complemento são os da tentativa aprovada.

### 5.2 Linha de base × v1

| Grupo | n | Aprov. T1 | Aprov. T2 | Fallback | Completadas pelo C# (só IA) | Cobertura (só IA) | Letras ignoradas (só IA) |
|---|---|---|---|---|---|---|---|
| base_facil | 3 | 3 (100,0%) | 0 (0,0%) | 0 (0,0%) | ver nota | — | — |
| final_facil | 3 | 3 (100,0%) | 0 (0,0%) | 0 (0,0%) | ver nota | — | — |
| base_medio | 20 | 6 (30,0%) | 5 (25,0%) | 9 (45,0%) | 0,636 ± 1,027 | 0,957 ± 0,068 | 12,636 ± 7,698 |
| v1_medio | 20 | 7 (35,0%) | 6 (30,0%) | 7 (35,0%) | 1,308 ± 1,932 | 0,912 ± 0,129 | 15,538 ± 9,134 |
| base_dificil | 20 | 3 (15,0%) | 5 (25,0%) | 12 (60,0%) | 1,500 ± 2,828 | 0,938 ± 0,118 | 25,750 ± 9,721 |
| v1_dificil | 20 | 8 (40,0%) | 3 (15,0%) | 9 (45,0%) | 0,636 ± 1,433 | 0,974 ± 0,060 | 30,818 ± 20,721 |

Nota: no Fácil o CSV não captura o complemento; o `resumo_estatistico.txt`, lido dos registros, dá 0.0 (base) e 1.3 (final).

McNemar exato bilateral, pares por seed [calc]:

| Nível | Desfecho | Só base | Só v1 | p |
|---|---|---|---|---|
| medio | Aprovado na T1 | 4 | 5 | 1,0000 |
| medio | Aceito (T1 ou T2) | 4 | 6 | 0,7539 |
| dificil | Aprovado na T1 | 1 | 6 | 0,1250 |
| dificil | Aceito (T1 ou T2) | 1 | 4 | 0,3750 |

### 5.3 Estrutura, diversidade e tempo

Média ± desvio-padrão amostral [calc]; n = mapas no grupo.

| Grupo | Origem | n | Becos | Bifurcações | Caminho mín. BFS (salas) | Caminho mín. BFS (células) | Decisões no caminho | Caminhos alternativos | Retas ≥ 3 | Salas fora do caminho |
|---|---|---|---|---|---|---|---|---|---|---|
| base_facil | IA | 3 | 2,667 ± 1,155 | 3,000 ± 0,000 | 5,000 ± 0,000 | 8,000 ± 0,000 | 3,000 ± 0,000 | 0,667 ± 0,577 | 0,000 ± 0,000 | 4,000 ± 0,000 |
| final_facil | IA | 3 | 1,667 ± 0,577 | 1,333 ± 0,577 | 5,667 ± 1,155 | 9,333 ± 2,309 | 1,667 ± 0,577 | 0,333 ± 0,577 | 0,000 ± 0,000 | 3,333 ± 1,155 |
| base_medio | IA | 11 | 4,091 ± 0,831 | 4,364 ± 1,027 | 7,182 ± 0,603 | 12,364 ± 1,206 | 3,545 ± 0,522 | 0,818 ± 0,405 | 1,727 ± 0,467 | 8,818 ± 0,603 |
| base_medio | fallback | 9 | 0,778 ± 0,667 | 2,556 ± 0,882 | 9,000 ± 2,646 | 16,000 ± 5,292 | 1,889 ± 0,782 | 1,444 ± 0,726 | 2,333 ± 1,000 | 7,000 ± 2,646 |
| v1_medio | IA | 13 | 3,154 ± 0,899 | 4,385 ± 1,044 | 7,615 ± 0,961 | 13,231 ± 1,922 | 3,231 ± 0,725 | 1,000 ± 0,000 | 1,615 ± 0,650 | 8,385 ± 0,961 |
| v1_medio | fallback | 7 | 1,286 ± 0,756 | 1,571 ± 1,988 | 9,286 ± 1,799 | 16,571 ± 3,599 | 1,429 ± 0,976 | 0,714 ± 1,113 | 2,286 ± 1,113 | 6,714 ± 1,799 |
| base_dificil | IA | 8 | 6,375 ± 1,506 | 7,875 ± 1,246 | 9,750 ± 1,035 | 17,500 ± 2,070 | 5,750 ± 0,707 | 2,000 ± 0,000 | 3,500 ± 0,926 | 15,250 ± 1,035 |
| base_dificil | fallback | 12 | 1,250 ± 0,965 | 4,833 ± 1,992 | 10,333 ± 1,557 | 18,667 ± 3,114 | 3,000 ± 1,279 | 2,417 ± 1,379 | 3,750 ± 0,866 | 14,667 ± 1,557 |
| v1_dificil | IA | 11 | 5,273 ± 1,009 | 7,273 ± 1,104 | 10,273 ± 1,009 | 18,545 ± 2,018 | 5,364 ± 1,286 | 1,909 ± 0,302 | 3,455 ± 1,214 | 14,727 ± 1,009 |
| v1_dificil | fallback | 9 | 1,667 ± 0,866 | 3,222 ± 0,972 | 12,556 ± 2,603 | 23,111 ± 5,207 | 2,333 ± 0,500 | 1,444 ± 0,882 | 2,778 ± 0,667 | 12,444 ± 2,603 |

Diversidade (`resumo_estatistico.txt`; todas / só IA):

| Grupo | Hamming médio | Ligações distintas (1 − Jaccard) | Par mais parecido | Idênticos |
|---|---|---|---|---|
| base_facil | 9.5% / 9.5% | 40% / 40% | 2.0% | 0 |
| final_facil | 12.2% / 12.2% | 52% / 52% | 8.2% | 0 |
| base_medio | 12.6% / 13.5% | 48% / 51% | 6.2% | 0 |
| v1_medio (revertido) | 12.6% / 12.1% | 48% / 46% | 2.5% | 0 |
| base_dificil | 13.7% / 13.5% | 48% / 48% | 4.1% | 0 |
| v1_dificil (adotado) | 14.6% / 14.6% | 51% / 51% | 6.6% | 0 |

Tempos em segundos, média / máximo [calc], sem a carga a frio do aquecimento:

| Grupo | Narrativa | HTTP T1 | HTTP T2 | Fallback | Geração total |
|---|---|---|---|---|---|
| base_facil | 7,433 / 13,300 (n=3) | 8,700 / 12,000 (n=3) | — | — | 16,422 / 25,722 (n=3) |
| final_facil | 3,933 / 4,300 (n=3) | 6,533 / 7,400 (n=3) | — | — | 10,674 / 12,028 (n=3) |
| base_medio | 3,245 / 4,200 (n=20) | 4,415 / 8,300 (n=20) | 5,779 / 8,600 (n=14) | 0,103 / 0,176 (n=9) | 11,945 / 16,953 (n=20) |
| v1_medio | 4,165 / 12,000 (n=20) | 5,680 / 19,400 (n=20) | 6,108 / 12,200 (n=13) | 0,097 / 0,149 (n=7) | 14,064 / 25,993 (n=20) |
| base_dificil | 3,530 / 5,000 (n=20) | 9,115 / 26,500 (n=20) | 9,665 / 27,400 (n=17) | 0,100 / 0,136 (n=12) | 21,066 / 38,826 (n=20) |
| v1_dificil | 3,955 / 9,100 (n=20) | 9,220 / 26,400 (n=20) | 8,558 / 12,600 (n=12) | 0,109 / 0,128 (n=9) | 18,552 / 41,973 (n=20) |

Motivos de rejeição (tentativas, `resumo_estatistico.txt`): base Médio — dependência do C# 13, corredores 6, poucos becos 2, formato 1, repetidos 1. v1 Médio — dependência 9, corredores 7, repetidos 2, desequilíbrio 1, formato 1. Base Difícil — repetidos 13, dependência 11, formato 3, poucos becos 2. v1 Difícil — dependência 8, poucos becos 6, repetidos 3, corredores 3, formato 1. Na v1 do Difícil, as rejeições por repetição caíram de 13 para 3. Gerações com erro de JSON/formato, na mesma ordem: 1, 1, 3 e 1 (o campo `erroJson` do CSV, mais estrito, dá 0, 0, 2 e 1).

Nas 86 gerações todas as salas são acessíveis (9/9, 16/16, 25/25) e não há célula anômala.

### 5.4 Lote pareado de 23/11/2026 (`lote_oficial_30seeds1`)

`ExperimentoLote` usa o mesmo fluxo e o mesmo filtro do jogo, fora do Play Mode: 30 seeds por nível (10007 + i×7907), 240 registros. Condições: `LLM`; `aleatorio_posicoes` (k passagens sorteadas, k = as que o LLM abriu; no Fácil, as que propôs); `aleatorio_letras` (mesmos túneis e tamanhos, letras sorteadas, lidas pela mesma função). Estado limpo: descarrega o modelo antes de cada pedido e desconta a carga do tempo. Registros de 20:10:13 a 20:35:43.

| Nível | Condição | n | Aprov. T1 | Taxa T1 [IC95% Wilson] | Aceitos (até 2) | Fallback | Pares válidos | Só LLM (T1) | Só aleatório (T1) | p McNemar T1 | Tempo médio (ms) |
|---|---|---|---|---|---|---|---|---|---|---|---|
| facil | LLM | 30 | 30 | 1 [0.886; 1] | 30 (1) | 0 | — | — | — | — | 3683.536 |
| facil | aleatorio_posicoes | 30 | 30 | 1 [0.886; 1] | 30 (1) | 0 | 30 | 0 | 0 | 1 | 0.099 |
| medio | LLM | 30 | 7 | 0.233 [0.118; 0.409] | 12 (0.4) | 18 | — | — | — | — | 4235.574 |
| medio | aleatorio_posicoes | 30 | 12 | 0.4 [0.246; 0.577] | 24 (0.8) | 6 | 29 | 2 | 7 | 0.17969 | 0.098 |
| medio | aleatorio_letras | 30 | 9 | 0.3 [0.167; 0.479] | 20 (0.667) | 10 | 30 | 5 | 7 | 0.77441 | 0.158 |
| dificil | LLM | 30 | 6 | 0.2 [0.095; 0.373] | 16 (0.533) | 14 | — | — | — | — | 8913.421 |
| dificil | aleatorio_posicoes | 30 | 15 | 0.5 [0.332; 0.668] | 26 (0.867) | 4 | 29 | 3 | 12 | 0.03516 | 0.104 |
| dificil | aleatorio_letras | 30 | 20 | 0.667 [0.488; 0.808] | 25 (0.833) | 5 | 30 | 1 | 15 | 0.00052 | 0.193 |

Mapa na T1 (bruto: só a proposta; becos a laços: candidato, após o C#):

| Nível | Condição | Solicitadas | Abertas | Cobertura | Bruto conectado | Bruto com saída | Becos (inclui extremos) | Bifurcações | Caminho (salas) | Laços | Medidos |
|---|---|---|---|---|---|---|---|---|---|---|---|
| facil | LLM | 8.467 | 7.667 | 0.9 | 0.6 | 0.6 | 3.5 | 2.1 | 5.267 | 0.467 | 30 |
| facil | aleatorio_posicoes | 8.467 | 7.733 | 0.875 | 0.533 | 0.7 | 2.767 | 2.033 | 5.133 | 0.733 | 30 |
| medio | LLM | 40.2 | 9.533 | 0.589 | 0.276 | 0.345 | 4.966 | 3.931 | 7.414 | 0.724 | 29 |
| medio | aleatorio_posicoes | 9.533 | 9.167 | 0.587 | 0.103 | 0.207 | 4.828 | 3.241 | 7.621 | 0.379 | 29 |
| medio | aleatorio_letras | 40.2 | 12.467 | 0.771 | 0.345 | 0.552 | 5.034 | 4.414 | 7.138 | 0.931 | 29 |
| dificil | LLM | 105.233 | 21.167 | 0.814 | 0.655 | 0.862 | 6.517 | 7.241 | 9.552 | 1.69 | 29 |
| dificil | aleatorio_posicoes | 21.167 | 20.1 | 0.778 | 0.103 | 0.31 | 7.172 | 7.069 | 10.103 | 1.483 | 29 |
| dificil | aleatorio_letras | 105.233 | 25.633 | 0.986 | 0.933 | 0.967 | 6.433 | 7.533 | 9.8 | 1.967 | 30 |

Desfecho **após até 2 tentativas**, McNemar exato sobre pares válidos [calc; não consta em `resumo.csv`]:

| Nível | Aleatório | Pares | Só LLM aceito | Só aleatório aceito | p |
|---|---|---|---|---|---|
| facil | aleatorio_posicoes | 30 | 0 | 0 | 1,00000 |
| medio | aleatorio_posicoes | 29 | 0 | 12 | 0,00049 |
| medio | aleatorio_letras | 30 | 3 | 11 | 0,05737 |
| dificil | aleatorio_posicoes | 29 | 0 | 9 | 0,00391 |
| dificil | aleatorio_letras | 30 | 2 | 11 | 0,02246 |

Motivos de rejeição do LLM (tentativas): Médio — dependência do C# 21, corredores 12, repetidos 4, formato 2, desequilíbrio 1, poucos becos 1. Difícil — repetidos 12, poucos becos 9, dependência 7, corredores 7, formato 3. Charadas: 90 de 90 aceitas da IA. Respostas HTTP do mapa: 137 de 137 com código 200.

Leitura: na T1 do Difícil os pares discordantes favorecem o aleatório (posições 12 × 3; letras 15 × 1). No Médio não há diferença detectável na T1, mas após 2 tentativas o aleatório por posições é mais aceito (12 × 0). Não há correção para comparações múltiplas. O critério "túneis repetidos" não se aplica a `aleatorio_posicoes`, o que favorece essa condição.

### 5.5 Reprodutibilidade (pilotos)

| Comparação | Propostas do LLM idênticas [calc] |
|---|---|
| piloto_A × piloto_B (sem estado limpo) | 3 de 6 |
| piloto_C × piloto_D (estado limpo) | 9 de 9 |
| piloto_C × lote oficial (estado limpo) | 9 de 9 |

Segundo o código, com o modelo carregado o cache de prompt faz a mesma seed responder diferente. A reprodução exata só foi vista com estado limpo, **que o jogo não usa**. A e B: 2 seeds por nível; C e D: 3.

### 5.6 Hardware

| Campanha | Hardware |
|---|---|
| Lote e pilotos, 23/11 | i5-8500 @ 3.00GHz; 32564 MB; NVIDIA Quadro P620 (`protocolo.json`). Uso de GPU pelo Ollama [não registrado] |
| Bateria, 22/11 | "só CPU" (`LEIA-ME.md`); máquina [não registrada]. Tempos **não comparáveis** com o lote |
| Máquina desta auditoria, 24/11 | Acer Aspire A515-54, i7-10510U (4 núcleos, 8 threads), 8403275776 bytes de RAM, Intel UHD, Windows 11 Pro 10.0.26300, Ollama 0.40.17. Não presumir que executou a bateria |

Versão do Ollama nas campanhas: [não registrada].

## 6. Limitações e ameaças à validade

**Construção**
- Cobertura mede quantas salas a proposta alcança, não qualidade nem diversão. Os limiares do filtro não têm validação externa registrada.
- O mapa avaliado inclui o complemento do C#: parte da qualidade medida é dele.
- A ancoragem determinística induz ramos e pode encurtar o caminho mínimo; o efeito não foi isolado por ablação. Na bateria, o caminho mínimo dos mapas da IA foi menor que o do fallback no Médio e no Difícil, mas os dois grupos têm seeds diferentes.
- A hesitação mede o objeto do XR Origin: andar fisicamente na área não conta como movimento, e a velocidade por quadro é ruidosa. Um comentário do código diz que o totem registra interação, mas `TotemDicas` não chama `RegistrarInteracao`: ler uma dica parado pode contar como hesitação.
- Dicas repetidas após a 4ª continuam penalizando e inflam a penalidade.

**Interna**
- O Fácil usa outro formato e não tem filtro de qualidade: não é comparável aos demais.
- A v1 foi escolhida e avaliada nas mesmas 20 seeds (risco de sobreajuste).
- Entre as campanhas mudaram o código e o tratamento do estado do modelo; a máquina da bateria não foi registrada.
- A espera da IA não entra no cronômetro nem em `partidas.csv`; está em `geracoes.csv`.

**Externa**
- Modelo único (`qwen2.5:1.5b`, quantizado) e uma família de prompts em português.
- O modelo pequeno mostra formato instável, repetição de túneis e cortes por `num_predict`.
- A latência depende de CPU e RAM; a carga a frio registrada foi de 45,1 s.
- Não há no repositório dados de participantes, SUS, NASA-TLX, SSQ ou FPS. **Conforto, usabilidade e latência percebida no Quest físico continuam pendentes.**
- No Quest, o endpoint local não alcança o PC sem configuração extra.

**Estatística**
- n = 20 (bateria) e n = 30 (lote) têm baixo poder para efeitos moderados; sem correção para múltiplas comparações.
- Médias "só IA" são condicionadas à aprovação (viés de seleção).

**Pendências recomendadas:** commitar a versão auditada e citar o hash; testar no Quest (latência, FPS, legibilidade do visor); registrar hardware e versão do Ollama; corrigir o rótulo do `analisar.py`; ablação da ancoragem; trocar o identificador do pacote.

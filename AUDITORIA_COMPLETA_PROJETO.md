# AUDITORIA COMPLETA — Escape Room em RV com geração procedural híbrida (LLM local + C#)

**Data:** 25/11/2026. **Escopo:** projeto Unity, dados experimentais, artigo (PDF de 25/11), parecer do professor e documentos auxiliares.
**Natureza:** somente leitura. O único arquivo criado é este. Nenhum script, cena, prefab, configuração ou commit foi alterado nesta auditoria.
**Atualização de 26/11/2026:** acrescentadas as melhorias de interação implementadas em 26/11 (gatilho único, seta da alavanca, vinheta de conforto, aviso e som da porta, rótulo DICA, título da miniatura). Resumo na seção **A.5**; os trechos afetados nas partes A, B, D, I e J foram atualizados no lugar. O restante do documento (IA, telemetria, experimentos, pesquisa) não mudou.

**Documentos que este complementa (não substitui):**
- `DOSSIE_TECNICO_ARTIGO.md` (24/11): lista literal de colunas de todos os CSVs, prompts literais e tabelas completas da bateria de 22/11. Partes desatualizadas estão marcadas na seção A.4 abaixo.
- `D:\BACKUP MESTRADO UNITY\Auditoria_requisitos_2026-11-24.md`: auditoria RF01–RF14/RNF01–RNF06 do artigo antigo, com testes no Editor.
- `D:\BACKUP MESTRADO UNITY\Extracao_para_artigo_2026-11-23.md`: extração anterior (parcialmente superada).
- `C:\Users\Emanu\Downloads\Mestrado CII\Feedback IA\DOSSIE_CONTINUIDADE_PESQUISA.md` e `AUDITORIA_E_RECONSTRUCAO_ARTIGO.md` (25/11): produzidos em outra conversa; registram o estado do LaTeX no Overleaf.

## Classificação de evidências usada

| Rótulo | Significado |
|---|---|
| **[CÓDIGO]** | Confirmado no código ou nos arquivos serializados (cena, prefab, ProjectSettings) |
| **[DADOS]** | Confirmado nos arquivos experimentais |
| **[EDITOR]** | Há evidência de execução no Unity Editor (testes desta e de sessões anteriores, registrados) |
| **[DISPOSITIVO]** | Há evidência de execução no Meta Quest físico |
| **[DOC]** | Consta em documentação ou no artigo |
| **[INFERIDO]** | Interpretação a partir de evidência indireta |
| **[NÃO CONFIRMADO]** | Informação insuficiente |
| **[NÃO IMPLEMENTADO]** | Não existe na implementação atual |
| **[CALC]** | Calculado nesta auditoria a partir dos arquivos brutos |

**Não há nenhum item [DISPOSITIVO] neste documento:** não foi encontrado registro de execução no Quest físico (log, vídeo, CSV vindo do headset ou relato gravado).

---

# PARTE A — VISÃO GERAL

## A.1 Descrição

Escape Room em Realidade Virtual (Unity 6, OpenXR, alvo Meta Quest), em uma única cena (`Assets/Scenes/SampleScene.unity`) com lobby e labirinto. O jogador escolhe a dificuldade num totem; um modelo de linguagem local (`qwen2.5:1.5b`, servidor Ollama no PC) **propõe** a topologia do labirinto; código C# **executa, completa, valida** a proposta e, se ela for rejeitada ou o servidor não responder, usa um **gerador determinístico** (escavação recursiva com retrocesso). O jogador explora, lê pistas lógicas nas paredes, deduz uma senha de 4 dígitos, digita no teclado, puxa uma alavanca e atravessa a porta. A telemetria grava cada partida e cada geração. **[CÓDIGO]**

Premissa arquitetural confirmada: **a integridade estrutural nunca depende do modelo**. A senha e as pistas são 100% C#; a conectividade é garantida por união-busca + BFS; o fallback é conexo por construção. **[CÓDIGO]**

## A.2 Tecnologias (versões verificadas)

| Item | Valor | Evidência |
|---|---|---|
| Unity | 6000.5.10f1 (rev. 3bd4f66ad299) | `ProjectSettings/ProjectVersion.txt` [CÓDIGO] |
| URP | 17.5.0 | `Packages/manifest.json` [CÓDIGO] |
| XR Interaction Toolkit | 3.5.1 (+ samples Starter Assets, XR Device Simulator) | manifest, `Assets/Samples` [CÓDIGO] |
| OpenXR Plugin | 1.17.1 | manifest [CÓDIGO] |
| XR Management / XR Hands / XR Core Utils | 4.6.1 / 1.8.1 / 2.6.0 | manifest, lock [CÓDIGO] |
| Input System | 1.20.0 (`activeInputHandler: 1`, só o novo) | manifest, ProjectSettings [CÓDIGO] |
| Ollama (máquina atual) | 0.40.17, `OLLAMA_HOST=0.0.0.0:11434` | `ollama --version`, variável de ambiente [CÓDIGO/ambiente] |
| Modelo | `qwen2.5:1.5b`, Q4_K_M, digest `65ec06548149…`, 986.061.892 bytes, contexto nativo 32768 | `GET /api/tags` em 25/11 [DADOS] |
| Modelo comparado | `qwen2.5:3b` (só no lote de 24/11) | `1.AmostragemTestes/3b/protocolo.json` [DADOS] |
| Linguagem | C# (C# 9 no Editor; código evita recursos novos) | [CÓDIGO] |

**Correções a premissas do pedido:**
- O endpoint configurado não é `localhost`: é `http://127.0.0.1:11434/api/generate` na cena, e agora pode ser trocado em execução pelo painel SERVIDOR IA (B.6). [CÓDIGO]
- O projeto tem **13.436 linhas de C#** próprias (80 arquivos fora de Samples e TextMesh Pro, incluindo os 4 criados em 25/11), não ~7 mil. [CALC]
- O alvo declarado no OpenXR é Quest, Quest 2, Quest Pro, Quest 3 e Quest 3S, não só o Quest 3. [CÓDIGO]

## A.3 Estado atual em uma tabela

| Dimensão | Estado |
|---|---|
| Compilação | Sem erros de código no Console (26/11). Restam 3 mensagens "Pipeline Server … access denied" do próprio Editor (arquivo em `Library` travado pelo processo de importação), que somem ao reiniciar o Unity [EDITOR] |
| Fluxo completo lobby → vitória → lobby | Funciona no Editor, com e sem Ollama [EDITOR] |
| Build Android | APKs V1–V8 em `D:\BACKUP MESTRADO UNITY\APK`; V8 de 25/11 20:11 já contém o painel SERVIDOR IA. **Nenhum APK contém as melhorias de 26/11** [CÓDIGO] |
| Execução no Quest | **[NÃO CONFIRMADO]** — nenhum registro |
| IA no Quest | Possível desde o V8 se o IP do PC for digitado no painel; **não testado** [CÓDIGO] |
| Experimentos | Bateria de 22/11 (86 gerações), pilotos A–D, lote 1,5B (23/11) e lote 3B (24/11), 240 registros cada [DADOS] |
| Estudo com pessoas | **[NÃO IMPLEMENTADO]** — nenhum dado de participante |
| Versionamento | Último commit `b10ec41` (25/11). Alterações de 25/11 (painel, teste de conexão, `OllamaMazeManager`, cena, ProjectSettings) e de 26/11 (A.5) **não commitadas** [CÓDIGO] |

## A.4 Divergências com documentos anteriores

| Documento | Afirmação | Situação real |
|---|---|---|
| Artigo (25/11), contribuição (i) | "integrada a um Escape Room em RV executado no Meta Quest" | **[NÃO CONFIRMADO]**: não há evidência de execução no headset |
| Artigo (25/11), corpo VI-B.6 | Hardware AMD Phenom II X4 B95, 12 GB, Ollama 0.40.3 | Os lotes registram **i5-8500, 32.564 MB, Quadro P620** (`protocolo.json`). O Phenom refere-se às execuções E1–E5 de outubro |
| Artigo (25/11), resumo | "tempo médio de geração variou de 3,7 a 8,9 s" | Vale **só para o 1,5B**. No 3B: 5,1 a 7,1 s [CALC] |
| Artigo PDF de 25/11 | Corpo ainda descreve PoC desktop, esqueleto `?` no Médio/Difícil, 120 s de penalidade, `num_ctx` 2048, luz por nível | O PDF exportado é anterior às edições do Overleaf registradas no dossiê de continuidade. **Conferir no Overleaf** antes de usar |
| `DOSSIE_TECNICO_ARTIGO.md` §0.7 e 4.1 | Endpoint fixo, IA inacessível no Quest | Superado pelo painel SERVIDOR IA (25/11), ainda não testado no headset |
| `DOSSIE_TECNICO_ARTIGO.md` §6 | "Dicas repetidas após a 4ª continuam penalizando" | Continua verdadeiro **durante** a partida; após a vitória o totem não cobra mais (correção de 24/11) |
| `Extracao_para_artigo` §7 | "A função que registra becos nunca é chamada" | **Corrigido**: `TelemetriaManager.ConferirBecos` registra por célula (CÓDIGO) |
| `Extracao_para_artigo` §10 | "DungeonGrid combina a seed com o relógio" | **Corrigido** em 23/11: geradores `System.Random` próprios, sem relógio |
| `Extracao_para_artigo` §11.5 | "insecureHttpOption: 0, HTTP bloqueado" | Desatualizado: `insecureHttpOption: 2` (sempre permitido) |
| Parecer do professor (A2.3) | "prova de conceito não tem componente de XR" | Era verdade em 15/10; hoje há rig XR completo, mas sem execução comprovada no headset |

## A.5 Melhorias de interação de 26/11/2026

Motivadas pela observação de jogadores (dúvida sobre qual botão usar, sobre o sentido da alavanca e sobre a abertura da porta) e por conforto em RV. Backup prévio: `D:\BACKUP MESTRADO UNITY\BACKUP_melhorias_20261126_160138`. **Não commitadas; não incluídas em nenhum APK.**

| Melhoria | O que mudou | Onde | Evidência |
|---|---|---|---|
| Gatilho único | Ação **Select** (pegar/acionar objetos) passou do botão lateral (grip) para o **gatilho do indicador**, nas duas mãos; **Select Value** idem. **Activate/Activate Value** ficaram sem ligação (não eram usadas e disputariam o gatilho). **UI Press** já era o gatilho. Mãos rastreadas, teleporte e Teleport Mode Cancel inalterados | `Assets/Samples/XR Interaction Toolkit/3.5.1/Starter Assets/XRI Default Input Actions.inputactions` (8 ligações) | [CÓDIGO]; ligações conferidas em execução [EDITOR]. Gatilho físico [NÃO CONFIRMADO] |
| Seta da alavanca | Arco amarelo com ponta, gerado em execução sobre o caminho exato da ponta do cabo (mesma rotação de `AplicarAngulo`), raio 0,42 m, sem collider. Pulsa com o LED quando energizada, some após a puxada, volta em `Resetar`. Mecânica continua em **um único sentido** (0° a +45°; de frente, o cabo vai para a esquerda) | `AlavancaController.CriarSeta`, `AtualizarSeta`, campos `mostrarSeta`, `corSeta`, `raioSeta`, `larguraSeta` | [CÓDIGO]; sentido conferido (seta e bola no mesmo sentido) e imagem renderizada [EDITOR] |
| Aviso da porta | "A porta de saída foi aberta!" por 3,5 s na caixa de legenda do HUD, **mesmo com as legendas desligadas**, ao completar a puxada (física ou PC) | `AlavancaController.AvisarPortaAberta` → novo `LegendasAcessibilidade.MostrarAviso(string, float)` | [CÓDIGO][EDITOR] |
| Som da porta | O som já existia (`TipoSom.PortaAbrir`, sintetizado). Corrigido: `AbrirPortas` agora abre **só a porta do labirinto** (filha do `DungeonGrid`); antes abria também a porta decorativa do lobby e, como o `GerenciadorSom` descarta o mesmo som repetido em < 0,12 s, o da porta do labirinto podia ser descartado | `AlavancaController.AbrirPortas` (com reserva: sem porta no labirinto, abre todas) | [CÓDIGO]; som tocando na posição da porta do labirinto [EDITOR] |
| Vinheta de conforto | `TunnelingVignette` do XRI (Starter Assets) como filho da `Main Camera`, ligada **somente** ao `DynamicMoveProvider`. Parâmetros padrão (abertura 0,7, suavização 0,2, entrada/saída 0,3 s). Não atua no teleporte nem no giro. **Sem opção liga/desliga** | `SampleScene` → `XR Origin (XR Rig)/Camera Offset/Main Camera/TunnelingVignette` | [CÓDIGO]; com entrada simulada: abertura 1,0 parado → 0,7 andando → 1,0 ao parar; teleporte não ativa [EDITOR]. Conforto e custo no Quest [NÃO CONFIRMADO] |
| Rótulo DICA | Placa "DICA" no totem de dicas, cópia do padrão dos totens de dificuldade (placa `Mat_PlacaFundo`, LiberationSans 1,15, branco), nas faces da frente e de trás; sem collider; penalidade e funcionamento inalterados | `Assets/TotemAjuda.prefab` (`Rotulo_Dica`, `Rotulo_Dica_Verso`) | [CÓDIGO]; visto no totem do labirinto [EDITOR] |
| Título da miniatura | "PREVIA DO LABIRINTO (MODO DEUS)" → "MINIATURA DO LABIRINTO" | `SampleScene` (`Lobby/MesaMaqueteLabirinto/Titulo`) e `Editor/CriarMaqueteLobby.cs` | [CÓDIGO][EDITOR] |
| Tutorial | "Gatilho do indicador, em qualquer mão: telas, totens, miniatura e alavanca." e "4. Segure a alavanca com o gatilho e puxe na direção da seta." | `SampleScene` (`Canvas_Tutorial`) e `Editor/CriarTutorialLobby.cs` | [CÓDIGO]; textos cabem nas caixas [EDITOR] |

**Decisões registradas:**
- **Não implementados de propósito:** dificuldade adaptativa, dicas contextuais automáticas com IA, detecção de jogador preso e qualquer mudança na telemetria ligada a eles.
- **Avaliado e descartado nesta rodada:** alavanca livre para os dois lados; o autor preferiu sentido único com seta.

**Limitações:**
- O arquivo de ações fica em `Samples` e volta ao padrão se o exemplo do XRI for reimportado.
- O aviso usa o tamanho da fonte da legenda, e a legibilidade no headset não foi verificada.
- A cena foi salva sobre alterações de 25/11 que ainda não estavam commitadas.

**Relevância para o artigo:**
- **Usabilidade:** gatilho único, seta, aviso e rótulo.
- **Conforto:** vinheta.

Todas são melhorias de interface sem avaliação com usuários. **Não devem ser apresentadas como validadas.** O efeito delas só pode ser afirmado com testes no Quest (ex.: puxadas sem energia, puxadas no sentido errado, tempo até acionar a alavanca, SSQ com e sem vinheta).

---

# PARTE B — ARQUITETURA E IMPLEMENTAÇÃO

## B.1 Estrutura de diretórios (relevante)

```
My projectREMOTO - Versao estavel/
├── Assets/
│   ├── *.cs (raiz)            ← maioria dos scripts do jogo (não há Assets/Scripts)
│   ├── Acessibilidade/        ConfiguracoesAcessibilidade, PainelAcessibilidade, LegendasAcessibilidade
│   ├── Tutorial/              TutorialLobby, PainelSegueOlhar, Icones/
│   ├── Settings/              GerenciadorSom.cs, Mobile_/PC_ RPAsset e Renderer, Volume Profiles
│   ├── Editor/                ferramentas: BateriaLabirintos, ExperimentoLote, ConfigurarQuestVR,
│   │                          CriarTutorialLobby, CriarMaqueteLobby, CriarPainelAcessibilidade,
│   │                          CriarPainelServidor, ModoTesteXR
│   ├── Scenes/SampleScene.unity   ← única cena do build
│   ├── *.prefab               Wall, Floor, Ceiling, MarcadorInicio, MarcadorFim, PortaMedieval, TotemAjuda
│   ├── Textures/              texturas de parede, chão, teto (+3 materiais)
│   ├── Materiais/             materiais da maquete e das placas (9)
│   ├── Mat_*.mat (raiz)       botões e marcadores
│   ├── XR/                    XRGeneralSettingsPerBuildTarget, OpenXR settings, loader
│   ├── XRI/                   configuração do XR Device Simulator
│   ├── Samples/               XRI 3.5.1 Starter Assets + Device Simulator (12 MB)
│   ├── TextMesh Pro/          pacote + exemplos (30 cenas de exemplo)
│   ├── TutorialInfo/, Readme.asset   ← sobras do template Unity
│   ├── teste.unity            ← cena fora do build
│   └── _Recovery/             ← 4 cenas de recuperação, não rastreadas no git
├── ResultadosTestes/
│   ├── Labirintos_2026-11-22/ bateria base × v1 (CSV, JSONL, resumo, analisar.py, backup_linha_base/)
│   └── Experimentos/          piloto_A–D, lote_oficial_30seeds1 (1,5B)
├── RepoAvancado/              repositório git aninhado (72 KB), não rastreado
├── DOSSIE_TECNICO_ARTIGO.md, AUDITORIA_COMPLETA_PROJETO.md
└── Packages/, ProjectSettings/

D:\BACKUP MESTRADO UNITY\ (fora do projeto)
├── 1.AmostragemTestes/1.5b/   cópia do lote 1,5B (resumo idêntico ao do projeto [CALC])
├── 1.AmostragemTestes/3b/     ← ÚNICA cópia do lote 3B (protocolo, registros, CSVs)
├── APK/                       ScapeRoomV1…V8 (+ pastas de símbolos)
├── Auditoria_requisitos_2026-11-24.md, Extracao_para_artigo_2026-11-23.md
└── vários BACKUP_* e cópias do projeto
```

**Risco:** os dados do 3B existem só fora do repositório do projeto. [CÓDIGO]

**Inventário de ativos (fora de Samples):** 37 `.unity` (30 exemplos TMP, 4 recuperação, `teste`, `SampleScene`, outro TMP), 10 prefabs (7 do jogo), 45 materiais, 35 imagens, 0 modelos 3D importados (tudo com primitivas), **0 arquivos de áudio** (o `GerenciadorSom` sintetiza os sons quando não há clipe), 4 shadergraphs. [CALC]

**Possivelmente abandonados (não excluir sem decisão):** `DebugVRCursor.cs` (não está na cena; usa a classe `Input` antiga, que lança exceção com `activeInputHandler: 1`), `MonoBehavior.cs` (classes `OllamaRequest/OllamaResponse` não usadas), `GoalTrigger.cs` (removido da porta em execução por `DungeonGrid`), `TutorialInfo/`, `Readme.asset`, `teste.unity`, `_Recovery/`. [CÓDIGO]

## B.2 Configurações de build e XR

| Item | Valor | Evidência |
|---|---|---|
| Plataforma ativa | Android | MCP em 25/11 [EDITOR] |
| Backend / arquitetura | IL2CPP / ARM64 | [CÓDIGO] |
| SDK mínimo / alvo | 29 / automático (36 nos APKs) | ProjectSettings, manifesto do APK [CÓDIGO] |
| API gráfica | Vulkan (automático desligado) | [CÓDIGO] |
| Espaço de cor | Linear | [CÓDIGO] |
| HTTP sem TLS | `insecureHttpOption: 2` (sempre) | [CÓDIGO] |
| Permissão INTERNET | Presente nos APKs V5–V7 (Internet Access = Auto) | `aapt dump` [CÓDIGO] |
| `usesCleartextTraffic` | Ausente; UnityWebRequest usa libcurl nativa (presente no `libunity.so`) | [INFERIDO] que não bloqueia; não testado |
| XR Android | OpenXRLoader, `InitManagerOnStart = 1`, render mode 1 (Multiview/SPI), `latencyOptimization = 1` | [CÓDIGO] |
| Features OpenXR Android | Meta Quest Support, Foveated Rendering, Oculus Touch Controller Profile (demais desligados, inclusive Hand Tracking) | [CÓDIGO] |
| XR Standalone (PC) | Nenhum loader | [CÓDIGO] |
| Qualidade Android | Nível "Mobile": escala 0,8, MSAA 1, HDR off, 1 cascata, sombras suaves off, SRP Batcher, Forward | [CÓDIGO] |
| Foveação | `DesempenhoQuest` aplica nível 0,33 em execução | [CÓDIGO] |
| Taxa de quadros | Nada solicita 72/90/120 Hz | [CÓDIGO] |
| Identificador | `com.UnityTechnologies.com.unity.template.urpblank` (do template); produto "My project (2)" | [CÓDIGO] |
| Manifesto do APK | Declara `oculus.software.eye_tracking` (required) e permissão `EYE_TRACKING`, vindas da Foveated Rendering | [CÓDIGO]; efeito no Quest 2/3 [NÃO CONFIRMADO] |

**XR Hands** está instalado mas **não é usado**: o perfil Hand Tracking está desligado e nenhum script referencia a API de mãos. [CÓDIGO]

## B.3 Inventário de scripts

Uso em cena/prefab conferido pelo GUID do `.meta`. "Cena 1" = um componente na `SampleScene`.

### Núcleo da geração

| Script | Classe / tipo | Responsabilidade | Membros públicos principais | Uso | Estado |
|---|---|---|---|---|---|
| `OllamaMazeManager.cs` | MonoBehaviour (+ classes de dados serializáveis) | Comunicação com o Ollama; prompts; execução e avaliação das propostas; retentativa; fallback; condição aleatória pareada; aquecimento; relatório genérico | campos: `ollamaUrl`, `modelName`, `tempoLimiteTimeout`(120), `tempoLimiteWarmUp`(240), `tentativasIA`(2), `keepAlive`("15m"), `numCtx`(1024 na cena), `temperatura`(0,8), `charadaMaxTokens`(60), `charadaTimeout`(20), `forcarFallbackLocal`, `seedFixa`, `seedBase`(2026), `proporcaoLacos`(0,15), `relatorioMaxTokens`(150), `relatorioTemperatura`(0,7). Métodos: `SolicitarNovoLabirinto`, `SolicitarLabirintoComSeed`, `GerarFacil/Medio/Dificil`, `GerarProposta` (corrotina), `GerarPareado`, `CondicoesPareadas`, `AvaliarMatriz`, `WarmUpModel`, `RecarregarServidor`, `EnviarPromptGenerico`, propriedade `Gerando`; campo `estadoLimpoPorPedido` (só lote) | Cena 1 | Implementado [CÓDIGO][EDITOR] |
| `DungeonGrid.cs` | MonoBehaviour + struct `MazeConfig` | Constrói o labirinto 3D; fallback; porta, totem, teclado, alavanca, placas; becos para telemetria; prévia da maquete | `ConstruirComConfiguracao(MazeConfig)`, `ClearDungeon`, `GerarMapaFallback` (estático, puro), `MapaEmLinhas`, `CelulaDe`, `EhBecoSemSaida`, `TemPista`, `ContarBecosNoMapa`, `IsWalkable`, `GerarMatrizPrevia`, `CalcularSaidaPrevia`; propriedade `SenhaAtual` | Cena 1 | Implementado |
| `GeradorSenha.cs` | estática + `PuzzleSenha` | Senha e pistas lógicas; prompt e validação da frase narrativa | `Gerar(dificuldade, seed)`, `Atual`, `Definir`, `MontarPromptNarrativa`, `TentarAceitarNarrativa` | (estática) | Implementado |
| `ExperimentoGeracao.cs` | `MetricasMapa`, `RegistroTentativa`, `RegistroGeracao`, estática `LogGeracao` | Métricas de grafo e registro completo de cada geração (jogo e lote) | `MetricasMapa.Medir`, `LogGeracao.Salvar`, `AcrescentarCsv` | (estática) | Implementado |
| `ConfiguracaoServidor.cs` (25/11) | estática | Host, porta, modelo e recentes em PlayerPrefs `ollama_*`; validação de IPv4/host | `Ler`, `Gravar`, `Recentes`, `Separar`, `HostValido`, `PortaValida`, `UrlGerar` | (estática) | Implementado, não commitado [EDITOR] |
| `TesteConexaoOllama.cs` (25/11) | estática | `GET /` e `GET /api/tags`, timeout 5 s, mensagens por causa | `Verificar`, `Completo` | (estática) | Implementado, não commitado [EDITOR] |
| `PainelServidor.cs` (25/11) | MonoBehaviour | Painel VR: IP, porta, modelo, testar, salvar | (botões e textos) | Cena 1 | Implementado, não commitado [EDITOR] |

### Partida e jogabilidade

| Script | Responsabilidade | Membros públicos principais | Uso | Estado |
|---|---|---|---|---|
| `GameManager.cs` (singleton `Instance`) | Ciclo da partida, cronômetro do jogador, penalidade, vitória, retorno ao lobby, bloqueio de locomoção, posicionamento do jogador | `IniciarPartida`, `Vitoria`, `FinalizarPartida`, `RetornarLobby`, `AbandonarPartida`, `AplicarPenalidadeTempo`, `ProcurarChao` e `PosicionarJogador` (estáticos); propriedades `PartidaRodando`, `EmLabirinto`, `TempoDecorrido`; evento estático `AoPenalizar(float)` | Cena 1 | Implementado |
| `TelemetriaManager.cs` (singleton) | Métricas da partida, hesitação, becos, comentário final por IA com validação | `PrepararNovaPartida`, `RegistrarSeed`, `IniciarCronometro`, `PararCronometro`, `AbandonarPartida`, `FinalizarPartidaEEmitirRelatorio`, `Registrar*` (dica, penalidade, beco, erro, puxada, interação, origem) | Cena 1 | Implementado |
| `TelemetriaExportador.cs` | Grava `partidas.csv/.jsonl` | `Exportar(t, status)`, `Pasta` | (estática) | Implementado |
| `AuditoriaTextual.cs` | Confere números de comentários (regras fixas) | `Auditar`, `Registrar` | (estática) | Implementado |
| `TotemDicas.cs` | 4 dicas progressivas, +60 s | `Interagir`, `PedirDicaSenha`; campos `penalidadeSegundos`, `penalidadeFacilSegundos` (60/60) | Cena 1 (+ prefab TotemAjuda) | Implementado; sem limite de dicas; não registra interação |
| `KeypadController.cs` | Teclado da senha | `PressionarNumero`, `Apagar`, `Confirmar`, `ResetarTeclado` | Cena 1 (**componente desmarcado**, `m_Enabled: 0`; funciona porque os botões chamam os métodos) | Implementado |
| `AlavancaController.cs` | Alavanca com puxada física (XR Grab, agora pelo gatilho), LED, vibração, **seta de orientação** (26/11); abre **só a porta do labirinto** e mostra o aviso de porta aberta (26/11) | `Energizar`, `Resetar`, `Interagir`; propriedades `Energizada`, `Puxada`, `Segurada`; campos `mostrarSeta`, `corSeta`, `raioSeta`, `larguraSeta` | Cena 1 | Implementado |
| `DoorController.cs` | Gira a folha da porta | `AbrirPorta`, `EstaAberta` | prefab PortaMedieval | Implementado |
| `DoorExitTrigger.cs` | Vitória na soleira (só com porta aberta e partida rodando) | — | prefab | Implementado |
| `SaidaLabirinto.cs` | Encerra a telemetria ao cruzar a saída (só com partida rodando) | — | Cena 1 | Implementado |
| `GoalTrigger.cs` | Gatilho antigo de vitória | — | removido em execução | Obsoleto |
| `BotaoTotem.cs` | Totem de dificuldade (facil/medio/dificil) | `Interagir` | Cena 3 | Implementado |
| `TerminalConsole.cs` (singleton) | Terminal diegético (6 linhas) e relatório | `EscreverLog`, `MostrarRelatorio`, evento `MensagemEscrita` | Cena 1 | Implementado |
| `VisorTempoPulso.cs` | Cronômetro no controle esquerdo, alerta de penalidade | — | Cena 1 | Implementado |
| `HUDSegueCamera.cs` | HUD World Space que segue a cabeça | — | Cena 1 | Implementado |
| `MaqueteLabirintoController.cs`, `BotaoMaquete.cs` | Prévia em miniatura no lobby (fallback, isolada da partida) | `GerarMiniatura`, `LimparMiniatura` | Cena 1 / 2 | Implementado |
| `TutorialLobby.cs`, `PainelSegueOlhar.cs` | Tutorial de 6 páginas, bloqueio do jogo, acompanhamento do olhar | `Abrir`, `Fechar`, `MostrarPagina` | Cena 1 / 1 | Implementado [EDITOR] |
| `ConfiguracoesAcessibilidade.cs` (singleton, criado em `AfterSceneLoad`) + `PainelAcessibilidade.cs` + `LegendasAcessibilidade.cs` | Fonte, contraste, legendas, volumes, posição sentado/em pé; a caixa de legenda também exibe avisos obrigatórios (26/11) | `DefinirFonte`, `DefinirAltoContraste`, `DefinirLegendas`, `AjustarVolume*`, `DefinirPosicao`, `AjustarAlturaSentado`, `RestaurarPadroes`; evento `Mudou`; `LegendasAcessibilidade.MostrarAviso` (estático, 26/11) | Cena 1 / 1 / 1 | Implementado |
| `GerenciadorSom.cs` (singleton, criado sozinho) | Áudio 2D/3D com síntese de som; enum `TipoSom` (12 tipos) | `Tocar`, `TocarEm` | (criado em execução) | Implementado |
| `DesempenhoQuest.cs` | Foveação fixa 0,33 (criado em `AfterSceneLoad`) | — | (criado em execução) | Implementado; efeito [NÃO CONFIRMADO] |
| `FPSController.cs`, `PlayerInteractor.cs`, `EntradaCompat.cs` | Modo PC (teclado/mouse, ponteiro, teleporte em arco) | `Teleportar`, `BloquearMovimento`; interface **`IInteragivel`** (`Interagir()`) | Cena 2 (rig PC inativo) | Implementado |

### Ferramentas de Editor (não entram no build)
`BateriaLabirintos` (bateria em Play Mode, ouve o Console), `ExperimentoLote` (lote LLM × aleatório fora do Play Mode, McNemar e Wilson), `ConfigurarQuestVR` (configura rig, teleporte, alavanca, totem, botão Sair, HUD, desempenho), `CriarTutorialLobby`, `CriarMaqueteLobby`, `CriarPainelAcessibilidade`, `CriarPainelServidor`, `ModoTesteXR`. [CÓDIGO]

## B.4 Padrões e acoplamento

- **Singletons por `Instance` estático:** GameManager, TelemetriaManager, TerminalConsole, ConfiguracoesAcessibilidade, GerenciadorSom. [CÓDIGO]
- **Classes estáticas:** GeradorSenha, LogGeracao, TelemetriaExportador, AuditoriaTextual, ConfiguracaoServidor, TesteConexaoOllama, EntradaCompat. [CÓDIGO]
- **Interface:** `IInteragivel` (TotemDicas, AlavancaController, BotaoTotem, BotaoMaquete). [CÓDIGO]
- **Eventos/delegates:** `GameManager.AoPenalizar` (→ VisorTempoPulso), `TerminalConsole.MensagemEscrita` (→ LegendasAcessibilidade), `ConfiguracoesAcessibilidade.Mudou` (→ PainelAcessibilidade), `TMPro_EventManager.TEXT_CHANGED_EVENT`, UnityEvents dos botões e `selectEntered` do XRI; callbacks `Action<T>` nas corrotinas HTTP. [CÓDIGO]
- **Busca por cena:** uso frequente de `FindAnyObjectByType` (ex.: `BotaoTotem` → OllamaMazeManager; `TotemDicas` → DungeonGrid; `AlavancaController.AbrirPortas` → `DoorController` filhas do `DungeonGrid`, desde 26/11). [CÓDIGO]
- **Acoplamento circular de fato (não de compilação):** OllamaMazeManager ↔ TelemetriaManager (prepara partida / relatório usa `EnviarPromptGenerico`); DungeonGrid → GameManager (`IniciarPartida`) e GameManager → DungeonGrid (`ClearDungeon`). [CÓDIGO]
- **Herança:** só de `MonoBehaviour`/`EditorWindow`; não há hierarquia própria. [CÓDIGO]

## B.5 Fluxo de execução real

1. **Início da cena.** `ConfiguracoesAcessibilidade`, `GerenciadorSom` e `DesempenhoQuest` são criados (`RuntimeInitializeOnLoadMethod`). `OllamaMazeManager.Awake` aplica servidor gravado (PlayerPrefs); `Start` chama `WarmUpModel` (POST sem prompt, timeout 240 s). `TutorialLobby` abre após 0,5 s, uma vez por sessão, e bloqueia locomoção e interações. [CÓDIGO]
2. **Escolha.** `BotaoTotem.Interagir` (raio + gatilho do indicador desde 26/11, ou mouse) → `OllamaMazeManager.SolicitarNovoLabirinto(dificuldade)` → recusa se `Gerando`; senão `ProximaSeed` (contador em PlayerPrefs + `seedBase`) → `SolicitarLabirintoComSeed` → `TelemetriaManager.PrepararNovaPartida` e `RegistrarSeed` → corrotina `EnviarRequisicaoOllama`. [CÓDIGO]
3. **Verificação do servidor (25/11).** `TesteConexaoOllama.Verificar` (`GET /`, 5 s). Falhou → geração sem IA, desfecho `fallback_comunicacao`. [CÓDIGO][EDITOR]
4. **Proposta.** `GerarProposta`: `GeradorSenha.Gerar` → charada pela IA (`RotinaEnviarPrompt`, 20 s) → até 2 tentativas de mapa (`EnviarPedidoMapa`, 120 s) → `AvaliarMatriz` (Fácil) ou `AvaliarTuneis` + `CompletarEAvaliar` (Médio/Difícil). [CÓDIGO]
5. **Construção.** Aprovado → `ConstruirMapaAprovado` → `DungeonGrid.ConstruirComConfiguracao(MazeConfig{mapa})`. Senão → `GerarFallbackLocal` → mesmo método com `mapa = null` → `GerarMapaFallback(seed)`. Em ambos: `TelemetriaManager.RegistrarOrigemMapa` e `IniciarCronometro`. [CÓDIGO]
6. **Dentro do DungeonGrid.** `LimparLabirinto` → mapa → `GenerateDungeon` (piso, paredes, teto por célula) → `InstanciarMarcadores` (porta, fundo preto, totem, teclado, alavanca) → `GerarPistasNasParedes` → `TeleportarJogadorParaInicio` → `GameManager.IniciarPartida`. [CÓDIGO]
7. **Partida.** Placas → teclado (`Confirmar`) → `AlavancaController.Energizar` → puxada física (45°, no sentido da seta) → `AbrirPortas` (só a porta do labirinto; som `PortaAbrir`) + `LegendasAcessibilidade.MostrarAviso` → `DoorExitTrigger` (porta aberta e partida rodando) → `TelemetriaManager.FinalizarPartidaEEmitirRelatorio` (exporta "concluida", pede frase à IA) → `GameManager.Vitoria`. [CÓDIGO]
8. **Fim.** Botão Sair ou "Retornar ao Lobby" → `GameManager.RetornarLobby` → `TelemetriaManager.AbandonarPartida` (exporta "abandonada" se ainda rodava) → `ClearDungeon` → alavanca resetada → jogador no lobby. `LogGeracao.Salvar` grava cada geração ao fim da construção. [CÓDIGO]

## B.6 Comunicação, tipos de chamada e falhas

| De → Para | Mecanismo | Síncrono? |
|---|---|---|
| Controles XR → objetos | XRI (`selectEntered`, UI por `TrackedDeviceGraphicRaycaster` + `XRUIInputModule`). Desde 26/11, Select e UI Press usam o **mesmo gatilho do indicador** nos dois controles; Activate sem ligação | Eventos |
| Totem/teclado/alavanca → gerenciadores | Chamada direta (`FindAnyObjectByType`, singletons) | Síncrono |
| OllamaMazeManager → Ollama | `UnityWebRequest` POST/GET em corrotinas | Assíncrono (não bloqueia o quadro) |
| OllamaMazeManager → DungeonGrid | `ConstruirComConfiguracao`, chamada direta | Síncrono, ~250 `Instantiate` num quadro |
| GameManager → Visor | evento `AoPenalizar` | Evento |
| Telemetria → disco | `File.AppendAllText` | Síncrono (pequeno) |

**Tratamento de erros:** timeouts por requisição (mapa/relatório 120 s, charada 20 s, aquecimento 240 s, verificação 5 s); erro HTTP de protocolo nos túneis permite a 2ª tentativa; falha de comunicação vai ao fallback sem repetir; exceções de disco viram aviso. O pior caso de espera no lobby **com servidor alcançável mas lento** é 20 + 2 × 120 s; com servidor inalcançável, ~5 s (desde 25/11). [CÓDIGO][EDITOR]

---

# PARTE C — INTELIGÊNCIA ARTIFICIAL

## C.1 Requisições

| Chamada | Corpo | Opções | Timeout |
|---|---|---|---|
| Aquecimento | `{model, stream:false, keep_alive, options:{num_ctx}}`, sem prompt | — | 240 s |
| Charada | `{model, prompt, stream:false, keep_alive, options}` | `num_predict` 60, temperatura 0,9, `num_ctx` 1024, `seed` = seed | 20 s |
| Mapa Fácil | + `format:"json"` | `num_predict` 500, temperatura 0,8, `seed` = seed + t×7919 | 120 s |
| Mapa Médio/Difícil | + `format:"json"` | `num_predict` 220/300, temperatura 0,9 | 120 s |
| Relatório final | sem `format` | `num_predict` 150, temperatura 0,7, `seed` = seed + 500009 | 120 s |
| Verificação | `GET /` e `GET /api/tags` | — | 5 s |

Resposta lida com `JsonUtility` (`response`, `done`, `done_reason`, `error`, `total_duration`, `load_duration`, `eval_count`). `done_reason = "length"` torna a resposta inválida. Só `stream:false`. [CÓDIGO]

## C.2 Prompts

Literais em `DOSSIE_TECNICO_ARTIGO.md` §2.2 (inalterados desde 22/11). Resumo:
- **Fácil (7×7):** molde com bordas e pilares `1`, salas `0` e 12 passagens `?`; pede trocar 8–9 `?` por `0`, JSON `{"mapa":[7 strings]}`. Estratégia anti-erro: o modelo só decide passagens.
- **Médio/Difícil:** pede *N* túneis de *a–b* letras em F/E/D, "diferentes, com F, alternando reta e curva", orientação do nível, "código de variação {seed}-{tentativa}", e um exemplo JSON com dois túneis **sorteados pela seed**. Na 2ª tentativa, acrescenta "ATENÇÃO, sua resposta anterior foi rejeitada: {correção}". Túneis iguais aos exemplos são descartados.
- **Charada:** uma frase sem números, tema sorteado entre 6, com exemplo.
- **Relatório:** uma frase ≤ 22 palavras sobre o "destaque" escolhido pelo C#, com exemplo de outro assunto.

## C.3 Dimensões e o que a dificuldade muda

| | Fácil | Médio | Difícil |
|---|---|---|---|
| Matriz / salas | 7×7 / 9 | 9×9 / 16 | 11×11 / 25 |
| Representação pedida | matriz `?` | 8 túneis de 3–6 letras | 10 túneis de 6–8 letras |
| Laços da IA | 1 | 1 | 2 |
| Filtro de qualidade | **não** | cobertura ≥ 0,65; becos ≥ 4; bifurcações ≥ 2 | cobertura ≥ 0,65; becos ≥ 6; bifurcações ≥ 4 |
| `num_predict` | 500 | 220 | 300 |
| Senha (relações) | ± 1–3 | ± 1–5, dobro | + complemento de 10, soma e diferença não adjacentes |
| Tempo de referência do comentário | 90 s | 150 s | 240 s |
| Penalidade de dica | 60 s | 60 s | 60 s |
| Iluminação | igual (o campo `luzAmbiente` é ignorado) | igual | igual |
| Limite de tempo | nenhum | nenhum | nenhum |

[CÓDIGO]. A dificuldade **estrutural efetiva** só é medida pelas métricas de grafo (C.8); não há medição de dificuldade percebida.

## C.4 Execução dos túneis (Médio/Difícil)

Grade de salas *r×r* (r = 4 ou 5). Início na sala 0 olhando para o sul. F mantém, E/D giram 90°. Letra para sala nova abre passagem; para sala já escavada vira laço até o limite, senão é ignorada; fora da grade é ignorada. **Ancoragem:** cada túnel após o primeiro nasce duas salas antes do fim da ordem de escavação (recuando até uma sala com vizinha livre). Esta regra é do C#, não do modelo. [CÓDIGO]

## C.5 Validação, em ordem

`CompletarEAvaliar` (Médio/Difícil):
1. **Complemento por união-busca** (`Raiz` com compressão de caminho): liga as salas não alcançadas com candidatas embaralhadas por `seed+tentativa`; conta `completadasCS`.
2. **Métricas:** graus, becos (grau 1), bifurcações (grau ≥ 3), caminho entrada→saída por **BFS**, retas, corredores de ponta a ponta, cobertura = passagens de árvore da IA / (salas − 1).
3. **Critérios (o primeiro violado define o motivo):** 0) < 3 túneis legíveis → `formato`; 1) cobertura < 0,65 → `dependência do C#`; 2) distintos × 2 < recebidos → `túneis repetidos`; 3) fração horizontal fora de [0,30; 0,70] → `desequilíbrio`; 4) corredores de ponta a ponta > r/2 → `corredores retos`; 5) becos < mínimo; 6) bifurcações < mínimo.
4. **Conectividade por BFS nas células** (`ConfirmarConectividade`): saída alcançável e todo o chão alcançado.

`AvaliarMatriz` (Fácil): rejeita vazio, sem JSON, cortado, linhas/colunas erradas, < max(2, salas/3) = 3 passagens; aproveita as propostas por união-busca (embaralhadas pela seed), mantém até 1 laço, completa e confirma por BFS. Qualquer caractere diferente de `0` vira parede. [CÓDIGO]

`DungeonGrid.GerarMapaPelaIA` ainda força `(1,1)` e `(n−2,n−2)` como chão (redundante após a validação). [CÓDIGO]

## C.6 Retentativa e fallback

```
pedido T1 → [falha de comunicação] → fallback (sem repetir)
         → resposta → avaliação → aprovada → construção
                                 → rejeitada → T2 (correção do critério violado, nova seed e exemplos)
                                              → aprovada → construção
                                              → rejeitada ou falha → fallback
```
No Fácil, a T2 repete o prompt sem correção. Erro HTTP de protocolo (ex.: 500 por JSON cortado) nos túneis conta como resposta inválida e permite a T2. [CÓDIGO]

**Fallback (`DungeonGrid.GerarMapaFallback`, função pura da seed):** `CarveMaze` recursivo a partir de (1,1), direções embaralhadas por Fisher–Yates com `System.Random(seed)`, passo de 2 células abrindo a parede intermediária → árvore geradora (conexa e acíclica por construção); depois `AdicionarRotasAlternativas` abre uma parede em células com ≥ 3 paredes, com chance 0,40 (cria laços e reduz becos). **Não passa pelo filtro de qualidade.** Tempo medido ~0,1 s na bateria. [CÓDIGO][DADOS]

## C.7 Divisão de responsabilidades

| Decisão | Modelo | C# |
|---|---|---|
| Direções, curvas, comprimentos e quantidade de túneis | ✔ | |
| Onde cada túnel começa (ancoragem) | | ✔ |
| Conexões que faltam | | ✔ (união-busca) |
| Aceitação | | ✔ (filtro + BFS) |
| Labirinto quando rejeitado | | ✔ (fallback) |
| Senha e pistas | | ✔ |
| Texto da charada / do comentário | ✔ (redige) | ✔ (valida, texto local se falhar) |

**Contribuição técnica defensável** (ver G.3): o protocolo de *medir* a contribuição do modelo sob o mesmo filtro que linhas de base aleatórias, com registro da proposta bruta, do candidato completado e do mapa final. **Não defensável** com os dados atuais: que o modelo gere labirintos melhores ou mais aproveitáveis que o acaso (F.3).

## C.8 Métricas estruturais (`MetricasMapa.Medir`)

Sobre o grafo de salas (células ímpares): conectado, saída alcançável, salas alcançáveis, componentes, passagens H/V, caminho mínimo em salas (BFS), becos (grau 1, com e sem extremos), bifurcações (grau ≥ 3), laços (passagens − salas + componentes), maior reta. A ferramenta da bateria acrescenta caminho em células, decisões no caminho mínimo, profundidade dos becos e salas fora do caminho. [CÓDIGO]

---

# PARTE D — GAMEPLAY E REALIDADE VIRTUAL

## D.1 Mecânicas

| Mecânica | Componente | Regras e feedback | Dificuldade | Estado |
|---|---|---|---|---|
| Escolha do nível | `BotaoTotem` | 3 totens; afunda, som; recusa se já gerando | define n | [CÓDIGO][EDITOR] |
| Locomoção | XRI Starter Assets | analógico esquerdo contínuo (2,5 m/s), teleporte no direito, giro em passos de 45°; `Jump` e `Climb` presentes no prefab; **vinheta de conforto só no movimento contínuo** (26/11) | — | [CÓDIGO][EDITOR]; conforto [NÃO CONFIRMADO] |
| Controles | XRI Default Input Actions | **gatilho do indicador** para tudo (telas, totens, miniatura, alavanca), igual nas duas mãos; botão lateral (grip) sem função de interação (26/11) | — | [CÓDIGO][EDITOR]; físico [NÃO CONFIRMADO] |
| Placas | `DungeonGrid.GerarPistasNasParedes` | charada perto da entrada + 1 pista por dígito, em células com parede, posição pela seed | relações por nível | [CÓDIGO][EDITOR] |
| Teclado | `KeypadController` | até 6 caracteres; vazio não conta erro; bloqueado durante "ERRO" (1,2 s); acerto mostra "OK" e energiza a alavanca | — | [CÓDIGO][EDITOR] |
| Alavanca | `AlavancaController` | gatilho e puxada de 45° em sentido único (limiar 0,97), vibração; sem energia volta e conta; **seta em arco** indica o sentido e pulsa quando energizada (26/11) | — | [CÓDIGO][EDITOR]; ergonomia [NÃO CONFIRMADO] |
| Porta e vitória | `DoorController`, `DoorExitTrigger` | abre por `Quaternion.Slerp` com som de porta de pedra; **aviso "A porta de saída foi aberta!" por 3,5 s** (26/11); só a porta do labirinto abre; vitória na soleira com porta aberta e partida rodando; bloqueia locomoção | — | [CÓDIGO][EDITOR] |
| Totem de dicas | `TotemDicas` | 1º dígito → 2º → penúltimo → senha; +60 s cada; debounce 0,5 s; nada após a vitória; **sem limite durante a partida**; rótulo "DICA" em duas faces (26/11) | igual nos 3 | [CÓDIGO][EDITOR] |
| Cronômetro | `GameManager` + `VisorTempoPulso` | soma tempo real + penalidades; visor no controle esquerdo; HUD só no PC | — | [CÓDIGO][EDITOR] |
| Abandono | botão "SAIR DA PARTIDA" (controle esquerdo) | retorna ao lobby, exporta "abandonada" | — | [CÓDIGO][EDITOR] |
| Tutorial | `TutorialLobby` | 6 páginas; bloqueia locomoção e interações; reabre pela placa; textos de controle atualizados para o gatilho único (26/11) | — | [CÓDIGO][EDITOR]; Quest [NÃO CONFIRMADO] |
| Acessibilidade | `ConfiguracoesAcessibilidade` | fonte ×1/1,25/1,5, alto contraste, legendas, volumes, sentado/em pé | — | [CÓDIGO]; sem avaliação com usuários |
| Servidor IA | `PainelServidor` | IP/porta/modelo, testar, salvar, recentes | — | [CÓDIGO][EDITOR] |
| Maquete | `MaqueteLabirintoController` | prévia de fallback na mesa do lobby, título "MINIATURA DO LABIRINTO" (26/11) | — | [CÓDIGO][EDITOR] |
| Condição de falha / limite de tempo | — | — | — | **[NÃO IMPLEMENTADO]** |
| Som de colisão | — | — | — | **[NÃO IMPLEMENTADO]** |
| Mãos (hand tracking) | — | — | — | **[NÃO IMPLEMENTADO]** |
| DDA | — | a dificuldade é escolhida pelo jogador | — | **[NÃO IMPLEMENTADO]** |

## D.2 Estado da RV por nível de evidência

| Nível | Situação |
|---|---|
| 1. Implementado no Unity | Rig XR Origin (Starter Assets), Near-Far e Poke Interactors, teleporte, alavanca com Grab, UI por raio, visor, botão Sair; desde 26/11: gatilho único, vinheta de conforto, seta da alavanca [CÓDIGO] |
| 2. Executado no Editor | Sim, com XR Device Simulator e chamadas por script [EDITOR] |
| 3. Compilado para Android | Sim, APKs V1–V8; as mudanças de 26/11 **ainda não** [CÓDIGO] |
| 4. Instalado no dispositivo | [NÃO CONFIRMADO] |
| 5. Testado no dispositivo | [NÃO CONFIRMADO] |
| 6. Validado em uso real | [NÃO IMPLEMENTADO] |

## D.3 IA no Quest

- O Ollama roda **no PC**; o headset standalone não executa o modelo. [CÓDIGO]
- Até o V7, o APK continha `127.0.0.1:11434` → no Quest seria o próprio headset → fallback em toda partida. [CÓDIGO]
- O V8 (25/11) contém o painel: digitando o IP do PC na mesma rede Wi-Fi, a geração usa a IA. Alternativa por cabo: `adb reverse tcp:11434 tcp:11434` e `127.0.0.1`. [CÓDIGO]
- O PC atual responde em `http://172.16.133.109:11434/` (Wi-Fi, perfil Private); regras de Firewall "Ollama Quest 3" (Any) e "Ollama LAN 11434" (Private). [ambiente, 25/11]
- **Não há geração prévia nem modelo embarcado.** Sem servidor, toda partida usa o fallback. [CÓDIGO]

---

# PARTE E — TELEMETRIA

## E.1 Eventos e variáveis da partida (`TelemetriaManager`)

| Variável | Tipo / unidade | Origem e momento | Cálculo |
|---|---|---|---|
| `dificuldadeAtual` | string | `PrepararNovaPartida` | nível pedido |
| `tempoTotalSegundos` | float, s | `Update` com cronômetro ativo | soma de `Time.deltaTime` da construção ao fim (sem penalidades) |
| `penalidadeTotalSegundos` | float, s | `GameManager.AplicarPenalidadeTempo` | soma das penalidades |
| `tempoParadoSegundos` (hesitação) | float, s | `Update` | velocidade horizontal do objeto jogador (XR Origin) < 0,6 m/s, fora de 6 s após teclado/alavanca |
| `dicasUsadas` | int | `TotemDicas` | dicas aceitas |
| `becosSemSaidaVisitados` | int | `ConferirBecos` por célula da câmera | becos distintos visitados |
| `entradasEmBecos` | int | idem | entradas com repetição |
| `becosVisitadosComPista` | int | idem | becos distintos com placa |
| `becosNoMapa` | int | `IniciarCronometro` | estrutura do mapa |
| `errosCharada` | int | `KeypadController.Confirmar` | senhas erradas (não vazias) |
| `puxadasSemEnergia` | int | `AlavancaController` | puxadas antes da senha |
| `origemMapa` / `origemCharada` | string | OllamaMazeManager | "IA" ou "fallback local" / "IA" ou "local" |
| `seedAtual`, `idPartida` | int, string | `RegistrarSeed` | seed; data_hora_ms_seed |

[CÓDIGO]

## E.2 Arquivos (`Application.persistentDataPath/Telemetria/`)

| Arquivo | Granularidade | Conteúdo |
|---|---|---|
| `partidas.csv` / `.jsonl` | partida (concluída ou abandonada) | 18 colunas: dataHora, status, dificuldade, tempoReal, dicas, penalidade, tempoComPenalidade, hesitação, becos, errosSenha, puxadasSemEnergia, origemMapa, origemCharada, idPartida, seed, entradasEmBecos, becosVisitadosComPista, becosNoMapa |
| `geracoes.csv` / `.jsonl` | geração | condição, seed, modelo, temperatura, num_ctx, tentativas, desfecho, tempos (geração, descontado, charada), passagens pedidas/solicitadas/abertas/completadas, cobertura, motivo, métricas bruto/candidato/final, senha, pistas, charada, propostas e mapas |
| `tentativas.csv` | tentativa | seed do pedido, HTTP, tempos HTTP/Ollama/carga, tokens, doneReason, erro, contagens, motivo, correção, prompt, resposta bruta |
| `comentarios.csv` / `.jsonl` | partida concluída | fatos, resposta bruta, motivo de rejeição, texto exibido, auditoria numérica (FIEL / ALUCINACAO_NUMERICA / SEM_NUMEROS / SEM_RESPOSTA) |

Ligação: `geracoes.idGeracao = partidas.idPartida`. Mudança de cabeçalho renomeia o CSV antigo. PC: `C:\Users\<usuário>\AppData\LocalLow\Emanuel\My project (2)\Telemetria\` (vazia em 25/11). Quest: `/sdcard/Android/data/com.UnityTechnologies.com.unity.template.urpblank/files/Telemetria/` [NÃO CONFIRMADO no headset]. [CÓDIGO]

## E.3 Análises possíveis

| Com os dados existentes | Exigiria novas variáveis ou coleta |
|---|---|
| Taxa de aprovação T1/T2 e fallback por nível e modelo | Identificador anônimo de participante |
| Tempo de geração (descontada a carga) e de charada | Questionários (SUS, NASA-TLX, SSQ, IPQ) |
| Motivos de rejeição; estrutura bruto × candidato × final | Dificuldade percebida |
| Comparação LLM × aleatório pareada por seed | FPS e tempo de quadro no Quest |
| Por partida: tempo, erros, dicas, hesitação, becos, origem do mapa | Configurações de acessibilidade usadas na partida |
| Relação estrutura do mapa ↔ desempenho (via `idPartida`) — **só com partidas reais** | Servidor usado (IP/hardware) por geração |
| Fidelidade numérica dos comentários da IA | Espera percebida no lobby (o tempo existe em `geracoes.csv`, mas sem relato) |

---

# PARTE F — EXPERIMENTOS

## F.1 Campanhas (não somar entre si)

| Campanha | Data | Ferramenta | Modo | Amostra | Hardware | Código |
|---|---|---|---|---|---|---|
| Execuções E1–E5 | out/2026 | manual | Play | 5 | AMD Phenom II X4 B95, 12 GB, Ollama 0.40.3 [DOC] | antigo (esqueleto `?` em todos os níveis) |
| Bateria base × v1 | 22/11 | `BateriaLabirintos` (Play Mode, fluxo real do jogo) | modelo mantido na memória | 86 (Fácil 3+3; Médio 20+20; Difícil 20+20) | "só CPU", RAM livre 380–810 MB de 8 GB [DOC: notas do autor]; máquina [NÃO CONFIRMADO] — compatível com o Acer i7-10510U de 8 GB [INFERIDO] | `backup_linha_base/` e `OllamaMazeManager_final.cs` |
| Pilotos A–D | 23/11 | `ExperimentoLote` | A,B sem e C,D com estado limpo | 2–3 seeds × nível | i5-8500, 32 GB, Quadro P620 [DADOS] | atual |
| Lote 1,5B | 23/11 20:10–20:35 | `ExperimentoLote` | estado limpo (descarrega o modelo antes de cada pedido e desconta a carga) | 30 seeds × 3 níveis × condições = 240 registros | idem | atual |
| Lote 3B | 24/11 13:18–13:46 | `ExperimentoLote` | idem | 240 registros | idem | atual (`modelName = qwen2.5:3b`) |

Seeds dos lotes: 10007 + i × 7907, i = 0..29, iguais nos três níveis e nos dois modelos. [DADOS]

## F.2 Desenho do lote pareado

- **Variáveis independentes:** condição (LLM, `aleatorio_posicoes`, `aleatorio_letras`), nível, modelo (entre lotes).
- **Pareamento:** mesma seed, mesmo número máximo de tentativas, mesmo filtro, mesma seed de complemento do C#. `aleatorio_posicoes` sorteia **k = passagens que o LLM abriu** (no Fácil, as que propôs); `aleatorio_letras` mantém os túneis e tamanhos do LLM e sorteia F/E/D. Portanto **as linhas de base dependem do modelo** e não são idênticas entre os lotes 1,5B e 3B.
- **Inválidos:** par sem k (proposta ilegível) → `parValido = 0`; 1 par por nível em `aleatorio_posicoes` no Médio e no Difícil (29 pares válidos).
- **Variáveis dependentes:** aprovação na T1 (principal), aceito após até 2 tentativas, tempo, métricas estruturais.
- **Estatística:** IC 95% de Wilson; McNemar exato bilateral nos pares discordantes. Sem correção para comparações múltiplas.
- **Reprodutibilidade:** com estado limpo, as propostas do LLM se repetiram 9/9 (C×D e C×lote); sem estado limpo, 3/6 (A×B). [DADOS][CALC]

## F.3 Resultados

### Aprovação na T1 e aceitação final (n = 30 por célula) [DADOS]

| Nível | Condição | T1 1,5B [IC95%] | Aceito 1,5B | T1 3B [IC95%] | Aceito 3B |
|---|---|---|---|---|---|
| Fácil | LLM | 30 (1,000 [0,886; 1]) | 30 | 30 (1,000 [0,886; 1]) | 30 |
| Fácil | aleatório posições | 30 | 30 | 30 | 30 |
| Médio | LLM | 7 (0,233 [0,118; 0,409]) | 12 | 15 (0,500 [0,332; 0,668]) | 23 |
| Médio | aleatório posições | 12 (0,400) | 24 | 15 (0,500) | 27 |
| Médio | aleatório letras | 9 (0,300) | 20 | 15 (0,500) | 23 |
| Difícil | LLM | 6 (0,200 [0,095; 0,373]) | 16 | 21 (0,700 [0,521; 0,833]) | 24 |
| Difícil | aleatório posições | 15 (0,500) | 26 | 18 (0,600) | 29 |
| Difícil | aleatório letras | 20 (0,667) | 25 | 23 (0,767) | 29 |

O Fácil não tem filtro de qualidade: 100% é esperado e não informa sobre o modelo.

### McNemar exato (pares discordantes: só LLM × só aleatório)

| Nível | Linha de base | 1,5B T1 | 1,5B aceito [CALC] | 3B T1 | 3B aceito [CALC] |
|---|---|---|---|---|---|
| Médio | posições | 2×7, p = 0,180 | 0×12, **p = 0,00049** | 7×7, p = 1 | 1×5, p = 0,219 |
| Médio | letras | 5×7, p = 0,774 | 3×11, p = 0,057 | 6×6, p = 1 | 6×6, p = 1 |
| Difícil | posições | 3×12, **p = 0,035** | 0×9, **p = 0,0039** | 8×5, p = 0,581 | 0×5, p = 0,0625 |
| Difícil | letras | 1×15, **p = 0,00052** | 2×11, **p = 0,022** | 5×7, p = 0,774 | 0×5, p = 0,0625 |

### 1,5B × 3B (LLM, mesmas seeds) [CALC]

| Nível | T1: só 1,5B × só 3B | Aceito: só 1,5B × só 3B |
|---|---|---|
| Médio | 3×11, p = 0,057 | 3×14, **p = 0,013** |
| Difícil | 2×17, **p = 0,00073** | 3×11, p = 0,057 |

### Tempo de geração do LLM, descontada a carga (s) [CALC]

| Nível | 1,5B média ± dp (mediana; mín–máx) | 3B média ± dp (mediana; mín–máx) |
|---|---|---|
| Fácil | 3,684 ± 0,368 (3,684; 3,003–4,430) | 6,004 ± 0,549 (5,886; 5,628–8,635) |
| Médio | 4,236 ± 1,863 (4,176; 1,613–12,445) | 5,140 ± 1,875 (5,114; 2,724–8,430) |
| Difícil | 8,913 ± 4,193 (8,479; 2,600–21,906) | 7,102 ± 2,742 (5,818; 4,305–12,833) |

Os aleatórios levam < 0,2 ms. Charada: ~6 s por partida no 1,5B (com carga no estado limpo). Carga a frio registrada na bateria: 45,1 s; uma carga de 127,3 s foi vista no Console em 22/11, sem arquivo. [DADOS]

### Motivos de rejeição do LLM (tentativas)

| Motivo | 1,5B Médio | 1,5B Difícil | 3B Médio | 3B Difícil |
|---|---|---|---|---|
| dependência do C# (cobertura) | 21 | 7 | 5 | 2 |
| corredores retos | 12 | 7 | 9 | 4 |
| túneis repetidos | 4 | 12 | 4 | 5 |
| poucos becos | 1 | 9 | 3 | 3 |
| formato | 2 | 3 | 1 | 1 |
| desequilíbrio | 1 | 0 | 0 | 0 |

### Estrutura do mapa final, médias, LLM [CALC]

| Métrica | 1,5B Médio | 3B Médio | 1,5B Difícil | 3B Difícil |
|---|---|---|---|---|
| Becos (sem extremos) | 2,133 | 3,267 | 3,767 | 4,967 |
| Bifurcações | 3,167 | 4,033 | 5,567 | 7,000 |
| Caminho mínimo (salas) | 7,933 | 7,867 | 11,067 | 10,600 |
| Laços | 1,100 | 0,933 | 1,700 | 1,800 |

Em todos os 960 registros dos lotes e nas 86 gerações da bateria, todas as salas eram alcançáveis e a saída acessível. Respostas HTTP do mapa: 100% código 200 nos dois lotes. Charadas aceitas: 90/90 em cada lote. [DADOS]

### Bateria de 22/11 (detalhes no dossiê §5)
Médio base: T1 6/20, fallback 9/20; v1 (revertido) 7/20, 7/20. Difícil base: 3/20, 12/20; **v1 (adotado) 8/20, 9/20**. McNemar (aceito): Médio p = 0,754; Difícil p = 0,375. Rejeições por repetição no Difícil: 13 → 3. [DADOS][CALC]

## F.4 Interpretação

**Sustentável:**
1. A arquitetura sempre entregou um labirinto conexo e jogável, com ou sem modelo (validade estrutural garantida pelo C#).
2. Com o filtro adotado, o 1,5B foi aprovado na T1 em 23% (Médio) e 20% (Difícil) das seeds; o 3B em 50% e 70%.
3. Com o 1,5B, as propostas foram aprovadas **menos** que as linhas de base aleatórias no Difícil (T1) e no Médio e Difícil após a segunda tentativa.
4. Com o 3B, não houve diferença detectável em relação às linhas de base na T1.
5. O 3B superou o 1,5B na T1 do Difícil (p = 0,00073) e na aceitação do Médio (p = 0,013).
6. A geração local custa ~4–9 s por mapa (+ ~6 s de charada), fora a carga do modelo.

**Não sustentável:** que o LLM gere labirintos melhores, mais diversos, mais difíceis ou mais divertidos que o acaso; equivalência entre LLM e acaso (ausência de diferença ≠ equivalência com n = 30); qualquer afirmação sobre jogadores, conforto, FPS ou funcionamento no Quest.

**Dimensões que não devem ser confundidas:** validade estrutural (garantida), aprovação no filtro (medida), diversidade (medida só na bateria, por Hamming/Jaccard), dificuldade estrutural (métricas de grafo), dificuldade percebida, qualidade percebida e desempenho do jogador (não medidos).

## F.5 Limitações experimentais
- Filtro definido pelo autor, sem validação externa; ele mede o mapa **após** o complemento do C#.
- "Túneis repetidos" não se aplica a `aleatorio_posicoes` (vantagem dessa condição).
- Linhas de base dependem do k de cada modelo.
- Uma execução por seed; estado limpo ≠ uso real no jogo (modelo mantido na memória).
- Um computador, uma família de modelos, prompts em português, quantização Q4_K_M.
- Sem correção para múltiplas comparações (≥ 12 testes por lote).
- Perfil v1 do Difícil escolhido e avaliado nas mesmas 20 seeds da bateria.
- Uso de GPU pelo Ollama nos lotes não registrado; versão do Ollama nos lotes não registrada.

---

# PARTE G — PESQUISA ACADÊMICA

## G.1 Problema, lacuna e questões
- **Problema:** usar um LLM pequeno, local e sem ajuste fino como gerador procedural em tempo de execução, sem confiar nele para a integridade do conteúdo.
- **Lacuna potencial (a sustentar com correlatos):** os trabalhos citados geram níveis com modelos ajustados a um jogo [1], [2] ou comerciais fora da execução [4]; nenhum mede a contribuição de um modelo pequeno local **contra linhas de base aleatórias sob o mesmo validador**. Ponto pedido explicitamente pelo professor.
- **QP1:** que fração das propostas de LLMs de 1,5B e 3B passa num filtro estrutural explícito? **QP2:** essa fração supera geradores aleatórios pareados sob o mesmo filtro? **QP3:** qual o custo de tempo da geração local?
- **Hipótese possível (já testada):** H1 "o LLM é aprovado com mais frequência que o aleatório" — **refutada para o 1,5B, não confirmada para o 3B**.

## G.2 Objetivos
- **Geral:** desenvolver e avaliar uma arquitetura híbrida LLM local + validação determinística para gerar labirintos de um Escape Room em RV.
- **Específicos:** (a) projetar representações (esqueleto e túneis) e o filtro; (b) medir aprovação, tempo e estrutura com 1,5B e 3B; (c) comparar com linhas de base aleatórias pareadas; (d) integrar ao jogo em RV com telemetria. Objetivos ligados a jogadores (imersão, DDA) **não** têm sustentação atual.

## G.3 Contribuições
| Tipo | Contribuição | Condição para afirmar |
|---|---|---|
| Técnica | Arquitetura em que o modelo só propõe e o C# completa, filtra e substitui, com garantia de conectividade | Já sustentada [CÓDIGO][DADOS] |
| Técnica | Representação por túneis relativos (F/E/D) com ancoragem e limite de laços | Descrever a ancoragem como regra do C# |
| Metodológica | Protocolo pareado com duas linhas de base aleatórias, estado limpo e registro bruto/candidato/final | Sustentada [DADOS] |
| Empírica (resultado negativo) | Sob este filtro, 1,5B não supera o acaso e 3B não difere dele | Sustentada, com as limitações F.5 |
| Integração | Jogo em RV com telemetria e painel de servidor | **Somente após teste no Quest** |

## G.4 Materiais e Métodos (o que separar)
- **Desenvolvimento:** versões, arquitetura, prompts, filtro (Partes B e C).
- **Testes funcionais (Editor):** fluxo, falha de servidor, penalidade, tutorial, painel. Não são experimentos.
- **Experimento:** lotes de 23/11 e 24/11 (F.2), hardware do `protocolo.json`, 30 seeds, McNemar e Wilson. A bateria de 22/11 é desenvolvimento do perfil, não avaliação final.

## G.5 Trabalhos relacionados (do artigo; não há outras referências nos arquivos do projeto)
[1] Sudhakaran et al., MarioGPT, NeurIPS 36, 2023. [2] Sudhakaran et al., Prompt-Guided Level Generation, GECCO '23 Companion, pp. 179–182. [3] Jennings et al., Runtime Behavior Generation, UIST '24, doi 10.1145/3654777.3676358. [4] Xu & Verbrugge, Database-Driven Framework for 3D Level Generation with LLMs, AIIDE 21(1), 2025, pp. 367–376, doi 10.1609/aiide.v21i1.36840. [5] Shi & Chen, Constructive Primitives for Real-Time DDA in Super Mario Bros, IEEE ToG 10(2), 2018. [6] Schubert, Friedmann & Regenbrecht, The Experience of Presence (IPQ), Presence 10(3), 2001. [7] Santarnecchi et al., Minevra, IEEE TVCG 31(5), 2025. [8] Shukla et al., SketchTo3DGen, VRST 2025. [DOC]

- **Classificação Qualis:** [NÃO CONFIRMADO] nesta auditoria (não verificada).
- **Discrepância:** a Tabela I do artigo associa "GROMIT"/grafos de cena e "Escape Room 205 mecânicas" ao trabalho [3] (Jennings et al., UIST '24). **Conferir na fonte original** antes de manter; não confirmei.
- **Lacunas apontadas pelo professor:** faltam referências do Qwen2.5 e do Ollama, de LLMs locais em jogos, de Wilson e de McNemar; cada correlato precisa de "o que faz, como avalia, o que não sustenta"; usar 3 correlatos.

## G.6 Situação do artigo
O PDF de 25/11 09:26 (`1__Artigo_CII_Emanuel_Floriano (1).pdf`) tem título, resumo e contribuições novos, mas o corpo ainda é o da A2.3 (desktop, esqueleto `?`, Tabela II E1–E5, 120 s de penalidade, Phenom II). Segundo o dossiê de continuidade, o LaTeX no Overleaf já foi além (RFs novos, tabelas de aprovação, McNemar e tempo, 11 páginas). **A versão de referência é o Overleaf**, que não foi acessado nesta auditoria. [DOC]

---

# PARTE H — DIAGRAMAS (Mermaid)

Todos refletem o código atual; nenhuma ligação inventada.

## H.1 Arquitetura geral
```mermaid
flowchart LR
  J[Jogador + controles Quest] -->|XRI: raio, grip, UI| U[Unity: SampleScene]
  subgraph U[Aplicação Unity]
    BT[BotaoTotem] --> OMM[OllamaMazeManager]
    PS[PainelServidor] --> CS[ConfiguracaoServidor]
    CS --> OMM
    OMM --> GS[GeradorSenha]
    OMM -->|MazeConfig| DG[DungeonGrid]
    DG --> GM[GameManager]
    KP[KeypadController] --> AL[AlavancaController] --> DC[DoorController]
    DE[DoorExitTrigger] --> TM[TelemetriaManager]
    DE --> GM
    TD[TotemDicas] --> GM
    GM -->|AoPenalizar| VT[VisorTempoPulso]
    TM --> TE[TelemetriaExportador]
    OMM --> LG[LogGeracao]
    TM --> AT[AuditoriaTextual]
  end
  OMM <-->|HTTP JSON: /api/generate, /, /api/tags| OL[Ollama no PC]
  OL --> M[(qwen2.5:1.5b)]
  TE --> F[(CSV/JSONL em persistentDataPath)]
  LG --> F
  AT --> F
```

## H.2 Componentes
```mermaid
flowchart TB
  subgraph Geracao
    OMM[OllamaMazeManager]; GS[GeradorSenha]; MET[MetricasMapa/LogGeracao]; TCO[TesteConexaoOllama]; CFG[ConfiguracaoServidor]
  end
  subgraph Construcao
    DG[DungeonGrid]
  end
  subgraph Partida
    GM[GameManager]; KP[KeypadController]; AL[AlavancaController]; DC[DoorController]; DE[DoorExitTrigger]; SL[SaidaLabirinto]; TD[TotemDicas]
  end
  subgraph Telemetria
    TM[TelemetriaManager]; TE[TelemetriaExportador]; AT[AuditoriaTextual]
  end
  subgraph Interface
    TC[TerminalConsole]; VT[VisorTempoPulso]; HUD[HUDSegueCamera]; TL[TutorialLobby]; PA[PainelAcessibilidade]; PS[PainelServidor]
  end
  OMM --> DG; OMM --> TM; OMM --> TC; OMM --> TCO; OMM --> CFG; OMM --> MET
  DG --> GM; GM --> TM; KP --> AL; AL --> DC; DE --> TM; DE --> GM; SL --> TM; TD --> GM; TD --> TM
  TM --> OMM
```

## H.3 Classes (principais)
```mermaid
classDiagram
  class OllamaMazeManager{+string ollamaUrl +string modelName +int tempoLimiteTimeout +int tempoLimiteWarmUp +int numCtx +bool Gerando +SolicitarNovoLabirinto(d) +GerarProposta(d,seed,usarIA,comCharada,fim) +GerarPareado(cond,llm) +WarmUpModel() +RecarregarServidor() +EnviarPromptGenerico(p,cb,seed)}
  class DungeonGrid{+string SenhaAtual +ConstruirComConfiguracao(MazeConfig) +ClearDungeon() +GerarMapaFallback(w,h,seed)$ +EhBecoSemSaida(c) +ContarBecosNoMapa()}
  class MazeConfig{<<struct>> largura altura luzAmbiente seed senha mapa}
  class GameManager{+Instance$ +PartidaRodando +EmLabirinto +TempoDecorrido +AoPenalizar$ +IniciarPartida() +Vitoria() +RetornarLobby() +AplicarPenalidadeTempo(s)}
  class TelemetriaManager{+Instance$ +PrepararNovaPartida(d) +IniciarCronometro() +FinalizarPartidaEEmitirRelatorio() +AbandonarPartida() +Registrar*()}
  class GeradorSenha{<<static>> +Gerar(d,seed) PuzzleSenha +TentarAceitarNarrativa()}
  class IInteragivel{<<interface>> +Interagir()}
  class RegistroGeracao; class RegistroTentativa; class MetricasMapa
  OllamaMazeManager --> DungeonGrid
  OllamaMazeManager ..> MazeConfig
  OllamaMazeManager --> GeradorSenha
  OllamaMazeManager --> RegistroGeracao
  RegistroGeracao "1" o-- "1..2" RegistroTentativa
  RegistroGeracao --> MetricasMapa
  DungeonGrid --> GameManager
  TelemetriaManager --> OllamaMazeManager
  TotemDicas ..|> IInteragivel
  AlavancaController ..|> IInteragivel
  BotaoTotem ..|> IInteragivel
```

## H.4 Sequência da geração
```mermaid
sequenceDiagram
  actor J as Jogador
  participant BT as BotaoTotem
  participant O as OllamaMazeManager
  participant T as TelemetriaManager
  participant L as Ollama
  participant D as DungeonGrid
  participant G as GameManager
  J->>BT: aciona totem
  BT->>O: SolicitarNovoLabirinto(nivel)
  O->>T: PrepararNovaPartida, RegistrarSeed
  O->>L: GET / (5 s)
  alt sem resposta
    O->>D: ConstruirComConfiguracao(mapa=null)
  else ok
    O->>L: POST charada (20 s)
    loop até 2 tentativas
      O->>L: POST mapa (120 s)
      L-->>O: JSON
      O->>O: executar, completar (union-find), filtrar, BFS
    end
    alt aprovado
      O->>D: ConstruirComConfiguracao(mapa)
    else rejeitado ou falha
      O->>D: ConstruirComConfiguracao(mapa=null)
    end
  end
  D->>G: IniciarPartida()
  O->>T: RegistrarOrigemMapa, IniciarCronometro
  O->>O: LogGeracao.Salvar
```

## H.5 Atividades da partida
```mermaid
flowchart TD
  A[Abrir app] --> B[Aquecer modelo] --> C{Tutorial já mostrado?}
  C -- não --> D[Tutorial 6 páginas] --> E
  C -- sim --> E[Lobby]
  E --> F[Escolher nível] --> G[Gerar e construir] --> H[Explorar e ler pistas]
  H --> I{Dica?} -- sim --> I2[+60 s] --> H
  I -- não --> K[Digitar senha] --> L{Correta?}
  L -- não --> L2[erro +1] --> H
  L -- sim --> M[Alavanca energizada] --> N[Puxar] --> O[Porta abre] --> P[Cruzar soleira] --> Q[Vitória + exportação + comentário] --> R[Retornar] --> E
  H -. botão Sair .-> S[Abandonar + exportação] --> E
```

## H.6 Estados do jogo
```mermaid
stateDiagram-v2
  [*] --> Lobby
  Lobby --> Tutorial: 1ª vez na sessão
  Tutorial --> Lobby: Entendi
  Lobby --> Gerando: totem
  Gerando --> EmPartida: construção (IA ou fallback)
  EmPartida --> SenhaCorreta: teclado OK
  SenhaCorreta --> PortaAberta: alavanca puxada
  PortaAberta --> Vitoria: soleira
  EmPartida --> Lobby: Sair (abandonada)
  SenhaCorreta --> Lobby: Sair
  PortaAberta --> Lobby: Sair
  Vitoria --> Lobby: Retornar
```
Não existe estado de derrota/tempo esgotado.

## H.7 Comunicação com o Ollama
```mermaid
flowchart TD
  S[Início da geração] --> V{GET / responde em 5 s?}
  V -- não --> FB[fallback_comunicacao]
  V -- sim --> C[POST charada] --> CA{frase válida?}
  CA -- sim --> CI[charada IA] --> T1
  CA -- não --> CL[charada local] --> T1
  T1[POST mapa, tentativa t] --> R{resultado HTTP}
  R -- conexão/timeout --> FB
  R -- erro HTTP túneis --> AV
  R -- 200 --> AV[avaliação]
  AV -- aprovado --> OK[construir mapa da IA]
  AV -- rejeitado e t=1 --> T1
  AV -- rejeitado e t=2 --> FR[fallback_rejeicao]
```

## H.8 Validação e fallback
```mermaid
flowchart TD
  P[Resposta] --> X{≥3 túneis legíveis?}
  X -- não --> REJ[formato]
  X -- sim --> E[Executar letras + ancoragem + laços] --> U[Completar por union-find]
  U --> C1{cobertura ≥ 0,65?} -- não --> R1[dependência do C#]
  C1 -- sim --> C2{distintos×2 ≥ recebidos?} -- não --> R2[repetidos]
  C2 -- sim --> C3{0,30 ≤ H ≤ 0,70?} -- não --> R3[desequilíbrio]
  C3 -- sim --> C4{retas ponta a ponta ≤ r/2?} -- não --> R4[corredores]
  C4 -- sim --> C5{becos ≥ mín?} -- não --> R5[poucos becos]
  C5 -- sim --> C6{bifurcações ≥ mín?} -- não --> R6[poucas bifurcações]
  C6 -- sim --> B{BFS: tudo conectado?} -- sim --> OK[aprovado]
  B -- não --> R7[falha interna]
  R1 & R2 & R3 & R4 & R5 & R6 & R7 & REJ --> T2{há 2ª tentativa?}
  T2 -- sim --> RET[reenviar com correção]
  T2 -- não --> FB[CarveMaze(seed) + 40% de aberturas em becos]
```

## H.9 Telemetria
```mermaid
flowchart LR
  KP[Teclado] -->|erro, interação| TM
  AL[Alavanca] -->|puxada sem energia, interação| TM
  TD[Totem] -->|dica| TM
  GM[GameManager] -->|penalidade| TM
  CAM[Câmera/XR Origin] -->|posição por quadro| TM[TelemetriaManager]
  OMM[OllamaMazeManager] -->|seed, origem do mapa e da charada| TM
  TM -->|fim/abandono| TE[TelemetriaExportador] --> P[(partidas.csv/jsonl)]
  OMM --> LG[LogGeracao] --> GE[(geracoes.csv/jsonl, tentativas.csv)]
  TM -->|comentário| AT[AuditoriaTextual] --> CO[(comentarios.csv/jsonl)]
```

## H.10 Implantação
```mermaid
flowchart LR
  subgraph PC[Notebook Windows]
    OL[Ollama 0.40.x :11434, OLLAMA_HOST=0.0.0.0] --> MD[(qwen2.5:1.5b GGUF Q4_K_M)]
    UE[Unity Editor 6000.5.10f1 — desenvolvimento, lotes]
  end
  subgraph HMD[Meta Quest - Android 10+, OpenXR]
    APK[APK IL2CPP ARM64] --> TEL[(Telemetria em /sdcard/Android/data/...)]
  end
  APK -- HTTP Wi-Fi: IP digitado no painel --> OL
  APK -. alternativa USB: adb reverse + 127.0.0.1 .-> OL
  UE -- 127.0.0.1 --> OL
```
A ligação APK → Ollama está **implementada, não testada no headset**.

---

# PARTE I — MATRIZES DE RASTREABILIDADE

## I.1 Funcionalidades

| Funcionalidade | Implementação | Arquivo/Método | Teste existente | Evidência | Estado |
|---|---|---|---|---|---|
| Escolha de nível | 3 totens | `BotaoTotem.DispararAcao` → `OllamaMazeManager.SolicitarNovoLabirinto` | Editor | Auditoria 24/11 | Implementado |
| Proposta do LLM | Fácil matriz; Médio/Difícil túneis | `GerarProposta`, `MontarPrompt`, `MontarPromptTuneis` | Lotes | `registros.jsonl` | Implementado |
| Validação + 2ª tentativa | filtro em ordem + correção | `AvaliarTuneis`, `CompletarEAvaliar`, `AvaliarMatriz` | Lotes, bateria | CSVs | Implementado |
| Fallback | CarveMaze + rotas alternativas | `DungeonGrid.GerarMapaFallback` | Lotes, Editor | `desfecho` | Implementado |
| Verificação rápida do servidor | GET / | `TesteConexaoOllama.Verificar` | Editor 25/11 | geração em 5 s, `fallback_comunicacao` | Implementado, não commitado |
| Servidor configurável no VR | painel | `PainelServidor`, `ConfiguracaoServidor` | Editor 25/11 | testes do painel | Implementado; **Quest não testado** |
| Construção 3D | prefabs por célula | `DungeonGrid.GenerateDungeon`, `InstanciarMarcadores` | Editor | auditoria 24/11 | Implementado |
| Senha e pistas | cadeia lógica em C# | `GeradorSenha.Gerar`, `GerarPistasNasParedes` | Editor | — | Implementado |
| Teclado | entrada e erro | `KeypadController.Confirmar` | Editor | auditoria 24/11 | Implementado |
| Alavanca | grab pelo gatilho + LED + vibração + seta | `AlavancaController`, `CriarSeta` | Editor (por script) | sentido da seta conferido; imagem | Implementado; físico não testado |
| Vitória | soleira com porta aberta | `DoorExitTrigger.Conferir` | Editor | — | Implementado |
| Aviso e som da porta | legenda forçada + só a porta do labirinto | `AlavancaController.AbrirPortas`, `AvisarPortaAberta`, `LegendasAcessibilidade.MostrarAviso` | Editor 26/11 | aviso exibido e ocultado; som na posição da porta | Implementado; Quest não testado |
| Gatilho único | Select no gatilho, Activate sem ligação | `XRI Default Input Actions.inputactions` | Editor 26/11 (ligações) | 8 ligações conferidas em execução | Implementado; gatilho físico não testado |
| Vinheta de conforto | TunnelingVignette ligada ao movimento contínuo | `Main Camera/TunnelingVignette` | Editor 26/11 (entrada simulada) | abertura 1,0 → 0,7 → 1,0 | Implementado; conforto não avaliado |
| Rótulos | "DICA" no totem; "MINIATURA DO LABIRINTO" | `TotemAjuda.prefab`, `SampleScene` | Editor 26/11 | imagens | Implementado |
| Dicas e penalidade | 4 níveis, +60 s | `TotemDicas.PedirDicaSenha`, `GameManager.AplicarPenalidadeTempo` | Editor | +60 s confirmado | Implementado; sem limite |
| Abandono | botão Sair | `GameManager.RetornarLobby` | Editor | — | Implementado |
| Telemetria da partida | 18 colunas | `TelemetriaExportador.Exportar` | Editor | linha de teste (apagada) | Implementado |
| Registro de gerações | geracoes/tentativas | `LogGeracao.Salvar` | Editor, lotes | CSVs | Implementado |
| Comentário final + auditoria | IA validada | `TelemetriaManager.ExibirRelatorioNoTerminal`, `AuditoriaTextual` | Editor | — | Implementado; sem avaliação |
| Tutorial | 6 páginas (textos de controle atualizados em 26/11) | `TutorialLobby` | Editor | — | Implementado; Quest não testado |
| Acessibilidade | 6 opções | `ConfiguracoesAcessibilidade` | Editor | — | Implementado |
| Visor de pulso | canvas no controle | `VisorTempoPulso` | Editor | — | Implementado |
| RV no headset | OpenXR | ProjectSettings, XR | — | APKs | **Não testado** |
| DDA | — | — | — | — | Não implementado |
| Limite de tempo / derrota | — | — | — | — | Não implementado |
| Som de colisão | — | — | — | — | Não implementado |

## I.2 Objetivos científicos

| Objetivo | Funcionalidade | Variável/Métrica | Evidência experimental | Lacuna |
|---|---|---|---|---|
| Medir aproveitamento das propostas | filtro + registro | `aprovadoT1`, `desfecho`, motivos | lotes 1,5B e 3B | só 2 modelos, 1 máquina |
| Medir contribuição do LLM | condições pareadas | McNemar T1 e final | lotes | linhas de base dependem do k do modelo; múltiplas comparações |
| Medir custo de tempo | cronometria | `tempoGeracaoMs`, `tempoCharadaMs` | lotes | espera percebida no Quest não medida |
| Garantir jogabilidade | união-busca + BFS + fallback | `final_conectado`, `saidaAlcancavel` | 100% nos lotes e na bateria | — |
| Caracterizar estrutura | MetricasMapa | becos, bifurcações, caminho | lotes, bateria | sem relação com dificuldade percebida |
| Viabilidade em RV | build Quest + painel | FPS, latência, conforto | **nenhuma** | teste no headset |
| Uso dos dados pelos desenvolvedores | telemetria | partidas/geracoes/comentarios | só testes de desenvolvimento | sem coleta real |

---

# PARTE J — PENDÊNCIAS E PRÓXIMOS PASSOS

## Críticas
1. **Executar o APK V8 no Quest** com o painel apontando para o PC: registrar geração por IA, tempo de espera, FPS e uma partida completa (vídeo + `partidas.csv` do headset). Sem isso, retirar "executado no Meta Quest" do artigo.
2. **Commitar** o estado atual (painel, teste de conexão, ProjectSettings e as melhorias de 26/11) e citar o hash. **Gerar um APK novo (V9)**: o V8 não contém as mudanças de 26/11.
2a. **No Quest (V9):** gatilho nas duas mãos em teclado, totens, miniatura e alavanca, sem conflito entre tela e objeto; grip sem efeito; seta visível e no sentido certo; aviso legível e som vindo da porta; vinheta ao andar e ausente no teleporte; "DICA" legível; FPS com a vinheta.
3. **Copiar o lote 3B para dentro do projeto** (`ResultadosTestes/Experimentos/`) e versioná-lo.
4. **Corrigir no artigo:** hardware dos lotes (i5-8500/32 GB/P620), faixa de tempo por modelo, remoção de tudo que é da PoC desktop (se ainda presente no Overleaf).

## Importantes
5. Registrar a versão do Ollama e o uso de GPU dos lotes (ou declarar ausência).
6. Corrigir no artigo/limitações: linhas de base dependem do k; "túneis repetidos" não se aplica a posições; sem correção para múltiplas comparações.
7. Conferir na fonte o conteúdo da Tabela I atribuído a [3] (GROMIT, 205 mecânicas).
8. Acrescentar referências do Qwen2.5, Ollama, Wilson e McNemar e reduzir a 3 correlatos com "o que não sustenta".
9. Telemetria: registrar interação no totem; limitar dicas a 4 (ou declarar); registrar servidor usado por geração.

## Melhorias
10. Trocar identificador do pacote e nome do produto.
11. Definir taxa de quadros alvo (72/90 Hz) e medi-la.
12. Remover/arquivar `DebugVRCursor`, `MonoBehavior.cs`, `GoalTrigger`, `teste.unity`, `_Recovery` (com decisão do autor).
13. Avaliar `eye_tracking` obrigatório no manifesto (vem da Foveated Rendering).

## Trabalhos futuros (com relevância científica)
- Ablação da ancoragem dos túneis (efeito no caminho mínimo e na aprovação).
- Repetir o lote com mais modelos/tamanhos e mais seeds; análise com correção (Holm).
- Estudo com participantes no Quest: tempo, erros, dicas, hesitação × estrutura do mapa; SSQ e SUS; IA × fallback às cegas.
- Medir espera percebida e efeito no fluxo da sessão.

## Sequência recomendada para o artigo
1. Fixar a versão (commit + V8) → 2. Teste mínimo no Quest → 3. Revisar Materiais e Métodos com F.1–F.2 e hardware correto → 4. Resultados com as tabelas F.3 (incluindo os testes após 2 tentativas e 1,5B × 3B) → 5. Discussão com F.4/F.5 → 6. Correlatos e referências → 7. Requisitos e tabela de estágio alinhados à I.1.

---

# VERIFICAÇÃO DE COBERTURA

**Investigado:** estrutura de pastas e ativos; ProjectSettings, manifest e lock; XR/OpenXR; manifestos dos APKs V5–V8; todos os 80 scripts (uso em cena por GUID; leitura integral dos de geração, partida e telemetria; leitura parcial dos de interface e ferramentas); cena (componentes e valores serializados via MCP e YAML); histórico Git (28 commits); ResultadosTestes (bateria, pilotos, lote 1,5B) e `1.AmostragemTestes` (1,5B, 3B); artigo PDF de 25/11 e backup; parecer do professor (A2.3); notas `AJUSTES VR GAME.txt`; auditorias e extrações anteriores; servidor Ollama da máquina atual.

**Encontrado e não presente em documentos anteriores:** lote 3B e comparação 1,5B × 3B; testes de aceitação final; painel de servidor e verificação rápida; conflitos de hardware; estado parcialmente atualizado do PDF; APK V8 com o painel.

**Atualização de 26/11:** conferidos por leitura e execução no Editor os arquivos alterados nesta data (arquivo de ações do XRI, `AlavancaController`, `LegendasAcessibilidade`, `TotemAjuda.prefab`, cena, `CriarMaqueteLobby`, `CriarTutorialLobby`). Sem confirmação: gatilho físico, legibilidade do aviso e da seta, conforto e custo da vinheta no headset.

**Sem confirmação:** execução no Quest (qualquer nível); efeito da foveação e do `eye_tracking`; cleartext no APK; máquina da bateria de 22/11; versão do Ollama e uso de GPU nos lotes; conteúdo atual do Overleaf; classificação Qualis das referências; atribuição de GROMIT a [3]; legibilidade e conforto em VR; conteúdo do `Storyboard de Escape Room VR – Figma Makev2.pdf` (não lido); repositório `RepoAvancado` (não inspecionado além do tamanho).

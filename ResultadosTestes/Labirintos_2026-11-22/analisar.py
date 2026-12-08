# Análise dos resultados reais (geracoes.jsonl produzido pela ferramenta de Editor).
# Uso: python analisar.py [prefixo_rotulo ...]
import json, sys, itertools, collections, statistics as st, re, os

AQUI = os.path.dirname(os.path.abspath(__file__))
L = [json.loads(l) for l in open(os.path.join(AQUI, "geracoes.jsonl"), encoding="utf-8")]

def m(v): return st.mean(v) if v else float("nan")

def arestas(g):
    mp = g["mapa"]; n = len(mp); r = (n - 1) // 2; e = set()
    for j in range(r):
        for i in range(r):
            if i + 1 < r and mp[2*j+1][2*i+2] == "0": e.add((j*r+i, j*r+i+1))
            if j + 1 < r and mp[2*j+2][2*i+1] == "0": e.add((j*r+i, (j+1)*r+i))
    return e

def resumo(grupo, nome):
    G = [g for g in L if any(g["rotulo"].startswith(p) for p in grupo)]
    if not G: return None
    N = len(G)
    t1 = sum(1 for g in G if g["origem"] == "IA_t1"); t2 = sum(1 for g in G if g["origem"] == "IA_t2")
    fb = sum(1 for g in G if g["origem"] == "fallback")
    ia = [g for g in G if g["origem"].startswith("IA")]
    def usada(g):
        t = next((t for t in g["tentativas"] if t["aprovado"]), None)
        if t: return t
        # Fácil (matriz): números vêm do relatório "IA propôs X ... Unity completou Y."
        txt = " ".join(g["logs"]); c = re.search(r"Unity completou (\d+)", txt)
        return {"completadasCS": int(c.group(1)) if c else 0, "cobertura": float("nan"), "letrasIgnoradas": 0}
    tent = [t for g in G for t in g["tentativas"]]
    motivos = collections.Counter(re.sub(r"\(.*", "", t["motivo"]).strip() for t in tent if not t["aprovado"])
    # diversidade: Hamming entre mapas finais e Jaccard das ligações (todas as gerações e só as da IA)
    def div(S):
        if len(S) < 2: return (float("nan"),) * 4
        hs, js, iguais = [], [], 0
        for a, b in itertools.combinations(S, 2):
            n = len(a["mapa"]); d = sum(x != y for ra, rb in zip(a["mapa"], b["mapa"]) for x, y in zip(ra, rb))
            hs.append(d / (n*n)); ea, eb = arestas(a), arestas(b)
            js.append(1 - len(ea & eb) / len(ea | eb)); iguais += d == 0
        return m(hs), min(hs), m(js), iguais
    dAll, dIA = div(G), div(ia)
    # túneis mais frequentes nas respostas brutas
    tun = collections.Counter()
    for t in tent:
        tun.update(re.findall(r'"([FEDfed]{1,12})"', t.get("respostaBruta", "")))
    comp = [len(x) for t in tent for x in re.findall(r'"([FEDfed]{1,12})"', t.get("respostaBruta", ""))]
    http1 = [g["tentativas"][0]["tempoHttp"] for g in G if g["tentativas"]]
    http2 = [g["tentativas"][1]["tempoHttp"] for g in G if len(g["tentativas"]) > 1]
    corr_ok = sum(1 for g in G if len(g["tentativas"]) > 1 and g["tentativas"][1]["aprovado"])
    corr_n = sum(1 for g in G if len(g["tentativas"]) > 1)
    R = collections.OrderedDict()
    R["Gerações executadas"] = N
    R["Aprovação na 1ª tentativa"] = f"{t1} ({t1/N:.0%})"
    R["Aprovação na 2ª tentativa"] = f"{t2} ({t2/N:.0%})"
    R["Fallback"] = f"{fb} ({fb/N:.0%})"
    R["Eficácia da correção (2ª aprovada / 2ª enviada)"] = f"{corr_ok}/{corr_n}"
    R["Média de correções do C# (aprovadas)"] = f"{m([usada(g)['completadasCS'] for g in ia]):.1f}"
    R["Cobertura média da IA (aprovadas)"] = f"{m([usada(g)['cobertura'] for g in ia]):.0%}"
    R["Letras ignoradas (média, aprovadas)"] = f"{m([usada(g)['letrasIgnoradas'] for g in ia]):.1f}"
    for k, rot in (("becosExcetoExtremos", "becos sem saída"), ("bifurcacoes", "bifurcações"), ("caminhoSalas", "caminho mínimo (salas)"),
                   ("caminhoCelulas", "caminho mínimo (células)"), ("bifurcacoesNoCaminho", "decisões no caminho mínimo"),
                   ("profundidadeMediaBecos", "profundidade média dos becos"), ("caminhosAlternativos", "caminhos alternativos"),
                   ("retasLongas", "retas ≥3 ligações"), ("salasForaDoCaminho", "salas fora do caminho")):
        R[f"Média de {rot} — IA"] = f"{m([g[k] for g in ia]):.1f}"
        R[f"Média de {rot} — fallback"] = f"{m([g[k] for g in G if g['origem']=='fallback']):.1f}"
    R["Proporção H média (IA)"] = f"{m([g['proporcaoH'] for g in ia]):.2f}"
    R["Salas acessíveis (mín, todas)"] = f"{min(g['salasAcessiveis'] for g in G)}/{G[0]['salas']}"
    R["Diversidade Hamming média — todas / só IA"] = f"{dAll[0]:.1%} / {dIA[0]:.1%}"
    R["Diferença Jaccard das ligações — todas / só IA"] = f"{dAll[2]:.0%} / {dIA[2]:.0%}"
    R["Par mais parecido (Hamming mín.) / matrizes idênticas"] = f"{dAll[1]:.1%} / {dAll[3]}"
    R["Tempo narrativa (média)"] = f"{m([g['tempoNarrativa'] for g in G]):.1f}s"
    R["Tempo HTTP 1ª tentativa (média; máx)"] = f"{m(http1):.1f}s; {max(http1):.1f}s"
    R["Tempo HTTP 2ª tentativa (média; máx)"] = f"{m(http2):.1f}s; {max(http2):.1f}s" if http2 else "-"
    R["Tempo total da geração (média; máx)"] = f"{m([g['tempoTotal'] for g in G]):.1f}s; {max(g['tempoTotal'] for g in G):.1f}s"
    fbt = [g["tempoFallback"] for g in G if g["origem"] == "fallback"]
    R["Tempo do fallback (média)"] = f"{m(fbt)*1000:.0f} ms" if fbt else "-"
    R["Erros de JSON/formato (gerações)"] = sum(1 for g in G if g["erroJson"] or any(t["motivo"].startswith("formato") for t in g["tentativas"]))
    R["Motivos de rejeição (tentativas)"] = dict(motivos)
    R["Comprimento médio dos túneis escritos"] = f"{m(comp):.2f} letras (pedido {'4–7' if nome=='Difícil' else '3–6'})"
    R["Túneis mais frequentes"] = tun.most_common(6)
    return R

if __name__ == "__main__":
    grupos = sys.argv[1:] or ["base_facil", "base_medio", "base_dificil"]
    saida = {}
    for p in grupos:
        R = resumo([p], p)
        saida[p] = R
        print("=" * 20, p)
        for k, v in R.items(): print(f"{k}: {v}")
    json.dump(saida, open(os.path.join(AQUI, "resumo_" + "_".join(grupos) + ".json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

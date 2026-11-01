#!/usr/bin/env python3
"""Gera as figuras do TR-04 (Módulo 4 - Filtros). Uso: python3 gerar_figuras.py [pasta_saida]"""
import os
import subprocess
import sys
import textwrap

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import FancyBboxPatch, Rectangle, Circle

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "png")
os.makedirs(OUT, exist_ok=True)

FONT = "DejaVu Sans"
AMBAR, AMBAR_B = "#FFE699", "#BF9000"
CINZA, CINZA_B = "#E7E6E6", "#7F7F7F"
AZUL, AZUL_B = "#4472C4", "#2F528F"
AZUL_C = "#DAE3F3"
VERDE, VERDE_B = "#E2F0D9", "#548235"
VERM, VERM_B = "#F8D7DA", "#C00000"

GV_HEAD = f'''
  graph [fontname="{FONT}", fontsize=11, bgcolor="white", dpi=200, pad=0.25];
  node  [fontname="{FONT}", fontsize=10, style="filled,rounded", shape=box, fillcolor="{CINZA}", color="{CINZA_B}", margin="0.12,0.07"];
  edge  [fontname="{FONT}", fontsize=9, color="#404040"];
'''


def dot(nome, corpo, rankdir="TB", extra=""):
    src = f'digraph G {{\n  rankdir={rankdir};\n{GV_HEAD}\n{extra}\n{corpo}\n}}\n'
    gv = os.path.join(OUT, nome + ".gv")
    png = os.path.join(OUT, nome + ".png")
    with open(gv, "w", encoding="utf-8") as f:
        f.write(src)
    subprocess.run(["dot", "-Tpng", gv, "-o", png], check=True)
    os.remove(gv)
    print("ok", nome)


def m4(label):
    return f'label="{label}", fillcolor="{AMBAR}", color="{AMBAR_B}", penwidth=1.6'


def azul(label):
    return f'label="{label}", fillcolor="{AZUL}", color="{AZUL_B}", fontcolor="white"'


# ---------------------------------------------------------------- Fig 1.1.1
def fig_escopo():
    corpo = f'''
  subgraph cluster_se {{ label="Subestação de energia"; fontcolor="{VERDE_B}"; color="{VERDE_B}"; style="dashed"; fontsize=11;
    m1 [label="Módulo 1:\\nMUs (medição contínua)\\n1a hardware / 1b mockup"];
    m2 [label="Módulo 2:\\nIdentificação curto-circuito\\ne funções de proteção (50/51)"];
    m4 [{m4("Módulo 4:\\nFiltragem de parâmetros\\ne eventos em tempo real")}];
    m6 [label="Módulo 6:\\nChaves (atuador)"];
    sw1 [shape=ellipse, {azul("SWITCH")}];
    m1 -> sw1 [dir=both]; m2 -> sw1 [dir=both]; m4 -> sw1 [dir=both, penwidth=1.6]; m6 -> sw1 [dir=both];
  }}
  m3 [label="Módulo 3:\\nSupervisório\\n(monitoramento visual)"];
  subgraph cluster_cid {{ label="Cidade Uberlândia"; fontcolor="{VERDE_B}"; color="{VERDE_B}"; style="dashed"; fontsize=11;
    sw2 [shape=ellipse, {azul("SWITCH")}];
    m5a [label="Módulo 5a:\\nCEP para causas raízes"];
    m5b [label="Módulo 5b:\\nGerador de eventos (mockup)"];
    m5a -> sw2 [dir=both]; m5b -> sw2 [dir=both];
  }}
  sw1 -> m3 [dir=both]; m3 -> sw2 [dir=both];
'''
    dot("fig_1_1_1_escopo", corpo, rankdir="LR")


# ---------------------------------------------------------------- Fig 1.1.2
def fig_cenario_se():
    corpo = f'''
  subgraph cluster_est {{ label="Nível de estação (Station level)"; style="rounded,filled"; fillcolor="#F2F2F2"; color="{CINZA_B}";
    m3 [label="Módulo 3\\nSupervisório (SCADA/HMI)"];
    m4 [{m4("Módulo 4\\nFiltros em tempo real")}];
  }}
  bus1 [shape=box, style="filled", fillcolor="{VERDE_B}", fontcolor="white", label="Barramento de estação (Station bus) — TCP: 5300 (Módulo 3), 5400 (Módulo 4)", width=7.4];
  subgraph cluster_baia {{ label="Nível de baia (Bay level)"; style="rounded,filled"; fillcolor="#F2F2F2"; color="{CINZA_B}";
    m2 [label="Módulo 2\\nIED de proteção (F50/F51)"];
  }}
  bus2 [shape=box, style="filled", fillcolor="#C55A11", fontcolor="white", label="Barramento de processo (Process bus) — TCP: 5100 (MUs), 5200 (Módulo 2), 5600 (Módulo 6)", width=7.4];
  subgraph cluster_proc {{ label="Nível de processo (Process level)"; style="rounded,filled"; fillcolor="#F2F2F2"; color="{CINZA_B}";
    m1a [label="Módulo 1\\nMU 1"]; m1b [label="Módulo 1\\nMU 2 ... MU 10"]; m6 [label="Módulo 6\\nIED de chave (disjuntor)"];
  }}
  eq [shape=box, style="filled", fillcolor="white", color="{CINZA_B}", label="Equipamento do pátio (TCs, disjuntores, transformador)"];
  m3 -> bus1 [dir=both]; m4 -> bus1 [dir=both, penwidth=1.6];
  bus1 -> m2 [dir=both]; m2 -> bus2 [dir=both];
  bus2 -> m1a [dir=both]; bus2 -> m1b [dir=both]; bus2 -> m6 [dir=both];
  m1a -> eq [style=dashed, arrowhead=none]; m1b -> eq [style=dashed, arrowhead=none]; m6 -> eq [style=dashed, arrowhead=none];
'''
    dot("fig_1_1_2_cenario_se", corpo, rankdir="TB")


# ---------------------------------------------------------------- Fig 1.2.1
def fig_blocos():
    corpo = f'''
  rede [shape=box, style="filled", fillcolor="#A6A6A6", color="{CINZA_B}", label="Rede ethernet", width=2.6, height=0.4];
  subgraph cluster_m4 {{ label="Módulo 4 — principais elementos de projeto"; style="rounded"; color="{AMBAR_B}"; fontsize=11;
    rec [{m4("Receptor TCP\\n(porta 5400)\\n1 thread por conexão")}];
    dec [label="Decodificador e\\nvalidador NDJSON\\n(cabeçalho comum)"];
    dis [label="Distribuidor\\n(por tipo de pacote)"];
    con [{m4("Condições 1..N\\n1 thread por condição\\nfila própria")}];
    sai [{m4("Emissor do Módulo 3\\n104/1, relatório 104/2\\ne heartbeat 1/1")}];
    cnt [label="Contadores locais\\n(total, por IED,\\npor condição, por tipo)"];
    ger [label="Gerência de condições\\n(parser, validação,\\ninferência de tipos)"];
    gui [label="Interface gráfica\\n(Windows Forms)"];
    sup [label="Supervisão (watchdog)\\n3 s sem pacote =\\nemissor perdido"];
    rec -> dec -> dis -> con -> sai;
    dec -> cnt [style=dashed]; con -> cnt [style=dashed];
    ger -> con [label="cria / pausa /\\nremove", fontsize=8]; ger -> dis [label="vetor de\\ncondições", fontsize=8];
    gui -> ger; cnt -> gui [label="snapshot\\n500 ms", fontsize=8];
    sup -> rec [dir=both, style=dashed];
  }}
  m3 [label="Módulo 3\\n(porta 5300)", width=1.1];
  rede -> rec [label="99/1, 99/2, 101/1,\\n101/2, 102/1, 102/10,\\n102/11, 1/1", fontsize=8];
  sai -> m3 [label="104/1, 104/2 e 1/1", fontsize=8];
  cnt -> sai [style=dashed, label="resumo\\n500 ms", fontsize=8];
  {{rank=same; rede; }}
'''
    dot("fig_1_2_1_blocos_m4", corpo, rankdir="TB")


# ---------------------------------------------------------------- Fig 1.2.2
def fig_casos_uso():
    corpo = f'''
  node [fontsize=10];
  op  [shape=box, style="filled", fillcolor="white", color="#404040", label="«ator»\\nOperador"];
  m1  [shape=box, style="filled", fillcolor="white", color="#404040", label="«ator»\\nMódulo 1 (MUs)"];
  m2  [shape=box, style="filled", fillcolor="white", color="#404040", label="«ator»\\nMódulo 2 (Proteção)"];
  m6  [shape=box, style="filled", fillcolor="white", color="#404040", label="«ator»\\nMódulo 6 (Chaves)"];
  m3  [shape=box, style="filled", fillcolor="white", color="#404040", label="«ator»\\nMódulo 3 (Supervisório)"];
  subgraph cluster_sis {{ label="Sistema: Módulo 4 — Filtros em tempo real"; style="rounded"; color="{AMBAR_B}"; fontsize=11;
    node [shape=ellipse, style="filled", fillcolor="{AMBAR}", color="{AMBAR_B}"];
    uc01 [label="UC01\\nCadastrar condição"];
    uc02 [label="UC02\\nValidar condição\\n(sintaxe, campos, tipos)"];
    uc03 [label="UC03\\nPausar / retomar\\ncondição"];
    uc04 [label="UC04\\nRemover condição"];
    uc05 [label="UC05\\nReceber pacotes\\ndos emissores"];
    uc06 [label="UC06\\nAvaliar condições\\n(thread por condição)"];
    uc07 [label="UC07\\nEmitir 104/1\\n(condição atendida)"];
    uc08 [label="UC08\\nEmitir heartbeat 1/1"];
    uc13 [label="UC13\\nEmitir relatório\\nperiódico 104/2 (0,5 s)"];
    uc09 [label="UC09\\nConsultar contadores"];
    uc10 [label="UC10\\nMonitorar conexões\\ne enlace com M3"];
    uc11 [label="UC11\\nConsultar log"];
    uc12 [label="UC12 (P3)\\nPersistir e carregar\\ncondições"];
  }}
  op -> uc01 [arrowhead=none]; op -> uc03 [arrowhead=none]; op -> uc04 [arrowhead=none];
  op -> uc09 [arrowhead=none]; op -> uc10 [arrowhead=none]; op -> uc11 [arrowhead=none]; op -> uc12 [arrowhead=none];
  uc01 -> uc02 [style=dashed, label="«include»", fontsize=8];
  m1 -> uc05 [arrowhead=none]; m2 -> uc05 [arrowhead=none]; m6 -> uc05 [arrowhead=none];
  uc05 -> uc06 [style=dashed, label="«include»", fontsize=8];
  uc07 -> uc06 [style=dashed, label="«extend»\\n(se atendida)", fontsize=8];
  uc07 -> m3 [arrowhead=none]; uc08 -> m3 [arrowhead=none]; uc13 -> m3 [arrowhead=none];
  uc13 -> uc09 [style=dashed, label="«include»\\n(lê contadores)", fontsize=8];
  {{rank=same; op; m1; m2; m6;}}
'''
    dot("fig_1_2_2_casos_uso", corpo, rankdir="LR")


# ---------------------------------------------------------------- Cenários
def fluxo(nome, titulo, passos, extra_corpo="", rankdir="LR"):
    linhas = [f'  label="{titulo}"; labelloc=t; fontsize=12; fontname="{FONT}";']
    for i, (id_, txt, estilo) in enumerate(passos):
        fill = {"m4": AMBAR, "ok": VERDE, "err": VERM, "n": "white"}.get(estilo, "white")
        brd = {"m4": AMBAR_B, "ok": VERDE_B, "err": VERM_B, "n": CINZA_B}.get(estilo, CINZA_B)
        linhas.append(f'  {id_} [label="{txt}", fillcolor="{fill}", color="{brd}"];')
    ids = [p[0] for p in passos]
    if len(ids) > 4:
        per = 3
        linhas_ids = [ids[i:i + per] for i in range(0, len(ids), per)]
        for ln in linhas_ids:
            linhas.append("  {rank=same; " + " -> ".join(ln) + ";}")
        for a, b in zip(linhas_ids, linhas_ids[1:]):
            linhas.append(f"  {a[0]} -> {b[0]} [style=invis];")
            linhas.append(f"  {a[-1]} -> {b[0]} [constraint=false];")
        rankdir = "TB"
    else:
        linhas.append("  " + " -> ".join(ids) + ";")
    linhas.append(extra_corpo)
    dot(nome, "\n".join(linhas), rankdir=rankdir)


def fig_cenarios():
    fluxo("fig_2_1_1_cenario1", "CENÁRIO 1 — Operação em condições normais", [
        ("a", "A) Recebe 99/1\\n(até 100 ms por MU)", "n"),
        ("b", "B) Decodifica e valida\\n(NDJSON, cabeçalho)", "n"),
        ("c", "C) Distribui às condições\\ncujo tipo é 99/1", "m4"),
        ("d", "D) Cada thread avalia\\no seu termo: falso", "m4"),
        ("e", "E) Atualiza contadores\\n(recebidos); sem 104/1", "ok"),
    ], extra_corpo=f'''  hb [label="Em paralelo, ao Módulo 3:\\nheartbeat 1/1 (1 s) e\\nrelatório 104/2 (0,5 s)", fillcolor="{AZUL_C}", color="{AZUL_B}"];
  e -> hb [style=invis];''')
    fluxo("fig_2_1_2_cenario2", "CENÁRIO 2 — Condição atendida (ocorrência isolada)", [
        ("a", "A) Chega 99/2\\nia = 18, idMU = 3", "n"),
        ("b", "B) Distribui à condição 7\\n(ia > 15 && idMU == 3)", "m4"),
        ("c", "C) Avalia: verdadeiro", "m4"),
        ("d", "D) Conta ocorrência\\n(total, IED 3, condição 7)", "ok"),
        ("e", "E) Intervalo mínimo\\ndecorrido? sim", "n"),
        ("f", "F) Monta e envia 104/1\\nao Módulo 3 (5300)", "m4"),
    ])
    fluxo("fig_2_1_3_cenario3", "CENÁRIO 3 — Rajada: 10 MUs em modo evento (1 ms)", [
        ("a", "A) 10 MUs enviam 99/2\\na cada 1 ms\\n(~10 000 pacotes/s)", "n"),
        ("b", "B) Receptores (1 thread\\npor conexão) publicam\\nnas filas das condições", "m4"),
        ("c", "C) Threads das condições\\navaliam em paralelo", "m4"),
        ("d", "D) Condição verdadeira\\ncontinuamente: conta\\ntodas as ocorrências", "ok"),
        ("e", "E) Antirrajada: no máximo\\n1 104/1 por 100 ms\\npor condição e MU", "m4"),
        ("f", "F) Excedentes contados\\ncomo suprimidos; fila\\ncheia descarta a mais antiga", "err"),
    ])
    fluxo("fig_2_1_4_cenario4", "CENÁRIO 4 — Falhas de comunicação e de entrada", [
        ("a", "A) Linha inválida:\\ndescarta + log", "err"),
        ("b", "B) Emissor 3 s sem pacote:\\nPERDIDO, libera thread", "err"),
        ("c", "C) Módulo 3 cai:\\nreconecta a cada 500 ms;\\nmódulo segue contando", "err"),
        ("d", "D) Exceção em uma condição:\\nFALHA isolada; demais\\nseguem avaliando", "err"),
        ("e", "E) Interface mostra o estado\\ne registra no log", "ok"),
    ])
    fluxo("fig_2_1_5_cenario5", "CENÁRIO 5 — Cadastro dinâmico de condição em operação", [
        ("a", "A) Operador digita\\nia > 15 && idMU == 3", "n"),
        ("b", "B) Validação em tempo real:\\nsintaxe, campos, tipos", "m4"),
        ("c", "C) Infere tipos: 99/1, 99/2\\n(confronta com declarados)", "m4"),
        ("d", "D) Confirma: idCondicao\\n= próximo auto-incremento", "m4"),
        ("e", "E) Cria fila e thread;\\npublica novo vetor", "m4"),
        ("f", "F) Estado ATIVA; recepção\\nnão é interrompida", "ok"),
    ])


# ---------------------------------------------------------------- 2.4.1
def fig_plataforma():
    corpo = f'''
  node [shape=box, width=5.4];
  app [{m4("Aplicação Módulo 4 (Filtros) — Windows Forms\\nthreads: aceitadora, receptores, condições, saída, watchdog, interface")}];
  rt  [label="Runtime .NET 8\\nSystem.Threading · System.Net.Sockets · System.Text.Json · BlockingCollection"];
  so  [label="Sistema operacional Windows 10/11\\nescalonador de threads · pilha TCP/IP · serviço de tempo (NTP)"];
  hw  [label="Hardware: computador industrial ou de bancada\\nCPU multinúcleo · interface Ethernet (switch L3, VLAN) · relógio sincronizado por NTP"];
  app -> rt -> so -> hw [arrowhead=normal];
  ntp [shape=ellipse, width=1.2, label="Servidor NTP", fillcolor="{AZUL_C}", color="{AZUL_B}"];
  hw -> ntp [dir=both, style=dashed, label="sincronismo", fontsize=8];
'''
    dot("fig_2_4_1_plataforma", corpo, rankdir="TB")


# ---------------------------------------------------------------- FSMs
def fig_fsm_app():
    corpo = f'''
  ini [shape=circle, width=0.25, label="", fillcolor="#404040", color="#404040"];
  e1 [{m4("E1 — Inicialização\\n• carregar configuração\\n• verificar NTP e porta 5400\\n• (P3) carregar condições")}];
  e2 [label="E2 — Erro de inicialização\\n• porta ocupada ou falha\\n• mostra erro; nova tentativa\\na cada 500 ms", fillcolor="{VERM}", color="{VERM_B}"];
  e3 [{m4("E3 — Inicia serviços\\n• thread aceitadora (5400)\\n• thread de saída (Módulo 3)\\n• watchdog e timer da interface")}];
  e4 [label="E4 — Operação normal\\n• aceita conexões, recebe, distribui\\n• avalia condições, conta eventos\\n• 104/1, 104/2 (0,5 s), 1/1", fillcolor="{VERDE}", color="{VERDE_B}"];
  e5 [label="E5 — Operação degradada\\n• Módulo 3 indisponível\\n• continua recebendo e contando\\n• reconecta a cada 500 ms", fillcolor="#FFF2CC", color="{AMBAR_B}"];
  e6 [label="E6 — Encerramento ordenado\\n• para aceitação, drena filas\\n• Join das threads\\n• (P3) grava condições", fillcolor="{CINZA}"];
  ini -> e1; e1 -> e3 [label="ok"]; e1 -> e2 [label="falha"]; e2 -> e1 [label="retenta"];
  e3 -> e4; e4 -> e5 [label="enlace M3 cai"]; e5 -> e4 [label="enlace restabelecido"];
  e4 -> e6 [label="fechar"]; e5 -> e6 [label="fechar"];
'''
    dot("fig_2_4_2_fsm_app", corpo, rankdir="TB")


def fig_fsm_condicao():
    corpo = f'''
  ini [shape=circle, width=0.25, label="", fillcolor="#404040", color="#404040"];
  s1 [label="CRIADA\\n(texto recebido)"];
  s2 [{m4("ATIVA\\nthread viva, fila recebendo\\navalia e conta")}];
  s3 [label="PAUSADA\\nthread bloqueada na fila;\\ndistribuidor não publica", fillcolor="#FFF2CC", color="{AMBAR_B}"];
  s4 [label="ENCERRANDO\\nfila fechada;\\nthread drena e termina", fillcolor="{CINZA}"];
  s5 [label="ENCERRADA\\nthread terminada (Join)\\nidCondicao não reutilizado", fillcolor="{CINZA}"];
  s6 [label="FALHA\\nexceção na thread;\\nisolada das demais", fillcolor="{VERM}", color="{VERM_B}"];
  rej [label="RECUSADA\\n(erro de validação)", fillcolor="{VERM}", color="{VERM_B}"];
  ini -> s1; s1 -> s2 [label="validada;\\nid gerado"]; s1 -> rej [label="inválida"];
  s2 -> s3 [label="pausar"]; s3 -> s2 [label="retomar"];
  s2 -> s4 [label="remover"]; s3 -> s4 [label="remover"]; s4 -> s5 [label="thread terminou"];
  s2 -> s6 [label="exceção"]; s6 -> s4 [label="remover"];
'''
    dot("fig_2_4_3_fsm_condicao", corpo, rankdir="TB")


def fig_fsm_conexao():
    corpo = f'''
  ini [shape=circle, width=0.25, label="", fillcolor="#404040", color="#404040"];
  c1 [label="CONECTADA\\n(accept; thread criada)"];
  c2 [label="IDENTIFICADA\\n(1º pacote válido:\\nmodulo e idOrigem)"];
  c3 [label="ATIVA\\n(pacotes < 2 s)", fillcolor="{VERDE}", color="{VERDE_B}"];
  c4 [label="ATRASADA\\n(2 s a 3 s sem pacote;\\nalerta na interface)", fillcolor="#FFF2CC", color="{AMBAR_B}"];
  c5 [label="PERDIDA\\n(3 s sem pacote ou\\nconexão fechada)", fillcolor="{VERM}", color="{VERM_B}"];
  c6 [label="ENCERRADA\\n(socket fechado,\\nthread liberada)", fillcolor="{CINZA}"];
  ini -> c1; c1 -> c2 [label="pacote válido"]; c2 -> c3; c3 -> c4 [label="2 s sem pacote"]; c4 -> c3 [label="chegou pacote"];
  c4 -> c5 [label="3 s"]; c3 -> c5 [label="FIN/RST"]; c1 -> c5 [label="fechou antes\\nde identificar"]; c5 -> c6;
'''
    dot("fig_2_4_4_fsm_conexao", corpo, rankdir="TB")


# ---------------------------------------------------------------- 2.5.1
def fig_rede():
    corpo = f'''
  subgraph cluster_host {{ label="Computador do Módulo 4 (IP do grupo)"; style="rounded"; color="{AMBAR_B}";
    srv [{m4("Socket servidor TCP\\n0.0.0.0:5400\\nNDJSON · TCP_NODELAY")}];
    cli [{m4("Socket cliente TCP\\n→ Módulo 3 :5300\\nreconexão 500 ms")}];
    udp [label="(P3) Socket UDP :5400\\ncontingência (broadcast)", style="filled,rounded,dashed"];
  }}
  sw [shape=ellipse, {azul("SWITCH L3\\n(VLAN do supervisório)")}];
  subgraph cluster_em {{ label="Emissores (clientes de :5400)"; style="rounded"; color="{CINZA_B}";
    m1 [label="Módulo 1\\n1 conexão por MU\\n(até 10)"]; m2 [label="Módulo 2\\n1 conexão"]; m6 [label="Módulo 6\\n1 conexão por instância"];
  }}
  m3 [label="Módulo 3\\nservidor :5300"];
  m1 -> sw [label="99/1 99/2 1/1", fontsize=8]; m2 -> sw [label="101/1 101/2 102/10 1/1", fontsize=8]; m6 -> sw [label="102/1 102/11 1/1", fontsize=8];
  sw -> srv; cli -> sw [label="104/1 104/2 1/1", fontsize=8]; sw -> m3; sw -> udp [style=dashed];
'''
    dot("fig_2_5_1_rede", corpo, rankdir="LR")


# ---------------------------------------------------------------- 3.1.1
def fig_threads():
    corpo = f'''
  subgraph cluster_pc {{ label="COMPUTADOR (processo do Módulo 4)"; labelloc=b; style="rounded,filled"; fillcolor="#FFF9E6"; color="{AMBAR_B}"; fontsize=12;
    lst [{m4("THREAD (Aceitadora)\\nAcceptTcpClient na :5400\\ncria 1 receptor por conexão")}];
    subgraph cluster_r {{ label="Receptores"; style="dashed"; color="{CINZA_B}";
      r1 [label="THREAD (Receptor 1)\\nlê NDJSON, valida,\\nverifica seq, publica"]; rn [label="THREAD (Receptor N)\\n(N ≤ 12)"];
    }}
    vet [label="Vetor de condições\\n(copy-on-write,\\nVolatile.Read)", shape=cylinder, fillcolor="{AZUL_C}", color="{AZUL_B}"];
    subgraph cluster_c {{ label="Condições (1 thread cada)"; style="dashed"; color="{CINZA_B}";
      f1 [label="Fila 1 (4096)", shape=cds, fillcolor=white]; c1 [{m4("THREAD (Condição 1)\\navalia + throttle")}];
      fm [label="Fila M (4096)", shape=cds, fillcolor=white]; cm [{m4("THREAD (Condição M)\\navalia + throttle")}];
      f1 -> c1; fm -> cm;
    }}
    cnt [label="Contadores\\n(Interlocked + lock)", shape=cylinder, fillcolor="{AZUL_C}", color="{AZUL_B}"];
    fs  [label="Fila de saída (1024)", shape=cds, fillcolor=white];
    out [{m4("THREAD (Emissor M3)\\n104/1 + relatório 104/2 (0,5 s)\\n+ heartbeat 1/1 (1 s); reconexão 500 ms")}];
    wd  [label="THREAD (Watchdog)\\nverifica conexões a\\ncada 500 ms (3 s)"];
    ui  [label="THREAD de interface\\n+ Timer 500 ms\\n(snapshot)"];
    ger [label="Gerência de condições\\n(cria/pausa/remove threads)"];
    lst -> r1; lst -> rn;
    r1 -> vet [style=dashed]; rn -> vet [style=dashed];
    r1 -> f1; r1 -> fm; rn -> f1; rn -> fm;
    c1 -> fs; cm -> fs; fs -> out;
    r1 -> cnt [style=dashed]; c1 -> cnt [style=dashed]; cm -> cnt [style=dashed];
    wd -> r1 [style=dashed, dir=both]; ui -> cnt [style=dashed]; ui -> ger; ger -> vet [style=dashed]; ger -> c1 [style=dashed, label="cria/remove", fontsize=8];
  }}
  src [label="Switch\\n(Módulos 1, 2, 6)\\nTCP :5400", shape=ellipse, {azul("Switch\\n(Módulos 1, 2, 6)\\nTCP :5400")}];
  m3  [label="Módulo 3\\nTCP :5300"];
  src -> lst [dir=both]; out -> m3 [label="104/1, 104/2, 1/1", fontsize=8];
'''
    dot("fig_3_1_1_threads", corpo, rankdir="TB")


# ---------------------------------------------------------------- 3.1.2 Modelo conceitual
def cls(nome, attrs, cor=CINZA, borda=CINZA_B):
    linhas = "".join(f'<TR><TD ALIGN="LEFT" BORDER="0"><FONT POINT-SIZE="9">{a}</FONT></TD></TR>' for a in attrs)
    return (f'{nome} [shape=plain, style="", label=<<TABLE BORDER="1" CELLBORDER="0" CELLSPACING="0" CELLPADDING="3" '
            f'COLOR="{borda}" BGCOLOR="{cor}"><TR><TD BGCOLOR="{borda}"><FONT COLOR="white"><B>{nome_leg(nome)}</B></FONT></TD></TR>'
            f'{linhas}</TABLE>>];')


def nome_leg(n):
    return {"Condicao": "Condição", "Ocorrencia": "Ocorrência", "Notificacao": "Notificação 104/1",
            "Conexao": "Conexão", "EnlaceM3": "Enlace com o Módulo 3", "Log": "Entrada de log"}.get(n, n)


def fig_conceitual():
    corpo = "\n  ".join([
        cls("Condicao", ["idCondicao : int", "texto : string", "tiposDeclarados[]", "tiposInferidos[]", "tiposAplicaveis[]",
                         "estado : enum", "intervaloMinimoMs : int"], AMBAR, AMBAR_B),
        cls("Termo", ["campo : string", "operador : enum", "literal : número|texto", "posicao : int"]),
        cls("Pacote", ["tipo : string", "versao, modulo, idOrigem", "seq : long", "ts : long", "campos planos do tipo"]),
        cls("Emissor", ["modulo : string", "idOrigem : int", "ultimoSeq : long", "pacotesPerdidos : long", "estado : enum"]),
        cls("Conexao", ["endpointRemoto", "estado : enum", "threadId : int", "ultimoPacote : tempo"]),
        cls("Ocorrencia", ["idCondicao", "chaveIED", "instante", "suprimida : bool"], VERDE, VERDE_B),
        cls("Notificacao", ["tipo = 104/1", "idCondicao, descricao", "tipoDisparo, moduloDisparo", "idOrigemDisparo, seqDisparo",
                            "seq, ts"], AZUL_C, AZUL_B),
        cls("Contadores", ["recebidosPorTipo / Origem", "ocorrenciasPorCondicao", "ocorrenciasPorIED", "descartados, suprimidos"], VERDE, VERDE_B),
        cls("Relatorio", ["tipo = 104/2", "intervaloMs = 500", "totalPacotes, totalOcorrencias", "porIED[], condicoes[]", "seq, ts"], AZUL_C, AZUL_B),
        cls("EnlaceM3", ["estado : enum", "tentativas : int", "seqSaida : long"]),
        cls("Log", ["instante", "nivel", "mensagem"]),
    ]) + f'''
  Condicao -> Termo [taillabel="1", headlabel="1..8", arrowhead=diamond, dir=back];
  Conexao -> Emissor [taillabel="1", headlabel="1..*", arrowhead=none];
  Emissor -> Pacote [taillabel="1", headlabel="*", label="emite", arrowhead=none];
  Pacote -> Ocorrencia [taillabel="1", headlabel="0..*", label="satisfaz", arrowhead=none];
  Condicao -> Ocorrencia [taillabel="1", headlabel="*", label="gera", arrowhead=none];
  Ocorrencia -> Notificacao [taillabel="1", headlabel="0..1", label="origina", arrowhead=none];
  Notificacao -> EnlaceM3 [taillabel="*", headlabel="1", label="enviada por", arrowhead=none];
  Relatorio -> EnlaceM3 [taillabel="*", headlabel="1", label="enviado por", arrowhead=none];
  Contadores -> Relatorio [style=dashed, label="resume (500 ms)"];
  Ocorrencia -> Contadores [style=dashed, label="agrega"];
  Pacote -> Contadores [style=dashed, label="agrega"];
  Conexao -> Log [style=dashed]; Condicao -> Log [style=dashed];
'''
    dot("fig_3_1_2_modelo_conceitual", corpo, rankdir="TB", extra='  nodesep=0.6; ranksep=0.9;')


# ---------------------------------------------------------------- 3.3.1
def fig_fluxo_msgs():
    corpo = f'''
  m4 [{m4("MÓDULO 4 — Filtros\\n(servidor :5400)\\n• recebe cópia dos pacotes\\n• avalia condições (1 thread cada)\\n• contabiliza localmente\\n• notifica o Módulo 3")}];
  m1 [label="Módulo 1 — MUs\\n(um cliente por MU)"];
  m2 [label="Módulo 2 — Proteção"];
  m6 [label="Módulo 6 — Chaves"];
  m3 [label="Módulo 3 — Supervisório\\n(servidor :5300)\\nexibe e lista o que chegar"];
  m1 -> m4 [label="99/1  99/2  1/1"];
  m2 -> m4 [label="101/1  101/2  102/10  1/1"];
  m6 -> m4 [label="102/1  102/11  1/1"];
  m4 -> m3 [label="104/1 (condição atendida)\\n104/2 (relatório, 0,5 s)\\n1/1 (heartbeat, 1 s)", penwidth=1.6];
  nota [shape=note, style="filled", fillcolor="white", label="O Módulo 4 não envia pacotes a\\nMódulos 1, 2 e 6 e não alimenta\\no caminho crítico de 42 ms."];
  m4 -> nota [style=dashed, arrowhead=none];
'''
    dot("fig_3_3_1_fluxo_msgs", corpo, rankdir="LR")


# ---------------------------------------------------------------- Fluxogramas
def fig_fluxo_recepcao():
    corpo = f'''
  node [fontsize=9];
  ini [shape=circle, width=0.25, label="", fillcolor="#404040", color="#404040"];
  a [label="Accept: nova conexão\\ncria THREAD receptora"];
  b [label="Ler linha (NDJSON)\\ncom limite de 64 KiB"];
  d1 [shape=diamond, style="filled", label="Linha completa\\ne ≤ 64 KiB?", fillcolor="white"];
  d2 [shape=diamond, style="filled", label="JSON válido e\\ncabeçalho completo?", fillcolor="white"];
  d3 [shape=diamond, style="filled", label="tipo\\nconhecido?", fillcolor="white"];
  x1 [label="descartados++\\nregistra log", fillcolor="{VERM}", color="{VERM_B}"];
  x2 [label="ignorados++\\n(ignora pacote)", fillcolor="#FFF2CC", color="{AMBAR_B}"];
  v  [label="Atualiza vivacidade (Stopwatch)\\ne verifica seq do emissor"];
  cnt [label="Contadores: recebidos,\\npor tipo, por origem"];
  pub [{m4("Publica nas filas das condições\\ncujo tipo aplicável contém o tipo")}];
  d4 [shape=diamond, style="filled", label="Timeout 3 s ou\\nconexão fechada?", fillcolor="white"];
  fim [label="Emissor PERDIDO\\nfecha socket, libera thread", fillcolor="{VERM}", color="{VERM_B}"];
  ini -> a -> b -> d1;
  d1 -> d2 [label="sim"]; d1 -> x1 [label="não"];
  d2 -> d3 [label="sim"]; d2 -> x1 [label="não"];
  d3 -> v [label="sim"]; d3 -> x2 [label="não"];
  v -> cnt -> pub -> d4;
  x1 -> d4; x2 -> d4;
  d4 -> b [label="não"]; d4 -> fim [label="sim"];
'''
    dot("fig_3_4_4_fluxo_recepcao", corpo, rankdir="TB", extra='label="Evento 1 — thread receptora de uma conexão"; labelloc=t; fontsize=12;')


def fig_fluxo_avaliacao():
    corpo = f'''
  node [fontsize=9];
  ini [shape=circle, width=0.25, label="", fillcolor="#404040", color="#404040"];
  a [label="Aguarda pacote na fila própria\\n(bloqueante, com cancelamento)"];
  d0 [shape=diamond, style="filled", label="Fila fechada /\\ncancelada?", fillcolor="white"];
  fim [label="Encerra thread\\n(ENCERRADA)", fillcolor="{CINZA}"];
  t [label="Para cada termo (em ordem,\\ncurto-circuito do &&)"];
  d1 [shape=diamond, style="filled", label="Campo presente e\\ncom tipo esperado?", fillcolor="white"];
  an [label="Termo falso;\\nse tipo inesperado:\\nanomalias++", fillcolor="#FFF2CC", color="{AMBAR_B}"];
  d2 [shape=diamond, style="filled", label="Comparação\\nverdadeira?", fillcolor="white"];
  d3 [shape=diamond, style="filled", label="Todos os\\ntermos verdadeiros?", fillcolor="white"];
  oc [label="Registra ocorrência:\\ntotal, IED, condição", fillcolor="{VERDE}", color="{VERDE_B}"];
  d4 [shape=diamond, style="filled", label="Intervalo mínimo\\n(condição, origem)\\ndecorrido?", fillcolor="white"];
  env [{m4("Monta 104/1 e enfileira\\nna fila de saída")}];
  sup [label="suprimidos++", fillcolor="#FFF2CC", color="{AMBAR_B}"];
  lat [label="Registra latência\\n(Stopwatch)"];
  ini -> a -> d0; d0 -> fim [label="sim"]; d0 -> t [label="não"];
  t -> d1; d1 -> d2 [label="sim"]; d1 -> an [label="não"]; an -> lat;
  d2 -> d3 [label="sim"]; d2 -> lat [label="não (falso)"];
  d3 -> oc [label="sim"]; d3 -> t [label="não: próximo termo", constraint=false];
  oc -> d4; d4 -> env [label="sim"]; d4 -> sup [label="não"];
  env -> lat; sup -> lat; lat -> a [constraint=false];
'''
    dot("fig_3_4_5_fluxo_avaliacao", corpo, rankdir="TB", extra='label="Evento 2 — thread de uma condição"; labelloc=t; fontsize=12;')


def fig_fluxo_cadastro():
    corpo = f'''
  node [fontsize=9];
  ini [shape=circle, width=0.25, label="", fillcolor="#404040", color="#404040"];
  a [label="Lê texto da condição\\n(e tipos declarados)"];
  b [label="Tokeniza e analisa a sintaxe\\n(termo && termo ...)"];
  d1 [shape=diamond, style="filled", label="Sintaxe OK?", fillcolor="white"];
  c [label="Para cada termo: campo existe?\\ntipo do literal compatível?\\nvalor de enumeração válido?"];
  d2 [shape=diamond, style="filled", label="Semântica OK?", fillcolor="white"];
  inf [label="Tipos inferidos =\\ninterseção dos tipos dos campos"];
  d3 [shape=diamond, style="filled", label="Interseção\\nnão vazia?", fillcolor="white"];
  d4 [shape=diamond, style="filled", label="Declarados\\n⊆ inferidos?", fillcolor="white"];
  ap [label="tiposAplicaveis =\\ndeclarados (se houver)\\nou inferidos"];
  id [label="idCondicao = ++contador\\n(auto-incremento)"];
  cr [{m4("Cria fila e THREAD da condição;\\npublica novo vetor (copy-on-write)")}];
  at [label="Estado ATIVA\\nlog + interface atualizada", fillcolor="{VERDE}", color="{VERDE_B}"];
  er [label="RECUSA com código, posição\\ne mensagem (SINTAXE, CAMPO_DESCONHECIDO,\\nTIPO_INCOMPATIVEL, VALOR_FORA_DA_ENUMERACAO,\\nCONDICAO_INATINGIVEL, TIPOS_CONTRADITORIOS)", fillcolor="{VERM}", color="{VERM_B}"];
  ini -> a -> b -> d1; d1 -> c [label="sim"]; d1 -> er [label="não"];
  c -> d2; d2 -> inf [label="sim"]; d2 -> er [label="não"];
  inf -> d3; d3 -> d4 [label="sim"]; d3 -> er [label="não"];
  d4 -> ap [label="sim"]; d4 -> er [label="não"];
  ap -> id -> cr -> at;
'''
    dot("fig_3_4_6_fluxo_cadastro", corpo, rankdir="TB", extra='label="Evento 3 — validação e cadastro de condição"; labelloc=t; fontsize=12;')


# ---------------------------------------------------------------- Diagramas de sequência (matplotlib)
def seq(nome, titulo, partes, passos, notas=None, largura=13.0, passo_y=0.62):
    n = len(partes)
    xs = {p: 1.1 + i * (largura - 2.2) / max(n - 1, 1) for i, p in enumerate(partes)}
    altura = 1.8 + passo_y * (len(passos) + 1)
    fig, ax = plt.subplots(figsize=(largura, altura))
    ax.set_xlim(0, largura)
    ax.set_ylim(0, altura)
    ax.axis("off")
    ax.text(largura / 2, altura - 0.25, titulo, ha="center", va="center", fontsize=12, fontweight="bold", family=FONT)
    topo = altura - 0.75
    for p, x in xs.items():
        dest = p.startswith("M4:")
        ax.add_patch(FancyBboxPatch((x - 0.95, topo - 0.28), 1.9, 0.56, boxstyle="round,pad=0.02",
                                    fc=AMBAR if dest else CINZA, ec=AMBAR_B if dest else CINZA_B, lw=1.4))
        ax.text(x, topo, p.replace("M4:", ""), ha="center", va="center", fontsize=8, family=FONT)
        ax.plot([x, x], [topo - 0.28, 0.35], ls="--", lw=0.8, color="#7F7F7F")
    y = topo - 0.75
    for passo in passos:
        tipo = passo[0]
        if tipo == "msg":
            _, a, b, txt = passo[:4]
            estilo = passo[4] if len(passo) > 4 else "-"
            if a == b:
                x = xs[a]
                ax.annotate("", xy=(x + 0.02, y - 0.2), xytext=(x + 0.02, y + 0.0),
                            arrowprops=dict(arrowstyle="->", lw=1.1, connectionstyle="arc3,rad=-1.6", color="#202020"))
                ax.text(x + 0.5, y - 0.1, txt, ha="left", va="center", fontsize=7.5, family=FONT)
            else:
                ax.annotate("", xy=(xs[b], y), xytext=(xs[a], y),
                            arrowprops=dict(arrowstyle="->", lw=1.2, ls=estilo, color="#202020"))
                ax.text((xs[a] + xs[b]) / 2, y + 0.11, txt, ha="center", va="bottom", fontsize=7.5, family=FONT)
        elif tipo == "nota":
            _, p, txt = passo[:3]
            cor = passo[3] if len(passo) > 3 else "#FFF2CC"
            ax.add_patch(Rectangle((xs[p] - 1.25, y - 0.22), 2.5, 0.44, fc=cor, ec=AMBAR_B, lw=0.9))
            ax.text(xs[p], y, txt, ha="center", va="center", fontsize=7.3, family=FONT)
        elif tipo == "faixa":
            _, txt, cor = passo
            ax.add_patch(Rectangle((0.2, y - 0.2), largura - 0.4, 0.4, fc=cor, ec="none", alpha=0.45))
            ax.text(0.35, y, txt, ha="left", va="center", fontsize=8, fontweight="bold", family=FONT)
        y -= passo_y
    if notas:
        ax.text(0.3, 0.12, notas, fontsize=7.5, family=FONT, va="bottom", color="#404040")
    fig.savefig(os.path.join(OUT, nome + ".png"), dpi=200, bbox_inches="tight", facecolor="white")
    plt.close(fig)
    print("ok", nome)


def fig_seq_disparo():
    seq("fig_3_4_1_seq_disparo", "Sequência temporal — recepção de um 99/2 e emissão do 104/1 (Eventos 1, 2 e 4)",
        ["Módulo 1\n(MU 3)", "M4:Receptor\n(Evento 1)", "M4:Condição 7\n(Evento 2)", "M4:Contadores", "M4:Emissor M3\n(Evento 4)", "Módulo 3"],
        [("msg", "Módulo 1\n(MU 3)", "M4:Receptor\n(Evento 1)", "99/2  ia=18  idMU=3  seq=4530"),
         ("msg", "M4:Receptor\n(Evento 1)", "M4:Receptor\n(Evento 1)", "decodifica e valida NDJSON"),
         ("msg", "M4:Receptor\n(Evento 1)", "M4:Contadores", "recebidos++ (tipo, origem)"),
         ("msg", "M4:Receptor\n(Evento 1)", "M4:Condição 7\n(Evento 2)", "publica na fila (99/2 ∈ tipos)"),
         ("msg", "M4:Condição 7\n(Evento 2)", "M4:Condição 7\n(Evento 2)", "avalia ia > 15 && idMU == 3  →  verdadeiro"),
         ("msg", "M4:Condição 7\n(Evento 2)", "M4:Contadores", "ocorrência (cond. 7, IED 3)"),
         ("nota", "M4:Condição 7\n(Evento 2)", "intervalo mínimo OK (≥ 100 ms)"),
         ("msg", "M4:Condição 7\n(Evento 2)", "M4:Emissor M3\n(Evento 4)", "enfileira 104/1"),
         ("msg", "M4:Emissor M3\n(Evento 4)", "Módulo 3", "104/1  idCondicao=7  seqDisparo=4530  seq=15"),
         ("msg", "M4:Emissor M3\n(Evento 4)", "Módulo 3", "1/1 heartbeat (a cada 1 s)", "--"),
         ("faixa", "Metas do módulo: chegada → avaliação concluída ≤ 5 ms (p99); chegada → 104/1 enviado ≤ 20 ms (p99)", "#DAE3F3")],
        )

def fig_seq_relatorio():
    seq("fig_3_4_7_seq_relatorio", "Sequência temporal — relatório periódico 104/2 a cada 0,5 s (Evento 7)",
        ["M4:Contadores", "M4:Emissor M3\n(Evento 7)", "Módulo 3"],
        [("faixa", "t = 0 ms: temporizador do Emissor M3 vence", "#DAE3F3"),
         ("msg", "M4:Emissor M3\n(Evento 7)", "M4:Contadores", "snapshot consistente"),
         ("msg", "M4:Emissor M3\n(Evento 7)", "M4:Emissor M3\n(Evento 7)", "monta o 104/2 (totais, por IED, por condição)"),
         ("msg", "M4:Emissor M3\n(Evento 7)", "Módulo 3", "104/2  seq=16  intervaloMs=500  totalOcorrencias=1482"),
         ("faixa", "t = 500 ms: próximo vencimento (t0 + 500 ms, sem acumular atraso)", "#DAE3F3"),
         ("msg", "M4:Emissor M3\n(Evento 7)", "Módulo 3", "104/2  seq=17  (mesmo sem novas ocorrências)"),
         ("faixa", "Enlace caído: período contado como descartado (nada é enfileirado); ao reconectar retoma o ritmo de 0,5 s", "#F8D7DA")],
        largura=11.0)


def fig_seq_cadastro():
    seq("fig_3_4_2_seq_cadastro", "Sequência — cadastro dinâmico de condição (Evento 3)",
        ["Operador", "M4:Interface", "M4:Parser e\ninferência", "M4:Gerência\n(Evento 3)", "M4:Condição\n(nova thread)", "M4:Distribuidor\n(vetor)"],
        [("msg", "Operador", "M4:Interface", "digita: ia > 15 && idMU == 3"),
         ("msg", "M4:Interface", "M4:Parser e\ninferência", "Validar(texto, tiposDeclarados)"),
         ("msg", "M4:Parser e\ninferência", "M4:Interface", "tokens, tiposInferidos = {99/1, 99/2}  ou  erro(código, posição)", "--"),
         ("msg", "M4:Interface", "Operador", "mostra validação e tipos aplicáveis", "--"),
         ("msg", "Operador", "M4:Interface", "Confirmar"),
         ("msg", "M4:Interface", "M4:Gerência\n(Evento 3)", "Criar(condição)"),
         ("msg", "M4:Gerência\n(Evento 3)", "M4:Gerência\n(Evento 3)", "idCondicao = ++contador (exclusão mútua)"),
         ("msg", "M4:Gerência\n(Evento 3)", "M4:Condição\n(nova thread)", "cria fila (4096) e Thread.Start()"),
         ("msg", "M4:Gerência\n(Evento 3)", "M4:Distribuidor\n(vetor)", "publica novo vetor (copy-on-write)"),
         ("msg", "M4:Gerência\n(Evento 3)", "M4:Interface", "ATIVA (id = 7); log", "--"),
         ("faixa", "A recepção de pacotes continua durante todo o cadastro (sem lock na leitura do vetor).", "#E2F0D9")])


def fig_seq_falhas():
    seq("fig_3_4_3_seq_falhas", "Sequência — entrada inválida, emissor perdido e queda do Módulo 3 (Eventos 1, 4 e 5)",
        ["Módulo 1\n(MU 3)", "M4:Receptor\n(Evento 1)", "M4:Watchdog\n(Evento 5)", "M4:Emissor M3\n(Evento 4)", "Módulo 3", "M4:Interface\ne log"],
        [("msg", "Módulo 1\n(MU 3)", "M4:Receptor\n(Evento 1)", "linha truncada / JSON inválido"),
         ("msg", "M4:Receptor\n(Evento 1)", "M4:Interface\ne log", "descartados++; registra log", "--"),
         ("faixa", "MU 3 para de enviar (inclusive heartbeat 1/1)", "#F8D7DA"),
         ("msg", "M4:Watchdog\n(Evento 5)", "M4:Watchdog\n(Evento 5)", "a cada 500 ms: agora − último > 3 s ?"),
         ("msg", "M4:Watchdog\n(Evento 5)", "M4:Receptor\n(Evento 1)", "encerrar (PERDIDO)"),
         ("msg", "M4:Receptor\n(Evento 1)", "M4:Interface\ne log", "emissor perdido; libera socket e thread", "--"),
         ("faixa", "Módulo 3 cai", "#F8D7DA"),
         ("msg", "M4:Emissor M3\n(Evento 4)", "Módulo 3", "104/1 / 1/1 → falha de envio"),
         ("msg", "M4:Emissor M3\n(Evento 4)", "M4:Emissor M3\n(Evento 4)", "reconecta a cada 500 ms"),
         ("msg", "M4:Emissor M3\n(Evento 4)", "Módulo 3", "connect() ok (TCP_NODELAY)"),
         ("msg", "M4:Emissor M3\n(Evento 4)", "Módulo 3", "1/1 e 104/1 pendentes (seq contínuo)"),
         ("faixa", "Durante a queda o módulo continua recebendo, avaliando e contando.", "#E2F0D9")])


# ---------------------------------------------------------------- GUI mockup
def fig_gui():
    W, H = 14.0, 9.2
    fig, ax = plt.subplots(figsize=(W, H))
    ax.set_xlim(0, W)
    ax.set_ylim(0, H)
    ax.invert_yaxis()
    ax.axis("off")

    def box(x, y, w, h, fc="white", ec="#808080", lw=1.0):
        ax.add_patch(Rectangle((x, y), w, h, fc=fc, ec=ec, lw=lw))

    def txt(x, y, s, size=8, ha="left", va="center", bold=False, color="#202020"):
        ax.text(x, y, s, fontsize=size, ha=ha, va=va, family=FONT, fontweight="bold" if bold else "normal", color=color)

    def botao(x, y, w, h, s, fc="#F0F0F0"):
        box(x, y, w, h, fc=fc, ec="#7F7F7F")
        txt(x + w / 2, y + h / 2, s, 8, "center")

    def tabela(x, y, w, cols, linhas, alt=0.32, tam=7.3):
        box(x, y, w, alt, fc="#E7E6E6")
        tot = sum(c[1] for c in cols)
        cx = x
        for nome, peso in cols:
            cw = w * peso / tot
            txt(cx + 0.06, y + alt / 2, nome, tam, bold=True)
            cx += cw
        for i, l in enumerate(linhas):
            yy = y + alt * (i + 1)
            box(x, yy, w, alt, fc="white" if i % 2 == 0 else "#F7F7F7", ec="#D0D0D0", lw=0.5)
            cx = x
            for (nome, peso), val in zip(cols, l):
                cw = w * peso / tot
                cor = "#202020"
                if val in ("ATIVA", "ATIVO", "CONECTADO"):
                    cor = VERDE_B
                if val in ("PAUSADA", "ATRASADO"):
                    cor = AMBAR_B
                if val in ("PERDIDO", "FALHA"):
                    cor = VERM_B
                txt(cx + 0.06, yy + alt / 2, val, tam, color=cor)
                cx += cw

    def painel(x, y, w, h, titulo):
        box(x, y, w, h, fc="#FAFAFA", ec="#9E9E9E")
        box(x, y, w, 0.3, fc="#D9E2F3", ec="#9E9E9E")
        txt(x + 0.1, y + 0.15, titulo, 8.5, bold=True)

    def marca(x, y, n):
        ax.add_patch(Circle((x, y), 0.2, fc="black", ec="white", lw=1.2, zorder=10))
        ax.text(x, y, str(n), color="white", fontsize=9, ha="center", va="center", fontweight="bold", zorder=11, family=FONT)

    # janela
    box(0.1, 0.1, W - 0.2, H - 0.2, fc="white", ec="#404040", lw=1.5)
    box(0.1, 0.1, W - 0.2, 0.36, fc="#2F528F", ec="#2F528F")
    txt(0.3, 0.28, "Módulo 4 — Filtros em Tempo Real (STR)", 9.5, bold=True, color="white")
    txt(W - 0.4, 0.28, "–   ☐   ✕", 9, ha="right", color="white")
    box(0.1, 0.46, W - 0.2, 0.28, fc="#F3F3F3", ec="#C8C8C8")
    txt(0.3, 0.6, "Arquivo     Condições     Exibir     Ajuda", 8)

    # barra de estado superior (1)
    box(0.25, 0.85, W - 0.5, 0.5, fc="#F3F8EE", ec=VERDE_B)
    chips = [("Servidor :5400", "ESCUTANDO", VERDE_B), ("Enlace M3 :5300", "CONECTADO", VERDE_B), ("Conexões", "12", "#202020"),
             ("Pacotes/s", "10 214", "#202020"), ("Ocorrências", "1 482", "#202020"), ("NTP", "OK", VERDE_B)]
    cx = 0.45
    for a, b, c in chips:
        txt(cx, 1.1, a + ":", 8)
        txt(cx + 0.1 + len(a) * 0.095, 1.1, b, 8.5, bold=True, color=c)
        cx += {"Servidor :5400": 2.9, "Enlace M3 :5300": 3.2, "Conexões": 1.7, "Pacotes/s": 2.0, "Ocorrências": 2.2}.get(a, 2.2)
    # condições (2) + botões (3)
    painel(0.25, 1.5, 8.6, 2.75, "Condições (1 thread por condição)")
    tabela(0.35, 1.9, 8.4, [("Id", 0.5), ("Condição", 3.0), ("Tipos", 1.2), ("Estado", 1.0), ("Thread", 0.8), ("Ocorr.", 0.8), ("Suprim.", 0.8), ("Interv.", 0.7)],
           [("1", "ia > 15 && idMU == 3", "99/1, 99/2", "ATIVA", "#12", "1 204", "9 880", "100 ms"),
            ("2", "estado == \"FALHA\"", "102/1, 102/11", "ATIVA", "#13", "3", "0", "100 ms"),
            ("3", "funcao == \"50\" && correnteA > 200", "101/1", "PAUSADA", "#14", "0", "0", "100 ms"),
            ("4", "freq < 59.5", "99/1, 99/2", "ATIVA", "#15", "275", "1 910", "100 ms")])
    botao(0.35, 3.75, 1.3, 0.36, "Adicionar")
    botao(1.75, 3.75, 1.7, 0.36, "Pausar / Retomar")
    botao(3.55, 3.75, 1.3, 0.36, "Remover")
    botao(4.95, 3.75, 1.5, 0.36, "Zerar contadores")
    # editor (4)
    painel(9.0, 1.5, 4.75, 2.75, "Editor de condição")
    txt(9.1, 1.98, "Expressão:", 8)
    box(9.1, 2.12, 4.55, 0.34, fc="white", ec="#7F7F7F")
    txt(9.18, 2.29, "ia > 15 && idMU == 3", 8.5)
    txt(9.1, 2.65, "✔ válida — tipos inferidos: 99/1, 99/2", 8, color=VERDE_B, bold=True)
    txt(9.1, 2.95, "Tipos aplicáveis (declarados):", 8)
    txt(9.1, 3.2, "☑ 99/1   ☑ 99/2   ☐ 101/1   ☐ 102/1   ☐ 102/11", 8)
    txt(9.1, 3.5, "Intervalo mínimo do 104/1 (ms):", 8)
    box(11.5, 3.38, 0.8, 0.28, fc="white", ec="#7F7F7F")
    txt(11.6, 3.52, "100", 8)
    botao(9.1, 3.78, 1.4, 0.34, "Validar")
    botao(10.6, 3.78, 1.8, 0.34, "Confirmar (ATIVA)", fc="#E2F0D9")
    # contadores (5)
    painel(0.25, 4.4, 6.9, 2.45, "Contadores locais (por IED)")
    tabela(0.35, 4.8, 6.7, [("IED", 1.1), ("Recebidos", 1.0), ("Ocorr.", 0.8), ("Cond. 1", 0.8), ("Cond. 2", 0.8), ("Cond. 4", 0.8)],
           [("MU 1 (ALIM-01)", "21 400", "58", "0", "0", "58"), ("MU 3 (ALIM-03)", "88 213", "1 204", "1 204", "0", "0"),
            ("MU 7 (ALIM-07)", "20 977", "217", "0", "0", "217"), ("6#3 (chave 3)", "1 930", "3", "0", "3", "0")])
    txt(0.35, 6.56, "Totais: recebidos 212 904 · ocorrências 1 482", 7.8, bold=True)
    txt(0.35, 6.76, "104/1 env. 1 220 · supr. 11 790 · desc. 4 · 104/2 env. 842", 7.8, bold=True)
    # conexões (6)
    painel(7.3, 4.4, 6.45, 2.45, "Conexões e emissores")
    tabela(7.4, 4.8, 6.25, [("Módulo", 0.9), ("idOrigem", 0.8), ("Estado", 1.0), ("Último pacote", 1.1), ("Seq perdidos", 1.0)],
           [("1 (MU)", "3", "ATIVO", "há 1 ms", "0"), ("1 (MU)", "7", "ATRASADO", "há 2,3 s", "12"),
            ("2", "1", "ATIVO", "há 0,9 s", "0"), ("6", "3", "PERDIDO", "há 3,4 s", "2")])
    # log (7)
    painel(0.25, 7.0, 13.5, 1.5, "Log")
    txt(0.35, 7.5, "10:41:02.113  INFO   Condição 4 ATIVA: freq < 59.5 (tipos 99/1, 99/2)", 7.6)
    txt(0.35, 7.75, "10:41:07.540  AVISO  Linha inválida descartada na conexão #5 (JSON truncado)", 7.6, color=AMBAR_B)
    txt(0.35, 8.0, "10:41:11.002  ERRO   Emissor 6#3 PERDIDO (3,4 s sem pacote); thread liberada", 7.6, color=VERM_B)
    txt(0.35, 8.25, "10:41:12.980  INFO   Enlace M3 CONECTADO (reconexão em 500 ms)", 7.6)
    # status strip (8)
    box(0.1, 8.62, W - 0.2, 0.48, fc="#F3F3F3", ec="#C8C8C8")
    txt(0.3, 8.86, "Latência p99: avaliação 1,8 ms · envio 104/1 6,4 ms     Fila de saída: 2/1024     Descartes de fila: 0     10:41:13", 8)
    for (x, y, n) in [(0.2, 0.9, 1), (8.7, 1.55, 2), (6.85, 3.93, 3), (13.6, 1.55, 4), (7.05, 4.43, 5), (13.6, 4.43, 6), (13.6, 7.03, 7), (13.6, 8.62, 8)]:
        marca(x, y, n)
    fig.savefig(os.path.join(OUT, "fig_2_4_5_gui.png"), dpi=200, bbox_inches="tight", facecolor="white")
    plt.close(fig)
    print("ok fig_2_4_5_gui")


if __name__ == "__main__":
    fig_escopo(); fig_cenario_se(); fig_blocos(); fig_casos_uso(); fig_cenarios(); fig_plataforma()
    fig_fsm_app(); fig_fsm_condicao(); fig_fsm_conexao(); fig_rede(); fig_threads(); fig_conceitual(); fig_fluxo_msgs()
    fig_fluxo_recepcao(); fig_fluxo_avaliacao(); fig_fluxo_cadastro()
    fig_seq_disparo(); fig_seq_relatorio(); fig_seq_cadastro(); fig_seq_falhas(); fig_gui()

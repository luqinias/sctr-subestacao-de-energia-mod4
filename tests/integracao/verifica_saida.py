#!/usr/bin/env python3
"""Confere o que o Módulo 4 enviou ao Módulo 3, a partir do NDJSON gravado com --registrar-saida.

Verifica os pontos que o Módulo 3 cobrou no teste em conjunto (02/12/2026):
  - seq: um único contador, sempre crescente, para 104/1, 104/2 e 1/1;
  - 104/2: pacotesRecebidos e totalOcorrencias nunca diminuem;
  - 104/2: porIED sempre presente e soma de porIED == totalOcorrencias;
  - 104/2 a cada 500 ms (pelo ts de geração do próprio M4; tolerância de 50 ms).

Uso:
  py verifica_saida.py                       (pega o *_saida.ndjson mais recente em %LOCALAPPDATA%\\Modulo4\\logs)
  py verifica_saida.py caminho\\do\\arquivo_saida.ndjson [mais arquivos, na ordem]
  py verifica_saida.py --seq 1234            (mostra o pacote com esse seq, para comparar com o Módulo 3)
"""

from __future__ import annotations

import argparse
import glob
import json
import os
import sys
from datetime import datetime


def ultimo_arquivo() -> list[str]:
    pasta = os.path.join(os.environ.get("LOCALAPPDATA", "."), "Modulo4", "logs")
    arquivos = glob.glob(os.path.join(pasta, "modulo4_*_saida*.ndjson"))
    if not arquivos:
        sys.exit(f"Nenhum *_saida.ndjson em {pasta}. Rode o módulo com --registrar-saida.")
    # Partes da mesma execução: nome.ndjson, nome.1.ndjson, nome.2.ndjson...
    recente = max(arquivos, key=os.path.getmtime)
    base = recente.split("_saida")[0]
    partes = sorted(glob.glob(base + "_saida*.ndjson"), key=lambda p: (p.count("."), p))
    return partes


def hora(ts: int) -> str:
    return datetime.fromtimestamp(ts / 1000).strftime("%H:%M:%S.%f")[:-3]


def main() -> None:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("arquivos", nargs="*", help="arquivos *_saida.ndjson (padrão: o mais recente)")
    p.add_argument("--seq", type=int, help="mostra o pacote com este seq")
    args = p.parse_args()

    arquivos = args.arquivos or ultimo_arquivo()
    pacotes = []
    invalidas = 0
    for arq in arquivos:
        with open(arq, encoding="utf-8") as f:
            for n, linha in enumerate(f, 1):
                try:
                    pacotes.append(json.loads(linha))
                except json.JSONDecodeError:
                    invalidas += 1
                    print(f"[!] linha inválida em {os.path.basename(arq)}:{n}")

    print("Arquivo(s):", ", ".join(os.path.basename(a) for a in arquivos))
    if args.seq is not None:
        achados = [x for x in pacotes if x.get("seq") == args.seq]
        print(json.dumps(achados[0], ensure_ascii=False, indent=2) if achados else f"seq {args.seq} não encontrado")
        return

    if not pacotes:
        sys.exit("Arquivo vazio.")

    tipos: dict[str, int] = {}
    for x in pacotes:
        tipos[x.get("tipo", "?")] = tipos.get(x.get("tipo", "?"), 0) + 1
    print(f"Pacotes: {len(pacotes)} {tipos}; linhas inválidas: {invalidas}")
    print(f"Período: {hora(pacotes[0]['ts'])} a {hora(pacotes[-1]['ts'])}; seq {pacotes[0]['seq']} a {pacotes[-1]['seq']}")

    problemas = 0

    def problema(texto: str) -> None:
        nonlocal problemas
        problemas += 1
        if problemas <= 20:
            print("[X]", texto)

    for a, b in zip(pacotes, pacotes[1:]):
        if b["seq"] <= a["seq"]:
            problema(f"seq voltou: {a['seq']} ({a['tipo']}, {hora(a['ts'])}) -> {b['seq']} ({b['tipo']}, {hora(b['ts'])})")
        elif b["seq"] != a["seq"] + 1:
            problema(f"seq pulou: {a['seq']} -> {b['seq']} (pacote não chegou a sair)")

    relatorios = [x for x in pacotes if x.get("tipo") == "104/2"]
    for x in relatorios:
        if "porIED" not in x:
            problema(f"104/2 seq {x['seq']} sem porIED")
        elif sum(i["ocorrencias"] for i in x["porIED"]) != x["totalOcorrencias"]:
            problema(f"104/2 seq {x['seq']}: soma de porIED != totalOcorrencias ({x['totalOcorrencias']})")
    for a, b in zip(relatorios, relatorios[1:]):
        for campo in ("pacotesRecebidos", "totalOcorrencias"):
            if b[campo] < a[campo]:
                problema(f"104/2 {campo} diminuiu: {a[campo]} (seq {a['seq']}) -> {b[campo]} (seq {b['seq']})")

    intervalos = [(b["ts"] - a["ts"], a, b) for a, b in zip(relatorios, relatorios[1:])]
    fora = [(d, a, b) for d, a, b in intervalos if abs(d - 500) > 50]
    if intervalos:
        ds = [d for d, _, _ in intervalos]
        print(f"104/2: {len(relatorios)}; intervalo pelo ts: média {sum(ds) / len(ds):.1f} ms, "
              f"mín {min(ds)}, máx {max(ds)}; fora de 500±50 ms: {len(fora)}")
    for d, a, b in fora[:10]:
        print(f"    {d} ms entre seq {a['seq']} ({hora(a['ts'])}) e seq {b['seq']} ({hora(b['ts'])})"
              " — veja no .log se o enlace caiu nesse horário")

    print()
    if problemas == 0 and invalidas == 0:
        print("OK: seq único e crescente, contadores só crescendo, porIED presente e somando o total.")
        print("Se o Módulo 3 viu outra coisa no mesmo horário, os pacotes não vieram desta instância do M4.")
    else:
        print(f"{problemas} problema(s) encontrado(s).")


if __name__ == "__main__":
    main()

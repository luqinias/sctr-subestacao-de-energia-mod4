#!/usr/bin/env python3
"""Reproduz no Módulo 4 um registro de perturbação (modulo4_perturbacao_*.ndjson).

Abre uma conexão TCP por emissor (modulo + idOrigem), como os módulos reais, e envia cada pacote no mesmo
instante relativo em que ele chegou (campo "_t", em ms). Cada emissor também manda o heartbeat 1/1 a cada 1 s
(o registro não guarda os heartbeats), senão o Módulo 4 daria como perdido quem fica 3 s calado. Serve para repetir uma situação real na
demonstração ou para investigar um disparo com calma, sem depender dos outros módulos.

O seq de cada emissor é renumerado a partir de um valor maior que qualquer execução anterior, para o
Módulo 4 não tratar os pacotes como repetidos (use --seq-original para manter).

Uso:
  py reproduz.py                               (o registro mais recente em %LOCALAPPDATA%\\Modulo4\\logs)
  py reproduz.py arquivo.ndjson [--porta 5400] [--velocidade 0.5] [--repetir 3]
"""

from __future__ import annotations

import argparse
import glob
import json
import os
import socket
import sys
import time
from collections import defaultdict


def mais_recente() -> str:
    pasta = os.path.join(os.environ.get("LOCALAPPDATA", "."), "Modulo4", "logs")
    arquivos = glob.glob(os.path.join(pasta, "modulo4_perturbacao_*.ndjson"))
    if not arquivos:
        sys.exit(f"Nenhum registro de perturbação em {pasta}. Use o menu Registros › Gravar perturbação agora.")
    return max(arquivos, key=os.path.getmtime)


def main() -> None:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("arquivo", nargs="?", help="registro .ndjson (padrão: o mais recente)")
    p.add_argument("--host", default="127.0.0.1")
    p.add_argument("--porta", type=int, default=5400)
    p.add_argument("--velocidade", type=float, default=1.0, help="1 = tempo real; 0.5 = metade da velocidade")
    p.add_argument("--repetir", type=int, default=1, help="quantas vezes reproduzir")
    p.add_argument("--seq-original", action="store_true", help="não renumera o seq")
    args = p.parse_args()

    arquivo = args.arquivo or mais_recente()
    with open(arquivo, encoding="utf-8") as f:
        pacotes = [json.loads(linha) for linha in f if linha.strip()]
    if not pacotes:
        sys.exit("Registro vazio.")
    pacotes.sort(key=lambda x: x.get("_t", 0))
    emissores = sorted({(x["modulo"], x["idOrigem"]) for x in pacotes})
    print(f"{os.path.basename(arquivo)}: {len(pacotes)} pacotes de {len(emissores)} emissores, "
          f"{(pacotes[-1]['_t'] - pacotes[0]['_t']) / 1000:.1f} s")

    conexoes = {}
    for e in emissores:
        s = socket.create_connection((args.host, args.porta), timeout=3)
        s.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        conexoes[e] = s

    base_seq = int(time.time() * 1000)
    seqs: dict[tuple, int] = defaultdict(lambda: base_seq)
    ultimo_hb: dict[tuple, float] = defaultdict(float)

    def envia(e: tuple, pacote: dict) -> None:
        seqs[e] += 1
        if not args.seq_original or pacote.get("tipo") == "1/1":
            pacote["seq"] = seqs[e]
        pacote["ts"] = int(time.time() * 1000)
        conexoes[e].sendall((json.dumps(pacote, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8"))

    def heartbeats() -> None:
        agora = time.monotonic()
        for e in emissores:
            if agora - ultimo_hb[e] >= 1.0:
                ultimo_hb[e] = agora
                envia(e, {"tipo": "1/1", "versao": 1, "modulo": e[0], "idOrigem": e[1], "intervaloMs": 1000})

    try:
        for rodada in range(args.repetir):
            inicio = time.monotonic()
            t0 = pacotes[0]["_t"]
            for x in pacotes:
                alvo = (x["_t"] - t0) / 1000 / args.velocidade
                while (espera := alvo - (time.monotonic() - inicio)) > 0:
                    heartbeats()
                    time.sleep(min(espera, 0.2))
                heartbeats()
                envia((x["modulo"], x["idOrigem"]), {k: v for k, v in x.items() if k != "_t"})
            print(f"rodada {rodada + 1}: {len(pacotes)} pacotes enviados")
    finally:
        for s in conexoes.values():
            s.close()


if __name__ == "__main__":
    main()

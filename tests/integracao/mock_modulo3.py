#!/usr/bin/env python3
"""Mock do Módulo 3: recebe o que o Módulo 4 envia na porta 5300 (TR-04 v1.2, seção 3.5).

Para cada pacote recebido, o mock:
  - valida o 104/1 e o 104/2 contra os esquemas em schemas/ (se o pacote jsonschema estiver instalado);
  - confere se o seq de saída do Módulo 4 é crescente (contador único do 104/1, do 104/2 e do 1/1);
  - mede o intervalo entre 1/1 (esperado 1 s ± 100 ms, teste T8) e entre 104/2 (500 ms ± 50 ms, T16);
  - opcionalmente grava cada pacote em um arquivo NDJSON (--saida), com o instante de chegada.

Para os testes T8 e T16, --derrubar-em S --derrubar-por S fecha o servidor e a conexão depois de
S segundos e o reabre depois do tempo indicado.

Exemplo (roteiro da seção 3.7 do TR):
  python3 mock_modulo3.py --porta 5300
"""

from __future__ import annotations

import argparse
import json
import socket
import statistics
import threading
import time
from collections import Counter
from pathlib import Path

try:
    import jsonschema
except ImportError:  # o mock funciona sem validação de esquema
    jsonschema = None

PASTA_ESQUEMAS = Path(__file__).resolve().parent / "schemas"
TOLERANCIA = {"1/1": (1000, 100), "104/2": (500, 50)}  # (intervalo esperado, tolerância) em ms


class Verificador:
    """Estatísticas e conferências; uma instância compartilhada entre conexões."""

    def __init__(self, saida: Path | None) -> None:
        self._lock = threading.Lock()
        self.por_tipo: Counter[str] = Counter()
        self.erros_esquema: Counter[str] = Counter()
        self.json_invalido = 0
        self.seq_fora_de_ordem = 0
        self.ultimo_seq: int | None = None
        self.ultima_chegada: dict[str, float] = {}
        self.intervalos: dict[str, list[float]] = {"1/1": [], "104/2": []}
        self.conexoes = 0
        self.validadores = {}
        if jsonschema is not None:
            for tipo, arquivo in (("104/1", "104-1.schema.json"), ("104/2", "104-2.schema.json")):
                esquema = json.loads((PASTA_ESQUEMAS / arquivo).read_text(encoding="utf-8"))
                self.validadores[tipo] = jsonschema.Draft202012Validator(esquema)
        self.arquivo = saida.open("a", encoding="utf-8") if saida else None

    def nova_conexao(self) -> None:
        with self._lock:
            self.conexoes += 1
            # Depois de reconectar, o intervalo até o primeiro pacote não conta.
            self.ultima_chegada.clear()

    def processa(self, linha: bytes) -> None:
        chegada = time.monotonic()
        try:
            pacote = json.loads(linha)
            tipo = pacote["tipo"]
        except (ValueError, KeyError, TypeError):
            with self._lock:
                self.json_invalido += 1
            print(f"[mock] JSON inválido: {linha[:120]!r}", flush=True)
            return
        erros = []
        validador = self.validadores.get(tipo)
        if validador is not None:
            erros = [e.message for e in validador.iter_errors(pacote)]
        with self._lock:
            self.por_tipo[tipo] += 1
            if erros:
                self.erros_esquema[tipo] += 1
            seq = pacote.get("seq")
            if isinstance(seq, int):
                if self.ultimo_seq is not None and seq <= self.ultimo_seq:
                    self.seq_fora_de_ordem += 1
                self.ultimo_seq = seq
            if tipo in self.intervalos:
                anterior = self.ultima_chegada.get(tipo)
                if anterior is not None:
                    self.intervalos[tipo].append((chegada - anterior) * 1000)
                self.ultima_chegada[tipo] = chegada
            if self.arquivo is not None:
                registro = {"chegadaMs": int(time.time() * 1000), "pacote": pacote}
                self.arquivo.write(json.dumps(registro, ensure_ascii=False) + "\n")
                self.arquivo.flush()
        for e in erros:
            print(f"[mock] {tipo} fora do esquema: {e}", flush=True)

    def resumo(self) -> str:
        with self._lock:
            partes = [f"conexões={self.conexoes}",
                      "recebidos: " + (", ".join(f"{t}={n}" for t, n in sorted(self.por_tipo.items())) or "nenhum")]
            for tipo, valores in self.intervalos.items():
                if valores:
                    esperado, tol = TOLERANCIA[tipo]
                    fora = sum(1 for v in valores if abs(v - esperado) > tol)
                    partes.append(f"intervalo {tipo}: média {statistics.fmean(valores):.1f} ms, "
                                  f"mín {min(valores):.1f}, máx {max(valores):.1f}, "
                                  f"fora de {esperado}±{tol} ms: {fora}/{len(valores)}")
            partes.append(f"seq fora de ordem={self.seq_fora_de_ordem}")
            partes.append(f"JSON inválido={self.json_invalido}")
            if jsonschema is None:
                partes.append("esquemas NÃO validados (instale jsonschema)")
            else:
                partes.append("fora do esquema: " + (", ".join(f"{t}={n}" for t, n in self.erros_esquema.items()) or "0"))
            return "; ".join(partes)


def atende(conexao: socket.socket, verif: Verificador, parar: threading.Event) -> None:
    verif.nova_conexao()
    buffer = b""
    conexao.settimeout(0.2)
    with conexao:
        while not parar.is_set():
            try:
                dados = conexao.recv(65536)
            except socket.timeout:
                continue
            except OSError:
                break
            if not dados:
                break
            buffer += dados
            *linhas, buffer = buffer.split(b"\n")
            for linha in linhas:
                if linha.strip():
                    verif.processa(linha)
    print("[mock] conexão encerrada", flush=True)


def servidor(args: argparse.Namespace, verif: Verificador, parar_tudo: threading.Event) -> None:
    derrubado = False
    inicio = time.monotonic()
    while not parar_tudo.is_set():
        parar_ciclo = threading.Event()
        srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        srv.bind((args.host, args.porta))
        srv.listen()
        srv.settimeout(0.2)
        print(f"[mock] escutando {args.host}:{args.porta}", flush=True)
        threads: list[threading.Thread] = []
        while not parar_tudo.is_set():
            if (args.derrubar_em > 0 and not derrubado
                    and time.monotonic() - inicio >= args.derrubar_em):
                break
            try:
                conexao, origem = srv.accept()
            except socket.timeout:
                continue
            conexao.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            print(f"[mock] conexão de {origem[0]}:{origem[1]}", flush=True)
            t = threading.Thread(target=atende, args=(conexao, verif, parar_ciclo), daemon=True)
            t.start()
            threads.append(t)
        parar_ciclo.set()
        srv.close()
        for t in threads:
            t.join(timeout=1)
        if parar_tudo.is_set():
            break
        derrubado = True
        print(f"[mock] DERRUBADO por {args.derrubar_por:.1f} s", flush=True)
        parar_tudo.wait(args.derrubar_por)


def main() -> None:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--host", default="0.0.0.0", help="endereço de escuta (padrão 0.0.0.0)")
    p.add_argument("--porta", type=int, default=5300, help="porta de escuta (padrão 5300)")
    p.add_argument("--saida", type=Path, help="arquivo NDJSON para gravar os pacotes recebidos")
    p.add_argument("--duracao", type=float, default=0, help="segundos de execução (0 = até Ctrl+C)")
    p.add_argument("--derrubar-em", type=float, default=0, help="derruba o servidor após S segundos")
    p.add_argument("--derrubar-por", type=float, default=5.0, help="tempo fora do ar (padrão 5 s)")
    p.add_argument("--resumo-s", type=float, default=5.0, help="intervalo entre resumos (padrão 5 s)")
    args = p.parse_args()

    verif = Verificador(args.saida)
    parar = threading.Event()
    t = threading.Thread(target=servidor, args=(args, verif, parar), daemon=True)
    t.start()
    inicio = time.monotonic()
    try:
        while args.duracao <= 0 or time.monotonic() - inicio < args.duracao:
            time.sleep(args.resumo_s if args.duracao <= 0
                       else max(0.1, min(args.resumo_s, args.duracao - (time.monotonic() - inicio))))
            print(f"[mock {time.monotonic() - inicio:6.1f} s] {verif.resumo()}", flush=True)
    except KeyboardInterrupt:
        pass
    parar.set()
    t.join(timeout=2)
    print("[mock] final: " + verif.resumo(), flush=True)


if __name__ == "__main__":
    main()

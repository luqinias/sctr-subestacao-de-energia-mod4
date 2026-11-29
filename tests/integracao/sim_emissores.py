#!/usr/bin/env python3
"""Simulador dos emissores do Módulo 4 (porta 5400).

Abre uma conexão TCP por emissor, como no Contrato de Pacotes v1.1 (TR-04 v1.2, Tabela 2.5.1):
  - Módulo 1: uma conexão por MU (99/1 a cada 100 ms; com --evento, 99/2 a cada --taxa-ms);
  - Módulo 2: uma conexão (101/1, 101/2 e 102/10 de proteção);
  - Módulo 6: uma conexão por chave (102/1 a cada 1 s e 102/11 por comando);
  - Módulo 3: uma conexão (cópia do 102/10 manual do operador).
Todo emissor envia o heartbeat 1/1 a cada 1 s e reconecta a cada 500 ms.

Exemplo (roteiro da seção 3.7 do TR):
  python3 sim_emissores.py --mus 10 --chaves 10 --evento --taxa-ms 1

Com --udp, cada pacote vai em um datagrama UDP para a mesma porta (contingência do contrato, teste T13).

Injeção de falhas para os testes T3, T9 e T17 (--injetar, lista separada por vírgula):
  truncado, utf8, grande, tipo-desconhecido, campo-extra, sem-campo   (T3)
  lacuna, parar-mu                                                     (T9)
  duplicata, reenvio, versao2                                          (T17)
"""

from __future__ import annotations

import argparse
import json
import random
import socket
import threading
import time
from collections import Counter

INJECOES = {
    "truncado", "utf8", "grande", "tipo-desconhecido", "campo-extra", "sem-campo",
    "lacuna", "parar-mu", "duplicata", "reenvio", "versao2",
}

IDS_ATIVO = ["ALIM-01", "ALIM-02", "ALIM-03", "ALIM-04", "ALIM-05",
             "ALIM-06", "ALIM-07", "ALIM-08", "ALIM-09", "ALIM-10"]


def agora_ms() -> int:
    return int(time.time() * 1000)


class Estatisticas:
    """Contagem dos pacotes enviados, por tipo, compartilhada entre as threads."""

    def __init__(self) -> None:
        self._lock = threading.Lock()
        self.por_tipo: Counter[str] = Counter()
        self.linhas_invalidas = 0
        self.reconexoes = 0

    def conta(self, tipo: str) -> None:
        with self._lock:
            self.por_tipo[tipo] += 1

    def conta_invalida(self) -> None:
        with self._lock:
            self.linhas_invalidas += 1

    def conta_reconexao(self) -> None:
        with self._lock:
            self.reconexoes += 1

    def resumo(self) -> str:
        with self._lock:
            total = sum(self.por_tipo.values())
            tipos = ", ".join(f"{t}={n}" for t, n in sorted(self.por_tipo.items()))
            return (f"enviados={total} ({tipos}); linhas inválidas={self.linhas_invalidas}; "
                    f"reconexões={self.reconexoes}")


class Emissor(threading.Thread):
    """Uma conexão persistente com cabeçalho, seq e heartbeat próprios."""

    def __init__(self, nome: str, modulo: str, id_origem: int, args: argparse.Namespace,
                 estat: Estatisticas, parar: threading.Event) -> None:
        super().__init__(name=nome, daemon=True)
        self.modulo = modulo
        self.id_origem = id_origem
        self.args = args
        self.estat = estat
        self.parar_geral = parar
        self.parar_proprio = threading.Event()
        self.seq = 0
        self.versao = 1
        self.sock: socket.socket | None = None
        self.ultimo_hb = 0.0
        self.ultima_linha: bytes | None = None

    # ------------------------------------------------------------------ conexão
    def parado(self) -> bool:
        return self.parar_geral.is_set() or self.parar_proprio.is_set()

    def conecta(self) -> None:
        if self.args.udp:
            s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            s.connect((self.args.host, self.args.porta))  # destino padrão dos datagramas
            self.sock = s
            return
        while not self.parado():
            try:
                s = socket.create_connection((self.args.host, self.args.porta), timeout=2)
                s.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                s.settimeout(None)
                self.sock = s
                return
            except OSError:
                self.estat.conta_reconexao()
                time.sleep(0.5)  # reconexão a cada 500 ms (contrato)

    def envia_bytes(self, dados: bytes) -> bool:
        if self.sock is None:
            self.conecta()
        if self.sock is None:
            return False
        try:
            if self.args.udp:
                self.sock.send(dados)  # um JSON por datagrama
            else:
                self.sock.sendall(dados)
            return True
        except OSError:
            self.fecha()
            return False

    def fecha(self) -> None:
        if self.sock is not None:
            try:
                self.sock.close()
            except OSError:
                pass
            self.sock = None

    # ------------------------------------------------------------------ pacotes
    def cabecalho(self, tipo: str) -> dict:
        self.seq += 1
        return {"tipo": tipo, "versao": self.versao, "modulo": self.modulo,
                "idOrigem": self.id_origem, "seq": self.seq, "ts": agora_ms()}

    def envia(self, tipo: str, corpo: dict, sem: str | None = None) -> None:
        pacote = self.cabecalho(tipo)
        pacote.update(corpo)
        if sem is not None:
            pacote.pop(sem, None)
        linha = (json.dumps(pacote, ensure_ascii=False, separators=(",", ":")) + "\n").encode()
        if self.envia_bytes(linha):
            self.ultima_linha = linha
            self.estat.conta(tipo)

    def heartbeat_se_preciso(self) -> None:
        agora = time.monotonic()
        if agora - self.ultimo_hb >= 1.0:
            self.ultimo_hb = agora
            self.envia("1/1", {"intervaloMs": 1000})

    def injeta_linha(self, dados: bytes) -> None:
        if self.envia_bytes(dados):
            self.estat.conta_invalida()

    def run(self) -> None:
        self.conecta()
        try:
            self.executa()
        finally:
            self.fecha()

    def executa(self) -> None:  # sobrescrito pelas subclasses
        raise NotImplementedError


class MU(Emissor):
    """Módulo 1: um MU por conexão (idOrigem = idMU)."""

    def __init__(self, id_mu: int, *a) -> None:
        super().__init__(f"MU{id_mu}", "1", id_mu, *a)
        self.id_mu = id_mu

    def medidas(self, evento: bool) -> dict:
        base = self.args.ia_base
        corpo = {
            "idMU": self.id_mu, "idAtivo": IDS_ATIVO[(self.id_mu - 1) % len(IDS_ATIVO)],
            "modo": "EVENTO" if evento else "NORMAL",
            "janelaMs": 17 if evento else 100, "nPontos": 32 if evento else 64,
            "ia": round(base * (12 if evento else 1) + random.uniform(-1, 1), 2),
            "ib": round(base + random.uniform(-1, 1), 2),
            "ic": round(base + random.uniform(-1, 1), 2),
            "va": round(7967 + random.uniform(-20, 20), 1),
            "vb": round(7967 + random.uniform(-20, 20), 1),
            "vc": round(7967 + random.uniform(-20, 20), 1),
            "freq": round(60 + random.uniform(-0.02, 0.02), 3),
        }
        if evento:
            corpo["fasesDiscrepantes"] = ["A"]
            corpo["tsDeteccao"] = agora_ms()
        return corpo

    def injecoes(self) -> None:
        inj = self.args.injetar
        if self.id_mu == 1:
            if "truncado" in inj:
                self.injeta_linha(b'{"tipo":"99/1","versao":1,"modulo":"1","idOrigem":1,"seq\n')
            if "utf8" in inj:
                self.injeta_linha(b'{"tipo":"99/1","idAtivo":"\xff\xfe"}\n')
            if "grande" in inj:
                self.injeta_linha(b'{"tipo":"99/1","lixo":"' + b"x" * (70 * 1024) + b'"}\n')
            if "tipo-desconhecido" in inj:
                self.envia("999/9", {"qualquer": 1})
            if "campo-extra" in inj:
                corpo = self.medidas(False)
                corpo["campoExtra"] = 123
                self.envia("99/1", corpo)
            if "sem-campo" in inj:
                self.envia("99/1", self.medidas(False), sem="ia")
            if "duplicata" in inj:
                self.envia("99/1", self.medidas(False))
                if self.ultima_linha is not None and self.envia_bytes(self.ultima_linha):
                    self.estat.conta("99/1 (repetido)")
        if self.id_mu == 2 and "lacuna" in inj:
            # T9: seq 100 e depois 105 -> 4 pacotes perdidos
            self.seq = 99
            self.envia("99/1", self.medidas(False))
            self.seq = 104
            self.envia("99/1", self.medidas(False))

    def executa(self) -> None:
        inj = self.args.injetar
        if "versao2" in inj and self.id_mu in (1, 2):
            self.versao = 2
        periodo = self.args.taxa_ms / 1000 if self.args.evento else 0.1
        tipo = "99/2" if self.args.evento else "99/1"
        inicio = time.monotonic()
        injetou = False
        proximo = inicio
        while not self.parado():
            self.heartbeat_se_preciso()
            agora = time.monotonic()
            if not injetou and agora - inicio >= self.args.atraso_injecao:
                injetou = True
                self.injecoes()
                if "parar-mu" in inj and self.id_mu == self.args.mu_parar:
                    self.parar_proprio.set()  # T9: o MU para de enviar e fecha a conexão
                    break
            # Mantém a taxa sem acumular atraso: se ficou para trás, envia os que venceram.
            enviados = 0
            while proximo <= agora and enviados < 50:
                self.envia(tipo, self.medidas(self.args.evento))
                proximo += periodo
                enviados += 1
            if proximo < agora:
                proximo = agora
            time.sleep(max(0.0, min(proximo - time.monotonic(), 0.05)))


class Modulo2(Emissor):
    """Módulo 2: proteção (101/1, 101/2) e comando de chave 102/10 (PROTECAO)."""

    def __init__(self, *a) -> None:
        super().__init__("M2", "2", 1, *a)
        self.n_evento = 0

    def executa(self) -> None:
        proximo_evento = time.monotonic() + self.args.periodo_protecao
        while not self.parado():
            self.heartbeat_se_preciso()
            if time.monotonic() >= proximo_evento:
                proximo_evento += self.args.periodo_protecao
                self.evento_protecao()
            time.sleep(0.05)

    def evento_protecao(self) -> None:
        self.n_evento += 1
        id_evento = f"M2-{self.n_evento:06d}"
        id_mu = random.randint(1, max(1, self.args.mus))
        ativo = IDS_ATIVO[(id_mu - 1) % len(IDS_ATIVO)]
        ts_medida = agora_ms() - 3
        self.envia("101/1", {"idEvento": id_evento, "idMU": id_mu, "idAtivo": ativo,
                             "funcao": "50", "fases": ["A"], "correnteA": 180.2,
                             "pickupA": 100.0, "tsMedida": ts_medida})
        id_chave = random.randint(1, max(1, self.args.chaves))
        id_comando = f"2-{self.seq + 1}"
        envios = 3 if "reenvio" in self.args.injetar else 1
        for i in range(envios):  # reenvio a cada 50 ms, até 3 vezes (contrato, seção 8)
            self.envia("102/10", {"idComando": id_comando, "idChave": id_chave, "acao": "ABRIR",
                                  "origemComando": "PROTECAO", "idEvento": id_evento,
                                  "tsMedida": ts_medida})
            if i + 1 < envios:
                time.sleep(0.05)
        self.args.comandos.put(id_comando, id_chave, "ABRIR")
        time.sleep(0.2)
        self.envia("101/2", {"idEvento": id_evento, "idMU": id_mu, "idAtivo": ativo})


class Modulo3(Emissor):
    """Módulo 3: cópia do 102/10 manual do operador (idEvento "" e tsMedida 0)."""

    def __init__(self, *a) -> None:
        super().__init__("M3", "3", 1, *a)

    def executa(self) -> None:
        proximo = time.monotonic() + self.args.periodo_manual
        while not self.parado():
            self.heartbeat_se_preciso()
            if time.monotonic() >= proximo:
                proximo += self.args.periodo_manual
                id_chave = random.randint(1, max(1, self.args.chaves))
                id_comando = f"3-{self.seq + 1}"
                acao = random.choice(["ABRIR", "FECHAR"])
                self.envia("102/10", {"idComando": id_comando, "idChave": id_chave, "acao": acao,
                                      "origemComando": "OPERADOR", "idEvento": "", "tsMedida": 0})
                self.args.comandos.put(id_comando, id_chave, acao)
            time.sleep(0.05)


class Chave(Emissor):
    """Módulo 6: uma conexão por chave (idOrigem = idChave)."""

    def __init__(self, id_chave: int, *a) -> None:
        super().__init__(f"CH{id_chave}", "6", id_chave, *a)
        self.id_chave = id_chave
        self.estado = "FECHADA"
        self.modo = "MANUTENCAO" if id_chave == 1 and self.args.manutencao else "NORMAL"
        if self.modo == "MANUTENCAO":
            self.estado = "ABERTA"

    def estado_chave(self) -> dict:
        return {"idChave": self.id_chave, "idAtivo": IDS_ATIVO[(self.id_chave - 1) % len(IDS_ATIVO)],
                "idMU": self.id_chave, "estado": self.estado, "modo": self.modo}

    def executa(self) -> None:
        proximo_estado = time.monotonic()
        while not self.parado():
            self.heartbeat_se_preciso()
            agora = time.monotonic()
            if agora >= proximo_estado:
                proximo_estado += 1.0
                self.envia("102/1", self.estado_chave())
            for id_comando, acao in self.args.comandos.pega(self.id_chave):
                self.confirma(id_comando, acao)
            time.sleep(0.02)

    def confirma(self, id_comando: str, acao: str) -> None:
        alvo = "ABERTA" if acao == "ABRIR" else "FECHADA"
        if self.modo == "MANUTENCAO" and acao == "FECHAR":
            resultado = "REJEITADO"
        elif self.estado == alvo:
            resultado = "JA_NO_ESTADO"
        else:
            resultado = "EXECUTADO"
            self.estado = alvo
        corpo = {"idComando": id_comando, "idChave": self.id_chave, "resultado": resultado,
                 "estado": self.estado, "modo": self.modo, "tsExecucao": agora_ms()}
        repeticoes = 3 if "reenvio" in self.args.injetar else 1
        for _ in range(repeticoes):  # o Módulo 6 repete o 102/11 a cada reenvio do comando
            self.envia("102/11", corpo)
        if resultado == "EXECUTADO":
            self.envia("102/1", self.estado_chave())  # 102/1 também a cada mudança


class Comandos:
    """Entrega às chaves simuladas os comandos 102/10 enviados por M2 e M3."""

    def __init__(self) -> None:
        self._lock = threading.Lock()
        self._pendentes: dict[int, list[tuple[str, str]]] = {}

    def put(self, id_comando: str, id_chave: int, acao: str) -> None:
        with self._lock:
            self._pendentes.setdefault(id_chave, []).append((id_comando, acao))

    def pega(self, id_chave: int) -> list[tuple[str, str]]:
        with self._lock:
            return self._pendentes.pop(id_chave, [])


def le_argumentos() -> argparse.Namespace:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--host", default="127.0.0.1", help="endereço do Módulo 4 (padrão 127.0.0.1)")
    p.add_argument("--porta", type=int, default=5400, help="porta do Módulo 4 (padrão 5400)")
    p.add_argument("--mus", type=int, default=10, help="quantidade de MUs, uma conexão cada (padrão 10)")
    p.add_argument("--chaves", type=int, default=10, help="quantidade de chaves do Módulo 6 (padrão 10)")
    p.add_argument("--sem-m2", action="store_true", help="não simula o Módulo 2")
    p.add_argument("--sem-m3", action="store_true", help="não simula o 102/10 manual do Módulo 3")
    p.add_argument("--evento", action="store_true", help="MUs em modo evento (99/2 a cada --taxa-ms)")
    p.add_argument("--taxa-ms", type=float, default=1.0, help="período do 99/2 no modo evento (padrão 1 ms)")
    p.add_argument("--ia-base", type=float, default=12.0, help="corrente base dos MUs, em A (padrão 12)")
    p.add_argument("--periodo-protecao", type=float, default=5.0, help="segundos entre eventos do M2")
    p.add_argument("--periodo-manual", type=float, default=10.0, help="segundos entre comandos do M3")
    p.add_argument("--manutencao", action="store_true", help="chave 1 em modo MANUTENCAO")
    p.add_argument("--udp", action="store_true", help="envia datagramas UDP em vez de usar TCP (contingência)")
    p.add_argument("--duracao", type=float, default=0, help="segundos de execução (0 = até Ctrl+C)")
    p.add_argument("--injetar", default="", help="falhas a injetar: " + ", ".join(sorted(INJECOES)))
    p.add_argument("--atraso-injecao", type=float, default=2.0, help="segundos até injetar (padrão 2)")
    p.add_argument("--mu-parar", type=int, default=7, help="MU que para com 'parar-mu' (padrão 7)")
    args = p.parse_args()
    args.injetar = {x.strip() for x in args.injetar.split(",") if x.strip()}
    desconhecidas = args.injetar - INJECOES
    if desconhecidas:
        p.error("injeção desconhecida: " + ", ".join(sorted(desconhecidas)))
    args.comandos = Comandos()
    return args


def main() -> None:
    args = le_argumentos()
    estat = Estatisticas()
    parar = threading.Event()
    emissores: list[Emissor] = [MU(i, args, estat, parar) for i in range(1, args.mus + 1)]
    if not args.sem_m2:
        emissores.append(Modulo2(args, estat, parar))
    emissores += [Chave(i, args, estat, parar) for i in range(1, args.chaves + 1)]
    if not args.sem_m3:
        emissores.append(Modulo3(args, estat, parar))
    print(f"Conectando {len(emissores)} emissores a {args.host}:{args.porta} ...", flush=True)
    for e in emissores:
        e.start()
    inicio = time.monotonic()
    try:
        while args.duracao <= 0 or time.monotonic() - inicio < args.duracao:
            time.sleep(min(5.0, max(0.1, args.duracao - (time.monotonic() - inicio)))
                       if args.duracao > 0 else 5.0)
            print(f"[{time.monotonic() - inicio:6.1f} s] {estat.resumo()}", flush=True)
    except KeyboardInterrupt:
        pass
    parar.set()
    for e in emissores:
        e.join(timeout=2)
    print("Final: " + estat.resumo(), flush=True)


if __name__ == "__main__":
    main()

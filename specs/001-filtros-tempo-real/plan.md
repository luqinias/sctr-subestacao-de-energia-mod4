# Implementation Plan: Módulo 4 — Filtragem de Parâmetros e Eventos em Tempo Real

**Branch**: `001-filtros-tempo-real` | **Date**: 2026-10-29 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/001-filtros-tempo-real/spec.md`

## Summary

Aplicação desktop que atua como servidor TCP (porta 5400) para os Módulos 1, 2, 3 (comando manual
`102/10`) e 6 e como cliente do Módulo 3 (porta 5300). Cada conexão aceita roda em uma thread de recepção; cada
condição cadastrada roda em uma thread de avaliação com fila própria; uma thread de saída envia
`104/1` e heartbeat `1/1`; uma thread de supervisão aplica a regra dos 3 s. Contadores ficam em
memória, protegidos por exclusão mútua. Uma interface Windows Forms gerencia condições e mostra
contadores, conexões e log. O entregável acadêmico é o relatório TR-04 no formato do modelo do
professor, com diagramas equivalentes aos do modelo.

## Technical Context

**Language/Version**: C# 12 / .NET 8 (Windows Forms), como na Prática 1

**Primary Dependencies**: `System.Net.Sockets`, `System.Text.Json`,
`System.Collections.Concurrent` (`BlockingCollection`), `System.Threading`

**Storage**: arquivo JSON local para condições (P3); sem banco de dados

**Testing**: xUnit para parser, inferência e contadores; simuladores de emissor e de Módulo 3
em Python para testes de integração e estresse

**Target Platform**: Windows 10/11 em computador industrial ou de bancada com NTP

**Project Type**: desktop-app (STR, multithread)

**Performance Goals**: 10 000 pacotes/s de entrada (10 MUs a 1 ms); avaliação concluída em até
5 ms e `104/1` enviado em até 20 ms (p99); metas do módulo a confirmar

**Constraints**: nenhuma espera bloqueante na recepção; filas limitadas (4096 por condição,
1024 na saída); linha NDJSON de até 64 KiB; reconexão a cada 500 ms; 3 s sem pacote =
emissor perdido

**Scale/Scope**: até 22 conexões de entrada (10 MUs, Módulo 2, uma por chave
do Módulo 6 com até 10 chaves, Módulo 3), até 10 condições
ativas, até 8 termos por condição, 1 enlace de saída

## Constitution Check

*GATE: passar antes da pesquisa; reavaliar após o desenho.*

| Princípio | Verificação | Resultado |
|---|---|---|
| I. Contrato v1.1 | Somente `104/1` e `1/1` na saída; nenhum campo novo; porta 5400/5300 | Passa |
| II. Concorrência explícita | Thread por conexão, por condição, de saída e de supervisão; locks e filas limitadas | Passa |
| III. Robustez | Descarte de linha inválida, tipo/campo ignorado, 3 s, reconexão 500 ms, isolamento de falhas | Passa |
| IV. Independência | Opera sem Módulo 3; contadores locais | Passa |
| V. Rastreabilidade | Matriz requisito x cenário x teste no TR | Passa (a gerar) |
| VI. Reprodutibilidade | Repositório, quickstart, simuladores | Passa |
| VII. Simplicidade | `&&` e relacionais na v1.0; extensões versionadas | Passa |

Reavaliação pós-desenho (Fase 1): sem violações; ver Complexity Tracking.

## Project Structure

### Documentation (this feature)

```text
specs/001-filtros-tempo-real/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── pacotes-recebidos.md
│   ├── 104-1.schema.json
│   └── gramatica-condicoes.md
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── Filtros.Core/        # Pacote, Condicao, Parser, Inferencia, Contadores, Catalogo de campos
├── Filtros.Net/         # Listener TCP, Receptor por conexao, EmissorM3, Watchdog
└── Filtros.App/         # Windows Forms: tela principal, editor de condicoes, log
tests/
├── Filtros.Tests/       # xUnit: parser, inferencia, contadores, throttle
└── integracao/          # scripts Python: simulador de emissores, mock do Modulo 3, estresse
docs/
└── TR-04/               # relatorio tecnico, figuras e fontes dos diagramas
```

**Structure Decision**: três projetos .NET (núcleo sem dependência de interface, rede e
aplicação) para testar o núcleo sem interface e manter a rede isolada da UI.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|---|---|---|
| Intervalo mínimo de reenvio do `104/1` por condição e origem | 10 MUs a 1 ms inundariam o Módulo 3 (meta de 200 ms de exibição) | Enviar um `104/1` por pacote satisfeito pode gerar até 10 000 mensagens/s por condição |
| Fila e thread por condição (não um laço único) | Requisito explícito do módulo e isolamento de falhas | Um laço único avalia todas as condições em série e acopla seus tempos |

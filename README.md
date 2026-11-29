# Módulo 4 – Filtragem de parâmetros e eventos em tempo real

Projeto da disciplina de Sistemas em Tempo Real (STR) – UFU, Engenharia de Computação.
Autor: José Lucas Lira Bizil (12411ECP005). Orientação: Prof. Alan Petrônio Pinheiro.

Parte do sistema supervisório de uma subestação (IEC 61850) formado por seis módulos que trocam
pacotes JSON sobre TCP, um por linha (NDJSON), segundo o Contrato de Pacotes do grupo.

## O que o módulo faz

- Escuta na porta **5400** e recebe cópias dos pacotes dos Módulos 1 (MUs), 2 (proteção),
  3 (comando manual) e 6 (chaves): `1/1`, `99/1`, `99/2`, `101/1`, `101/2`, `102/1`, `102/10`, `102/11`.
- O operador cadastra condições em tempo de execução, como `ia > 15 && idMU == 3`.
  Cada condição é avaliada em uma thread própria.
- Conta as ocorrências no total, por IED e por condição.
- Envia ao Módulo 3 (porta **5300**) o `104/1` quando uma condição é atendida, o relatório
  periódico `104/2` a cada 0,5 s e o heartbeat `1/1` a cada 1 s.

## Estrutura

```text
src/
  Filtros.Core/   pacotes, catálogo de campos, linguagem de condições, contadores
  Filtros.Net/    servidor TCP, receptores, threads de condição, emissor ao Módulo 3, watchdog
  Filtros.App/    interface Windows Forms
tests/
  Filtros.Tests/  testes unitários (xUnit)
  integracao/     simuladores dos emissores e do Módulo 3 (Python)
docs/
  TR-04_Modulo4.pdf   reporte técnico (versão final)
```

## Requisitos

- .NET 8 SDK (a interface Windows Forms roda no Windows 10/11).
- Python 3.11 ou superior para os simuladores.

## Estado

Em construção (Entrega 2). As instruções de compilação, execução e testes serão
completadas junto com o código.

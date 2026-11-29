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

- Windows 10/11 com o .NET 8 SDK (`winget install Microsoft.DotNet.SDK.8`).
- Python 3.11 ou superior para os simuladores (Windows, Linux ou WSL).

## Compilar e testar

```bash
dotnet build Filtros.sln
dotnet test Filtros.sln
dotnet run --project src/Filtros.App
```

No WSL, use o SDK do Windows (`"/mnt/c/Program Files/dotnet/dotnet.exe"`), passando os caminhos
no formato do Windows (`wslpath -w`). O SDK do .NET do Linux não compila Windows Forms.

## Simuladores (testes de integração)

```bash
cd tests/integracao
python3 -m venv .venv && .venv/bin/pip install -r requirements.txt   # jsonschema, para validar o 104/1 e o 104/2

# Mock do Módulo 3 na porta 5300: valida os pacotes e mede os intervalos do 1/1 e do 104/2
.venv/bin/python mock_modulo3.py --porta 5300

# Emissores na porta 5400: 10 MUs em modo evento (99/2 a cada 1 ms), Módulo 2, 10 chaves e Módulo 3
.venv/bin/python sim_emissores.py --mus 10 --chaves 10 --evento --taxa-ms 1
```

Use `--help` em cada script para ver as opções, inclusive a injeção de falhas dos testes T3, T9 e T17
(`--injetar truncado,utf8,grande,tipo-desconhecido,campo-extra,sem-campo,lacuna,parar-mu,duplicata,reenvio,versao2`)
e a queda programada do Módulo 3 dos testes T8 e T16 (`--derrubar-em 10 --derrubar-por 5`).

Com o WSL em modo de rede espelhado (`networkingMode=mirrored`), os simuladores no WSL e o módulo
no Windows se comunicam por `127.0.0.1` nos dois sentidos.

**Medições de tempo:** o relógio do WSL 2 pode divergir alguns por cento do relógio do Windows (medido:
um intervalo de 1000 ms do Windows aparece como ~920 ms no WSL). Para conferir os intervalos do 1/1 e do
104/2 (testes T8 e T16), rode o `mock_modulo3.py` com o Python do Windows ou no computador do Módulo 3.
Os testes automatizados (`dotnet test`) medem esses intervalos no próprio Windows.

## Estado

Em construção (Entrega 2).

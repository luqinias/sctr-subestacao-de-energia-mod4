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

Tudo roda no Windows 10/11:

- .NET 8 SDK: `winget install Microsoft.DotNet.SDK.8`
- Python 3.11 ou superior para os simuladores: `winget install Python.Python.3.12` (o comando `py` vem junto)

Os comandos abaixo são para o PowerShell, a partir da pasta do repositório.

## Compilar e testar

```powershell
dotnet build Filtros.sln
dotnet test Filtros.sln
```

## Executar o módulo

```powershell
dotnet run --project src\Filtros.App
```

Opções (depois de `--`), todas opcionais:

| Opção | Padrão | Para quê |
|---|---|---|
| `--porta 5400` | 5400 | Porta em que o módulo escuta os emissores |
| `--m3 IP:5300` | `127.0.0.1:5300` | Endereço do Módulo 3 (o IP do supervisório é informado no dia; não fica fixo no código) |
| `--ntp servidor` ou `--ntp off` | `time.windows.com` | Aviso de relógio fora de sincronia (mais de 100 ms) |
| `--condicoes arquivo` ou `--condicoes off` | `%LOCALAPPDATA%\Modulo4\condicoes.json` | Condições gravadas a cada cadastro ou remoção; ao reabrir, voltam ativas com ids novos |
| `--udp` | desligado | Também escuta datagramas UDP na porta de recepção (contingência do contrato) |

Exemplos:

```powershell
# Supervisório em outro computador da rede
dotnet run --project src\Filtros.App -- --m3 192.168.0.20:5300

# Laboratório sem internet, sem gravar condições e com a contingência UDP
dotnet run --project src\Filtros.App -- --ntp off --condicoes off --udp
```

Antes da demonstração, ligue o serviço de horário do Windows (PowerShell como administrador):

```powershell
net start w32time
w32tm /resync
```

A janela segue a Figura 2.4.3.1 do TR: ❶ estado do servidor, do enlace e do NTP; ❷ condições, uma thread
cada; ❸ botões; ❹ editor com validação a cada tecla; ❺ contadores por IED; ❻ emissores; ❼ log;
❽ latências p99 e filas. O menu **Testes** tem a injeção de falha (T10), o atraso artificial que enche a
fila de uma condição (T6) e a medição de speedup com 1 thread e N threads (T15).

### Encerrar o módulo e liberar as portas

Feche a janela (ou **Arquivo › Sair**): o módulo encerra as threads e libera a porta 5400. Se a porta continuar
ocupada (janela esquecida aberta, programa travado, simulador em outro terminal), a próxima instância mostra
`Servidor: ERRO` no painel ❶. Para ver quem está usando as portas do projeto e encerrar:

```powershell
# Quem está escutando nas portas 5400 (Módulo 4) e 5300 (Módulo 3 / mock)
Get-NetTCPConnection -LocalPort 5400,5300 -State Listen -ErrorAction SilentlyContinue |
  ForEach-Object { Get-Process -Id $_.OwningProcess } | Select-Object Id, ProcessName, StartTime

# Encerra o Módulo 4 aberto
Stop-Process -Name Filtros

# Encerra o que estiver segurando a porta 5400 (qualquer processo)
Get-NetTCPConnection -LocalPort 5400 -State Listen | ForEach-Object { Stop-Process -Id $_.OwningProcess }
```

Os simuladores Python param com **Ctrl+C** no terminal deles (ou sozinhos, com `--duracao`). Se ficou algum
rodando em segundo plano:

```powershell
Get-CimInstance Win32_Process -Filter "Name='python.exe'" |
  Where-Object { $_.CommandLine -match 'sim_emissores|mock_modulo3|servidor_teste' } |
  ForEach-Object { Stop-Process -Id $_.ProcessId }
```

## Simuladores (testes de integração)

Uma vez, para criar o ambiente Python (instala o `jsonschema`, que valida o 104/1 e o 104/2):

```powershell
cd tests\integracao
py -m venv .venv
.venv\Scripts\python -m pip install -r requirements.txt
```

Depois, cada um em um terminal (o módulo também precisa estar aberto):

```powershell
# Mock do Módulo 3 na porta 5300: valida os pacotes e mede os intervalos do 1/1 e do 104/2
.venv\Scripts\python mock_modulo3.py --porta 5300

# Emissores na porta 5400: 10 MUs em modo evento (99/2 a cada 1 ms), Módulo 2, 10 chaves e Módulo 3
.venv\Scripts\python sim_emissores.py --mus 10 --chaves 10 --evento --taxa-ms 1
```

Use `--help` em cada script para ver as opções, inclusive:

- falhas dos testes T3, T9 e T17: `--injetar truncado,utf8,grande,tipo-desconhecido,campo-extra,sem-campo,lacuna,parar-mu,duplicata,reenvio,versao2`
- queda programada do Módulo 3 (T8 e T16): `--derrubar-em 10 --derrubar-por 5`
- datagramas UDP em vez de TCP (T13): `sim_emissores.py --udp`

O kit de conexão do Módulo 3 (`servidor_teste.py`, do colega do Módulo 3) também serve de supervisório de teste
na porta 5300.

## Roteiro de reprodução (testes T1 a T17 do TR)

1. Compile e rode os testes automatizados: `dotnet test Filtros.sln` (cerca de 10 s; todos devem passar).
2. Suba o mock do Módulo 3 (`mock_modulo3.py --porta 5300`) e o módulo (`dotnet run --project src\Filtros.App`).
   Confira ESCUTANDO e CONECTADO no painel ❶.
3. Cadastre `ia > 15 && idMU == 3` no editor ❹: idCondicao 1 e tipos 99/1 e 99/2.
4. Envie a carga: `sim_emissores.py --mus 10 --chaves 10 --evento --taxa-ms 1`.
5. Siga a tabela.

| Teste | Automatizado (`dotnet test`) | Na demonstração |
|---|---|---|
| T1 Conexões simultâneas | `ServidorRecepcaoTests.T1_*` | Passo 4: 22 emissores ATIVOS no painel ❻ |
| T2 Interpretação dos tipos | `ProcessadorRecepcaoTests.T2_*` | Condições sobre `estado`, `acao`, `funcao` e `modo == "MANUTENCAO"` (simulador com `--manutencao`) |
| T3 Entradas inválidas | `ServidorRecepcaoTests.T3_*`, `ProcessadorRecepcaoTests.T3_*` | `--injetar truncado,utf8,grande,tipo-desconhecido,campo-extra,sem-campo`: descartes no log ❼ |
| T4 Linguagem | `ValidadorCondicaoTests.T4_*` | Digitar condições inválidas no editor ❹ (código e coluna do erro) |
| T5 Inferência de tipos | `ValidadorCondicaoTests.T5_*` | `ia > 15 && estado == "ABERTA"` (inatingível); `ia > 15` com 101/1 marcado (contraditória) |
| T6 Rajada e antirrajada | `GerenciaCondicoesTests.T6_*`, `Antirrajada_*` | Passo 4 com 10 condições; menu Testes › Atrasar a condição (fila cheia) |
| T7 Cadastro sob carga | `GerenciaCondicoesTests.T7_*`, `Cadastro_durante_a_rajada_*` | Adicionar, pausar, retomar e remover durante o passo 4 |
| T8 Enlace com o Módulo 3 | `EmissorModulo3Tests.T8_*` | `mock_modulo3.py --derrubar-em 10 --derrubar-por 5` |
| T9 Emissor perdido e lacunas | `ServidorRecepcaoTests.T9_*`, `ProcessadorRecepcaoTests.T9_*` | `--injetar parar-mu,lacuna`: MU 7 PERDIDO e 4 perdidos no MU 2 (painel ❻) |
| T10 Isolamento de falha | `GerenciaCondicoesTests.T10_*` | Menu Testes › Injetar falha: só a condição selecionada vai a FALHA |
| T11 Conformidade do 104/1 | `EmissorModulo3Tests.T11_*`, `PacotesSaidaTests` | O mock valida cada 104/1 contra `schemas/104-1.schema.json` |
| T12 Contadores | `Modulo4Tests.T12_*`, `ContadoresTests` | Totais do painel ❺ (soma por IED = ocorrências) |
| T13 Encerramento e persistência | `Fase8Tests.T13_*`, `ServidorRecepcaoTests.T13_*` | Fechar sob carga e reabrir: condições de volta com ids novos; `--udp` com `sim_emissores.py --udp` |
| T14 Porta ocupada | `ServidorRecepcaoTests.T14_*` | Abrir duas instâncias: a segunda mostra ERRO e tenta a cada 500 ms |
| T15 Latência, speedup e interface | `HistogramaLatenciaTests`, `InterfaceSuporteTests` | Barra ❽ (p99) durante o passo 4; menu Testes › Medir speedup; aviso de NTP no painel ❶ |
| T16 Relatório 104/2 | `Modulo4Tests.T12_e_T16_*`, `EmissorModulo3Tests.T8_e_T16_*` | O mock valida cada 104/2 e mede o intervalo (500 ± 50 ms) |
| T17 Duplicatas e versão | `ProcessadorRecepcaoTests.T17_*` | `--injetar duplicata,reenvio,versao2`: duplicados no painel ❺ e um aviso por emissor no log |

## Estado

Código completo das fases 1 a 8 (Entrega 2). Falta a validação do roteiro por um colega (req. 3.5 do TR).

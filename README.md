# Módulo 4 – Filtragem de parâmetros e eventos em tempo real

Projeto da disciplina de Sistemas em Tempo Real (STR) – UFU, Engenharia de Computação.
Autor: José Lucas Lira Bizil (12411ECP005). Orientação: Prof. Alan Petrônio Pinheiro.

Parte do sistema supervisório de uma subestação (IEC 61850) formado por seis módulos que trocam pacotes JSON sobre
TCP, um por linha (NDJSON), segundo o Contrato de Pacotes do grupo. A teoria, os requisitos, os diagramas e os
resultados medidos estão no **reporte técnico [`docs/TR-04_Modulo4.pdf`](docs/TR-04_Modulo4.pdf)**; este README
mostra como compilar, executar, testar e onde cada parte está no código.

## Requisitos do professor: checklist

O enunciado ("Sugestões de trabalho para a disciplina de STR", item 2.1-d) pede ao Módulo 4 regras dinâmicas do
tipo "I<sub>A</sub> > 300" sobre os pacotes do Módulo 1: (a) criar eventos dinamicamente; (b) contar os eventos
no total e por IED; (c) identificar com base nos dados do Módulo 1; (d) enviar um relatório JSON ao Módulo 3 a
cada 0,5 s.

| # | Requisito | Situação | Onde ver na janela | Código |
|---|---|---|---|---|
| R1 | Regra = parâmetro do Módulo 1 + operador `<`, `=`, `>` + valor (ex.: `IA > 300`) | OK | Editor ❹ | [`AnalisadorCondicao.cs`](src/Filtros.Core/Condicoes/AnalisadorCondicao.cs), [`ValidadorCondicao.cs`](src/Filtros.Core/Condicoes/ValidadorCondicao.cs) |
| R2 | (a) Criar *n* regras dinamicamente, com o módulo recebendo | OK | Painel ❷ e botões ❸ | [`GerenciaCondicoes.cs`](src/Filtros.Net/Condicoes/GerenciaCondicoes.cs), [`CondicaoAtiva.cs`](src/Filtros.Net/Condicoes/CondicaoAtiva.cs) |
| R3 | (b) Contar os eventos no total e por IED | OK | Painéis ❶ e ❺ | [`Contadores.cs`](src/Filtros.Core/Estatistica/Contadores.cs) |
| R4 | (c) Identificar com base no recebimento dos dados do Módulo 1 | OK | Painel ❻ | [`ServidorRecepcao.cs`](src/Filtros.Net/Recepcao/ServidorRecepcao.cs), [`ProcessadorRecepcao.cs`](src/Filtros.Net/Recepcao/ProcessadorRecepcao.cs) |
| R5 | (d) Relatório JSON (`104/2`) ao Módulo 3 a cada 0,5 s | OK | Painel ❶ (enlace M3) | [`EmissorModulo3.cs`](src/Filtros.Net/Saida/EmissorModulo3.cs), [`PacotesSaida.cs`](src/Filtros.Core/Saida/PacotesSaida.cs) |
| E1 | Código-fonte em um repositório Git | OK | — | Este repositório |
| E2 | Relatório técnico em PDF | OK | — | [`docs/TR-04_Modulo4.pdf`](docs/TR-04_Modulo4.pdf) (TR-04 v1.3, versão final) |
| E3 | Apresentação de 10 a 20 min com o sistema todo | OK | — | Apresentada em 08/12/2026; para repetir sozinho, seção 3.6 |

Formato dos pacotes enviados ao Módulo 3 (`104/1`, `104/2`): esquemas em
[`tests/integracao/schemas/`](tests/integracao/schemas/) e TR seção 3.4.

**Sumário:** [1. Como o módulo funciona](#1-como-o-módulo-funciona) ·
[2. Threads e máquinas de estados](#2-threads-e-máquinas-de-estados) ·
[3. Compilar, executar e testar](#3-compilar-executar-e-testar) ·
[3.6 Roteiro T1–T18](#36-roteiro-de-reprodução-testes-t1-a-t18-do-tr) · [4. A janela](#4-a-janela) ·
[5. Relógio e logs](#5-relógio-ntp-e-logs-em-disco) · [6. Adicionais](#6-adicionais-além-do-enunciado) ·
[7. Estrutura do repositório](#7-estrutura-do-repositório)

## 1. Como o módulo funciona

O Módulo 4 é um **filtro**: recebe cópias dos pacotes dos outros módulos, avalia sobre eles as condições que o
operador cadastrou (por exemplo `ia > 15 && idMU == 3`) e avisa o Módulo 3 (supervisório) quando uma condição é
atendida (`104/1`), além de mandar o relatório `104/2` a cada 0,5 s e o heartbeat `1/1` a cada 1 s.

```text
  Módulo 1 – 10 MUs  ──┐
  Módulo 2 – proteção ─┤   TCP     ┌──────────────────────┐   TCP     ┌──────────────────────┐
  Módulo 6 – 10 chaves ┼────────►  │  MÓDULO 4            │ ───────►  │  MÓDULO 3            │
  Módulo 3 – comando   ┘  :5400    │  servidor na 5400    │  :5300    │  supervisório        │
             manual                │  cliente da 5300     │           │  servidor na 5300    │
                                   └──────────────────────┘           └──────────────────────┘
```

- **Servidor na 5400:** os outros módulos conectam no M4 (eles precisam do IP deste computador).
- **Cliente da 5300:** o M4 conecta no Módulo 3, informado com `--m3 IP`. Sem `--m3`, usa `127.0.0.1:5300`, onde
  roda o mock dos testes locais.
- Os dois lados reconectam sozinhos a cada 500 ms; a ordem em que os módulos são abertos não importa.

## 2. Threads e máquinas de estados

Cada tarefa tem a sua thread, para que nenhuma trave as outras:

| Thread | Quantas | O que faz | Por quê |
|---|---|---|---|
| Aceitadora | 1 | Escuta a porta 5400 e aceita as conexões | Um emissor novo nunca espera outro |
| Receptor | 1 por conexão (até 22) | Lê as linhas NDJSON, valida, controla `seq` e vivacidade, conta e entrega às condições | Um emissor lento ou com defeito não atrasa os outros |
| Condição | 1 por condição | Avalia a regra em cada pacote de interesse, conta e gera o `104/1` (antirrajada de 100 ms) | Condições independentes; uma em falha não derruba as demais. Fila própria de 4.096 (descarta o mais antigo) |
| Emissor M3 | 1 | Única que escreve no socket do Módulo 3: `104/1`, `104/2` a cada 500 ms e `1/1` a cada 1 s, com seq único | Um só escritor garante pacotes inteiros e em ordem. Fila de saída de 1.024 |
| Watchdog | 1 | A cada 500 ms marca emissores ATRASADOS (2 s) e PERDIDOS (3 s) | Regra do contrato |
| Log, avisos, registrador | 0 ou 1 cada | Gravação em disco e mensagens, em prioridade abaixo do normal | Disco e rede externa nunca atrasam a recepção |
| NTP, receptor UDP | 0 ou 1 cada | Mede o desvio do relógio a cada 60 s; recebe datagramas com `--udp` | Cada um isolado na sua thread |
| Interface | 1 | A cada 500 ms lê uma cópia dos contadores e redesenha | Nenhuma thread de trabalho toca na tela |

Sincronização: `lock` curto (sem E/S dentro), fila limitada com `SemaphoreSlim`, vetor de condições *copy-on-write*
com `Volatile`, contadores e trocas de estado com `Interlocked`, pausa com `ManualResetEventSlim` e encerramento
com `CancellationToken` + `Join`.

### 2.1 Máquinas de estados

Cada máquina diz em que estado algo está, que evento o tira dali e para onde vai. Diagramas, tabelas e o link para a
linha de cada transição: **[docs/MAQUINAS_DE_ESTADO.md](docs/MAQUINAS_DE_ESTADO.md)** (figuras PNG em
[`docs/maquinas-de-estado/`](docs/maquinas-de-estado/)).

| Máquina | Estados |
|---|---|
| Aplicação (TR 2.4.2.1) | E1 Inicialização → E3 Iniciando serviços → E4 Operação normal ⇄ E5 Operação degradada → E6 Encerramento; E2 Erro de inicialização |
| Condição (TR 2.4.2.2) | CRIADA → ATIVA ⇄ PAUSADA → ENCERRANDO → ENCERRADA; RECUSADA; FALHA |
| Conexão (TR 2.4.2.3) | CONECTADA → IDENTIFICADA → ATIVA ⇄ ATRASADA → PERDIDA → ENCERRADA |
| Emissor | ATIVO ⇄ ATRASADO → PERDIDO |
| Regra temporal (por emissor) | NORMAL → PENDENTE → DISPARADA → NORMAL; AGUARDANDO_B |
| Enlace com o M3 | DESCONECTADO → CONECTANDO → CONECTADO |
| Servidor / NTP | PARADO, ESCUTANDO, ERRO, ENCERRADO / SINCRONIZADO, DESSINCRONIZADO, SEM_RESPOSTA |

No código, cada transição tem na linha de cima um comentário `// FSM <máquina>: ORIGEM → DESTINO (evento)`; a busca
por `// FSM` (`Ctrl+Shift+F` no VS Code) lista todas. O estado da aplicação aparece ao vivo na barra de status.

## 3. Compilar, executar e testar

### 3.1 Pré-requisitos e compilação

Windows 10/11, com:

- .NET 8 SDK: `winget install Microsoft.DotNet.SDK.8`
- Python 3.11 ou superior, só para os simuladores: `winget install Python.Python.3.12`

No PowerShell, na pasta do repositório:

```powershell
dotnet build Filtros.sln   # compila tudo
dotnet test Filtros.sln    # testes automatizados (cerca de 15 s; todos devem passar)
```

### 3.2 Executar e opções

```powershell
dotnet run --project src\Filtros.App                                     # teste local, com o mock (3.4)
dotnet run --project src\Filtros.App -- --m3 IP_DO_MODULO_3:5300         # em rede, com o Módulo 3 real
dotnet run --project src\Filtros.App -- --ntp off --condicoes off --udp  # sem internet, do zero, com UDP
```

O `--` separa as opções do `dotnet` das opções do módulo. Todas são opcionais e a ordem não importa:

| Opção | Padrão | Para que serve |
|---|---|---|
| `--m3 IP[:porta]` | `127.0.0.1:5300` | Onde está o Módulo 3 |
| `--porta N` | `5400` | Porta de recepção (útil para uma segunda cópia de teste) |
| `--ntp servidor` \| `off` | `a.ntp.br` | Servidor para **medir** o desvio do relógio (seção 5) |
| `--condicoes arquivo` \| `off` | `%LOCALAPPDATA%\Modulo4\condicoes.json` | Onde as condições são gravadas; `off` começa do zero |
| `--logs pasta` \| `off` | `%LOCALAPPDATA%\Modulo4\logs` | Pasta do log em disco |
| `--registrar-saida` | desligado | Grava também cada linha enviada ao Módulo 3 (seção 3.5) |
| `--udp` | desligado | Escuta também datagramas UDP na 5400 (contingência do contrato) |
| `--avisos off` | ligados, se configurados | Desliga os avisos por WhatsApp/Telegram (seção 4.3) |

Opção inválida abre uma mensagem com a lista de opções e o programa não inicia.

### 3.3 Em rede com os outros módulos

1. Informe aos outros módulos o IP deste computador:
   `Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' }`
2. Libere a porta 5400 no firewall (PowerShell como administrador):
   `New-NetFirewallRule -DisplayName "Modulo 4 (TCP 5400)" -Direction Inbound -Protocol TCP -LocalPort 5400 -Action Allow`
3. Inicie com `--m3 IP_DO_MODULO_3:5300` e confira no painel ❶: **Servidor :5400 ESCUTANDO**, **Enlace M3
   CONECTADO** e **NTP OK**. Os emissores aparecem no painel ❻ à medida que os módulos são ligados.

### 3.4 Testar sozinho com os simuladores

Sem os outros módulos, os dois lados da rede são simulados no mesmo computador: `mock_modulo3.py` faz o papel do
**Módulo 3** (escuta a 5300, valida cada pacote contra o esquema e mede os intervalos) e `sim_emissores.py` faz o
papel dos **emissores** (conecta na 5400 como os Módulos 1, 2, 3 e 6). O M4 roda **sem** `--m3`.

Uma vez, para criar o ambiente Python:

```powershell
cd tests\integracao
py -m venv .venv
.venv\Scripts\python -m pip install -r requirements.txt
```

Depois, em três terminais:

```powershell
# Terminal 1 (em tests\integracao): mock do Módulo 3
.venv\Scripts\python mock_modulo3.py --porta 5300

# Terminal 2 (na raiz do repositório): o Módulo 4
dotnet run --project src\Filtros.App

# Terminal 3 (em tests\integracao): 10 MUs em modo evento (99/2 a cada 1 ms), Módulo 2, 10 chaves e Módulo 3
.venv\Scripts\python sim_emissores.py --mus 10 --chaves 10 --evento --taxa-ms 1
```

Opções úteis (`--help` em cada script):

- falhas dos testes T3, T9 e T17: `--injetar truncado,utf8,grande,tipo-desconhecido,campo-extra,sem-campo,lacuna,parar-mu,duplicata,reenvio,versao2`
- queda programada do Módulo 3 (T8 e T16): `mock_modulo3.py --derrubar-em 10 --derrubar-por 5`
- datagramas UDP em vez de TCP (T13): `sim_emissores.py --udp`

### 3.5 Conferir a saída e encerrar

Com `--registrar-saida`, cada linha enviada ao Módulo 3 fica em `%LOCALAPPDATA%\Modulo4\logs\..._saida.ndjson`.
Depois de fechar a janela, `verifica_saida.py` confere seq único e crescente, contadores só crescendo, `porIED`
somando o total e o intervalo de 500 ms entre os `104/2`:

```powershell
tests\integracao\.venv\Scripts\python tests\integracao\verifica_saida.py            # arquivo mais recente
tests\integracao\.venv\Scripts\python tests\integracao\verifica_saida.py --seq 1234 # um pacote específico
```

Fechar a janela encerra as threads e libera a porta 5400. Se a porta continuar ocupada, a próxima instância mostra
`Servidor: ERRO` e tenta de novo a cada 500 ms. Para encerrar o que ficou aberto:

```powershell
Stop-Process -Name Filtros                                                                    # o Módulo 4
Get-NetTCPConnection -LocalPort 5400 -State Listen | ForEach-Object { Stop-Process -Id $_.OwningProcess }  # quem segura a 5400
```

Os simuladores param com **Ctrl+C** (ou sozinhos, com `--duracao`).

### 3.6 Roteiro de reprodução (testes T1 a T18 do TR)

1. Compile e rode os testes automatizados: `dotnet test Filtros.sln` (todos devem passar).
2. Suba o mock do Módulo 3 e o módulo (seção 3.4). Confira ESCUTANDO e CONECTADO no painel ❶.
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
| T18 Funcionalidades adicionais | `RegrasTemporaisTests`, `AlarmesTests`, `NotificadorTests`, `MonitoramentoTests`, `GravadorLogTests` | Abas por módulo com o simulador; regra `ia > 15 por 200ms normaliza ia < 14` com prioridade P1 dispara uma vez por episódio e grava o registro de perturbação; `reproduz.py` repete o registro e a regra dispara de novo (seção 4.4) |

## 4. A janela

O painel ❶ fica sempre no topo (servidor, enlace com o Módulo 3, conexões, pacotes/s, ocorrências, NTP e avisos).
Abaixo dele, as abas:

| Aba | O que mostra |
|---|---|
| **Visão geral** | A tela da Figura 2.4.3.1 do TR: ❷ regras, ❸ botões, ❹ editor com validação a cada tecla e lista de exemplos, ❺ contadores por IED, ❻ emissores, ❼ log, ❽ latências p99 e filas |
| **M1 · Medições** | Última medição de cada MU e gráfico ao vivo das três correntes, com os limites das regras |
| **M2 · Proteção** | Eventos F50/F51 (`101/1` abre, `101/2` encerra), com a duração |
| **M6 · Chaves** | Estado e modo de cada chave e o tempo de resposta do comando (`102/10` → `102/11`) |
| **M3 · Comandos** | Comandos de chave do Módulo 2 e do operador, com resultado e tempo de resposta |
| **Eventos das regras** | Disparos e normalizações, com prioridade, origem, duração e reconhecimento |
| **Pacotes** | Os últimos 400 pacotes recebidos, com filtro por módulo |

Menus: **Avisos** (mensagem de teste), **Registros** (gravar perturbação, abrir a pasta) e **Testes** (falha T10,
atraso T6, speedup T15).

### 4.1 Regras temporais

Além das regras simples (`IA > 300`, `ia > 15 && idMU == 3`), o editor aceita regras que olham o tempo (TR seção
3.7). A lista **Exemplos de regras…** do editor preenche cada uma.

| Forma | Exemplo | Dispara quando |
|---|---|---|
| Persistência | `ia > 300 por 200ms` | a condição vale por 200 ms seguidos no mesmo emissor |
| Histerese | `ia > 300 normaliza ia < 280` | a condição vale, uma vez por episódio; normaliza com `ia < 280` |
| Contagem em janela | `conta(ia > 300) >= 5 em 1s` | 5 pacotes atenderam no último 1 s |
| Agregado em janela | `media(ia) > 250 em 1s` (também `max`, `min`) | a média móvel de 1 s passa de 250 |
| Ausência no prazo | `apos 102/10 sem 102/11 em 100ms por idComando` | um comando de chave ficou sem resposta por 100 ms |
| Sequência | `apos 99/2 com 101/1 em 50ms por idMU` | a medição por evento foi seguida de trip da mesma MU em até 50 ms |

Cada disparo sai ao Módulo 3 como `104/1`, sem mudar o contrato.

### 4.2 Prioridade, silêncio e reconhecimento (ISA-18.2)

Cada regra tem prioridade P1, P2 ou P3 (botão **Prioridade ▾**). **Silenciar ▾** suspende os avisos de uma regra
por 5 min, 15 min ou 1 h, sem parar a avaliação nem o `104/1`. Na aba **Eventos das regras**, os disparos de
regras temporais e P1 ficam PENDENTES até o operador reconhecer (selecionado, da regra ou todos).

### 4.3 Avisos por Telegram e WhatsApp

Os avisos saem por uma thread própria, com agrupamento dos disparos (10 s) e limite de 8 mensagens por minuto.
Credenciais ficam **só em variáveis de ambiente**, nunca no repositório, nos argumentos ou no log.

| Canal | Variáveis |
|---|---|
| Telegram | `M4_TELEGRAM_TOKEN` (token do `@BotFather`) e `M4_TELEGRAM_CHAT` (id do chat, visto em `https://api.telegram.org/bot<TOKEN>/getUpdates`) |
| WhatsApp (Cloud API da Meta) | `M4_WHATSAPP_TOKEN`, `M4_WHATSAPP_NUMERO_ID`, `M4_WHATSAPP_PARA` (DDI + DDD + número); opcionais `M4_WHATSAPP_API` e `M4_WHATSAPP_TEMPLATE` |

```powershell
$env:M4_TELEGRAM_TOKEN = "token do BotFather"
$env:M4_TELEGRAM_CHAT = "123456789"
dotnet run --project src\Filtros.App
```

Na janela, **Avisos › Enviar mensagem de teste** confere o canal; o resultado aparece no painel ❶ e no log.

### 4.4 Registrador de perturbações e replay

O M4 guarda sempre os pacotes dos últimos 5 s. Um disparo **P1** (ou **Registros › Gravar perturbação agora**)
salva 5 s antes e 5 s depois em `%LOCALAPPDATA%\Modulo4\logs\modulo4_perturbacao_*.ndjson`. Para repetir a
gravação no M4:

```powershell
tests\integracao\.venv\Scripts\python tests\integracao\reproduz.py                      # a mais recente
tests\integracao\.venv\Scripts\python tests\integracao\reproduz.py arquivo.ndjson --velocidade 0.5 --repetir 3
```

## 5. Relógio (NTP) e logs em disco

- **NTP:** o módulo só **mede** o desvio contra o `a.ntp.br` a cada 60 s e avisa acima de 10 ms. Quem acerta o
  relógio é o Windows (PowerShell como administrador):
  `w32tm /config /manualpeerlist:"a.ntp.br" /syncfromflags:manual /update; w32tm /resync`
- **Logs:** cada execução grava `modulo4_AAAA-MM-DD_HHmmss_pidN.log` em `%LOCALAPPDATA%\Modulo4\logs`
  (`explorer $env:LOCALAPPDATA\Modulo4\logs`), com cabeçalho (versão, build, PID, argumentos), partes de 10 MB,
  limpeza após 14 dias ou 100 MB e resumo dos contadores a cada 60 s, em thread própria.

## 6. Adicionais (além do enunciado)

Detalhados no TR, seção 3.7.

| # | Adicional | Código |
|---|---|---|
| A1 | Log em disco | [`GravadorLog.cs`](src/Filtros.Net/Persistencia/GravadorLog.cs) |
| A2 | `--registrar-saida` e `verifica_saida.py` | [`verifica_saida.py`](tests/integracao/verifica_saida.py) |
| A3 | Notificação imediata `104/1` com antirrajada de 100 ms | [`CondicaoAtiva.cs`](src/Filtros.Net/Condicoes/CondicaoAtiva.cs) |
| A4 | Linguagem ampliada (`>= <= == !=`, `&&`, texto e enumerações) | [`ValidadorCondicao.cs`](src/Filtros.Core/Condicoes/ValidadorCondicao.cs) |
| A5 | Filtra pacotes de todos os módulos (M1, M2, M3, M6) | [`CatalogoCampos.cs`](src/Filtros.Core/Pacotes/CatalogoCampos.cs) |
| A6 | Regras persistentes | [`ArquivoCondicoes.cs`](src/Filtros.Net/Persistencia/ArquivoCondicoes.cs) |
| A7 | Robustez (inválidos, duplicatas, lacunas, watchdog, filas limitadas, isolamento de falhas) | [`ProcessadorRecepcao.cs`](src/Filtros.Net/Recepcao/ProcessadorRecepcao.cs) |
| A8 | Métricas de tempo real (p99) e speedup | [`HistogramaLatencia.cs`](src/Filtros.Core/Estatistica/HistogramaLatencia.cs), [`BancadaSpeedup.cs`](src/Filtros.Net/Desempenho/BancadaSpeedup.cs) |
| A9 | Aviso de relógio (NTP) | [`VerificadorNtp.cs`](src/Filtros.Net/Tempo/VerificadorNtp.cs) |
| A10 | Contingência UDP | [`ReceptorUdp.cs`](src/Filtros.Net/Recepcao/ReceptorUdp.cs) |
| A11 | Simuladores, mock do Módulo 3 e testes automatizados | [`tests/`](tests/) |
| A12 | Regras temporais (CEP leve) | [`AvaliadorTemporal.cs`](src/Filtros.Core/Condicoes/AvaliadorTemporal.cs) |
| A13 | Interface por módulo | [`MonitorModulos.cs`](src/Filtros.Net/Monitoramento/MonitorModulos.cs), [`JanelaPrincipal.Modulos.cs`](src/Filtros.App/JanelaPrincipal.Modulos.cs) |
| A14 | Avisos por WhatsApp e Telegram | [`Notificador.cs`](src/Filtros.Net/Notificacao/Notificador.cs) |
| A15 | Gestão de alarmes (ISA-18.2) | [`GerenciaCondicoes.cs`](src/Filtros.Net/Condicoes/GerenciaCondicoes.cs) |
| A16 | Registrador de perturbações e replay | [`RegistradorPerturbacoes.cs`](src/Filtros.Net/Monitoramento/RegistradorPerturbacoes.cs) |

## 7. Estrutura do repositório

```text
src/
  Filtros.Core/   pacotes, catálogo de campos, linguagem de regras (simples e temporais), contadores (sem rede)
  Filtros.Net/    servidor TCP, receptores, threads de condição, emissor ao Módulo 3, watchdog, NTP, log em disco,
                  Monitoramento/ (visão por módulo, registrador), Notificacao/ (WhatsApp, Telegram)
  Filtros.App/    interface Windows Forms e leitura da linha de comando (o executável Filtros.exe)
tests/
  Filtros.Tests/  testes unitários e de integração (xUnit)
  integracao/     simuladores dos emissores e do Módulo 3, esquemas JSON, verifica_saida.py e reproduz.py (Python)
docs/
  TR-04_Modulo4.pdf        reporte técnico (versão final)
  MAQUINAS_DE_ESTADO.md    máquinas de estados, com o link para a linha de cada transição
  maquinas-de-estado/      as mesmas máquinas em figuras PNG
specs/001-filtros-tempo-real/
  artefatos do planejamento (Spec-Driven Development, citado no TR): especificação, plano, pesquisa, modelo de
  dados, contratos e tarefas. São anteriores ao código; a versão final está no TR (por exemplo, o relatório
  104/2 entrou depois, no requisito 2.17).
```

## Estado

Versão final, entregue e apresentada em 08/12/2026: requisitos R1–R5 do enunciado, requisitos do TR-04 e
adicionais A1–A16. O módulo roda e é testado isolado: os simuladores e o mock do Módulo 3 (seção 3.4) substituem
os outros módulos, e o roteiro da seção 3.6 reproduz os testes T1–T18.

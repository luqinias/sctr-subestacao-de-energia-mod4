# Máquinas de estados do Módulo 4

Cada máquina mostra **em que estado** algo está, **qual evento** (caso de uso) o tira dali e **para onde vai**.
As três primeiras são as do TR-04 (seção 2.4.2); as demais detalham partes que o TR descreve em texto.

**Como achar no código:** toda transição tem, na linha de cima, um comentário padronizado:

```
// FSM <máquina>: ORIGEM → DESTINO (evento)
```

No VS Code, `Ctrl+Shift+F` e busque `// FSM` para listar todas (ou `FSM Conexão`, `FSM Condição`...). Os links das
tabelas abaixo abrem a linha exata.

As mesmas máquinas, como figuras PNG (para slides ou impressão), ficam em [`maquinas-de-estado/`](maquinas-de-estado/).

| Máquina | Estados (enum) | Onde | Quantas existem |
|---|---|---|---|
| [1. Aplicação](#1-aplicação-tr-tabela-2421) | `EstadoAplicacao` | `src/Filtros.Net/EstadoAplicacao.cs`, `Modulo4.Estado` | 1 (o processo) |
| [2. Condição](#2-condição-tr-tabela-2422) | `EstadoCondicao` | `src/Filtros.Net/Condicoes/CondicaoAtiva.cs` | 1 por condição (thread própria) |
| [3. Conexão](#3-conexão-tr-tabela-2423) | `EstadoConexao` | `src/Filtros.Net/Recepcao/Conexao.cs` | 1 por conexão TCP |
| [4. Emissor](#4-emissor) | `EstadoEmissor` | `src/Filtros.Net/Recepcao/Emissor.cs` | 1 por (`modulo`, `idOrigem`) |
| [5. Regra temporal](#5-regra-temporal-por-emissor) | `Disparada` / `InicioVerdadeira` / `_pendentes` | `src/Filtros.Core/Condicoes/AvaliadorTemporal.cs` | 1 por regra temporal × emissor |
| [6. Enlace com o Módulo 3](#6-enlace-com-o-módulo-3) | `EstadoEnlace` | `src/Filtros.Net/Saida/EmissorModulo3.cs` | 1 |
| [7. Servidor (porta 5400)](#7-servidor-porta-5400) | `EstadoServidor` | `src/Filtros.Net/Recepcao/ServidorRecepcao.cs` | 1 |
| [8. Relógio (NTP)](#8-relógio-ntp) | `EstadoNtp` | `src/Filtros.Net/Tempo/VerificadorNtp.cs` | 1 |

Como as máquinas se ligam: a **aplicação** em E4/E5 depende do **enlace** (6) e do **servidor** (7); o servidor cria
uma **conexão** (3) por emissor, cada pacote válido renova o **emissor** (4) e é distribuído às **condições** (2) ATIVAS;
uma condição temporal mantém a sua máquina (5) por emissor, e cada disparo vira um 104/1 na fila do enlace.

---

## 1. Aplicação (TR Tabela 2.4.2.1)

Estado atual mostrado na barra de status da janela (`Aplicação: E4 Operação normal`).

```mermaid
stateDiagram-v2
    state "E1 Inicialização" as E1
    state "E2 Erro de inicialização" as E2
    state "E3 Iniciando serviços" as E3
    state "E4 Operação normal" as E4
    state "E5 Operação degradada" as E5
    state "E6 Encerramento" as E6
    [*] --> E1
    E1 --> E3: configuração ok
    E1 --> E2: argumento inválido
    E3 --> E4: automática
    E4 --> E2: porta 5400 ocupada
    E2 --> E4: porta liberada (nova tentativa a cada 500 ms)
    E4 --> E5: enlace com o M3 caiu
    E5 --> E4: enlace restabelecido
    E4 --> E6: operador fechou
    E5 --> E6: operador fechou
    E6 --> [*]
```

| Estado | O que faz | Evento → próximo estado | Código |
|---|---|---|---|
| E1 Inicialização | Lê a linha de comando, abre o log, carrega as condições gravadas | ok → E3; argumento inválido → E2 | [Modulo4.cs:49](../src/Filtros.Net/Modulo4.cs#L49), [Program.cs:38](../src/Filtros.App/Program.cs#L38), [Modulo4.cs:168](../src/Filtros.Net/Modulo4.cs#L168) |
| E2 Erro de inicialização | Argumento inválido: mostra o erro e sai. Porta ocupada: nova tentativa a cada 500 ms | porta liberada → E4 | [Modulo4.cs:157](../src/Filtros.Net/Modulo4.cs#L157) |
| E3 Iniciando serviços | Aceitadora, thread de saída, watchdog, NTP, avisos, registrador | automática → E4 | [Modulo4.cs:178](../src/Filtros.Net/Modulo4.cs#L178) |
| E4 Operação normal | Recebe, distribui, avalia, conta; envia 104/1, 104/2 e 1/1 | M3 caiu → E5; fechar → E6 | [Modulo4.cs:160](../src/Filtros.Net/Modulo4.cs#L160) |
| E5 Operação degradada | M3 fora: continua recebendo e contando; reconecta a cada 500 ms | enlace voltou → E4; fechar → E6 | [Modulo4.cs:160](../src/Filtros.Net/Modulo4.cs#L160) |
| E6 Encerramento | Grava as condições, para a aceitação, drena as filas, `Join` das threads | fim do processo | [Modulo4.cs:185](../src/Filtros.Net/Modulo4.cs#L185) |

## 2. Condição (TR Tabela 2.4.2.2)

```mermaid
stateDiagram-v2
    [*] --> CRIADA: operador digitou a regra
    CRIADA --> ATIVA: válida (ganha idCondicao)
    CRIADA --> RECUSADA: inválida (sem id)
    ATIVA --> PAUSADA: pausar
    PAUSADA --> ATIVA: retomar
    ATIVA --> FALHA: exceção na thread
    ATIVA --> ENCERRANDO: remover
    PAUSADA --> ENCERRANDO: remover
    FALHA --> ENCERRADA: remover
    ENCERRANDO --> ENCERRADA: fila drenada, thread terminou
    RECUSADA --> [*]
    ENCERRADA --> [*]
```

| Transição | Evento (caso de uso) | Código |
|---|---|---|
| CRIADA → RECUSADA | Texto inválido: erros mostrados, não ganha id | [GerenciaCondicoes.cs:61](../src/Filtros.Net/Condicoes/GerenciaCondicoes.cs#L61) |
| CRIADA → ATIVA | Validada; ganha id e thread própria | [GerenciaCondicoes.cs:69](../src/Filtros.Net/Condicoes/GerenciaCondicoes.cs#L69) |
| ATIVA → PAUSADA | Operador pausa: o distribuidor deixa de publicar, a thread bloqueia | [CondicaoAtiva.cs:143](../src/Filtros.Net/Condicoes/CondicaoAtiva.cs#L143) |
| PAUSADA → ATIVA | Operador retoma | [CondicaoAtiva.cs:155](../src/Filtros.Net/Condicoes/CondicaoAtiva.cs#L155) |
| ATIVA/PAUSADA → ENCERRANDO | Operador remove: fila fechada | [CondicaoAtiva.cs:176](../src/Filtros.Net/Condicoes/CondicaoAtiva.cs#L176) |
| ATIVA → FALHA | Exceção na avaliação: isolada, as demais seguem (req. 1.4) | [CondicaoAtiva.cs:255](../src/Filtros.Net/Condicoes/CondicaoAtiva.cs#L255) |
| ENCERRANDO → ENCERRADA | A thread drenou a fila e terminou (`Join`); o id não é reutilizado | [CondicaoAtiva.cs:261](../src/Filtros.Net/Condicoes/CondicaoAtiva.cs#L261) |

## 3. Conexão (TR Tabela 2.4.2.3)

```mermaid
stateDiagram-v2
    [*] --> CONECTADA: aceita na porta 5400
    CONECTADA --> IDENTIFICADA: 1º pacote válido
    IDENTIFICADA --> ATIVA: automática
    ATIVA --> ATRASADA: 2 s sem linha
    ATRASADA --> ATIVA: chegou pacote válido
    ATRASADA --> PERDIDA: 3 s sem linha
    ATIVA --> PERDIDA: FIN/RST ou erro
    CONECTADA --> PERDIDA: fechou antes do 1º pacote
    PERDIDA --> ENCERRADA: socket fechado, thread liberada
    ENCERRADA --> [*]
```

| Transição | Evento (caso de uso) | Código |
|---|---|---|
| (início) → CONECTADA | Aceitadora aceitou; thread receptora criada | [Conexao.cs:39](../src/Filtros.Net/Recepcao/Conexao.cs#L39) |
| CONECTADA → IDENTIFICADA → ATIVA; ATRASADA → ATIVA | Chegou pacote válido (Evento 1) | [Conexao.cs:99](../src/Filtros.Net/Recepcao/Conexao.cs#L99) |
| ATIVA → ATRASADA | Watchdog (Evento 5): 2 s sem linha | [ServidorRecepcao.cs:333](../src/Filtros.Net/Recepcao/ServidorRecepcao.cs#L333) |
| ATRASADA → PERDIDA | Watchdog: 3 s sem linha | [ServidorRecepcao.cs:324](../src/Filtros.Net/Recepcao/ServidorRecepcao.cs#L324) |
| qualquer → PERDIDA | FIN/RST ou erro de leitura | [Conexao.cs:129](../src/Filtros.Net/Recepcao/Conexao.cs#L129) |
| PERDIDA → ENCERRADA | Libera socket e thread | [Conexao.cs:140](../src/Filtros.Net/Recepcao/Conexao.cs#L140) |

Linha inválida renova a conexão (não derruba quem manda lixo, req. 1.1), mas só pacote válido renova o emissor (4).

## 4. Emissor

```mermaid
stateDiagram-v2
    [*] --> ATIVO: 1º pacote válido
    ATIVO --> ATRASADO: 2 s sem pacote válido
    ATRASADO --> PERDIDO: 3 s sem pacote válido
    ATIVO --> PERDIDO: a conexão caiu
    ATRASADO --> ATIVO: pacote válido
    PERDIDO --> ATIVO: voltou (mesma ou outra conexão)
```

| Transição | Evento | Código |
|---|---|---|
| → ATIVO | Pacote válido do emissor (Evento 1, passo f) | [Emissor.cs:75](../src/Filtros.Net/Recepcao/Emissor.cs#L75) |
| ATIVO → ATRASADO → PERDIDO | Watchdog: 2 s / 3 s sem pacote válido | [ServidorRecepcao.cs:346](../src/Filtros.Net/Recepcao/ServidorRecepcao.cs#L346) |
| → PERDIDO | A conexão que o trazia caiu | [ServidorRecepcao.cs:280](../src/Filtros.Net/Recepcao/ServidorRecepcao.cs#L280) |

## 5. Regra temporal (por emissor)

**Persistência e histerese** (`ia > 15.8 por 300ms`, `ia > 15.5 normaliza ia < 14.5`):

```mermaid
stateDiagram-v2
    [*] --> NORMAL
    NORMAL --> PENDENTE: cond verdadeira (começa a contar T)
    PENDENTE --> NORMAL: cond falsa antes de T
    PENDENTE --> DISPARADA: verdadeira por T inteiro → 104/1
    DISPARADA --> NORMAL: normalização atendida
```

Sem `por T`, o NORMAL vai direto a DISPARADA. Sem `normaliza`, volta a NORMAL quando a cond fica falsa.

**Contagem e agregado** (`conta(ia > 15) >= 5 em 2s`, `media(ia) > 15 em 1s`): NORMAL → DISPARADA ao atender
o limite na janela deslizante; DISPARADA → NORMAL ao deixar de atender.

**Ausência e sequência** (`apos 102/10 sem 102/11 em 2s por idComando`):

```mermaid
stateDiagram-v2
    [*] --> AGUARDANDO_B: chegou A (abre prazo T)
    AGUARDANDO_B --> DISPARADA: ausência e prazo venceu sem B
    AGUARDANDO_B --> DISPARADA: sequência e B chegou no prazo
    AGUARDANDO_B --> [*]: caso contrário (descarta)
    DISPARADA --> [*]
```

| Transição | Código |
|---|---|
| NORMAL → PENDENTE | [AvaliadorTemporal.cs:126](../src/Filtros.Core/Condicoes/AvaliadorTemporal.cs#L126) |
| PENDENTE → NORMAL | [AvaliadorTemporal.cs:121](../src/Filtros.Core/Condicoes/AvaliadorTemporal.cs#L121) |
| PENDENTE → DISPARADA | [AvaliadorTemporal.cs:128](../src/Filtros.Core/Condicoes/AvaliadorTemporal.cs#L128) |
| DISPARADA → NORMAL (histerese) | [AvaliadorTemporal.cs:140](../src/Filtros.Core/Condicoes/AvaliadorTemporal.cs#L140) |
| Contagem/agregado (bordas) | [AvaliadorTemporal.cs:183](../src/Filtros.Core/Condicoes/AvaliadorTemporal.cs#L183) |
| → AGUARDANDO_B | [AvaliadorTemporal.cs:220](../src/Filtros.Core/Condicoes/AvaliadorTemporal.cs#L220) |
| AGUARDANDO_B → DISPARADA (sequência) | [AvaliadorTemporal.cs:227](../src/Filtros.Core/Condicoes/AvaliadorTemporal.cs#L227) |
| AGUARDANDO_B → DISPARADA (ausência, prazo) | [AvaliadorTemporal.cs:103](../src/Filtros.Core/Condicoes/AvaliadorTemporal.cs#L103) |

## 6. Enlace com o Módulo 3

```mermaid
stateDiagram-v2
    [*] --> DESCONECTADO
    DESCONECTADO --> CONECTANDO: tentativa (a cada 500 ms)
    CONECTANDO --> CONECTADO: M3 aceitou
    CONECTANDO --> DESCONECTADO: M3 indisponível
    CONECTADO --> DESCONECTADO: M3 fechou ou envio falhou
```

| Transição | Código |
|---|---|
| DESCONECTADO → CONECTANDO | [EmissorModulo3.cs:320](../src/Filtros.Net/Saida/EmissorModulo3.cs#L320) |
| CONECTANDO → CONECTADO | [EmissorModulo3.cs:331](../src/Filtros.Net/Saida/EmissorModulo3.cs#L331) |
| CONECTANDO → DESCONECTADO | [EmissorModulo3.cs:345](../src/Filtros.Net/Saida/EmissorModulo3.cs#L345) |
| CONECTADO → DESCONECTADO | [EmissorModulo3.cs:388](../src/Filtros.Net/Saida/EmissorModulo3.cs#L388) |

Em CONECTADO a aplicação está em E4; nos outros, em E5.

## 7. Servidor (porta 5400)

```mermaid
stateDiagram-v2
    [*] --> PARADO
    PARADO --> ESCUTANDO: porta aberta
    PARADO --> ERRO: porta ocupada
    ERRO --> ESCUTANDO: nova tentativa (500 ms) deu certo
    ESCUTANDO --> ENCERRADO: encerramento
    ERRO --> ENCERRADO: encerramento
```

| Transição | Código |
|---|---|
| → ESCUTANDO | [ServidorRecepcao.cs:192](../src/Filtros.Net/Recepcao/ServidorRecepcao.cs#L192) |
| → ERRO | [ServidorRecepcao.cs:201](../src/Filtros.Net/Recepcao/ServidorRecepcao.cs#L201) |
| → ENCERRADO | [ServidorRecepcao.cs:110](../src/Filtros.Net/Recepcao/ServidorRecepcao.cs#L110) |

## 8. Relógio (NTP)

```mermaid
stateDiagram-v2
    [*] --> DESCONHECIDO
    [*] --> DESLIGADO: --ntp off
    DESCONHECIDO --> SINCRONIZADO: desvio ≤ 10 ms
    DESCONHECIDO --> DESSINCRONIZADO: desvio > 10 ms
    DESCONHECIDO --> SEM_RESPOSTA: servidor não respondeu
    SINCRONIZADO --> DESSINCRONIZADO: nova consulta
    DESSINCRONIZADO --> SINCRONIZADO: nova consulta
    SEM_RESPOSTA --> SINCRONIZADO: nova consulta
```

| Transição | Código |
|---|---|
| → SINCRONIZADO / DESSINCRONIZADO | [VerificadorNtp.cs:188](../src/Filtros.Net/Tempo/VerificadorNtp.cs#L188) |
| → SEM_RESPOSTA | [VerificadorNtp.cs:183](../src/Filtros.Net/Tempo/VerificadorNtp.cs#L183) |

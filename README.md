# Módulo 4 – Filtragem de parâmetros e eventos em tempo real

Projeto da disciplina de Sistemas em Tempo Real (STR) – UFU, Engenharia de Computação.
Autor: José Lucas Lira Bizil (12411ECP005). Orientação: Prof. Alan Petrônio Pinheiro.

Parte do sistema supervisório de uma subestação (IEC 61850) formado por seis módulos que trocam
pacotes JSON sobre TCP, um por linha (NDJSON), segundo o Contrato de Pacotes do grupo.

## Requisitos do professor: checklist

O enunciado ("Sugestões de trabalho para a disciplina de STR", item 2.1-d) pede ao Módulo 4:

> Permitir ao usuário inserir regras de identificação de eventos com base nos pacotes gerados pelo Módulo 1. O
> usuário pode inserir *n* regras, dinamicamente, identificando (i) o parâmetro, dentre as variáveis produzidas
> pelo Módulo 1 em seus pacotes, (ii) o operador de comparação (<, = ou >) e o valor numérico. Por exemplo, o
> filtro "I<sub>A</sub> > 300" indica que toda vez que chegar um pacote de um IED com corrente na fase A maior
> que 300, ocorreu um evento. Para isto, o módulo deve: a) permitir que o usuário crie eventos dinâmicos;
> b) contabilizar a quantidade de eventos total e por IED individualmente; c) fazer a identificação com base no
> recebimento dos dados do Módulo 1; d) emitir um relatório em formato de pacote JSON para o Módulo 3 a cada 0,5 s.

| # | Requisito | Situação | Onde ver na demonstração |
|---|---|---|---|
| R1 | Regras com parâmetro do Módulo 1, operador `<`, `=`, `>` e valor numérico (ex.: `IA > 300`) | ✅ | Editor ❹: digitar `IA > 300` |
| R2 | (a) Criar eventos (regras) dinamicamente, *n* regras | ✅ | Cadastrar várias com o módulo recebendo; painel ❷ |
| R3 | (b) Contar os eventos no total e por IED | ✅ | Painel ❶ (Ocorrências) e painel ❺ (por IED) |
| R4 | (c) Identificar com base no recebimento dos dados do Módulo 1 | ✅ | Simulador ou MUs reais enviando; painel ❻ e contadores subindo |
| R5 | (d) Relatório JSON ao Módulo 3 a cada 0,5 s | ✅ | Pacote `104/2` chegando no Módulo 3 (ou no mock, que mede o intervalo) |
| E1 | Código-fonte em um repositório Git | ✅ | Este repositório |
| E2 | Relatório técnico em PDF (requisitos de STR, diagramas, algoritmos; modelo da disciplina ou IEEE 830) | ⏳ | TR-04 v1.2 pronto; falta aplicar os ajustes finais e colocar em `docs/TR-04_Modulo4.pdf` |
| E3 | Apresentação de 10 a 20 min demonstrando o funcionamento com o sistema todo | ⏳ | Dia da apresentação (seções 5 e 11) |

### R1. Regra = parâmetro + operador + valor

**Teoria.** Cada regra é uma pequena linguagem: o texto digitado passa por um **analisador léxico e sintático**
(gramática `termo (&& termo)*`, com `termo = campo operador valor`), que gera uma árvore já validada. A validação
acontece **uma vez, no cadastro**; em tempo de execução, avaliar é só comparar números, sem interpretar texto, o
que mantém o custo de cada pacote baixo e previsível (cerca de 35 ns por par condição-pacote). Para atender o
enunciado ao pé da letra, `=` vale como `==` e o nome do campo não diferencia maiúsculas (`IA > 300` vira
`ia > 300`). Os campos aceitos vêm do catálogo do contrato: no Módulo 1, `ia`, `ib`, `ic` (corrente por fase),
`va`, `vb`, `vc`, `freq`, `idMU` etc. Campo inexistente, tipo errado ou valor fora da enumeração são recusados
com o código e a coluna do erro, a cada tecla.

**Onde está.**
- Gramática e analisador: [`src/Filtros.Core/Condicoes/AnalisadorCondicao.cs`](src/Filtros.Core/Condicoes/AnalisadorCondicao.cs)
- Validação, inferência dos tipos de pacote e avaliação (`==` numérico com tolerância de 10⁻⁶): [`src/Filtros.Core/Condicoes/ValidadorCondicao.cs`](src/Filtros.Core/Condicoes/ValidadorCondicao.cs)
- Campos de cada pacote (o `99/1` e o `99/2` são os do Módulo 1): [`src/Filtros.Core/Pacotes/CatalogoCampos.cs`](src/Filtros.Core/Pacotes/CatalogoCampos.cs)
- Testes: `ValidadorCondicaoTests` (T4 e T5)

### R2. Criar regras dinamicamente

**Teoria.** "Dinamicamente" significa **com o sistema rodando**, sem parar a recepção. Cada regra ganha uma
**thread própria com fila própria** (modelo produtor-consumidor): as threads que recebem os pacotes são as
produtoras e a thread da regra é a consumidora. A lista de regras é um **vetor imutável trocado por inteiro**
(*copy-on-write*): cadastrar ou remover cria um vetor novo e o publica de uma vez (`Volatile.Write`), então quem
está distribuindo pacotes nunca espera um *lock* e nunca vê a lista pela metade. Regras podem ser pausadas,
retomadas e removidas (a remoção espera a thread terminar com `Join`), e são gravadas em disco para voltar quando
o programa for reaberto.

**Onde está.**
- Cadastro, pausa, remoção e o vetor copy-on-write: [`src/Filtros.Net/Condicoes/GerenciaCondicoes.cs`](src/Filtros.Net/Condicoes/GerenciaCondicoes.cs) (`Cadastra`, `Pausa`, `Retoma`, `Remove`)
- A thread de cada regra: [`src/Filtros.Net/Condicoes/CondicaoAtiva.cs`](src/Filtros.Net/Condicoes/CondicaoAtiva.cs)
- Fila limitada que nunca bloqueia o produtor (cheia, descarta o mais antigo): [`src/Filtros.Core/Concorrencia/FilaLimitada.cs`](src/Filtros.Core/Concorrencia/FilaLimitada.cs)
- Interface (editor ❹, painel ❷, botões ❸): [`src/Filtros.App/JanelaPrincipal.cs`](src/Filtros.App/JanelaPrincipal.cs)
- Testes: `GerenciaCondicoesTests` (T6, T7 e T10)

### R3. Contar os eventos no total e por IED

**Teoria.** Várias threads de regra registram ocorrências ao mesmo tempo, então os contadores são uma **seção
crítica**. O total, a contagem por regra e a contagem por IED são atualizados juntos, sob um *lock* curto, para
que qualquer leitura veja um estado **consistente**: a soma por IED é sempre igual ao total, mesmo no meio de uma
rajada. A interface e o relatório leem uma **cópia** (instantâneo), nunca os contadores em uso. O IED é o
`idMU` do pacote; pacotes de outros módulos usam `modulo#idOrigem`.

**Onde está.**
- Contadores e instantâneo consistente: [`src/Filtros.Core/Estatistica/Contadores.cs`](src/Filtros.Core/Estatistica/Contadores.cs) (`RegistraOcorrencia`, `Instantaneo`)
- Chave do IED de cada pacote: [`src/Filtros.Core/Pacotes/Pacote.cs`](src/Filtros.Core/Pacotes/Pacote.cs) (`ChaveIED`)
- Tela: painel ❶ (Ocorrências) e ❺ (por IED); botão "Zerar contadores" zera só a visão da tela
- Testes: `ContadoresTests` e `Modulo4Tests.T12_*` (sob carga, soma por IED = total)

### R4. Identificar com base no recebimento dos dados do Módulo 1

**Teoria.** A identificação é **dirigida por eventos**: cada pacote que chega dispara a avaliação, sem varredura
periódica. A porta 5400 é um servidor TCP com **uma thread por conexão** (até 22 emissores: 10 MUs, Módulo 2,
10 chaves e Módulo 3), para que um emissor lento não atrase os outros. Cada linha recebida é validada (JSON,
cabeçalho, campos obrigatórios), e o pacote é entregue **só às regras que podem usá-lo** (uma regra sobre `ia` não
recebe pacotes de chave). O tempo entre a chegada e o fim da avaliação é medido em cada pacote; a meta do TR é
**p99 ≤ 5 ms**. Pacote inválido é descartado e contado, sem derrubar a conexão; lacunas no `seq` contam como
perdidos, e um emissor sem pacotes por 3 s é declarado PERDIDO.

**Onde está.**
- Servidor e thread por conexão: [`src/Filtros.Net/Recepcao/ServidorRecepcao.cs`](src/Filtros.Net/Recepcao/ServidorRecepcao.cs)
- Separação das linhas NDJSON: [`src/Filtros.Net/Recepcao/LeitorLinhas.cs`](src/Filtros.Net/Recepcao/LeitorLinhas.cs); decodificação: [`src/Filtros.Core/Pacotes/DecodificadorPacote.cs`](src/Filtros.Core/Pacotes/DecodificadorPacote.cs)
- Validação, `seq`, duplicatas e contagem: [`src/Filtros.Net/Recepcao/ProcessadorRecepcao.cs`](src/Filtros.Net/Recepcao/ProcessadorRecepcao.cs)
- Distribuição às regras: `GerenciaCondicoes.Publica`; avaliação: `CondicaoAtiva.Processa`
- Tela: painel ❻ (emissores), barra ❽ (p99 da avaliação)
- Testes: `ServidorRecepcaoTests` e `ProcessadorRecepcaoTests` (T1, T2, T3, T9 e T17)

### R5. Relatório JSON ao Módulo 3 a cada 0,5 s

**Teoria.** É uma **tarefa periódica** com período de 500 ms. Para não acumular atraso (*drift*), o k-ésimo
relatório vence em **t₀ + k × 500 ms**, em uma grade absoluta medida com `Stopwatch` (relógio monotônico), e não
"500 ms depois do último". Se um relatório atrasar mais de 50 ms (por exemplo, logo depois de reconectar), a grade
recomeça dele, para que dois relatórios nunca saiam colados. O pacote `104/2` leva os totais desde o início, a
contagem por IED e o estado de cada regra; o `seq` é um contador único de toda a saída. Uma **única thread** escreve
no socket do Módulo 3, o que garante pacotes inteiros e em ordem. Se o Módulo 3 cair, o módulo continua
filtrando, conta os relatórios não enviados e reconecta a cada 500 ms. Medido: 499,9 ms de média, 0 fora de
500 ± 50 ms.

**Onde está.**
- Thread de saída, grade de 500 ms e reconexão: [`src/Filtros.Net/Saida/EmissorModulo3.cs`](src/Filtros.Net/Saida/EmissorModulo3.cs) (`Laco`, `ProximoVencimento`)
- Formato do `104/2`: [`src/Filtros.Core/Saida/PacotesSaida.cs`](src/Filtros.Core/Saida/PacotesSaida.cs) (`Escreve104_2`); esquema: [`tests/integracao/schemas/104-2.schema.json`](tests/integracao/schemas/104-2.schema.json)
- Testes: `EmissorModulo3Tests.T8_e_T16_*` e `Modulo4Tests.T12_e_T16_*`; o `mock_modulo3.py` mede o intervalo ao vivo

## Pacotes do Módulo 4 (resumo)

Todos os pacotes seguem o Contrato de Pacotes do grupo: um objeto JSON plano por linha (NDJSON), sobre TCP. O
`tipo` é um código "objeto/recurso". Todo pacote começa com o mesmo **cabeçalho**:

| Campo | Significado |
|---|---|
| `tipo` | Código do pacote, ex. `"99/1"` |
| `versao` | Versão do contrato (`1`) |
| `modulo` | Módulo emissor (`"1"`, `"2"`, `"3"`, `"4"`, `"6"`…) |
| `idOrigem` | Instância emissora: o `idMU` no Módulo 1, o `idChave` no Módulo 6, `1` nos demais |
| `seq` | Contador crescente por emissor; uma lacuna indica pacote perdido |
| `ts` | Instante de geração, em ms desde 01/01/1970 UTC |

**Recebidos na porta 5400** (qualquer campo marcado como filtrável pode ser usado numa regra):

| Tipo | Quem envia | O que é | Principais campos |
|---|---|---|---|
| `99/1` | Módulo 1 (cada MU) | Medição periódica | `idMU`, `ia`, `ib`, `ic` (corrente por fase, A), `va`, `vb`, `vc` (opc.), `freq` (opc.), `modo` |
| `99/2` | Módulo 1 (cada MU) | Medição por evento (variação brusca) | Os do `99/1` + `fasesDiscrepantes`, `tsDeteccao` |
| `101/1` | Módulo 2 | Proteção atuou (trip) | `idEvento`, `idMU`, `funcao` (`"50"`/`"51"`), `fases`, `correnteA`, `pickupA`, `tsMedida` |
| `101/2` | Módulo 2 | Fim do evento de proteção | `idEvento`, `idMU` |
| `102/1` | Módulo 6 (cada chave) | Estado da chave | `idChave`, `idMU`, `estado` (`ABERTA`/`FECHADA`/`INDEFINIDA`/`FALHA`), `modo` (`NORMAL`/`MANUTENCAO`) |
| `102/10` | Módulo 2 e Módulo 3 | Comando de chave (proteção ou operador) | `idComando`, `idChave`, `acao` (`ABRIR`/`FECHAR`), `origemComando` |
| `102/11` | Módulo 6 (cada chave) | Resposta ao comando | `idComando`, `idChave`, `resultado`, `estado`, `tsExecucao` |
| `1/1` | Todos | Heartbeat (a cada 1 s) | `intervaloMs` |

Tipo desconhecido é ignorado (o contrato pode crescer sem quebrar o M4); pacote com JSON inválido ou campo
obrigatório faltando é descartado e contado.

**Enviados ao Módulo 3 (porta 5300)**, com `modulo "4"`, `idOrigem 1` e um único `seq` para os três:

| Tipo | Quando | Campos |
|---|---|---|
| `104/1` | Cada vez que uma regra é atendida (no máximo 1 a cada 100 ms por regra e origem) | `idCondicao`, `descricao` (a regra), `tipoDisparo`, `moduloDisparo`, `idOrigemDisparo`, `seqDisparo` (qual pacote disparou) |
| `104/2` | A cada 500 ms (requisito R5) | `pacotesRecebidos`, `totalOcorrencias`, `emissoresAtivos`, `emissoresPerdidos`, `porIED` (lista `chaveIED` + `ocorrencias`, sempre presente) e `condicoes` (cada regra com `estado` ATIVA/PAUSADA/FALHA, `ocorrencias` e seu `porIED`) |
| `1/1` | A cada 1 s | `intervaloMs` |

Exemplos reais, gravados com `--registrar-saida` num teste com o simulador (10 MUs e a regra `ia > 15`). Um
`104/1`, como sai na linha:

```json
{"tipo":"104/1","versao":1,"modulo":"4","idOrigem":1,"seq":8,"ts":1796644767560,"idCondicao":7,"descricao":"ia > 15","tipoDisparo":"99/1","moduloDisparo":"1","idOrigemDisparo":8,"seqDisparo":2}
```

Um `104/2`, aqui quebrado em linhas e com o `porIED` encurtado para facilitar a leitura (na rede ele vai numa
linha só, com os 10 IEDs: 7 com 76 e 3 com 75 ocorrências, somando os 757 de `totalOcorrencias`):

```json
{"tipo":"104/2","versao":1,"modulo":"4","idOrigem":1,"seq":507,"ts":1796644775121,"intervaloMs":500,
 "pacotesRecebidos":1021,"totalOcorrencias":757,"emissoresAtivos":22,"emissoresPerdidos":0,
 "porIED":[{"chaveIED":"1","ocorrencias":76},{"chaveIED":"10","ocorrencias":75}, ...],
 "condicoes":[{"idCondicao":7,"descricao":"ia > 15","estado":"ATIVA","ocorrencias":757,
               "porIED":[{"chaveIED":"1","ocorrencias":76},{"chaveIED":"10","ocorrencias":75}, ...]}]}
```

Os esquemas completos ficam em [`tests/integracao/schemas/`](tests/integracao/schemas/).

## Melhorias e adicionais (além do enunciado)

| # | Adicional | Para quê | Onde está |
|---|---|---|---|
| A1 | **Log em disco**: um arquivo por execução com cabeçalho (versão, build, PID, argumentos), rotação de 10 MB, limpeza (14 dias / 100 MB), agrupamento de repetidas, limite de 50 linhas/s, resumo dos contadores a cada 60 s, em thread própria | Diagnosticar problemas da integração depois do teste, sem nunca atrasar a recepção (seção 8) | [`GravadorLog.cs`](src/Filtros.Net/Persistencia/GravadorLog.cs), [`ArquivoRotativo.cs`](src/Filtros.Net/Persistencia/ArquivoRotativo.cs), [`LimpezaLogs.cs`](src/Filtros.Net/Persistencia/LimpezaLogs.cs) |
| A2 | **`--registrar-saida` e `verifica_saida.py`**: grava tudo o que foi enviado ao Módulo 3 e confere seq, contadores, `porIED` e intervalos | Provar o que o M4 enviou quando outro módulo relata problema (seção 9) | [`tests/integracao/verifica_saida.py`](tests/integracao/verifica_saida.py) |
| A3 | **Notificação imediata `104/1`** a cada regra atendida, com antirrajada de 100 ms por (regra, origem) | O Módulo 3 destaca o evento na hora, sem esperar o relatório; a antirrajada evita inundá-lo | `CondicaoAtiva.RegistraOcorrencia` |
| A4 | **Linguagem ampliada**: `> < >= <= == !=`, até 8 termos com `&&`, campos de texto e enumeração (`estado == "ABERTA"`), validação a cada tecla, regras inatingíveis ou contraditórias recusadas | Regras úteis além do `IA > 300` | [`ValidadorCondicao.cs`](src/Filtros.Core/Condicoes/ValidadorCondicao.cs) |
| A5 | **Filtra pacotes de todos os módulos**, não só do Módulo 1: proteção (M2), chaves (M6) e comandos manuais (M3) | Regras como `funcao == "50"` ou `modo == "MANUTENCAO"` | [`CatalogoCampos.cs`](src/Filtros.Core/Pacotes/CatalogoCampos.cs) |
| A6 | **Regras persistentes**: gravadas a cada alteração e recarregadas ao abrir | Não perder as regras se o programa fechar ou cair | [`ArquivoCondicoes.cs`](src/Filtros.Net/Persistencia/ArquivoCondicoes.cs) |
| A7 | **Robustez**: descarte e contagem de pacotes inválidos, duplicatas, `versao` maior, perdidos por lacuna de `seq`, watchdog (ATRASADO 2 s, PERDIDO 3 s), filas limitadas, isolamento de falha por regra, reconexão automática, envio só de pacotes inteiros | Nenhum pacote ruim ou módulo fora do ar derruba o M4 | [`ProcessadorRecepcao.cs`](src/Filtros.Net/Recepcao/ProcessadorRecepcao.cs), [`ServidorRecepcao.cs`](src/Filtros.Net/Recepcao/ServidorRecepcao.cs) |
| A8 | **Métricas de tempo real**: p99 da avaliação (meta ≤ 5 ms) e do envio do 104/1 (meta ≤ 20 ms), e speedup 1 thread × N threads | Mostrar com números que as metas do TR são cumpridas | [`HistogramaLatencia.cs`](src/Filtros.Core/Estatistica/HistogramaLatencia.cs), [`BancadaSpeedup.cs`](src/Filtros.Net/Desempenho/BancadaSpeedup.cs) |
| A9 | **Aviso de relógio (NTP)**: mede o desvio contra o `a.ntp.br` (melhor de 4 amostras) e avisa acima de 10 ms | Os `ts` só são comparáveis entre módulos com relógios sincronizados (seção 7) | [`VerificadorNtp.cs`](src/Filtros.Net/Tempo/VerificadorNtp.cs) |
| A10 | **Contingência UDP** (`--udp`) | Plano B do contrato se o TCP não cumprir o tempo | [`ReceptorUdp.cs`](src/Filtros.Net/Recepcao/ReceptorUdp.cs) |
| A11 | **Simuladores, mock do Módulo 3 e 213 testes automatizados** | Testar sem depender dos colegas e reproduzir os testes T1–T17 (seções 11 e 12) | [`tests/`](tests/) |

---

**Sumário:** [Requisitos do professor](#requisitos-do-professor-checklist) ·
[Pacotes](#pacotes-do-módulo-4-resumo) · [Melhorias e adicionais](#melhorias-e-adicionais-além-do-enunciado) ·
[1. Como o módulo funciona](#1-como-o-módulo-funciona) ·
[2. O que roda dentro do programa](#2-o-que-roda-dentro-do-programa) ·
[3. Instalar, compilar e testar](#3-instalar-compilar-e-testar) ·
[4. Como iniciar: a linha de comando explicada](#4-como-iniciar-a-linha-de-comando-explicada) ·
[5. Dia da integração com o grupo](#5-dia-da-integração-com-o-grupo) ·
[6. A janela](#6-a-janela) · [7. Relógio (NTP)](#7-relógio-ntp) · [8. Logs em disco](#8-logs-em-disco) ·
[9. Conferir os "reinícios" relatados pelo Módulo 3](#9-teste-em-conjunto-conferir-os-reinícios-relatados-pelo-módulo-3) ·
[10. Encerrar e liberar as portas](#10-encerrar-o-módulo-e-liberar-as-portas) ·
[11. Testar sozinho com os simuladores](#11-testar-sozinho-com-os-simuladores) ·
[12. Roteiro T1–T17](#12-roteiro-de-reprodução-testes-t1-a-t17-do-tr) · [13. Estrutura do código](#13-estrutura-do-código)

---

## 1. Como o módulo funciona

O Módulo 4 é um **filtro**: recebe cópias dos pacotes dos outros módulos, avalia sobre eles as condições que o
operador cadastrou (por exemplo `ia > 15 && idMU == 3`) e avisa o Módulo 3 (supervisório) quando uma condição é
atendida, além de mandar um relatório a cada 0,5 s.

Ele tem **dois papéis de rede ao mesmo tempo**, e é isso que explica a linha de comando:

```text
             (clientes: conectam em MIM)                          (servidor: eu conecto NELE)

  Módulo 1 – 10 MUs  ──┐
  Módulo 2 – proteção ─┤   TCP     ┌──────────────────────┐   TCP     ┌──────────────────────┐
  Módulo 6 – 10 chaves ┼────────►  │  MÓDULO 4            │ ───────►  │  MÓDULO 3            │
  Módulo 3 – comando   ┘  :5400    │  servidor na 5400    │  :5300    │  supervisório        │
             manual                │  cliente da 5300     │           │  servidor na 5300    │
                                   └──────────────────────┘           └──────────────────────┘
     eles precisam do MEU IP                                     eu preciso do IP DO MÓDULO 3
```

| Papel | Porta | Quem toma a iniciativa | Que IP é necessário | O que trafega |
|---|---|---|---|---|
| **Servidor** (recepção) | **5400**, neste computador | Os outros módulos conectam no M4 | O **seu** IP, que você passa ao grupo | `1/1`, `99/1`, `99/2`, `101/1`, `101/2`, `102/1`, `102/10`, `102/11` |
| **Cliente** (saída) | **5300**, no computador do Módulo 3 | O M4 conecta no Módulo 3 | O IP **do Módulo 3**, que você informa com `--m3` | `104/1` (condição atendida), `104/2` (relatório a cada 0,5 s), `1/1` (heartbeat a cada 1 s) |

Consequências práticas:

- **Por que `--m3 IP`:** pelo contrato, quem recebe é servidor e quem envia é cliente. O M4 *envia* ao Módulo 3,
  então é ele quem precisa saber onde o Módulo 3 está. Sem `--m3`, o M4 procura o Módulo 3 no próprio computador
  (`127.0.0.1`), o que só serve para testes com o mock.
- **A porta 5400 fica sempre escutando**, independentemente do `--m3`. Ela aceita conexões de qualquer interface
  de rede (`0.0.0.0`). Os emissores que aparecem no painel ❻ são conexões **que os outros módulos abriram para o
  seu IP**; o M4 não procura ninguém além do Módulo 3.
- O Módulo 3 aparece nos dois lados: é servidor da 5300 (recebe do M4) e também pode ser cliente da 5400 (manda ao
  M4 a cópia do comando manual `102/10`).
- Cada lado tenta de novo sozinho: os emissores reconectam a cada 500 ms se o M4 cair, e o M4 tenta o Módulo 3 a
  cada 500 ms enquanto ele não responder. A ordem em que os módulos são abertos não importa.

## 2. O que roda dentro do programa

Cada tarefa tem a sua thread, para que nenhuma trave as outras (requisito de tempo real do TR-04):

| Thread | Quantas | O que faz | Por quê |
|---|---|---|---|
| Aceitadora | 1 | Escuta a porta 5400 e aceita as conexões | Um emissor novo nunca espera outro |
| Receptor | 1 por conexão (até 22) | Lê as linhas NDJSON, valida o pacote, controla `seq` e vivacidade do emissor, conta e entrega às condições | Um emissor lento ou com defeito não atrasa os outros |
| Condição | 1 por condição cadastrada | Avalia a expressão em cada pacote de interesse, conta as ocorrências e gera o `104/1` (com antirrajada de 100 ms) | Condições independentes; uma em falha não derruba as demais (T10). Fila própria de 4.096 (descarta o mais antigo) |
| Emissor M3 | 1 | Única que escreve no socket do Módulo 3: `104/1`, `104/2` a cada 500 ms e `1/1` a cada 1 s, com seq único | Um só escritor garante pacotes inteiros, em ordem, sem mistura. Fila de saída de 1.024 |
| Watchdog | 1 | A cada 500 ms marca emissores ATRASADOS (2 s sem pacote) e PERDIDOS (3 s) | Regra do contrato |
| Verificador NTP | 1 | A cada 60 s mede o desvio do relógio contra o `a.ntp.br` | Os `ts` dos pacotes precisam de relógios sincronizados |
| Gravador de log | 1 | Grava o log em disco | Nenhuma outra thread espera o disco |
| Receptor UDP | 0 ou 1 | Só com `--udp` (contingência do contrato) | — |
| Interface | 1 (a da janela) | A cada 500 ms lê uma cópia dos contadores e redesenha | Nenhuma thread de trabalho toca na tela |

## 3. Instalar, compilar e testar

Tudo roda no Windows 10/11. Uma vez só:

- .NET 8 SDK: `winget install Microsoft.DotNet.SDK.8`
- Python 3.11 ou superior, só para os simuladores e scripts de teste: `winget install Python.Python.3.12`

Os comandos deste README são para o **PowerShell**, a partir da pasta do repositório (`sctr-mod4`):

```powershell
dotnet build Filtros.sln   # compila tudo
dotnet test Filtros.sln    # roda os testes automatizados (cerca de 15 s; todos devem passar)
```

## 4. Como iniciar: a linha de comando explicada

### 4.1 O comando, parte por parte

```powershell
dotnet run --project src\Filtros.App -- --m3 192.168.245.76:5300 --registrar-saida
└──┬─────┘ └───────────┬───────────┘ └┬┘ └────────────────────┬───────────────────┘
   1                   2              3                       4
```

1. **`dotnet run`**: compila (se algo mudou) e executa um projeto .NET.
2. **`--project src\Filtros.App`**: *qual* projeto executar. A solução tem vários (`Filtros.Core` e `Filtros.Net`
   são bibliotecas, `Filtros.Tests` são os testes); o único executável é o `Filtros.App`, a janela do módulo.
3. **`--` (dois traços sozinhos)**: separador. Tudo **antes** dele é opção do `dotnet`; tudo **depois** é
   repassado ao Módulo 4. Sem o `--`, o `dotnet` tentaria interpretar `--m3` como opção dele e daria erro.
4. **Opções do Módulo 4**: cada uma é `--nome` seguido do valor (quando tem valor). A **ordem entre elas não
   importa** e todas são opcionais; o que não for informado usa o padrão da tabela abaixo.

Também dá para executar o programa já compilado, sem o `dotnet run`. Nesse caso não existe o separador `--`:

```powershell
dotnet build Filtros.sln
.\src\Filtros.App\bin\Debug\net8.0-windows\Filtros.exe --m3 192.168.245.76:5300 --registrar-saida
```

Opção inválida ou com valor errado abre uma mensagem com a lista de opções e o programa não inicia.

### 4.2 As opções

| Opção | Padrão (se omitida) | Para que serve | Quando usar |
|---|---|---|---|
| `--m3 IP:porta` | `127.0.0.1:5300` | Onde está o Módulo 3. A porta pode ser omitida (`--m3 192.168.0.20` usa a 5300) | **Sempre no dia da integração**, com o IP que o colega do Módulo 3 informar. Omitida só nos testes locais com o mock |
| `--porta N` | `5400` | Porta em que o M4 escuta os emissores | Quase nunca (o contrato fixa a 5400). Útil para rodar uma segunda cópia de teste sem conflito |
| `--ntp servidor` ou `--ntp off` | `a.ntp.br` | Servidor usado para **medir** o desvio do relógio (aviso acima de 10 ms). Não acerta o relógio (veja a seção 7) | `off` em rede sem internet, para não ficar com "SEM RESPOSTA" |
| `--condicoes arquivo` ou `--condicoes off` | `%LOCALAPPDATA%\Modulo4\condicoes.json` | Onde as condições são gravadas a cada cadastro/remoção; ao reabrir, voltam ativas com ids novos | `off` para começar sempre do zero (demonstração limpa) |
| `--logs pasta` ou `--logs off` | `%LOCALAPPDATA%\Modulo4\logs` | Pasta do log em disco (seção 8) | Raramente; `off` desliga a gravação |
| `--registrar-saida` | desligado | Grava também, em NDJSON, cada linha enviada ao Módulo 3 | **Nos testes em conjunto**, para provar o que o M4 enviou (seção 9). Precisa do log ligado |
| `--udp` | desligado | Também escuta datagramas UDP na 5400 (contingência do contrato) | Só se o grupo decidir trocar o TCP por UDP |

### 4.3 Comandos prontos

```powershell
# Integração com o grupo (o caso normal): troque pelo IP do Módulo 3 do dia
dotnet run --project src\Filtros.App -- --m3 192.168.245.76:5300

# Integração em que o Módulo 3 relatou problemas: grava também tudo o que foi enviado a ele
dotnet run --project src\Filtros.App -- --m3 192.168.245.76:5300 --registrar-saida

# Teste sozinho no seu computador, com o mock do Módulo 3 (seção 11): nenhuma opção
dotnet run --project src\Filtros.App

# Laboratório sem internet, sem reaproveitar condições antigas e com a contingência UDP
dotnet run --project src\Filtros.App -- --m3 192.168.245.76 --ntp off --condicoes off --udp
```

## 5. Dia da integração com o grupo

**Antes (uma vez por computador/rede):**

1. **Descubra o seu IP** e passe ao grupo (é nele que os outros módulos vão conectar, porta 5400):

   ```powershell
   Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' } | Select-Object InterfaceAlias, IPAddress
   ```

2. **Libere a porta 5400 no firewall do Windows** (PowerShell como administrador). Sem isso os outros módulos não
   conseguem conectar, mesmo com o M4 aberto. Na primeira execução o Windows também pode perguntar: permita em
   **rede privada**.

   ```powershell
   New-NetFirewallRule -DisplayName "Modulo 4 (TCP 5400)" -Direction Inbound -Protocol TCP -LocalPort 5400 -Action Allow
   ```

3. **Sincronize o relógio** (seção 7) e **anote o IP do Módulo 3**.

**Na hora:**

1. Feche qualquer Módulo 4 aberto antes (seção 10) e inicie com `--m3 IP_DO_MODULO3:5300`.
2. Confira o painel ❶ no topo da janela:
   - **Servidor :5400: ESCUTANDO**: os outros módulos já podem conectar.
   - **Enlace M3: CONECTADO**: o M4 alcançou o Módulo 3. Se ficar DESCONECTADO, confira o IP e se o Módulo 3 está
     aberto; o M4 continua tentando a cada 500 ms e a recepção segue normalmente enquanto isso.
   - **NTP: OK**: relógio dentro de 10 ms.
3. À medida que os colegas ligarem os módulos deles, os emissores aparecem no painel ❻ (MUs, Módulo 2, chaves,
   Módulo 3) e as **Conexões** sobem no painel ❶.
4. Cadastre as condições no editor ❹ (ex.: `ia > 15 && idMU == 3`).

## 6. A janela

A janela segue a Figura 2.4.3.1 do TR:

- ❶ estado do servidor, do enlace com o Módulo 3, conexões, pacotes/s, ocorrências e NTP;
- ❷ condições, uma thread cada;
- ❸ botões;
- ❹ editor com validação a cada tecla;
- ❺ contadores por IED;
- ❻ emissores conectados;
- ❼ log;
- ❽ latências p99 e filas.

O menu **Testes** tem a injeção de falha (T10), o atraso artificial que enche a fila de uma condição (T6) e a
medição de speedup com 1 thread e N threads (T15).

## 7. Relógio (NTP)

Os pacotes levam o instante de geração (`ts`, epoch em ms UTC), e o grupo combinou relógios sincronizados no
mesmo servidor, `a.ntp.br`, com tolerância de 10 ms (o Módulo 3 mostra a diferença de cada emissor na coluna
"Δ relógio"). O Módulo 4 **só mede e avisa** (painel ❶, a cada 60 s); quem **acerta** o relógio é o serviço de
horário do Windows, configurado uma vez (PowerShell como administrador):

```powershell
net start w32time
w32tm /config /manualpeerlist:"a.ntp.br" /syncfromflags:manual /update
w32tm /resync
w32tm /query /status   # confira a "Fonte" e o horário da última sincronização
```

A configuração fica gravada e o serviço continua sincronizando sozinho. O módulo não ajusta o relógio por conta
própria porque isso exigiria rodar como administrador, e um salto de horário no meio da execução estragaria os
`ts` e as medições de latência.

## 8. Logs em disco

Cada execução grava `modulo4_AAAA-MM-DD_HHmmss_pidN.log` em `%LOCALAPPDATA%\Modulo4\logs`, com:

- um cabeçalho (versão e commit, data do build, PID, executável, argumentos);
- tudo o que aparece no log da janela;
- um resumo dos contadores a cada 60 s e no encerramento.

Para não acumular:

- partes de 10 MB;
- limpeza dos arquivos com mais de 14 dias ou além de 100 MB no total;
- mensagens iguais seguidas em uma linha só;
- no máximo 50 linhas por segundo (o excesso é contado; erros sempre entram).

A gravação tem thread própria: recepção, condições e envio nunca esperam o disco.

```powershell
explorer $env:LOCALAPPDATA\Modulo4\logs
```

Dois logs com o mesmo horário e PIDs diferentes indicam duas instâncias do módulo rodando ao mesmo tempo.

## 9. Teste em conjunto: conferir os "reinícios" relatados pelo Módulo 3

No teste de 01/12, o Módulo 3 registrou 931 "reinícios" do M4: o seq do 104/2 voltou para trás ou
`pacotesRecebidos` diminuiu. Também viu 104/2 com intervalos de 1,5 a 2 s e 104/2 sem `porIED`. O código atual
não faz nada disso; a suspeita é de um build antigo do M4 rodando em segundo plano junto com o atual. O roteiro
abaixo prova, com o que o próprio M4 gravou, de onde vieram os pacotes.

**1. Antes de começar: garantir uma única instância, do build atual:**

```powershell
# Nenhum Filtros.exe pode estar rodando (feche a janela ou encerre o processo)
Get-Process Filtros -ErrorAction SilentlyContinue | Select-Object Id, StartTime, Path
Get-Process Filtros -ErrorAction SilentlyContinue | Stop-Process

# Ninguém escutando na 5400 nem conectado à 5300 do Módulo 3 a partir desta máquina
Get-NetTCPConnection -LocalPort 5400 -State Listen -ErrorAction SilentlyContinue | Select-Object OwningProcess
Get-NetTCPConnection -RemotePort 5300 -ErrorAction SilentlyContinue | Select-Object RemoteAddress, State, OwningProcess

# Build novo e relógio sincronizado (o w32tm precisa de PowerShell como administrador)
dotnet build Filtros.sln
w32tm /resync; w32tm /query /status
```

**2. Rodar o M4 gravando a saída** (troque pelo IP do Módulo 3 informado no dia):

```powershell
dotnet run --project src\Filtros.App -- --m3 192.168.245.76:5300 --registrar-saida
```

O log da janela mostra, logo no início, onde estão os arquivos (`Log gravado em …`). No cabeçalho do `.log`:

- o **PID** deve ser o do `Get-Process Filtros`;
- a **data do build** deve ser a da compilação de agora.

Anote o horário de início para comparar com o Módulo 3.

**3. Durante o teste:** deixe rodar pelo menos alguns minutos com os outros módulos enviando. Para cada problema
(reinício, intervalo fora de 500 ms ou 104/2 sem `porIED`), peça ao responsável pelo Módulo 3 que anote:

- o **horário**;
- o **seq** dos pacotes envolvidos;
- o **IP:porta de origem** da conexão com `modulo "4"`.

**4. Depois do teste: verificar o que o M4 enviou.** Feche a janela do M4 antes, para gravar o resumo final:

```powershell
tests\integracao\.venv\Scripts\python tests\integracao\verifica_saida.py            # arquivo mais recente
tests\integracao\.venv\Scripts\python tests\integracao\verifica_saida.py --seq 1234 # pacote de um seq específico
```

O script confere:

- seq único e sempre crescente;
- `pacotesRecebidos` e `totalOcorrencias` só crescendo;
- `porIED` presente em todo 104/2, com a soma igual ao total;
- intervalo de 500 ms entre os 104/2 (pelo `ts` de geração).

**5. Como interpretar:**

| O script diz | O Módulo 3 viu | Conclusão |
|---|---|---|
| OK | "Reinícios" no mesmo horário | Os pacotes com problema não saíram desta instância. Veja o IP:porta de origem que o M3 anotou e procure outra instância: outro `.log` em `%LOCALAPPDATA%\Modulo4\logs` com horário sobreposto e outro PID, ou outra máquina/simulador enviando como `modulo "4"`, como o `sender_m4.py` do kit |
| OK, intervalos de 500 ms pelo `ts` | 104/2 a cada 1,5–2 s | O M4 gerou no tempo certo e o atraso foi na entrega. Veja no `.log` se houve "Enlace com o Módulo 3 caiu: erro de escrita (TimedOut)": o M3 lendo devagar enche o buffer, e o envio espera até 2 s e reconecta |
| Lacuna de vários segundos e "Enlace com o Módulo 3 caiu" no `.log` | Intervalo longo (ex.: 43 s) | Enlace fora do ar nesse período. Sem enlace o 104/2 não é enviado, só contado em `relatoriosDescartados` (resumo no `.log`) |
| Problema apontado | O mesmo problema | Defeito do M4: guarde o `.log` e o `_saida.ndjson` daquele horário para corrigir |

Para comparar um pacote específico, procure o seq informado pelo Módulo 3 com `--seq` (ou
`Select-String '"seq":1234,' <arquivo>_saida.ndjson`) e compare campo a campo com o que ele recebeu.

## 10. Encerrar o módulo e liberar as portas

Feche a janela (ou **Arquivo › Sair**): o módulo encerra as threads, grava o resumo final do log e libera a porta
5400. Se a porta continuar ocupada (janela esquecida aberta, programa travado, simulador em outro terminal), a
próxima instância mostra `Servidor: ERRO` no painel ❶ e tenta de novo a cada 500 ms. Para ver quem está usando as
portas do projeto e encerrar:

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

## 11. Testar sozinho com os simuladores

Sem os colegas, os dois lados da rede são simulados no seu computador:

- `mock_modulo3.py` faz o papel do **Módulo 3**: escuta a 5300, valida cada pacote recebido e mede os intervalos;
- `sim_emissores.py` faz o papel dos **emissores**: conecta na 5400 como os Módulos 1, 2, 3 e 6.

Por isso, nesse caso o M4 roda **sem** `--m3`: o padrão `127.0.0.1:5300` aponta para o mock.

Uma vez, para criar o ambiente Python (instala o `jsonschema`, que valida o 104/1 e o 104/2):

```powershell
cd tests\integracao
py -m venv .venv
.venv\Scripts\python -m pip install -r requirements.txt
```

Depois, em três terminais, nesta ordem (a ordem só evita mensagens de "indisponível" no início; tudo reconecta
sozinho):

```powershell
# Terminal 1 (em tests\integracao): mock do Módulo 3 na porta 5300
.venv\Scripts\python mock_modulo3.py --porta 5300

# Terminal 2 (na raiz do repositório): o Módulo 4
dotnet run --project src\Filtros.App

# Terminal 3 (em tests\integracao): 10 MUs em modo evento (99/2 a cada 1 ms), Módulo 2, 10 chaves e Módulo 3
.venv\Scripts\python sim_emissores.py --mus 10 --chaves 10 --evento --taxa-ms 1
```

Use `--help` em cada script para ver as opções, inclusive:

- falhas dos testes T3, T9 e T17: `--injetar truncado,utf8,grande,tipo-desconhecido,campo-extra,sem-campo,lacuna,parar-mu,duplicata,reenvio,versao2`
- queda programada do Módulo 3 (T8 e T16): `--derrubar-em 10 --derrubar-por 5`
- datagramas UDP em vez de TCP (T13): `sim_emissores.py --udp`

O kit de conexão do Módulo 3 (`servidor_teste.py`, do colega do Módulo 3) também serve de supervisório de teste
na porta 5300.

## 12. Roteiro de reprodução (testes T1 a T17 do TR)

1. Compile e rode os testes automatizados: `dotnet test Filtros.sln` (todos devem passar).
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

## 13. Estrutura do código

```text
src/
  Filtros.Core/   pacotes, catálogo de campos, linguagem de condições, contadores (sem rede)
  Filtros.Net/    servidor TCP, receptores, threads de condição, emissor ao Módulo 3, watchdog, NTP, log em disco
  Filtros.App/    interface Windows Forms e leitura da linha de comando (o executável Filtros.exe)
tests/
  Filtros.Tests/  testes unitários e de integração (xUnit)
  integracao/     simuladores dos emissores e do Módulo 3, e o verifica_saida.py (Python)
docs/
  TR-04_Modulo4.pdf   reporte técnico (versão final)
```

## Estado

Código completo das fases 1 a 8 (Entrega 2), com log em disco e aviso de NTP a 10 ms. Falta a validação do
roteiro por um colega (req. 3.5 do TR).

# Feature Specification: Módulo 4 — Filtragem de Parâmetros e Eventos em Tempo Real

**Feature Branch**: `001-filtros-tempo-real`

**Created**: 2026-10-29

**Status**: Draft

**Input**: User description: "Módulo 4 do sistema supervisório STR: recebe cópia dos pacotes dos
Módulos 1, 2, 3 (comando manual `102/10`) e 6 na porta 5400, permite ao operador cadastrar condições dinâmicas (ex.:
`ia > 15 && idMU == 3`), avalia cada condição em thread independente, contabiliza eventos
localmente (total, por IED, por condição) e emite `104/1` ao Módulo 3. Possui interface gráfica
e deve gerar o relatório técnico TR-04 no formato do modelo do professor."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Receber e interpretar pacotes dos emissores (Priority: P1)

O módulo escuta na porta 5400 e aceita conexões persistentes dos Módulos 1 (uma por MU, até 10),
2, 6 (uma por chave, até 10) e 3 (cópia do comando manual `102/10`). Cada pacote é lido, validado e disponibilizado para avaliação. Pacotes ruins nunca
derrubam o módulo.

**Why this priority**: sem recepção confiável não há o que filtrar; é a base de todo o resto.

**Independent Test**: conectar simuladores de 10 MUs, do Módulo 2, de 10 chaves do Módulo 6 e do
Módulo 3; enviar pacotes válidos, truncados, de tipo desconhecido, com campos extras, repetidos e
com `versao` maior; verificar contagem de recebidos, descartados, ignorados e duplicados e a
continuidade do fluxo.

**Acceptance Scenarios**:

1. **Given** o módulo em operação, **When** 10 MUs conectam e enviam `99/1` e `99/2`, **Then**
   cada conexão é tratada de forma independente e todos os pacotes válidos são contabilizados.
2. **Given** uma conexão ativa, **When** chega uma linha com JSON inválido, **Then** a linha é
   descartada, registrada em log e a conexão segue ativa.
3. **Given** uma conexão ativa, **When** chega um pacote com `tipo` desconhecido ou campo extra,
   **Then** o pacote ou o campo é ignorado sem erro.
4. **Given** um emissor conectado, **When** passam 3 s sem nenhum pacote ou a conexão fecha,
   **Then** o emissor é declarado perdido e seus recursos são liberados.
5. **Given** um emissor ativo, **When** chega um pacote com o mesmo `modulo`, `idOrigem` e `seq` do
   anterior, ou um `102/10`/`102/11` com `idComando` já recebido (reenvio do contrato), **Then** o
   pacote é processado uma única vez: não é contado de novo nem avaliado, e `duplicados` aumenta.
6. **Given** uma conexão ativa, **When** chega um pacote com `versao` maior que 1, **Then** o módulo
   processa os campos que conhece e registra um aviso no log (uma vez por emissor).

---

### User Story 2 - Cadastrar condições dinamicamente (Priority: P1)

O operador digita uma expressão (ex.: `ia > 15 && idMU == 3`), vê a validação em tempo real, os
tipos de pacote aplicáveis (declarados e inferidos) e confirma. A condição recebe um
`idCondicao` automático e começa a valer sem reiniciar o módulo.

**Why this priority**: é a função central pedida no enunciado do Módulo 4.

**Independent Test**: cadastrar, pausar e remover condições válidas e inválidas durante o
recebimento contínuo de pacotes; verificar mensagens de erro e ausência de interrupção das
demais condições.

**Acceptance Scenarios**:

1. **Given** a interface aberta, **When** o operador confirma `ia > 15 && idMU == 3`, **Then** a
   condição recebe o próximo `idCondicao` e os tipos aplicáveis `99/1` e `99/2`.
2. **Given** uma expressão com campo inexistente, **When** o operador tenta confirmar, **Then**
   a interface recusa e indica o campo e a posição do erro.
3. **Given** uma expressão que cita `ia` e `estado`, **When** o operador tenta confirmar,
   **Then** a interface recusa como inatingível, pois nenhum tipo de pacote contém os dois.
4. **Given** tipos declarados incompatíveis com os inferidos, **When** o operador confirma,
   **Then** a interface recusa e explica a contradição.

---

### User Story 3 - Avaliar condições em tempo real e notificar o Módulo 3 (Priority: P1)

Cada condição ativa é avaliada por uma thread própria sobre os pacotes dos tipos aplicáveis.
Quando a condição é atendida, o módulo envia `104/1` ao Módulo 3 identificando a condição e o
pacote que a disparou.

**Why this priority**: entrega o valor "em tempo real" e a integração com o supervisório.

**Independent Test**: enviar um `99/2` com `ia = 18` do MU 3 com a condição `ia > 15 && idMU == 3`
ativa; capturar na porta 5300 simulada o `104/1` e conferir todos os campos.

**Acceptance Scenarios**:

1. **Given** a condição ativa, **When** chega `99/2` com `ia = 18` e `idMU = 3`, **Then** um
   `104/1` é enviado ao Módulo 3 com `idCondicao`, `descricao`, `tipoDisparo = "99/2"`,
   `moduloDisparo = "1"`, `idOrigemDisparo = 3` e `seqDisparo` do pacote.
2. **Given** a condição ativa, **When** chega `99/1` com `ia = 12`, **Then** nenhum `104/1` é
   enviado.
3. **Given** 10 MUs em modo evento (1 ms), **When** a condição é satisfeita continuamente,
   **Then** o envio de `104/1` respeita o intervalo mínimo por condição e origem e as demais
   ocorrências são contadas como suprimidas.
4. **Given** duas condições ativas, **When** uma delas falha internamente, **Then** a outra segue
   avaliando normalmente.

---

### User Story 4 - Contabilizar eventos localmente (Priority: P2)

O módulo mantém contadores de pacotes recebidos, ocorrências por condição, por IED e por tipo,
visíveis na interface, sem enviá-los pela rede.

**Why this priority**: atende ao requisito de contabilização do enunciado sem alterar o
contrato do Módulo 3.

**Independent Test**: enviar um conjunto conhecido de pacotes; conferir que a soma por IED é
igual ao total e que os valores batem com o esperado.

**Acceptance Scenarios**:

1. **Given** duas condições e três IEDs, **When** pacotes conhecidos são enviados, **Then** os
   contadores por condição e por IED batem com os valores calculados offline.
2. **Given** 22 conexões simultâneas, **When** os contadores são atualizados em paralelo,
   **Then** nenhuma contagem é perdida.

---

### User Story 5 - Monitorar a saúde das conexões (Priority: P2)

O operador vê o estado de cada emissor (ativo, atrasado, perdido), lacunas de `seq` e o estado
do enlace com o Módulo 3. O módulo envia heartbeat `1/1` a cada 1 s e reconecta a cada 500 ms.

**Why this priority**: operação confiável e diagnóstico durante a demonstração.

**Independent Test**: derrubar o servidor do Módulo 3 e um emissor; observar estados e a
reconexão.

**Acceptance Scenarios**:

1. **Given** o Módulo 3 indisponível, **When** a conexão cai, **Then** o módulo continua
   recebendo, avaliando e contando e tenta reconectar a cada 500 ms.
2. **Given** um emissor que pula números de `seq`, **When** a lacuna é detectada, **Then** o
   número de pacotes perdidos daquele emissor aumenta na interface.

---

### User Story 6 - Persistir condições e contingência de transporte (Priority: P3)

Condições são gravadas em arquivo local e recarregadas na inicialização; se o grupo comutar o
transporte para UDP broadcast, o módulo também escuta datagramas na porta 5400.

**Why this priority**: conveniência e plano B previsto no contrato; não bloqueia a demonstração.

**Independent Test**: reiniciar o módulo e conferir as condições; enviar datagramas JSON.

**Acceptance Scenarios**:

1. **Given** condições cadastradas, **When** o módulo reinicia, **Then** elas voltam ativas com
   os mesmos textos e novos `idCondicao` que não colidem com os anteriores.

---

### Edge Cases

- Campo opcional ausente no pacote (ex.: `va` em um `99/1` sem tensão): o termo é falso, sem erro.
- Campo obrigatório ausente (cabeçalho ou corpo; obrigatório é todo campo do contrato sem a marca
  "(opc.)", ex.: `ia` em um `99/1`): o pacote é descartado e registrado (contrato, seção 8).
- Campo com tipo inesperado (texto onde se esperava número): termo falso e contador de
  anomalias incrementado.
- `seq` menor que o anterior: reinício do emissor; recomeça a contagem de lacunas.
- Linha maior que 64 KiB: descartada e registrada.
- Módulo 6 abre uma conexão por chave (decidido no contrato v1.1): cada conexão traz um emissor
  (`idOrigem` = `idChave`) com `seq` e heartbeat próprios; o módulo continua tratando conexão e
  emissor (`modulo`, `idOrigem`) como conceitos distintos.
- Reenvio do `102/10` (até 3 envios do mesmo `idComando` a cada 50 ms) e repetição do `102/11`
  pelo Módulo 6: só o primeiro é processado.
- `102/10` do operador (Módulo 3): `idEvento = ""` e `tsMedida = 0`; são valores válidos.
- `modo` existe no `99/x` (`NORMAL`, `EVENTO`) e no `102/1`/`102/11` (`NORMAL`, `MANUTENCAO`): a
  enumeração depende do tipo de pacote.
- Fila de uma condição cheia: descarta o pacote mais antigo e conta o descarte.
- Remoção de condição enquanto há pacotes na fila: a thread encerra de forma ordenada.
- Porta 5400 ocupada na inicialização: erro claro e nova tentativa a cada 500 ms.
- Relógio sem NTP: avisar na interface; as latências medidas podem ficar imprecisas.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O módulo MUST escutar como servidor TCP na porta 5400, aceitar conexões
  persistentes e tratar cada conexão aceita em uma thread própria, com NDJSON e
  `TCP_NODELAY = true` (Contrato v1.1).
- **FR-002**: O módulo MUST interpretar `1/1`, `99/1`, `99/2`, `101/1`, `101/2`, `102/1`,
  `102/10` e `102/11` com os campos do contrato v1.1 (inclusive `modo` no `102/1` e no `102/11`) e
  o cabeçalho comum (`tipo`, `versao`, `modulo`, `idOrigem`, `seq`, `ts`). O `102/10` pode vir do
  Módulo 2 (proteção) ou do Módulo 3 (comando manual, `origemComando = "OPERADOR"`).
- **FR-003**: O módulo MUST descartar e registrar linhas inválidas (inclusive pacote sem campo
  obrigatório do cabeçalho ou do corpo) e MUST ignorar `tipo` ou campos desconhecidos sem
  derrubar conexões.
- **FR-004**: O módulo MUST declarar emissor perdido após 3 s sem pacote (heartbeat incluso) ou
  conexão fechada, e liberar seus recursos.
- **FR-005**: O operador MUST poder adicionar, pausar, retomar e remover condições em tempo de
  execução; alterar uma expressão equivale a criar nova condição.
- **FR-006**: A linguagem de condições MUST suportar `>`, `<`, `>=`, `<=`, `==`, `!=` entre
  campo e literal (número ou texto) e conjunção `&&` entre termos.
- **FR-007**: O módulo MUST validar sintaxe, existência de campo, compatibilidade de tipo e
  valores de enumeração (por tipo de pacote), informando posição e motivo de cada erro.
- **FR-008**: O módulo MUST gerar `idCondicao` por auto-incremento, sem reutilização na sessão.
- **FR-009**: Cada condição MUST guardar os tipos de pacote declarados e os inferidos pelos
  campos citados e MUST aplicar a interseção, recusando contradição ou condição inatingível.
- **FR-010**: Cada condição ativa MUST ser avaliada por uma thread independente com fila
  própria, recebendo somente pacotes dos seus tipos aplicáveis.
- **FR-011**: Ao atender uma condição, o módulo MUST enviar `104/1` ao Módulo 3 (porta 5300)
  com `idCondicao`, `descricao`, `tipoDisparo`, `moduloDisparo`, `idOrigemDisparo`, `seqDisparo`
  e cabeçalho comum (`modulo = "4"`, `idOrigem = 1`).
- **FR-020**: O módulo MUST enviar ao Módulo 3, a cada 0,5 s e mesmo sem ocorrências, o relatório
  periódico `104/2` em JSON (totais de pacotes e de ocorrências, por IED e por condição), conforme
  o enunciado do professor (item d); o `104/1` e o `1/1` do contrato v1.1 continuam sendo enviados.
- **FR-012**: O módulo MUST enviar heartbeat `1/1` a cada 1 s ao Módulo 3 e reconectar a cada
  500 ms quando o enlace cair.
- **FR-013**: O módulo MUST manter contadores locais (recebidos, ocorrências por condição, por
  IED e por tipo; descartados; suprimidos; perdas de `seq`) com atualização atômica e sem
  transmiti-los pela rede.
- **FR-014**: O módulo MUST limitar a taxa de `104/1` por par condição e origem com intervalo
  mínimo configurável (padrão 100 ms) e contar as ocorrências suprimidas.
- **FR-015**: O módulo MUST continuar recebendo, avaliando e contando com o Módulo 3 fora do ar.
- **FR-016**: O módulo MUST oferecer interface gráfica com gerenciamento de condições,
  contadores, conexões, log e estado do enlace com o Módulo 3.
- **FR-017**: O módulo MUST detectar lacunas de `seq` por emissor e contabilizá-las.
- **FR-018**: O módulo SHOULD persistir e recarregar as condições (P3).
- **FR-019**: O módulo MAY escutar datagramas UDP na porta 5400 como contingência (P3).
- **FR-021**: O módulo MUST processar uma única vez o pacote repetido (mesmo `modulo`, `idOrigem` e
  `seq`) e o `102/10` ou `102/11` com `idComando` já recebido do mesmo emissor, contando-os em
  `duplicados` sem avaliá-los (contrato v1.1, seção 8).
- **FR-022**: O módulo MUST processar os campos conhecidos de um pacote com `versao` maior que a
  suportada (1) e registrar um aviso no log, uma vez por emissor (contrato v1.1, seção 8).

### Key Entities

- **Condição**: expressão cadastrada pelo operador; possui `idCondicao`, texto canônico, termos,
  tipos declarados, inferidos e aplicáveis, estado, intervalo mínimo de reenvio e contadores.
- **Termo**: comparação entre um campo e um literal com um operador relacional.
- **Pacote**: mensagem NDJSON recebida; cabeçalho comum e campos específicos por tipo.
- **Emissor**: instância que gera pacotes (`modulo`, `idOrigem`), com `seq` e último instante.
- **Conexão**: canal TCP aceito; no contrato v1.1 cada conexão carrega um emissor (o Módulo 6 abre
  uma por chave), mas o módulo não depende disso.
- **Ocorrência**: par (condição, pacote) em que a condição foi satisfeita.
- **Contadores**: totais por condição, IED (`idMU` ou origem) e tipo.
- **Notificação 104/1**: pacote de saída que referencia a ocorrência.
- **Enlace com o Módulo 3**: conexão cliente do módulo ao supervisório.
- **Log**: registro de descartes, erros e mudanças de estado.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Com 10 MUs em modo evento (cerca de 10 000 pacotes/s) e até 10 condições ativas,
  nenhum pacote válido é perdido na recepção durante 60 s.
- **SC-002**: Em 99 % dos casos, o tempo entre chegada do pacote e conclusão da avaliação é de
  no máximo 5 ms (meta do módulo, a confirmar com o grupo).
- **SC-003**: Em 99 % dos casos, o tempo entre chegada do pacote e envio do `104/1` é de no
  máximo 20 ms (meta do módulo, a confirmar com o grupo).
- **SC-004**: Cadastrar, pausar ou remover uma condição não interrompe o processamento das
  demais nem causa perda de pacotes.
- **SC-005**: 100 % das entradas inválidas dos testes (linhas truncadas, tipo desconhecido,
  campo extra, campo obrigatório faltando, pacotes repetidos, `versao` maior) são tratadas sem encerrar nenhuma conexão ou
  thread.
- **SC-006**: Um emissor perdido é detectado em até 3,5 s e o enlace com o Módulo 3 é restaurado
  em até 1 s após o retorno do servidor.
- **SC-007**: A soma dos contadores por IED é igual ao total de ocorrências em todos os testes.
- **SC-009**: O `104/2` chega ao mock do Módulo 3 a cada 500 ms (± 50 ms) e seus totais coincidem com os contadores locais.
- **SC-008**: Um colega consegue compilar, executar e reproduzir os testes do TR em menos de
  30 minutos seguindo apenas o repositório.

## Assumptions

- O grupo adota o Contrato de Pacotes v1.1 (em revisão; texto completo de 17 páginas); mudanças
  futuras entram como v1.2. O caminho crítico de 32 ms é decisão do grupo, acima do texto atual
  do contrato (que ainda traz 42 ms), e será publicado na v1.2.
- A estrutura do Módulo 3 (Bruno) não será alterada; o `104/1` é o único canal de saída.
- Plataforma de referência: C# / .NET com Windows Forms, conforme a Prática 1.
- Os módulos 1, 2, 3 e 6 podem ser substituídos por simuladores durante o desenvolvimento.
- Máquinas sincronizadas por NTP para validar latências.
- As metas de latência do Módulo 4 (SC-002 e SC-003) e o intervalo mínimo de 100 ms do `104/1`
  são propostas do módulo, pois o contrato v1.2 só fixa o caminho crítico de 32 ms, do qual o Módulo
  4 está fora.
- Valores por IED usam `idMU` quando o pacote o contém; caso contrário, a origem `modulo#idOrigem`.
- Harmônicas (`harmA`, `harmB`, `harmC`) e `fasesDiscrepantes` (listas) ficam fora do filtro na
  v1.0; só campos escalares são filtráveis.

<!--
Sync Impact Report
- Version change: (template) -> 1.0.0
- Principles added: I-VII (todas novas)
- Sections added: Restrições Técnicas e de Plataforma; Fluxo de Trabalho e Portões de Qualidade
- Removed sections: nenhuma
- Deferred TODOs: nenhum
-->
# Módulo 4 (Filtros) — Constituição do Projeto TR-04

Projeto da disciplina Sistemas em Tempo Real (STR), UFU. Escopo: Módulo 4 — filtragem de
parâmetros e eventos em tempo real — dentro do sistema supervisório de 6 módulos do grupo.

## Core Principles

### I. Fidelidade ao Contrato de Pacotes v1.1 (NON-NEGOTIABLE)
O Contrato de Pacotes v1.1 é a fonte da verdade para portas, tipos, campos, unidades e
transporte. O resumo v1.0 está desatualizado e só vale onde o v1.1 for omisso. O Módulo 4 MUST
emitir somente os pacotes `104/1` e `1/1` exatamente como definidos, MUST NOT exigir mudança na
estrutura de pacotes de outro módulo e MUST propor ao grupo qualquer alteração de contrato antes
de usá-la.
Rationale: oito pessoas integram seis módulos independentes; só um contrato estável permite
substituir um módulo por o de outra equipe.

### II. Tempo Real e Concorrência Explícita
O módulo MUST seguir o modelo de threads da Prática 1: uma thread por conexão de emissor aceita
(regra do contrato), uma thread independente por condição cadastrada (requisito do módulo), uma
thread de saída para o Módulo 3 e uma thread de supervisão (watchdog). Todo dado compartilhado
MUST ser protegido por exclusão mútua ou operação atômica. Nenhuma thread de recepção pode
bloquear em espera por consumidores; filas MUST ser limitadas, com política de descarte
contabilizada.
Rationale: o objetivo do projeto é treinar modelagem de sistemas STR; latência previsível
depende de isolamento entre recepção, avaliação e envio.

### III. Robustez Diante de Entrada Imperfeita
Pacote ruim não derruba ninguém: JSON inválido é descartado e registrado em log; `tipo` ou
campo desconhecido é ignorado. Emissor com conexão fechada ou 3 s sem pacote é considerado
perdido e seus recursos MUST ser liberados. Reconexão com o Módulo 3 MUST ocorrer a cada
500 ms. Falha em uma thread de condição MUST NOT afetar as demais.

### IV. Independência do Módulo
O Módulo 4 MUST operar com emissores reais ou simulados (Módulo 1b, simuladores próprios) e MUST
continuar recebendo, avaliando e contando mesmo sem o Módulo 3. Os contadores de eventos
(total, por IED, por condição) são locais e não são transmitidos pela rede.

### V. Rastreabilidade do Relatório Técnico
O TR-04 MUST seguir a estrutura do modelo do professor (resumo, introdução, requisitos,
modelagem) e conter um equivalente para cada tipo de figura e tabela do modelo, mais casos de
uso, fluxogramas e modelo conceitual. Todo requisito MUST apontar para pelo menos um cenário e
um teste de validação; todo teste MUST apontar para um requisito.

### VI. Reprodutibilidade
Código-fonte em repositório Git, relatório em PDF, instruções de build e execução e simuladores
de emissor MUST permitir que terceiros reproduzam os testes do TR sem contato com os autores.

### VII. Simplicidade e Escopo Versionado
A versão 1.0 implementa o mínimo que cumpre o enunciado: expressões com operadores relacionais
e `&&`. Disjunção, parênteses, harmônicas indexadas, persistência e contingência UDP entram em
versões posteriores registradas na tabela de versionamento. Complexidade adicional MUST ser
justificada por requisito.

## Restrições Técnicas e de Plataforma

- Plataforma de referência: C# / .NET com Windows Forms, como na Prática 1 (Visual Studio).
- Transporte: TCP, um JSON por linha (NDJSON), conexão persistente, `TCP_NODELAY = true`.
- Portas: servidor do Módulo 4 em 5400; cliente do Módulo 3 em 5300.
- Relógio: máquinas sincronizadas por NTP; `ts` em milissegundos epoch UTC.
- Metas de latência internas do Módulo 4 são propostas do módulo (o contrato só fixa o caminho
  crítico de 42 ms, do qual o Módulo 4 está fora) e MUST ser confirmadas com o grupo.

## Fluxo de Trabalho e Portões de Qualidade

- Fluxo: constitution, specify, clarify (se necessário), plan, tasks, implement, converge.
- Portão 1 (antes do plano): spec sem marcadores `[NEEDS CLARIFICATION]` e checklist aprovado.
- Portão 2 (antes das tarefas): plano verificado contra os Princípios I-VII.
- Portão 3 (antes de entregar o TR): campos, portas, tempos e IDs conferidos contra o contrato;
  matriz requisito x cenário x teste completa; todas as figuras renderizadas e legíveis.
- Decisões fechadas com o grupo são registradas no spec com data e responsável.

## Governance

Esta constituição prevalece sobre preferências locais de implementação. Emendas exigem registro
da mudança, justificativa e revisão do impacto sobre spec, plano e TR. Versionamento semântico:
MAJOR remove ou redefine princípio; MINOR adiciona princípio ou seção; PATCH esclarece texto.
Toda entrega revisa conformidade com os Princípios I-VII; desvios exigem justificativa na tabela
de complexidade do plano.

**Version**: 1.0.0 | **Ratified**: 2026-10-29 | **Last Amended**: 2026-10-29

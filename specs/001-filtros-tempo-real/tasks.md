# Tasks: Módulo 4 — Filtros em Tempo Real

**Input**: `spec.md`, `plan.md`, `research.md`, `data-model.md`, `contracts/`, `quickstart.md`
**Legenda**: `[x]` concluída · `[ ]` pendente · `[P]` pode rodar em paralelo · `[USn]` história de usuário

> Estado em 2026-10-29: etapa de **especificação e TR-04** concluída. O código-fonte e os
> simuladores (fases 1 a 8) ainda não foram escritos; as tarefas abaixo são o roteiro da
> próxima etapa.

## Fase 0 — Especificação e relatório técnico (TR-04)

- [x] T001 Constituição do projeto em `.specify/memory/constitution.md` (7 princípios)
- [x] T002 Especificação `spec.md` (6 histórias, FR-001..FR-019, SC-001..SC-008)
- [x] T003 Checklist de qualidade `checklists/requirements.md`
- [x] T004 Plano `plan.md` e decisões `research.md` (R1..R9)
- [x] T005 Modelo de dados `data-model.md`
- [x] T006 Contratos: `contracts/pacotes-recebidos.md`, `contracts/104-1.schema.json`, `contracts/gramatica-condicoes.md`
- [x] T007 Roteiro `quickstart.md`
- [x] T008 Gerar as 24 figuras do TR (`docs/TR-04/figuras/gerar_figuras.py`): casos de uso, blocos, cenários, máquinas de estados, interface, rede, threads, modelo conceitual, fluxo de mensagens, sequências e fluxogramas
- [x] T009 Redigir o TR-04 na estrutura do modelo do professor (`docs/TR-04/build`) e exportar `.docx` e `.pdf`
- [x] T010 Validar o `.docx` e conferir portas, campos e IDs contra o Contrato v1.1
- [x] T010b Auditoria linha a linha do TR contra Contrato v1.1, resumo v1.0, sugestões do professor, modelo do Módulo 1, TR do Victor e Prática 1 (2026-11-01): 104/1 opcional, relatório de 0,5 s (enunciado d), capa/ficha/cabeçalho/IPSO/legendas alinhados ao modelo
- [x] T011 Decisões do Apêndice B confirmadas em 2026-11-01 (C#/.NET 8 WinForms, antirrajada 100 ms, metas 5/20 ms, Módulo 6 com uma conexão e várias chaves, `seq` único)
- [x] T012 Dados do autor preenchidos no TR (v1.1); cabeçalho e capa adaptados para trabalho de estudante
- [x] T013 Relatório periódico `104/2` (0,5 s) incluído no TR v1.1 (req. 2.17, Evento 7, T16) e na spec (FR-020, SC-009)
- [x] T014 Módulo 3 confirmou o recebimento do 104/1 e do 104/2 (2026-11-01); incluir o 104/2 no contrato v1.2

## Fase 1 — Setup

- [ ] T101 Criar a solução `Filtros.sln` com `src/Filtros.Core`, `src/Filtros.Net`, `src/Filtros.App` e `tests/Filtros.Tests`
- [ ] T102 [P] Configurar xUnit e o analisador de código
- [ ] T103 [P] Criar `tests/integracao/` com `mock_modulo3.py` e `sim_emissores.py` (modos normal e evento, injeção de linhas inválidas)

## Fase 2 — Fundação (bloqueia as histórias)

- [ ] T201 Modelos de pacote e catálogo de campos por tipo (`contracts/pacotes-recebidos.md`)
- [ ] T202 Contadores com `Interlocked` e `lock`, com `snapshot()`
- [ ] T203 Log em fila drenada pelo temporizador da interface
- [ ] T204 Filas limitadas com descarte do mais antigo (4096 e 1024)

## Fase 3 — US1: Receber e interpretar pacotes (P1)

- [ ] T301 [US1] Servidor TCP na porta 5400, thread aceitadora e receptor por conexão
- [ ] T302 [US1] Leitura NDJSON com limite de 64 KiB e descarte de linhas inválidas
- [ ] T303 [US1] Tipos desconhecidos e campos extras ignorados
- [ ] T304 [US1] Emissores, lacunas de `seq` e watchdog (2 s e 3 s)
- [ ] T305 [US1] Testes T1, T2, T3 e T9 do TR

## Fase 4 — US2: Cadastrar condições (P1)

- [ ] T401 [US2] Analisador léxico e sintático (descida recursiva) com posição de erro
- [ ] T402 [US2] Validação semântica e códigos de erro
- [ ] T403 [US2] Inferência de tipos por interseção e conferência com os declarados
- [ ] T404 [US2] `idCondicao` por auto-incremento e forma canônica
- [ ] T405 [US2] Testes T4 e T5 do TR

## Fase 5 — US3: Avaliar e notificar o Módulo 3 (P1)

- [ ] T501 [US3] Thread e fila por condição; vetor copy-on-write com `Volatile.Read`
- [ ] T502 [US3] Avaliação dos termos (curto-circuito, campo ausente, tolerância 1e-6)
- [ ] T503 [US3] Antirrajada por (condição, origem)
- [ ] T504 [US3] Emissor do Módulo 3: 104/1, relatório 104/2 a cada 500 ms (sem acúmulo de atraso), heartbeat 1/1 e reconexão a cada 500 ms
- [ ] T507 [US3] Teste T16 do TR (104/2: intervalo, esquema `contracts/104-2.schema.json`, totais iguais aos contadores)
- [ ] T505 [US3] Isolamento de falha por condição
- [ ] T506 [US3] Testes T6, T8, T10 e T11 do TR

## Fase 6 — US4 e US5: Contadores e saúde (P2)

- [ ] T601 [US4] Contadores por IED, condição e tipo com as invariantes
- [ ] T602 [US5] Estados de conexão e enlace; teste T12 do TR
- [ ] T603 [US5] Testes T8 e T14 do TR

## Fase 7 — Interface gráfica

- [ ] T701 Janela principal com os oito elementos (Figura 2.4.3.1 do TR)
- [ ] T702 Temporizador de 500 ms com snapshot; sem chamadas à interface a partir das threads de trabalho
- [ ] T703 Testes T7 e T15 do TR (inclui latência p99 e speedup)

## Fase 8 — US6 e acabamento (P3)

- [ ] T801 [US6] Persistência das condições e recarga
- [ ] T802 [US6] Escuta UDP na porta 5400 (contingência)
- [ ] T803 Encerramento ordenado (`Join`) e teste T13 do TR
- [ ] T804 Validar o roteiro do `quickstart.md` com um colega (requisito 3.5)

## Dependências

Fase 0 → Fase 1 → Fase 2 → Fases 3, 4 e 5 (nessa ordem de prioridade; 4 e 5 dependem de 2 e 3) →
Fase 6 → Fase 7 → Fase 8.

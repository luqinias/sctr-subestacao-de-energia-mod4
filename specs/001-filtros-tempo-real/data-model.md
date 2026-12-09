# Data Model: Módulo 4 — Filtros em Tempo Real

## Condicao

| Campo | Tipo | Regra |
|---|---|---|
| idCondicao | int | auto-incremento a partir de 1; nunca reutilizado na sessão |
| texto | string | forma canônica: espaços normalizados, texto entre aspas duplas, até 200 caracteres |
| termos | Termo[] | de 1 a 8 termos ligados por `&&` |
| tiposDeclarados | string[] | opcional; subconjunto dos tipos de entrada filtráveis |
| tiposInferidos | string[] | interseção dos tipos que contêm todos os campos citados |
| tiposAplicaveis | string[] | declarados (se houver) dentro dos inferidos; nunca vazio |
| estado | enum | CRIADA, ATIVA, PAUSADA, ENCERRANDO, ENCERRADA, FALHA |
| intervaloMinimoMs | int | padrão 100; faixa 0 a 60 000 |
| criadaEm | long | epoch ms UTC |

Transições: CRIADA -> ATIVA; ATIVA <-> PAUSADA; ATIVA/PAUSADA -> ENCERRANDO -> ENCERRADA;
qualquer -> FALHA (exceção na thread). A expressão é imutável; editar = remover e criar nova.

## Termo

| Campo | Tipo | Regra |
|---|---|---|
| campo | string | existe no catálogo de campos |
| operador | enum | GT, LT, GE, LE, EQ, NE |
| literal | número ou texto | tipo igual ao do campo; texto só com EQ e NE |
| posicao | int | posição no texto, para mensagens de erro |

## Pacote (recebido)

Cabeçalho: `tipo` string, `versao` int, `modulo` string, `idOrigem` int, `seq` long, `ts` long.
Corpo: campos planos conforme tipo (ver `contracts/pacotes-recebidos.md`). Metadados locais:
`tChegadaTicks` (Stopwatch), `conexaoId`.

## Emissor

`modulo`, `idOrigem`, `ultimoSeq`, `pacotesPerdidos`, `ultimoVistoTicks`, `estado`
(ATIVO, ATRASADO a partir de 2 s, PERDIDO a partir de 3 s), `comandosRecentes` (últimos 256
pares (`tipo`, `idComando`) de `102/10` e `102/11`, para descartar reenvios) e `avisouVersao`
(bool, para registrar o aviso de `versao` maior uma única vez). Escrito só pelo receptor da
conexão do emissor.

## Conexao

`conexaoId`, `endpointRemoto`, `estado` (CONECTADA, IDENTIFICADA, ATIVA, ATRASADA, PERDIDA,
ENCERRADA), `threadId`, `emissores[]`, `bytesRecebidos`, `linhasInvalidas`.

## Contadores

- escalares: `recebidosTotal`, `descartadosInvalidos`, `ignoradosTipoDesconhecido`,
  `duplicados`, `avisosVersao`,
  `anomaliasTipoCampo`, `ocorrenciasTotal`, `enviados104`, `suprimidos104`,
  `descartadosFilaCondicao`, `descartadosFilaSaida`
- mapas: `recebidosPorTipo[tipo]`, `recebidosPorOrigem[modulo#idOrigem]`,
  `ocorrenciasPorCondicao[idCondicao]`, `ocorrenciasPorIED[chaveIED]`,
  `ocorrenciasPorCondicaoIED[(idCondicao, chaveIED)]`
- `chaveIED` = `idMU` quando o pacote o contém; senão `modulo#idOrigem`.

Invariantes: soma de `ocorrenciasPorIED` = `ocorrenciasTotal`; `enviados104 + suprimidos104 +
(pendentes na fila de saída) + descartadosFilaSaida` = `ocorrenciasTotal`.

## Notificacao104_1 (saída)

Ver `contracts/104-1.schema.json`. `descricao` = `Condicao.texto`; `tipoDisparo`,
`moduloDisparo`, `idOrigemDisparo`, `seqDisparo` = `tipo`, `modulo`, `idOrigem`, `seq` do pacote
que satisfez a condição.

## EnlaceM3

`estado` (DESCONECTADO, CONECTANDO, CONECTADO), `ultimaConexao`, `tentativas`, `seqSaida`.

## Relatorio104_2 (saída, a cada 0,5 s)

`tipo` "104/2"; cabeçalho comum (`modulo` "4", `idOrigem` 1, `seq` único com 104/1 e 1/1, `ts`);
`intervaloMs` 500; `pacotesRecebidos`; `totalOcorrencias`; `emissoresAtivos`; `emissoresPerdidos`;
`porIED[{chaveIED, ocorrencias}]` (soma = `totalOcorrencias`); `condicoes[{idCondicao, descricao, estado,
ocorrencias, porIED[]}]`. Gerado pela thread do Emissor M3 a partir de um snapshot dos contadores;
sem enlace, o período é contado em `relatoriosDescartados` e nada é enfileirado.

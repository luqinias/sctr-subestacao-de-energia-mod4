# Contrato de entrada — Porta 5400 (Contrato de Pacotes v1.1)

Fonte: `contrato-pacotes-v1.1.drawio.pdf`, página do Módulo 4. Transporte: TCP, NDJSON,
conexão persistente, `TCP_NODELAY = true`. Quem envia é cliente; o Módulo 4 é servidor.

Cabeçalho comum (todo pacote): `tipo` string, `versao` int (1), `modulo` string, `idOrigem` int,
`seq` long, `ts` long (epoch ms UTC).

## Catálogo de campos filtráveis (v1.0 do Módulo 4)

| Tipo | Emissor | Campos escalares filtráveis (além do cabeçalho) |
|---|---|---|
| 1/1 | todos | `intervaloMs` (usado só para vivacidade; não filtrável) |
| 99/1 | Módulo 1 | `idMU` int, `idAtivo` str, `modo` str, `janelaMs` int, `nPontos` int, `ia` `ib` `ic` float, `va` `vb` `vc` float (opc.), `freq` float (opc.) |
| 99/2 | Módulo 1 | os de `99/1` + `tsDeteccao` long |
| 101/1 | Módulo 2 | `idEvento` str, `idMU` int, `idAtivo` str, `funcao` str ("50" ou "51"), `correnteA` float, `pickupA` float, `tsMedida` long |
| 101/2 | Módulo 2 | `idEvento` str, `idMU` int, `idAtivo` str |
| 102/1 | Módulo 6 | `idChave` int, `idAtivo` str, `idMU` int, `estado` str, `estadoA` `estadoB` `estadoC` str (opc.) |
| 102/10 | Módulo 2 | `idComando` str, `idChave` int, `acao` str, `origemComando` str, `idEvento` str (opc.), `tsMedida` long (opc.) |
| 102/11 | Módulo 6 | `idComando` str, `idChave` int, `resultado` str, `estado` str, `tsExecucao` long |

Campos de lista (`harmA`, `harmB`, `harmC`, `fasesDiscrepantes`, `fases`) não são filtráveis na
v1.0 (somente escalares).

## Enumerações

| Campo | Valores |
|---|---|
| modo | `NORMAL`, `EVENTO` |
| funcao | `50`, `51` |
| acao | `ABRIR`, `FECHAR` |
| origemComando | `PROTECAO`, `OPERADOR` |
| estado, estadoA, estadoB, estadoC | `ABERTA`, `FECHADA`, `INDEFINIDA`, `FALHA` |
| resultado | `EXECUTADO`, `JA_NO_ESTADO`, `REJEITADO` |

## Taxas esperadas

- `99/1`: no máximo a cada 100 ms por MU; `99/2`: a cada 1 ms por MU durante o evento
  (10 MUs: cerca de 10 000 pacotes/s).
- `1/1`: a cada 1 s por emissor; `102/1`: a cada 1 s e a cada mudança de estado por chave.

## Tratamento de erros (Resumo v1.0, seção 1)

JSON inválido: descartar e registrar em log. `tipo` ou campo desconhecido: ignorar.

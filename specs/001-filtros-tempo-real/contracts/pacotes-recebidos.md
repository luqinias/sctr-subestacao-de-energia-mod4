# Contrato de entrada — Porta 5400 (Contrato de Pacotes v1.1)

Fonte: `Contrato_de_Pacotes_v1.1_NOVO.pdf` (texto completo, 17 páginas, em revisão), seções 3, 5,
6 e 8; o diagrama `contrato-pacotes-v1.1.pdf` fica como visão geral. Transporte: TCP, NDJSON,
conexão persistente, `TCP_NODELAY = true`. Quem envia é cliente; o Módulo 4 é servidor.

Conexões na porta 5400: uma por MU (Módulo 1), uma do Módulo 2, **uma por chave** do Módulo 6
(`idOrigem` = `idChave`, `seq` e `1/1` próprios) e uma do Módulo 3, que envia a cópia do `102/10`
manual do operador.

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
| 102/1 | Módulo 6 | `idChave` int, `idAtivo` str, `idMU` int, `estado` str, `modo` str, `estadoA` `estadoB` `estadoC` str (opc.) |
| 102/10 | Módulo 2 (proteção); Módulo 3 (comando manual) | `idComando` str, `idChave` int, `acao` str, `origemComando` str, `idEvento` str (`""` no operador), `tsMedida` long (`0` no operador) |
| 102/11 | Módulo 6 | `idComando` str, `idChave` int, `resultado` str, `estado` str, `modo` str, `tsExecucao` long |

Campos de lista (`harmA`, `harmB`, `harmC`, `fasesDiscrepantes`, `fases`) não são filtráveis na
v1.0 (somente escalares).

Obrigatoriedade (contrato v1.1, seção 6): todo campo sem a marca "(opc.)" é obrigatório, inclusive
os campos de lista `fasesDiscrepantes` (99/2) e `fases` (101/1). São opcionais só `va` `vb` `vc`,
`freq` e `harmA` `harmB` `harmC` (99/x) e `estadoA` `estadoB` `estadoC` (102/1). O pacote sem campo
obrigatório é descartado; o campo opcional ausente torna falso o termo que o cita.

## Enumerações

| Campo | Valores |
|---|---|
| modo (99/1, 99/2) | `NORMAL`, `EVENTO` |
| modo (102/1, 102/11) | `NORMAL`, `MANUTENCAO` (chave aberta pelo operador e bloqueada) |
| funcao | `50`, `51` |
| acao | `ABRIR`, `FECHAR` |
| origemComando | `PROTECAO`, `OPERADOR` |
| estado, estadoA, estadoB, estadoC | `ABERTA`, `FECHADA`, `INDEFINIDA`, `FALHA` |
| resultado | `EXECUTADO`, `JA_NO_ESTADO`, `REJEITADO` |

## Taxas esperadas

- `99/1`: no máximo a cada 100 ms por MU; `99/2`: a cada 1 ms por MU durante o evento
  (10 MUs: cerca de 10 000 pacotes/s).
- `1/1`: a cada 1 s por emissor; `102/1`: a cada 1 s e a cada mudança de estado por chave.
- `102/10`: o emissor reenvia o mesmo `idComando` a cada 50 ms, até 3 envios, se não receber o
  `102/11`; o Módulo 6 repete o `102/11` para um `idComando` já recebido.

## Tratamento de erros (contrato v1.1, seção 8)

| Situação | O Módulo 4 faz |
|---|---|
| JSON inválido ou campo obrigatório faltando (cabeçalho ou corpo; verificado depois de reconhecer o `tipo`) | descarta, `descartadosInvalidos++`, log |
| `tipo` desconhecido | ignora (`ignoradosTipoDesconhecido++`) |
| Campo desconhecido | ignora |
| `versao` maior que 1 | processa os campos conhecidos; aviso no log uma vez por emissor (`avisosVersao++`) |
| Mesmo `modulo` + `idOrigem` + `seq`, ou `102/10`/`102/11` com `idComando` já recebido | processa uma única vez (`duplicados++`; não conta nem avalia de novo) |
| Lacuna no `seq` | conta como pacote perdido |
| 3 s sem nenhum pacote | emissor perdido; encerra a thread da conexão |

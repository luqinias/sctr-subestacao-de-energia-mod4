# Research: Módulo 4 — Filtros em Tempo Real

## R1. Estratégia de distribuição de pacotes às condições

- **Decision**: a thread de recepção publica o pacote diretamente nas filas das condições
  aplicáveis, lendo um vetor imutável de condições (copy-on-write, leitura com `Volatile.Read`).
- **Rationale**: evita um salto extra de thread e mantém a latência baixa; cadastrar ou remover
  condição troca o vetor sem travar a recepção.
- **Alternatives considered**: thread distribuidora central (um salto a mais); lock no vetor
  (bloqueia a recepção durante o cadastro).

## R2. Política de fila cheia

- **Decision**: fila limitada (4096 por condição, 1024 na saída); se cheia, descarta o item mais
  antigo, insere o novo e incrementa contador de descartes.
- **Rationale**: para monitoramento em tempo real o dado recente vale mais; bloquear a recepção
  atrasaria os demais emissores e violaria o Princípio II.
- **Alternatives considered**: bloquear o produtor (acopla condições entre si); descartar o
  novo (mantém dado velho).

## R3. Proteção de contadores

- **Decision**: escalares com `Interlocked`; mapas (por IED, por condição, por tipo) com `lock`
  (Monitor) curto; leitura da interface por cópia (snapshot).
- **Rationale**: mesma ideia do Mutex do vetor `resultadoBusca` na Prática 1, com custo menor
  no caminho quente.
- **Alternatives considered**: `ConcurrentDictionary` (adequado, mas cópia consistente para a
  tela exige lock de qualquer forma); Mutex do SO (mais lento, necessário só entre processos).

## R4. Interface gráfica e threads

- **Decision**: a interface não é chamada pelas threads de trabalho; um `Timer` de 500 ms copia
  um snapshot dos contadores e do estado; o log usa fila e é drenado pelo mesmo timer.
- **Rationale**: evita `Control.CheckForIllegalCrossThreadCalls = false` (usado na Prática 1
  só como simplificação) e travamentos de interface.
- **Alternatives considered**: `Invoke` por evento (10 000 eventos/s sobrecarregam a UI).

## R5. Linguagem de condições

- **Decision**: gramática `condicao := termo ('&&' termo)*`;
  `termo := campo op literal`; `op := > | < | >= | <= | == | !=`; literal numérico ou texto entre
  aspas duplas. Analisador descendente recursivo com posição de erro; compilação única para
  delegados.
- **Rationale**: cobre o exemplo oficial do contrato (`ia > 15 && idMU == 3`) com custo mínimo.
- **Alternatives considered**: biblioteca de expressões dinâmicas (dependência e superfície de
  ataque); `||` e parênteses (adiados para v1.1).

## R6. Inferência de tipos de pacote

- **Decision**: catálogo estático campo -> conjunto de tipos que o contêm; tipos inferidos =
  interseção dos conjuntos dos campos citados (campos do cabeçalho valem para todos os tipos);
  tipos aplicáveis = declarados quando informados e contidos nos inferidos; conjunto vazio =>
  condição inatingível, recusada.
- **Rationale**: como só existe `&&`, a interseção é exatamente onde a condição pode ser
  verdadeira.
- **Alternatives considered**: só inferir (perde controle do operador); só declarar (permite
  regra impossível).

## R7. Limitação de taxa do `104/1`

- **Decision**: por par (condição, origem) permitir no máximo um `104/1` a cada
  `intervaloMinimoMs` (padrão 100 ms); ocorrências suprimidas são contadas; `seq` só é
  consumido no envio.
- **Rationale**: 10 MUs a 1 ms por até 10 condições gerariam até 100 000 mensagens/s; com 100 ms
  o teto é 1 000 mensagens/s com 10 condições e 10 origens.
- **Alternatives considered**: um `104/1` por pacote (inunda o Módulo 3); disparo só na borda
  (perde a persistência da condição). Decisão a confirmar com o grupo.

## R8. Conexão versus emissor

- **Decision**: liveness (3 s) por conexão; lacunas de `seq` por emissor (`modulo`, `idOrigem`).
- **Rationale**: o Módulo 1 usa uma conexão por MU, mas o Módulo 6 pode usar uma por instância
  com várias chaves (a confirmar no contrato).
- **Alternatives considered**: assumir um emissor por conexão (quebra com o Módulo 6).

## R9. Fonte dos tempos e do relógio

- **Decision**: latências internas medidas com `Stopwatch` (monotônico); latência fim a fim
  estimada com `ts` do emissor (requer NTP) e exibida só como indicador.
- **Rationale**: `Stopwatch` não sofre ajustes de relógio.
- **Alternatives considered**: `DateTime.UtcNow` para tudo (sujeito a saltos de NTP).
